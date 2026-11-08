// L3 编排层 · 事件类节点定义（纯 C#）
//
// 事件类节点 = 休息处 / 宝箱 / 问号 / 神龛 …… 它们的共性只有一条：
//   **触发后向玩家抛出一组"事件类卡牌"，打出一张 = 做出选择。**
//
// 所以这个数据结构就是"标题 + 描述 + 选项从哪来"，没有任何行为、没有任何分支。
// 加一种新节点类型 = 多一条这样的数据 —— 不需要新类、不需要改枚举、不需要改权限表。
// （这就是验收标准 5「加一种新节点 ≈ 加一个资产、不改核心代码」的落点。）
//
// 【选项有两个来源，这就是"问号事件"落地的全部代价】
//   · Options 有内容        → 固定列表（休息处 / 宝箱：写死两张牌）
//   · PoolId 有内容         → 引用一个卡池，现场 roll（问号事件）
// 两者都填是配错，会报可见错误而不是悄悄选一个（见 CardChoiceModal）。

using System.Collections.Generic;

namespace Yx3d.Orchestration
{
    public sealed class EventNodeSpec
    {
        public string Id;

        /// <summary>卡牌面板的抬头。例如"废弃的篝火"。</summary>
        public string Title;

        /// <summary>一句环境描述。本作靠它把 3D 场景与卡牌选择连起来。</summary>
        public string Description;

        /// <summary>选项卡：CardSpec.Id 列表。顺序即显示顺序。为空时改用 PoolId。</summary>
        public IReadOnlyList<string> Options;

        /// <summary>
        /// 引用一个卡池（CardPoolIds）。非空时选项现场 roll —— 这就是**问号事件**。
        /// 池自己带着抽几张、放弃项、以及**选中之后去哪**，所以这里不必再重复一遍。
        /// </summary>
        public string PoolId;

        /// <summary>
        /// 固定列表模式下，选中之后去哪。默认结算效果（休息 / 升级 / 开箱都是这一类）。
        /// </summary>
        public CardOptionDestination OptionDestination = CardOptionDestination.ResolveEffects;

        /// <summary>固定列表节点（休息处 / 宝箱）。</summary>
        public EventNodeSpec(string id, string title, string description, IReadOnlyList<string> options)
        {
            Id = id;
            Title = title;
            Description = description;
            Options = options ?? Empty;
        }

        /// <summary>随机池节点（问号事件）：选项由池现场 roll。</summary>
        public EventNodeSpec(string id, string title, string description, string poolId)
        {
            Id = id;
            Title = title;
            Description = description;
            Options = Empty;
            PoolId = poolId;
        }

        private static readonly string[] Empty = new string[0];
    }

    /// <summary>事件节点表的读取口。生产环境换成 SO 资产集合（EventNodeCatalogAsset）。</summary>
    public interface IEventNodeCatalog
    {
        bool TryGet(string id, out EventNodeSpec spec);

        IEnumerable<EventNodeSpec> All { get; }
    }

    /// <summary>字典实现。与 DictionaryEncounterCatalog 同构 —— 两处保持一致，换 SO 时一起换。</summary>
    public sealed class DictionaryEventNodeCatalog : IEventNodeCatalog
    {
        private readonly Dictionary<string, EventNodeSpec> _map =
            new Dictionary<string, EventNodeSpec>();

        public void Add(EventNodeSpec spec)
        {
            if (spec == null || string.IsNullOrEmpty(spec.Id)) return;
            _map[spec.Id] = spec;
        }

        public bool TryGet(string id, out EventNodeSpec spec)
        {
            if (string.IsNullOrEmpty(id))
            {
                spec = null;
                return false;
            }
            return _map.TryGetValue(id, out spec);
        }

        public IEnumerable<EventNodeSpec> All { get { return _map.Values; } }

        public int Count { get { return _map.Count; } }
    }
}
