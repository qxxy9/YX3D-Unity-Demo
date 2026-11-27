// L3 编排层 · 流程根（纯 C#）
//
// 只放"纯状态 + 依赖"，不放任何 MonoBehaviour —— 这样整套模式/回合逻辑本身能被 headless 跑。
// 表现层对象（相机、HUD、敌人盒子）由 L4 的 GameFlowHost 持有，本类不认识它们。
//
// 依赖方向：本类（L3）→ 逻辑层（L1）/ 数据（L0）。**不向上引用 L4**。

using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public sealed class GameFlow
    {
        public readonly GameModeMachine Modes = new GameModeMachine();
        public readonly RunContext Run = new RunContext();
        public readonly CombatContext Combat = new CombatContext();
        public readonly CardChoiceContext Choice = new CardChoiceContext();
        public readonly CardChoiceQueue Choices = new CardChoiceQueue();
        public readonly CardPermissionPolicy Permissions = new CardPermissionPolicy();

        /// <summary>
        /// 「即将进入一个战斗节点」的钩子（S66）。参数 = 节点 id、遭遇 id。
        ///
        /// 【为什么挂在这里，而不是让触发器直接调宿主】触发器（L4）已经持有 GameFlow，
        /// 而"存档"是宿主（也是 L4）的事。用回调把两者接起来，触发器就不需要认识宿主；
        /// 将来换一个宿主（比如做关卡编辑器预览）也不用改触发器。
        /// 为 null = 没人关心（headless 里就是这样）。
        /// </summary>
        public System.Action<string, string> CombatNodeEntering;

        /// <summary>
        /// 「一场战斗结束了」（S69）。参数 = 结果、那场战斗挂在哪个节点上（可能是 null）。
        ///
        /// 【为什么在这里通知，而不是让表现层轮询】战斗结束时表现层能看到的只剩
        /// "Combat.Active 变 false" —— 而结果（胜负）与节点 id 在那之前就已经被清掉了。
        /// 结束时点是**编排层才知道的事实**，所以由它通知，表现层只负责展示。
        /// </summary>
        public System.Action<Yx3d.Logic.CombatOutcome, string> CombatResolved;

        /// <summary>商店模态的实例（S31）。面板从这里拉当前这盘货，null 就不显示。</summary>
        public ShopModal Shop { get; private set; }

        /// <summary>选牌模态（S31）：升级 / 删牌共用。面板从这里拉当前这次选择。</summary>
        public DeckPickModal DeckPick { get; private set; }

        /// <summary>逻辑层的战斗工厂（造 CombatState + 结算器）。</summary>
        public CombatFactory Factory;

        /// <summary>卡牌静态数据的来源。S3 用代码内置内容，S4 起可换成 SO 资产烘出来的库。</summary>
        public ICardLibrary Library;

        /// <summary>事件类卡牌结算器。在 Initialize 里按 Library 装配（事件执行器表不同于战斗表）。</summary>
        public EventResolver Events;

        /// <summary>遭遇表：encounterId → 定义。生产环境换成 SO/配置表。</summary>
        public IEncounterCatalog Encounters;

        /// <summary>
        /// 事件类节点表：eventNodeId → 定义。
        /// S4 起可用；为 null 时事件节点会走 CardChoiceModal 的"找不到定义"兜底分支（不静默）。
        /// </summary>
        public IEventNodeCatalog EventNodes;

        /// <summary>
        /// 卡池表：id → 池。
        /// 战斗奖励 / 问号事件 / 局内发现三类"发现"共用它 ——
        /// 它们的差别只在各自的 Destination 上（见 CardPool 文件头）。
        /// </summary>
        public ICardPoolCatalog Pools;

        /// <summary>
        /// 遗物表（S24）。为 null 且局内没有遗物 id 时一切照旧 —— 那就是"这一局没有遗物"。
        /// 但**局内有 id 却没表**会抛异常（遗物不生效是玩家看得见、开发者看不见的降级）。
        /// </summary>
        public IRelicCatalog Relics;

        /// <summary>
        /// 打赢一场后用哪个池发奖励。池不存在或为空 = **这一局明确不发奖励**（直接回探索）。
        /// 与"忘了配"是同一种表现，所以判断的是"有没有可用的池"，而不是"打得赢不赢"。
        /// </summary>
        public string RewardPoolId = CardPoolIds.CombatReward;

        /// <summary>这一局配了可用的奖励池吗。</summary>
        public bool HasRewardPool
        {
            get
            {
                CardPool pool;
                return TryGetPool(RewardPoolId, out pool) && pool.Pool.Count > 0;
            }
        }

        /// <summary>取一个池。表为空 / id 为空 / 池不存在都返回 false，不抛异常。</summary>
        public bool TryGetPool(string poolId, out CardPool pool)
        {
            pool = null;
            if (Pools == null || string.IsNullOrEmpty(poolId)) return false;
            return Pools.TryGet(poolId, out pool);
        }

        /// <summary>
        /// 角色移动是否应当被锁住。
        /// 判据是"稳态不是探索"、"有模态压着"、或"战斗刚结束但奖励还没弹出来" ——
        /// 一处定义，宿主每帧同步到 PlayerData。
        /// </summary>
        public bool ShouldLockMovement
        {
            get
            {
                return Modes.CurrentId != GameModeId.Exploration
                       || Modes.HasModal
                       || Run.PendingCombatReward;
            }
        }

        /// <summary>
        /// 宿主每帧调这一个（而不是自己分两次 Step/Commit）——
        /// 因为"发奖励"必须发生在安全点**之后**，这条顺序属于编排层自己的事，
        /// 不该指望每个宿主都记得按顺序调对。
        /// </summary>
        public void Tick(float deltaTime)
        {
            Modes.Step(deltaTime);      // ① 当前模式跑一帧，不做切换
            Modes.Commit();             // ② 安全点：Exit/Enter 只在这里发生
            OfferPendingReward();       // ③ 奖励请求只能在这里发，理由见方法注释
        }

        /// <summary>
        /// 把"打赢了、还欠玩家一次选牌"变成一次真请求。
        ///
        /// 【为什么必须等到这里】上一帧 Commit 刚刚做了 Combat → Exploration 的切换，
        /// 而 Commit 每次只处理一个请求（优先级最高者胜）——
        /// 若在战斗结束那一帧一起投，奖励请求会被同帧的"回探索"挤掉。
        ///
        /// 【为什么不在 Claim 之后立刻清标志就完事】规则缺失 / 有别的模态压着时要能等，
        /// 所以标志一直留着，直到真的发出请求或被判定为"这一局不发"。
        /// </summary>
        private void OfferPendingReward()
        {
            if (!Run.PendingCombatReward) return;

            // 没有可用的奖励池 = 明确不发。清掉标志，别让移动一直被锁着。
            if (!HasRewardPool)
            {
                Run.PendingCombatReward = false;
                return;
            }

            // 还没回到探索态、或已经有别的模态压着 → 再等一帧。
            // 奖励永远排在已有的选择后面，不会盖掉玩家正在进行的选择。
            if (Modes.CurrentId != GameModeId.Exploration || Modes.HasModal) return;

            Run.PendingCombatReward = false;

            Modes.Post(ModeRequest.PushModal(ModalId.CardChoice, "reward",
                                             ModePriority.CombatResolution,
                                             CardChoicePayload.FromPool(RewardPoolId, CardPool.SourceCombatReward)));
        }

        public void Initialize(GameModeId startMode)
        {
            // 事件执行器表与战斗表是两张（Rest/Upgrade 在战斗表里是拒绝器）——
            // 所以这里显式装配，而不是复用 CombatFactory 里的那一套。
            Events = new EventResolver(Library, EffectExecutorRegistry.CreateEventDefault());

            Modes.Register(new ExplorationMode(this));
            Modes.Register(new CombatMode(this));
            Modes.RegisterModal(new CardChoiceModal(this));

            // 商店（S31）。暴露出来是给面板用的：面板每帧读 flow.Shop.Session，
            // null 就不显示 —— 和 CardBoardView 读 flow.Choice 是同一种"拉"的方式。
            Shop = new ShopModal(this);
            Modes.RegisterModal(Shop);

            DeckPick = new DeckPickModal(this);
            Modes.RegisterModal(DeckPick);

            Modes.Initialize(startMode);
        }
    }
}
