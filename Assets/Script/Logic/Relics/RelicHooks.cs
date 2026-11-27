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
    /// 「战斗开始时抽 N 张牌」。
    ///
    /// 【为什么走 CombatHook 而不是 Setup】抽牌是"每场战斗一次"的动作，不是整局一次；
    /// Setup 在开局算数值，那时连战斗都没开始，抽出来的牌无处可去。
    /// </summary>
    public sealed class CombatStartDrawHook : ICombatHook
    {
        private readonly int _amount;

        public CombatStartDrawHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "抽牌数必须为正：" + amount);
            _amount = amount;
        }

        public void OnCombatBegin(CombatState state, EventSink sink)
        {
            if (state == null) return;
            state.Draw(sink, _amount);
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
    /// 「战斗开始时获得 N 层荆棘」。参数 = 层数。
    ///
    /// 【为什么只放状态，不自己判反伤】反伤的判定只该有一份，就是标准管线里的 ThornsHook。
    /// 以前遗物自带一套（要求 `Dealt > 0`，护甲全挡住就不反），敌人身上的荆棘状态是另一套
    /// （被攻击就反、护甲全挡也扎）。同一件事两种规则，玩家无法判断"为什么这次反了那次没反"，
    /// 而且"堆满甲"会变成荆棘的完全免疫。
    /// 现在遗物的职责只有一句：**开场把层数放进去**，之后和敌人身上的荆棘走同一条规则。
    ///
    /// 【为什么不衰减】状态表里 Thorns 不衰减（StatusCatalog），否则最优解变成
    /// "挂着防御等它掉层"。这一层风险由"层数来源固定"控制，而不是靠衰减。
    /// </summary>
    public sealed class CombatStartThornsHook : ICombatHook
    {
        private readonly int _amount;

        public CombatStartThornsHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "荆棘层数必须为正：" + amount);
            _amount = amount;
        }

        public void OnCombatBegin(CombatState state, EventSink sink)
        {
            if (state == null) return;
            state.Player.AddStatus(StatusKind.Thorns, _amount);
        }
    }

    /// <summary>
    /// 「战斗开始时，所有敌人获得 N 层虚弱」。
    ///
    /// 【为什么作用在状态上，而不是直接削敌人的伤害】虚弱是已有乘区（×0.75），
    /// 走同一条路意味着：它和敌人自己挂的虚弱叠加、和易伤互相独立、衰减规则也只有一份。
    /// "遗物直接改敌人数值"会变成第三条规则，而且下一个 bug 就会出在这里。
    ///
    /// 【为什么是"所有敌人"】本作一场通常 1~2 只。做"单体"就需要玩家选目标，
    /// 而战斗开始那一刻**还没有目标选择这个交互**（那要跨帧等待，见手牌选取机制）。
    /// </summary>
    public sealed class CombatStartWeakAllHook : ICombatHook
    {
        private readonly int _amount;

        public CombatStartWeakAllHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "虚弱层数必须为正：" + amount);
            _amount = amount;
        }

        public void OnCombatBegin(CombatState state, EventSink sink)
        {
            if (state == null) return;

            for (int i = 0; i < state.Enemies.Count; i++)
            {
                CombatantState enemy = state.Enemies[i];
                if (enemy == null || !enemy.IsAlive) continue;
                enemy.AddStatus(StatusKind.Weak, _amount);
            }
        }
    }

    /// <summary>
    /// 「战斗开始时，自己获得 N 层力量」。
    ///
    /// 力量不衰减（StatusCatalog），所以这是"整场有效"的增益 —— 但它**每场都从零开始**，
    /// 不跨战斗累积。这一点必须钉住：写成 RunStats 的话会变成"打一场长一截攻击"。
    /// </summary>
    public sealed class CombatStartStrengthHook : ICombatHook
    {
        private readonly int _amount;

        public CombatStartStrengthHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "力量层数必须为正：" + amount);
            _amount = amount;
        }

        public void OnCombatBegin(CombatState state, EventSink sink)
        {
            if (state == null) return;
            state.Player.AddStatus(StatusKind.Strength, _amount);
        }
    }

    // ————————————————————————————————————————————————
    //  S92：诅咒遗物需要的两个新时机
    //
    //  【为什么不开在 ICombatHook 上】那个接口只有一个 OnCombatBegin，六件现有遗物都实现了它。
    //  往里加一个方法，等于让六件跟"每回合结束"毫无关系的遗物各写一个空实现 ——
    //  空实现是最糟的文档：读代码的人分不清"这里不需要"和"这里忘了写"。
    //  所以新时机各开一个接口，谁需要谁实现，装配时按接口分桶。
    // ————————————————————————————————————————————————

    /// <summary>
    /// 玩家回合结束时跑一次（在 TurnEnded 事件之后、弃手牌之后）。
    ///
    /// 【时机 = 玩家按结束回合那一刻，不是"敌人打完"之后】"每回合结束"在玩家的心智模型里
    /// 是"我这一轮做完了"；放在敌人行动之后会让"我掉血"和"敌人打我"混在一起，读不出因果。
    /// </summary>
    public interface ITurnEndHook
    {
        void OnTurnEnd(CombatState state, EventSink sink);
    }

    /// <summary>
    /// 一场战斗彻底结束时跑一次，**可以改一整局的数据**（所以拿得到 IRunState）。
    ///
    /// 【为什么不能做成 ICombatHook】战斗钩子拿不到 Run —— 它们只该改这一场。
    /// "最大生命上限 −1"是**跨战斗**的持久代价，必须走这条时机。
    /// 【为什么不做成 Setup 修正器】Setup 是纯函数，每次重算属性都会重跑一遍；
    /// 而"每打一场 −1"是累积的，写成修正器会变成"重算几次就扣几次"。
    /// </summary>
    public interface ICombatEndHook
    {
        void OnCombatEnd(CombatState state, IRunState run);
    }

    /// <summary>
    /// 「每回合结束失去 N 点生命」（S92 血怒护符的代价）。
    ///
    /// 【不致死】扣到 1 就停 —— 和事件扣血同一条规则（见 RestExecutor 的注释）。
    /// 自己的遗物把自己耗死，是玩家**无法归因**的死法：他只会看到血条一格格掉，
    /// 而最后一格是"我明明还有 2 点血"。要让人心疼，不要让人困惑。
    /// </summary>
    public sealed class TurnEndLoseHpHook : ITurnEndHook
    {
        public const string SourceId = "relic";

        private readonly int _amount;

        public TurnEndLoseHpHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "失去的生命必须为正：" + amount);
            _amount = amount;
        }

        public void OnTurnEnd(CombatState state, EventSink sink)
        {
            if (state == null || state.Player == null) return;

            CombatantState p = state.Player;
            if (p.IsDead) return;

            int before = p.Hp;
            int after = before - _amount;
            if (after < 1) after = 1;
            if (after == before) return;          // 已经 1 血：不再刷一条"扣 0 点"

            p.Hp = after;

            // 【必须发事件】HUD 的血量是"读事件累加"出来的（PlayerHudView 的 readout），
            // 直接改 Hp 而不发事件，玩家看到的血条会比真实血量多 N 点，直到下一场重置。
            if (sink != null) sink.Emit(new DamageDealtEvent(SourceId, p.Id, before - after, 0, false));
        }
    }

    /// <summary>「每回合结束获得 N 层力量」（S92 血怒护符的收益）。力量不衰减，会一直叠。</summary>
    public sealed class TurnEndGainStrengthHook : ITurnEndHook
    {
        private readonly int _amount;

        public TurnEndGainStrengthHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "力量必须为正：" + amount);
            _amount = amount;
        }

        public void OnTurnEnd(CombatState state, EventSink sink)
        {
            if (state == null || state.Player == null) return;
            if (state.Player.IsDead) return;

            state.Player.AddStatus(StatusKind.Strength, _amount);
            if (sink != null) sink.Emit(new StatusAppliedEvent(state.Player.Id, StatusKind.Strength, _amount));
        }
    }

    /// <summary>
    /// 「战斗开始时回复 N 点生命」（S92 余烬之心的收益）。
    ///
    /// 【为什么这是战斗钩子而不是事件效果】它每场都要发生，而且发生时机是"这一场刚刚开始"。
    /// 走 Rest 那套（改 IRunState）在战斗里拿不到 Run；走 Setup 又会变成"开局一次性"。
    /// 注意它和"战斗开始时获得护甲"同一个时机：第一回合清甲之后、抽牌之前 —— 那时血量已经就位。
    /// </summary>
    public sealed class CombatStartHealHook : ICombatHook
    {
        private readonly int _amount;

        public CombatStartHealHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "治疗量必须为正：" + amount);
            _amount = amount;
        }

        public void OnCombatBegin(CombatState state, EventSink sink)
        {
            if (state == null || state.Player == null) return;

            CombatantState p = state.Player;
            int before = p.Hp;
            p.Heal(_amount);                      // Heal 自带夹上限
            int healed = p.Hp - before;

            if (healed > 0 && sink != null) sink.Emit(new HealedEvent(p.Id, healed));
        }
    }

    /// <summary>
    /// 「战斗结束时最大生命上限 −N」（S92 余烬之心的代价）。
    ///
    /// 【走 ReduceMaxHp 而不是直接写 PlayerMaxHp】上限是派生值（基值 + 遗物修正），
    /// 直接写会在下一次 RecalculateStats 时被抹掉 —— 表现是"扣了上限，过一会儿又变回来"。
    /// </summary>
    public sealed class CombatEndLoseMaxHpHook : ICombatEndHook
    {
        private readonly int _amount;

        public CombatEndLoseMaxHpHook(int amount)
        {
            if (amount <= 0) throw new ArgumentOutOfRangeException("amount", "上限代价必须为正：" + amount);
            _amount = amount;
        }

        public void OnCombatEnd(CombatState state, IRunState run)
        {
            if (run == null) return;
            run.ReduceMaxHp(_amount);
        }
    }
}
