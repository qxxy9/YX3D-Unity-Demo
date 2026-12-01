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
    /// <summary>火堆那盏长明光在层级里的名字。夜总会（NightModeDirector）靠它把自己人排除在压暗之外。</summary>
    public const string GlowObjectName = "Glow";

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

    // ——— 外观引用：预制体里挂好就复用，为空则运行时自建（与 EnemyView 同一套约定）———
    [SerializeField] private Transform _sign;
    [SerializeField] private Renderer _signRenderer;
    [SerializeField] private Transform _shadow;
    [SerializeField] private Renderer _shadowRenderer;

    /// <summary>这个实例是否来自预制体（宿主 Instantiate 后设置）。缺插槽时要报错而不是静默重建。</summary>
    private bool _fromPrefab;

    private MaterialPropertyBlock _mpb;
    private Sprite _art;

    /// <summary>
    /// 未揭晓时顶替的中性碑图（C 层）。null = 不做遮蔽，永远显示真实图标。
    ///
    /// 【为什么是"顶替"而不是"盖一层黑"】盖黑之后远处只剩一团暗块，
    /// 玩家分不清"那里有东西只是没看清"和"那里什么都没有"。
    /// 换成一块明确写着"有信息但未揭晓"的碑，走廊才仍然可读。
    /// </summary>
    private Sprite _unknownArt;

    /// <summary>当前是否已揭晓（显示真实图标）。</summary>
    private bool _revealed = true;

    /// <summary>刚揭晓时的一次轻微放大，用来盖住"换图"那一帧。</summary>
    private float _skinPop;

    /// <summary>
    /// 撞墙时的抖动幅度（米）。0 = 不抖。
    ///
    /// 【为什么是"被撞的那块碑自己抖"而不是整个屏幕晃】
    /// 屏幕晃会让人以为受了伤（战斗里那是掉血的信号）；碑抖只表达一件事：
    /// 这块东西挡住了你。它同时也是"这是个实体"的确认 —— 玩家不会以为撞进了空气墙。
    /// </summary>
    private float _shake;

    /// <summary>揭晓演出的进度：&lt;0 = 没在播，0..1 = 正在播。</summary>
    private float _revealPlay = -1f;

    /// <summary>揭晓演出的时长（秒）。压扁 → 换图 → 弹出，总时长就是它。</summary>
    public const float RevealSeconds = 0.42f;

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

    /// <summary>
    /// 黑夜模式的距离可见度（0~1）。与 _visibility 分开存：
    /// 一个管"战斗中收起来"，一个管"太远了看不清"，两条来源不同，
    /// 合成到 alpha 上就行，但**不能共用一个字段** —— 战斗结束时
    /// SetVisible(true) 会把夜间淡出一起清掉，远排节点就突然全亮回来了。
    /// </summary>
    private float _nightAlpha = 1f;

    /// <summary>夜色对立牌颜色的压暗系数（1 = 不压，0 = 纯黑）。</summary>
    private float _nightTint = 1f;

    /// <summary>火堆的长明光。只有休息处节点会有，其余为 null。</summary>
    private Light _glow;

    /// <summary>
    /// 这盏光"设计上"该有的强度。
    /// 【为什么要单独记】实际 intensity 会随黑夜进度在 0 和它之间插值，
    /// 直接读 Light.intensity 拿到的可能是 0，再拿它当基准就永远点不亮了。
    /// </summary>
    public float GlowDesignIntensity { get; private set; }

    /// <summary>有没有火堆光（只有休息处节点有）。</summary>
    public bool HasGlow { get { return _glow != null; } }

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

    /// <summary>由宿主在"用预制体实例化"之后调用。</summary>
    public void MarkFromPrefab() { _fromPrefab = true; }

#if UNITY_EDITOR
    /// <summary>
    /// 仅编辑器：把一份干净的外观骨架搭出来供保存成预制体。
    /// 不调用 Initialize（那需要真实美术与位置），只建结构。
    /// </summary>
    public void EditorBuildSkeleton()
    {
        if (_mpb == null) _mpb = new MaterialPropertyBlock();
        BuildShadow(transform);
        BuildSign(transform);
    }
#endif

    private void ValidateSkin(string slot, bool present)
    {
        if (present || !_fromPrefab) return;

        Debug.LogError("[NodeView] 预制体缺插槽「" + slot + "」：" + name +
                       "。检查 Assets/Resources/Nodes/NodeMarker.prefab 的引用是否还在" +
                       "（删了子物体就会这样）。本次已用代码兜底重建，但美术改动等于没生效。", this);
    }

    private void BuildSign(Transform parent)
    {
        // 预制体里已经有立牌 → 复用
        if (_sign != null)
        {
            if (_signRenderer == null) _signRenderer = _sign.GetComponent<Renderer>();
            // 预制体里的 Quad 是空的（网格/材质运行时生成）→ 补上，否则整个立牌看不见
            QuadVisualKit.Ensure(_sign.gameObject, SignQuad(), MaterialFor(_art));
            return;
        }
        ValidateSkin("Sign", false);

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
        if (_shadow != null)
        {
            if (_shadowRenderer == null) _shadowRenderer = _shadow.GetComponent<Renderer>();
            QuadVisualKit.Ensure(_shadow.gameObject, CenterQuad(), ShadowMaterial());
            return;
        }
        ValidateSkin("Shadow", false);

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

        // 揭晓时的那一下轻微放大，0.15 秒回落到 1 倍。
        if (_skinPop > 0f) _skinPop = Mathf.MoveTowards(_skinPop, 0f, Time.deltaTime * 1.1f);

        // 撞墙抖动：0.14 秒左右衰减完，够短，不会让玩家以为它在动。
        if (_shake > 0f) _shake = Mathf.MoveTowards(_shake, 0f, Time.deltaTime * 0.9f);

        // 揭晓演出：35% 处换图，100% 收尾。
        if (_revealPlay >= 0f)
        {
            _revealPlay += Time.deltaTime / RevealSeconds;

            if (!_revealed && _revealPlay >= 0.35f)
            {
                SetRevealed(true);
                _skinPop = 0f;      // 演出自己负责缩放，不要再叠加"揭晓脉冲"
            }

            if (_revealPlay >= 1f) _revealPlay = -1f;
        }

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
        float spawnScale = EnemyBillboardMath.SpawnScale(spawnT, SpawnFromScale) * (1f + _skinPop);
        float spawnRise = EnemyBillboardMath.SpawnRise(spawnT, SpawnRiseHeight);

        float bob = _bobbing
            ? NodeBillboardMath.IdleBob(_elapsed, IdleBobAmplitude, IdleBobPeriod)
            : 0f;

        float pop = 1f;
        float alpha = 1f;
        float consumeRise = 0f;

        // ——— 揭晓演出（S112）———
        // 前 35% 压到 0.82 倍（蓄力），换图发生在这一瞬；之后从 1.14 弹回 1。
        // 闪白走 shader 的 _Flash —— 和战斗受击闪白是同一个参数，玩家不用重新学一遍。
        float revealFlash = 0f;
        if (_revealPlay >= 0f)
        {
            float rt = Mathf.Clamp01(_revealPlay);

            pop *= rt < 0.35f
                ? Mathf.Lerp(1f, 0.82f, rt / 0.35f)
                : Mathf.Lerp(1.14f, 1f, (rt - 0.35f) / 0.65f);

            revealFlash = rt < 0.35f
                ? Mathf.Lerp(0f, 1f, rt / 0.35f)
                : Mathf.Lerp(1f, 0f, (rt - 0.35f) / 0.35f);
        }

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

        // 黑夜的距离淡出。与"收起"相乘而不是取最小值：两者同时发生时该更淡。
        alpha *= _nightAlpha;

        // 完全收起时连渲染器一起关掉：省掉透明物体的排序与合批开销。
        // 0.001 而不是 0 是因为 _visibility / _nightAlpha 都是浮点插值，可能停在 1e-8 这种值上。
        // 夜间的"远到看不见"与战斗收起走同一条路 —— 它们都该停止渲染，而不只是 alpha = 0。
        bool shouldRender = _visibility * _nightAlpha > 0.001f;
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

            // 撞墙抖动只推 X：这张图是固定在 XZ 平面上的立牌，横向晃最像"被撞了一下"。
            float shakeX = _shake > 0f ? Mathf.Sin(Time.time * 70f) * _shake : 0f;
            _sign.localPosition = new Vector3(shakeX, spawnRise + bob + consumeRise, 0f);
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
            // 先在 RGB 上乘夜色系数，再单独写 alpha：_baseColor 可能已经被
            // 兜底剪影染过色（红叉 / 金店），直接覆盖会把那条语义抹掉。
            Color tint = _baseColor;
            tint = new Color(tint.r * _nightTint, tint.g * _nightTint, tint.b * _nightTint, alpha);

            _mpb.Clear();
            _mpb.SetColor("_BaseColor", tint);
            _mpb.SetFloat("_Flash", revealFlash);
            _signRenderer.SetPropertyBlock(_mpb);
        }

        if (_shadow != null && _shadowRenderer != null)
        {
            // 用 baseW（不含消耗缩放）的一半再 Spread：影子不跟着呼吸、也不跟着被拿走
            _shadow.localScale = new Vector3(baseW * 1.10f, baseW * 0.30f, 1f);

            Color sc = ShadowColor;
            sc.a *= spawnT * _visibility * _nightAlpha;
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
    /// 黑夜模式：按距离给的可见度（0~1）。
    ///
    /// 【为什么要一个阈值再 ApplyVisual】
    /// 每帧都在算距离，而距离每帧只变一点点；不设阈值的话，27 块立牌每帧都重算一遍
    /// 材质属性块（每块一次 SetPropertyBlock），纯属浪费。0.004 是"人眼看不出、
    /// 但 1 秒内一定能攒够"的档位。
    /// </summary>
    public void SetNightAlpha(float value)
    {
        float v = NightModeMath.Clamp01(value);
        if (Mathf.Abs(v - _nightAlpha) < 0.004f) return;
        _nightAlpha = v;
        ApplyVisual();
    }

    /// <summary>黑夜模式：颜色压暗系数（1 = 不压，0 = 纯黑）。火堆 / boss 传 1。</summary>
    public void SetNightTint(float factor)
    {
        float v = Mathf.Clamp01(factor);
        if (Mathf.Abs(v - _nightTint) < 0.004f) return;
        _nightTint = v;
        ApplyVisual();
    }

    /// <summary>
    /// 加一盏长明点光（火堆用）。
    ///
    /// 【为什么火堆要真的有光，而不只是"不压暗"】
    /// 在一条全黑的走廊里，"一块没变暗的贴图"读起来只是"这块图忘了压"。
    /// 而一圈照在墙上的暖光才是"这里有火" —— 玩家会本能地朝光走，
    /// 这正是黑夜模式想让火堆承担的角色（用户原话：只能看到火堆和 boss）。
    /// </summary>
    public void SetGlow(Color color, float range, float intensity)
    {
        if (_glow == null)
        {
            GameObject go = new GameObject(GlowObjectName);
            go.transform.SetParent(transform, false);
            // 放在立牌中上部：光从火堆身上发出来，而不是从脚底的地板下。
            go.transform.localPosition = new Vector3(0f, _height * 0.55f, 0.12f);

            _glow = go.AddComponent<Light>();
            _glow.type = LightType.Point;
            _glow.shadows = LightShadows.None;     // 一盏影子灯在走廊里会把性能吃掉一截
            _glow.renderMode = LightRenderMode.ForcePixel;
        }

        _glow.color = color;
        _glow.range = range;
        GlowDesignIntensity = intensity;
        _glow.intensity = intensity;
    }

    /// <summary>
    /// 按夜色进度点亮这盏火堆光（0 = 白天完全熄灭，1 = 夜里满亮）。
    ///
    /// 【为什么白天要熄灭，而不是"留着但压暗"】这盏光的力气本来就大（8 m 范围、6.5 强度），
    /// 因为它是给漆黑走廊当路标用的。白天留着它，走廊地面会被照出一圈暖色 ——
    /// 和"这堆火只在夜里才该是唯一光源"的设定直接冲突（用户就是这么发现的）。
    /// </summary>
    public void ApplyGlowNight(float t)
    {
        if (_glow == null) return;
        _glow.intensity = Mathf.Lerp(0f, GlowDesignIntensity, Mathf.Clamp01(t));
    }

    /// <summary>
    /// 指定"未揭晓"时用的碑图。传 null 等于关闭遮蔽。
    /// 可以在 Initialize 之后调；会立刻重算一次外观。
    /// </summary>
    public void SetUnknownArt(Sprite art)
    {
        if (ReferenceEquals(_unknownArt, art)) return;
        _unknownArt = art;
        ApplySkin();
    }

    /// <summary>
    /// 揭晓 / 收回真实图标。
    ///
    /// 【为什么不是瞬间静默切换】玩家在 7 米处正盯着它，换图那一帧毫无过渡会像闪屏。
    /// 这里给一次 1.16 倍的轻微放大（_skinPop）再回落 —— 读起来是"它忽然清楚了"，
    /// 而不是"有张图被换掉了"。
    /// </summary>
    public void SetRevealed(bool value)
    {
        if (_revealed == value) return;

        // 演过一次就不再变回碑：那一刻玩家已经看清它是什么了。
        if (!value && _revealLocked) return;

        _revealed = value;
        ApplySkin();
        _skinPop = 0.16f;
    }

    /// <summary>
    /// 把"现在该用哪张图"落到渲染器上。
    ///
    /// 【为什么只换 material，不重建网格】贴图是 material 的 _BaseMap，
    /// 两张图都是 512²（宽高比 1），所以换图不需要动 quad 尺寸。
    /// 将来若有非正方形的碑图，这里要连带重算 _aspect —— 那会让立牌宽度突变一帧。
    /// </summary>
    /// <summary>被玩家撞了一下。只给"挡路的碑"用 —— 普通节点没有碰撞体，撞不到。</summary>
    public void Shake()
    {
        _shake = 0.10f;
    }

    /// <summary>当前是否显示真实图标（而不是未知碑）。</summary>
    public bool IsRevealed { get { return _revealed; } }

    /// <summary>
    /// 演过一次就锁成"已揭晓"。否则 ApplyNightToNodes 每帧都会按"夜里→碑"把它设回碑，
    /// 演出刚换上的图下一帧就没了。
    /// </summary>
    private bool _revealLocked;

    /// <summary>
    /// 揭晓演出（S112）：压扁蓄力 → 换图 + 闪白 → 弹出。
    ///
    /// 【为什么不是"碑碎成两半"】碎片需要额外的 quad、粒子或网格切割，
    /// 而线索只有一个：玩家要在一瞬间读出"这块碑其实是个敌人/事件"。
    /// 缩放 + 闪白（shader 里的 _Flash 本来就有，受击闪白用的同一个）已经足够，
    /// 而且和战斗里的受击闪是同一套语汇 —— 玩家不需要重新学习。
    ///
    /// 【为什么换图放在 35% 处】前 35% 压到 0.82 倍是蓄力，换图那一帧正好在最短处，
    /// 视觉上"图是在缩小的瞬间被换掉的"，比在最大处换更不显眼。
    /// </summary>
    public void PlayReveal()
    {
        if (_revealPlay >= 0f) return;
        _revealPlay = 0f;
        _revealLocked = true;
    }

    private void ApplySkin()
    {
        if (!_built) return;

        Sprite use = (_revealed || _unknownArt == null) ? _art : _unknownArt;
        _aspect = EnemyArtLibrary.AspectOf(use);

        if (_signRenderer != null) _signRenderer.sharedMaterial = MaterialFor(use);
        ApplyVisual();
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
