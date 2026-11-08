// L0 数据层 · 遭遇表资产（汇总全部 EncounterDef）

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Orchestration;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/遭遇表", fileName = "EncounterCatalog")]
    public sealed class EncounterCatalogAsset : ScriptableObject
    {
        [Tooltip("找不到节点指定的遭遇时，用这一场兜底。留空则取列表第一个。")]
        public string DefaultId;

        public List<EncounterDef> Encounters = new List<EncounterDef>();

        /// <summary>
        /// 烘成遭遇表。敌人 id 在这里被解析 —— 所以必须把**敌人种类表**传进来。
        /// 不缓存一份自己的敌人表引用：谁是敌人表的来源，由组合根（GameFlowHost）决定，
        /// 数据资产不该有第二个事实来源。
        /// </summary>
        public DictionaryEncounterCatalog BuildCatalog(IEnemyCatalog enemies)
        {
            DictionaryEncounterCatalog catalog = new DictionaryEncounterCatalog(DefaultId);

            for (int i = 0; i < Encounters.Count; i++)
            {
                EncounterDef def = Encounters[i];
                if (def == null) continue;

                if (string.IsNullOrEmpty(def.Id))
                {
                    Debug.LogWarning("[EncounterCatalogAsset] 遭遇资产没填 Id，已跳过：" + def.name, def);
                    continue;
                }

                catalog.Add(def.ToSpec(enemies));
            }

            return catalog;
        }
    }
}
