// L4 表现层 · 敌人立牌贴图索引（"每个敌人一张立绘"的唯一入口）
//
// 【与 CardArtLibrary 是同一版式，故意如此】
// 卡面走 Resources/Cards/<卡id>，敌人走 Resources/Enemies/<敌人id>。
// "加一张图的成本 = 放一个同名文件"，不用改代码、不用配 Inspector、不用重新生成 SO。
// 两条入口的写法保持一致，是为了以后加第三类美术（场景道具、状态图标）时不用重新发明。
//
// 【为什么走约定入口，而不是给 EnemySpec 加一个 spritePath 字段】
// EnemySpec 属 L1（禁 UnityEngine），既带不了 Sprite，也不该知道"画什么"。
// 更要紧的是：核心层（Logic + Orchestration）的指纹被 Tools/core-fingerprint.sh 守着，
// 改它等于在"核心层没被改动"这条验收标准上开口子。
// 立牌是**纯表现层**的事，所以它就该在表现层解决 —— 一行核心层代码都不用动。
//
// 【缺图不报错，而且不是白方块】
// 一张立绘都没有时，退化成一个**程序化生成的菌类剪影**（灰度、带斑点），
// 交给调用方按种类色号染色。于是"菇域幽城"式的敌人即使零美术资源也立得起来，
// 而且能一眼看出是两个不同的种类 —— 而不是两块分不清的白色纸片。
// （这正是 EnemyPaletteMath 那条"同种同色"规则继续有效的地方。）

using System.Collections.Generic;
using UnityEngine;

public sealed class EnemyArtLibrary
{
    /// <summary>约定入口的目录（Resources 下，不带 "Assets/Resources/" 前缀）。</summary>
    public const string ConventionDir = "Enemies";

    private readonly Sprite _fallback;
    private readonly Dictionary<string, Sprite> _resolved = new Dictionary<string, Sprite>();

    public EnemyArtLibrary()
    {
        _fallback = BuildFallbackMushroom();
    }

    /// <summary>没有任何专属立绘时用的那张（程序化菌类剪影，可能为 null 但正常不会）。</summary>
    public Sprite Fallback { get { return _fallback; } }

    /// <summary>用默认图的敌人数（启动日志用）。</summary>
    public int FallbackCount { get; private set; }

    /// <summary>
    /// 解析某个敌人用哪张立绘。**永不返回"缺图"** —— 最差返回兜底剪影。
    /// Resources.Load 每帧调会拖垮帧率，所以正负结果都缓存（负缓存见 CardArtLibrary 的说明）。
    /// </summary>
    public Sprite Resolve(string enemyId)
    {
        if (string.IsNullOrEmpty(enemyId)) return _fallback;

        Sprite cached;
        if (_resolved.TryGetValue(enemyId, out cached))
        {
            return cached != null ? cached : _fallback;
        }

        Sprite art = LoadConvention(enemyId);
        _resolved[enemyId] = art;                  // null 也缓存
        if (art == null) FallbackCount++;

        return art != null ? art : _fallback;
    }

    /// <summary>这张图是不是"兜底剪影"（= 这个敌人没有专属立绘）。配图时第一眼看的就是它。</summary>
    public bool IsFallback(Sprite art)
    {
        return art == null || ReferenceEquals(art, _fallback);
    }

    /// <summary>
    /// 约定入口：Resources/Enemies/&lt;敌人id&gt;。
    /// 先按 Sprite 取，取不到再按 Texture2D 取后现造 —— 两种导入设置都认，
    /// 省掉"我先去把 Texture Type 改成 Sprite"这一步（同 CardArtLibrary）。
    /// </summary>
    private static Sprite LoadConvention(string enemyId)
    {
        string path = ConventionDir + "/" + enemyId;

        Sprite asSprite = Resources.Load<Sprite>(path);
        if (asSprite != null) return asSprite;

        Texture2D tex = Resources.Load<Texture2D>(path);
        if (tex == null) return null;

        return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                             new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>贴图宽高比（宽/高）。Sprite 缺失或高度为 0 时回退 1，别让立牌变成一根针。</summary>
    public static float AspectOf(Sprite sprite)
    {
        if (sprite == null) return 1f;
        Rect r = sprite.rect;
        if (r.height <= 0f) return 1f;
        return r.width / r.height;
    }

    // ————————————————————————————————————————————————
    //  兜底剪影（程序化，不需要任何美术资源）
    // ————————————————————————————————————————————————

    private const int FallbackWidth = 128;
    private const int FallbackHeight = 160;

    /// <summary>
    /// 一朵菌菇的剪影：椭圆菌盖 + 收窄菌柄 + 菌盖上的斑点。
    ///
    /// 【为什么是灰度而不是彩色】它要被 EnemyPaletteMath 给的种类色**乘**上去，
    /// 所以底色必须是白的（乘完才等于那个色）。斑点稍暗，染色后仍看得出纹理。
    ///
    /// 【为什么画在代码里而不是存一张 PNG】它是"缺资源时的兜底"，不该占用资源位；
    /// 而且程序化的形状可以随时改，不必重新导出图片。
    /// </summary>
    private static Sprite BuildFallbackMushroom()
    {
        Texture2D tex = new Texture2D(FallbackWidth, FallbackHeight, TextureFormat.RGBA32, false);
        tex.name = "EnemyFallbackMushroom";
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Color32[] px = new Color32[FallbackWidth * FallbackHeight];
        for (int y = 0; y < FallbackHeight; y++)
        {
            for (int x = 0; x < FallbackWidth; x++)
            {
                // 归一化到 [0,1]，v 从底部往上（贴图默认 v 轴向上）
                float u = (x + 0.5f) / FallbackWidth;
                float v = (y + 0.5f) / FallbackHeight;

                float alpha = ShapeCoverage(u, v);
                float shade = SpeckleShade(u, v, alpha);

                byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255f), 0, 255);
                px[y * FallbackWidth + x] = new Color32(g, g, g, a);
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);

        return Sprite.Create(tex, new Rect(0f, 0f, FallbackWidth, FallbackHeight),
                             new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>形状覆盖度（带 1.5px 软边）。菌盖在下、菌柄在上？——不：菌盖在上半，菌柄在下半。</summary>
    private static float ShapeCoverage(float u, float v)
    {
        // 菌盖：圆心 (0.5, 0.63)、半径 (0.47, 0.34) 的椭圆
        float cx = (u - 0.5f) / 0.47f;
        float cy = (v - 0.63f) / 0.34f;
        float cap = Mathf.Sqrt(cx * cx + cy * cy);          // <1 在盖内

        // 菌柄：底部略宽的柱体，从 v=0 长到 v=0.62（伸进菌盖里接住）
        float stemHalf = 0.17f + 0.06f * (1f - Mathf.Clamp01(v / 0.62f));
        float stem = Mathf.Abs(u - 0.5f) / stemHalf;
        float stemV = v <= 0.62f ? 1f : 2f;

        float d = Mathf.Min(cap, Mathf.Max(stem, stemV) );
        return SoftEdge(1f - d, 0.012f);
    }

    /// <summary>菌盖上的斑点：在盖内按确定的伪随机格子压暗一点。</summary>
    private static float SpeckleShade(float u, float v, float coverage)
    {
        if (coverage <= 0.01f) return 0f;

        float cx = (u - 0.5f) / 0.47f;
        float cy = (v - 0.63f) / 0.34f;
        bool inCap = cx * cx + cy * cy < 0.82f;
        if (!inCap) return 1f;

        // 两个不同频率的正弦叠加当"斑点"：确定性、无随机数、无 state
        float s = Mathf.Sin(u * 31.4f) * Mathf.Sin(v * 27.2f);
        return s > 0.55f ? 0.78f : 1f;
    }

    /// <summary>把符号距离变成 0~1 的软边覆盖度。inside = 1 - d。</summary>
    private static float SoftEdge(float inside, float softness)
    {
        if (softness <= 0f) return inside > 0f ? 1f : 0f;
        return Mathf.Clamp01(inside / softness);
    }
}
