// 编辑器 · 敌人立绘齐全性检查（一次性探针转成常驻菜单）
//
// 【为什么这条必须是常驻检查，而不是"跑过一次截图就行"】
// 敌人立绘走约定路径 `Resources/Enemies/<敌人id>.png`，而 EnemyArtLibrary 的设计原则是
// **缺图不报错**：它会静默退回一张程序化菌类剪影。那条设计本身是对的（零美术也能跑），
// 但它把"缺图"变成了一个**看不见的故障**——剪影也是一张图，截图里看着也像那么回事。
//
// 更隐蔽的一层：文件在磁盘上、名字也对，但**导入设置不是 Sprite**（textureType = Default）
// 时，`Resources.Load<Sprite>` 同样返回 null，同样静默退回剪影。光看文件存在与否查不出来。
// 所以这个检查分三级报告：文件在不在 → 能不能作为 Sprite 加载 → 解析结果是不是兜底。
//
// 【与 RelicAssetParity 是同一条思路（只报不改）】
// 检查项的名字里就写"检查"：它不改任何资产、不生成图，只把差异说出来。
// 生成图是人的决定（美术资源不能自动造），所以这里不给"一键补齐"。

#if UNITY_EDITOR

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Yx3d.Content;
using Yx3d.Logic;
using Yx3d.Orchestration;

namespace Yx3d.EditorTools
{
    public static class EnemyArtAudit
    {
        [MenuItem("yx3d/检查敌人立绘是否齐全")]
        public static void Check()
        {
            IEnemyCatalog catalog = PrototypeContent.BuildEnemies();
            EnemyArtLibrary library = new EnemyArtLibrary();

            List<string> problems = new List<string>();
            List<string> okNames = new List<string>();
            int total = 0;

            foreach (EnemySpec spec in catalog.All)
            {
                total++;

                string assetPath = "Assets/Resources/" + EnemyArtLibrary.ConventionDir + "/" + spec.Id + ".png";

                // 【为什么查 GUID 而不是 File.Exists】File.Exists 依赖"当前工作目录 = 工程根"，
                // 而这在批处理 / 从别处调用 editor 代码时不保证成立。AssetDatabase 只认
                // "这个路径在不在资源库里" —— 顺带把"文件在、但没被导入"这一档也抓出来。
                if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath)))
                {
                    problems.Add(spec.Id + "（" + spec.DisplayName + "）：文件不存在或未导入 → " + assetPath);
                    continue;
                }

                // 文件在，但可能因为导入设置不是 Sprite 而加载不出来 —— 这一层最容易被漏掉。
                Sprite imported = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (imported == null)
                {
                    problems.Add(spec.Id + "（" + spec.DisplayName + "）：文件在，但作为 Sprite 加载失败"
                                 + "（十有八九是 Texture Type 不是 Sprite/2D and UI）");
                    continue;
                }

                // 最后再问一次运行时真正走的那条路，确认两边结论一致。
                Sprite resolved = library.Resolve(spec.Id);
                if (resolved == null || resolved == library.Fallback)
                {
                    problems.Add(spec.Id + "（" + spec.DisplayName + "）：能导入，但运行时解析退回了兜底剪影");
                    continue;
                }

                okNames.Add(spec.DisplayName + "（" + imported.rect.width + "×" + imported.rect.height + "）");
            }

            if (problems.Count == 0)
            {
                Debug.Log("[立绘检查] " + total + " 种敌人全部有专属立绘，兜底次数 "
                          + library.FallbackCount + "：\n  " + string.Join("\n  ", okNames.ToArray()));
                return;
            }

            Debug.LogWarning("[立绘检查] " + total + " 种敌人里有 " + problems.Count + " 个有问题：\n  "
                             + string.Join("\n  ", problems.ToArray())
                             + "\n\n缺图不会报错，只会静默换成程序化剪影 —— 所以这条检查不会自己变红，"
                             + "得有人来点。");
        }
    }
}

#endif
