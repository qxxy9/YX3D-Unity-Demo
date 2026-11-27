// L3 编排层 · 卡牌化选择的上下文（纯 C#）
//
// 这是本作核心差异（"所有选项都用打出卡牌表达"）的数据面。
// 生命周期 = 一次模态（进节点创建、选完丢弃），所以单独一个 Context，不塞进 RunContext。
//
// 为什么不并进 CombatContext：
//   一场战斗 —— 有回合、有能量、有敌人、有牌堆
//   一次选择 —— 没有回合、没有能量、没有敌人，只有 N 张选项卡
// 硬塞成一种，下面的战斗逻辑就得处处判"这是不是在选择"。
//
// 【三个消费者共用本类，差异只有"选项从哪来"和"选中后去哪"】
//   休息处 / 宝箱   固定列表 + 结算效果
//   问号事件        卡池 roll + 结算效果
//   战斗奖励        卡池 roll + 收进牌库
//   局内发现        卡池 roll + 收进手牌
// 所以本类只负责"把选项卡摆好"，去向由每个 CardOption 自己带着。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public sealed class CardChoiceContext
    {
        public bool Active;

        /// <summary>选项从哪来。决定权在生产者，本类只记录事实（用于日志与断言）。</summary>
        public CardOptionSource Source;

        /// <summary>事件流里的来源名。事件节点用它的节点 id，卡池用 CardPool.Source*。</summary>
        public string SourceLabel;

        /// <summary>场景里的那个节点（消耗标记按它记）。奖励/发现为 null。</summary>
        public string MapNodeId;

        /// <summary>事件定义 id（标题/描述来自它）。与 MapNodeId 是两个不同的东西，见 CardChoicePayload。</summary>
        public string EventDefId;

        /// <summary>卡池 id（Source = CardPool 时）。</summary>
        public string PoolId;

        public string Title;
        public string Description;

        /// <summary>本次抛给玩家的选项卡。顺序即显示顺序。每项自带目标去向。</summary>
        public readonly List<CardOption> Options = new List<CardOption>();

        /// <summary>
        /// Options 里那些牌本身，同序投影。
        ///
        /// 【为什么留一份投影而不是两处各建一遍】
        /// 手牌容器只该认识"一串牌"，不该认识"选项"这个概念（它还同时显示战斗手牌）。
        /// Project 在 Fill 那一趟里同步重建 —— 只有一个地方写它，不会出现两份事实。
        /// </summary>
        private readonly List<CardInstance> _optionCards = new List<CardInstance>();

        public IReadOnlyList<CardInstance> OptionCards { get { return _optionCards; } }

        /// <summary>本次选择的结果（CardSpec.Id）。null = 还没选。</summary>
        public string ResolvedCardId;

        /// <summary>本局一共做过几次卡牌化选择。</summary>
        public int ChoiceCount;

        /// <summary>出错原因（节点 id 配错 / 池为空 / 此刻不允许打这类牌）。表现层直接显示，不依赖日志系统。</summary>
        public string LastError;

        /// <summary>
        /// 历史事件流水。**跨节点保留**（Begin 不清空）——
        /// 这样表现层能显示"刚才那次选了什么"，测试也能扫全局。
        /// </summary>
        public readonly List<IGameEvent> History = new List<IGameEvent>();

        // ————————————————————————————————————————————————
        //  两条入口
        // ————————————————————————————————————————————————

        /// <summary>
        /// 事件节点。选项可能来自节点的固定列表，也可能来自节点引用的池（问号事件）。
        /// 两者都填 = 配错，报可见错误 —— 不悄悄挑一个。
        /// </summary>
        /// <param name="availableGold">
        /// 玩家当前金币；-1 = 不做"付得起"检查（测试与旧调用方）。
        /// 【为什么在这里判】"付不起"是**选项的前置条件**，不是结算时的失败 ——
        /// 面板是点一下就生效、不能撤销的，让玩家点完才知道钱不够是最差的时序。
        /// </param>
        public void BeginEvent(EventNodeSpec spec, string mapNodeId,
                               ICardLibrary library, ICardPoolCatalog pools, Rng rng,
                               int availableGold = -1)
        {
            BeginOffer();
            Source = CardOptionSource.EventNode;
            SourceLabel = mapNodeId;
            MapNodeId = mapNodeId;
            EventDefId = spec != null ? spec.Id : null;
            Title = spec != null ? spec.Title : null;
            Description = spec != null ? spec.Description : null;

            if (spec == null)
            {
                LastError = "事件节点定义为空";
                return;
            }

            bool hasList = spec.Options != null && spec.Options.Count > 0;
            bool hasPool = !string.IsNullOrEmpty(spec.PoolId);

            if (hasList && hasPool)
            {
                LastError = "节点「" + spec.Id + "」同时配了固定选项和卡池，二选一";
                return;
            }

            if (hasPool)
            {
                CardPool pool;
                if (pools == null || !pools.TryGet(spec.PoolId, out pool))
                {
                    LastError = "节点「" + spec.Id + "」引用了不存在的卡池：" + spec.PoolId;
                    return;
                }

                // 记进上下文，不只是"用完就丢" —— 表现层与测试都靠它回答
                // "这次选择到底走的是哪条供货路"（无头场景 L 就断言了它）。
                PoolId = spec.PoolId;
                Fill(pool.RollOptions(rng, library));
                return;
            }

            Fill(FixedListOptions(spec.Options, spec.OptionDestination, library, availableGold));
        }

        /// <summary>
        /// 直接指定一个池（战斗奖励 / 局内发现）。标题与描述来自池本身。
        /// </summary>
        public void BeginPool(CardPool pool, ICardLibrary library, Rng rng, string sourceLabel)
        {
            BeginOffer();
            Source = CardOptionSource.CardPool;
            PoolId = pool != null ? pool.Id : null;

            // 来源名尽量用一个能自解释的值：调用方给了就用它，没给就退回池 id。
            // 退回池 id 而不是留空 —— 空字符串会让日志里那条选择看不出是什么。
            SourceLabel = !string.IsNullOrEmpty(sourceLabel)
                ? sourceLabel
                : PoolId;

            Title = pool != null ? pool.Title : null;
            Description = pool != null ? pool.Description : null;

            if (pool == null)
            {
                LastError = "卡池为空";
                return;
            }

            Fill(pool.RollOptions(rng, library));
        }

        /// <summary>
        /// 收摊。**刻意不清 LastError 与 ResolvedCardId**。
        ///
        /// 这两个字段是"上一次选择的结果"，而调用方全都在收摊**之后**才读它们：
        /// 表现层弹出后还要显示"刚才选了什么/为什么发不出来"，测试也在这时断言。
        /// 清掉就等于"选了什么都查不到"。
        ///
        /// 同族前科：CombatContext.End() 曾经顺手把 Manager 置空，把刚写进流水的
        /// CombatEnded 一起吞掉（S3 无头测试抓到的）。约定在这里是同一句：
        /// **给对象写"生命周期结束就清引用"的清理逻辑前，先问"还有谁在读它、读完没有"。**
        /// </summary>
        public void End()
        {
            Active = false;
            SourceLabel = null;
            MapNodeId = null;
            EventDefId = null;
            PoolId = null;
            Title = null;
            Description = null;
            Options.Clear();
            _optionCards.Clear();
        }

        // ————————————————————————————————————————————————

        public CardOption FindOption(int uid)
        {
            for (int i = 0; i < Options.Count; i++)
            {
                if (Options[i].Card.Uid == uid) return Options[i];
            }
            return null;
        }

        /// <summary>某个选项的去向。UI 用它决定提示文案与"要不要问目标"。</summary>
        public CardOptionDestination DestinationOf(int uid)
        {
            CardOption option = FindOption(uid);
            return option != null ? option.Destination : CardOptionDestination.Nothing;
        }

        /// <summary>
        /// 这次选择的主去向 —— 取第一个**非放弃**选项的去向，供 UI 写一句提示。
        /// 全部都是放弃时返回 Nothing。
        /// </summary>
        public CardOptionDestination MainDestination
        {
            get
            {
                for (int i = 0; i < Options.Count; i++)
                {
                    if (Options[i].Destination != CardOptionDestination.Nothing)
                        return Options[i].Destination;
                }
                return CardOptionDestination.Nothing;
            }
        }

        public void Absorb(EventSink sink)
        {
            if (sink == null) return;
            for (int i = 0; i < sink.Count; i++) History.Add(sink.Log[i]);
        }

        // ————————————————————————————————————————————————

        /// <summary>
        /// 开一次新的选择：把上一次的**结果**也清掉（与 End 的区别就在这两行）。
        /// 不清的话，新选择还没做完就能读到上一次的 ResolvedCardId。
        /// </summary>
        private void BeginOffer()
        {
            End();                 // 先按收摊的规矩清一遍
            Active = true;
            Source = CardOptionSource.EventNode;
            ResolvedCardId = null;
            LastError = null;
        }

        /// <summary>
        /// 把一串卡 id 摊成选项卡（固定列表路径）。配错的 id 直接跳过 ——
        /// 宁可在面板上少一张，也不要生成一张永远打不出去的幽灵卡。
        /// uid 从 1 开始编，与 CardPool.RollOptions 同一个约定（uid 只需在一次选择内唯一）。
        /// </summary>
        private static List<CardOption> FixedListOptions(IReadOnlyList<string> ids,
                                                        CardOptionDestination destination,
                                                        ICardLibrary library,
                                                        int availableGold)
        {
            List<CardOption> result = new List<CardOption>();
            if (ids == null) return result;

            int uid = 1;
            for (int i = 0; i < ids.Count; i++)
            {
                CardSpec card;
                if (library == null || !library.TryGet(ids[i], out card)) continue;

                // 【S72：买不起的选项不上面板】玩家看到的每一张牌都必须是"点得下去"的。
                // 反例：显示一张写着"花费 30 金币"的卡、点下去才发现只有 10 块 ——
                // 那种事在事件面板上无法撤销，也没有第二眼线索。
                if (availableGold >= 0 && SpendGoldOf(card) > availableGold) continue;

                result.Add(new CardOption(new CardInstance(uid++, ids[i]), destination));
            }
            return result;
        }

        /// <summary>一张卡的"总价"（同一张卡挂多条 SpendGold 时累加）。</summary>
        public static int SpendGoldOf(CardSpec card)
        {
            if (card == null || card.Effects == null) return 0;

            int sum = 0;
            for (int i = 0; i < card.Effects.Count; i++)
            {
                if (card.Effects[i].Kind == EffectKind.SpendGold) sum += card.Effects[i].Magnitude;
            }
            return sum;
        }

        /// <summary>同一趟里把 Options 与它的投影一起重建 —— 只有这一处写它们。</summary>
        private void Fill(List<CardOption> options)
        {
            Options.Clear();
            _optionCards.Clear();
            if (options == null) return;

            for (int i = 0; i < options.Count; i++)
            {
                Options.Add(options[i]);
                _optionCards.Add(options[i].Card);
            }
        }
    }
}
