// L4 表现层 · 地图节点立牌贴图索引（"每种节点一张立绘"的唯一入口）
//
// 【与 EnemyArtLibrary / CardArtLibrary 是同一版式，故意如此】
//   卡面走 Resources/Cards/<卡id>
//   敌人走 Resources/Enemies/<敌人id>
//   节点走 Resources/Nodes/<节点种类>
// "加一张图的成本 = 放一个同名文件"，不用改代码、不用配 Inspector、不用重新生成 SO。
// 三条入口写法一致，是为了再加第四类美术（状态图标、道具）时不用重新发明。
//
// 【为什么节点的 key 是"种类"而不是"节点实例 id"】
// 两个宝箱节点（node_chest_01 / node_chest_02）用的是**同一份事件定义**，
// 也应该长得一模一样 —— 玩家的认知是"这是宝箱"，不是"这是 1 号宝箱"。
// 所以 key 从 EventDefId / 节点种类 派生，而不是从实例 id。
// 这样"再放第三个宝箱"不需要任何新图。
//
// 【敌人节点为什么没有专属立绘，看起来却也不像方块】
// 敌人节点说的是"前面有一场仗"，**不该剧透打的是谁**（那是进去才知道的事）。
// 所以它只有一张通用的"战斗"标记，而不是把 slime.png 摆进走廊里。
//
// 【缺图不报错，而且不是白方块】
// 没有任何节点美术资源时，退化成一个**程序化生成的地图钉剪影**（灰度），
// 由调用方按种类染色（绿=事件、蓝=战斗）——于是零美术资源时这套语义依然成立。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Orchestration;

public sealed class NodeArtLibrary
{
    /// <summary>约定入口的目录（Resources 下，不带 "Assets/Resources/" 前缀）。</summary>
    public const string ConventionDir = "Nodes";

    /// <summary>敌人节点的通用 key（不指定打谁）。</summary>
    public const string EnemyKey = "enemy";

    /// <summary>禁行节点的 key（Resources/Nodes/blocked）。</summary>
    public const string BlockedKey = "blocked";

    /// <summary>事件定义 id 的前缀。剥掉它才是"种类" —— 让 resources 里的文件名干净一点。</summary>
    public const string EventIdPrefix = "event_";

    private readonly Sprite _fallback;
    private readonly Dictionary<string, Sprite> _resolved = new Dictionary<string, Sprite>();

    public NodeArtLibrary()
    {
        _fallback = BuildFallbackPin();
    }

    public Sprite Fallback { get { return _fallback; } }

    /// <summary>用兜底剪影的节点数（启动日志用）。</summary>
    public int FallbackCount { get; private set; }

    /// <summary>
    /// 节点种类 → 贴图 key。**这是"放一个文件就能加一种节点"那条约定的定义处。**
    /// 事件定义 id 统一带 "event_" 前缀（见 PrototypeContent.EventNodeIds），剥掉即可。
    /// </summary>
    public static string KeyFor(MapNodeKind kind, string eventDefId)
    {
        if (kind == MapNodeKind.Enemy) return EnemyKey;
        if (kind == MapNodeKind.Blocked) return BlockedKey;

        // 商店（S31）：独立一张图。放一张 Resources/Nodes/shop 进去就会自动用上；
        // 没有图时走兜底剪影 + ColorForKind 的金色，也读得出"这是卖东西的"。
        if (kind == MapNodeKind.Shop) return "shop";
        if (string.IsNullOrEmpty(eventDefId)) return "event";

        return eventDefId.StartsWith(EventIdPrefix)
            ? eventDefId.Substring(EventIdPrefix.Length)
            : eventDefId;
    }

    /// <summary>
    /// 走兜底剪影时按种类染的色。
    /// 【绿=事件、蓝=战斗】这条语义从方块时代延续下来（启动日志里也这么写），
    /// 换成贴着专属立绘的节点之后**不染色**（图自己说明了自己是什么）。
    /// </summary>
    public static Color ColorForKind(MapNodeKind kind)
    {
        if (kind == MapNodeKind.Blocked) return new Color(0.72f, 0.30f, 0.28f);   // 兜底时也得读成"红的、别碰"
        if (kind == MapNodeKind.Shop) return new Color(0.86f, 0.72f, 0.28f);      // 金色 = 钱
        return kind == MapNodeKind.Enemy
            ? new Color(0.30f, 0.55f, 0.95f)
            : new Color(0.35f, 0.80f, 0.45f);
    }

    /// <summary>
    /// 解析某个节点用哪张立绘。**永不返回"缺图"** —— 最差返回兜底剪影。
    /// Resources.Load 每帧调会拖垮帧率，所以正负结果都缓存。
    /// </summary>
    public Sprite Resolve(string key)
    {
        if (string.IsNullOrEmpty(key)) return _fallback;

        Sprite cached;
        if (_resolved.TryGetValue(key, out cached))
        {
            return cached != null ? cached : _fallback;
        }

        Sprite art = LoadConvention(key);
        _resolved[key] = art;                  // null 也缓存
        if (art == null) FallbackCount++;

        return art != null ? art : _fallback;
    }

    /// <summary>这张图是不是"兜底剪影"（= 这个种类没有专属立绘）。</summary>
    public bool IsFallback(Sprite art)
    {
        return art == null || ReferenceEquals(art, _fallback);
    }

    /// <summary>
    /// 约定入口：Resources/Nodes/&lt;key&gt;。
    /// 先按 Sprite 取，取不到再按 Texture2D 取后现造 —— 两种导入设置都认。
    /// </summary>
    private static Sprite LoadConvention(string key)
    {
        string path = ConventionDir + "/" + key;

        Sprite asSprite = Resources.Load<Sprite>(path);
        if (asSprite != null) return asSprite;

        Texture2D tex = Resources.Load<Texture2D>(path);
        if (tex == null) return null;

        return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                             new Vector2(0.5f, 0.5f), 100f);
    }

    // ————————————————————————————————————————————————
    //  兜底剪影（程序化，不需要任何美术资源）
    // ————————————————————————————————————————————————

    private const int FallbackWidth = 128;
    private const int FallbackHeight = 160;

    /// <summary>
    /// 一枚**地图钉**的剪影：圆头 + 收窄的尖尾，中间一个暗一点的内圈。
    ///
    /// 【为什么是地图钉而不是再来一朵蘑菇】敌人已经是一朵蘑菇剪影了。
    /// 两者在同一屏里出现（走廊上站着节点、战斗时站着敌人），形状必须一眼能分开 ——
    /// 否则零美术资源时会看到"两种一模一样的灰蘑菇"，区分只能靠颜色，太弱。
    ///
    /// 【为什么是灰度】它要被 ColorForKind 的颜色**乘**上去，所以底色必须接近白。
    /// </summary>
    private static Sprite BuildFallbackPin()
    {
        Texture2D tex = new Texture2D(FallbackWidth, FallbackHeight, TextureFormat.RGBA32, false);
        tex.name = "NodeFallbackPin";
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Color32[] px = new Color32[FallbackWidth * FallbackHeight];
        for (int y = 0; y < FallbackHeight; y++)
        {
            for (int x = 0; x < FallbackWidth; x++)
            {
                float u = (x + 0.5f) / FallbackWidth;
                float v = (y + 0.5f) / FallbackHeight;   // 0 = 底部

                float alpha = ShapeCoverage(u, v);
                float shade = InnerRing(u, v, alpha);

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

    /// <summary>圆头（圆心在上）+ 尖尾（从底部的尖往上张开接到圆）。带软边。</summary>
    private static float ShapeCoverage(float u, float v)
    {
        // 圆头：圆心 (0.5, 0.66)、半径 0.30
        float cx = (u - 0.5f) / 0.30f;
        float cy = (v - 0.66f) / 0.30f;
        float dCircle = Mathf.Sqrt(cx * cx + cy * cy);

        // 尖尾：v ∈ [0.02, 0.52]，半宽从 0 线性张开到 0.30（正好接住圆）
        float dTail = 2f;
        if (v >= 0.02f && v <= 0.52f)
        {
            float halfW = 0.30f * ((v - 0.02f) / 0.50f);
            dTail = halfW <= 0.001f ? 2f : Mathf.Abs(u - 0.5f) / halfW;
        }
        else if (v > 0.52f)
        {
            dTail = 2f;
        }

        float d = Mathf.Min(dCircle, Mathf.Max(dTail, 0f));
        return SoftEdge(1f - d, 0.02f);
    }

    /// <summary>圆头里挖一个暗一点的内圈 —— 让"地图钉"读起来是个洞，而不是一个实心球。</summary>
    private static float InnerRing(float u, float v, float coverage)
    {
        if (coverage <= 0.01f) return 0f;

        float cx = (u - 0.5f) / 0.30f;
        float cy = (v - 0.66f) / 0.30f;
        float d = Mathf.Sqrt(cx * cx + cy * cy);
        return d < 0.55f ? 0.74f : 1f;
    }

    private static float SoftEdge(float inside, float softness)
    {
        if (softness <= 0f) return inside > 0f ? 1f : 0f;
        return Mathf.Clamp01(inside / softness);
    }
}
