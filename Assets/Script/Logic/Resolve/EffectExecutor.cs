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

        /// <summary>事件类结算时的局内数据面（战斗结算时为 null）。</summary>
        public IRunState Run;

        /// <summary>卡库。升级效果要用它查"这张牌的升级版是谁"。</summary>
        public ICardLibrary Library;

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
            r.Register(new GainEnergyExecutor());
            r.Register(new DamageFromBlockExecutor(damage));
            r.Register(new CombatForbiddenExecutor(EffectKind.Rest,
                "事件类效果 Rest 只能在事件类节点结算，不能在战斗内打出"));
            r.Register(new CombatForbiddenExecutor(EffectKind.Upgrade,
                "事件类效果 Upgrade 只能在事件类节点结算，不能在战斗内打出"));

            // 遗物同理：战斗中途掉一件遗物会变成"这一场打了一半才生效"，
            // 而战斗内的管线与钩子在 Enter 时就已经装配好了 —— 它掉进来也不会作用到本场，
            // 只会让"我明明捡到了，为什么没生效"成为一条没法解释的现象。
            r.Register(new CombatForbiddenExecutor(EffectKind.GainRelic,
                "遗物只能在事件类节点 / 战斗结算时获得，不能在战斗内打出"));
            return r;
        }

        /// <summary>
        /// 事件类节点用的执行器表。与 CreateDefault 的差别只有"注册谁"：
        /// 战斗表里 Rest/Upgrade 是拒绝器，这里才是真正的实现。
        /// 接口与 EffectContext 完全共用 —— 所以加一种**新效果种类**只有这里要多一行，
        /// 而加一种**新事件卡/新节点**一个字都不用改（换数值组合即可）。
        /// </summary>
        public static EffectExecutorRegistry CreateEventDefault()
        {
            EffectExecutorRegistry r = new EffectExecutorRegistry();
            r.Register(new RestExecutor());
            r.Register(new UpgradeExecutor());
            r.Register(new GainRelicExecutor());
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
            _damage.Apply(ctx.Source, ctx.Target, ctx.Spec.Magnitude, ctx.Sink, key, ctx.State);
        }
    }

    /// <summary>
    /// 按护甲算伤害（S33）：max(自身当前护甲 / 2, 保底值)。
    ///
    /// 【为什么要保底】不保底的话，这个敌人在护甲被破的那回合就等于"空过"——
    /// 玩家会发现"把它的甲打掉就安全了"，于是这个机制从"威胁"退化成"解谜".
    /// 保底 9 点让它始终是个威胁，破甲只能减轻、不能消除。
    /// </summary>
    public sealed class DamageFromBlockExecutor : IEffectExecutor
    {
        private readonly IDamageService _damage;

        public DamageFromBlockExecutor(IDamageService damage) { _damage = damage; }

        public EffectKind Kind { get { return EffectKind.DamageFromBlock; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Target == null || ctx.Source == null) return;

            int half = ctx.Source.Block / 2;
            int amount = half > ctx.Spec.Magnitude ? half : ctx.Spec.Magnitude;

            string key = ctx.Card != null
                ? "dmgblk:" + ctx.Source.Id + ">" + ctx.Target.Id + "#" + ctx.Card.Uid + ":" + ctx.EffectIndex
                : "dmgblk:" + ctx.Source.Id + ">" + ctx.Target.Id + ":" + ctx.EffectIndex;

            _damage.Apply(ctx.Source, ctx.Target, amount, ctx.Sink, key, ctx.State);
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
    /// 获得能量（S7 新增，随"战斗奖励"一起落地）。
    ///
    /// 【为什么是独立的 EffectKind 而不是塞进别的执行器】
    /// 它作用的既不是参战者（血/护甲/状态）也不是牌堆（抽牌），而是**本回合的可用能量**。
    /// 这三种东西在 CombatState 上是三个不同的字段 —— 硬合成一个执行器，
    /// 里面的 if 会越加越多，最后变成"一个执行器管所有东西"。
    ///
    /// 【数值保护】同一次出牌里 Magnitude 是静态配置，不叠乘区，所以这里不做钳制。
    /// 但**不做负值**：负能量会让"能量不足"的判断永远成立，把玩家锁死。
    /// </summary>
    public sealed class GainEnergyExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.GainEnergy; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.State == null || ctx.Spec.Magnitude <= 0) return;

            ctx.State.Energy += ctx.Spec.Magnitude;
            ctx.Sink.Emit(new EnergyGainedEvent(ctx.State.Player.Id, ctx.Spec.Magnitude));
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
