// L1 逻辑层 · 遗物掉落（纯 C#）
//
// 三处用了同一个抽取口：开局随机两件、宝箱开出一件、打掉 boss 再给一件。
//
// 【为什么三处不能各写一遍"从表里挑一件没持有的"】
// 因为那个"候选"的定义里有一个成员特别容易漏：IsIntrinsic（角色特性）。
// 它不是靠随机给的，而是由角色表直接塞进背包的。漏掉这条过滤不会报错，
// 只会表现为"某局开局莫名其妙多了一件角色专属遗物"，而且只在特定种子下出现。
// 所以候选的定义只写在这里一份（IsCandidate），谁要抽都得路过它。
//
// 【为什么不在这里判断"掉几件"】
// 件数是内容（卡牌效果里的 Magnitude / 节点上的 RewardRelicCount），
// 本类只回答"掉哪一件"。把它写死成"一次一件"就等于把内容塞进工具类。
//
// 【为什么是 Shuffle 后取前 N，而不是"随机 index 然后 RemoveAt"】
// 两者分布一样，但 Shuffle 与开局抽取是同一套实现 —— 同一份代码只该有一种写法，
// 否则将来调分布（比如加权）时必然只改一处，另一处悄悄变成另一种概率。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public static class RelicDrops
    {
        /// <summary>
        /// 这件遗物能不能掉给"已持有 owned 的玩家"。
        ///
        /// 两条排除：角色特性（不该被抽到）、已持有（重复拾取会变成"打开了但什么都没发生"）。
        /// </summary>
        public static bool IsCandidate(RelicSpec spec, IList<string> owned, bool allowBossOnly = false)
        {
            if (spec == null) return false;
            if (spec.IsIntrinsic) return false;
            if (!spec.Droppable) return false;     // S92：诅咒遗物只从事件里买
            // S134：Boss 专属遗物不进普通随机池 —— 它们的强度是"整局放大器"级别，
            // 第 1 层宝箱就开出来等于把难度曲线抹平。
            if (spec.BossOnly && !allowBossOnly) return false;
            if (owned == null) return true;

            for (int i = 0; i < owned.Count; i++)
            {
                if (owned[i] == spec.Id) return false;
            }
            return true;
        }

        /// <summary>还能掉出来几件。0 = 池子已经空了，调用方应当明说而不是静默。</summary>
        public static int Remaining(IRelicCatalog catalog, IList<string> owned)
        {
            if (catalog == null) return 0;

            int n = 0;
            IReadOnlyList<RelicSpec> all = catalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (IsCandidate(all[i], owned)) n++;
            }
            return n;
        }

        /// <summary>
        /// 抽 <paramref name="count"/> 件互不重复的遗物（不足就有几件给几件）。
        /// 返回的是 id 列表，**不做任何授予动作** —— 授予要经过 IRunState，那是 Run 的事。
        ///
        /// <paramref name="rng"/> 为 null 时按表序取（调试用）；正常路径永远传局内种子化随机源。
        /// </summary>
        public static List<string> Roll(IRelicCatalog catalog, IList<string> owned, Rng rng, int count,
                                        bool allowBossOnly = false)
        {
            List<string> picked = new List<string>();
            if (catalog == null || count <= 0) return picked;

            // 【Boss 掉落优先给 Boss 池】不是"允许抽到 Boss 件"，而是"先抽它，抽完才轮到普通件"。
            // 否则 Boss 战和普通宝箱的期望完全一样，那个门槛就白设了。
            List<string> bossPool = new List<string>();
            List<string> normalPool = new List<string>();

            IReadOnlyList<RelicSpec> all = catalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (!IsCandidate(all[i], owned, allowBossOnly)) continue;
                if (all[i].BossOnly) bossPool.Add(all[i].Id);
                else normalPool.Add(all[i].Id);
            }

            if (rng != null)
            {
                rng.Shuffle(bossPool);
                rng.Shuffle(normalPool);
            }

            int takeBoss = System.Math.Min(count, bossPool.Count);
            for (int i = 0; i < takeBoss; i++) picked.Add(bossPool[i]);

            int remain = count - picked.Count;
            if (remain > 0)
            {
                int takeNormal = System.Math.Min(remain, normalPool.Count);
                for (int i = 0; i < takeNormal; i++) picked.Add(normalPool[i]);
            }

            return picked;
        }

        /// <summary>抽一件。没有候选时返回 null（调用方据此发"没掉出东西"的事件）。</summary>
        public static string Pick(IRelicCatalog catalog, IList<string> owned, Rng rng,
                                  bool allowBossOnly = false)
        {
            List<string> one = Roll(catalog, owned, rng, 1, allowBossOnly);
            return one.Count > 0 ? one[0] : null;
        }

        /// <summary>
        /// 抽并授予 <paramref name="count"/> 件，把过程写进 <paramref name="sink"/>。
        /// 返回实际掉了几件（池子空了就会小于 count）。
        ///
        /// 【为什么"抽取 + 授予 + 发事件"要合成一个函数】
        /// 它有两个调用方，长相完全不同：一张卡的效果（GainRelicExecutor）、
        /// 一场战斗结束时的节点奖励（CombatMode）。两处各写一遍循环的话，
        /// "池子空了要发 Declined 事件"这条必然只写一处 —— 另一处就是静默。
        ///
        /// 【池子空了要显式发事件】同 UpgradeDeclinedEvent 的理由：
        /// 静默会让玩家以为卡了，也让回归断言无从下手。
        /// </summary>
        public static int Grant(IRunState run, int count, EventSink sink, bool allowBossOnly = false)
        {
            if (run == null || count <= 0) return 0;

            if (run.RelicCatalog == null)
            {
                if (sink != null) sink.Emit(new RelicDropDeclinedEvent("局内没有装配遗物表"));
                return 0;
            }

            int got = 0;
            for (int i = 0; i < count; i++)
            {
                string id = Pick(run.RelicCatalog, run.Relics, run.Rng, allowBossOnly);
                if (string.IsNullOrEmpty(id)) break;

                // Pick 已经排除了已持有的，走到这里的 false 只可能是并发/被改动 —— 停手而不是硬塞
                if (!run.GrantRelic(id)) break;

                got++;
                if (sink != null) sink.Emit(new RelicGainedEvent(id, run.Relics.Count));
            }

            if (got < count && sink != null)
            {
                sink.Emit(new RelicDropDeclinedEvent("可掉落的遗物已经全部持有（还差 "
                                                     + (count - got) + " 件发不出来）"));
            }

            return got;
        }
    }
}
