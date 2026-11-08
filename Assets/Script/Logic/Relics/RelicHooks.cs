// L1 逻辑层 · 遗物用到的具体钩子（纯 C#）
//
// 【为什么这些类放在逻辑层，而不是放在遗物表里写成 lambda】
// 钩子是"每次伤害都跑"的代码。写成 lambda 能跑，但没法单测、没法在日志里看出是谁改的数，
// 也没法复用（"反伤"这件遗物和将来"反伤"这个状态是同一个东西）。
// 表里只负责把 id 与参数对到这里的具体类 —— 和卡牌表把 EffectKind ⨯ 数值对到 EffectExecutor 是同一个分工。
//
// 【三个 Order 的来处（改之前先看这里）】
//   PreBlock  100 力量 → 150 遗物加成 → 200 易伤 → 300 虚弱
//   AfterApply 100 反伤
// 遗物一律占**间隙**。把"你造成的伤害 +25%"写成 250 就成了"先被易伤放大、再乘 1.25"，
// 数值上恰好等价（乘法可交换），但一旦将来出现"加区遗物"（+3 伤害）就不再等价 ——
// 这就是为什么它必须是常量 150，而不是"随便找个空位"。

using System;

namespace Yx3d.Logic
{
    /// <summary>
    /// 「战斗开始获得 X 点护甲」。
    ///
    /// 时机的坑写在 <see cref="ICombatHook"/> 上：它跑在第一回合**清甲之后**，
    /// 所以这里直接加就留得住。若哪天有人把钩子的调用点挪回 BeginCombat，
    /// 这件遗物会安静地什么都不做 —— 那正是场景 W 里 W5 要钉的东西。
    /// </summary>
    public sealed class CombatStartBlockHook : ICombatHook
    {
        private readonly int _amount;

        public CombatStartBlockHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "护甲必须为正：" + amount);
            _amount = amount;
        }

        public void OnCombatBegin(CombatState state, EventSink sink)
        {
            if (state == null) return;
            state.Player.Block += _amount;
        }
    }

    /// <summary>
    /// 「你造成的伤害 +X%」。挂在 PreBlock 的 150（力量之后、易伤之前）。
    ///
    /// 【只看来源是不是玩家】敌人的攻击也走同一条管线（管线不认识阵营），
    /// 不判这一下就会让敌人打你也多 25%。
    /// </summary>
    public sealed class PlayerDamageBonusHook : IDamageHook
    {
        public const int HookOrder = 150;

        private readonly int _percent;

        public PlayerDamageBonusHook(int percent)
        {
            if (percent <= 0) throw new ArgumentOutOfRangeException("percent", "加成百分比必须为正：" + percent);
            _percent = percent;
        }

        public DamageStage Stage { get { return DamageStage.PreBlock; } }
        public int Order { get { return HookOrder; } }

        public void Apply(DamageContext ctx)
        {
            if (ctx.Source == null || !ctx.Source.IsPlayer) return;
            ctx.Amount = DamageMath.MulPercent(ctx.Amount, 100 + _percent);
        }
    }

    /// <summary>
    /// 「受到攻击后，对攻击者造成 X 点伤害」（反伤）。
    ///
    /// 【为什么在 AfterApply】它要读 ctx.Dealt —— 真正扣到血上的量。放 PostBlock 读到的是 0。
    /// 【为什么护甲全挡掉时不反伤】`Dealt > 0` 才反。这样"这回合我用护甲吃满了"是一条明确规则，
    /// 而不是"好像反了好像没反"。
    /// 【为什么用 ApplyDirect】这个数已经定了（就是 X 点）。再进管线会被力量 / 易伤二次加工，
    /// 表现为"写 3 点实际打 5 点"，且会递归触发反伤。
    /// </summary>
    public sealed class ThornHook : IDamageHook
    {
        private readonly int _amount;

        public ThornHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "反伤必须为正：" + amount);
            _amount = amount;
        }

        public DamageStage Stage { get { return DamageStage.AfterApply; } }
        public int Order { get { return 100; } }

        public void Apply(DamageContext ctx)
        {
            if (!ctx.Target.IsPlayer) return;
            if (ctx.Source == null || ctx.Source.IsPlayer) return;
            if (ctx.Dealt <= 0) return;
            if (ctx.State == null || ctx.State.Damage == null) return;

            string key = string.IsNullOrEmpty(ctx.DedupeKey) ? "thorn" : ctx.DedupeKey + "#thorn";
            ctx.State.Damage.ApplyDirect(ctx.Source, _amount, ctx.Sink, key);
        }
    }
}
