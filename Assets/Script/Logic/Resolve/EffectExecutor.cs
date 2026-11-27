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
            r.Register(new DamageFromMissingHandExecutor(damage));
            r.Register(new DamageFromOwnBlockExecutor(damage));
            r.Register(new DamageFromDiscardsExecutor(damage));
            r.Register(new ShuffleDiscardIntoDrawExecutor());
            r.Register(new RemoveBlockExecutor());
            r.Register(new CleanseExecutor());
            r.Register(new CombatForbiddenExecutor(EffectKind.Rest,
                "事件类效果 Rest 只能在事件类节点结算，不能在战斗内打出"));
            r.Register(new CombatForbiddenExecutor(EffectKind.Upgrade,
                "事件类效果 Upgrade 只能在事件类节点结算，不能在战斗内打出"));

            // 遗物同理：战斗中途掉一件遗物会变成"这一场打了一半才生效"，
            // 而战斗内的管线与钩子在 Enter 时就已经装配好了 —— 它掉进来也不会作用到本场，
            // 只会让"我明明捡到了，为什么没生效"成为一条没法解释的现象。
            r.Register(new CombatForbiddenExecutor(EffectKind.GainRelic,
                "遗物只能在事件类节点 / 战斗结算时获得，不能在战斗内打出"));
            r.Register(new CombatForbiddenExecutor(EffectKind.GainRelicById,
                "指定遗物只由事件面板发放，不能在战斗内打出"));

            // S72：金币的增减同样只属于事件层。战斗中掉钱会让"这一场打完给多少"变成两处来源，
            // 而且它和 CombatGoldReward 的结算时机会打架。
            r.Register(new CombatForbiddenExecutor(EffectKind.GainGold,
                "金币只能在事件类节点 / 战斗结算时获得，不能在战斗内打出"));
            r.Register(new CombatForbiddenExecutor(EffectKind.SpendGold,
                "花费金币只能在事件类节点结算，不能在战斗内打出"));

            // S114：代价牌（血誓）用的"失去生命"。战斗内结算 —— 它扣的就是当前这场的血。
            r.Register(new LoseHpExecutor());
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
            // S92：货架上"写着名字"的那一件（诅咒遗物事件用）。
            r.Register(new GrantRelicByIdExecutor());
            // S72：事件的"价签"两极 —— 拿血换钱、拿钱换别的。
            r.Register(new GainGoldExecutor());
            r.Register(new SpendGoldExecutor());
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

    /// <summary>
    /// 「手牌越少打得越疼」（S63）：伤害 = Magnitude + <see cref="PerMissingCard"/> × 缺少的手牌数。
    ///
    /// 【为什么是"缺几张"而不是"弃了几张"】弃牌是跨帧待办（PickFromHand 在本效果之后才完成），
    /// 结算伤害那一刻那张牌还在手上 —— 所以"弃了 N 张就加伤"在现有顺序里表达不出来。
    /// "手牌少"是此刻读得到的状态，于是它成了弃牌流唯一能安全表达的 payoff。
    ///
    /// 【为什么按"上限 − 当前"】上限会被遗物（宽口牌袋）改，用差值算才让天花板跟着上限走，
    /// 而不是写死一个"5 − 手牌数"。
    /// </summary>
    public sealed class DamageFromMissingHandExecutor : IEffectExecutor
    {
        /// <summary>每缺一张手牌加多少伤害。写成常量而不是参数：卡面文案要念得出来。</summary>
        public const int PerMissingCard = 3;

        private readonly IDamageService _damage;

        public DamageFromMissingHandExecutor(IDamageService damage) { _damage = damage; }

        public EffectKind Kind { get { return EffectKind.DamageFromMissingHand; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Target == null || ctx.Source == null || ctx.State == null) return;

            int missing = ctx.State.HandSize - ctx.State.Hand.Count;
            if (missing < 0) missing = 0;

            int amount = ctx.Spec.Magnitude + PerMissingCard * missing;

            string key = ctx.Card != null
                ? "dmgmiss:" + ctx.Source.Id + ">" + ctx.Target.Id + "#" + ctx.Card.Uid + ":" + ctx.EffectIndex
                : "dmgmiss:" + ctx.Source.Id + ">" + ctx.Target.Id + ":" + ctx.EffectIndex;

            _damage.Apply(ctx.Source, ctx.Target, amount, ctx.Sink, key, ctx.State);
        }
    }

    /// <summary>
    /// 「盾击」（S103）：伤害 = 当前护甲 × <see cref="PerBlockPoint"/> + Magnitude，然后清空护甲。
    ///
    /// 【为什么先结算伤害、再清护甲】伤害管线内部会读攻方的状态（力量、易伤、遗物加成）。
    /// 把护甲清零放在前面，等于在管线运行途中改攻方数据 —— 现在没事，
    /// 但以后任何一条"按护甲加成"的规则都会读到 0。顺序上的安全成本为零，就没有理由不写对。
    ///
    /// 【护甲为 0 时怎么办】照常打出（它是 0 费牌），伤害就是 Magnitude。
    /// 不做"没护甲不许打"的拒绝 —— 那会让玩家在关键时刻点不动牌，而理由还得自己猜。
    /// </summary>
    public sealed class DamageFromOwnBlockExecutor : IEffectExecutor
    {
        /// <summary>每点护甲折多少伤害。写成常量：卡面文案要念得出来。</summary>
        public const int PerBlockPoint = 1;

        private readonly IDamageService _damage;

        public DamageFromOwnBlockExecutor(IDamageService damage) { _damage = damage; }

        public EffectKind Kind { get { return EffectKind.DamageFromOwnBlock; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Target == null || ctx.Source == null || ctx.State == null) return;

            int block = ctx.Source.Block > 0 ? ctx.Source.Block : 0;
            int amount = block * PerBlockPoint + ctx.Spec.Magnitude;
            if (amount <= 0) return;

            string key = ctx.Card != null
                ? "dmgblock:" + ctx.Source.Id + ">" + ctx.Target.Id + "#" + ctx.Card.Uid + ":" + ctx.EffectIndex
                : "dmgblock:" + ctx.Source.Id + ">" + ctx.Target.Id + ":" + ctx.EffectIndex;

            // 伤害先落地，护甲后清 —— 见类注释。
            _damage.Apply(ctx.Source, ctx.Target, amount, ctx.Sink, key, ctx.State);
            ctx.Source.Block = 0;
        }
    }

    /// <summary>
    /// 「清空弹匣」（S103）：伤害 = Magnitude + <see cref="PerDiscard"/> × 本回合已弃的牌数。
    ///
    /// 【读的是"此前已弃"，不含这张牌自己】本效果结算时，这张牌还没离开手牌，
    /// 所以它永远不计入自己 —— 这既符合直觉（我不会因为要打出它而算一次弃牌），
    /// 也避免了"打出去的瞬间数字自己跳一下"的观感问题。
    /// </summary>
    public sealed class DamageFromDiscardsExecutor : IEffectExecutor
    {
        /// <summary>每弃一张加多少伤害。</summary>
        public const int PerDiscard = 4;

        private readonly IDamageService _damage;

        public DamageFromDiscardsExecutor(IDamageService damage) { _damage = damage; }

        public EffectKind Kind { get { return EffectKind.DamageFromDiscards; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Target == null || ctx.Source == null || ctx.State == null) return;

            int discards = ctx.State.DiscardsThisTurn;
            if (discards < 0) discards = 0;

            int amount = ctx.Spec.Magnitude + PerDiscard * discards;
            if (amount <= 0) return;

            string key = ctx.Card != null
                ? "dmgdisc:" + ctx.Source.Id + ">" + ctx.Target.Id + "#" + ctx.Card.Uid + ":" + ctx.EffectIndex
                : "dmgdisc:" + ctx.Source.Id + ">" + ctx.Target.Id + ":" + ctx.EffectIndex;

            _damage.Apply(ctx.Source, ctx.Target, amount, ctx.Sink, key, ctx.State);
        }
    }

    /// <summary>
    /// 「把弃牌堆洗回抽牌堆」（S65）。不产生伤害/状态，只改两个牌堆的内容。
    /// </summary>
    public sealed class ShuffleDiscardIntoDrawExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.ShuffleDiscardIntoDraw; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.State == null) return;
            ctx.State.ShuffleDiscardIntoDraw(ctx.Sink);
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

    /// <summary>
    /// 破甲：把目标护甲清零。护甲本来就是 0 时什么都不做（不发事件，避免界面闪一个 0）。
    /// </summary>
    public sealed class RemoveBlockExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.RemoveBlock; } }

        public void Execute(EffectContext ctx)
        {
            CombatantState t = ctx.Target != null ? ctx.Target : ctx.Source;
            if (t == null) return;

            int had = t.Block;
            if (had <= 0) return;

            t.Block = 0;
            if (ctx.Sink != null) ctx.Sink.Emit(new BlockLostEvent(t.Id, had));
        }
    }

    /// <summary>
    /// 净化：移除**负面**状态（虚弱 / 易伤 / 延迟）。
    /// 只清这三类 —— 力量、荆棘、加固属于玩家攒出来的资产，不该被一张"净化"抹掉。
    /// </summary>
    public sealed class CleanseExecutor : IEffectExecutor
    {
        private static readonly StatusKind[] Negative =
        {
            StatusKind.Weak, StatusKind.Vulnerable, StatusKind.Deferred,
        };

        public EffectKind Kind { get { return EffectKind.Cleanse; } }

        public void Execute(EffectContext ctx)
        {
            CombatantState t = ctx.Target != null ? ctx.Target : ctx.Source;
            if (t == null) return;

            for (int i = 0; i < Negative.Length; i++)
            {
                int stacks = t.GetStatus(Negative[i]);
                if (stacks <= 0) continue;

                t.SetStatus(Negative[i], 0);
                if (ctx.Sink != null) ctx.Sink.Emit(new StatusCleansedEvent(t.Id, Negative[i], stacks));
            }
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
    /// 失去生命（S114）：付代价，不经过护甲、不触发伤害钩子。
    ///
    /// 【为什么最低留 1 点】和事件里的扣血同一条规矩：付代价不该变成一种新的死法。
    /// 玩家为了 3 点力量把自己打死，事后只会觉得"这游戏在坑我"。
    /// </summary>
    public sealed class LoseHpExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.LoseHp; } }

        public void Execute(EffectContext ctx)
        {
            CombatantState t = ctx.Source;
            if (t == null || ctx.Spec.Magnitude <= 0) return;

            int before = t.Hp;
            int after = before - ctx.Spec.Magnitude;
            if (after < 1) after = 1;
            if (after == before) return;

            t.Hp = after;

            // 发"伤害"事件而不是自造一个新事件：表现层已经会为它飘一个红字，
            // 而这里的语义（这个人掉了 N 点血）与表现层需要知道的完全一致。
            ctx.Sink.Emit(new DamageDealtEvent(t.Id, t.Id, before - after, 0, false));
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
