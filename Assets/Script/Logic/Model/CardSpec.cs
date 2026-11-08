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

        /// <summary>数值型效果：Damage 6 / Block 5 / Draw 1 / Heal 8 / Rest 12 / Upgrade 1</summary>
        public EffectSpec(EffectKind kind, int magnitude)
        {
            Kind = kind;
            Magnitude = magnitude;
            Status = StatusKind.Strength;
            HasStatus = false;
        }

        /// <summary>状态型效果：ApplyStatus(Vulnerable, 2)</summary>
        public EffectSpec(EffectKind kind, StatusKind status, int stacks)
        {
            Kind = kind;
            Magnitude = stacks;
            Status = status;
            HasStatus = true;
        }

        public override string ToString()
        {
            return HasStatus
                ? Kind + "(" + Status + " " + Magnitude + ")"
                : Kind + "(" + Magnitude + ")";
        }
    }

    /// <summary>
    /// 一张卡的静态定义（运行时不可变；临时改费请记在 CardInstance.CostModifier）。
    /// 跨资产引用一律用 string Id —— 这样存档只存字符串，将来换 Addressables 也不用改模型。
    /// </summary>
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
