// L0 数据层 · 敌人种类表资产（汇总全部 EnemyDef）
//
// 【它为什么从 EncounterDef 里搬出来】
// 原先敌人是**内联写在遭遇资产里**的（EncounterDef.Enemies : List<EnemyDef>），
// 于是"黏液怪"要出现在两场遭遇里就得建两份 EnemyDef —— 两份还会各自漂移。
// 现在敌人有自己的表，遭遇只写一串 **敌人 id**：一个事实来源，一处改全局生效。
//
// 【和 CardLibraryAsset 的关系】两者是同一种东西的两份：卡牌库汇总 CardDef，
// 敌人表汇总 EnemyDef。版式故意保持一致 —— 换数据源时一起换。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Logic;
using Yx3d.Orchestration;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/敌人表", fileName = "EnemyCatalog")]
    public sealed class EnemyCatalogAsset : ScriptableObject
    {
        public List<EnemyDef> Enemies = new List<EnemyDef>();

        public DictionaryEnemyCatalog BuildCatalog()
        {
            DictionaryEnemyCatalog catalog = new DictionaryEnemyCatalog();

            for (int i = 0; i < Enemies.Count; i++)
            {
                EnemyDef def = Enemies[i];
                if (def == null) continue;

                if (string.IsNullOrEmpty(def.Id))
                {
                    Debug.LogWarning("[EnemyCatalogAsset] 敌人资产没填 Id，已跳过：" + def.name, def);
                    continue;
                }

                catalog.Add(def.ToSpec());
            }

            return catalog;
        }
    }
}
