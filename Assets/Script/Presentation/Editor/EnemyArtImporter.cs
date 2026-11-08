// L4 表现层 · 敌人立牌贴图的导入设置（编辑器侧）
//
// 【为什么必须有它，而不是"放张图进去就行了"】
// 把一张 PNG 丢进 Resources/Enemies/ 之后，Unity 的默认导入会做几件对立牌不利的事：
//   · 按 Default(Texture2D) 导入 → 不是 Sprite，取用时要多绕一步
//   · 开 mipmap → 近距离看不出来，但立牌是一张贴图铺满屏幕上很大一块，mip 只会让它变糊
//   · 压缩（DXT/ETC）→ 立绘的暗色描边周围会出现色块，抠图边缘会出现一圈脏边
//   · Wrap 设成 Repeat → 立牌的 UV 是 0~1，理论上不越界，但一旦有浮点抖动就会看到边缘重复
// 这四条都不会报错，只会在某个距离上"看着有点脏"。所以做成自动的。
//
// 【为什么按目录匹配而不是按文件名】
// 与 EnemyArtLibrary 的约定入口（Resources/Enemies/<敌人id>）保持一致 ——
// 那条约定的价值就是"加一张图 = 放一个同名文件、不用配置"。
// 如果导入设置还要逐张手配，这个价值就没了。
//
// 【作用范围】只认 Assets/**/Resources/Enemies/ 与 Assets/**/Resources/Nodes/ 下的贴图。
// S16 把节点也从方块改成了立牌，两者用的是同一个 shader、同一套"带 alpha 的立绘"要求，
// 所以导入设置必须一致 —— 分成两个导入器只会让它们慢慢跑偏。
// 刻意**不**接管 Resources/Cards —— 卡面是另一套（带九宫格切片、尺寸不同），
// 顺手改掉它属于"没被要求就动别人的东西"。

using UnityEditor;
using UnityEngine;

internal sealed class EnemyArtImporter : AssetPostprocessor
{
    /// <summary>接管的目录（都带前后斜杠，避免 "MyEnemies/" 这种同后缀目录被误命中）。</summary>
    private static readonly string[] TargetDirs =
    {
        "/Resources/Enemies/",
        "/Resources/Nodes/",
    };

    /// <summary>贴图导入前调一次。这里把立牌需要的设置一次性写死，之后放图的人不需要知道这些。</summary>
    private void OnPreprocessTexture()
    {
        string normalized = assetPath.Replace('\\', '/');
        if (!InTargetDir(normalized)) return;

        TextureImporter importer = assetImporter as TextureImporter;
        if (importer == null) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.spritePivot = new Vector2(0.5f, 0.5f);

        // 抠过图，边缘全是半透明像素；不开这个，Unity 会把透明区域的 RGB 一起平均，
        // 立绘描边外缘会出现一圈灰边
        importer.alphaIsTransparency = true;

        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.maxTextureSize = 1024;

        // 立牌贴图总共就几张、每张不到 1MB，用不着为它省这点体积，
        // 而压缩带来的色块在立绘上非常显眼
        importer.textureCompression = TextureImporterCompression.Uncompressed;

        // 不给平台单独覆盖（默认走上面的设置）
        importer.ClearPlatformTextureSettings("Android");
        importer.ClearPlatformTextureSettings("iPhone");
        importer.ClearPlatformTextureSettings("Standalone");
    }

    private static bool InTargetDir(string normalizedPath)
    {
        for (int i = 0; i < TargetDirs.Length; i++)
        {
            if (normalizedPath.Contains(TargetDirs[i])) return true;
        }
        return false;
    }

    /// <summary>重新导入后调一次，把结果念出来 —— 配图时第一眼就看这行。</summary>
    private static void OnPostprocessAllAssets(
        string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        for (int i = 0; i < imported.Length; i++)
        {
            string normalized = imported[i].Replace('\\', '/');
            if (!InTargetDir(normalized)) continue;

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(imported[i]);
            if (tex == null) continue;

            Debug.Log("[EnemyArtImporter] " + System.IO.Path.GetFileName(imported[i])
                      + " → " + tex.width + "×" + tex.height
                      + "，比例 " + ((float)tex.width / tex.height).ToString("0.000")
                      + "（立牌宽度会按这个比例算）", tex);
        }
    }
}
