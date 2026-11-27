// 编辑器工具 · 把开始界面烘焙成场景里的真实对象（S75）
//
// 【为什么要这一步】开始界面原来是 StartOverlayView.Build() 用代码一行行搭出来的：
// 想在编辑器里拖一下标题位置、改一下按钮大小，只能改代码再进 Play 看。
//
// 烘焙之后：
//   · 层级、位置、颜色、字号全在场景里，直接拖；
//   · 运行时 StartSceneHost 会先找场景里的这套（StartOverlayView.BindExisting），
//     找到就只绑事件、不重建 —— 所以你的修改不会被代码覆盖。
//
// 【为什么还要导出贴图】UiKit 的圆角矩形/圆形是 UiSprites **运行时生成**的 Texture2D。
// 这种 Sprite 不能序列化进场景 —— 存下来的引用会在下次打开时变成 None（界面变白框）。
// 所以这里把它们逐张写成 PNG 资产，再把引用指过去。
//
// 【两条路，默认走安全的那条】
//   · Tools/Bake Start UI To Scene（增量）：场景里已有层级就**只补缺失控件**，
//     一个已有的 RectTransform 都不动 —— 手工调好的位置/尺寸不会被推翻。
//   · Tools/Rebuild Start UI（强制）：删掉重建，回到代码默认布局。会丢手工调整，所以先问一遍。
//
// 【为什么从"只能重建"改成两条路】原来的重建是唯一选项，于是每次 UI 代码加一个控件
// （比如 S104 的图鉴），用户就只能重烘一次 —— 而重烘会把他调好的
// Primary (0,−40) 360×68 / Secondary (0,−142) 360×68 全部冲掉，回到代码默认的
// (0,−36)/(0,−116) 340×64。他的原话是"点了烘焙后的界面才正常"，
// 也就是说：**他要的正是重建会丢掉的那一份**。

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class BakeStartUiMenu
{
    private const string ScenePath = "Assets/Scenes/StartScene.unity";
    private const string ArtDir = "Assets/Art/Ui";
    private const string LayerName = "StartUI";

    [MenuItem("Tools/Bake Start UI To Scene (补齐缺失控件)")]
    public static void BakeMenu() { Run(true, false); }

    /// <summary>
    /// 强制重建：删掉现有层级、按代码重新生成。**会丢弃手工调整过的位置/尺寸**。
    /// 只有"想要回到代码默认布局"时才用它 —— 平时用上面那个增量版。
    /// </summary>
    [MenuItem("Tools/Rebuild Start UI (丢弃手工布局)")]
    public static void RebuildMenu() { Run(true, true); }

    /// <summary>不弹窗的版本 —— 给自动化/命令行调用（弹窗会阻塞无人值守的执行）。</summary>
    public static void BakeSilent() { Run(false, false); }

    public static void RebuildSilent() { Run(false, true); }

    private static void Run(bool interactive, bool forceRebuild)
    {
        if (EditorApplication.isPlaying)
        {
            if (interactive) EditorUtility.DisplayDialog("烘焙开始界面", "先退出 Play 模式再烘焙。", "好");
            else Debug.LogError("[Bake] 正在 Play 模式，先退出。");
            return;
        }

        Scene current = SceneManager.GetActiveScene();
        if (current.path != ScenePath)
        {
            if (interactive && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        // ——— 增量模式：保留现有层级，只补缺的控件 ———
        //
        // 【为什么改这个】原来只有"删掉重建"一条路，于是每次改完 UI 代码想更新开始界面，
        // 都得先毁掉手工调好的布局（Primary (0,−40) 360×68 这种），再从头调一遍。
        // 用户的原话是"点了烘焙后的界面才正常"——他要的是那套位置，而重建恰恰会丢它。
        // 现在默认走增量：找到现成的就只补缺失控件（如 S104 的图鉴）并导出新贴图，
        // 一个已有的 RectTransform 都不动。
        if (!forceRebuild)
        {
            GameObject existing = GameObject.Find(LayerName);
            Transform overlay = existing != null ? existing.transform.Find("StartOverlay") : null;
            StartOverlayView view = overlay != null ? overlay.GetComponent<StartOverlayView>() : null;

            if (view != null && view.BindExisting())
            {
                int patched = ExportSprites(existing.transform);
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                EditorSceneManager.SaveScene(SceneManager.GetActiveScene());

                Debug.Log("[Bake] 增量补齐完成：保留了现有布局，补上缺失控件、导出 " + patched
                          + " 张新贴图。要回到代码默认布局请用 Tools/Rebuild Start UI。", view);
                return;
            }

            // 层级残缺（比如被删过一半）—— 增量补不了，提示并退回完整重建。
            Debug.LogWarning("[Bake] 场景里的 " + LayerName + " 层级不完整，改为完整重建。");
        }

        if (interactive && GameObject.Find(LayerName) != null)
        {
            bool ok = EditorUtility.DisplayDialog(
                "重新烘焙",
                "场景里已经有一套「" + LayerName + "」。\n继续会把它整个删掉重建，你在编辑器里做的修改会丢失。",
                "删掉重建", "取消");
            if (!ok) return;
        }

        ClearOld();

        RectTransform layer = UiRoot.CreateLayer(LayerName, false);
        StartOverlayView view2 = StartOverlayView.Create(layer);

        int exported = ExportSprites(layer);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());

        Debug.Log("[Bake] 开始界面已重建（导出贴图 " + exported + " 张 → " + ArtDir
                  + "）。之后可以直接在场景里调，运行时不会再重建。", view2);
    }

    /// <summary>
    /// 清掉上一次烘焙留下的东西。
    ///
    /// 【为什么连 Canvas 一起删】UiRoot 用的是静态引用，编辑器脚本之间会残留；
    /// 只删 StartUI 而留下旧 Canvas，再 CreateLayer 可能得到"第二个 Canvas"——
    /// 表现是画面上一模一样的 UI 叠了两层，点哪个都像失灵。
    /// </summary>
    private static void ClearOld()
    {
        DestroyByName(LayerName);
        DestroyByName("UI (Runtime)");
        DestroyByName("EventSystem (Runtime)");
    }

    private static void DestroyByName(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null) Object.DestroyImmediate(go);
    }

    /// <summary>
    /// 把层级里每个 Image 的 Sprite 落成 PNG 资产，并把引用指过去。
    /// 同一张纹理只导一次（UiSprites 有缓存，同参数的 Sprite 是同一个对象）。
    /// </summary>
    private static int ExportSprites(Transform root)
    {
        Directory.CreateDirectory(ArtDir);

        Image[] images = root.GetComponentsInChildren<Image>(true);
        Dictionary<int, Sprite> done = new Dictionary<int, Sprite>();
        int count = 0;

        for (int i = 0; i < images.Length; i++)
        {
            Image img = images[i];
            if (img.sprite == null || img.sprite.texture == null) continue;

            // 【★ 增量烘焙的坑】上一次烘焙已经把运行时生成的 Sprite 换成了
            // Assets/Art/Ui 下的 PNG 资产。那些纹理 isReadable = false，
            // 再调 EncodeToPNG 会抛 ArgumentException（第一次跑增量就炸在这里）。
            // 已经是资产的直接跳过：它本来就该被复用，不需要再导一遍。
            if (EditorUtility.IsPersistent(img.sprite)) continue;
            if (!img.sprite.texture.isReadable) continue;

            Texture2D tex = img.sprite.texture;
            int id = tex.GetInstanceID();

            Sprite asset;
            if (done.TryGetValue(id, out asset))
            {
                img.sprite = asset;
                continue;
            }

            // 文件名带上尺寸和九宫格边距：同尺寸不同圆角的图不会互相覆盖
            string file = ArtDir + "/ui_" + tex.width + "x" + tex.height
                          + "_b" + Mathf.RoundToInt(img.sprite.border.x) + ".png";

            File.WriteAllBytes(file, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceUpdate);

            TextureImporter imp = AssetImporter.GetAtPath(file) as TextureImporter;
            if (imp != null)
            {
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spriteBorder = img.sprite.border;      // 9-slice 必须带过来
                imp.spritePixelsPerUnit = 100f;
                imp.filterMode = FilterMode.Bilinear;
                imp.mipmapEnabled = false;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }

            asset = AssetDatabase.LoadAssetAtPath<Sprite>(file);
            if (asset == null)
            {
                Debug.LogWarning("[Bake] 贴图导出后读不回来：" + file);
                continue;
            }

            done[id] = asset;
            img.sprite = asset;
            count++;
        }

        return count;
    }
}
