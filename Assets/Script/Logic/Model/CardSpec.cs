// L1 逻辑层 · 卡牌静态定义（纯 C#）
//
// 【铁律】本文件属于纯逻辑层：禁止 using UnityEngine，禁止出现任何引擎类型。
//         对应的 SO 定义在 L0（Assets/Script/Data/CardDef.cs），由 CardDef.ToSpec() 搬运到这边。
//         依据：_output/2026-09-24-roguelike-card-arch/架构设计.md Q2
//         —— 卡牌 = CardDef(SO 纯数据) + EffectDef(SO 效果配方) + IEffectExecutor(C# 行为)
//
// 【为什么不用 SO 直接当模型】SO 不能持运行时引用、不能序列化运行时状态、无法被遗物/状态动态改；
//         而且 SO 必须 using UnityEngine，L1 就没法 headless 跑了。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    /// <summary>
    /// 卡牌类别。用于权限表 CardPermissionPolicy：决定"当前模态下能打哪类卡"。
    /// 用 [Flags] 而不是"每个场景一个枚举值"，是为了避免状态爆炸
    /// （依据：上层模式状态机设计.md —— 权限用表，不用状态）。
    /// </summary>
    [System.Flags]
    public enum CardCategory
    {
        None = 0,
        Combat = 1,     // 战斗内使用的牌（攻击 / 技能 / 能力）
        MapItem = 2,    // 地图道具卡（本轮留位未使用）
        Shop = 4,       // 商店卡（本轮留位未使用）
        Event = 8,      // 事件类卡：休息 / 升级 / 开启宝箱 …（本作核心差异）
    }

    public enum CardType
    {
        Attack = 0,
        Skill = 1,
        Power = 2,
        Event = 3,      // 事件类卡牌（休息/升级/开启宝箱…）
    }

    public enum TargetKind
    {
        None = 0,
        Self = 1,
        EnemySingle = 2,
        EnemyAll = 3,
    }

    /// <summary>效果配方的种类。只描述"做什么"，行为在 IEffectExecutor 里。</summary>
    public enum EffectKind
    {
        Damage = 0,
        Block = 1,
        Draw = 2,
        Heal = 3,
        ApplyStatus = 4,

        // ——— 以下为事件类效果，S4/S5 落地。现在先定义好，
        //     目的是让后续加事件节点不需要回来改 Logic（验证"不改核心代码"）。
        Rest = 5,           // 休息：回血
        Upgrade = 6,        // 升级：强化一张牌

        // 获得遗物（S25）。
        //
        // 【它顶掉的那一格】
        // 7 号原先叫 OpenChest，"开启宝箱：获得资源"，S5 起就一直是个**没人实现的预留**：
        // 宝箱当时是靠"复用 Rest 回血 20"过关的，OpenChest 只在战斗表里挂了个拒绝器。
        // 留着一个永远不进事件表的 kind，唯一的后果是让人以为某处实现了它。
        // 现在"开箱获得遗物"真的要做，这个位置就有了正经语义 —— 于是把它换成 GainRelic，
        // 编号不复用成 9 是刻意的：7 号空着会让后来的人以为还有一条路没接上。
        GainRelic = 7,      // 获得遗物：从"还没持有的"里随机掉 N 件（Magnitude = 件数）

        // ——— 战斗用新效果（S7 起）———
        // 它的作用对象是"本回合的可用能量"，既不是参战者（Damage/Block/Heal/ApplyStatus）
        // 也不是牌堆（Draw）—— 所以是一条新的效果种类，而不是复用某个已有的。
        // 这正是"加一种新效果种类 = 新执行器 + 注册一行"的那条线。
        GainEnergy = 8,     // 获得能量：加在 CombatState.Energy 上

        /// <summary>
        /// 按护甲算伤害（S33）：伤害 = max(自身当前护甲 / 2, Magnitude)。
        ///
        /// 【为什么要单独一个 Kind】它是**读自己状态**的效果，而不是三个固定参数的组合：
        /// 同一张牌在不同回合打出的伤害完全不同（护甲被清空时就只有保底值）。
        /// 用 Damage + 一个外置倍率表达不了，因为它依赖结算那一刻的护甲。
        /// </summary>
        DamageFromBlock = 9,

        /// <summary>
        /// 破甲（S49）：把目标的护甲清零。Magnitude 不使用。
        ///
        /// 【为什么必须单独一个 Kind，而不是"加个负 Block"】护甲不是"数值高就好"的普通属性：
        /// 它挡伤害、回合结束清零、还有敌人按它算伤害（壁垒）。用负 Block 表达"破甲"，
        /// 在目标护甲为 0 时会变成**负护甲**，之后所有减伤计算都要额外判一次符号。
        /// 清零是一个明确的动作，就给它一个明确的 Kind。
        /// </summary>
        RemoveBlock = 10,

        /// <summary>
        /// 净化（S49）：移除目标身上的**负面**状态（虚弱 / 易伤 / 延迟）。
        ///
        /// 【为什么只清负面】"清掉所有状态"会把力量、荆棘、Fortify 一起抹掉 ——
        /// 那些是玩家攒了一整场的东西，一张牌清空等于惩罚自己的构筑。
        /// 负面清单是显式列出来的，而不是"除了正面以外的一切"，这样以后加新状态时
        /// 必须主动决定它算不算负面（默认不清，符合直觉）。
        /// </summary>
        Cleanse = 11,

        /// <summary>
        /// 手牌越少打得越疼（S63）：伤害 = Magnitude + 3 ×（手牌上限 − 当前手牌数）。
        ///
        /// 【为什么需要它，而不是"弃牌时加伤"】
        /// 弃牌是**跨帧待办**（PickFromHand 在效果结算之后才完成），
        /// 所以"弃了 N 张就加 N×X 伤害"这句话在现有结算顺序里根本不成立 ——
        /// 结算伤害时那张牌还没被弃掉。而"手牌少"是**此刻就能读到**的状态，
        /// 于是它成了弃牌流唯一能安全表达的 payoff：弃掉手牌 → 下一张更疼。
        ///
        /// 【为什么不直接读 Hand.Count】读的是"缺几张"，不是"有几张"。
        /// 上限会随遗物（宽口牌袋）变化，用"上限 − 当前"才让加成的天花板固定在 3×上限。
        /// </summary>
        DamageFromMissingHand = 12,

        /// <summary>
        /// 把整个弃牌堆洗回抽牌堆（S65）。Magnitude 不使用。
        ///
        /// 【它和"自动洗牌"是同一条规则】抽牌堆空时本来就会洗弃牌堆 ——
        /// 这张牌只是把那个时点**提前到玩家手上**。所以实现共用 CombatState 里同一个方法，
        /// 不另写一份"洗牌"（两份迟早会在"洗不洗"上分叉）。
        /// </summary>
        ShuffleDiscardIntoDraw = 13,

        /// <summary>
        /// 获得金币（S72）。Magnitude = 金额。
        ///
        /// 【为什么事件需要它】S71 之前"事件"全是单方面给予：宝箱白给遗物、火堆白回血。
        /// 一局里必须打的战斗恒为 1 场（只有 boss），于是绕路是**严格更优**的选择。
        /// 要让代价成立，先得让事件能给出"钱"这个通用资源 —— 玩家拿血换钱，
        /// 再用钱换别的（回血、遗物）。
        /// </summary>
        GainGold = 14,

        /// <summary>
        /// 花费金币（S72）。Magnitude = 金额；**买不起时这个选项根本不会出现在面板上**
        /// （过滤在 CardChoiceContext.FixedListOptions，因为"付不起"是选项的前置条件，
        /// 不是结算时的失败）。
        ///
        /// 【为什么不在结算时判失败】事件面板是"点一下就生效、没有撤销"的。
        /// 让玩家点完再告诉他"钱不够"，等于把一个可以事先避免的挫折放到事后 ——
        /// 而且面板上那张卡不会变灰，玩家没有任何线索。
        /// </summary>
        SpendGold = 15,

        /// <summary>
        /// 获得**指定的**一件遗物（S92）。遗物 id 放在 <see cref="EffectSpec.Payload"/>。
        ///
        /// 【为什么不能复用 GainRelic】GainRelic 的语义是"从还没持有的里随机掉"，
        /// 而"血锈的祭坛"这类事件卖的是**货架上的三件具体东西**：
        /// 玩家要看清楚"这一件是拿血换力量的，那一件是拿上限换治疗的"，然后挑一件。
        /// 随机掉落会把选择权换成运气 —— 那就不是事件，是抽奖。
        ///
        /// 【为什么 id 走 Payload 而不是再开一个 Kind 的数值位】
        /// 数值位（Magnitude）是"多少"，id 是"哪一个"，混在一个 int 里迟早要靠约定记住
        /// 哪个数字对应哪件遗物 —— 而约定是不报错的。
        /// </summary>
        GainRelicById = 16,

        /// <summary>
        /// 盾击（S103）：伤害 = 当前护甲 × <see cref="PerBlockPoint"/> + Magnitude，然后**清空护甲**。
        ///
        /// 【为什么护甲流需要它】在此之前，护甲在这个角色手里只有一种用法：少掉点血。
        /// 于是"叠甲"永远是一个被动选择 —— 你叠，是因为怕死，不是因为它能赢。
        /// 有了这张牌，护甲第一次变成**攒起来的弹药**：磐石/铁壁攒三层，盾击一次打出去。
        ///
        /// 【为什么读的是"当前护甲"而不是"本回合获得的护甲"】
        /// 后者要额外记一个计数，而"当前有多少"是此刻就能读到的状态，
        /// 且它天然把"保留护甲"（Fortify）也算了进去 —— 两条机制不写代码就串起来了。
        /// </summary>
        DamageFromOwnBlock = 17,

        /// <summary>
        /// 清空弹匣（S103）：伤害 = Magnitude + <see cref="PerDiscard"/> × 本回合已弃的牌数。
        ///
        /// 【为什么这次能做"按弃牌数结算"，而 S63 明确否决过】
        /// S63 否决的是"弃掉**这张牌自己带来的**那几张再加伤"—— 那是跨帧待办，
        /// 结算伤害时牌还在手上，读不到。而"本回合**此前**已经弃了几张"是一个
        /// 结算时已经确定的数（CombatState.DiscardsThisTurn），没有任何时序问题。
        ///
        /// 【为什么只算主动弃牌，不算回合结束的整手弃置】否则这张牌会在每回合开局
        /// 白拿 5 张的加成 —— 那不是"我攒了弃牌"，那是"系统帮我攒的"。
        /// </summary>
        DamageFromDiscards = 18,

        /// <summary>
        /// 失去生命（S114）：**不经过护甲、不触发任何伤害钩子**，直接扣当前战斗者的血。
        ///
        /// 【为什么不能用 Rest】Rest 是**事件层**的效果，它改的是"局内血量"（RunContext.PlayerHp），
        /// 而战斗中的真实血量在 CombatState.Player.Hp —— 两者不是一个东西。
        /// 正因为如此，战斗表里 Rest 挂的是 CombatForbiddenExecutor（显式拒绝）。
        /// 「血誓」用 Rest(-3) 表达"代价"，于是**一打就抛异常**：
        /// 自动对局（场景 AS）第二场就崩了，栈顶是"事件类效果 Rest 只能在事件类节点结算"。
        ///
        /// 【为什么不复用 Damage】Damage 会先扣护甲、然后触发荆棘和受击类遗物 ——
        /// 那是"挨了一下"，不是"我付了代价"。付代价跳过护甲是对的（穿再多甲也换不来力量），
        /// 也不该让玩家因为自伤被荆棘反伤第二次。
        /// </summary>
        LoseHp = 19,
    }

    /// <summary>
    /// 状态种类。
    ///
    /// 【加成员的规矩】在这里加一行，**必须**同时去 StatusCatalog 表里加一行 ——
    /// 表是按枚举序号索引的，数量或顺序对不上会在静态构造里当场抛异常
    /// （否则新状态会表现为"施加了但什么都不发生"，而且不报错）。
    /// </summary>
    public enum StatusKind
    {
        Strength = 0,       // 攻击加成（每层 +1 伤害）
        Vulnerable = 1,     // 易伤：受到伤害 ×1.5
        Weak = 2,           // 虚弱：造成伤害 ×0.75
        Deferred = 3,       // 延迟伤害：已记账、待结算的伤害（层数 = 待扣的血）

        /// <summary>
        /// 荆棘（S33）：**被攻击时**对攻击者反伤，层数 = 每次反多少。
        ///
        /// 【为什么它必须是一个 Status，而不是一张牌的效果】
        /// 它是"持久属性"：挂在身上，之后每一次挨打都要生效，而且**不看攻击者的回合**。
        /// 做成一次性效果就只能覆盖"下一次"，做进敌人脚本又会在多段攻击下算错。
        /// </summary>
        Thorns = 4,

        /// <summary>
        /// 加固（S49）：**自己回合开始时**获得 N 点护甲，层数 = 每回合护甲量。
        ///
        /// 【与 Thorns 的区别】Thorns 是被动响应（挨打才触发），Fortify 是主动产出（每回合都来）。
        /// 它给玩家一条"护甲流"的成长线 —— 有了它，"这回合堆甲"不再只是防守，而是累积收益。
        ///
        /// 【为什么不衰减】和 Thorns 同一个理由：它是"长相"不是"暂时状态"。
        /// 会衰减的话，最优点变成"等它掉完再打"，机制退化成计时器。
        /// </summary>
        Fortify = 5,

        /// <summary>
        /// 锐气（S125）：**本回合**造成的伤害 +N，自己回合结束时清空。
        ///
        /// 【为什么不直接加 Strength】Strength 是整场有效的，加进去就再也拿不回来。
        /// 这里只在状态栏记一笔"本回合临时加了多少"，回合结束时按账面从 Strength 扣回去 ——
        /// 伤害管线一行都不用改（它只认 Strength），但语义仍然是"临时"。
        ///
        /// 【玩家本回合又打了锋锐会算错吗】不会。账面只扣 TempStrength 记的那一份，
        /// 永久力量原封不动。
        ///
        /// 【为什么需要它】1 费给"永久力量 +2 再送两张牌"太强（锋锐 1 费只给 2 力量）；
        /// 把力量改成一次性的，同样的数值就变成"这一回合的爆发"，强度回到正常区间。
        /// </summary>
        TempStrength = 6,
    }

    /// <summary>
    /// 效果配方 —— 一个 Kind + 若干参数。纯值类型，可安全拷贝。
    /// 注意：这里刻意"扁平化"（Magnitude + 一个可选 Status），
    /// 而不是搞成多态对象树 —— 值类型才能在 headless 里零分配地传。
    /// </summary>
    public readonly struct EffectSpec
    {
        public readonly EffectKind Kind;
        public readonly int Magnitude;
        public readonly StatusKind Status;
        public readonly bool HasStatus;

        /// <summary>
        /// 字符串参数。目前只有 <see cref="EffectKind.GainRelicById"/> 用（= 遗物 id）。
        ///
        /// 【为什么给它开一格，而不是让执行器去查表】"哪一件"是**内容**写死的选择，
        /// 不是运行时算出来的。放在配方里，卡牌就成了唯一的事实来源；
        /// 让执行器按某种规则猜（比如"取第一件带诅咒的"），换个新遗物就会悄悄换人。
        /// null 是常态（绝大多数效果没有字符串参数）。
        /// </summary>
        public readonly string Payload;

        /// <summary>数值型效果：Damage 6 / Block 5 / Draw 1 / Heal 8 / Rest 12 / Upgrade 1</summary>
        public EffectSpec(EffectKind kind, int magnitude)
        {
            Kind = kind;
            Magnitude = magnitude;
            Status = StatusKind.Strength;
            HasStatus = false;
            Payload = null;
        }

        /// <summary>状态型效果：ApplyStatus(Vulnerable, 2)</summary>
        public EffectSpec(EffectKind kind, StatusKind status, int stacks)
        {
            Kind = kind;
            Magnitude = stacks;
            Status = status;
            HasStatus = true;
            Payload = null;
        }

        /// <summary>字符串型效果：GainRelicById("relic_bloodrage")。Magnitude 不使用。</summary>
        public EffectSpec(EffectKind kind, string payload)
        {
            Kind = kind;
            Magnitude = 0;
            Status = StatusKind.Strength;
            HasStatus = false;
            Payload = payload;
        }

        public override string ToString()
        {
            if (!string.IsNullOrEmpty(Payload)) return Kind + "(" + Payload + ")";
            return HasStatus
                ? Kind + "(" + Status + " " + Magnitude + ")"
                : Kind + "(" + Magnitude + ")";
        }
    }

    /// <summary>
    /// 一张卡的静态定义（运行时不可变；临时改费请记在 CardInstance.CostModifier）。
    /// 跨资产引用一律用 string Id —— 这样存档只存字符串，将来换 Addressables 也不用改模型。
    /// </summary>
    /// <summary>手牌选取的数量规则。</summary>
    public enum HandPickRule
    {
        /// <summary>必须恰好选 N 张才能结束（不够就卡住，这也是"强制代价"的含义）。</summary>
        Exactly = 0,

        /// <summary>最多选 N 张；可以少选，甚至一张不选（直接确认 = 跳过）。</summary>
        AtMost = 1,
    }

    /// <summary>被选中的手牌去哪。</summary>
    public enum HandPickOutcome
    {
        /// <summary>消耗：本场不再出现。</summary>
        Exhaust = 0,

        /// <summary>正常进弃牌堆（会随洗牌回来）。</summary>
        Discard = 1,
    }

    /// <summary>
    /// 「从手牌里选 N 张，然后处理掉」的规格。
    ///
    /// 【为什么是卡上的字段，不是一种 EffectKind】
    /// Effect 是"对目标做一件事"，一次结算就结束；而选牌要**等玩家操作**，
    /// 是跨越多个帧的待办。把它做成 Effect 会让效果链停在中间等结果 ——
    /// 那是"卡牌效果触发嵌套选择"那种贵做法（现有「发现」刻意避开了它，见 CombatManager 的注释）。
    /// 做成卡的字段以后，出牌结算照常一次跑完，只留下一个"还欠玩家一次选牌"的标记，
    /// 和「发现」完全同构。
    ///
    /// 【为什么规则要区分 Exactly / AtMost】
    /// 「消耗一张手牌」是**代价**：少选一张就等于少付代价，必须强制选满。
    /// 「至多消耗两张」是**机会**：手牌不够或不想扔时应该允许不选，强行要满就变成惩罚。
    /// 两者用同一个字段表达，靠 Rule 区分。
    /// </summary>
    public sealed class HandPickSpec
    {
        public readonly int Count;
        public readonly HandPickRule Rule;
        public readonly HandPickOutcome Outcome;

        public HandPickSpec(int count, HandPickRule rule, HandPickOutcome outcome)
        {
            if (count <= 0) throw new System.ArgumentOutOfRangeException("count", "选牌数量必须为正：" + count);
            Count = count;
            Rule = rule;
            Outcome = outcome;
        }
    }

    public sealed class CardSpec
    {
        public string Id;
        public string DisplayName;
        public int Cost;
        public CardCategory Category;
        public CardType Type;
        public TargetKind Target;
        public IReadOnlyList<EffectSpec> Effects;

        /// <summary>
        /// 这张牌升级后变成哪张牌（CardSpec.Id）。空字符串 = 不可升级。
        /// 为什么不另建一张 UpgradeTable：升级关系本来就是"卡牌自身的属性"，
        /// 挪到表里就有两个事实来源 —— 加了卡却忘了登记表，会静默变成"不可升级"，最难查的那种 bug。
        /// </summary>
        public string UpgradedIntoId = string.Empty;

        /// <summary>
        /// 额外的一行说明，接在自动生成的效果文字后面（S92）。
        ///
        /// 【为什么需要它】"获得遗物「血怒护符」"这句话本身说明不了**代价**。
        /// 诅咒遗物的全部意义就在那句代价上（"每回合失去 1 点生命"），
        /// 而效果种类只有 GainRelicById 一个 —— 自动文案没有地方读到遗物描述。
        /// 与其让表现层去查遗物表（那会让"卡面文案"依赖"运行时持有哪张表"），
        /// 不如让内容在这里把话说完。空字符串 = 没有额外说明。
        /// </summary>
        public string Note = string.Empty;

        /// <summary>
        /// 打出一张「发现」牌：从哪个卡池现场抽几张让玩家选，选中的牌进**本场战斗的手牌**。
        /// 空字符串 = 这张牌不是发现牌。
        ///
        /// 【为什么只存一个池 id，不存"抽几张 / 去哪 / 放弃项"】
        /// 那些全在池上（CardPool）。卡只说"我要用哪个池"，于是改抽几张、改去向
        /// 都是改数据，不用碰这张卡、也不用碰任何代码。
        /// 【为什么是"同步完成"的效果】打出这张牌在 L3 里当场结束（扣费、进弃牌堆），
        /// 它留下的只是一次待办的选择请求 —— 见 CombatMode.TryPostPendingDiscover。
        /// </summary>
        public string DiscoverPoolId = string.Empty;

        /// <summary>
        /// 消耗：打出后**本场战斗不再出现**（不进弃牌堆、不会被洗回来、不能抽到第二张）。
        ///
        /// 【为什么和 CardType.Power 分开】两者"离场"的行为一样，但**原因**不同：
        ///   · Power 是"按类型"离场 —— 能力牌的产出是永久状态，重复打出等于无限叠加
        ///   · Exhaust 是"按标记"离场 —— 任何类型都能标，用来给强力牌加代价
        /// 合成一个布尔值会让"这张牌为什么离场"变得不可读（改类型会静默改变去向）。
        /// 结算时两者走同一条 ExhaustCard 通道（见 ResolvePlayCard）。
        /// </summary>
        public bool Exhaust;

        /// <summary>
        /// 打出后要求玩家从手牌里选 N 张处理掉（消耗 / 弃掉）。null = 这张牌没有这个效果。
        /// 见 HandPickSpec 的说明（为什么是字段而不是 EffectKind）。
        /// </summary>
        public HandPickSpec PickFromHand;

        /// <summary>
        /// 「这张牌**被弃置时**触发的效果」（S64）。null / 空数组 = 没有。
        ///
        /// 【为什么它必须是卡牌自己的属性，而不是一种 EffectKind】
        /// 它描述的不是"结算时做什么"，而是"这张牌以**被弃置**这种方式离开手牌时做什么"。
        /// 触发时机不在卡的结算里，而在**弃置这个词发生的那一刻**（见 CombatManager.TryPickHandCard）。
        ///
        /// 【为什么"被消耗"不触发】消耗与弃置是两件事：消耗是"本场不再出现"（代价），
        /// 弃置是"还会被抽回来"（流转）。把两者混成一个"离场时"钩子，
        /// 玩家会分不清"我付出了一张牌"和"我换了一张牌"——而这两件事在构筑上是相反的。
        ///
        /// 【回合结束的手牌清理也不触发】那一处每回合都会发生，
        /// 一旦触发就等于"每回合白拿一次收益"，这些牌会从"combo 件"退化成"被动数值"。
        /// </summary>
        public EffectSpec[] DiscardEffects;

        /// <summary>
        /// 打出后要求玩家从**弃牌堆**里选 N 张，放到抽牌堆顶（S65）。0 = 没有这个效果。
        ///
        /// 【为什么和 PickFromHand 分开，而不是共用一个"选牌"字段】
        /// 两者**来源不同**（手牌 vs 弃牌堆）、**去向不同**（消耗/弃置 vs 放回牌堆顶），
        /// 连"能不能少选"都不同（手牌选取有 Exactly/AtMost 两条规则，这里只有"选满"，
        /// 因为弃牌堆里的牌不是代价、是资源 —— 少选只是浪费一次机会，不值得多一条规则）。
        /// 共用一个字段意味着 UI 要按"当前是哪种"分叉，而那种分叉正是最容易被漏掉的地方。
        /// </summary>
        public int PickFromDiscardCount;

        public CardSpec(string id, string displayName, int cost,
                        CardCategory category, CardType type, TargetKind target,
                        IReadOnlyList<EffectSpec> effects)
        {
            Id = id;
            DisplayName = displayName;
            Cost = cost;
            Category = category;
            Type = type;
            Target = target;
            Effects = effects ?? EmptyEffects;
        }

        private static readonly EffectSpec[] EmptyEffects = new EffectSpec[0];

        public override string ToString()
        {
            return DisplayName + "[" + Id + "] cost=" + Cost + " " + Type;
        }
    }
}
