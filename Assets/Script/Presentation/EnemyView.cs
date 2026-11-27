// L4 表现层 · 敌人立牌
//
// 【S14：从"程序化方块"变成"2D 立牌"】
// 对标《菇域幽城》—— "手绘 2D 美术交织于 3D 空间"。敌人是一张贴图，
// 立在场地里、始终正对玩家，被打时左右晃、被击败时向后倒。
//
// 【为什么立牌是"一个 pivot 落在底边的 quad"，而不是 Cube 换成 Plane】
// 三件要做的事里有两件是**绕底边旋转**：受击左右晃、死亡向后倒。
// 若用 Unity 内置 Quad（pivot 在中心），旋转会绕中心 —— 晃一下底边就离地了，
// 倒下去整块牌会陷进地面里一半。所以这里自己建一个 1×1 的 quad，
// 顶点 y 取 [0,1]、原点就在底边中点，于是"绕底边转"是结构自带的，不需要任何补偿公式。
//
// 【为什么不继承旧的 EnemyPoseMath】
// 旧实现用"压高度"表达血量（方块压扁 = 血少）。立牌不能这么干：压高度会把贴图拉变形；
// 而改成"整体变小"又会在单目透视下被读成"它站远了"—— 那正是场景 M 当初修掉的观感 bug。
// 所以立牌的血量改由 **明暗 + 头顶血条** 表达，几何一个字都不动。
//
// 【它仍然不认识逻辑】
// CombatantId 是外面塞进来的字符串。点中之后只往外抛，由 CardBoardView 判断合法性。
// 这一条没变 —— 换成贴图不该动任何交互契约。
//
// 【拾取为什么还走自己的射线】
// 见旧版注释：EventSystem 的结果排序里 Overlay 画布永远排在物理射线之前，
// 而场上有一块铺满屏幕的透明挡板，所以给相机挂 PhysicsRaycaster 那条路走不通。
// 这里继续暴露静态的 Pick()，由 CardBoardView 显式调用。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class EnemyView : MonoBehaviour
{
    /// <summary>逻辑层 CombatantState.Id。被拾取时原样回传，本类不解释它。</summary>
    public string CombatantId;

    // ————————————————————————————————————————————————
    //  时间轴（全部是"秒"与"度"，没有一个值跟场地尺寸有关）
    // ————————————————————————————————————————————————

    /// <summary>出场时长。0.34s ≈ 三四个身位的"砰"。再长就不像弹出来，像是被动画播慢了。</summary>
    private const float SpawnDuration = 0.34f;

    /// <summary>出场起始缩放。**不是 0** —— 从 0 开始会有一帧完全看不见，读起来是"卡了一下"。</summary>
    private const float SpawnFromScale = 0.25f;

    /// <summary>出场时从脚底下多深的地方冒出来。要大于立牌高度，否则一开始就露头了。</summary>
    private const float SpawnRiseHeight = 0.95f;

    /// <summary>受击摇摆时长。与闪白同长，于是"白一下"和"晃一下"是同一拍。</summary>
    private const float HitDuration = 0.26f;

    private const float HitSwayAmplitude = 7.5f;   // 度。再大就会撞到旁边的敌人
    private const float HitSwaySwings = 2f;        // 两个来回：够看清，又不至于一直在抖

    /// <summary>死亡时长：前 55% 向后倒，后 45% 沉下去淡出。两段分开是为了"先看清它倒了"。</summary>
    private const float DeathDuration = 1.0f;
    private const float DeathFallFraction = 0.55f;
    private const float DeathSinkDepth = 0.25f;

    // ————————————————————————————————————————————————
    //  外观
    // ————————————————————————————————————————————————

    /// <summary>空血时压到多暗。不改几何 —— 只改颜色，所以不可能被读成"后退"。</summary>
    private const float MinBrightness = 0.45f;

    /// <summary>被指着时整体放大（提示"点我"）。**等比**放大，底边不动，所以不会被读成"凑近了"。</summary>
    private const float HoverGrow = 1.08f;

    private const float BarGap = 0.16f;         // 血条离立牌顶部多远
    private const float BarWidthFactor = 0.95f; // 血条宽度 = 立牌宽度 × 这个
    private const float BarMinWidth = 0.45f;
    private const float BarMaxWidth = 1.50f;
    private const float BarHeight = 0.075f;

    private static readonly Color BarBackColor = new Color(0.06f, 0.05f, 0.08f, 0.78f);
    private static readonly Color BarFillColor = new Color(0.90f, 0.28f, 0.30f, 1f);
    private static readonly Color ShadowColor = new Color(0.02f, 0.02f, 0.03f, 0.55f);

    /// <summary>挑目标时的提亮色。暖白，与卡牌选中态的黄色系保持一致。</summary>
    private static readonly Color TargetHighlight = new Color(1f, 0.86f, 0.38f);

    // ————————————————————————————————————————————————
    //  状态
    // ————————————————————————————————————————————————

    // ——— 外观引用：预制体里预先挂好就复用，为空则运行时自建 ———
    //
    // 【为什么要可序列化】预制体化的关键不是"看起来像 prefab"，而是**引用由资产保存**：
    // 美术把 Sign 换成模型、把阴影换成贴花，代码一行都不用改。
    // 如果仍然在运行时 new 子物体，那预制体里改了什么都不会生效。
    [SerializeField] private Transform _sign;                 // 立牌本体（pivot 在底边）
    [SerializeField] private Renderer _signRenderer;
    [SerializeField] private BoxCollider _collider;
    [SerializeField] private Transform _shadow;
    [SerializeField] private Renderer _shadowRenderer;
    [SerializeField] private Transform _bars;

    /// <summary>
    /// 这个实例是不是从预制体来的（由宿主在 Instantiate 之后设置）。
    ///
    /// 【为什么要这个标记】预制体的"契约"是它提供 Sign / Shadow / Bars 三个插槽。
    /// 美术在 prefab 里删掉一个时，如果没有这个标记，代码会**默默新建一个** ——
    /// 画面看起来正常，但你改的美术没了。这种静默降级比报错难查得多，
    /// 所以"来自预制体却缺件"必须喊出来。
    /// </summary>
    private bool _fromPrefab;
    private Transform _barFill;
    private Renderer _barFillRenderer;
    private Renderer _barBackRenderer;

    private MaterialPropertyBlock _mpb;
    private Sprite _art;
    private float _aspect = 1f;
    private float _height = 1.4f;
    private float _groundY;
    private Color _baseColor = Color.white;

    private float _spawnElapsed;
    private float _flashTimer;
    private bool _dying;
    private float _deathElapsed;
    private bool _hovered;
    private bool _targetable;
    private bool _built;

    private Camera _camera;

    public int DisplayHp { get; private set; }
    public int DisplayMaxHp { get; private set; }

    /// <summary>是否正在播死亡（播完会自己销毁）。外部一般不用管它。</summary>
    public bool IsDying { get { return _dying; } }

    /// <summary>
    /// 相机该盯的点：立牌**站立时**的视觉中心（世界坐标）。
    ///
    /// 【为什么不能直接拿 transform.position 当焦点 —— S14 立牌化后实测到的回归】
    /// 立牌的 pivot 在底边，所以 `transform.position` 就是**脚底**。用它当焦点有两层问题：
    ///   ① 位置低了整整半个身高（1.45 米的牌子低 0.72 米）；
    ///   ② 更狠的是**抓取时机**：生成流程里 Initialize 会立刻把牌压到"还没冒出来"
    ///      的出场起点（地面下 0.95 米），于是那一刻读到的 y 是 groundY−0.95。
    /// 两者叠加，镜头会比设计值多下压约 24° —— 一进战斗画面就往地上扎。
    /// 而且焦点只在生成时算一次，敌人升上来之后不会再更新，所以它会**一直**低着。
    ///
    /// 这里返回 groundY + 身高一半，与出场抬升 / 死亡下沉**无关**：
    /// 它描述的是"这只敌人在场地里的视觉位置"，不是"它这一帧被画在哪"。
    /// 于是立牌和原来方块版的取景角一致（方块中心 groundY+0.7，立牌中心 groundY+0.72）。
    /// </summary>
    public Vector3 FocusPoint
    {
        get { return new Vector3(transform.position.x, _groundY + _height * 0.5f, transform.position.z); }
    }

    /// <summary>
    /// 屏幕空间名牌（S27）该挂在的世界坐标：立牌**顶边**再高一点。
    ///
    /// 用 `_groundY + _height` 而不是 `transform.position.y + _height`：
    /// 出场时立牌还在往上升（position.y 比 groundY 低 0.95 米），
    /// 拿 position 算的话名牌会从地板下面一路飘上来 —— 而它本来就该"等敌人站定再出现"。
    /// </summary>
    public Vector3 PlateAnchorWorld
    {
        get { return new Vector3(transform.position.x, _groundY + _height * PlateAnchorRatio, transform.position.z); }
    }

    /// <summary>
    /// 名牌锚点的高度比例（相对立牌高度）。1.02 = 刚好在头顶上一点。
    ///
    /// 【为什么是转发 Content 的常量】取景体检（GameFlowHost.CheckEnemyFraming / 场景 R19）
    /// 要在**没有 EnemyView 实例**的地方算同一个点，两边各写一个 1.02 就会悄悄漂移，
    /// 而漂移的表现只是"体检说在画面内、实际跑出去了"。定义只有一份：
    /// `ArenaMath.PlateAnchorHeightRatio`。
    /// </summary>
    public const float PlateAnchorRatio = Yx3d.Content.ArenaMath.PlateAnchorHeightRatio;

    /// <summary>
    /// 世界里那两条血条（S14）的开关。S27 起默认由宿主关掉 ——
    /// 屏幕空间名牌已经显示了数字与条，两条并存会变成同一件事画两遍，
    /// 而且世界条会随距离缩小，远端敌人反而看不见。
    /// 保留开关而不是删掉：探针/编辑器里单独看立牌时它仍然有用。
    /// </summary>
    public void SetWorldBarVisible(bool visible)
    {
        if (_bars == null) return;
        if (_bars.gameObject.activeSelf != visible) _bars.gameObject.SetActive(visible);
    }

    private void Awake()
    {
        _mpb = new MaterialPropertyBlock();
        _groundY = transform.position.y;   // 生成时 GameFlowHost 已经贴过地了，抓住这一刻
    }

    /// <summary>
    /// 建立立牌结构。必须在 AddComponent 之后、且在 Bind 之前调一次。
    /// </summary>
    /// <param name="art">立绘。为 null 时用兜底剪影（见 EnemyArtLibrary）。</param>
    /// <param name="height">立牌世界高度（米）。宽度按贴图比例自动算。</param>
    /// <param name="baseColor">底色。**只有用兜底剪影时才该传种类色**；有专属立绘时传白，否则会把画好的图染色。</param>
#if UNITY_EDITOR
    /// <summary>
    /// 仅编辑器：把一份"干净"的视觉骨架搭出来，供保存成预制体。
    /// 不调用 Initialize（那需要真实的美术与位置），只建结构并把引用写回字段。
    /// </summary>
    public void EditorBuildSkeleton()
    {
        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        BuildShadow(transform);
        BuildSign(transform);
        BuildBars(transform);
    }
#endif

    /// <summary>由宿主在"用预制体实例化"之后调用，用于验证预制体的插槽是否齐全。</summary>
    public void MarkFromPrefab()
    {
        _fromPrefab = true;
    }

    /// <summary>
    /// 校验预制体契约：三个插槽都得有。
    /// 缺件时**报错并说明怎么修**，而不是静默重建 —— 否则美术的改动会被吞掉。
    /// </summary>
    private void ValidateSkin(string slot, bool present)
    {
        if (present || !_fromPrefab) return;

        Debug.LogError("[EnemyView] 预制体缺插槽「" + slot + "」：" + name +
                       "。请检查 Assets/Resources/Enemies/EnemyBillboard.prefab 的引用是否还在" +
                       "（删了子物体就会这样）。本次已用代码兜底重建，但美术改动等于没生效。", this);
    }

    public void Initialize(Sprite art, float height, Color baseColor)
    {
        if (_built) return;
        _built = true;

        // MaterialPropertyBlock 在这里（而不是只在 Awake）兜一次 ——
        // 编辑器里（**非 Play 模式**）AddComponent 不会触发 Awake，于是
        // "在编辑器里把立牌搭起来看一眼"会直接空引用。
        // 这是 Unity 批处理探针实测出来的，不是推测：第一次跑就崩在 ApplyVisual 的 _mpb.Clear()。
        if (_mpb == null) _mpb = new MaterialPropertyBlock();

        _art = art;
        _aspect = EnemyArtLibrary.AspectOf(art);
        _height = height > 0.05f ? height : 1.4f;
        _baseColor = baseColor;

        _groundY = transform.position.y;

        BuildShadow(transform);
        BuildSign(transform);
        BuildBars(transform);

        ApplyVisual();
        FaceCamera();
    }

    // ————————————————————————————————————————————————
    //  结构
    // ————————————————————————————————————————————————

    private void BuildShadow(Transform parent)
    {
        // 预制体里已经有阴影 → 直接复用（美术可以换成贴花/别的网格）
        if (_shadow != null)
        {
            if (_shadowRenderer == null) _shadowRenderer = _shadow.GetComponent<Renderer>();
            if (_shadowRenderer == null)
                Debug.LogError("[EnemyView] 预制体的 Shadow 上没有 Renderer（" + name + "）", this);
            // 预制体里的 Quad 往往是空的（网格/材质是运行时生成的，存不进 prefab）→ 补上
            QuadVisualKit.Ensure(_shadow.gameObject, CenterQuad(), ShadowMaterial());
            return;
        }
        ValidateSkin("Shadow", false);

        GameObject go = new GameObject("Shadow");
        go.transform.SetParent(parent, false);
        // 躺平：绕 X 转 90° 后 quad 的法线朝上，local y 轴对应世界 +Z（阴影的"进深"）
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localPosition = new Vector3(0f, 0.015f, 0f);   // 抬一点，躲开与地面的 z-fighting

        AddQuadVisual(go, CenterQuad(), ShadowMaterial());
        _shadow = go.transform;
        _shadowRenderer = go.GetComponent<Renderer>();
    }

    private void BuildSign(Transform parent)
    {
        // 预制体里已经有立牌 → 复用（可以换成模型、带特效的 quad 等）
        if (_sign != null)
        {
            if (_signRenderer == null) _signRenderer = _sign.GetComponent<Renderer>();
            if (_collider == null) _collider = _sign.GetComponent<BoxCollider>();
            QuadVisualKit.Ensure(_sign.gameObject, SignQuad(), MaterialFor(_art));
            return;
        }
        ValidateSkin("Sign", false);

        GameObject go = new GameObject("Sign");
        go.transform.SetParent(parent, false);

        AddQuadVisual(go, SignQuad(), MaterialFor(_art));
        _sign = go.transform;
        _signRenderer = go.GetComponent<Renderer>();

        // 拾取用的碰撞体。挂在 Sign 上（跟着晃/倒），但保持不变形 —— 立牌的视觉尺寸已经写进 scale，
        // BoxCollider 的 size 是局部 1×1，正好随之缩放。
        _collider = go.AddComponent<BoxCollider>();
        _collider.center = new Vector3(0f, 0.5f, 0f);   // mesh 的 pivot 在底边，所以中心在 y=0.5
        _collider.size = new Vector3(1f, 1f, 0.06f);
        _collider.isTrigger = true;                     // 不做物理阻挡，只用来被射线命中
    }

    private void BuildBars(Transform parent)
    {
        if (_bars != null) return;
        ValidateSkin("Bars", false);

        GameObject root = new GameObject("Bars");
        root.transform.SetParent(parent, false);
        _bars = root.transform;

        GameObject back = new GameObject("BarBack");
        back.transform.SetParent(root.transform, false);
        AddQuadVisual(back, CenterQuad(), BarMaterial());
        _barBackRenderer = back.GetComponent<Renderer>();

        GameObject fill = new GameObject("BarFill");
        fill.transform.SetParent(root.transform, false);
        fill.transform.localPosition = new Vector3(0f, 0f, -0.001f);   // 朝相机偏一点，压在背景之上
        AddQuadVisual(fill, CenterQuad(), BarMaterial());
        _barFill = fill.transform;
        _barFillRenderer = fill.GetComponent<Renderer>();
    }

    private static void AddQuadVisual(GameObject go, Mesh mesh, Material material)
    {
        MeshFilter filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;

        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        if (material != null)
        {
            // 每个用途一份**共享**材质（先后顺序由各自的 renderQueue 决定，见各 Material 工厂）。
            // 不为每个敌人生成材质实例：那会让 DrawCall 随敌人数线性增长，而且逐敌人改颜色要创建一堆材质。
            renderer.sharedMaterial = material;
        }

        renderer.shadowCastingMode = ShadowCastingMode.Off;   // 立牌投出的方影会穿帮，接地感交给 Shadow 那张渐变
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

        float dt = Time.deltaTime;

        if (_spawnElapsed < SpawnDuration) _spawnElapsed += dt;
        if (_flashTimer > 0f) _flashTimer -= dt;

        if (_dying)
        {
            _deathElapsed += dt;
            if (_deathElapsed >= DeathDuration)
            {
                Destroy(gameObject);
                return;
            }
        }

        FaceCamera();
        ApplyVisual();
    }

    /// <summary>
    /// 注入"用来决定朝向的相机"。
    ///
    /// 【为什么不直接用 Camera.main 就完了】Camera.main 依赖相机上有 MainCamera 标签。
    /// 这在常规场景里成立，但它是一条**看不见的前提**：哪天场景里的相机不是主相机
    /// （多相机、或相机挂在别的物体下换了 tag），立牌就会全部朝向错误的方向 ——
    /// 而且不会有任何报错，只会"敌人侧着站"。所以由宿主在生成时把相机显式交进来。
    /// 保留 Camera.main 作为兜底，是为了"直接在编辑器里拖一个 EnemyView 到场景里试"这种用法不至于哑掉。
    /// </summary>
    public void SetCamera(Camera camera)
    {
        if (camera != null) _camera = camera;
    }

    /// <summary>
    /// 立牌始终正对相机（只转 Y —— 立牌不俯仰，俯仰会让它看起来像"躺在地上"）。
    /// </summary>
    private void FaceCamera()
    {
        if (_camera == null) _camera = Camera.main;   // 兜底，见 SetCamera
        if (_camera == null) return;

        Vector3 cp = _camera.transform.position;
        Vector3 sp = transform.position;
        float yaw = EnemyBillboardMath.YawToFaceCamera(cp.x - sp.x, cp.z - sp.z);

        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        if (transform.rotation != q) transform.rotation = q;
    }

    private void ApplyVisual()
    {
        if (!_built) return;

        float spawnT = SpawnDuration > 0f ? Mathf.Clamp01(_spawnElapsed / SpawnDuration) : 1f;
        float hpRatio = DisplayMaxHp > 0 ? Mathf.Clamp01((float)DisplayHp / DisplayMaxHp) : 0f;

        float brightness = EnemyBillboardMath.HpBrightness(hpRatio, MinBrightness);
        float flash = 0f;
        float sway = 0f;
        float fall = 0f;
        float alpha = 1f;
        float sink = 0f;

        if (_dying)
        {
            float d = DeathDuration > 0f ? Mathf.Clamp01(_deathElapsed / DeathDuration) : 1f;
            fall = EnemyBillboardMath.DeathFall(d, DeathFallFraction);
            alpha = EnemyBillboardMath.DeathFade(d, DeathFallFraction);
            sink = EnemyBillboardMath.DeathSink(d, DeathSinkDepth, DeathFallFraction);
        }
        else if (_flashTimer > 0f)
        {
            float p = 1f - _flashTimer / HitDuration;          // 0 = 刚挨打
            flash = EnemyBillboardMath.HitFlash(p);
            sway = EnemyBillboardMath.HitSway(p, HitSwayAmplitude, HitSwaySwings);
        }

        float grow = (_targetable && _hovered) ? HoverGrow : 1f;
        float spawnScale = EnemyBillboardMath.SpawnScale(spawnT, SpawnFromScale);

        // 先算"不含悬停放大"的尺寸 —— 血条要拿它算宽度，否则鼠标划过时血条会跟着抽一下
        float baseH = _height * spawnScale;
        float baseW = EnemyBillboardMath.WidthForHeight(_aspect, baseH);
        float h = baseH * grow;
        float w = baseW * grow;

        if (_sign != null)
        {
            _sign.localScale = new Vector3(w, h, 1f);
            _sign.localRotation = Quaternion.Euler(fall, 0f, sway);
        }

        // 脚底 = 地面 + 出场抬升 + 死亡下沉。pivot 在底边，所以这一条就等于"底边贴地"。
        float rise = EnemyBillboardMath.SpawnRise(spawnT, SpawnRiseHeight);
        Vector3 pos = transform.position;
        float targetY = _groundY + rise + sink;
        if (!Mathf.Approximately(pos.y, targetY))
        {
            pos.y = targetY;
            transform.position = pos;
        }

        // 立牌颜色：底色 →（挑目标时）往高光插值 → 乘血量明暗。
        // alpha 交给死亡淡出，闪白单独走 _Flash（见 shader 注释：闪白必须插值，不能乘）。
        if (_signRenderer != null)
        {
            Color tint = _baseColor;
            if (_targetable) tint = Color.Lerp(tint, TargetHighlight, _hovered ? 0.75f : 0.40f);

            tint = new Color(
                tint.r * brightness,
                tint.g * brightness,
                tint.b * brightness,
                alpha);

            _mpb.Clear();
            _mpb.SetColor("_BaseColor", tint);
            _mpb.SetFloat("_Flash", flash);
            _signRenderer.SetPropertyBlock(_mpb);
        }

        // 接地阴影：随出场淡入、随死亡淡出，宽度跟立牌走
        if (_shadow != null)
        {
            // 用 baseW（不含悬停放大）—— 鼠标划过时影子不该跟着抽一下
            _shadow.localScale = new Vector3(baseW * 1.20f, baseW * 0.32f, 1f);

            if (_shadowRenderer != null)
            {
                Color sc = ShadowColor;
                sc.a *= spawnT * alpha;
                _mpb.Clear();
                _mpb.SetColor("_BaseColor", sc);
                _mpb.SetFloat("_Flash", 0f);
                _shadowRenderer.SetPropertyBlock(_mpb);
            }
        }

        // 血条：挂在根下（不随立牌倒下），宽度稳定、不随悬停跳动
        if (_bars != null)
        {
            _bars.localPosition = new Vector3(0f, h + BarGap, 0f);

            float barW = Mathf.Clamp(baseW * BarWidthFactor, BarMinWidth, BarMaxWidth);
            float fill = EnemyBillboardMath.BarFill(DisplayHp, DisplayMaxHp);
            float fillW = EnemyBillboardMath.BarWidth(barW, fill);

            ApplyBarBlock(_barBackRenderer, barW, BarHeight, BarBackColor, spawnT);
            ApplyBarBlock(_barFillRenderer, fillW, BarHeight * 0.60f, BarFillColor, spawnT);

            if (_barFill != null)
            {
                // 从左边收缩：中心左移半个"缺少的宽度"
                _barFill.localPosition = new Vector3(-(barW - fillW) * 0.5f, 0f, -0.001f);
            }
        }
    }

    private void ApplyBarBlock(Renderer renderer, float width, float height, Color color, float spawnT)
    {
        if (renderer == null) return;

        Transform t = renderer.transform;
        t.localScale = new Vector3(width, height, 1f);

        Color c = color;
        c.a *= Mathf.Clamp01(spawnT);
        _mpb.Clear();
        _mpb.SetColor("_BaseColor", c);
        _mpb.SetFloat("_Flash", 0f);
        renderer.SetPropertyBlock(_mpb);
    }

    // ————————————————————————————————————————————————
    //  对外接口（与方块版本一一对应，交互层不需要知道敌人换了个形状）
    // ————————————————————————————————————————————————

    public void Bind(int hp, int maxHp)
    {
        DisplayHp = hp;
        DisplayMaxHp = maxHp;
        ApplyVisual();
    }

    public void ApplyDamage(int amount)
    {
        DisplayHp -= amount;
        if (DisplayHp < 0) DisplayHp = 0;
        _flashTimer = HitDuration;
        ApplyVisual();
    }

    public void Flash()
    {
        _flashTimer = HitDuration;
    }

    /// <summary>
    /// 立刻跳到"出场播完"的姿态。
    ///
    /// 【为什么需要它】出场动画靠 Time.deltaTime 推进，而**编辑器非 Play 模式**下时间不走：
    /// 那时立牌永远停在第 0 帧 —— 缩到 0.25、还压在地面下 0.95 米（等于根本看不见）。
    /// 给编辑器预览与批处理出图用（S16 加；见 NodeView.SkipIntro 同款）。
    /// </summary>
    public void SkipIntro()
    {
        if (!_built) return;
        if (_spawnElapsed < SpawnDuration) _spawnElapsed = SpawnDuration;
        ApplyVisual();
    }

    /// <summary>
    /// 开始播死亡：向后倒 + 沉下去淡出，播完自己销毁。
    /// 【为什么要单独一个方法】旧版这里复用 Flash()，于是"被打死"和"挨了一拳"长得一模一样。
    /// 击杀是战斗里最该被看清的一件事，它得有自己的动作。
    /// </summary>
    public void Die()
    {
        if (_dying) return;
        _dying = true;
        _deathElapsed = 0f;

        // 死了就不该再被选中（否则单体牌还能点到一个已经倒下的目标）
        if (_collider != null) _collider.enabled = false;

        // 血条立刻撤掉：让"0 血的血条"和"倒下的身体"同框，读起来很怪
        if (_bars != null) _bars.gameObject.SetActive(false);
    }

    /// <summary>
    /// 此刻玩家正在为某张牌挑目标。为真时敌人会亮起来 ——
    /// 否则玩家得点空一次才知道"哦，现在该点敌人"。
    /// 【只改标志位】高亮怎么算全在 ApplyVisual 里，不在这里改 _baseColor ——
    /// 在 setter 里改底色会留下"关掉之后颜色回不去"的隐患。
    /// </summary>
    public void SetTargetable(bool value)
    {
        if (_targetable == value) return;
        _targetable = value;
        ApplyVisual();
    }

    /// <summary>指针是否正指着它（由 CardBoardView 每帧根据射线设置）。</summary>
    public void SetHovered(bool value)
    {
        if (_hovered == value) return;
        _hovered = value;
        ApplyVisual();
    }

    /// <summary>
    /// 换底色。**有专属立绘的敌人不该调它** —— 那会把画好的图染色。
    /// 它现在的用途只剩一个：走兜底剪影时，按种类色号把剪影染成不同颜色，
    /// 于是"同种同色、异种异色"（EnemyPaletteMath / 场景 O）在零美术资源下也成立。
    /// </summary>
    public void SetBaseColor(Color color)
    {
        _baseColor = color;
        ApplyVisual();
    }

    // ————————————————————————————————————————————————
    //  拾取
    //
    //  【为什么用 RaycastNonAlloc 找"最近的敌人"而不是取第一条命中】
    //  射线从相机出发，而相机架在玩家的 CharacterController 里 —— 第一条命中极可能是玩家自己。
    //  所以要扫完全部命中，挑属于 EnemyView 的最近一个。顺带也支持了多敌（谁近点谁）。
    // ————————————————————————————————————————————————

    private static readonly RaycastHit[] Buffer = new RaycastHit[16];

    /// <summary>屏幕坐标下的指针指向哪个敌人。没指到返回 null。</summary>
    public static EnemyView Pick(Camera camera, Vector2 screenPosition)
    {
        if (camera == null) return null;

        Ray ray = camera.ScreenPointToRay(screenPosition);
        int count = Physics.RaycastNonAlloc(ray, Buffer, 200f, ~0, QueryTriggerInteraction.Collide);

        EnemyView best = null;
        float bestDistance = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider col = Buffer[i].collider;
            if (col == null) continue;

            EnemyView view = col.GetComponentInParent<EnemyView>();
            if (view == null) continue;                 // 玩家自己、地面……都不是目标
            if (view.IsDying) continue;                 // 已经倒下、正在消失的那只不该还能被点

            if (Buffer[i].distance < bestDistance)
            {
                bestDistance = Buffer[i].distance;
                best = view;
            }
        }

        return best;
    }

    // ————————————————————————————————————————————————
    //  共享资源：网格 / 材质 / 贴图
    //
    //  【全部是 static 且按需创建】
    //  同一场战斗里的敌人共用同一批网格与材质，所以渲染开销与"敌人数"无关。
    //  材质按 **Sprite** 缓存（不是按敌人）—— 两只黏液怪共用一份材质。
    // ————————————————————————————————————————————————

    private static Mesh _signQuad;
    private static Mesh _centerQuad;
    private static Shader _shader;
    private static Material _shadowMaterial;
    private static Material _barMaterial;
    private static Sprite _shadowSprite;
    private static readonly Dictionary<Sprite, Material> SignMaterials = new Dictionary<Sprite, Material>();

    /// <summary>立牌用：1×1，**pivot 在底边中点**（顶点 y ∈ [0,1]）。</summary>
    private static Mesh SignQuad()
    {
        if (_signQuad == null) _signQuad = BuildQuad(0f, 1f, "EnemySignQuad");
        return _signQuad;
    }

    /// <summary>阴影/血条用：1×1，pivot 在中心。</summary>
    private static Mesh CenterQuad()
    {
        if (_centerQuad == null) _centerQuad = BuildQuad(-0.5f, 0.5f, "EnemyCenterQuad");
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
        // 法线统一朝 -Z（与 Unity 内置 Quad 一致）。shader 是 Cull Off 的 unlit，
        // 法线只用于阴影/探针这类我们已关掉的东西，所以不必逐面算。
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
    /// 【为什么】代码创建的材质不被任何资产引用，打包时 shader 会被剥离 ——
    /// 表现是"编辑器里好好的，出包后敌人变成一团粉红"。
    /// 放进 Resources 是最省事、也不需要动 Graphics Settings 的保底办法。
    /// </summary>
    private static Shader BillboardShader()
    {
        if (_shader != null) return _shader;

        _shader = Resources.Load<Shader>("Shaders/EnemyBillboard");
        if (_shader == null) _shader = Shader.Find("yx3d/EnemyBillboard");

        if (_shader == null)
        {
            Debug.LogError("[EnemyView] 找不到 yx3d/EnemyBillboard 着色器 —— " +
                           "敌人立牌会变成不可见的白块。请确认 Assets/Resources/Shaders/EnemyBillboard.shader 存在。");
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
        // 用 texture 名而不是 sprite 名：从 Resources 取回的 Sprite 子资源名字常常是空的，
        // 于是材质会叫成 "EnemyBillboard()"，在 Profiler / Frame Debugger 里认不出是谁
        string artName = art != null
            ? (art.texture != null ? art.texture.name : art.name)
            : "null";
        m.name = "EnemyBillboard(" + artName + ")";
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
        _shadowMaterial.name = "EnemyBillboardShadow";
        if (s != null && s.texture != null) _shadowMaterial.SetTexture("_BaseMap", s.texture);
        _shadowMaterial.SetColor("_BaseColor", ShadowColor);
        _shadowMaterial.SetFloat("_Flash", 0f);
        _shadowMaterial.SetFloat("_Cutoff", 0.001f);
        _shadowMaterial.renderQueue = 2990;      // 排在立牌**之前**画，这样它天然在脚底下
        return _shadowMaterial;
    }

    private static Material BarMaterial()
    {
        if (_barMaterial != null) return _barMaterial;

        Shader shader = BillboardShader();
        if (shader == null) return null;

        _barMaterial = new Material(shader);
        _barMaterial.name = "EnemyBillboardBar";
        // 不设 _BaseMap → 用 shader 默认的 "white"，于是颜色完全由 _BaseColor 决定
        _barMaterial.SetColor("_BaseColor", Color.white);
        _barMaterial.SetFloat("_Flash", 0f);
        _barMaterial.SetFloat("_Cutoff", 0.01f);
        _barMaterial.renderQueue = 3005;         // 排在立牌**之后**画，这样血条一定压在牌子上
        return _barMaterial;
    }

    /// <summary>
    /// 接地阴影的贴图：一张径向渐变（中心黑、边缘透明），程序化生成，不占资源位。
    /// 【为什么必须有它】没有接地阴影，立牌在透视里就是"浮"着的 ——
    /// 这是 2D 立牌最容易露馅的地方，而它恰好是《菇域幽城》那类美术里最不起眼、也最关键的一层。
    /// </summary>
    private static Sprite ShadowSprite()
    {
        if (_shadowSprite != null) return _shadowSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = "EnemyShadow";
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f;
                float v = (y + 0.5f) / size - 0.5f;
                float d = Mathf.Sqrt(u * u + v * v) * 2f;         // 0 = 中心，1 = 边缘（半径 0.5）

                // 先硬后软的衰减：中心扎实、边缘化开，才像落在地上的一团影子而不是一个灰点
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);                        // smoothstep，边缘更柔

                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, false);

        _shadowSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return _shadowSprite;
    }
}
