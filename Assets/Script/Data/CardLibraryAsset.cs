// L0 数据层 · 卡牌库资产（汇总全部 CardDef）
//
// 这是 L0 → L1 唯一的门：BuildLibrary() 把一堆 SO 烘成一个纯 C# 的 ICardLibrary。
// 烘完之后，逻辑层、编排层的任何代码都不再持有 CardDef 的引用。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Logic;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/卡牌库", fileName = "CardLibrary")]
    public sealed class CardLibraryAsset : ScriptableObject
    {
        public List<CardDef> Cards = new List<CardDef>();

        public InMemoryCardLibrary BuildLibrary()
        {
            List<CardSpec> specs = new List<CardSpec>();

            for (int i = 0; i < Cards.Count; i++)
            {
                CardDef def = Cards[i];
                if (def == null) continue;

                if (string.IsNullOrEmpty(def.Id))
                {
                    Debug.LogWarning("[CardLibraryAsset] 卡牌资产没填 Id，已跳过：" + def.name, def);
                    continue;
                }

                specs.Add(def.ToSpec());
            }

            return new InMemoryCardLibrary(specs);
        }

        /// <summary>
        /// 卡 id → 插画，只包含**显式配了图**的卡（Art / ArtResourcePath）。
        /// 表现层拿它去登记"显式入口"；没配的卡交给约定入口（Resources/Cards/&lt;卡id&gt;）。
        ///
        /// 【为什么不让插画跟着 CardSpec 一起烘进 ICardLibrary】CardSpec 属 L1（禁 UnityEngine），
        /// 带不了 Sprite。所以插画只能走这条 L0 → L4 的旁路，不进逻辑层。
        /// </summary>
        public Dictionary<string, Sprite> BuildArtMap()
        {
            Dictionary<string, Sprite> map = new Dictionary<string, Sprite>();

            for (int i = 0; i < Cards.Count; i++)
            {
                CardDef def = Cards[i];
                if (def == null || string.IsNullOrEmpty(def.Id)) continue;

                Sprite art = def.ResolveArt();
                if (art != null) map[def.Id] = art;
            }

            return map;
        }
    }
}
