// L0 数据层 · 遭遇资产（打哪一场）
//
// 一个 EncounterDef 描述"玩家带什么牌、对面按什么顺序站哪些敌人"。
// 加一场新战斗 = 加一个这个资产，不动任何 C#。
//
// 【S10 起：敌人只写 id，不再内联】
// 原先这里是 `List<EnemyDef> Enemies` —— 敌人定义内联在遭遇里，同一敌人出现在
// 两场遭遇就要抄两遍。现在敌人有自己的表（EnemyCatalogAsset），这里只写 **id 序列**：
//   · 一个事实来源（改一次，所有引用它的遭遇都变）
//   · "双敌遭遇"就是一行两个 id，不需要新的遭遇类型
// 与卡牌只认 `string Id`（见 CardDef.cs 说明）是同一条原则。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Logic;
using Yx3d.Orchestration;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/遭遇", fileName = "Encounter_")]
    public sealed class EncounterDef : ScriptableObject
    {
        public string Id;

        [Header("玩家")]
        public int PlayerMaxHp = 60;
        public int HandSize = 5;

        [Tooltip("初始牌组：填 CardDef 的 Id（同一张可重复出现）。")]
        public List<string> PlayerDeck = new List<string>();

        [Header("敌人")]
        [Tooltip("敌人序列：填 EnemyDef 的 Id（同一敌人可重复出现）。" +
                 "顺序 = 场上排列顺序 = 敌人行动先后。")]
        public List<string> EnemyIds = new List<string>();

        /// <summary>
        /// 烘成纯 C# 的 EncounterSpec。敌人 id 在这里被解析成真正的 EnemySpec ——
        /// 之后逻辑层看到的仍然是一份**已经解析好的列表**，它不知道"查表"这件事存在。
        /// </summary>
        public EncounterSpec ToSpec(IEnemyCatalog enemies)
        {
            List<EnemySpec> resolved = new List<EnemySpec>();

            if (EnemyIds != null)
            {
                for (int i = 0; i < EnemyIds.Count; i++)
                {
                    EnemySpec spec;
                    if (enemies != null && enemies.TryGet(EnemyIds[i], out spec))
                    {
                        resolved.Add(spec);
                    }
                    else
                    {
                        // 不静默：少一个敌人会变成"这关只有一个人在打你"，极难自查
                        Debug.LogWarning("[EncounterDef] 「" + Id + "」引用了不存在的敌人 id："
                                         + EnemyIds[i] + "，已跳过。", this);
                    }
                }
            }

            return new EncounterSpec(
                Id, PlayerMaxHp, HandSize,
                PlayerDeck != null ? new List<string>(PlayerDeck) : new List<string>(),
                resolved);
        }

        private void OnValidate()
        {
            if (string.IsNullOrEmpty(Id)) Id = name;
        }
    }
}
