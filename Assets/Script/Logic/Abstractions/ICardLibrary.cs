// L1 逻辑层 · 卡牌库（纯 C# 接口 + 内存实现）
//
// 这是 L0(SO) 与 L1(纯 C#) 的【边界】：
//   - L1 只认识 CardSpec（纯 DTO）和这个接口；
//   - CardDef(SO) 只在 Unity 侧存在，由 CardLibraryAsset.BuildLibrary() 做一次性搬运（bake）；
//   - L1 全程不知道 CardDef 存在，所以可以脱离 Unity 编译与运行。
//
// 依赖方向：Data(L0, 可用 UnityEngine) ──▶ Logic(L1, 禁 UnityEngine)。单向，不回头。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public interface ICardLibrary
    {
        bool TryGet(string id, out CardSpec spec);
        IEnumerable<CardSpec> All { get; }
        int Count { get; }
    }

    public sealed class InMemoryCardLibrary : ICardLibrary
    {
        private readonly Dictionary<string, CardSpec> _map;

        public InMemoryCardLibrary(IEnumerable<CardSpec> specs)
        {
            _map = new Dictionary<string, CardSpec>();
            if (specs == null) return;
            foreach (CardSpec s in specs)
            {
                if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                _map[s.Id] = s;   // 同 id 后者覆盖前者（SO 侧应保证唯一，这里只做结构校验）
            }
        }

        public bool TryGet(string id, out CardSpec spec)
        {
            if (string.IsNullOrEmpty(id))
            {
                spec = null;
                return false;
            }
            return _map.TryGetValue(id, out spec);
        }

        public IEnumerable<CardSpec> All { get { return _map.Values; } }

        public int Count { get { return _map.Count; } }

        /// <summary>取不到就抛 —— 用于"卡表由代码常量保证"的场合，字符串拼错要立刻炸出来。</summary>
        public CardSpec Require(string id)
        {
            CardSpec spec;
            if (!_map.TryGetValue(id, out spec))
            {
                throw new KeyNotFoundException("卡牌 id 不存在于卡库：" + id);
            }
            return spec;
        }
    }
}
