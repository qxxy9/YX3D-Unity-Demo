// L0 数据层 · 事件节点表资产（汇总全部 EventNodeDef）
//
// 与 CardLibraryAsset 同构，同样在 build 时把 SO 烘成纯 C# 对象。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Orchestration;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/事件节点表", fileName = "EventNodeCatalog")]
    public sealed class EventNodeCatalogAsset : ScriptableObject
    {
        public List<EventNodeDef> Nodes = new List<EventNodeDef>();

        public DictionaryEventNodeCatalog BuildCatalog()
        {
            DictionaryEventNodeCatalog catalog = new DictionaryEventNodeCatalog();

            for (int i = 0; i < Nodes.Count; i++)
            {
                EventNodeDef def = Nodes[i];
                if (def == null) continue;

                if (string.IsNullOrEmpty(def.Id))
                {
                    Debug.LogWarning("[EventNodeCatalogAsset] 事件节点资产没填 Id，已跳过：" + def.name, def);
                    continue;
                }

                catalog.Add(def.ToSpec());
            }

            return catalog;
        }
    }
}
