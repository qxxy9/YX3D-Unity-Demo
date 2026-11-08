// L3 编排层 · 模式契约（纯 C#）
//
// 三台状态机里最上面那台的"接口面"：GameModeFSM。
// 依据：_output/2026-10-02-gamemode-fsm/上层模式状态机设计.md
//       + _output/2026-10-02-game-mode-layering/顶层模式与Context分层.md
//
// 两条定死的设计（不要改）：
//   ① 顶层只有 2 个稳态（Explore / Combat）+ 模态栈。休息处/宝箱/问号**不是顶层模式**，
//      它们是压在 Explore 之上的 CardChoice 模态 —— 否则每加一种节点就要动枚举。
//   ② 任何切换都走"请求 + 安全点"：Post 只入队、零副作用；Exit/Enter 只在 Commit 里发生。

using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    /// <summary>顶层稳态。只放真正互斥的模式 —— 加新节点类型不该动这里。</summary>
    public enum GameModeId
    {
        Exploration = 0,
        Combat = 1,
    }

    /// <summary>模态层：压在稳态之上、可叠加、可随时弹掉的临时状态。</summary>
    public enum ModalId
    {
        None = 0,
        CardChoice = 1,   // 事件类卡牌选择（休息处/宝箱/问号）—— S4 落地

        /// <summary>
        /// 商店（S31）。**故意和 CardChoice 分开**：
        /// CardChoice 的语义是"选一张就结束"，商店是"开着直到你走"。
        /// 混用的代价是事件那条路上要多长一个按 id 分叉的 if，
        /// 而且漏一个分支的表现是"踩到商店弹出了休息处的卡牌选择"—— 不报错，只是很怪。
        /// </summary>
        Shop = 2,

        /// <summary>
        /// 从牌库里挑一张（S31）：升级 / 删牌共用。
        /// 它和 CardChoice 的区别：CardChoice 是在"几个选项"里选，
        /// 这个是在"一整副牌"里选 —— 后者需要分页、需要显示每张的效果。
        /// </summary>
        DeckPick = 3,
    }

    public enum ModeRequestKind
    {
        EnterMode = 0,
        PushModal = 1,
        PopModal = 2,
    }

    /// <summary>
    /// 模式切换请求。只有数据，没有任何行为 —— Post 一次不产生任何副作用。
    /// Payload 故意用 object：遭遇 id / 节点 id / 战斗结果都从这里过，不为每种场景加字段。
    /// </summary>
    public readonly struct ModeRequest
    {
        public readonly ModeRequestKind Kind;
        public readonly GameModeId Target;
        public readonly ModalId Modal;
        public readonly string Source;      // 调试用：谁提的请求（"node" / "combat" / "ui"）
        public readonly int Priority;
        public readonly object Payload;

        private ModeRequest(ModeRequestKind kind, GameModeId target, ModalId modal,
                            string source, int priority, object payload)
        {
            Kind = kind;
            Target = target;
            Modal = modal;
            Source = source;
            Priority = priority;
            Payload = payload;
        }

        public static ModeRequest EnterMode(GameModeId target, string source, int priority, object payload)
        {
            return new ModeRequest(ModeRequestKind.EnterMode, target, ModalId.None, source, priority, payload);
        }

        public static ModeRequest PushModal(ModalId modal, string source, int priority, object payload)
        {
            return new ModeRequest(ModeRequestKind.PushModal, GameModeId.Exploration, modal, source, priority, payload);
        }

        public static ModeRequest PopModal(string source, int priority)
        {
            return new ModeRequest(ModeRequestKind.PopModal, GameModeId.Exploration, ModalId.None, source, priority, null);
        }
    }

    /// <summary>优先级常量。只有一处定义，避免各文档口径漂移。</summary>
    public static class ModePriority
    {
        public const int Ui = 0;               // 玩家点按钮
        public const int MapNode = 50;         // 踩到地图节点
        public const int CombatResolution = 100; // 战斗结算（必须能压过节点触发）
        public const int Fatal = 200;          // 死亡/游戏结束
    }

    /// <summary>
    /// 一个顶层模式。
    /// 铁律：CanEnter 由**模式自己**回答，不把判断堆在宿主里。
    /// Enter/Exit 里只做轻量准备（切相机、显 HUD、载数据），
    /// 抽牌/生成敌人这类重逻辑交给逻辑层服务（Enter 里不写规则）。
    /// </summary>
    public interface IGameMode
    {
        GameModeId Id { get; }

        /// <summary>从 from 切进来允不允许。</summary>
        bool CanEnter(GameModeId from);

        /// <summary>
        /// 进入模式。payload 来自触发这次切换的 ModeRequest.Payload
        /// （例如"进战斗"要带上是哪个节点、打哪场遭遇）。
        /// 启动时的第一次 Enter 传 null。
        /// </summary>
        void Enter(object payload);

        void Tick(float deltaTime);
        void Exit();
    }

    /// <summary>
    /// 一个模态层。与 IGameMode **同构**（Enter/Tick/Exit + 只经安全点切换），
    /// 差别只有一条：模态是**叠加**在稳态之上，而不是替换稳态。
    ///
    /// 【为什么模态必须是对象，而不是"在 ExplorationMode 里 if (有模态) ..."】
    /// 模态是压在稳态之上的独立层。塞进探索模式就意味着"每加一种模态都要改探索模式"，
    /// 模态之间还会互相纠缠 —— 这正是文档里"不做跨模式巨型 FSM"要防的东西。
    ///
    /// 【与 IGameMode 的关键差异】模态的 Enter/Exit 必须成对且可嵌套，
    /// 并且**不可以**在 Enter/Exit 里提切换请求（那会在 Commit 中途再入队）。
    /// 要收摊请用 <see cref="GameModeMachine.Post"/> 发 PopModal。
    /// </summary>
    public interface IModal
    {
        ModalId Id { get; }

        /// <summary>payload 来自触发本次 Push 的 ModeRequest.Payload。</summary>
        void Enter(object payload);

        void Tick(float deltaTime);

        void Exit();
    }

    /// <summary>
    /// 选项从哪来（**轴一**）。
    ///
    /// 【为什么它必须和"去哪"分成两个枚举】
    /// 早期只有一个 CardChoiceKind = { Event, Reward }，看着够用 —— 但这两个值编码的
    /// 其实是**两个轴各取一个值的组合**（Event = 固定列表 + 结算效果；Reward = 随机池 + 收进牌库）。
    /// 于是"问号事件"（随机池 + 结算效果）正好落在枚举的**空格**里：加它得多加一个枚举值，
    /// 而这个值的语义还得靠"另一个字段"才能说清 —— 一旦出现这种情况，就说明该拆了。
    ///
    /// 【为什么只有两个值，而不是"固定列表 / 随机池"】
    /// 区别在"**去问谁**要选项"：事件节点（它的定义里可能是固定列表，也可能引用一个池）
    /// 还是一个卡池（奖励 / 局内发现直接指定）。节点的那个子分支由 EventNodeSpec.PoolId 是否为空决定，
    /// 不需要再多一层枚举。
    /// </summary>
    public enum CardOptionSource
    {
        /// <summary>选项写在事件节点定义里（休息处 / 宝箱 / 问号）。</summary>
        EventNode = 0,

        /// <summary>选项现场从一个卡池 roll 出来（战斗奖励 / 局内发现）。</summary>
        CardPool = 1,
    }

    /// <summary>
    /// 选中之后去哪（**轴二**）。**每个选项各自声明**，不是整次选择共用一个 ——
    /// 因为「略过」就是同一格里的另一个去向（Nothing）。
    ///
    /// S7 之前这件事是由卡自己的类别推断的（(spec.Category &amp; Combat) != 0 = 收下），
    /// 代价是「略过」必须伪装成一张事件类空效果牌。去向是一次选择的事实，不该借卡的类别表达。
    /// </summary>
    public enum CardOptionDestination
    {
        /// <summary>结算这张牌自己的效果（休息回血 / 升级 / 开启宝箱…）。打出它 = 使用它。</summary>
        ResolveEffects = 0,

        /// <summary>把这张牌收进整局牌库。打出它 = 收下它（**不**结算它的效果）。</summary>
        AddToDeck = 1,

        /// <summary>把这张牌加进本场战斗的手牌。只在这一场能用，打完就没了。</summary>
        AddToHand = 2,

        /// <summary>什么都不做（「略过」/「放弃」）。它同样算一次"完成的选择"。</summary>
        Nothing = 3,
    }

    /// <summary>
    /// 一个选项卡：一张牌 + 它被打出后的去向。
    ///
    /// 把两者**绑在一起**（而不是"选项列表 + 一份并行的去向列表"）是有意的 ——
    /// 两个同序列表迟早会因为某处只更新其中之一而错位，而错位表现为"选了 A 却收到 B"，
    /// 属于最难查的那类 bug。
    /// </summary>
    public sealed class CardOption
    {
        public readonly CardInstance Card;
        public readonly CardOptionDestination Destination;

        public CardOption(CardInstance card, CardOptionDestination destination)
        {
            Card = card;
            Destination = destination;
        }
    }

    /// <summary>
    /// 卡牌化选择的负载。
    ///
    /// 【两个 id 各有用途，不能合并 —— S4 实现时第一版就合并了，当场被无头测试打回来】
    ///   MapNodeId  —— 场景里的那个方块。"踩过一次就不再触发"按它记。
    ///   EventDefId —— 事件定义。标题 / 描述 / 选项卡都从它查。
    ///
    /// 合并成一个会立刻出事：两者的生命周期根本不同 ——
    /// 同一份"休息处"定义可以摆在场景里的三个不同位置，各自消耗、各自独立。
    ///
    /// 【按 Source 分路，而不是"看哪个字段是 null"】
    /// 靠 null 判分会把"配错了 id"和"这是奖励"混成一件事。Source 是显式的，
    /// 于是配错时能报出"找不到卡池：xxx"这种能直接定位的原因。
    /// </summary>
    public sealed class CardChoicePayload
    {
        public readonly CardOptionSource Source;

        /// <summary>EventNode 用：场景里的那个方块（可为 null）。</summary>
        public readonly string MapNodeId;

        /// <summary>EventNode 用：事件定义 id。</summary>
        public readonly string EventDefId;

        /// <summary>CardPool 用：池 id。</summary>
        public readonly string PoolId;

        /// <summary>事件流里的来源名（见 CardPool.Source*）。EventNode 时就用 MapNodeId。</summary>
        public readonly string SourceLabel;

        private CardChoicePayload(CardOptionSource source, string mapNodeId, string eventDefId,
                                  string poolId, string sourceLabel)
        {
            Source = source;
            MapNodeId = mapNodeId;
            EventDefId = eventDefId;
            PoolId = poolId;
            SourceLabel = sourceLabel;
        }

        /// <summary>事件节点触发。选项由节点定义供货。</summary>
        public static CardChoicePayload FromEventNode(string mapNodeId, string eventDefId)
        {
            return new CardChoicePayload(CardOptionSource.EventNode, mapNodeId, eventDefId, null, mapNodeId);
        }

        /// <summary>发现：选项现场从池里 roll。战斗奖励 / 问号事件之外的局内发现都走它。</summary>
        public static CardChoicePayload FromPool(string poolId, string sourceLabel)
        {
            return new CardChoicePayload(CardOptionSource.CardPool, null, null, poolId, sourceLabel);
        }
    }
}
