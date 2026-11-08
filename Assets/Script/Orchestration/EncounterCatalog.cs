// L3 编排层 · 遭遇表读取口（纯 C#）
//
// 单独抽一个接口，是为了让编排层不必知道数据是"代码内置字典"还是"SO 资产集合"。
// S3 用 DictionaryEncounterCatalog（代码内置），S4 换成从 EncounterDef 资产烘出来的实现，
// 编排层一行都不用改 —— 这就是验收标准 5 想要的那种"加内容不改核心代码"。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public interface IEncounterCatalog
    {
        bool TryGet(string id, out EncounterSpec spec);

        /// <summary>全部遭遇。供编辑器生成器与调试面板遍历，运行时逻辑不依赖它。</summary>
        IEnumerable<EncounterSpec> All { get; }

        /// <summary>找不到指定遭遇时用哪个兜底。</summary>
        string DefaultId { get; }
    }

    public sealed class DictionaryEncounterCatalog : IEncounterCatalog
    {
        private readonly Dictionary<string, EncounterSpec> _map =
            new Dictionary<string, EncounterSpec>();

        public string DefaultId { get; private set; }

        public DictionaryEncounterCatalog(string defaultId)
        {
            DefaultId = defaultId;
        }

        public void Add(EncounterSpec spec)
        {
            if (spec == null || string.IsNullOrEmpty(spec.Id)) return;
            _map[spec.Id] = spec;
            if (string.IsNullOrEmpty(DefaultId)) DefaultId = spec.Id;
        }

        public bool TryGet(string id, out EncounterSpec spec)
        {
            if (string.IsNullOrEmpty(id))
            {
                spec = null;
                return false;
            }
            return _map.TryGetValue(id, out spec);
        }

        public int Count { get { return _map.Count; } }

        public IEnumerable<EncounterSpec> All { get { return _map.Values; } }
    }
}
