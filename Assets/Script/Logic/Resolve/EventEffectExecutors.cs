// L1 逻辑层 · 事件类效果执行器（纯 C#）
//
// 同一个 IEffectExecutor 接口，两张注册表，分工如下：
//   EffectExecutorRegistry.CreateDefault()      战斗用 —— Rest/Upgrade/GainRelic 注册的是**拒绝器**
//   EffectExecutorRegistry.CreateEventDefault() 事件用 —— 这里是真正的实现
//
// 【为什么不合并成一套执行器】
// 因为两者的"作用对象"根本不同：战斗里的 Heal 改的是 CombatantState，
// 事件里的 Rest 改的是 IRunState（跨战斗的局内血量）。
// 硬塞进一个类就得写 if (ctx.State != null) ... else ... —— 那正是"enum 只当 key、不写 switch"要避免的。
//
// 【加新效果 vs 加新内容】
//   加一种**新效果种类** → 写一个 IEffectExecutor 并在 CreateEventDefault 里多注册一行。
//   加一种**新事件卡 / 新节点** → 只加数据，本文件一个字不用动。
// 本文件目前是 Rest / Upgrade / GainRelic 三个 —— 宝箱、商店、神龛等等
// 仍然是靠"换个数值组合"表达，不需要新执行器。

namespace Yx3d.Logic
{
    /// <summary>
    /// 休息 / 通用回复：作用于**局内**血量（IRunState.PlayerHp），不是战斗内的 CombatantState。
    /// 宝箱补给、神龛祝福也都走它 —— 换个数值就是另一种内容，不需要新执行器。
    /// </summary>
    public sealed class RestExecutor : IEffectExecutor
    {
        /// <summary>局内玩家的固定 id。战斗内有 CombatState.Player.Id，事件层没有战斗，用这个常量。</summary>
        public const string PlayerId = "player";

        public EffectKind Kind { get { return EffectKind.Rest; } }

        public void Execute(EffectContext ctx)
        {
            IRunState run = ctx.Run;
            if (run == null) return;

            int before = run.PlayerHp;
            int after = before + ctx.Spec.Magnitude;

            if (after > run.PlayerMaxHp) after = run.PlayerMaxHp;

            // 【S71：扣血不致死】Magnitude 为负时这条效果是"付出代价"（开箱箱底的锈钉），
            // 不是伤害 —— 玩家在事件里既不能防御也不能预判，让它成为一种新的死法
            // 只会让人莫名其妙。最低留 1 点，"差点死掉"已经把话说完了。
            if (after < 1) after = 1;

            run.PlayerHp = after;

            // 只有真回了血才发事件 —— 满血休息不该刷一条"回复 0 点"，表现层也就不会闪一下空提示
            if (after > before) ctx.Sink.Emit(new HealedEvent(PlayerId, after - before));
        }
    }

    /// <summary>
    /// 升级：把牌组里**第一张**有升级版的牌，换成它的升级版。
    ///
    /// 本轮刻意不做到"选哪张牌升级"（那需要第二层卡牌选择 UI，会把这个最小闭环撑开一倍）。
    /// 语义上仍然是完整的：**打出升级卡 = 决定把这处营地用于强化**，选择已经发生。
    ///
    /// 幂等：升级版 id 自身没有升级版（UpgradedIntoId 为空），所以连打两次不会重复升同一张。
    /// 没有可升级的牌时**显式发一条 UpgradeDeclinedEvent**，不静默什么都不做
    /// —— 否则玩家会以为卡了。
    /// </summary>
    public sealed class UpgradeExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.Upgrade; } }

        public void Execute(EffectContext ctx)
        {
            IRunState run = ctx.Run;
            if (run == null || run.Deck == null || ctx.Library == null) return;

            // 【S31：从"自动升第一张"改成"挂起，等玩家选"】
            // 原先是 for 循环找到第一张能升的就升、然后 return —— 玩家**没有任何选择权**。
            // 尖塔里升级选哪张是核心决策之一（升关键牌还是升普通攻击），自动升等于把这层玩法删掉。
            //
            // 现在这里只做两件事：确认"有得升"，然后把挂起位立起来；
            // 由表现层弹选牌面板，玩家选完（或放弃）再落地。两个出口都会清挂起位，
            // 所以不存在"事件节点消耗了但升级没发生"的悬空状态。
            bool anyUpgradable = false;
            for (int i = 0; i < run.Deck.Count; i++)
            {
                CardSpec spec;
                if (!ctx.Library.TryGet(run.Deck[i], out spec)) continue;
                if (string.IsNullOrEmpty(spec.UpgradedIntoId)) continue;
                anyUpgradable = true;
                break;
            }

            if (!anyUpgradable)
            {
                ctx.Sink.Emit(new UpgradeDeclinedEvent("牌组里没有可升级的牌"));
                return;
            }

            run.PendingUpgrade = true;
        }
    }

    /// <summary>
    /// 获得遗物（S25）。Magnitude = 掉几件（0 当 1）。
    ///
    /// 【为什么整段逻辑不在这个类里】
    /// 同一件事还有一个调用方：一场战斗打赢之后按节点配置发遗物（CombatMode）。
    /// 那个调用方没有卡、没有 EffectContext，只有一个 EventSink。
    /// 把"抽取 → 授予 → 发事件"写在 RelicDrops.Grant 里，两边才不会各写一遍
    /// "池子空了也要发一条 Declined"这种容易只写一处的细节。
    ///
    /// 这个类因此只剩一件事：把效果配方翻译成那一次调用。
    /// </summary>
    public sealed class GainRelicExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.GainRelic; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Run == null) return;

            int count = ctx.Spec.Magnitude > 0 ? ctx.Spec.Magnitude : 1;
            RelicDrops.Grant(ctx.Run, count, ctx.Sink);
        }
    }

    /// <summary>
    /// 获得**指定的**一件遗物（S92）。遗物 id 在 <see cref="EffectSpec.Payload"/>。
    ///
    /// 【和 GainRelicExecutor 的分工】那个是"随机掉一件"，这个是"货架上写着名字的那一件"。
    /// 事件里卖诅咒遗物时必须是后者 —— 玩家点的那张卡上写着"血怒护符"，
    /// 结算却抽到"碎骨腰带"，那不叫随机，叫骗人。
    ///
    /// 【已经持有时怎么办】GrantRelic 返回 false ⇒ 发一条 Declined，不静默。
    /// 这种情况只有"内容把同一件遗物挂在两个事件上、玩家都买了"才会出现，
    /// 是内容错误，但它必须当场可见，而不是变成"点了一下，什么都没发生"。
    /// </summary>
    public sealed class GrantRelicByIdExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.GainRelicById; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Run == null) return;

            string id = ctx.Spec.Payload;
            if (string.IsNullOrEmpty(id))
            {
                if (ctx.Sink != null) ctx.Sink.Emit(new RelicDropDeclinedEvent("效果里没写遗物 id"));
                return;
            }

            // 【表和 id 必须对得上】表里没有这件 ⇒ 内容写错了。先报一条可读的，
            // 再交给 GrantRelic（它自己也会因为未知 id 抛异常 —— 让它抛，不要吞）。
            if (ctx.Run.RelicCatalog != null)
            {
                RelicSpec spec;
                if (!ctx.Run.RelicCatalog.TryGet(id, out spec))
                {
                    if (ctx.Sink != null) ctx.Sink.Emit(new RelicDropDeclinedEvent("遗物 id 不在表里：" + id));
                    return;
                }
            }

            if (!ctx.Run.GrantRelic(id))
            {
                if (ctx.Sink != null) ctx.Sink.Emit(new RelicDropDeclinedEvent("已经持有这件遗物：" + id));
                return;
            }

            if (ctx.Sink != null) ctx.Sink.Emit(new RelicGainedEvent(id, ctx.Run.Relics.Count));
        }
    }

    /// <summary>
    /// 获得金币（S72）。Magnitude = 金额。
    ///
    /// 【为什么走 GrantGold 而不是直接写 Gold += N】IRunState 上留着可写属性，
    /// 但 GrantGold 会顺手把负数夹到 0 并记 GoldClampCount ——
    /// 加钱和扣钱共用一条路径，才不会出现"扣成负数"这种只在一边判的漏洞。
    /// </summary>
    public sealed class GainGoldExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.GainGold; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Run == null) return;
            if (ctx.Spec.Magnitude <= 0) return;

            ctx.Run.GrantGold(ctx.Spec.Magnitude);
        }
    }

    /// <summary>
    /// 花费金币（S72）。Magnitude = 金额。
    ///
    /// 【买不起的选项根本不会出现在面板上】过滤发生在 CardChoiceContext.FixedListOptions
    /// （那里能同时看到"这张卡要多少钱"和"玩家有多少钱"）。
    /// 所以这里不需要再判余额 —— 真判了也只是一个永远不成立的 if。
    /// 但**仍然要夹 0**：选项是面板打开那一刻算的，中途有别的东西改金币的话，
    /// 这里不能把余额打成负数。
    /// </summary>
    public sealed class SpendGoldExecutor : IEffectExecutor
    {
        public EffectKind Kind { get { return EffectKind.SpendGold; } }

        public void Execute(EffectContext ctx)
        {
            if (ctx.Run == null) return;
            if (ctx.Spec.Magnitude <= 0) return;

            ctx.Run.GrantGold(-ctx.Spec.Magnitude);
        }
    }
}
