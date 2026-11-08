// L4 表现层 · 地图节点立牌
//
// 【S16：从"程序化方块"变成"2D 立牌"】
// 与敌人立牌（EnemyView）同一条路：一张贴图立在场地里。
// 换掉它的直接原因有两个：
//   ① **方块自带 BoxCollider** —— 它在走廊里是一堵能撞的墙，玩家得绕着走。
//      而节点的语义是"走到附近就触发"，本来就不该挡路。立牌不带碰撞体，这个问题消失。
//   ② 贴图比"绿方块/蓝方块"能说的话多得多：篝火就是篝火，宝箱就是宝箱。
//
// 【★ S23：节点**不** billboard（固定朝向）】
// S16 时它和敌人一样每帧转向相机。实测下来这是错的 —— 敌人转向你是"它注意到你了"，
// 节点转向你只是"一张贴纸在追着我的脸"：走廊里每 2.4 m 一排，玩家偏半步整排牌子一起扭；
// 横着走时像一圈图标绕着你转，读不出"这里有个固定的东西"。
// 现在它们统一朝来路（−Z），像立式指示牌。代价与理由见 NodeBillboardMath.FixedFacingYaw。
//
// 【为什么 pivot 也必须在底边】
// 与 EnemyView 同一个理由（见那边的长注释）：立牌的一切动作都是绕底边的，
// 用 Unity 内置 Quad（pivot 在中心）会让"浮起来"变成"中心上移、脚离地"。
// 这里另有一条：待机浮动是**只改 y** 的动作，pivot 在底边时"整体上移"才是干净的位移。
//
// 【为什么待机浮动加在 Sign 子物体上，而不是根物体】
// 根物体的 y 就是"脚底该在哪"（射线吸附的结果）。把浮动写进根，会让
//   · 接地阴影跟着一起浮（影子离地，立牌立刻显得飘在半空）
//   · 外面的代码（触发器、寻路）读到的是"被浮动的坐标"，每次读都不一样
// 所以浮动只加在 Sign 上：影子不动、坐标不动，只有画面在呼吸。
//
// 【它不认识逻辑】
// 与 EnemyView 一致：节点 id、事件定义 id 都是外面塞进来的字符串，本类不解释。
//
// 【为什么不用 EnemyView 复用一份代码】
// 结构像，但职责差得远：敌人要血条、要受击、要倒伏、要可拾取；节点要浮动、要消耗消失、
// 且**绝不能有碰撞体**。硬并成一个类会长出一堆 `if (isEnemy)`。
// 共用的是**几何**（NodeBillboardMath 直接调 EnemyBillboardMath 的按比例求宽），
// 以及同一个 shader（Cull Off 双面，固定朝向下从背后看是同一张图的镜像）。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class NodeView : MonoBehaviour
{
    // ————————————————————————————————————————————————
    //  时间轴（全是"秒"与"米"，没有一个值跟场地尺寸有关）
    // ————————————————————————————————————————————————

    private const float SpawnDuration = 0.30f;
    private const float SpawnFromScale = 0.30f;
    private const float SpawnRiseHeight = 0.90f;   // 从地下冒出来，同敌人

    private const float IdleBobAmplitude = 0.055f; // 待机浮动 ±5.5 厘米。再大会像在跳
    private const float IdleBobPeriod = 2.6f;      // 一次呼吸 2.6 秒

    private const float ConsumeRiseHeight = 0.35f;
    private const float ConsumeHoldFraction = 0.35f;

    /// <summary>收起/展开地图标记的淡入淡出时长（秒）。</summary>
    private const float VisibilityFade = 0.22f;

    /// <summary>接地阴影的颜色与尺寸（与敌人同一个观感来源）。</summary>
    private static readonly Color ShadowColor = new Color(0.02f, 0.02f, 0.03f, 0.50f);

    // ————————————————————————————————————————————————
    //  状态
    // ————————————————————————————————————————————————

    private Transform _sign;
    private Renderer _signRenderer;
    private Transform _shadow;
    private Renderer _shadowRenderer;

    private MaterialPropertyBlock _mpb;
    private Sprite _art;
    private float _aspect = 1f;
    private float _height = 1.0f;
    private float _groundY;
    private Color _baseColor = Color.white;

    private float _elapsed;
    private bool _built;

    private bool _consuming;
    private float _consumeElapsed;

    /// <summary>地图标记当前该不该露出来（战斗中收起）。</summary>
    private bool _mapVisible = true;

    /// <summary>
    /// 待机浮动开不开。禁行节点（×）要关掉 —— 呼吸感是"可以踩"的信号，
    /// 一块写着"走不通"的牌子不该给出这个信号。
    /// </summary>
    private bool _bobbing = true;

    /// <summary>收起的实际进度（0~1），用来做淡出而不是硬切。</summary>
    private float _visibility = 1f;

    /// <summary>正在播"被消耗"的消失动作。</summary>
    public bool IsConsuming { get { return _consuming; } }

    /// <summary>
    /// 建立立牌结构。必须在 AddComponent 之后调一次。
    /// </summary>
    /// <param name="art">立绘。为 null 时用兜底剪影（见 NodeArtLibrary）。</param>
    /// <param name="height">立牌世界高度（米）。宽度按贴图比例自动算。</param>
    /// <param name="baseColor">底色。**只有用兜底剪影时才该传种类色**，有专属立绘时传白。</param>
    /// <param name="facingYaw">固定朝向（绕 Y，度）。传 NodeBillboardMath.FixedFacingYaw 即朝来路。</param>
    public void Initialize(Sprite art, float height, Color baseColor, float facingYaw)
    {
        if (_built) return;
        _built = true;

        // 编辑器非 Play 模式下 AddComponent 不触发 Awake，所以这里兜一次（EnemyView 踩过同一个坑）
        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        _art = art;
        _aspect = EnemyArtLibrary.AspectOf(art);
        _height = height > 0.05f ? height : 1.0f;
        _baseColor = baseColor;

        _groundY = transform.position.y;

        // 朝向只在这里定一次。后台不再碰它 —— 这就是"节点不 billboard"的全部实现，
        // 也是它和 EnemyView 唯一的结构性差异（敌人那边每帧 FaceCamera）。
        transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);

        BuildShadow(transform);
        BuildSign(transform);

        ApplyVisual();
    }

    // ————————————————————————————————————————————————
    //  结构
    // ————————————————————————————————————————————————

    private void BuildSign(Transform parent)
    {
        GameObject go = new GameObject("Sign");
        go.transform.SetParent(parent, false);

        AddQuadVisual(go, SignQuad(), MaterialFor(_art));
        _sign = go.transform;
        _signRenderer = go.GetComponent<Renderer>();

        // 【刻意不加任何 Collider】
        // 节点靠距离触发（MapNodeTrigger 的距离轮询），不需要被射线打到；
        // 方块时代那个 BoxCollider 是个真 bug —— 它在走廊里是一堵能撞的墙。
        //
        // 【★ 2026-10-17 唯一的例外】禁行节点（MapNodeKind.Blocked）由 GameFlowHost
        // **事后**补一个 CapsuleCollider，且它不许挂在这里：本类只管画，不管挡路。
        // 那是"这条路能不能走"的语义，属于编排/内容层；画一张红叉是表现层的事。
    }

    private void BuildShadow(Transform parent)
    {
        GameObject go = new GameObject("Shadow");
        go.transform.SetParent(parent, false);
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // 躺平，法线朝上
        go.transform.localPosition = new Vector3(0f, 0.015f, 0f);     // 抬一点躲 z-fighting

        AddQuadVisual(go, CenterQuad(), ShadowMaterial());
        _shadow = go.transform;
        _shadowRenderer = go.GetComponent<Renderer>();
    }

    private static void AddQuadVisual(GameObject go, Mesh mesh, Material material)
    {
        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;

        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        if (material != null) renderer.sharedMaterial = material;

        renderer.shadowCastingMode = ShadowCastingMode.Off;   // 立牌投的方影会穿帮
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    // ————————————————————————————————————————————————
    //  每帧
    // ————————————————————————————————————————————————

    private void Update()
    {
        if (!_built) return;

        _elapsed += Time.deltaTime;

        float visibilityTarget = _mapVisible ? 1f : 0f;
        if (!Mathf.Approximately(_visibility, visibilityTarget))
        {
            _visibility = Mathf.MoveTowards(_visibility, visibilityTarget,
                                            VisibilityFade > 0f ? Time.deltaTime / VisibilityFade : 1f);
        }

        if (_consuming)
        {
            _consumeElapsed += Time.deltaTime;
            if (_consumeElapsed >= NodeBillboardMath.ConsumeDefaultDuration)
            {
                Destroy(gameObject);     // 连触发器一起销毁，绝不留一块看不见还在跑的东西
                return;
            }
        }

        // 【这里**不**转朝向】S23 起节点固定朝来路，转动逻辑整个删掉了。
        // 保留每帧 ApplyVisual 是因为待机浮动 / 出场 / 消耗 / 收起都靠它推进。
        ApplyVisual();
    }

    private void ApplyVisual()
    {
        if (!_built) return;

        float spawnT = SpawnDuration > 0f ? Mathf.Clamp01(_elapsed / SpawnDuration) : 1f;
        float spawnScale = EnemyBillboardMath.SpawnScale(spawnT, SpawnFromScale);
        float spawnRise = EnemyBillboardMath.SpawnRise(spawnT, SpawnRiseHeight);

        float bob = _bobbing
            ? NodeBillboardMath.IdleBob(_elapsed, IdleBobAmplitude, IdleBobPeriod)
            : 0f;

        float pop = 1f;
        float alpha = 1f;
        float consumeRise = 0f;

        if (_consuming)
        {
            float d = NodeBillboardMath.ConsumeDefaultDuration > 0f
                ? Mathf.Clamp01(_consumeElapsed / NodeBillboardMath.ConsumeDefaultDuration)
                : 1f;

            pop = NodeBillboardMath.ConsumePop(d);
            alpha = NodeBillboardMath.ConsumeFade(d, ConsumeHoldFraction);
            consumeRise = NodeBillboardMath.ConsumeRise(d, ConsumeRiseHeight);
            bob = 0f;      // 开始消失时停掉呼吸，否则"被拿走"和"还在飘"两条动作打架
        }

        // 战斗中收起（见 SetVisible）。乘在 alpha 上而不是硬删 —— 硬切会在模式切换那一帧"闪一下"。
        alpha *= _visibility;

        // 完全收起时连渲染器一起关掉：省掉透明物体的排序与合批开销。
        // 0.001 而不是 0 是因为 _visibility 是浮点插值，可能停在 1e-8 这种值上。
        bool shouldRender = _visibility > 0.001f;
        if (_signRenderer != null && _signRenderer.enabled != shouldRender) _signRenderer.enabled = shouldRender;
        if (_shadowRenderer != null && _shadowRenderer.enabled != shouldRender) _shadowRenderer.enabled = shouldRender;

        // 先算不含消耗的尺寸：阴影要拿它算宽度
        float baseH = _height * spawnScale;
        float baseW = EnemyBillboardMath.WidthForHeight(_aspect, baseH);

        float h = baseH * pop;
        float w = baseW * pop;

        if (_sign != null)
        {
            _sign.localScale = new Vector3(w, h, 1f);
            _sign.localPosition = new Vector3(0f, spawnRise + bob + consumeRise, 0f);
        }

        // 根物体的 y 始终是"脚底"（= 地面的 y），一个字都不动 —— 见文件头
        Vector3 pos = transform.position;
        if (!Mathf.Approximately(pos.y, _groundY))
        {
            pos.y = _groundY;
            transform.position = pos;
        }

        if (_signRenderer != null)
        {
            Color tint = _baseColor;
            tint = new Color(tint.r, tint.g, tint.b, alpha);

            _mpb.Clear();
            _mpb.SetColor("_BaseColor", tint);
            _mpb.SetFloat("_Flash", 0f);
            _signRenderer.SetPropertyBlock(_mpb);
        }

        if (_shadow != null && _shadowRenderer != null)
        {
            // 用 baseW（不含消耗缩放）的一半再 Spread：影子不跟着呼吸、也不跟着被拿走
            _shadow.localScale = new Vector3(baseW * 1.10f, baseW * 0.30f, 1f);

            Color sc = ShadowColor;
            sc.a *= spawnT;
            _mpb.Clear();
            _mpb.SetColor("_BaseColor", sc);
            _mpb.SetFloat("_Flash", 0f);
            _shadowRenderer.SetPropertyBlock(_mpb);
        }
    }

    // ————————————————————————————————————————————————
    //  对外
    // ————————————————————————————————————————————————

    /// <summary>
    /// 被消耗：先胀一下，再上飘淡出，播完自己销毁。
    /// 由 MapNodeTrigger 在"请求确认生效"之后调用 —— 不是走进半径的那一刻。
    /// </summary>
    public void Consume()
    {
        if (_consuming) return;
        _consuming = true;
        _consumeElapsed = 0f;
        ApplyVisual();
    }

    /// <summary>
    /// 关掉/打开待机浮动。禁行节点用（见 _bobbing 的注释）。
    /// 可以在 Initialize 之后随时调 —— 它会立刻重算一次视觉。
    /// </summary>
    public void SetBobbing(bool value)
    {
        if (_bobbing == value) return;
        _bobbing = value;
        ApplyVisual();
    }

    /// <summary>
    /// 战斗中把地图标记收起来（淡出），回到探索时再展开。
    ///
    /// 【为什么必须收】走廊里节点每 3 米一个，而敌人开在玩家身前 3 米 ——
    /// 于是一进战斗，敌人正好站在**下一个节点标记**那个位置上。
    /// 画面上会出现"敌人站在篝火里"，读起来像是 bug（实测出图看到的）。
    ///
    /// 【为什么不是硬 SetActive(false)】模式切换那一帧会闪一下；
    /// 而且触发器还在跑（它要等请求确认），硬关会打断它自己的状态机。
    /// </summary>
    public void SetVisible(bool value)
    {
        if (_mapVisible == value) return;
        _mapVisible = value;

        // 编辑器非 Play 模式下 Time.deltaTime 为 0，插值永远不推进 —— 于是"收起"在
        // 编辑器里根本看不到（批处理出图探针正好踩到这个）。那种情况下直接给到位。
        if (!Application.isPlaying)
        {
            _visibility = value ? 1f : 0f;
            ApplyVisual();
        }
    }

    /// <summary>
    /// 立刻跳到"出场播完"的姿态。
    ///
    /// 【为什么需要它】出场动画靠 Time.deltaTime 推进，而**编辑器非 Play 模式**下时间不走：
    /// 那时立牌永远停在第 0 帧 —— 缩到 0.30、还压在地面下 0.90 米（等于根本看不见）。
    /// 给编辑器预览、批处理出图、以及"把立牌拖进场景先看一眼"用。
    /// </summary>
    public void SkipIntro()
    {
        if (!_built) return;
        if (_elapsed < SpawnDuration) _elapsed = SpawnDuration;
        ApplyVisual();
    }

    // ————————————————————————————————————————————————
    //  共享资源（网格 / 材质 / 贴图）
    //
    //  与 EnemyView 同样做成 static + 按需创建：同屏所有节点共用一份几何与材质。
    //  【为什么没有直接复用 EnemyView 的私有副本】那是 S14 已经验收过的代码，
    //  为了省这几十行去改它，风险不划算 —— 立牌材质一旦写错，表现是"出包后节点变粉红"，
    //  编辑器里完全看不出来。等下一次真的要动敌人立牌时再并过去。
    // ————————————————————————————————————————————————

    private static Mesh _signQuad;
    private static Mesh _centerQuad;
    private static Shader _shader;
    private static Material _shadowMaterial;
    private static Sprite _shadowSprite;
    private static readonly Dictionary<Sprite, Material> SignMaterials = new Dictionary<Sprite, Material>();

    private static Mesh SignQuad()
    {
        if (_signQuad == null) _signQuad = BuildQuad(0f, 1f, "NodeSignQuad");
        return _signQuad;
    }

    private static Mesh CenterQuad()
    {
        if (_centerQuad == null) _centerQuad = BuildQuad(-0.5f, 0.5f, "NodeCenterQuad");
        return _centerQuad;
    }

    private static Mesh BuildQuad(float y0, float y1, string name)
    {
        Mesh m = new Mesh();
        m.name = name;
        m.vertices = new[]
        {
            new Vector3(-0.5f, y0, 0f),
            new Vector3( 0.5f, y0, 0f),
            new Vector3(-0.5f, y1, 0f),
            new Vector3( 0.5f, y1, 0f),
        };
        m.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
        };
        m.normals = new[]
        {
            new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, -1f),
            new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, -1f),
        };
        m.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        m.RecalculateBounds();
        return m;
    }

    /// <summary>
    /// shader 走 Resources 而不是 Shader.Find 优先。
    /// 代码创建的材质不被任何资产引用，打包时 shader 会被剥离 —— 表现是出包后变粉红。
    /// 与 EnemyView 用的是**同一个** shader（立牌只需要"把贴图带 alpha 画上去"这一件事）。
    /// </summary>
    private static Shader BillboardShader()
    {
        if (_shader != null) return _shader;

        _shader = Resources.Load<Shader>("Shaders/EnemyBillboard");
        if (_shader == null) _shader = Shader.Find("yx3d/EnemyBillboard");

        if (_shader == null)
        {
            Debug.LogError("[NodeView] 找不到 yx3d/EnemyBillboard 着色器 —— " +
                           "节点立牌会变成不可见的白块。请确认 Assets/Resources/Shaders/EnemyBillboard.shader 存在。");
        }

        return _shader;
    }

    private static Material MaterialFor(Sprite art)
    {
        Material cached;
        if (art != null && SignMaterials.TryGetValue(art, out cached) && cached != null) return cached;

        Shader shader = BillboardShader();
        if (shader == null) return null;

        Material m = new Material(shader);
        string artName = art != null
            ? (art.texture != null ? art.texture.name : art.name)
            : "null";
        m.name = "NodeBillboard(" + artName + ")";
        if (art != null && art.texture != null) m.SetTexture("_BaseMap", art.texture);
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Flash", 0f);
        m.SetFloat("_Cutoff", 0.02f);
        m.renderQueue = 3000;

        if (art != null) SignMaterials[art] = m;
        return m;
    }

    private static Material ShadowMaterial()
    {
        if (_shadowMaterial != null) return _shadowMaterial;

        Shader shader = BillboardShader();
        if (shader == null) return null;

        Sprite s = ShadowSprite();
        _shadowMaterial = new Material(shader);
        _shadowMaterial.name = "NodeBillboardShadow";
        if (s != null && s.texture != null) _shadowMaterial.SetTexture("_BaseMap", s.texture);
        _shadowMaterial.SetColor("_BaseColor", ShadowColor);
        _shadowMaterial.SetFloat("_Flash", 0f);
        _shadowMaterial.SetFloat("_Cutoff", 0.001f);
        _shadowMaterial.renderQueue = 2990;    // 排在立牌之前画，天然在脚底下
        return _shadowMaterial;
    }

    /// <summary>接地阴影贴图：径向渐变（中心黑、边缘透明），程序化生成，不占资源位。</summary>
    private static Sprite ShadowSprite()
    {
        if (_shadowSprite != null) return _shadowSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "NodeShadow";
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f;
                float v = (y + 0.5f) / size - 0.5f;
                float d = Mathf.Sqrt(u * u + v * v) * 2f;

                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);        // smoothstep，边缘更柔

                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);

        _shadowSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return _shadowSprite;
    }
}
