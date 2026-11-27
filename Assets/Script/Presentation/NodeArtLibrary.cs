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
// 【★ S92：事件类收成两档 —— 火堆一张图，其余全是问号】
// 改动前四种事件各有一张图（火堆/宝箱/神龛/尸堆）。收的理由是**路径信息不可用**：
// 事件节点摊在三列上，一局只走其中一列，多出来的图只是"每加一种事件就多一张要核的图"。
// 现在：**火堆**独立（回血是路线决策，必须看得见），**宝箱/神龛/尸堆/祭坛**共用问号
// （它们都是"顺路拿点什么"，抽到什么进面板才知道），**商店**独立（唯一的可预期交易）。
// 旧图 chest / corpse_pile 留在 Resources 里没删：想恢复分图时改 KeyFor 一行即可。
//
// 【敌人节点为什么没有专属立绘，看起来却也不像方块】
// 敌人节点说的是"前面有一场仗"，**不该剧透打的是谁**（那是进去才知道的事）。
// 所以它只有一张通用的"战斗"标记，而不是把 slime.png 摆进走廊里。
//
// 【缺图不报错，而且不是白方块】
// 没有任何节点美术资源时，退化成一个**程序化生成的地图钉剪影**（灰度），
// 由调用方按种类染色（绿=事件、蓝=战斗）——于是零美术资源时这套语义依然成立。
//
// 【★ 但"兜底"是开发期的安全网，不是给玩家看的外观（2026-11-19 补）】
// 兜底地图钉**每种缺图节点都长成同一枚钉子**，只差颜色。实测后果：商店（金钉）和
// 血锈的尸堆（绿钉）在走廊里像"同一族道具的两个变体"，玩家会来问"这两个是不是一类节点"。
// 那是资产漏做伪装成设计选择 —— 所以现在每种节点都必须有自己的图，
// 缺图由 GameFlowHost.ReportMissingNodeArt 当场报一条 Warning（同 key 只报一次）。
// 节点图统一 512×512、透明背景；收尾工具见 Tools/node-art/finish_node_icon.py。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Orchestration;

public sealed class NodeArtLibrary
{
    /// <summary>约定入口的目录（Resources 下，不带 "Assets/Resources/" 前缀）。</summary>
    public const string ConventionDir = "Nodes";

    /// <summary>敌人节点的通用 key（不指定打谁）。</summary>
    public const string EnemyKey = "enemy";

    /// <summary>精英节点的 key（S61）：Resources/Nodes/elite —— 必须和普通战斗一眼分开。</summary>
    public const string EliteKey = "elite";

    /// <summary>Boss 节点的 key（S61）：Resources/Nodes/boss。</summary>
    public const string BossKey = "boss";

    /// <summary>禁行节点的 key（Resources/Nodes/blocked）。</summary>
    public const string BlockedKey = "blocked";

    /// <summary>
    /// 事件节点的 key（S92）：宝箱 / 神龛 / 尸堆 / 祭坛共用这一张「问号」。
    /// 一局里**抽到什么就进什么**，进来才知道 —— 除了下面那个火堆。
    /// </summary>
    public const string EventKey = "event";

    /// <summary>
    /// 火堆（休息处）的事件定义 id。**只有它从问号里独立出来**（S92 第二次调整）。
    ///
    /// 【为什么火堆不能藏进问号】它是全图唯一的回血点，而玩家一条路平均只撞见 0.76 个
    /// （40% 的局一个都没有）。回血是**路线决策**，不是惊喜：能看见，玩家才会算
    /// "再打一场还是绕去火堆"；藏起来，这个决定就变成抽奖。
    /// 而宝箱 / 神龛 / 尸堆都是"顺路拿点什么"，藏起来反而更有味道。
    ///
    /// 【为什么写成字符串常量而不是引用 EventNodeIds】本类在表现层，
    /// 引用内容层只为了一个字符串不值得；代价是两边改名会不同步 ——
    /// 所以 GameFlowHost.PlaceNode 缺图时会报 Warning，改坏了当场看得见。
    /// </summary>
    public const string RestSiteEventId = "event_rest_site";

    /// <summary>未揭晓用的中性碑图 key（C 层）。与"问号"刻意区分：问号已经属于事件节点。</summary>
    public const string UnknownKey = "unknown";

    private readonly Sprite _fallback;
    private readonly Dictionary<string, Sprite> _resolved = new Dictionary<string, Sprite>();

    /// <summary>未揭晓用的碑图。null 也缓存一次（缺图时不该每次都去 Resources 里撞）。</summary>
    private Sprite _unknown;
    private bool _unknownLoaded;

    public NodeArtLibrary()
    {
        _fallback = BuildFallbackPin();
    }

    /// <summary>
    /// "还没走到跟前"时用的中性碑图（C 层）。
    ///
    /// 【为什么缺图时返回 null 而不是兜底剪影】
    /// 兜底剪影是"这个种类没有专属立绘"的降级，它仍然按种类染色（蓝=战斗、绿=事件）。
    /// 拿它当"未知"等于把类型写在脸上 —— 遮蔽全失效，还看不出来是错的。
    /// 宁可返回 null，让调用方明确关闭遮蔽（节点直接显示真实图标），行为可预测。
    /// </summary>
    public Sprite Unknown
    {
        get
        {
            if (_unknownLoaded) return _unknown;
            _unknownLoaded = true;
            _unknown = LoadConvention(UnknownKey);

            if (_unknown == null)
            {
                Debug.LogWarning("[NodeArtLibrary] 缺 Resources/Nodes/unknown.png —— " +
                                 "黑夜模式的「未揭晓」立牌不会生效（节点会直接显示真实图标）。" +
                                 "补图：python Tools/node-art/make_unknown.py Assets/Resources/Nodes/unknown.png");
            }

            return _unknown;
        }
    }

    public Sprite Fallback { get { return _fallback; } }

    /// <summary>用兜底剪影的节点数（启动日志用）。</summary>
    public int FallbackCount { get; private set; }

    /// <summary>
    /// 节点种类 → 贴图 key。**这是"放一个文件就能加一种节点"那条约定的定义处。**
    ///
    /// 【S92：eventDefId 已经不影响返回値了】所有事件共用一把「问号」。
    /// 参数留着是因为**将来真出现"必须一眼认出来"的事件**（比如强制战斗的伏击点）时，
    /// 这里就是唯一要改的一行 —— 那时它才重新有意义。现在传什么都返回 "event"。
    /// </summary>
    public static string KeyFor(MapNodeKind kind, string eventDefId)
    {
        if (kind == MapNodeKind.Enemy) return EnemyKey;

        // 精英 / boss（S61）：各一张图。**这是"风险—回报"能成立的前提** ——
        // 玩家必须在**走进去之前**就看出"这一排有个更硬的东西"，
        // 否则他只有踩上去才知道，那就不叫取舍，叫埋伏。
        if (kind == MapNodeKind.Elite) return EliteKey;
        if (kind == MapNodeKind.Boss) return BossKey;

        if (kind == MapNodeKind.Blocked) return BlockedKey;

        // 商店（S31）：独立一张图。它是全图唯一"可预期的交易"，必须能看见。
        if (kind == MapNodeKind.Shop) return "shop";

        // 火堆（S92）：独立一张图 —— 它是唯一"必须能看见"的事件，理由见 RestSiteEventId。
        if (eventDefId == RestSiteEventId) return "rest_site";

        // 其余事件：一律问号（S92，理由见文件头）。
        return EventKey;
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

        // 精英 = 紫、boss = 深红（S61）。**兜底时也要分得开** ——
        // 缺图的那天，这两种节点仍然得比"普通战斗（蓝）"更吓人一点。
        if (kind == MapNodeKind.Elite) return new Color(0.62f, 0.42f, 0.95f);
        if (kind == MapNodeKind.Boss) return new Color(0.86f, 0.26f, 0.30f);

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
