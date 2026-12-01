// L1 逻辑层 · 状态表（纯 C#）
//
// 【这张表解决什么问题】
// 原先三种状态是 CombatantState 上的**三个 int 字段**，加上两处 switch
// （GetStatus / AddStatus），衰减规则又是 CombatState.DecayStatus 里的第四处 if。
// 于是"加第四种状态"要改四个地方，而漏掉任何一处都不会报错：
//   · 漏 GetStatus  → 那种状态读出来恒为 0（施加了、也显示了，就是不生效）
//   · 漏 AddStatus  → 施加时什么都不发生
//   · 漏 DecayStatus→ 那种状态永不衰减（越叠越厚，而且看不出来是哪一步错的）
// 表化之后：加一种状态 = 枚举加一行 + 表里加一行，其余四处自动跟上。
//
// 【表按枚举序号索引，静态构造里当场校验】
// 这是"两份清单会漂移"的现场防护：枚举加了新成员但忘了往表里加，
// 会在**第一次碰到状态**时抛异常，而不是悄悄返回 0。
// 和 NodeBillboard(null)、make_map.py 的 rest.png 是同一类病 —— 查表失败要炸，不要跳过。

using System;
using System.Collections.Generic;

namespace Yx3d.Logic
{
    /// <summary>
    /// 衰减时机。**这是规则，不是数值** —— 所以写在表里，不写在结算代码里。
    /// 想加"持续 3 回合"这种带计时的状态时，在这里加一个成员 + 在表里指明即可。
    /// </summary>
    public enum StatusDecay
    {
        /// <summary>永不衰减（力量：整场有效）。</summary>
        None = 0,

        /// <summary>
        /// 每"一轮"（敌我各行动一次）结束 -1。易伤 / 虚弱用这个。
        /// 【注意】这里是"轮"不是"回合"：玩家回合结束不清、敌人回合结束也不清，
        /// 由 CombatState.Cleanup 统一清 —— 与 S19 之前的行为完全一致。
        /// </summary>
        EndOfRound = 1,

        /// <summary>
        /// 自己回合结束时**归零**（不是 -1）。锐气用这个。
        ///
        /// 【为什么不能复用 EndOfRound】-1 的语义是"慢慢褪色"，
        /// 而临时力量要求"这一回合过完就一点不剩"。差一层就会被玩家看出：
        /// 打 3 层锐气，下回合还剩 2 层，那它就是"慢衰减的永久力量"，不是"本回合爆发"。
        /// </summary>
        EndOfPlayerTurn = 2,
    }

    /// <summary>
    /// 状态在"持有者回合开始"时要做什么。**行为挂在表项上**，不在运行时 switch。
    ///
    /// 【为什么用对象而不是 StatusTrigger 枚举 + switch】
    /// 那正是 EffectKind 踩过的坑：枚举是开放的（以后一定会有新触发时机），
    /// switch 一旦长到十几支就没人敢改了。挂对象 = 加一种触发时机不用碰 StatusRuntime。
    /// 目前只有延迟伤害用得上，但形状先立住。
    /// </summary>
    public interface IStatusTurnHook
    {
        void OnOwnerTurnStart(StatusTurnContext ctx);
    }

    /// <summary>回合开始触发时能拿到的东西。刻意只有四样 —— 多给一样就多一条绕过管线的路。</summary>
    public sealed class StatusTurnContext
    {
        public CombatState State;
        public CombatantState Owner;
        public EventSink Sink;
        public IDamageService Damage;
    }

    public sealed class StatusSpec
    {
        public readonly StatusKind Kind;
        public readonly string DisplayName;
        public readonly string Description;
        public readonly bool IsDebuff;
        public readonly StatusDecay Decay;

        /// <summary>持有者回合开始时的行为。null = 什么都不做（力量/易伤/虚弱都是这种）。</summary>
        public readonly IStatusTurnHook TurnStart;

        public StatusSpec(StatusKind kind, string displayName, string description,
                          bool isDebuff, StatusDecay decay, IStatusTurnHook turnStart = null)
        {
            Kind = kind;
            DisplayName = displayName;
            Description = description;
            IsDebuff = isDebuff;
            Decay = decay;
            TurnStart = turnStart;
        }

        public override string ToString()
        {
            return DisplayName + "(" + Kind + ")";
        }
    }

    public static class StatusCatalog
    {
        /// <summary>
        /// 表项**必须与 StatusKind 的序号一一对应**（静态构造校验）。
        /// 之所以按序号而不是按 key 查：状态读写是伤害管线里最热的一行，
        /// 走 int[] 下标就能做到零哈希、零分配。
        /// </summary>
        private static readonly StatusSpec[] Table =
        {
            new StatusSpec(StatusKind.Strength, "力量",
                "每层使造成的攻击伤害 +1；整场有效", false, StatusDecay.None),

            new StatusSpec(StatusKind.Vulnerable, "易伤",
                "受到的伤害 ×1.5；每轮结束 -1", true, StatusDecay.EndOfRound),

            new StatusSpec(StatusKind.Weak, "虚弱",
                "造成的伤害 ×0.75；每轮结束 -1", true, StatusDecay.EndOfRound),

            new StatusSpec(StatusKind.Deferred, "延迟伤害",
                "已记账、尚未结算的伤害；在自身回合开始时一次性承受（不再过乘区、不再吃护甲）",
                true, StatusDecay.None, DeferredPayoutHook.Instance),

            // 【为什么不衰减】荆棘是"长相"而不是"暂时状态"：堆一次就该一直扎手。
            // 设成每回合 -1 会让它变成"等两回合就没了"，玩家最优解变成"挂着防御等它掉层"。
            new StatusSpec(StatusKind.Thorns, "荆棘",
                "被攻击时对攻击者反伤（层数 = 每次反多少）；护甲全挡住也会触发",
                true, StatusDecay.None, null),

            // 【为什么是"回合开始"而不是"回合结束"】护甲在本回合内要能挡住敌人；
            // 放在回合结束产出的甲，会在下一次敌人行动前被清掉（玩家看得见但用不上）。
            new StatusSpec(StatusKind.Fortify, "加固",
                "自己回合开始时获得等量护甲（层数 = 每回合护甲）；不衰减",
                false, StatusDecay.None, FortifyHook.Instance),

            // 锐气（S125）：本回合的力量。它自己不改伤害 ——
            // 施加时同时把等量的 Strength 加上去，回合结束再按这一层账面扣回来。
            // 这样伤害管线完全不用认识它，公式也不会漂。
            new StatusSpec(StatusKind.TempStrength, "锐气",
                "本回合造成的伤害 +N；自己回合结束时全部消失",
                true, StatusDecay.EndOfPlayerTurn, null),
        };

        static StatusCatalog()
        {
            StatusKind[] declared = (StatusKind[])Enum.GetValues(typeof(StatusKind));

            if (declared.Length != Table.Length)
            {
                throw new InvalidOperationException(
                    "状态表与 StatusKind 数量不一致：枚举有 " + declared.Length
                    + " 种，表里只有 " + Table.Length + " 行。加了枚举成员就要加表项 —— "
                    + "否则那种状态会**静默失效**。");
            }

            for (int i = 0; i < Table.Length; i++)
            {
                if (!Table[i].Kind.Equals(declared[i]))
                {
                    throw new InvalidOperationException(
                        "状态表第 " + i + " 行是 " + Table[i].Kind + "，但枚举第 " + i + " 项是 "
                        + declared[i] + "。表必须按枚举序号排列（下标查表依赖这个前提）。");
                }
            }
        }

        public static int Count { get { return Table.Length; } }

        public static IReadOnlyList<StatusSpec> All { get { return Table; } }

        /// <summary>按种类取表项。越界/未登记一律抛异常 —— 不允许"读不到就当 0"。</summary>
        public static StatusSpec Get(StatusKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= Table.Length)
            {
                throw new ArgumentOutOfRangeException(
                    "kind", "未登记的状态种类：" + i + "（StatusKind 只有 " + Table.Length + " 种）");
            }
            return Table[i];
        }

        public static bool TryGet(StatusKind kind, out StatusSpec spec)
        {
            int i = (int)kind;
            if (i < 0 || i >= Table.Length) { spec = null; return false; }
            spec = Table[i];
            return true;
        }

        /// <summary>显示名。表现层不许自己再抄一份（那是第二份清单，迟早和这张表不一样）。</summary>
        public static string NameOf(StatusKind kind)
        {
            StatusSpec spec;
            return TryGet(kind, out spec) ? spec.DisplayName : kind.ToString();
        }
    }
}
