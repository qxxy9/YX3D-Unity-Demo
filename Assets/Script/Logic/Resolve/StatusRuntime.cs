// L1 逻辑层 · 状态运行时（回合边界的**唯一**入口）
//
// 【为什么单独一个类，而不是塞回 CombatState】
// 回合边界现在要做的事有两类：读表衰减、执行表项上的触发钩子。
// 塞进 CombatState 会让那个本来就 370 行的类继续长，而且"哪些状态会衰减"
// 会重新变成散在结算代码里的 if —— 表化的意义就没了。
//
// 本类不认识任何具体状态：它只遍历 StatusCatalog，按表项的 Decay / TurnStart 办事。
// 加一种"回合开始扣血"的状态（中毒）不需要改这里一个字。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public static class StatusRuntime
    {
        /// <summary>
        /// 持有者回合开始。**在护甲清零之后调**（见 CombatState.BeginPlayerTurn 的注释）：
        /// 延迟伤害是"上一轮欠下的、已经算完的数"，不该被这一轮新挂的护甲顶掉。
        /// </summary>
        public static void OnTurnStart(CombatState state, EventSink sink, CombatantState owner,
                                       IDamageService damage)
        {
            if (owner == null || !owner.IsAlive) return;

            IReadOnlyList<StatusSpec> all = StatusCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                StatusSpec spec = all[i];
                if (spec.TurnStart == null) continue;
                if (owner.GetStatus(spec.Kind) <= 0) continue;   // 没层数 = 没触发，不必进钩子

                StatusTurnContext ctx = new StatusTurnContext();
                ctx.State = state;
                ctx.Owner = owner;
                ctx.Sink = sink;
                ctx.Damage = damage;

                spec.TurnStart.OnOwnerTurnStart(ctx);

                // 钩子可能把人打死（延迟伤害就是），后面那几个状态不必再跑
                if (!owner.IsAlive) return;
            }
        }

        /// <summary>
        /// 一轮结束（敌我各行动一次）。衰减规则全部来自表项，这里没有任何"哪个状态该减"的知识。
        /// </summary>
        public static void OnRoundEnd(CombatState state, EventSink sink, CombatantState owner)
        {
            if (owner == null) return;

            IReadOnlyList<StatusSpec> all = StatusCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                StatusSpec spec = all[i];
                if (spec.Decay != StatusDecay.EndOfRound) continue;

                int stacks = owner.GetStatus(spec.Kind);
                if (stacks > 0) owner.SetStatus(spec.Kind, stacks - 1);
            }
        }
    }

    /// <summary>
    /// 延迟伤害的结算钩子：把账上记的数一次性扣掉。
    ///
    /// 【为什么先清零再扣血】扣血会发事件，事件可能被别的逻辑消费（表现层、将来可能的
    /// "受伤时"触发）。要是那一步又读到 Deferred 还在，就会重复结算 —— 先清零是幂等的保证。
    /// </summary>
    public sealed class DeferredPayoutHook : IStatusTurnHook
    {
        public static readonly DeferredPayoutHook Instance = new DeferredPayoutHook();

        private DeferredPayoutHook() { }

        public void OnOwnerTurnStart(StatusTurnContext ctx)
        {
            int pending = ctx.Owner.GetStatus(StatusKind.Deferred);
            if (pending <= 0) return;

            ctx.Owner.SetStatus(StatusKind.Deferred, 0);
            ctx.Damage.ApplyDirect(ctx.Owner, pending, ctx.Sink, null);
        }
    }
}
