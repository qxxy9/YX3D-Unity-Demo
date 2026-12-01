// L4 表现层 · 程序化 UI 贴图（圆角矩形 / 圆）
//
// 【为什么不接美术资源】
// 卡框、费用圆、按钮底这些是"结构"不是"美术"—— 圆角、描边、尺寸都要跟着卡牌类型
// 和分辨率变。用图片意味着每换一种颜色就得再导一张。
// 程序化生成还有个关键好处：**零手工步骤**（不必在 Unity 里改导入设置、切 Sprite 类型）。
//
// 【为什么只生成"白色"贴图】
// 一张白色描边贴图 + Image.color 染色，就服务所有卡牌类型。
// 否则 4 种类型 × (底 + 框) 就要 8 张，而且加一种类型就得补一批。
//
// 【9 宫格】圆角矩形必须 Sliced，否则卡片被拉宽时圆角会跟着拉变形。
// 所以贴图很小（刚好容下四个圆角），靠 Sprite.border 声明切片边距。
// 直边区域用常数距离场 —— 沿拉伸方向覆盖度恒定，拉伸不会产生条纹。
//
// 生成一次进静态缓存：同参数只做一次 Texture2D。

using System.Collections.Generic;
using UnityEngine;

public static class UiSprites
{
    private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

    /// <summary>实心圆角矩形（白色，靠 Image.color 染色）。9 宫格。</summary>
    public static Sprite FillRect(int radius) { return MakeRect(radius, 0, false); }

    /// <summary>圆角描边（白色，内部透明）。9 宫格。</summary>
    public static Sprite OutlineRect(int radius, int width) { return MakeRect(radius, width, true); }

    /// <summary>实心圆（白色）。</summary>
    public static Sprite FillCircle(int diameter) { return MakeCircle(diameter, 0); }

    /// <summary>
    /// 实心心形（白色）。用于"生命"的符号 —— 圆点分不出是金币还是血。
    ///
    /// 【为什么程序化画】项目没有 UI 美术资源，而为一个小图标去拉一张图不值得。
    /// 用一个隐函数心形：(x² + y² − 1)³ − x²y³ ≤ 0，尖朝下、两瓣朝上，
    /// 形状在 20–40 px 这个尺度上足够认得出。
    ///
    /// 【为什么不用字符 ❤】字体缺字时会显示成方块，而这个项目的字体是系统字体，
    /// 不能保证每台机器都有那一个字形（见 VitalBadgeView 原来用圆点的注释）。
    /// </summary>
    public static Sprite Heart(int diameter)
    {
        if (diameter < 8) diameter = 8;

        string key = "heart:" + diameter;
        Sprite cached;
        if (Cache.TryGetValue(key, out cached)) return cached;

        Texture2D tex = NewTexture(diameter, diameter);
        Color32[] px = new Color32[diameter * diameter];

        for (int y = 0; y < diameter; y++)
        {
            for (int x = 0; x < diameter; x++)
            {
                // 归一化到 [-1, 1]；y 轴向上（贴图坐标 y=0 在底部）
                float u = (x + 0.5f) / diameter * 2f - 1f;
                float v = (y + 0.5f) / diameter * 2f - 1f;

                // 心形会被公式撑到接近 ±1.3，先压一点，避免贴边被裁
                u *= 1.15f;
                v *= 1.15f;

                float u2 = u * u;
                float v2 = v * v;
                float core = u2 + v2 - 1f;
                float f = core * core * core - u2 * v2 * v;

                // f < 0 在内部。乘一个系数做 1px 左右的软边 —— 太小会锯齿，太大会糊。
                float coverage = Mathf.Clamp01(0.5f - f * 5f);
                px[y * diameter + x] = White(coverage);
            }
        }

        tex.SetPixels32(px);
        tex.Apply();

        Sprite s = Sprite.Create(tex, new Rect(0f, 0f, diameter, diameter),
                                 new Vector2(0.5f, 0.5f), 100f);
        Cache[key] = s;
        return s;
    }

    /// <summary>圆环（白色，内部透明）。</summary>
    public static Sprite OutlineCircle(int diameter, int width) { return MakeCircle(diameter, width); }

    /// <summary>极小的纯白方块，用于纯色条 / 遮罩。</summary>
    public static Sprite Solid()
    {
        Sprite cached;
        if (Cache.TryGetValue("solid", out cached)) return cached;

        Texture2D tex = NewTexture(4, 4);
        Color32[] px = new Color32[16];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(px);
        tex.Apply();

        Sprite s = Sprite.Create(tex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
        Cache["solid"] = s;
        return s;
    }

    // ————————————————————————————————————————————————

    private static Sprite MakeRect(int radius, int borderWidth, bool outline)
    {
        if (radius < 2) radius = 2;
        if (borderWidth > radius) borderWidth = radius;

        string key = "rect:" + radius + ":" + borderWidth + ":" + outline;
        Sprite cached;
        if (Cache.TryGetValue(key, out cached)) return cached;

        int size = radius * 2 + 4;              // 中间留 4px 可拉伸的直边
        float half = size * 0.5f;

        Texture2D tex = NewTexture(size, size);
        Color32[] px = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = RoundRectDistance(x + 0.5f - half, y + 0.5f - half, half, half, radius);
                float coverage = Outline(outline, d, borderWidth);
                px[y * size + x] = White(coverage);
            }
        }

        tex.SetPixels32(px);
        tex.Apply();

        Sprite s = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                                 100f, 0, SpriteMeshType.FullRect,
                                 new Vector4(radius, radius, radius, radius));
        Cache[key] = s;
        return s;
    }

    private static Sprite MakeCircle(int diameter, int borderWidth)
    {
        if (diameter < 6) diameter = 6;

        string key = "circle:" + diameter + ":" + borderWidth;
        Sprite cached;
        if (Cache.TryGetValue(key, out cached)) return cached;

        float r = diameter * 0.5f;
        Texture2D tex = NewTexture(diameter, diameter);
        Color32[] px = new Color32[diameter * diameter];

        for (int y = 0; y < diameter; y++)
        {
            for (int x = 0; x < diameter; x++)
            {
                float dx = x + 0.5f - r;
                float dy = y + 0.5f - r;
                float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
                float coverage = Outline(borderWidth > 0, d, borderWidth);
                px[y * diameter + x] = White(coverage);
            }
        }

        tex.SetPixels32(px);
        tex.Apply();

        Sprite s = Sprite.Create(tex, new Rect(0f, 0f, diameter, diameter), new Vector2(0.5f, 0.5f), 100f);
        Cache[key] = s;
        return s;
    }

    /// <summary>描边覆盖度 = 整体覆盖度 − 内缩 borderWidth 后的覆盖度。</summary>
    private static float Outline(bool outline, float d, int borderWidth)
    {
        float outer = Mathf.Clamp01(0.5f - d);
        if (!outline) return outer;

        float inner = Mathf.Clamp01(0.5f - (d + borderWidth));
        return Mathf.Max(0f, outer - inner);
    }

    /// <summary>
    /// 圆角矩形的有符号距离场（内部为负）。直边处只与到边的距离有关 ——
    /// 所以沿直边方向覆盖度是常数，9 宫格拉伸时不会出现渐变条纹。
    /// </summary>
    private static float RoundRectDistance(float px, float py, float halfW, float halfH, float radius)
    {
        float qx = Mathf.Abs(px) - halfW + radius;
        float qy = Mathf.Abs(py) - halfH + radius;

        float mx = Mathf.Max(qx, 0f);
        float my = Mathf.Max(qy, 0f);

        return Mathf.Min(Mathf.Max(qx, qy), 0f) + Mathf.Sqrt(mx * mx + my * my) - radius;
    }

    private static Color32 White(float alpha)
    {
        return new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
    }

    private static Texture2D NewTexture(int w, int h)
    {
        Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Bilinear;
        t.wrapMode = TextureWrapMode.Clamp;
        return t;
    }
}
