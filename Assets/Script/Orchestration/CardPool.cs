// L3 编排层 · 卡池（纯 C#）
//
// 【它是「发现」机制的载体】
// 一次"从池里随机抽几张让玩家选"的完整描述就是四件事：
//   ① 池（有哪些牌）  ② 抽几张  ③ 不想拿时用哪张  ④ **选中之后去哪**
// 三个消费者共用它，差别**只落在最后那一个字段上**：
//   · 战斗奖励   → Destination = AddToDeck       收进整局牌库，下一场战斗也抽得到
//   · 问号事件   → Destination = ResolveEffects  结算那张牌自己的效果（休息回血之类）
//   · 局内发现   → Destination = AddToHand       只进本场战斗的手牌，打完就没了
//
// 【为什么去向写在池上，而不是由卡自己的类别推断】
// S7 的第一版是靠 (spec.Category & Combat) != 0 判断"收下还是放弃" ——
// 那是让一张**卡**去承担一次**选择**的性质，代价是「略过」必须伪装成一张事件类空效果牌。
// 去向是"这次选择"的事实，就该写在这次选择的数据里。加一种去向不用碰任何一张卡。
//
// 【为什么不是"奖励里的 if"】
// 加一种奖励（金币 / 遗物 / 药水）= 再建一份池 + 在 BuildPools 里加一行；
// 本文件、GameFlow、CombatMode、表现层都不用动。
//
// 【随机必须走调用方给的 Rng】
// 局内种子化随机 —— 同种子必然同结果，于是 headless 与 Unity 里 roll 出来的是同一组牌，
// 出问题能复现。绝不允许直接调 System.Random 或 UnityEngine.Random。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    /// <summary>
    /// 原型里的三份池。加一份池 = 这里加一个常量 + PrototypeContent.BuildPools 里加一条。
    /// 常量集中在此的原因和 ModePriority 一样：只有一处口径，不会各处漂移。
    /// </summary>
    public static class CardPoolIds
    {
        public const string CombatReward = "reward_combat";     // 打赢一场 → 三选一进牌库
        public const string EventDiscover = "discover_event";   // 问号事件 → 抽两张事件卡
        public const string CombatDiscover = "discover_combat"; // 「翻检」→ 三选一进手牌
    }

    public sealed class CardPool
    {
        /// <summary>
        /// 事件流里的来源名。别用空字符串 —— ChoiceResolvedEvent.NodeId 为空时，
        /// 日志里根本看不出那是一次什么选择。
        /// 三个消费者各有一个名字，于是"这条事件是哪来的"在流水里自解释。
        /// </summary>
        public const string SourceCombatReward = "reward:combat";
        public const string SourceEventDiscover = "discover:event";
        public const string SourceCombatDiscover = "discover:combat";

        public readonly string Id;

        /// <summary>卡牌面板的抬头。</summary>
        public readonly string Title;

        /// <summary>一句环境描述。本作靠它把 3D 场景与卡牌选择连起来。</summary>
        public readonly string Description;

        /// <summary>抽几张候选。不含放弃项（选项总数 = PickCount + 1）。</summary>
        public readonly int PickCount;

        /// <summary>玩家不想拿时的选项卡 id。留空 = 不给放弃的选项。</summary>
        public readonly string SkipCardId;

        /// <summary>
        /// 候选牌池（CardSpec.Id）。**应当互不重复** —— 池里出现两次同一张等于变相加权，
        /// 而"三选一里出现两张一模一样的牌"看着就像 bug。
        /// </summary>
        public readonly List<string> Pool;

        /// <summary>选中之后去哪。见文件头。</summary>
        public readonly CardOptionDestination Destination;

        /// <summary>放弃项的去向，默认 Nothing（什么都不做）。</summary>
        public readonly CardOptionDestination SkipDestination;

        public CardPool(string id, string title, string description, int pickCount,
                        string skipCardId, List<string> pool,
                        CardOptionDestination destination,
                        CardOptionDestination skipDestination = CardOptionDestination.Nothing)
        {
            Id = id;
            Title = title;
            Description = description;
            PickCount = pickCount > 0 ? pickCount : 1;
            SkipCardId = skipCardId;
            Pool = pool ?? new List<string>();
            Destination = destination;
            SkipDestination = skipDestination;
        }

        /// <summary>
        /// 抽出本轮的选项卡：PickCount 张互不相同的候选，末尾接上放弃项。
        ///
        /// 【为什么先洗整池再取前 N 张】这样"不重复"是天然的，不需要一边抽一边查重。
        /// 【uid 只需在一次选择内唯一】所以这里从 1 开始编 —— 与事件节点的固定列表路径同一个约定。
        /// </summary>
        public List<CardOption> RollOptions(Rng rng, ICardLibrary library)
        {
            List<CardOption> result = new List<CardOption>();

            List<string> shuffled = new List<string>(Pool);
            if (rng != null) rng.Shuffle(shuffled);

            int uid = 1;

            for (int i = 0; i < shuffled.Count && result.Count < PickCount; i++)
            {
                string id = shuffled[i];
                if (Contains(result, id)) continue;

                if (library != null)
                {
                    CardSpec spec;
                    if (!library.TryGet(id, out spec)) continue;
                    if (!Accepts(spec)) continue;
                }

                result.Add(new CardOption(new CardInstance(uid++, id), Destination));
            }

            if (!string.IsNullOrEmpty(SkipCardId) && !Contains(result, SkipCardId))
            {
                CardSpec skip;
                bool known = library != null && library.TryGet(SkipCardId, out skip);

                if (known)
                {
                    result.Add(new CardOption(new CardInstance(uid++, SkipCardId), SkipDestination));
                }
            }

            return result;
        }

        /// <summary>
        /// 这张牌能不能进这个池。
        ///
        /// 判据是"它能不能在**去向**那里被使用" —— 池子配错时宁可在面板上少一张，
        /// 也不要生成一张收下了却永远打不出去的幽灵卡。
        ///
        /// S7 时这条筛选是写死在"奖励"那一处的（只收战斗牌）。现在它由去向决定，
        /// 因为"能不能用"本来就取决于"要去哪"：进牌库/进手牌的必须是战斗牌，
        /// 要结算效果的必须是事件牌。
        /// </summary>
        private bool Accepts(CardSpec spec)
        {
            switch (Destination)
            {
                case CardOptionDestination.ResolveEffects:
                    return (spec.Category & CardCategory.Event) != 0;

                case CardOptionDestination.AddToDeck:
                case CardOptionDestination.AddToHand:
                    return (spec.Category & CardCategory.Combat) != 0;

                default:
                    return true;
            }
        }

        private static bool Contains(List<CardOption> options, string cardId)
        {
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].Card.DefId == cardId) return true;
            }
            return false;
        }
    }

    /// <summary>池表的读取口。生产环境换成 SO 资产集合。</summary>
    public interface ICardPoolCatalog
    {
        bool TryGet(string id, out CardPool pool);

        IEnumerable<CardPool> All { get; }
    }

    /// <summary>字典实现。与 DictionaryEventNodeCatalog / DictionaryEncounterCatalog 同构。</summary>
    public sealed class DictionaryCardPoolCatalog : ICardPoolCatalog
    {
        private readonly Dictionary<string, CardPool> _map = new Dictionary<string, CardPool>();

        public void Add(CardPool pool)
        {
            if (pool == null || string.IsNullOrEmpty(pool.Id)) return;
            _map[pool.Id] = pool;
        }

        public bool TryGet(string id, out CardPool pool)
        {
            if (string.IsNullOrEmpty(id))
            {
                pool = null;
                return false;
            }
            return _map.TryGetValue(id, out pool);
        }

        public IEnumerable<CardPool> All { get { return _map.Values; } }

        public int Count { get { return _map.Count; } }
    }
}
