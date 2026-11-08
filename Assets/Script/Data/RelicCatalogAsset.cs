// L0 数据层 · 遗物表资产（S26）
//
// 这是 L0 → L1 的第二个门（第一个是 CardLibraryAsset）。BuildCatalog() 之后，
// 逻辑层手里只有 IRelicCatalog / RelicSpec，看不到任何一个 RelicDef。
//
// 【为什么"空 id 直接抛"而不是像 CardLibraryAsset 那样跳过】
// 卡牌坏一张，玩家看到的是"牌组少一张"，还算能注意到。
// 遗物坏一件，表现是**图鉴少一件 + 掉落池提前抽干** —— 而池子抽干本来就会发
// RelicDropDeclinedEvent（"没有可给的遗物了"），那看起来完全像正常状态。
// 也就是说这个错误会伪装成一个合法状态，所以只能在装载时炸。
//
// 【为什么 Relics 是 List<RelicDef> 而不是 List<RelicDefinition>】
// 后者也能被 Unity 序列化，但那样资产之间就没有引用了：Inspector 里会展开成一个
// 巨大的内联块，改一件要在一堆数字里找。用资产引用才能"点开一件改一件"，
// 也才能让将来"遗物 → 图标 → 掉落表"这些东西互相指来指去。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Content;
using Yx3d.Logic;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/遗物表", fileName = "RelicCatalog")]
    public sealed class RelicCatalogAsset : ScriptableObject
    {
        public List<RelicDef> Relics = new List<RelicDef>();

        public IRelicCatalog BuildCatalog()
        {
            List<RelicDefinition> definitions = new List<RelicDefinition>(Relics.Count);

            for (int i = 0; i < Relics.Count; i++)
            {
                RelicDef relic = Relics[i];

                // 空槽（列表里拖了个 None 进去）跳过并喊一声 —— 那是"手滑"，不是"内容写错"。
                if (relic == null)
                {
                    Debug.LogWarning("[RelicCatalogAsset] 第 " + i + " 格是空引用，已跳过", this);
                    continue;
                }

                if (string.IsNullOrEmpty(relic.Id))
                {
                    throw new System.InvalidOperationException(
                        "遗物资产「" + relic.name + "」没填 Id。"
                        + "空 id 会让它在掉落池里静默消失，而掉落池变空看起来像正常状态 —— 所以这里直接拦。");
                }

                definitions.Add(relic.ToDefinition());
            }

            // 重复 id 由 RelicCatalog.Add 抛，报错里会带上两边的显示名。
            return RelicBuilder.BuildAll(definitions);
        }
    }
}
