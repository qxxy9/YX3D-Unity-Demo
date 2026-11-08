// L0 数据层（编辑器）· 遗物资产 ↔ 代码表的漂移检查
//
// 【为什么需要它 —— 双轨加载的代价】
// 运行时是"资产优先、代码兜底"（见 GameFlowHost.BuildFlow）。这条规则很省事，
// 但它有一个固定的失效方式：**资产存在时，改代码表不会有任何效果**。
// 表现是"我把铁环从 6 改成 8，怎么还是 6" —— 不报错、不警告，
// 而人会先去怀疑属性派生、再去怀疑钩子，最后才想到资产文件。
//
// 反向也成立：在 Inspector 里手改了一件资产，之后点一次"生成原型资产"，
// 手改就被代码表覆盖了 —— 同样没有提示。
//
// 所以两边都必须能回答"现在差在哪"。这个菜单项就是那个回答：
// 逐字段比一遍，只报差异，不改任何东西（改名里就写"检查"）。
//
// 【为什么不放进 verify.sh】
// verify 是无头脚本，读不了 .asset（那是 YAML + Unity 序列化规则）。
// 在脚本里用正则去抠 YAML 会在"嵌套列表 / 转义中文"上翻车，
// 而且一旦翻车就是误报 —— 误报比不报更快让人关掉检查。

#if UNITY_EDITOR

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Yx3d.Content;
using Yx3d.Data;

namespace Yx3d.EditorTools
{
    public static class RelicAssetParity
    {
        [MenuItem("yx3d/检查遗物资产与代码表是否漂移")]
        public static void Check()
        {
            List<RelicDefinition> code = PrototypeContent.BuildRelicDefinitions();
            List<RelicDefinition> asset = ReadAssetDefinitions();

            if (asset == null) return;

            List<string> diffs = Compare(code, asset);

            if (diffs.Count == 0)
            {
                Debug.Log("[遗物漂移检查] 未漂移：资产与代码表 " + code.Count + " 件逐字段一致。\n"
                          + "（注意：运行时**用资产**。想改数值请改 Inspector，改完不必重新生成；"
                          + "改的是代码表则必须重新生成，否则不会生效。）");
                return;
            }

            Debug.LogWarning("[遗物漂移检查] 发现 " + diffs.Count + " 处差异：\n  "
                             + string.Join("\n  ", diffs.ToArray())
                             + "\n\n资产存在时运行时只读资产。"
                             + "要「以资产为准」就别管；要「以代码为准」就点 yx3d/只重建遗物资产。");
        }

        /// <summary>只报差异，不修 —— 修的动作交给"生成"或"手改"，两者都该是人决定的。</summary>
        public static List<string> Compare(List<RelicDefinition> code, List<RelicDefinition> asset)
        {
            List<string> diffs = new List<string>();

            for (int i = 0; i < code.Count; i++)
            {
                RelicDefinition c = code[i];
                RelicDefinition a = Find(asset, c.Id);

                if (a == null) { diffs.Add(c.Id + "：资产里没有这件"); continue; }
                if (c.DisplayName != a.DisplayName) diffs.Add(c.Id + "：显示名「" + a.DisplayName + "」≠「" + c.DisplayName + "」");
                if (c.Description != a.Description) diffs.Add(c.Id + "：描述不同");
                if (c.IsIntrinsic != a.IsIntrinsic) diffs.Add(c.Id + "：IsIntrinsic 不同");

                DiffStats(c, a, diffs);
                DiffHooks(c, a, diffs);
            }

            for (int i = 0; i < asset.Count; i++)
            {
                if (Find(code, asset[i].Id) == null) diffs.Add(asset[i].Id + "：代码表里没有这件（资产多出来了）");
            }

            // 顺序单独比：掉落是按表顺序洗牌的，顺序变了同一个种子会开出别的遗物。
            if (diffs.Count == 0 && code.Count == asset.Count)
            {
                for (int i = 0; i < code.Count; i++)
                {
                    if (code[i].Id != asset[i].Id)
                    {
                        diffs.Add("顺序不同：第 " + i + " 件 资产=" + asset[i].Id + " / 代码=" + code[i].Id
                                  + "（掉落按表顺序洗牌，同种子会开出别的遗物）");
                        break;
                    }
                }
            }

            return diffs;
        }

        private static void DiffStats(RelicDefinition c, RelicDefinition a, List<string> diffs)
        {
            if (c.Stats.Count != a.Stats.Count)
            {
                diffs.Add(c.Id + "：开局修正条数 " + a.Stats.Count + " ≠ " + c.Stats.Count);
                return;
            }

            for (int i = 0; i < c.Stats.Count; i++)
            {
                RelicStatDef x = c.Stats[i];
                RelicStatDef y = a.Stats[i];
                if (x.Kind != y.Kind || x.Mode != y.Mode || x.Value != y.Value)
                {
                    diffs.Add(c.Id + "：第 " + (i + 1) + " 条修正 " + Sig(y) + " ≠ " + Sig(x));
                }
            }
        }

        private static void DiffHooks(RelicDefinition c, RelicDefinition a, List<string> diffs)
        {
            if (c.Hooks.Count != a.Hooks.Count)
            {
                diffs.Add(c.Id + "：钩子条数 " + a.Hooks.Count + " ≠ " + c.Hooks.Count);
                return;
            }

            for (int i = 0; i < c.Hooks.Count; i++)
            {
                RelicHookDef x = c.Hooks[i];
                RelicHookDef y = a.Hooks[i];
                if (x.Kind != y.Kind || x.Magnitude != y.Magnitude)
                {
                    diffs.Add(c.Id + "：第 " + (i + 1) + " 条钩子 " + Sig(y) + " ≠ " + Sig(x));
                }
            }
        }

        private static string Sig(RelicStatDef s) { return s.Kind + "/" + s.Mode + "/" + s.Value; }
        private static string Sig(RelicHookDef h) { return h.Kind + "/" + h.Magnitude; }

        private static RelicDefinition Find(List<RelicDefinition> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Id == id) return list[i];
            }
            return null;
        }

        private static List<RelicDefinition> ReadAssetDefinitions()
        {
            RelicCatalogAsset asset = Resources.Load<RelicCatalogAsset>(DataPaths.RelicCatalog);
            if (asset == null)
            {
                Debug.Log("[遗物漂移检查] 没有生成过遗物资产（" + DataPaths.RelicCatalog
                          + "），运行时走代码兜底 —— 此时不存在漂移。");
                return null;
            }

            List<RelicDefinition> defs = new List<RelicDefinition>(asset.Relics.Count);
            for (int i = 0; i < asset.Relics.Count; i++)
            {
                if (asset.Relics[i] == null) continue;
                defs.Add(asset.Relics[i].ToDefinition());
            }
            return defs;
        }
    }
}

#endif
