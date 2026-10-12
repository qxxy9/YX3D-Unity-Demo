// L1 逻辑层 · 单个效果的执行上下文 + 效果执行器（纯 C#）
//
// 这是"数据驱动"的落点：卡牌只声明 EffectKind + 参数，行为由注册表查出的执行器负责。
// 因此【加一种新卡 ≈ 新增一个 CardDef 资产，不改核心代码】；
// 【加一种新效果种类】才需要新增一个 IEffectExecutor 并注册一行。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public sealed class EffectContext
    {
        public CombatState State;
        public EffectSpec Spec;
        public CombatantState Source;
        public CombatantState Target;
        public CardInstance Card;
        public EventSink Sink;

        /// <summary>本效果在本张卡里的序号，用于拼去重键。</summary>
        public int EffectIndex;
    }

    public interface IEffectExecutor
    {
        EffectKind Kind { get; }
        void Execute(EffectContext ctx);
    }

    /// <summary>EffectKind → IEffectExecutor 的表驱动注册表。禁止 switch 派发。</summary>
    public sealed class EffectExecutorRegistry
    {
        private readonly Dictionary<EffectKind, IEffectExecutor> _map =
            new Dictionary<EffectKind, IEffectExecutor>();

        public void Register(IEffectExecutor executor)
        {
            if (executor == null) return;
            _map[executor.Kind] = executor;
        }

        public bool TryGet(EffectKind kind, out IEffectExecutor executor)
        {
            return _map.TryGetValue(kind, out executor);
        }

        public IEffectExecutor Require(EffectKind kind)
        {
            IEffectExecutor e;
            if (!_map.TryGetValue(kind, out e))
            {
                throw new KeyNotFoundException("没有注册 EffectKind 对应的执行器：" + kind);
            }
            return e;
        }

        public int Count { get { return _map.Count; } }

        /// <summary>装好本轮战斗需要的全部执行器。加新效果 = 在这里多注册一行。</summary>
        public static EffectExecutorRegistry CreateDefault(IDamageService damage)
        {
            EffectExecutorRegistry r = new EffectExecutorRegistry();
            r.Register(new DamageExecutor(damage));
            r.Register(new BlockExecutor());
            r.Register(new DrawExecutor());
            r.Register(new HealExecutor());
            r.Register(new ApplyStatusExecutor());
            r.Register(new CombatForbiddenExecutor(EffectKind.Rest,
                "事件类效果 Rest 只能在事件类节点结算，不能在战斗内打出"));
            r.Register(new CombatForbiddenExecutor(EffectKind.Upgrade,
                "事件类效果 Upgrade 只能在事件类节点结算，不能在战斗内打出"));
            r.Register(new CombatForbiddenExecutor(EffectKind.OpenChest,
                "事件类效果 OpenChest 只能在事件类节点结算，不能在战斗内打出"));
            return r;
        }
    }

    // ————————————————————————————————————————————————
    //  具体执行器
    // ————————————————————————————————————————————————

    public sealed class DamageExecutor : IEffectExecutor
    {
        private readonly IDamageService _damage;

        public DamageExecutor(IDamageService damage) { _damage = damage; }

        public EffectKind Kind { get { return EffectKind.Damage; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Target == null) return;
            string key = ctx.Card != null
                ? "dmg:" + ctx.Source.Id + ">" + ctx.Target.Id + "#" + ctx.Card.Uid + ":" + ctx.EffectIndex
                : "dmg:" + ctx.Source.Id + ">" + ctx.Target.Id + ":" + ctx.EffectIndex;
            _damage.Apply(ctx.Source, ctx.Target, ctx.Spec.Magnitude, ctx.Sink, key);
        }
    }

    public sealed class BlockExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.Block; } }

        public void Execute(EffectContext ctx)
        {
            CombatantState t = ctx.Target != null ? ctx.Target : ctx.Source;
            if (t == null) return;
            t.Block += ctx.Spec.Magnitude;
            ctx.Sink.Emit(new BlockGainedEvent(t.Id, ctx.Spec.Magnitude));
        }
    }

    public sealed class DrawExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.Draw; } }

        public void Execute(EffectContext ctx)
        {
            ctx.State.Draw(ctx.Sink, ctx.Spec.Magnitude);
        }
    }

    public sealed class HealExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.Heal; } }

        public void Execute(EffectContext ctx)
        {
            CombatantState t = ctx.Target != null ? ctx.Target : ctx.Source;
            if (t == null) return;
            t.Heal(ctx.Spec.Magnitude);
            ctx.Sink.Emit(new HealedEvent(t.Id, ctx.Spec.Magnitude));
        }
    }

    public sealed class ApplyStatusExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.ApplyStatus; } }

        public void Execute(EffectContext ctx)
        {
            CombatantState t = ctx.Target != null ? ctx.Target : ctx.Source;
            if (t == null || !ctx.Spec.HasStatus) return;
            t.AddStatus(ctx.Spec.Status, ctx.Spec.Magnitude);
            ctx.Sink.Emit(new StatusAppliedEvent(t.Id, ctx.Spec.Status, ctx.Spec.Magnitude));
        }
    }

    /// <summary>
    /// 事件类效果被放进战斗牌组时的显式拒绝器。
    /// 用"抛异常"而不是"静默忽略"——卡表配错必须在开发期立刻炸出来，不能悄悄少做一件事。
    /// </summary>
    public sealed class CombatForbiddenExecutor : IEffectExecutor
    {
        private readonly EffectKind _kind;
        private readonly string _message;

        public CombatForbiddenExecutor(EffectKind kind, string message)
        {
            _kind = kind;
            _message = message;
        }

        public EffectKind Kind { get { return _kind; } }

        public void Execute(EffectContext ctx)
        {
            throw new System.InvalidOperationException(_message + "（卡牌：" + (ctx.Card != null ? ctx.Card.DefId : "?") + "）");
        }
    }
}
