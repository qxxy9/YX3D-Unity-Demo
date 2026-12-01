// L4 表现层 · 流程宿主（组合根）
//
// 它是唯一同时认识"编排层"和"Unity 对象"的地方 —— 分层从这里缝合：
//   向下：创建 GameFlow / 卡库 / 遭遇表（L3 → L1/L0）
//   向上：驱动卡牌看板、状态面板、敌人视觉、相机（L3 完全不认识这些）
//
// 每帧顺序（与 Player 那套同构，都是"跑一帧 → 统一提交"）：
//   ① GameFlow.Tick()      —— 内部是 稳态 Step → 安全点 Commit → 发战斗奖励
//                             三者由编排层自己按序完成，宿主不拆开调
//   ② ApplyModeEdges()     —— 观测模式变化，做 L4 该做的事（让角色站住、放敌人、锁镜头）
//   ③ SyncInputLocks()     —— 把"此刻能不能走 / 能不能转视角"同步进 PlayerData
//   ④ Presenter.Tick()     —— 异步播放逻辑层已经算完的事件流水
//
// 【S6 起 UI 换成 uGUI】原先的 IMGUI 占位（CombatHudView / CardChoiceView）已删除：
// 它们只是为了让机制先跑起来。uGUI 才有悬停、选中、扇形排布这些东西可言。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Yx3d.Content;
using Yx3d.Data;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class GameFlowHost : MonoBehaviour
{
    [Header("原型参数")]
    [Tooltip("整局种子。0 = 每局现取一个（地图与洗牌都跟着变）；非 0 = 复现该局。\n" +
             "开局日志里会把本局真正用的种子打出来 —— 想重放就把它填回来。")]
    [SerializeField] private int seed = 0;

    // 【为什么原来的 nodeTriggerRadius 字段被删掉了（2026-10-17）】
    // 它曾经是"节点的触发半径"。加了横排之后，同一排的半径必须比单排小
    // （否则三并排从中间走过去必然先踩中间那个，"三选一"根本不成立），
    // 于是半径变成**每个节点各不相同**，由 NodeRowMath.RadiusForRow 从排内间距反推。
    // 留着一个"全局半径"字段就成了第二处真源：Inspector 里改它，布局校验看不到；
    // 校验按 0.585 算完通过了，游戏里仍按 1.4 触发 —— 正是最难查的那类错。
    // 现在唯一真源是 NodeRowMath，要改半径就改那边的常量（然后重跑 verify.sh）。

    [Tooltip("敌人立牌的世界高度（米）。宽度按各自贴图的宽高比自动算，所以这个数只管\"多高\"。")]
    [SerializeField] private float enemyHeight = 1.45f;

    [Tooltip("相邻两个敌人的中心距（米）。**只在走廊里摆敌人时用**。\n" +
             "★ 它被两条不等式夹住：下限 ≥ 立牌宽（否则两只立牌叠在一起），" +
             "上限 ≤ 2×(走廊净半宽 1.95 − 立牌半宽)（否则最外侧插墙）。\n" +
             "S16 曾把它当成 0.85：那个数来自一次「把间距当成最外侧偏移」的推导（差 2 倍），" +
             "而 0.85 < 立牌宽 —— 结果是两只敌人互相重叠。详见 NodeLayout.CorridorEnemySpacing。")]
    [SerializeField] private float enemySpacing = NodeLayout.CorridorEnemySpacing;

    [Tooltip("节点立牌的世界高度（米）。比敌人矮一截 —— 它是路上的标记，不该抢敌人的视觉重量。")]
    [SerializeField] private float nodeArtHeight = 1.05f;

    [Tooltip("当前关卡走廊的净半宽（米）。用来在启动时**实测**立牌会不会插墙。\n" +
             "exit-8 实测 1.95（净宽 3.9）。换关卡要改这个数 —— 它只是给告警用的，不参与摆放。")]
    [SerializeField] private float corridorHalfWidth = NodeLayout.CorridorHalfWidth;

    [Header("卡牌")]
    [Tooltip("**默认**卡面插画在 Resources 下的路径（不带扩展名）。每张卡自己的图走 " +
             "Resources/Cards/<卡id>，找不到才用这张。")]
    [SerializeField] private string cardArtResourcePath = "Cards/card_art_default";

    [Tooltip("手牌整体缩放。卡面与间距同步放大 —— 嫌牌小就调这一个数。")]
    [SerializeField] private float cardScale = 1.25f;

    [Tooltip("相邻两张牌的中心距（未缩放单位）。调大 = 重叠更少，最大到 190 就是完全不重叠。")]
    [SerializeField] private float cardSpacing = 152f;

    [Header("查看面板")]
    [Tooltip("打开它 = 抽牌堆/弃牌堆**忠实显示真实顺序**。默认关。\n" +
             "DrawPile 的尾部就是下一张要抽的牌，照抄等于把\"下一张是什么\"告诉玩家 —— " +
             "那是难度变化，不是显示偏好。调试想看成序时才打开。")]
    [SerializeField] private bool faithfulPileOrder = false;

    public GameFlow Flow { get; private set; }

    private Player _player;
    private PlayerInputReader _input;
    private CameraController _camera;
    private CombatPresenter _presenter;
    private CardBoardView _board;
    private StatusPanelView _status;
    private DeckOverlayView _deckView;

    /// <summary>撞墙反馈的冷却（秒）。不冷却的话贴着墙蹭会每帧触发，碑抖成筛子。</summary>
    private float _bumpCooldown;

    /// <summary>商店面板（S31）。每帧读 Flow.Shop.Session，null 就隐藏。</summary>
    private ShopPanelView _shopPanel;
    private EventBannerView _eventBanner;

    /// <summary>选牌面板（S31）：升级 / 删牌共用。</summary>
    private DeckPickerView _deckPicker;

    // ——— 战斗节拍（S34）———
    // 逻辑层通过 `CombatManager.PresentationBusy` 问"你还在播吗"，为真就不推进回合。
    private readonly CombatBeatPlayer _beats = new CombatBeatPlayer();
    private int _lastIntentCount;
    private int _lastTurnEndsSeen;
    private float _lastTurnEndTime;
    private int _phaseTrailSeen;
    private bool _enemyBeatQueued;

    // ——— S27：三块真正的 HUD ———
    private PlayerHudView _playerHud;
    private GoldBadgeView _goldBadge;
    private ActBadgeView _actBadge;
    private VitalBadgeView _vitalBadge;

    // ——— S82：地图的坐标系 ———
    //
    // 【★ 为什么不能直接用 _player.transform 当节点原点】
    // 节点的世界坐标是 `原点 + 原点.right × OffsetX + 原点.forward × OffsetZ`。
    // 以前原点是**玩家**，于是"地图长在哪、朝哪边"取决于玩家此刻站在哪、朝哪看 ——
    // 而 SpawnNodes() 在读档应用位置**之前**就跑了（Start 里 318 行 vs 336 行），
    // 那一刻玩家还在场景初始位姿（主走廊起点、朝 +Z）。
    //
    // 后果（用户实测报的"二层是反的/位置不对"）：读档进第 2 层时，
    // 27 个节点全部长回**主走廊**，而玩家被恢复到存档位置（右侧大房间）——
    // 走回走廊才看得到节点，而且顺序是从 boss 往回。
    //
    // 地图属于"层"，不属于"玩家此刻的位姿"。所以原点改成一个隐身的 MapOrigin，
    // 由 TryResolveLayerOrigin 按层摆好；玩家在哪、朝哪都不影响地图。
    private Transform _mapOrigin;
    private EnemyPlateView _plates;

    /// <summary>局内暂停菜单（S130）：继续 / 音量 / 回开始界面。</summary>
    private PauseMenuView _pause;
    private RelicBarView _relicBar;

    /// <summary>遗物资产表。遗物栏读它的 `Icon`（S26 留下的那个挂点）。</summary>
    private RelicCatalogAsset _relicAsset;

    // ——— S66：存档 ———
    /// <summary>启动时读到的档（null = 这一局是新开的）。</summary>
    private RunSnapshot _resume;

    /// <summary>上一帧是不是在战斗里 / 有没有模态。用来识别"刚离开"的那个时刻。</summary>
    private bool _wasInCombat;
    private bool _hadModal;

    /// <summary>初始化期间不写档 —— 那时 Run 还没填满，写下去会得到一份"半个局"。</summary>
    private bool _suppressSave = true;

    // ——— S69：结束界面 ———
    private EndOverlayView _endOverlay;

    // ——— S78：换层黑场 ———
    private const float FadeSeconds = 0.55f;
    private Image _fade;
    private float _fadeFrom;

    /// <summary>结束界面开着（= 这一局已经结束，不该再有任何交互）。</summary>
    private bool _endVisible;

    // ——— S93：黑夜模式 ———

    /// <summary>灯光 + 后处理总闸。由 Start 创建，战斗会临时把它关掉。</summary>
    private NightModeDirector _night;

    /// <summary>
    /// 这一局要不要黑夜。**开局定一次，之后整局不变**（S113）。
    ///
    /// 来源优先级：存档（这一局自己的属性）&gt; 玩家在开始界面的勾选（新局 / 旧档）。
    /// 之所以不再每帧读 PlayerPrefs：黑夜会改地图结构（× 换成内容），
    /// 而地图是进这一局时按种子生成的 —— 中途改"要不要黑夜"没有意义，只会让
    /// 画面和地图各说一套。见 ResolveNightMode。
    /// </summary>
    private bool _nightWanted;

    /// <summary>开发者在调参表里有没有开放这个玩法（MarkerStyle.nightMode）。</summary>
    private bool _styleAllowsNight = true;

    private float _nightNear = NightModeMath.DefaultNearDistance;
    private float _nightFar = NightModeMath.DefaultFarDistance;
    private float _nightFloor = NightModeMath.DefaultTintFloor;

    /// <summary>
    /// C 层：走到这个距离以内才揭晓"这一格到底是什么"。
    /// 大于 near 才有意义 —— 否则"看清了但还不知道是什么"会同时发生。
    /// </summary>
    private float _nightReveal = NightModeMath.DefaultRevealDistance;

    /// <summary>
    /// 黑夜模式：所有节点外观统一成"未知碑"，走到跟前也不揭晓（只能踩进去才知道）。
    /// 关掉就退回"走近揭晓"的规则。
    /// </summary>
    private bool _nightUnifiedLook = true;

    /// <summary>黑夜契约：每踏进一个节点失去多少生命（0 = 不扣）。</summary>
    private int _nightNodeCost = NightModeMath.DefaultNodeHpCost;

    /// <summary>黑夜契约：走进篝火回复多少生命。</summary>
    private int _nightRestGain = NightModeMath.DefaultRestHpGain;

    /// <summary>有 boss 的那一排的 z 偏移。用来判断"这个 × 是不是守门的"。</summary>
    private float _guardRowZ = float.NaN;

    private readonly List<EnemyView> _enemies = new List<EnemyView>();

    /// <summary>
    /// 场上一个地图节点的记账条目。
    ///
    /// 【为什么把 id / 立牌 / 挡板绑在一个结构里，而不是三个平行列表】
    /// 三个列表（ids、views、blockers）只要有一处漏 push，就会错位 ——
    /// 而错位的表现是"消耗了 A 的挡板还在、B 的立牌却没了"，查起来要人命。
    /// </summary>
    private sealed class MapNodeEntry
    {
        public string Id;
        public NodeView View;

        /// <summary>只有禁行节点（×）有挡板。其余为 null。</summary>
        public CapsuleCollider Blocker;

        /// <summary>节点种类。夜间豁免（火堆 / boss 不被黑暗吃掉）要按它判断。</summary>
        public MapNodeKind Kind;

        /// <summary>
        /// 夜里**不**被暗掉、也不随距离淡出的节点：火堆与 boss。
        ///
        /// 【为什么是这两个】用户的原话是"只能看到火堆和 boss"。
        /// 火堆是路线决策的锚点（要回血就得找得到它）；boss 是这一层的终点，
        /// 让它在任何距离都亮着，玩家才知道"往哪走是有意义的"。
        /// 其余节点（战斗 / 问号 / 商店 / 精英 / ×）一律要走近才看得清 ——
        /// 那才是"不知道自己会去哪里"。
        /// </summary>
        public bool NightExempt;

        /// <summary>已经交给立牌去播淡出了 —— 它自己会 Destroy。</summary>
        public bool Retired;
    }

    /// <summary>
    /// 场上的地图节点。干两件事：
    ///   ① 进战斗时把标记收起来（见 NodeView.SetVisible）—— 否则敌人（开在身前 3 m）
    ///      会正好站在下一个节点标记那里，画面上是"敌人站在篝火里"；
    ///   ② 每帧把"已消耗"的节点收走（见 SweepResolvedNodes）——
    ///      **同一排的会一起走**，包括没被踩过的那个和 ×。
    /// </summary>
    private readonly List<MapNodeEntry> _nodes = new List<MapNodeEntry>();

    /// <summary>
    /// 本局真正摆出来的那张节点表。**不是**手写教学关的副本 —— 它是 NodeMapGenerator 按种子生成的。
    ///
    /// 【为什么要留着它，而不是每次现生成】
    /// ① 整排消耗要靠它算"谁和谁同排"（RowResolver）；
    /// ② 战场地要按"这个节点在哪个 z"算视线锥（NodeOffsetZ）——
    ///    要是那边现生成一次，随机地图下拿到的就是**另一张表**，
    ///    boss 位置对不上只是运气好的时候。
    /// </summary>
    private List<MapNodeSpec> _mapNodes;

    private Transform _enemyFocus;

    /// <summary>排面的父物体（S30）：这一排敌人 + 焦点都是它的子物体。</summary>
    private Transform _enemyRoot;

    /// <summary>
    /// 本场排面的**横轴**（S30）。焦点重算必须沿它投影 —— 写死世界 X 会在
    /// "排面沿 Z 铺开"时完全空转（两只敌人 x 相同，重算前后差 0.00 m，
    /// 看起来"✓ 已收到幸存者中点"，其实什么都没做）。2026-10-22 实测踩到。
    /// </summary>
    private Vector3 _formationLateral = Vector3.right;
    private CardArtLibrary _cardArt;
    private EnemyArtLibrary _enemyArt;
    private NodeArtLibrary _nodeArt;

    /// <summary>
    /// 已经报过"缺专属立绘"的节点种类 key。
    ///
    /// 【为什么要有它】兜底地图钉本身不报错 —— 它长得像个正常图标，只是**每种缺图的节点
    /// 都长成同一枚图钉**（按种类染色）。于是"商店是金钉、尸堆是绿钉"在地图上看起来
    /// 像两种同族道具，玩家会以为那是同一类东西的变体（2026-11-19 用户实测报的就是这个）。
    /// 这类问题只靠眼睛发现太晚，所以缺图必须吵一次；同一种类只吵一次，免得刷屏。
    /// </summary>
    private readonly HashSet<string> _missingNodeArt = new HashSet<string>();

    /// <summary>
    /// 节点贴图索引的**唯一入口**。
    ///
    /// 【为什么要做成惰性属性，而不是老老实实先赋值再调用】
    /// 因为"先调用、后初始化"这类顺序错误**不会报错**，只会让画面静默地错：
    /// S19 之前 SpawnNodes() 跑在 `_nodeArt = new NodeArtLibrary()` 之前，
    /// 每个节点拿到 art=null ⇒ 材质没有 _BaseMap ⇒ 走廊里立着整片蓝块/绿块。
    /// 光把两行调换只能修好这一次；做成惰性属性是把"依赖调用顺序"这件事本身删掉。
    /// </summary>
    private NodeArtLibrary NodeArt
    {
        get
        {
            if (_nodeArt == null) _nodeArt = new NodeArtLibrary();
            return _nodeArt;
        }
    }
    private GameModeId _lastMode;

    /// <summary>
    /// 本场战斗用的战场地（S17）。null = 沿用"玩家前方 N 米"的走廊摆法。
    ///
    /// 【为什么在进战斗那一刻才解析，而不是 Start 时一次算完】
    /// 它取决于**踩着哪个节点进的战斗**，而那个信息只有进战斗那一刻才存在
    /// （`Flow.Combat.PendingNodeId`）。提前解析等于把"这一场在哪儿打"猜一遍。
    /// </summary>
    private CombatArena _arena;

    /// <summary>玩家出生点（Start 时记一份）。战场地的绝对坐标是相对它的。</summary>
    private Vector3 _spawnPos;

    /// <summary>
    /// 读档恢复战斗时，玩家站在该节点**后方**几米（S74）。
    /// 敌人摆在节点 +2.2 米（走廊摆位那段），所以开场距离约 4.2 m —— 和"走进去"接近。
    /// </summary>
    private const float CombatStandBack = 2.0f;

    /// <summary>
    /// 走"战斗场地"（目前只有 boss 的交叉口）时，玩家站在排面**前方**几米。
    /// 这个数和节点无关 —— 排面是绝对坐标，正常打 boss 时玩家距排面就是 3.8~4.2 m。
    /// </summary>
    private const float CombatStandAhead = 4.2f;


    /// <summary>
    /// 场上多个敌人时按序取色 —— 只用来区分"种类"，血量仍由 EnemyView 自己按比例变暗变矮。
    /// 第一个刻意保留原来的红色：单敌遭遇看起来和以前完全一样。
    ///
    /// 【注意传进来的是"种类色号"而不是下标】调用方要走 EnemyPaletteMath.ColorSlot，
    /// 否则同种双敌会一个红一个紫（详见那个文件）。
    /// </summary>
    private static readonly Color[] EnemyColors =
    {
        new Color(0.85f, 0.25f, 0.25f),   // 红
        new Color(0.66f, 0.36f, 0.82f),   // 紫
        new Color(0.86f, 0.55f, 0.20f),   // 橙
        new Color(0.30f, 0.66f, 0.60f),   // 青
    };

    private static Color EnemyPalette(int slot)
    {
        return EnemyColors[slot % EnemyColors.Length];
    }

    private void Start()
    {
        ApplyMarkerStyle();
        ApplyUiStyle();

        _player = FindObjectOfType<Player>();
        if (_player == null)
        {
            // Showcase / OverView 这类演示场景里没有 Player，安静退出即可，不要刷错误
            Debug.LogWarning("[GameFlowHost] 本场景没有 Player，流程宿主不启用。");
            enabled = false;
            return;
        }

        _camera = FindObjectOfType<CameraController>();

        // 撞墙反馈（S112）：玩家撞到实体时摇一下那块碑 + 镜头轻推。
        // 普通节点没有碰撞体，能撞到的只有"挡路的碑"，所以这里不需要再判断种类。
        _player.HitWall += OnPlayerHitWall;

        // 脚步（S120）：表现层主动给角色挂 —— 依赖方向仍是 表现层 → 角色层。
        // Attach 是幂等的，重建宿主不会挂出第二份。
        FootstepPlayer.Attach(_player);

        // 出生点记一份 —— 战场地的坐标是相对它的（与节点布局同一约定）。
        // 必须在任何东西移动之前取。
        _spawnPos = _player.transform.position;

        // 地图原点：只用来算节点坐标，不渲染、不碰撞（S82）。
        // HideInHierarchy 是给编辑器看的 —— 它不该出现在层级面板里被误拖。
        GameObject mapOriginGo = new GameObject("MapOrigin");
        mapOriginGo.hideFlags = HideFlags.HideInHierarchy;
        _mapOrigin = mapOriginGo.transform;

        CheckPlayerWidth();

        // 输入上传来的"看牌组"请求。输入层不知道面板存不存在，这里把两者接上。
        _input = _player.GetComponent<PlayerInputReader>();
        if (_input != null)
        {
            _input.DeckToggleRequested += OnDeckToggleRequested;
            _input.DeckCloseRequested += OnDeckCloseRequested;
        }
        else
        {
            Debug.LogWarning("[GameFlowHost] Player 上没有 PlayerInputReader —— " +
                             "Tab 打不开查看面板（面板上的关闭按钮仍然可用）。");
        }

        // 【S66】先读档再建局：BuildFlow 里要用它决定"新开一局还是恢复"。
        string saveError;
        _resume = SaveService.LoadOrNull(out saveError);
        if (_resume == null && !string.IsNullOrEmpty(saveError) && saveError != "没有存档")
            Debug.LogWarning("[GameFlowHost] 存档不可用，按新局开始：" + saveError);

        BuildFlow();

        // 黑夜模式必须在**读档之后**才能定：它是存档属性，不是全局设置（S113）。
        // 而 SpawnNodes 又依赖它（黑夜下 × 会被换成内容），所以顺序是
        //   读档 → ResolveNightMode → SpawnNodes
        // 三者缺一或换位，都会得到"画面是黑夜、地图是白天"这种自相矛盾的一局。
        ResolveNightMode();

        // BGM 跟着模式走（S124）：黑夜是地牢氛围，白天是森林主题。
        // 必须放在 ResolveNightMode 之后 —— 那时候 _nightWanted 才是最终值
        // （它综合了存档、开发者开关、玩家设置三处）。放前面会得到
        // "画面是黑夜、音乐是白天"的错位。
        MusicPlayer.SetTrack(_nightWanted ? BgmTrack.Night : BgmTrack.Day);

        // ——— 贴图索引必须全部在 SpawnNodes **之前**备好 ———
        //
        // 【★ S19：这里原本是 SpawnNodes() 在前、_nodeArt 在后，真 bug】
        // 后果不是报错，是**走廊里立着一片纯色方块**：SpawnNode 里 `art` 拿到 null，
        // 于是材质叫 NodeBillboard(null)、_BaseMap 从来没有贴图 —— quad 采样默认白图，
        // 再乘上"兜底剪影"的种类色，画面上就是蓝块（战斗）/绿块（事件）。
        // 用户报的"节点只有纯颜色"就是它，不是缺美术、也不是导入设置的问题。
        // 之所以一直没被发现：所有探针都是**自己 new 一个 NodeArtLibrary 再传图**，
        // 从来没有走过这条真实路径 —— 探针和游戏各写一套装配，测到的就不是同一件事。
        //
        // 现在除了把顺序摆正，SpawnNode 还改成走惰性属性 NodeArt（见那边），
        // 让"先调用后初始化"这种顺序错误从**结构上**不可能复发。
        _cardArt = BuildCardArt();

        // 敌人立牌贴图索引。与卡面同一版式（Resources/Enemies/<敌人id>），
        // 缺图时给程序化菌类剪影 + 种类色号，所以零美术资源也能看出"这是两种敌人"。
        _enemyArt = new EnemyArtLibrary();

        // 节点立牌贴图索引（S16）。入口 Resources/Nodes/<节点种类> ——
        // 两个宝箱节点共用同一张图，因为玩家的认知是"这是宝箱"而不是"这是 1 号宝箱"。
        _nodeArt = new NodeArtLibrary();

        SpawnNodes();

        // 黑夜模式（S93）：节点都摆好了再建总闸 —— 它只管灯光与后处理，
        // 而节点自己的压暗在 Update 里按距离驱动（见 ApplyNightToNodes）。
        CreateNightMode();

        _presenter = new CombatPresenter();

        // 音效接线（S114）：表现层只负责"该响什么"，播放器自己管池与音量。
        // 直接指静态方法而不是 lambda —— 少一层闭包，也让 SfxPlayer 没装时（理论上）
        // 静态方法内部会自己静默返回，不会因为委托非空就崩。
        _presenter.Sfx = SfxPlayer.Play;

        // 【S68 修：Initialize 提到 BuildUi 之前】
        //
        // 2026-11-16 实测过一个很坏的失败形态：`BuildUi` 因为一个已销毁的 Canvas 抛异常，
        // Start 就此中断 —— 而 `Flow.Initialize` 在它**后面**，于是模式机从未初始化。
        // 表现不是"界面没出来"，而是"能走路、节点也在、但走进去毫无反应"：
        // 节点触发的请求进了收件箱，`Commit` 里因为 `_current == null` 被静默丢弃。
        //
        // 顺序换过来之后，即使 UI 层出问题，流程本身仍然是活的（至少不会装作没事）。
        Flow.Initialize(GameModeId.Exploration);
        _lastMode = Flow.Modes.CurrentId;

        BuildUi();

        SyncInputLocks();

        // ——— S66：存档接线 + 恢复 ———
        Flow.CombatNodeEntering = OnCombatNodeEntering;

        // ——— S69：一局的结尾 ———
        Flow.CombatResolved = OnCombatResolved;

        if (_resume != null)
        {
            // 位置用世界坐标存（不是相对出生点）：存档是对"我站在哪儿"的快照，
            // 一旦以后出生点会随关卡变，相对坐标就会指到别处。
            Vector3 resumePos = new Vector3(_resume.PosX, _spawnPos.y, _resume.PosZ);
            float resumeYaw = _resume.Yaw;

            // 【S82：第 2 层的存档位置不可信，一律回入口】
            //
            // 第 2 层的地图是**固定**的（右侧大房间，6 排），而存档坐标是"上一次站在哪儿"：
            // 它可能来自旧版本的入口（−8 而不是 −6）、也可能停在守门排或走廊里。
            // 照着它摆，玩家会站在图外或者图中央，而地图永远在入口处铺开。
            //
            // 第 1 层相反：那条走廊从头到尾都是同一张图，存档位置就是"我走到第几排"，
            // 必须保留 —— 否则每次读档都被踢回起点。
            // 【S83】第 2 层和第一层共用同一条走廊（场景只有这一条），起点就是出生点。
            // 但存档位置对它没有意义 —— 那张图的第 1 排在 z=3，玩家存档可能在 z=12，
            // 读回来会站在图的中间。所以第 2 层一律回起点。
            float entryX, entryZ, entryYaw;
            if (PrototypeContent.TryActEntry(Flow.Run.Act, out entryX, out entryZ, out entryYaw))
            {
                resumePos = new Vector3(entryX, _spawnPos.y, entryZ);
                resumeYaw = entryYaw;
            }
            else if (Flow.Run.Act >= 2)
            {
                resumePos = _spawnPos;
                resumeYaw = 0f;
            }

            TeleportPlayer(resumePos, resumeYaw);

            // 【S68 修】视角角度必须写进 PlayerData —— 相机只读这两个字段（见 CameraController），
            // 只改 Transform 的话玩家会站在对的位置、却用默认角度（平视 + yaw 0）看出去。
            if (_player.Data != null)
            {
                _player.Data.CameraYaw = resumeYaw;
                _player.Data.CameraPitch = _resume.Pitch;
            }
        }

        // ——— S68：开始界面搬到独立场景（StartScene），这里只消费"玩家点了什么" ———
        //
        // 【为什么现在不需要"推迟开局"那套补丁了】上一个版本是覆盖层：局在菜单底下
        // 已经建好并跑着，于是要锁输入、抑制存档、把 EnterMode 推迟到点击之后。
        // 换成独立场景之后，菜单期间**根本不存在这个场景** —— 那些补丁全部消失。
        bool newRunIntent;
        bool hadIntent = StartIntent.Consume(out newRunIntent);

        if (hadIntent && newRunIntent && _resume != null)
        {
            // 兜底：StartScene 已经删过档了，但万一删失败（只读目录等），
            // 这里也不该拿旧档去恢复 —— 玩家点的是"新的一局"。
            Debug.LogWarning("[GameFlowHost] 收到新局意图但仍有旧档，忽略旧档。");
            _resume = null;
        }

        _suppressSave = false;

        if (_resume != null && !string.IsNullOrEmpty(_resume.PendingNodeId))
        {
            EnterResumedCombat(_resume.PendingNodeId, _resume.PendingEncounterId);
        }
        else
        {
            SaveNow(null, null);
        }

        Debug.Log("[GameFlowHost] 就绪。探索中 —— 节点是**立牌**（S16 起，原来是可以撞的方块）：" +
                  "走进去强制开战 / 抛出选项卡。**消耗是整排的**（S20 起）：" +
                  "这一排选了一个，同排另外两个（含 ×）一起消失。" +
                  "**地图每局随机**（S21 起）：位置不变、排里装什么变；本局种子见上一条日志。" +
                  "**Tab=查看牌组/牌堆**，Esc 关闭。战斗奖励 " +
                  (Flow.HasRewardPool ? "已启用" : "未启用") + "。", this);
    }

    /// <summary>
    /// 写一次档（S66）。<paramref name="pendingNodeId"/> 非空 = "我正压在这个节点上"，
    /// 下次启动会直接重开那一场。
    ///
    /// 【为什么在这几个时刻不写】下面三种状态里有"欠玩家的东西"，而它们都没进快照：
    ///   · 战斗奖励待领（PendingCombatReward）—— 写下去等于把奖励吞了
    ///   · 待升级 / 待删牌 —— 同理，读回来会少一次操作
    ///   · 有模态压着 —— 模态本身不持久化，存的是一个"半句话"的状态
    /// 这三种都会在**它们结束之后**由别的存档点补上，所以跳过不会丢进度。
    /// </summary>
    // ————————————————————————————————————————————————
    //  暂停菜单（S130）
    // ————————————————————————————————————————————————

    private void OpenPause()
    {
        if (_pause == null) return;
        _pause.Show();
        Time.timeScale = 0f;

        // 【为什么还要关 Player】timeScale=0 只能停"按 deltaTime 算位移"的部分，
        // 而视角转动读的是 Input.GetAxis（不受 timeScale 影响）—— 不关 Player 的话，
        // 菜单开着、人不动，但鼠标一动画面还在转。
        if (_player != null) _player.enabled = false;
    }

    private void ClosePause()
    {
        if (_pause != null) _pause.Hide();
        Time.timeScale = 1f;
        if (_player != null) _player.enabled = true;
    }

    /// <summary>
    /// 「保存并回到开始界面」。
    ///
    /// 【为什么战斗中不存档】`SaveNow(null, null)` 里的 null 表示"待打节点已结算"，
    /// 那是"打赢回到走廊"时该写的东西。战斗打到一半这么写，读档就会跳过这场战斗 ——
    /// 等于白送玩家一次免打。所以宁可不存，保留他进战斗前那一刻的档。
    /// </summary>
    private void OnPauseMenuRequested()
    {
        Time.timeScale = 1f;
        if (_presenter == null || !_presenter.InCombat) SaveNow(null, null);
        UnityEngine.SceneManagement.SceneManager.LoadScene("StartScene");
    }

    private void SaveNow(string pendingNodeId, string encounterId)
    {
        if (_suppressSave || Flow == null || Flow.Run == null) return;
        if (Flow.Run.PendingCombatReward || Flow.Run.PendingUpgrade || Flow.Run.PendingRemove) return;

        Vector3 p = _player != null ? _player.transform.position : Vector3.zero;

        // 【角度要取 PlayerData，不是 Transform】相机的朝向只读 CameraYaw / CameraPitch
        // （见 CameraController.LateUpdate）。存 Transform 的 yaw 会存到一份没人读的副本上 ——
        // 表现就是"读档后位置对了，但视角还是平的"。
        float yaw = _player != null && _player.Data != null
            ? _player.Data.CameraYaw
            : (_player != null ? _player.transform.eulerAngles.y : 0f);
        float pitch = _player != null && _player.Data != null ? _player.Data.CameraPitch : 0f;

        RunSnapshot snapshot = RunSnapshot.Capture(Flow.Run, p.x, p.z, yaw, pitch, pendingNodeId, encounterId);
        SaveService.Save(snapshot);
    }

    /// <summary>进入战斗节点前（MapNodeTrigger 回调）：先落盘再开打。</summary>
    private void OnCombatNodeEntering(string nodeId, string encounterId)
    {
        SaveNow(nodeId, encounterId);
    }

    // ————————————————————————————————————————————————
    //  S69 · 一局的结尾
    // ————————————————————————————————————————————

    /// <summary>
    /// 战斗结束（编排层通知，结果与节点 id 都还有效）。
    ///
    /// 【两种结束】败北 = 血量归零；通关 = 打赢收尾这一层的那个节点。
    /// 除此之外都是"继续爬塔"，直接返回。
    /// </summary>
    private void OnCombatResolved(CombatOutcome outcome, string nodeId)
    {
        bool defeat = outcome == CombatOutcome.Defeat || Flow.Run.PlayerHp <= 0;

        // 通关的判定用装配进来的 BossNodeId（和 AdvanceAct 同一条依据）——
        // 核心层不该认识 "node_boss" 这个字符串，内容层换地图时这里不用改。
        bool victory = !defeat
                       && !string.IsNullOrEmpty(nodeId)
                       && nodeId == Flow.Run.BossNodeId
                       && outcome == CombatOutcome.Victory;

        if (!defeat && !victory) return;

        if (defeat)
        {
            ShowEnd(true);
            return;
        }

        // 【S77：还有下一层就往下走】打赢 BossNodeId 那一场时，CombatMode 已经调过
        // AdvanceAct（Act + 1）。所以"Act ≤ TotalActs"= "刚才那层不是最后一层"。
        if (Flow.Run.Act <= PrototypeContent.TotalActs)
        {
            DescendToNextAct();
            return;
        }

        ShowEnd(false);
    }

    /// <summary>
    /// 进入下一层（S77）。
    ///
    /// 【四件必须做的事，少一件都会留下"看起来正常"的坏状态】
    ///   ① 清 `ResolvedNodes` —— 节点 id 每层都一样（node_1_l …）。不清的话新一层的节点
    ///      一出生就被当成"已消耗"，整张图当场全暗；
    ///   ② 销毁旧立牌 —— 否则两层节点叠在同一个位置上，触发半径里挤着两个触发器；
    ///   ③ 按新种子重建（SpawnNodes 里读 Act 派生种子）；
    ///   ④ 玩家回起点 —— 他还站在上一层的守门排上，而那一格现在又是新一层的 boss。
    ///
    /// 牌组 / 遗物 / 血量 / 金币都不动：那些是"这一局"的，不是"这一层"的。
    /// </summary>
    private void DescendToNextAct()
    {
        // 先黑屏：接下来会发生"瞬移 + 换图"，让玩家看见那一帧只是穿帮。
        if (_fade != null)
        {
            _fade.color = Color.black;
            _fade.gameObject.SetActive(true);
            _fadeFrom = Time.unscaledTime;
        }

        // 【★ 顺序：先摆玩家，再重建节点】
        //
        // SpawnNodes 里每个节点的世界坐标是 `玩家位置 + 偏移`、横向沿 `玩家右侧` 铺开
        // （见 SpawnNode 的 desired 那一行）。所以"先重建、后传送"的后果是：
        // 新一层的 27 个节点全部长在**上一层守门排**周围，而玩家被送回起点之后，
        // 眼前是一条空走廊、节点在二十米外 —— 也就是"二层位置很奇怪"。
        if (_player != null)
        {
            // 【S80：第 2 层从右侧大房间开始，不再瞬移回同一条走廊】
            // 坐标与朝向由内容层给（PrototypeContent.TryActEntry）——
            // 场景几何是内容事实，不该散落在表现层的 if 里。
            float ex, ez, eyaw;
            if (PrototypeContent.TryActEntry(Flow.Run.Act, out ex, out ez, out eyaw))
            {
                _player.transform.position = new Vector3(ex, _spawnPos.y, ez);
                _player.transform.rotation = Quaternion.Euler(0f, eyaw, 0f);

                if (_player.Data != null)
                {
                    _player.Data.CameraYaw = eyaw;
                    _player.Data.CameraPitch = 0f;
                }
            }
            else
            {
                _player.transform.position = _spawnPos;
                _player.transform.rotation = Quaternion.identity;

                if (_player.Data != null)
                {
                    _player.Data.CameraYaw = 0f;
                    _player.Data.CameraPitch = 0f;
                }
            }
        }

        Flow.Run.ResolvedNodes.Clear();
        DestroyNodes();
        SpawnNodes();

        // 【S84：过层回血】见 PrototypeContent.ActClearHealPercent 的说明。
        // 放在换层流程的最后一步：前面可能因为重建地图/摆位抛异常，回血不该在那种情况下发生。
        int healAmount = Flow.Run.PlayerMaxHp * PrototypeContent.ActClearHealPercent / 100;
        int healed = Flow.Run.Heal(healAmount);

        Debug.Log("[GameFlowHost] 进入第 " + Flow.Run.Act + " 层。守门人："
                  + PrototypeContent.BossEncounterForAct(Flow.Run.Act)
                  + "；过层回复 " + healed + " 点生命（上限 " + Flow.Run.PlayerMaxHp + "）");
    }

    /// <summary>
    /// 拆掉本层的全部立牌。
    ///
    /// 【为什么还要判 View 是否为空】已经淡出完的节点会自己 Destroy（见 MapNodeEntry.Retired），
    /// 于是列表里可能留着已经销毁的引用 —— Unity 的 == null 能识别这种"伪空"，
    /// 但前提是你真的去判它。
    /// </summary>
    private void DestroyNodes()
    {
        for (int i = 0; i < _nodes.Count; i++)
        {
            MapNodeEntry e = _nodes[i];
            if (e == null || e.View == null) continue;
            Destroy(e.View.gameObject);
        }

        _nodes.Clear();
        _mapNodes = null;
    }

    private void ShowEnd(bool defeat)
    {
        if (_endVisible) return;
        _endVisible = true;

        // 一局到此为止：清档，并停掉自动存档 ——
        // 否则 TrackSavePoints 会在"刚离开战斗"这一帧把 0 血的局面又写回去。
        _suppressSave = true;
        SaveService.Delete();

        List<string> lines = new List<string>();
        lines.Add("抵达　第 " + NodeRowMath.ResolvedRowCount(_mapNodes, Flow.Run.IsNodeResolved) + " 排");
        lines.Add("战斗 " + Flow.Run.CombatCount + " 场　·　击败 " + Flow.Run.EnemiesKilled + " 个敌人");

        string relics = Flow.Run.Relics.Count == 0
            ? "没有遗物"
            : string.Join("、", RelicNames(Flow.Run.Relics));
        lines.Add("金币 " + Flow.Run.Gold + "　·　遗物 " + Flow.Run.Relics.Count + " 件　" + relics);

        string subtitle = defeat
            ? "走廊尽头没有光。这一局到此为止。"
            : "你走完了全部 " + PrototypeContent.TotalActs + " 层。";

        if (_endOverlay != null)
        {
            _endOverlay.Show(defeat, subtitle, lines, "再来一局", "回到开始界面");
        }

        Debug.Log("[结束] " + (defeat ? "陨落" : "通关") + "：第 "
                  + NodeRowMath.ResolvedRowCount(_mapNodes, Flow.Run.IsNodeResolved) + " 排，"
                  + Flow.Run.CombatCount + " 场战斗，击败 " + Flow.Run.EnemiesKilled
                  + " 个，金币 " + Flow.Run.Gold + "。已清档。");
    }

    /// <summary>遗物 id → 显示名。查不到就退回 id（宁可难看，也不要空白）。</summary>
    private List<string> RelicNames(List<string> relicIds)
    {
        List<string> names = new List<string>();

        for (int i = 0; i < relicIds.Count; i++)
        {
            RelicSpec spec;
            string name = relicIds[i];
            if (Flow.Relics != null && Flow.Relics.TryGet(relicIds[i], out spec)
                && !string.IsNullOrEmpty(spec.DisplayName))
            {
                name = spec.DisplayName;
            }
            names.Add(name);
        }

        return names;
    }

    private void OnEndPrimary()
    {
        // 再来一局：直接重载游戏场景。档已经删了，GameFlowHost 会走"新局"分支。
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
    }

    private void OnEndSecondary()
    {
        UnityEngine.SceneManagement.SceneManager.LoadScene("StartScene");
    }

    /// <summary>
    /// 恢复"压着的那个节点"：直接重开这一场。
    /// 战斗种子锚定节点 id，所以这一场的洗牌和上次**逐张相同**（不是重摇）。
    /// </summary>
    /// <summary>
    /// 把玩家瞬移到 <paramref name="pos"/>，朝向 <paramref name="yaw"/>（度）。
    ///
    /// 【★ 为什么必须先关 CharacterController】CC 缓存着自己的一份内部位置，
    /// 而 Unity 默认 `Physics.autoSyncTransforms = false` —— 直接写 transform.position 时，
    /// 下一次 `Move()` 会从**旧位置**继续推，玩家被"拽"回原处。
    /// 它会伪装成偶发 bug：同一段读档代码，有时站对、有时站回出生点（取决于那一帧有没有物理步进）。
    /// 2026-11-20 实测：读档续战里玩家被拽回 (0, 0.5, 2.0) 出生点，敌人因此远了 2.5 米。
    ///
    /// 【为什么收成一个方法】瞬移有三处（读档恢复、换层、续战站位），
    /// 每处各写一遍 `transform.position = ...` 就是三个会各自踩坑的地方。
    /// </summary>
    private void TeleportPlayer(Vector3 pos, float yaw)
    {
        if (_player == null) return;

        CharacterController cc = _player.GetComponent<CharacterController>();
        bool hadController = cc != null && cc.enabled;
        if (hadController) cc.enabled = false;

        _player.transform.position = pos;
        _player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        if (hadController) cc.enabled = true;
        Physics.SyncTransforms();

        if (_player.Data != null) _player.Data.CameraYaw = yaw;
    }

    /// <summary>
    /// 地图节点 → 这场战斗的遭遇 id（找不到就返回 false）。
    /// 开战写档与读档续战共用一份查询，避免两处各写一遍循环而各漏一种情况。
    /// </summary>
    private bool EncounterIdForNode(string nodeId, out string encounterId)
    {
        encounterId = null;
        if (string.IsNullOrEmpty(nodeId) || _mapNodes == null) return false;

        for (int i = 0; i < _mapNodes.Count; i++)
        {
            if (_mapNodes[i].Id != nodeId) continue;
            encounterId = _mapNodes[i].EncounterId;
            return !string.IsNullOrEmpty(encounterId);
        }
        return false;
    }

    private void EnterResumedCombat(string nodeId, string encounterId)
    {
        string enc = encounterId;
        int relicReward = 0;
        bool bossNode = false;

        if (_mapNodes != null)
        {
            for (int i = 0; i < _mapNodes.Count; i++)
            {
                if (_mapNodes[i].Id != nodeId) continue;
                bossNode = _mapNodes[i].Kind == MapNodeKind.Boss;
                // 地图由种子确定，所以这里的遭遇/掉落一定和存档时是同一份；
                // 存档里那两个字段的作用是**对账**（不一致说明地图变了）。
                enc = _mapNodes[i].EncounterId;
                relicReward = _mapNodes[i].RewardRelicCount;
                break;
            }
        }

        if (string.IsNullOrEmpty(enc))
        {
            Debug.LogError("[存档] 待打节点 " + nodeId + " 在本地图里找不到 —— 放弃恢复，回到走廊。");
            SaveNow(null, null);
            return;
        }

        // 【S74：先把玩家摆到战斗站位，再开打】
        //
        // 读档恢复的是"我压在这个节点上"，但存档里的**坐标**是上一次存档点写的 ——
        // 两者可能相差十几米。而战斗一开，移动就被锁死：玩家会隔着走廊看着敌人，
        // 打不着也走不过去（用户实测到的那张截图就是这样）。
        //
        // 站在节点后方 CombatStandBack 米：敌人摆在节点 +2.2（见走廊摆位那段），
        // 于是开场距离约 4.2 m —— 和"正常走进去"的距离接近。
        Vector3 standPos = _spawnPos;
        bool hasStand = false;
        Vector3 standNodePos = _spawnPos;
        bool hasNodePos = TryNodePosition(nodeId, out standNodePos);

        CombatArena resumeArena = PrototypeContent.ArenaForNode(nodeId, Flow.Run.Act);
        if (resumeArena != null && resumeArena.IsValid)
        {
            // boss 那场是在交叉口打的：敌人排面在"出生点 + EnemyLineOffset"，
            // 和节点坐标不是一回事（节点 z=22.2，排面 z=26）。所以站位要按**排面**算，
            // 否则玩家会站在节点上、背对 3.8 米外的 boss。
            standPos = new Vector3(_spawnPos.x + resumeArena.EnemyLineOffsetX, _spawnPos.y,
                                   _spawnPos.z + resumeArena.EnemyLineOffsetZ - CombatStandAhead);
            hasStand = true;
        }
        else if (hasNodePos)
        {
            standPos = new Vector3(standNodePos.x, _spawnPos.y,
                                   standNodePos.z - CombatStandBack);
            hasStand = true;
        }

        // ——— S97：能还原就还原「存档时的那一站」 ———
        //
        // 【为什么要这么做】上面那个 CombatStandBack 是个**估计值**（"敌人摆 +2.2，
        // 所以站后 2 米 ≈ 4.2 米，和走进去接近"）。但真正走进去时玩家是**踩在触发圈上**
        // 才开战的 —— 离节点 0~1.4 m，于是正常开场的距离是 2.2~3.6 m，而不是 4.2 m。
        // 结果是：同一场战斗，读档后敌人比存档时**永远远 1~2 米**（用户实测报的就是这个）。
        //
        // 既然存档里本来就记着开战那一刻的坐标（SaveNow 读的是当时玩家的 transform），
        // 就没有理由再去估 —— 直接用。只有在坐标明显不属于这个节点（老档 / 异常路径）时
        // 才退回估计值，否则会把人扔在十几米外，那正是 S74 当初引入估计值要解决的事。
        if (hasStand && hasNodePos && _resume != null)
        {
            float offset;
            bool usable = CombatResumeMath.CanRestoreStand(_resume.PosX, _resume.PosZ,
                                                           standNodePos.x, standNodePos.z, out offset);

            if (usable)
            {
                standPos = new Vector3(_resume.PosX, standPos.y, _resume.PosZ);
                Debug.Log("[存档] 续战站位按存档原样还原（离节点 " + offset.ToString("0.00") + " m）");
            }
            else
            {
                Debug.LogWarning("[存档] 存档坐标离节点 " + offset.ToString("0.00")
                                 + " m（> " + CombatResumeMath.MaxStandOffset + "）—— "
                                 + "不像是开战时的站位，改用估计站位（节点后方 " + CombatStandBack + " m）。");
            }
        }

        if (hasStand && _player != null)
        {
            TeleportPlayer(standPos, 0f);   // 面向 +Z；相机读 CameraYaw，助手已经写进去

            if (_player.Data != null) _player.Data.CameraPitch = 0f;

            Debug.Log("[存档] 摆位后玩家 " + _player.transform.position.ToString("F2")
                      + "（目标 " + standPos.ToString("F2") + "）");
        }

        Flow.Run.CombatGoldReward = PrototypeContent.GoldFor(enc, Flow.Run.Act);

        Flow.Modes.Post(ModeRequest.EnterMode(
            GameModeId.Combat, "resume", ModePriority.MapNode,
            new CombatEntryPayload(nodeId, enc, relicReward, bossNode)));

        Debug.Log("[存档] 恢复战斗：节点 " + nodeId + "（遭遇 " + enc + "，从头开始）");
    }

    /// <summary>
    /// 存档时机的侦测（S66）。只在**状态切换的那一帧**写，不做定时存 ——
    /// 定时存会把"正在结算"的中间态写进去，而那些正是快照不覆盖的东西。
    /// </summary>
    private void TrackSavePoints()
    {
        bool inCombat = Flow.Combat != null && Flow.Combat.Active;
        bool hasModal = Flow.Modes.HasModal;

        if (_wasInCombat && !inCombat)
        {
            if (Flow.Run.PlayerHp <= 0)
            {
                // 败北：清档由结束界面那一条路负责（OnCombatResolved → ShowEnd）。
                // 这里只保证**不写档** —— 一个 0 血的档读回来就是"开局即死"。
            }
            else
            {
                SaveNow(null, null);      // 打赢回到走廊：待打节点已结算
            }
        }

        // 事件 / 商店 / 奖励选择结束，回到纯探索态 —— 这是最干净的一个存档时刻。
        if (_hadModal && !hasModal && !inCombat) SaveNow(null, null);

        _wasInCombat = inCombat;
        _hadModal = hasModal;

        // ——— 暂停（S130）———
        // Esc 开/关。打开时冻结 timeScale：回合制战斗本身不动，但第一人称可以一直走，
        // 不冻结的话"暂停"菜单开着人还在走廊里跑。
        if (Input.GetKeyDown(KeyCode.Escape) && _pause != null)
        {
            // 【最上层先关】Esc 只做一件事，按优先级取第一个：
            //   暂停菜单开着 → 关菜单
            //   牌组开着     → 关牌组（不弹菜单）
            //   都没有       → 打开暂停菜单
            // 原先牌组也监听 Esc，两个 Update 抢同一次按键，顺序不确定。
            if (_pause.Visible) ClosePause();
            else if (_deckView != null && _deckView.IsOpen) _deckView.Close();
            else OpenPause();
        }

#if UNITY_EDITOR
        // ——— 调试键 F9：造一次"回合开始被延迟伤害打死"（S132）———
        //
        // 【为什么留这个】这条路径的 bug 是"0 血站着还能出牌"，靠正常游玩复现要
        // 攒够残血 + 被挂延迟伤害，很费时间。按下 F9 直接把玩家打到 1 血并挂 5 层延迟伤害，
        // 然后点「结束回合」—— 下一回合开始时就会死，正好验证结算有没有立刻触发。
        // 只在编辑器里编译，打包产物里不存在。
        if (Input.GetKeyDown(KeyCode.F9) && _presenter != null && _presenter.InCombat)
        {
            CombatManager dbg = Flow.Combat != null ? Flow.Combat.Manager : null;
            CombatState dbgState = dbg != null ? dbg.State : null;
            if (dbgState != null)
            {
                dbgState.Player.Hp = 1;
                dbgState.Player.AddStatus(StatusKind.Deferred, 5);
                dbgState.Player.DeferredArmed = false;   // 让下一次回合开始真的结账
                Debug.Log("[调试] 玩家已设为 1 血 + 5 层延迟伤害。点「结束回合」，"
                          + "下一回合开始会死 —— 应当立刻弹结算。");
            }
        }
#endif

        // F10 保留为开发快捷键（从头来一局），但它现在也先存档 ——
        // 之前它直接 LoadScene，按一下当前这局就没了。
        if (Input.GetKeyDown(KeyCode.F10))
        {
            Time.timeScale = 1f;
            if (_presenter == null || !_presenter.InCombat) SaveNow(null, null);
            UnityEngine.SceneManagement.SceneManager.LoadScene("StartScene");
        }
    }

    /// <summary>
    /// 把 `Resources/MarkerStyle.asset` 的数值盖到本组件的字段上（S37）。
    ///
    /// 【为什么"覆盖字段"而不是"处处读资产"】下游有几十处直接用 enemyHeight / enemySpacing；
    /// 改成处处读资产会散成一地。启动时盖一次，字段仍是唯一入口 ——
    /// 代价是运行中改资产要重进 Play 才生效（写进日志里，免得以为没生效）。
    /// </summary>
    /// <summary>
    /// 载入 UI 主题。**必须在 BuildUi 之前** —— 所有视图在 Build 里就会读字号与颜色，
    /// 晚一步就是"这一局的 UI 用默认值，下一局才生效"。
    ///
    /// 资产缺失时静默回退（UiTheme 内部判 null），游戏照常跑，只是调不动。
    /// </summary>
    private void ApplyUiStyle()
    {
        UiTheme.Load(Resources.Load<UiStyleAsset>("UiStyle"));
        Debug.Log("[GameFlowHost] UI 主题：" + UiTheme.Describe(), this);
    }

    private void ApplyMarkerStyle()
    {
        MarkerStyle style = MarkerStyle.Current;
        if (style == null)
        {
            Debug.Log("[GameFlowHost] 没找到 Resources/MarkerStyle.asset，使用代码默认值。" +
                      "（菜单：Tools/yx3d/创建立牌调参表）", this);
            return;
        }

        enemyHeight = style.enemyHeight;
        enemySpacing = style.enemySpacing;
        nodeArtHeight = style.nodeArtHeight;
        corridorHalfWidth = style.corridorHalfWidth;

        TurnTempo.TurnEndSeconds = style.turnEndSeconds;
        TurnTempo.EnemyTurnSeconds = style.enemyTurnSeconds;

        // 调试：强制所有敌人节点打同一场（见 NodeMapGenerator.ForceEncounterId）
        NodeMapGenerator.ForceEncounterId = style.forceEncounterId;

        // 黑夜模式（S93 / S113）。这里只记"开发者开不开放"，**不读玩家设置** ——
        // 玩家那一侧要等读档之后才能定：这一局是不是黑夜是**存档里的属性**，
        // 读一个黑夜的档不该因为全局勾选关着就变成白天。见 ResolveNightMode。
        _styleAllowsNight = style.nightMode;
        if (style.nightNearDistance > 0f) _nightNear = style.nightNearDistance;
        if (style.nightFarDistance > 0f) _nightFar = style.nightFarDistance;
        if (style.nightTintFloor > 0f) _nightFloor = style.nightTintFloor;
        if (style.nightRevealDistance > 0f) _nightReveal = style.nightRevealDistance;
        _nightUnifiedLook = style.nightUnifiedLook;
        if (style.nightNodeHpCost > 0) _nightNodeCost = style.nightNodeHpCost;
        if (style.nightRestHpGain > 0) _nightRestGain = style.nightRestHpGain;

        if (!string.IsNullOrEmpty(style.forceEncounterId))
        {
            Debug.Log("[GameFlowHost] ⚠ 已强制遭遇：" + style.forceEncounterId
                      + "（所有敌人节点都用它）。测完记得把 MarkerStyle.forceEncounterId 清空。", this);
        }

        Debug.Log("[GameFlowHost] 已载入调参表：敌高 " + enemyHeight + " m，间距 " + enemySpacing
                  + " m，前推 " + style.rowForwardOffset + " m，节奏 "
                  + TurnTempo.TurnEndSeconds + " / " + TurnTempo.EnemyTurnSeconds + " s", this);
    }

    // ————————————————————————————————————————————————
    //  黑夜模式（S93）
    // ————————————————————————————————————————————————

    /// <summary>
    /// 定这一局要不要黑夜（S113）。
    ///
    /// 【为什么不能继续读 PlayerPrefs】用户实测报过：读一个黑夜的档，如果全局勾选恰好是关的，
    /// 这局就变成白天；反过来也一样。根因是黑夜**改地图结构**（非守门排的 × 换成内容），
    /// 它和种子同级别，是"这一局怎么生成"的属性，只能存在档里。
    ///
    /// 三态（见 RunContext.NightMode）：
    ///   有明确值 → 按档走（点「继续」不该被最新一次勾选顶掉这一局的设定）
    ///   -1（旧档）→ 回落玩家勾选，然后**立刻写回** run，下次存盘就带上
    /// </summary>
    private void ResolveNightMode()
    {
        int saved = Flow.Run.NightMode;
        bool want;
        string source;

        if (saved >= 0)
        {
            want = saved == 1;
            source = "存档";
        }
        else
        {
            want = NightModeSetting.Enabled;
            source = "玩家设置（新局或旧档）";
        }

        _nightWanted = _styleAllowsNight && want;

        // 写回的是**实际生效**的值：开发者关掉这个玩法时，档里也该记"白天"，
        // 否则存进去的是玩家的意愿、玩到的是另一回事。
        Flow.Run.NightMode = _nightWanted ? 1 : 0;

        // 让开始界面的勾选跟这一局一致。不做这一步的话，读过黑夜档再回主菜单，
        // 勾选还停在"上次手动点的那个"，看起来像设置坏了。
        NightModeSetting.Enabled = _nightWanted;

        if (_nightWanted) GrantNightPact();

        Debug.Log("[黑夜] " + (_nightWanted ? "开启" : "关闭") + "（来源：" + source
                  + (_styleAllowsNight ? "" : "；调参表 nightMode 已关闭")
                  + "）。存档记录 = " + Flow.Run.NightMode, this);
    }

    /// <summary>
    /// 黑夜契约那件遗物：它只负责**显示**（遗物栏图标 + 悬停说明），
    /// 真正的扣血/回血在 OnNodeEntered 里按节点结算 —— 遗物的三个时机槽
    /// （开局 / 每场战斗 / 每次伤害）没有"踏进一个地图节点"这一档，硬塞会跑错时机。
    /// </summary>
    private void GrantNightPact()
    {
        if (Flow.Run.HasRelic(RelicIds.NightPact)) return;

        if (!Flow.Run.GrantRelic(RelicIds.NightPact))
        {
            Debug.LogWarning("[黑夜] 契约遗物没授予成功 —— 遗物表里大概还没有 " + RelicIds.NightPact
                             + "。跑一次菜单「yx3d/只重建遗物资产」再试。", this);
        }
    }

    /// <summary>
    /// 黑夜契约的结算点：踏进一个节点扣血，踏进篝火回血（S113）。
    ///
    /// 【为什么不用遗物钩子】遗物的时机槽只有 开局 / 每场战斗 / 每次伤害 / 每回合结束 /
    /// 战斗结束，**没有"踏进地图节点"**。塞进 CombatStart 会让火堆也扣血（火堆不是战斗），
    /// 而且战斗里重开（读档恢复）会重复扣。这里按种类结算，一次就是一进一出。
    ///
    /// 【为什么走廊里不致死】探索态没有"死亡 → 结算"这条路：扣到 0 只会得到一具还能走路的
    /// 尸体，下一场战斗一开就死，排查起来比"明明该扣血却没死"难得多。所以夹到 1。
    /// </summary>
    private void OnNodeEntered(MapNodeKind kind, string eventDefId)
    {
        if (!_nightWanted) return;
        if (Flow == null || Flow.Run == null) return;

        // 篝火是事件节点的一种，靠事件定义 id 区分 —— 与立牌用同一份内容常量，
        // 不自己再写一遍 "event_rest_site"（写两遍的话，改名时只会改到一处）。
        bool isRest = kind == MapNodeKind.Event && eventDefId == NodeArtLibrary.RestSiteEventId;

        if (isRest)
        {
            if (_nightRestGain <= 0) return;

            int healed = Flow.Run.Heal(_nightRestGain);
            Debug.Log("[黑夜契约] 篝火：+" + healed + " 生命（" + Flow.Run.PlayerHp + "/"
                      + Flow.Run.PlayerMaxHp + "）", this);
            return;
        }

        if (_nightNodeCost <= 0) return;

        int before = Flow.Run.PlayerHp;
        int after = before - _nightNodeCost;

        // 满血时也可能被扣到 1 以下（理论上不会，但上限被遗物削过时会）。
        int floor = Flow.Run.PlayerMaxHp > 0 ? 1 : 0;
        if (after < floor) after = floor;
        Flow.Run.PlayerHp = after;

        Debug.Log("[黑夜契约] 走进 " + kind + "：−" + (before - after) + " 生命（"
                  + after + "/" + Flow.Run.PlayerMaxHp + "）", this);
    }

    private void CreateNightMode()
    {
        _night = NightModeDirector.Create(transform);
        _night.SnapTo(_nightWanted);

        Debug.Log("[黑夜] " + (_nightWanted ? "开启" : "关闭") + "（开局设置）。节点 "
                  + _nightNear.ToString("0.0") + " m 内清楚、" + _nightFar.ToString("0.0")
                  + " m 外不可见；" + _nightReveal.ToString("0.0") + " m 内才揭晓类型；压暗后保留 "
                  + (_nightFloor * 100f).ToString("0") + "% 颜色。火堆与 boss 不被遮蔽。");
    }

    private void OnPlayerHitWall(Collider collider, Vector3 normal)
    {
        if (_bumpCooldown > 0f || collider == null) return;

        NodeView view = collider.GetComponent<NodeView>();
        if (view == null) return;

        _bumpCooldown = 0.55f;

        view.Shake();

        // 往"被推开"的方向轻顶一下：normal 是墙朝外（指向玩家），所以取反。
        if (_camera != null) _camera.Nudge(-normal * 0.07f);

        Debug.Log("[撞墙] 被挡住了：" + collider.gameObject.name, this);
    }

    /// <summary>
    /// 每帧按"玩家到节点的水平距离"刷新节点可见度与压暗程度。
    ///
    /// 【为什么距离用水平投影，不用 Vector3.Distance】
    /// 立牌根在脚底、玩家眼睛在 1.6 m 高。用三维距离会让同一排、不同身高的立牌
    /// （boss 1.18 m vs 普通 1.05 m）淡出时机不一致，一排三个牌子各淡各的，像在闪烁。
    /// 走廊是平的，"离它还有几步"本来就是水平距离。
    ///
    /// 【为什么白天也要跑这段】
    /// 因为 darkness 可能正在 0 → 1 的过渡中。用 Mathf.Lerp(1, byDistance, darkness)
    /// 把"白天全亮"和"夜里按距离"连成一条连续曲线，过渡时不会有一帧突然跳掉。
    /// </summary>
    private void ApplyNightToNodes()
    {
        if (_night == null || _player == null || _nodes.Count == 0) return;

        float darkness = _night.Darkness;
        float tint = NightModeMath.TintForDarkness(darkness, _nightFloor);
        Vector3 p = _player.transform.position;

        for (int i = 0; i < _nodes.Count; i++)
        {
            MapNodeEntry entry = _nodes[i];
            NodeView view = entry.View;
            if (view == null) continue;

            // 火堆与 boss：夜里也一直看得见、也不压暗。理由见 MapNodeEntry.NightExempt。
            if (entry.NightExempt)
            {
                view.SetNightAlpha(1f);
                view.SetNightTint(1f);
                view.SetRevealed(true);      // 必须一眼认出是火堆 / boss，否则锚点就没了
                continue;
            }

            Vector3 q = view.transform.position;
            float dx = q.x - p.x;
            float dz = q.z - p.z;
            float distance = Mathf.Sqrt(dx * dx + dz * dz);

            float byDistance = NightModeMath.VisibilityForDistance(distance, _nightNear, _nightFar);
            view.SetNightAlpha(Mathf.Lerp(1f, byDistance, darkness));
            view.SetNightTint(tint);

            // ——— C 层：外观统一 ———
            // 黑夜下所有非豁免节点都是同一块碑，**走到跟前也不揭晓**：
            // 玩家只能走进去才知道那是战斗、事件还是商店。
            // 关掉 nightUnifiedLook 就退回上一版"7 米内揭晓真实图标"。
            bool revealed;
            if (_nightUnifiedLook)
            {
                // darkness 低（白天 / F1 关灯）时仍然显示真实图标，否则白天也是一排碑。
                revealed = darkness < 0.35f;
            }
            else
            {
                revealed = NightModeMath.ShouldReveal(distance, _nightReveal, darkness);
            }

            view.SetRevealed(revealed);

            // × 的"待机浮动"必须跟着揭晓走：
            //   · 揭晓成红叉时不呼吸 —— 一堵墙不该给"可以踩"的信号；
            //   · 未揭晓（碑）时必须和普通节点一样呼吸 —— 否则"唯一不动的那块"就是 ×，
            //     等于换个方式把答案写在脸上，遮蔽白做。
            if (entry.Kind == MapNodeKind.Blocked) view.SetBobbing(!revealed);

            // × 的挡板**恒启用**：现在夜里只剩守门排的 ×，它必须真的挡路。
            // （上一版是"挡板跟着揭晓走"，那时所有排都有 ×，看不见时不能让人撞墙；
            //   这一版非守门排的 × 根本不生成，所以挡板可以一直生效。）
            if (entry.Blocker != null && !entry.Blocker.enabled)
            {
                entry.Blocker.enabled = true;
            }
        }
    }

    private void Update()
    {
        if (Flow == null) return;

        // ——— 黑夜模式（S93）———
        // F1 切换；可见度每帧按距离刷。放在最前面是因为它只影响画面，
        // 不影响这一帧的逻辑推进，早做晚做都一样，但它便宜（27 个距离）。
        ApplyNightToNodes();

        if (_bumpCooldown > 0f) _bumpCooldown -= Time.deltaTime;

        // 换层黑场：从全黑淡回画面（DescendToNextAct 里点亮）。
        // 用 unscaledTime —— 战斗节拍器会改 timeScale，黑场不该跟着变慢。
        if (_fade != null && _fade.gameObject.activeSelf)
        {
            float a = 1f - (Time.unscaledTime - _fadeFrom) / FadeSeconds;
            if (a <= 0f) _fade.gameObject.SetActive(false);
            else _fade.color = new Color(0f, 0f, 0f, a);
        }

        float dt = Time.deltaTime;

        // ⓪ 节拍器先走：它决定这一帧逻辑能不能推进（见 CombatBeatPlayer 的说明）。
        _beats.Tick(dt);
        SyncCombatBeats();

        // ① 稳态跑一帧 → 安全点提交 → 发战斗奖励。顺序是编排层的事，这里不拆开调。
        Flow.Tick(dt);

        ApplyModeEdges();           // ②
        SyncInputLocks();           // ③
        SweepResolvedNodes();       // ④ 已消耗的节点（整排）收走
        TrackSavePoints();          // ④' 存档时机（S66）：只在状态切换那一帧写

        OfferPendingDeckPick();     // ⑤ 有挂起的"选一张"就弹面板

        if (_presenter != null) _presenter.Tick(dt, Flow, _enemies);   // ⑤

        // ⑥ 有人倒下就把焦点收到"还站着的那些"的中点上。
        //    不做这一步的表现是：双敌打死一只之后，幸存的那只永久偏在屏幕一侧 ——
        //    玩家会以为"站位坏了"，其实是相机还在盯原来那条排面的中点（S30 实测）。
        if (_enemyFocus != null && _enemies.Count > 0) RefreshFocusOnSurvivors();

        // 正在为一张牌挑目标时，让敌人亮起来 —— 否则玩家得点空一次才知道该点谁
        bool awaitingTarget = _board != null && _board.AwaitingTarget;
        for (int i = 0; i < _enemies.Count; i++)
        {
            if (_enemies[i] != null) _enemies[i].SetTargetable(awaitingTarget);
        }

        // 敌人立牌活到"事件播完**且**没有谁还在倒下"为止 —— 别在切模式那一刻就销毁，
        // 否则死亡闪白、最后一击的反馈会被吃掉。
        // S14 起死亡是一段 1 秒的倒伏 + 淡出，比事件流水长，所以这里必须多等一会儿。
        if (_enemies.Count > 0 && !AnyEnemyDying() && (_presenter == null || !_presenter.InCombat))
        {
            ClearEnemyVisuals();
        }
    }

    // ————————————————————————————————————————————————

    /// <summary>
    /// 本局种子。**0 表示"每局换一个"**，非 0 表示"复现那一局"。
    ///
    /// 【为什么默认是 0（每次不同）】
    /// 用户要的是"每局地图不一样"。但随机必须**可复现** —— 不然玩家遇到"这局开局三连 ×"
    /// 根本没法报告，我们也无法重放。所以这里的做法是标准的 roguelike 口径：
    /// 种子每局现取，**开局就打在日志里**，想重放就把它填回 Inspector。
    ///
    /// 【为什么不用 System.Random / UnityEngine.Random】
    /// 那两者还顺手决定了"洗牌"，而洗牌走的是 Rng（跨运行时一致的 LCG）。
    /// 这里只在**取种子**这一步碰一次系统时钟，之后所有随机都由 Rng(seed) 派生。
    /// </summary>
    private int ResolveRunSeed()
    {
        if (seed != 0)
        {
            Debug.Log("[GameFlowHost] 本局种子 = " + seed + "（Inspector 指定，可复现）");
            return seed;
        }

        // TickCount（毫秒）与 Ticks 异或：单用 Ticks 在高频重启时低位相同，单用 TickCount 也够呛。
        int s = (int)(System.DateTime.UtcNow.Ticks ^ System.Environment.TickCount);
        if (s == 0) s = 1;      // 0 是"随机"的哨兵值，不能当种子用

        Debug.Log("[GameFlowHost] 本局种子 = " + s
                  + "（每局现取。想重放这一局：把它填进 Inspector 的 seed）");
        return s;
    }

    /// <summary>
    /// 两份池的候选卡表是否**逐项**相同（顺序也算）。
    ///
    /// 【为什么不用 HashSet】池的顺序会影响"同一份存档抽出同样的三张"这类可复现性 ——
    /// 顺序变了就是内容变了，不该被当成"一样"。而且抽样本身就是按 List 索引走的。
    /// </summary>
    private static bool SamePoolContent(IList<string> a, IList<string> b)
    {
        if (a == null || b == null) return a == b;
        if (a.Count != b.Count) return false;

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    /// <summary>
    /// 这一局是谁（S102）。优先级：存档 &gt; 开始界面的选择 &gt; 默认角色。
    ///
    /// 【为什么"存档优先"】读档必须还原**那一局**，不能因为玩家刚在菜单上点了别人就换角色 ——
    /// 那会让牌组、血量、战利品池全部对不上，而表面上"游戏正常开始了"。
    ///
    /// 【为什么找不到也不崩】角色 id 来自两处可能过期的来源（旧存档、被删掉的角色定义）。
    /// 退回默认角色至少能玩；崩掉则等于"存档打不开"，代价大得多。但**必须报警** ——
    /// 否则"我选的角色怎么变成守誓者了"会变成一个查不出来的悬案。
    /// </summary>
    private CharacterSpec ResolveCharacter()
    {
        string id = null;
        if (_resume != null && !string.IsNullOrEmpty(_resume.CharacterId)) id = _resume.CharacterId;
        if (string.IsNullOrEmpty(id)) id = StartIntent.CharacterId;

        if (!string.IsNullOrEmpty(id))
        {
            CharacterSpec found;
            if (PrototypeContent.BuildCharacterCatalog().TryGet(id, out found) && found != null)
            {
                return found;
            }

            Debug.LogWarning("[GameFlowHost] 找不到角色「" + id + "」，按默认角色开局。"
                             + "（可能是旧存档，或角色定义被删/改名）");
        }

        return PrototypeContent.DefaultCharacter();
    }

    private void BuildFlow()
    {
        Flow = new GameFlow();

        // 内容来源是「双轨」的：
        //   资产路径（优先）—— 跑一次菜单 yx3d/生成原型资产 后，改数值/加卡不用重编译
        //   代码路径（兜底）—— 没生成过就用 PrototypeContent，保证"点 Play 就能跑"
        // 两条路产出同构的 ICardLibrary / IEventNodeCatalog —— 模式机与结算器
        // 都不需要知道内容从哪来，这正是分层的回报。
        CardLibraryAsset cardAsset = Resources.Load<CardLibraryAsset>(DataPaths.CardLibrary);
        bool libraryFromAsset = cardAsset != null && cardAsset.Cards.Count > 0;
        Flow.Library = libraryFromAsset ? cardAsset.BuildLibrary() : PrototypeContent.BuildLibrary();

        // 【S103：卡库也要报规模】S96 那次"敌人 0 种"的教训是：**只报来源不报数量**，
        // 于是"资产存在但内容是旧的"看起来和"一切正常"一模一样。
        Debug.Log("[GameFlowHost] 卡牌 " + Flow.Library.Count + " 张（来源 "
                  + (libraryFromAsset ? "数据资产" : "代码内置") + "）");

        EventNodeCatalogAsset eventAsset = Resources.Load<EventNodeCatalogAsset>(DataPaths.EventNodeCatalog);
        Flow.EventNodes = eventAsset != null && eventAsset.Nodes.Count > 0
            ? eventAsset.BuildCatalog()
            : PrototypeContent.BuildEventNodes();

        // 敌人种类表（S10）：与上面两张表同构的双轨加载（资产优先 / 代码兜底）。
        // **必须在遭遇之前** —— 遭遇里只写了敌人 id，解析要靠它。
        EnemyCatalogAsset enemyAsset = Resources.Load<EnemyCatalogAsset>(DataPaths.EnemyCatalog);
        IEnemyCatalog enemies = enemyAsset != null && enemyAsset.Enemies.Count > 0
            ? enemyAsset.BuildCatalog()
            : PrototypeContent.BuildEnemies();

        int enemyKinds = 0;
        foreach (EnemySpec spec in enemies.All) enemyKinds++;

        // 【★ S96：0 种必须喊出来，并退回代码表】
        // 这是 2026-11-20 真机踩到的坑：敌人资产里 18 个 .asset 的 m_Script 是 0
        // （EnemyDef 当时没有独立文件，Unity 不认它是 MonoScript），反序列化后全是 null，
        // 于是"资产非空、装出来 0 种"。后果是**每场遭遇都解析不出敌人**，
        // 玩家进战斗只看到一块空地 —— 而日志里只有一句"敌人种类 0 种"，看着像个正常统计。
        // 判据必须落在"装出来几种"上，不是"列表长不长为空"。
        if (enemyKinds == 0)
        {
            Debug.LogError("[GameFlowHost] 敌人资产装出来 0 种 —— 这会让所有遭遇都变成空场。"
                           + "已退回代码内置的敌人表。检查 Assets/Resources/GameData/Enemies/*.asset "
                           + "是否 m_Script 丢失（成因见 EnemyDef.cs 文件头）。");
            enemies = PrototypeContent.BuildEnemies();
            enemyKinds = 0;
            foreach (EnemySpec spec in enemies.All) enemyKinds++;
        }

        Debug.Log("[GameFlowHost] 敌人种类 " + enemyKinds + " 种");

        EncounterCatalogAsset encounterAsset = Resources.Load<EncounterCatalogAsset>(DataPaths.EncounterCatalog);
        Flow.Encounters = encounterAsset != null && encounterAsset.Encounters.Count > 0
            ? encounterAsset.BuildCatalog(enemies)
            : PrototypeContent.BuildEncounters(enemies);

        Flow.Factory = new CombatFactory(Flow.Library);

        // 卡池：三份「发现」共用一张表（战斗奖励 / 问号事件 / 局内发现），
        // 差别只在各自的 Destination 上。
        //
        // 加载方式是"按代码里的 id 逐个找资产、缺了回退代码内置"——
        // 于是"加一份池"只需要在 PrototypeContent.BuildPools 里加一条，**这里一行都不用改**。
        // （某一份资产缺失只会体现为回退计数，不会静默丢池。）
        DictionaryCardPoolCatalog poolCatalog = new DictionaryCardPoolCatalog();
        int poolsFromAsset = 0;

        int poolDrift = 0;
        string poolDriftDetail = "";

        foreach (CardPool codePool in PrototypeContent.BuildPools().All)
        {
            CardPoolDef def = Resources.Load<CardPoolDef>(DataPaths.PoolResourcesDir + "/" + codePool.Id);

            if (def != null && def.Pool.Count > 0)
            {
                // 【★ S102：资产与代码不一致时必须喊出来】
                // 池是"双轨"的：代码里有一份、Resources 里有资产，运行时**资产优先**。
                // 于是"改了角色卡池、忘了重跑生成原型资产"的表现是：
                // 代码里守誓者只剩 16 张，实际发牌用的却是资产里那 34 张 ——
                // 卡池区分看起来做了，实际没生效，而且**不报错**。
                // 判据用"逐项比较"而不是"数量相同"：数量一样但换了一张牌同样是坏的，
                // 而那种情况靠数量根本发现不了。
                if (!SamePoolContent(def.Pool, codePool.Pool))
                {
                    poolDrift++;
                    poolDriftDetail += " " + codePool.Id + "（资产 " + def.Pool.Count
                                        + " / 代码 " + codePool.Pool.Count + "）";
                }

                poolCatalog.Add(def.BuildPool());
                poolsFromAsset++;
            }
            else
            {
                poolCatalog.Add(codePool);
            }
        }

        if (poolDrift > 0)
        {
            Debug.LogWarning("[GameFlowHost] 有 " + poolDrift + " 份卡池的**资产与代码不一致**："
                             + poolDriftDetail + "　运行时用的是资产（旧的那份）。"
                             + "跑一次「yx3d/生成原型资产（PrototypeContent → SO）」即可对齐。");
        }

        Flow.Pools = poolCatalog;

        Debug.Log("[GameFlowHost] 卡池 " + poolCatalog.Count + " 份（其中 " + poolsFromAsset + " 份来自资产）");

        // ——— S103：卡库与卡池必须对得上 ———
        //
        // 【为什么这条必须硬校验】卡库是"资产优先、不回退"的（资产非空就用资产）。
        // 而池子是双轨的：代码里的池会引用刚加的新卡，资产里的卡库却没有它们 ——
        // 于是奖励三选一会抽到**不存在的卡 id**：轻则静默跳过（三选一变两选一），
        // 重则空引用。这与 S96 的"敌人资产装了 0 种"是同一类故障：**过期资产伪装成正常加载**。
        //
        // 判据落地在"池引用的每个 id 库里有"上 —— 它同时覆盖了角色卡池、起手牌组、
        // 以及事件池，比逐个表去比长度可靠得多。
        if (libraryFromAsset)
        {
            int missingCards = 0;
            string missingDetail = "";

            foreach (CardPool pool in poolCatalog.All)
            {
                for (int i = 0; i < pool.Pool.Count; i++)
                {
                    CardSpec probe;
                    if (Flow.Library.TryGet(pool.Pool[i], out probe) && probe != null) continue;

                    missingCards++;
                    if (missingCards <= 6) missingDetail += " " + pool.Id + ":" + pool.Pool[i];
                }
            }

            if (missingCards > 0)
            {
                Debug.LogError("[GameFlowHost] 卡库（" + Flow.Library.Count + " 张，来自资产）缺少 "
                               + missingCards + " 张池子里引用的卡：" + missingDetail
                               + "　—— 这是**资产过期**：代码里新加的卡还没烘进 Resources/GameData/Cards。"
                               + "已临时回退到代码内置卡库（能玩，但 Inspector 里的改动不生效）。"
                               + "跑一次「yx3d/生成原型资产（PrototypeContent → SO）」即可对齐。");

                Flow.Library = PrototypeContent.BuildLibrary();
                Flow.Factory = new CombatFactory(Flow.Library);
            }
        }

        // 遗物表（S26）：与上面几张表同构的双轨加载（资产优先 / 代码兜底）。
        // **必须早于开局 GrantRelic** —— 那两件遗物就是按 Flow.Relics 抽出来的。
        RelicCatalogAsset relicAsset = Resources.Load<RelicCatalogAsset>(DataPaths.RelicCatalog);
        _relicAsset = relicAsset;
        Flow.Relics = relicAsset != null && relicAsset.Relics.Count > 0
            ? relicAsset.BuildCatalog()
            : PrototypeContent.BuildRelics();

        // 局自己拿住表（S25）。掉落那一段（RelicDrops.Grant）手上只有 IRunState，
        // 而"一次宝箱掉哪一件"必须查表 —— 所以表得挂在局上，不能只在调用方手边。
        Flow.Run.RelicCatalog = Flow.Relics;

        // ——— S102：先定"这一局是谁" ———
        //
        // 【为什么必须排在最前】血量 / 能量 / 手牌上限 / 起始金币 / 起手牌组 / 开局遗物
        // 现在全是**角色的属性**。先拿到角色再装配，后面每一处都不用再问"这是谁"。
        // 三处来源按优先级：存档（读档时）> 开始界面的选择 > 默认角色（守誓者）。
        CharacterSpec hero = ResolveCharacter();
        Flow.Run.CharacterId = hero.Id;
        Flow.RewardPoolId = hero.RewardPoolId;    // 战利品池跟着角色走

        // 基值 -> 种子 -> 当前血 -> 开局遗物。**顺序不能换**：
        // GrantRelic 会按"上限涨了多少"同步补当前血，所以当前血必须先是一个有效值。
        Flow.Run.Gold = hero.StartingGold;
        Flow.Run.BossNodeId = NodeIds.Boss;   // 打赢它 = 这一层结束（层数 +1）
        // 每场的金币不再在这里配：它取决于节点层级与敌型，由 MapNodeTrigger 进战斗前写入。
        // 这里留 0 —— 装配漏了就不会发光，问题能立刻看见。
        Flow.Run.CombatGoldReward = 0;

        Flow.Run.SetBaseStats(hero.MaxHp, hero.EnergyPerTurn, hero.HandSize);
        Flow.Run.Seed = ResolveRunSeed();
        Flow.Run.PlayerHp = hero.MaxHp;

        Debug.Log("[GameFlowHost] 角色 = " + hero.DisplayName + "（" + hero.Id + "）"
                  + "　血上限 " + hero.MaxHp + "　能量 " + hero.EnergyPerTurn
                  + "　手牌 " + hero.HandSize + "　战利品池 " + hero.RewardPoolId);

        // ——— S66：有档就恢复，没档才发开局遗物 ———
        //
        // 【顺序】SetBaseStats 必须在读档之前（它是"基值"，遗物的修正叠在它上面）；
        // 而 ApplyTo 内部会逐件 GrantRelic 重算 Stats，所以血量上限/能量/手牌都会跟着回来。
        //
        // 【失败要退回新局，而不是继续跑】读档失败还接着用那份半成品，会得到
        // "血量 0、牌组空"的局 —— 那比明确地重开一局难受得多。
        bool resumed = false;
        if (_resume != null)
        {
            string applyError = _resume.ApplyTo(Flow.Run, Flow.Relics);
            if (applyError == null)
            {
                resumed = true;
                Debug.Log("[GameFlowHost] 已读档：seed=" + Flow.Run.Seed + "　第 " + Flow.Run.Act
                          + " 层　HP " + Flow.Run.PlayerHp + "/" + Flow.Run.PlayerMaxHp
                          + "　金币 " + Flow.Run.Gold + "　牌组 " + Flow.Run.Deck.Count
                          + " 张　遗物 " + Flow.Run.Relics.Count + " 件"
                          + (string.IsNullOrEmpty(_resume.PendingNodeId)
                              ? "　位置在走廊" : "　待打节点 " + _resume.PendingNodeId));
            }
            else
            {
                Debug.LogWarning("[GameFlowHost] 读档失败，按新局开始：" + applyError);
                _resume = null;
            }
        }

        if (!resumed)
        {
            // ① 角色专属遗物：**固定**（S102）。它是"我在玩谁"的第一条可感知规则 ——
            //    守誓者开场 6 甲、拾荒者每回合多抽一张，玩两分钟就能感到差别。
            for (int i = 0; i < hero.StartingRelics.Count; i++)
            {
                Flow.Run.GrantRelic(hero.StartingRelics[i]);
            }

            // ② 再随机一件：总量与以前一样（专属 1 + 随机 1 = 原来的 2 件），
            //    随机性留在"这一局多拿到什么"，而不在"我是谁"。
            //    owned 传 Flow.Run.Relics —— 刚戴上的专属遗物因此不会重复发。
            List<string> extraRelics = PrototypeContent.PickStartingRelics(
                Flow.Relics, Flow.Run.Rng, PrototypeContent.StartingRelicCount);
            for (int i = 0; i < extraRelics.Count; i++)
            {
                Flow.Run.GrantRelic(extraRelics[i]);
            }

            // 打出来：改完遗物表发现"怎么没生效"，第一件事是看这局到底发了什么
            Debug.Log("[GameFlowHost] 开局遗物 " + Flow.Run.Relics.Count + " 件："
                      + string.Join(" / ", Flow.Run.Relics)
                      + "（专属 " + string.Join(" / ", hero.StartingRelics) + "）"
                      + "　=> 上限 " + Flow.Run.PlayerMaxHp + " HP，能量 " + Flow.Run.EnergyPerTurn
                      + "，手牌 " + Flow.Run.HandSize);

            Flow.Run.Deck.Clear();
            Flow.Run.Deck.AddRange(hero.StartingDeck);
        }

        // 打出来：改了资产却发现"没生效"，第一件事就是看这行说的是哪条路
        Debug.Log("[GameFlowHost] 内容来源 = 卡牌 "
                  + (cardAsset != null ? "数据资产" : "代码内置")
                  + " / 遗物 "
                  + (relicAsset != null ? "数据资产（" + Flow.Relics.All.Count + " 件，Resources/"
                                          + DataPaths.RelicCatalog + "）"
                                        : "代码内置 PrototypeContent"));
    }

    private void BuildUi()
    {
        UiRoot.Ensure();

        RectTransform layer = UiRoot.CreateLayer("GameUI", false);

        _board = CardBoardView.Create(layer);
        _board.Bind(Flow);
        _board.SetArt(_cardArt != null ? _cardArt.Fallback : null);
        if (_cardArt != null) _board.SetArtResolver(_cardArt.Resolve);
        _board.SetCardScale(cardScale);
        _board.SetCardSpacing(cardSpacing);

        _status = StatusPanelView.Create(layer);
        _status.Bind(Flow);
        _status.SetPresenter(_presenter);

        // ——— S27：三块会随战斗变化的状态 UI ———
        //
        // 【为什么都建在 layer 里、且都在 _board 之后】
        // ① uGUI 靠 sibling 顺序决定渲染与命中顺序。CardBoardView 有一块铺满屏幕的透明挡板
        //    （"点空白 = 取消选中"），后建的一律盖在它上面 —— 遗物栏要能被悬停，就必须后建。
        // ② 名牌接的是"每帧跟随"而不是点击：它挂 CanvasGroup.blocksRaycasts=false，
        //    所以不会挡住 3D 射线（见 EnemyPlateView 文件头）。
        _playerHud = PlayerHudView.Create(layer);
        _playerHud.Bind(Flow, _presenter);

        _plates = EnemyPlateView.Create(layer);
        _plates.Bind(Flow, _presenter, _enemies);

        // ——— 暂停菜单（S130）———
        // 【为什么建在最后】uGUI 按 sibling 顺序渲染，最后建的盖在最上面。
        // 它自带一层全屏遮罩，建早了会被卡面/名牌盖住，导致"菜单开着还能点到牌"。
        _pause = PauseMenuView.Create(layer);
        _pause.ResumeRequested = ClosePause;
        _pause.MenuRequested = OnPauseMenuRequested;

        // 名牌可命中之后，点它要能选中敌人（否则敌人头顶会出现一块点不动的死区）
        _plates.SetBoard(_board);

        // 反方向也接一条（S59）：选牌模态要给名牌关射线，否则它会盖住手牌抢点击
        _board.SetPlates(_plates);

        _relicBar = RelicBarView.Create(layer);
        _relicBar.Bind(Flow, _relicAsset);

        // 金币徽章：整局资源，探索态也要显示 —— 所以它不挂在 PlayerHudView（那块战斗外会整块隐藏）
        _goldBadge = GoldBadgeView.Create(layer);
        _goldBadge.Bind(Flow);

        // 层数徽章（S80）：左上角常驻。换层时它自己跟着 Run.Act 变，
        // 这里不需要在 DescendToNextAct 里手动刷新。
        _actBadge = ActBadgeView.Create(layer);
        _actBadge.Bind(Flow);

        // 血量徽章（S89）：常驻左上，层数下面。战斗内自动隐藏（那座状态条更详细）。
        // 事件扣血（开箱 −8 / 搜刮 −6）在探索态判断不了"要不要紧"，就是缺这一块。
        _vitalBadge = VitalBadgeView.Create(layer);
        _vitalBadge.Bind(Flow);

        // 商店面板：放在最上面一层 —— 它压住场景，也压住手牌。
        RectTransform shopLayer = UiRoot.CreateLayer("ShopLayer", false);
        _shopPanel = ShopPanelView.Create(shopLayer);

        // 事件说明牌（S94）：只是一块**读**的牌子，压在屏幕上沿，不吃射线。
        // 选项仍然是卡面（CardBoardView 画的那一扇），所以它不需要挡任何东西 ——
        // 建在商店之前/之后都无所谓，放在这里只是让"事件相关的东西"挨在一起。
        _eventBanner = EventBannerView.Create(UiRoot.CreateLayer("EventLayer", false));
        _eventBanner.Bind(Flow);

        // 卡图用**懒取**的委托：面板在这一行之后才可能被用到，但 `_cardArt` 的构造时机
        // 不保证在这里之前（BuildCardArt 在 Start 的另一段）。传方法组会捕获 null，
        // 传 lambda 则在每次调用时读字段 —— 少一个"图始终不出来"的时序坑。
        _shopPanel.Bind(Flow, delegate (string cardId)
        {
            return _cardArt != null ? _cardArt.Resolve(cardId) : null;
        });

        // 选牌面板（S31）叠在最上面：它可能压在商店或事件模态之上。
        RectTransform pickLayer = UiRoot.CreateLayer("DeckPickLayer", false);
        _deckPicker = DeckPickerView.Create(pickLayer);
        _deckPicker.Bind(Flow, delegate (string cardId)
        {
            return _cardArt != null ? _cardArt.Resolve(cardId) : null;
        });

        // ——— 查看面板（S89：挪到选牌面板**之上**）———
        //
        // 【为什么原来在下面、为什么现在要挪】uGUI 的前后完全由 sibling 顺序决定。
        // 原来它建在选牌面板之前，于是"升级哪张牌"的面板会压住牌组 —— 玩家想先翻一下
        // 牌组再决定升哪张，结果 Tab 打开的面板被挡在升级窗口后面（用户实测截图）。
        //
        // 这是**顺序问题，不是尺寸问题**：升级时最需要牌组信息，所以牌组必须能盖住它。
        // 但仍然要早于结束界面与黑场 —— 那两块是该盖住一切的东西。
        //
        // 这一层用 blocksClicks=false 建：挡板由面板自己那块（alpha 0.58）的遮罩承担 ——
        // CreateLayer 的挡板是几乎全透明的，压不住底下的画面，看牌组时太吵。
        RectTransform overlayLayer = UiRoot.CreateLayer("DeckOverlayLayer", false);
        _deckView = DeckOverlayView.Create(overlayLayer);

        // 三元里不能直接放方法组（编译器推不出委托类型），所以显式转一下
        System.Func<string, Sprite> artOf =
            _cardArt != null ? (System.Func<string, Sprite>)_cardArt.Resolve : null;

        _deckView.Bind(Flow, artOf, _cardArt != null ? _cardArt.Fallback : null);
        _deckView.SetFaithfulPileOrder(faithfulPileOrder);

        // ——— S69：结束界面（最上面一层）———
        // 它必须比商店/选牌面板更晚创建：局结束时如果有面板还开着，结束界面要压在它们上面。
        RectTransform endLayer = UiRoot.CreateLayer("EndLayer", false);
        _endOverlay = EndOverlayView.Create(endLayer);
        _endOverlay.PrimaryClicked = OnEndPrimary;
        _endOverlay.SecondaryClicked = OnEndSecondary;
        _endOverlay.Hide();

        // ——— S78：换层黑场（最上面一层）———
        // 它比结束界面还晚创建，所以盖在所有东西之上；但**不吃射线** ——
        // 一层 0.55 秒会消失的东西不应该挡住任何点击。
        RectTransform fadeLayer = UiRoot.CreateLayer("FadeLayer", false);
        Image fade = UiKit.Panel("Fade", fadeLayer, 0, new Color(0f, 0f, 0f, 0f));
        fade.sprite = UiSprites.Solid();
        UiKit.Stretch(fade.rectTransform);
        fade.raycastTarget = false;
        fade.gameObject.SetActive(false);
        _fade = fade;
    }

    /// <summary>
    /// 构建"卡 id → 插画"的索引（"每卡独立插画"的两条入口都在这儿接上）。
    ///
    ///   ① 显式入口：CardDef.Art / ArtResourcePath —— 只有走资产路径时才有。
    ///   ② 约定入口：Resources/Cards/&lt;卡id&gt; —— 由 CardArtLibrary 自己找，这里不用管。
    ///   ③ 兜底：默认图 cardArtResourcePath。
    ///
    /// 顺手把每张卡都解析一遍（预热 + 统计），于是启动日志能直接回答
    /// "我放的那几张图到底生效了没有" —— 配图时第一眼看的就是那行。
    /// </summary>
    private CardArtLibrary BuildCardArt()
    {
        Sprite fallback = LoadDefaultCardArt();
        CardArtLibrary art = new CardArtLibrary(fallback);

        CardLibraryAsset cardAsset = Resources.Load<CardLibraryAsset>(DataPaths.CardLibrary);
        if (cardAsset != null && cardAsset.Cards.Count > 0)
        {
            Dictionary<string, Sprite> map = cardAsset.BuildArtMap();
            foreach (KeyValuePair<string, Sprite> kv in map) art.RegisterOverride(kv.Key, kv.Value);
        }

        int total = 0;
        int own = 0;
        if (Flow != null && Flow.Library != null)
        {
            foreach (CardSpec spec in Flow.Library.All)
            {
                if (spec == null || string.IsNullOrEmpty(spec.Id)) continue;
                total++;
                if (!ReferenceEquals(art.Resolve(spec.Id), fallback)) own++;
            }
        }

        Debug.Log("[GameFlowHost] 卡面插画：共 " + total + " 张卡，其中 " + own
                  + " 张有自己的图（含显式配图 " + art.OverrideCount + " 张）。" +
                  "约定入口 = Resources/" + CardArtLibrary.ConventionDir + "/<卡id>，其余用默认图。");

        return art;
    }

    /// <summary>
    /// **默认**卡面插画：任何一张卡没找到自己的图时用它。
    /// 走 Resources 是为了"换图不用改代码、也不用预制体"；找不到就是纯色占位 ——
    /// 缺一张图不该让游戏跑不起来。
    /// </summary>
    private Sprite LoadDefaultCardArt()
    {
        if (string.IsNullOrEmpty(cardArtResourcePath)) return null;

        Sprite asSprite = Resources.Load<Sprite>(cardArtResourcePath);
        if (asSprite != null) return asSprite;

        Texture2D tex = Resources.Load<Texture2D>(cardArtResourcePath);
        if (tex == null)
        {
            Debug.LogWarning("[GameFlowHost] 找不到默认卡面插画 Resources/" + cardArtResourcePath
                             + "，没有自己插画的卡将用纯色占位（不影响功能）。");
            return null;
        }

        return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    // ————————————————————————————————————————————————
    //  模式边沿
    // ————————————————————————————————————————————————

    /// <summary>
    /// 观测模式变化。模式机只发请求、只管切换；"进战斗要干什么"是表现层的事，放在这里。
    /// </summary>
    private void ApplyModeEdges()
    {
        GameModeId now = Flow.Modes.CurrentId;
        if (now == _lastMode) return;
        _lastMode = now;

        if (now == GameModeId.Combat) OnEnterCombat();
        else OnExitCombat();
    }

    private void OnEnterCombat()
    {
        // 走"logic"源的旁路请求 —— 转移表里没有 (Idle,Combat) 这条边，也不该有：
        // 进战斗的触发源是逻辑（踩到节点），不是玩家意图。
        if (_player != null) _player.EnterCombat();

        // 环境底噪让位（S121）：战斗里全是短音效，底噪会和中低频糊在一起。
        AmbiencePlayer.SetCombat(true);
        MusicPlayer.SetCombat(true);

        // 【顺序很重要】先解析本场用哪块战场地，再摆敌人 ——
        // 排面的位置和间距都由它决定。
        // 触发它的那场战斗是哪个节点，事实只在一处：CombatContext.PendingNodeId
        // （进战斗时由 CombatMode 写进去的）。
        _arena = PrototypeContent.ArenaForNode(Flow.Combat.PendingNodeId, Flow.Run.Act);

        Debug.Log("[战斗] 开打时玩家 " + (_player != null ? _player.transform.position.ToString("F2") : "（无玩家）")
                  + "，节点 " + Flow.Combat.PendingNodeId);

        // 地图标记收起来 —— 否则敌人（开在身前 3 米）会正好站在下一个节点标记的位置上，
        // 画面上是"敌人站在篝火里"。见 _nodes 的注释。
        SetNodeMarkersVisible(false);

        // 【S93 第二次调整：战斗里**不**提亮了】
        // 第一版进战斗会把黑夜关掉，理由是可读性。用户实测后否掉了 ——
        // 黑暗中打一场才是这个模式该有的样子，而且敌人立牌用的是自绘 unlit shader，
        // 本来就不吃场景灯光，所以"看不清敌人"这件事根本不会发生。
        // 这里刻意什么都不做：黑夜状态由 F1 与 _nightWanted 决定，与战斗无关。

        // S34：把闸门与回合下限交给这场战斗。
        // 敌人回合 0.6 s 是"一拍"的长度；动画做完之后这里不需要改。
        if (Flow.Combat != null && Flow.Combat.Manager != null)
        {
            Flow.Combat.Manager.PresentationBusy = delegate { return _beats.IsBusy; };
            Flow.Combat.Manager.EnemyTurnMinSeconds = 0.6f;
            Flow.Combat.Manager.TurnEndMinSeconds = 0.35f;
        }

        _lastIntentCount = 0;
        _enemyBeatQueued = false;

        SpawnEnemyVisuals();

        // 锁镜头直面敌人。必须在 SpawnEnemyVisuals 之后 —— 先有敌人才有得看。
        // 多敌时看向**中点**（S10）：只盯第一个的话，另一只会在屏幕外。
        if (_camera != null && _enemyFocus != null) _camera.SetLookTarget(_enemyFocus);

        // ——— S99：把"开打这一刻"的站位重新写一次档 ———
        //
        // 【为什么必须重写】上一次写档发生在 **OnCombatNodeEntering**（触发那一帧），
        // 而从"踩进触发圈"到"移动真的被锁住"之间，玩家还会往前走一两帧（模式机的安全点）。
        // 读档还原的是**存档里的坐标** —— 那个坐标比真正开打的位置靠后一点点，
        // 于是读档后玩家站得稍远：敌人显得更小、更靠上（用户实测："敌人底部与手牌顶部平齐，
        // 读档后却更高一点"）。
        //
        // 让"存档坐标 = 开打坐标"，这条差异就从结构上消失了，不靠任何估计值。
        // 读档进来的这一场也会经过这里（写回的是同一个坐标，幂等）。
        string pendingEnc;
        SaveNow(Flow.Combat.PendingNodeId, EncounterIdForNode(Flow.Combat.PendingNodeId, out pendingEnc) ? pendingEnc : null);

        Debug.Log("[GameFlowHost] → 进入战斗（镜头已锁定；场地 = "
                  + (_arena != null ? "「" + _arena.DisplayName + "」" : "走廊")
                  + "，节点 " + Flow.Combat.PendingNodeId + "）");
    }

    /// <summary>
    /// 观察战斗状态，把"该插一拍"的时刻入队（S34）。
    ///
    /// 【为什么在这里看而不是让逻辑层发事件】节拍属于表现层：加一拍不该改战斗规则。
    /// 逻辑层只负责"忙的时候别推进"，至于什么时候忙，由这里决定。
    /// </summary>
    private void SyncCombatBeats()
    {
        CombatManager manager = Flow.Combat != null ? Flow.Combat.Manager : null;
        if (manager == null || manager.State == null) { _enemyBeatQueued = false; return; }

        // 【★ 每帧自愈：闸门没挂上就补挂】
        // 上一版只在 OnEnterCombat 里挂一次，而那一刻 manager 可能还没被创建
        // （创建发生在模式 Enter 里）。挂空的后果是**停顿完全不存在**，且不报错。
        // 这里每帧检查一次，谁都别再依赖"初始化顺序"这件事。
        if (manager.PresentationBusy == null)
        {
            manager.PresentationBusy = delegate { return _beats.IsBusy; };
            if (manager.TurnEndMinSeconds <= 0f) manager.TurnEndMinSeconds = 0.35f;
            if (manager.EnemyTurnMinSeconds <= 0f) manager.EnemyTurnMinSeconds = 0.6f;
            Debug.Log("[Combat] 节拍闸门已补挂（回合结束 " + manager.TurnEndMinSeconds
                      + "s / 敌人回合 " + manager.EnemyTurnMinSeconds + "s）");
        }

        // 证据：每次进入"回合结束"打一行。**如果这行每回合都出现，说明阶段在跑**；
        // 那时若仍感觉不到停顿，问题就只剩"时长太短"，而不是"没执行"。
        // 【毫秒级】日志只有"时:分:秒"量不出 0.5 s 和 0.9 s 的差别，
        // 而这一串 bug 的关键恰恰是"一回合该多长"。用 time 的小数位把间隔钉出来。
        if (manager.TurnEndsSeen != _lastTurnEndsSeen)
        {
            _lastTurnEndsSeen = manager.TurnEndsSeen;
            Debug.Log("[Combat] 回合结束 #" + manager.TurnEndsSeen
                      + " @ " + Time.time.ToString("F2")
                      + "（上次至今 " + (Time.time - _lastTurnEndTime).ToString("F2") + "s）");
            _lastTurnEndTime = Time.time;
        }

        // 阶段切换也记一条：能看出"回合结束 → 敌人回合 → 玩家行动"各自占了多少时间，
        // 以及有没有哪一跳被整个跳过（例如直接从清理跳到下一回合）。
        // 【★ 按轨迹打印，不再按帧采样 label】
        // 一帧内可以走完好几个阶段，采样只能看到首尾；轨迹是累积的，一条不漏。
        while (_phaseTrailSeen < manager.PhaseTrail.Count)
        {
            string name = manager.PhaseTrail[_phaseTrailSeen];
            _phaseTrailSeen++;
            Debug.Log("[Combat] → " + name + " @ " + Time.time.ToString("F2")
                      + "（回合 " + manager.State.Turn + "，dt " + Time.deltaTime.ToString("F3") + "）");
        }

        // 【★ 2026-11-04：改为"点击即起拍"】
        //
        // 前两种做法都失败过：
        //   ① 比对 `State.Turn` —— 漏一次观察就永久丢一拍（表现：只有前几次有停顿）
        //   ② 比对 `PhaseLabel == "回合结束"` —— 阶段机一旦提前 Finished，
        //      之后**再也没有阶段**，于是完全不停顿。
        //      日志证据：`回到探索` 之后还冒出一条 `回合结束 #12`，
        //      说明阶段和 UI 已经脱节 —— 阶段没了，但按钮还能点。
        //
        // 现在盯**意图队列的边沿**：0 → 1 = 玩家刚按下行动（结束回合或出牌）。
        // 这一拍由点击本身触发，不依赖阶段机状态、也不依赖任何比对 —— 点了就一定停。
        int queued = Flow.Combat.Actions != null ? Flow.Combat.Actions.Count : 0;
        if (queued > 0 && _lastIntentCount == 0
            && Flow.Combat.Actions.HeadIs(PlayerActionKind.EndTurn))
        {
            _beats.Enqueue(CombatBeat.TurnEndSweep);
        }
        _lastIntentCount = queued;

        // 进入敌人回合 → 播"立牌前扑"。每回合只入队一次。
        bool enemyPhase = manager.PhaseLabel == "敌人回合";
        if (enemyPhase && !_enemyBeatQueued)
        {
            _beats.Enqueue(CombatBeat.EnemyAttack);
            _enemyBeatQueued = true;

            // 【诊断】敌人出手前打一行"血量 + 意图"。
            // 半血暴走的规则是 hp% <= 阈值，而界面上只有一个血条 ——
            // 玩家（和我）看不到百分比时只能凭感觉猜"为什么它一直在攻击"。
            // 这行把判断依据直接写出来：46% 意味着已经低于 50% 的阈值。
            CombatState st = manager.State;
            if (st != null && Flow.Library != null)
            {
                for (int i = 0; i < st.Enemies.Count; i++)
                {
                    CombatantState e = st.Enemies[i];
                    if (e.IsDead) continue;

                    EnemyIntent it = st.PreviewIntent(e, Flow.Library);
                    int pct = e.MaxHp > 0 ? (e.Hp * 100 / e.MaxHp) : 0;

                    // 回合数也要打：轮转是 (Turn-1)%招式数，Turn 卡住不动就会永远出同一张牌。
                    // “一直攻击”到底是“半血暴走”还是“回合数没动”，看这一行就能分开。
                    Debug.Log("[Enemy] 回合 " + st.Turn + "　" + e.DisplayName + " " + e.Hp + "/" + e.MaxHp
                              + "（" + pct + "%）意图=" + (it.CardName ?? "?") + "　伤害 " + it.Damage
                              + "　自身荆棘 " + e.GetStatus(StatusKind.Thorns));
                }
            }
        }
        else if (!enemyPhase)
        {
            _enemyBeatQueued = false;
        }
    }

    private void OnExitCombat()
    {
        _beats.Clear();
        _lastIntentCount = 0;
        _enemyBeatQueued = false;
        _lastSpawnNodeId = null;
        OnExitCombatBody();
    }

    private void OnExitCombatBody()
    {
        if (_player != null) _player.ExitCombat();

        // 底噪回到正常（S121）。平滑回升，不是瞬间跳。
        AmbiencePlayer.SetCombat(false);
        MusicPlayer.SetCombat(false);

        SetNodeMarkersVisible(true);

        // 黑夜不在这里做任何恢复：战斗期间它从未被关掉（见 OnEnterCombat 的注释）。
        // 保留一句说明，免得下一个人以为漏了一行"恢复黑夜"。

        if (_camera != null)
        {
            _camera.SetLookTarget(null);
            HandOffCameraAngles();
        }

        _arena = null;

        // 敌人占位体的销毁交给 Update 里的"事件播完"判断，这里不动它。
        Debug.Log("[GameFlowHost] → 回到探索");
    }

    /// <summary>
    /// 把镜头的**水平朝向**一次性交还给数据层。
    ///
    /// 【只交还 yaw，绝不写 CameraPitch】—— 2026-10-13 修掉的 bug：
    /// 战斗时镜头会微微下压去框住敌人（CameraController.aimHeightOffset），
    /// 原先把 euler.x 一起写回去，等于把"战斗取景的俯仰"变成了"玩家自己的俯视"。
    /// 于是每打完一场，玩家在探索里就一直低着头走路（约 −15°，不会自己恢复）。
    /// 俯仰角的所有权本来就只在输入层（鼠标），镜头无权改它 —— 这是"表现层只读"的一部分。
    ///
    /// 不写 pitch 会带来一次朝向跳变（从战斗取景角度回到玩家自己的角度），
    /// 由 CameraController 在解锁后平滑补回来（recenterTime），不在这一帧硬切。
    /// yaw 不需要过渡：战斗结束时镜头已经正对着敌人，写回去就是连续的。
    /// </summary>
    private void HandOffCameraAngles()
    {
        if (_camera == null || _player == null) return;
        _player.Data.CameraYaw = _camera.transform.eulerAngles.y;
    }

    /// <summary>
    /// 把"能不能走 / 能不能转视角"同步给角色数据。规则只有一处：GameFlow.ShouldLockMovement
    /// —— 这里不重复判断模式，只在这里额外叠一条表现层自己的条件。
    /// </summary>
    /// <summary>
    /// 有挂起的选牌就弹面板（S31）。
    ///
    /// 【为什么放在宿主这里轮询，而不是让执行器直接弹】
    /// 效果执行器在 L1，不认识模态机；而且事件牌的模态可能还压在上面，
    /// 这时候再推一个会让"关掉上面那个"变成关掉选牌。所以等到**模态清空 + 回到探索**再弹。
    /// 这个挂起位只有两个出口（选中 / 放弃），都会清掉它，不会一直留着。
    /// </summary>
    private void OfferPendingDeckPick()
    {
        if (Flow == null || Flow.Run == null) return;

        bool upgrade = Flow.Run.PendingUpgrade;
        bool remove = Flow.Run.PendingRemove;
        if (!upgrade && !remove) return;

        if (Flow.Modes.CurrentId != GameModeId.Exploration) return;

        // 【为什么允许"压着商店面板"弹】删牌服务是在商店里买的：
        // 如果非要等商店关掉才弹选牌，玩家得先离开商店再被拦一次，很别扭。
        // 所以唯一允许叠上去的模态是商店 —— 其它模态（事件/奖励）要等它先结束，
        // 否则"关掉上面那个"会变成关掉选牌器。
        if (Flow.Modes.HasModal && Flow.Modes.TopModal != ModalId.Shop) return;

        Flow.Modes.Post(ModeRequest.PushModal(
            ModalId.DeckPick, upgrade ? "upgrade" : "remove", ModePriority.Ui,
            new DeckPickPayload
            {
                Purpose = upgrade ? DeckPickPurpose.Upgrade : DeckPickPurpose.Remove
            }));
    }

    private void SyncInputLocks()
    {
        if (_player == null) return;

        bool modeLock = Flow.ShouldLockMovement;

        // 查看面板打开时同样锁住移动与视角 —— 一边翻牌组一边还能走动/转镜头，
        // 会让人以为面板是半透明的贴纸；而且点到 3D 场景的东西会从面板背后生效。
        // 商店面板同样算"UI 开着"（S31）：不然玩家可以一边逛商店一边走开，
        // 面板悬在半空、还能撞上别的节点 —— 和"翻牌组还能走动"是同一类问题。
        bool shopOpen = Flow.Shop != null && Flow.Shop.Session != null;
        bool uiOpen = (_deckView != null && _deckView.IsOpen) || shopOpen || _endVisible;

        // 揭晓演出进行中：锁住移动（不锁视角 —— 玩家正想看清那块碑）。
        // 不锁的话，玩家在 0.42 秒里走出去，战斗会在身后弹出来，看起来像"穿过了节点"。
        _player.Data.MovementLocked = modeLock || uiOpen || MapNodeTrigger.AnyRevealing;

        // 拖卡期间也要停掉"按住左键转视角"：拖动时左键必然是按住状态，
        // 不拦的话拖一张牌上移会把镜头一起甩上去。
        // 这条判断放在组合根（唯一同时认识表现层和 PlayerData 的地方），
        // 输入层只管读 PlayerData.LookLocked 这个结果。
        // 【S31：战斗内不再锁视角】
        // 原先 LookLocked 含 modeLock ⇒ 一进战斗鼠标就转不动，打完才恢复。
        // 那是"用锁输入来保证看到敌人"的做法，代价是把玩家的视角自由拿走了。
        // 现在战场是锚在节点上的（见 SpawnEnemies 里的 RowCenter），玩家想看哪看哪；
        // 真正需要锁的只有"面板开着"和"正在拖牌"。
        _player.Data.LookLocked = uiOpen || (_board != null && _board.DraggingCard);
    }

    // ————————————————————————————————————————————————
    //  查看面板（牌组 / 抽牌堆 / 弃牌堆）
    // ————————————————————————————————————————————————

    private void OnDeckToggleRequested()
    {
        if (_deckView == null) return;

        if (_deckView.IsOpen)
        {
            _deckView.Close();
            return;
        }

        // 打开前先撤掉"正在挑目标" —— 否则那个状态会留在面板底下：
        // 面板挡住了 pointer 移动，敌人会一直亮着金色，直到下一次点空白。
        if (_board != null) _board.CancelSelection();
        _deckView.Open();
    }

    private void OnDeckCloseRequested()
    {
        if (_deckView != null && _deckView.IsOpen) _deckView.Close();
    }

    private void OnDestroy()
    {
        // 订阅了就要退订：宿主被销毁而输入还在（或反过来）时，回调会打到已死的对象上。
        if (_input != null)
        {
            _input.DeckToggleRequested -= OnDeckToggleRequested;
            _input.DeckCloseRequested -= OnDeckCloseRequested;
        }
    }

    // ————————————————————————————————————————————————
    //  原型占位物（真做场景时这些会被美术资源替换）
    // ————————————————————————————————————————————————

    /// <summary>
    /// 把"设计值"和"场景里那台 CharacterController"对一次。
    ///
    /// 【为什么需要它】横排节点能不能走过去，是靠 NodeRowMath.PlayerWidth 算的；
    /// 而那个数**不在场景里**，场景里的是 CharacterController.radius。两个数谁也不知道谁 ——
    /// S19 之前就正好差了一倍（设计 0.50 / 实际 1.00），于是"留了 1.38 米的缝"这句话
    /// 只对半个玩家成立。这种偏差不会报错、也不会崩，只会让所有几何结论悄悄失效。
    /// 所以放在 Start 里、每次开局都对一次，第一眼就能看见。
    ///
    /// 【为什么是告警不是改数】这里没有权力改设计值：改它要连节点表布局一起重算
    /// （间距、半径、× 的位置都是联动的）。宿主只负责喊"你不一致了"。
    /// </summary>
    private void CheckPlayerWidth()
    {
        if (_player == null || _player.Controller == null) return;

        float actual = _player.Controller.radius * 2f;
        if (Mathf.Abs(actual - NodeRowMath.PlayerWidth) <= 0.02f) return;

        Debug.LogWarning("[GameFlowHost] 玩家碰撞体宽 " + actual.ToString("0.00")
                         + " m ≠ 设计值 NodeRowMath.PlayerWidth " + NodeRowMath.PlayerWidth.ToString("0.00")
                         + " m —— 横排节点「缝够不够一个人走」是按设计值算的，"
                         + "现在的布局结论对不上实际体积。改一边就必须改另一边（节点表要重算）。", this);
    }

    /// <summary>
    /// 按本局生成的节点表实例化全部节点立牌（S21 起为 NodeMapGenerator.Build(seed)）。
    ///
    /// 这里不认识任何具体的节点 id —— 加一种节点/改一次内容抽取规则，
    /// 只需要动 NodeMapGenerator 或 PrototypeContent（两个都在内容层）。
    ///
    /// 【S16 起同时做一次布局体检】
    /// "任意两个节点间距 > 2 × 触发半径"是一条**破坏了不会报错**的规则，而它的后果
    /// （一个节点永久哑掉）只有玩家实际走过去才会发现。所以每次开局都算一遍并念出来 ——
    /// 改坐标的人第一眼就能看到，不用等 verify.sh，也不用等用户来报。
    /// </summary>
    /// <summary>
    /// 这一层的"地图原点"：位置 + 朝向（S82）。
    ///
    /// 第 1 层 = 场景里 Player 的出生位姿（那是场景事实，不抄进内容层）；
    /// 第 2 层 = 右侧大房间的入口（见 PrototypeContent.TryActEntry）。
    ///
    /// 【为什么朝向也要由层决定】节点的横向是沿 `origin.right` 铺的 ——
    /// 玩家转身 90° 会让左右两列**镜像**。地图不该因为玩家看了一眼别处就翻过来。
    /// </summary>
    private void TryResolveLayerOrigin(out Vector3 pos, out float yaw)
    {
        float ex, ez, eyaw;
        if (PrototypeContent.TryActEntry(Flow.Run.Act, out ex, out ez, out eyaw))
        {
            pos = new Vector3(ex, _spawnPos.y, ez);
            yaw = eyaw;
            return;
        }

        pos = _spawnPos;
        yaw = 0f;
    }

    private void SpawnNodes()
    {
        // 【S21：手写教学关 → 按种子生成】
        // 位置恒定、内容随机（见 NodeMapGenerator 文件头）。这里只负责"把表交给生成器"
        // 和"把结果记下来"：整排消耗与战场地都要读同一张表，所以存进 _mapNodes。
        NodeMapPlan plan = new NodeMapPlan();

        // 【S77：种子按层派生】第 n 层 = 本局种子 + (n−1) × 偏移。
        // 不加偏移的话两层会用同一个种子生成一模一样的地图（连哪个槽是敌人都相同）。
        int seed = Flow.Run.Seed + (Flow.Run.Act - 1) * PrototypeContent.ActSeedStride;

        // 【S79】第 2 层只有 6 排 —— 它要放进交叉口后面那条直道（十几米），
        // 装不下第 1 层的 9 排。排数和可绕配额都必须跟着层走。
        int rows = PrototypeContent.RowsForAct(Flow.Run.Act);
        int skippable = PrototypeContent.SkippableRowsForAct(Flow.Run.Act);

        _mapNodes = NodeMapGenerator.Build(seed, plan, rows, skippable, Flow.Run.Act);
        List<MapNodeSpec> nodes = _mapNodes;
        if (nodes == null) return;

        // S31：第 1 层放 2 个商店。位置沿用生成器算好的（借事件节点的位），只改 Kind。
        int shops = PrototypeContent.PlaceShopNodes(nodes, PrototypeContent.MaxShopsPerAct);

        // 【S77】生成器不认"层"，它只会把守门排写成第 1 层那个 boss。
        // 层数只活在 RunContext 里，两者的汇合点就是这里。
        string bossEncounter = PrototypeContent.BossEncounterForAct(Flow.Run.Act);
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].Kind == MapNodeKind.Boss) nodes[i].EncounterId = bossEncounter;
        }

        Debug.Log("[GameFlowHost] 第 " + Flow.Run.Act + " 层地图 " + plan + "；商店节点 " + shops
                  + " 个；守门人 " + bossEncounter);

        // 【S112】黑夜模式：把非守门排的 × 换成真实内容（敌人 / 事件 / 精英）。
        // 换完之后那一排是"三选一"：玩家仍然不能空手穿过去（同排消耗会带走另外两个），
        // 但不会再撞上一堵沉默的墙。生成器输出的结构（排数 / 间距 / 可绕配额）不变。
        if (_nightWanted)
        {
            int ne, nev, nel;
            NodeMapGenerator.FillBlockedAsContent(nodes, seed ^ 0x5F37, Flow.Run.Act, out ne, out nev, out nel);

            Debug.Log("[黑夜] 把 " + (ne + nev + nel) + " 个 × 换成了内容：敌人 " + ne
                      + " / 事件 " + nev + " / 精英 " + nel + "（守门排保留 ×）", this);
        }

        Debug.Log("[GameFlowHost] 本局地图 " + plan, this);

        // 【S20：把"整排消耗"这条规则接上】
        // 一个节点被消耗，同排剩下的两个也不该继续拦玩家 —— 那是关卡规则，
        // 所以记账在 RunContext.ResolveNode 里；"谁和谁同排"由内容层算（NodeRowMath.RowIdsOf）。
        // 这里只负责把两头接起来。**不接的后果**是 ResolveNode 退化成"只消耗自己"，
        // 也就是回到 S19 的行为 —— 不报错、只是那一排永远不会整排消失。
        Flow.Run.RowResolver = delegate (string id) { return NodeRowMath.RowIdsOf(nodes, id); };

        Vector3 originPos;
        float originYaw;
        TryResolveLayerOrigin(out originPos, out originYaw);

        _mapOrigin.position = originPos;
        _mapOrigin.rotation = Quaternion.Euler(0f, originYaw, 0f);

        Transform origin = _mapOrigin;
        int withOwnArt = 0;
        int blockedCount = 0;
        string overflow = "";

        // 每个节点该用多大触发半径 —— 横排比单排小（见 NodeRowMath）。
        // 必须由内容层给，不能在这里拍：NodeLayout.Check 用的是同一个函数的结果，
        // 两边不一致的后果是"校验过了、游戏里还是同帧踩两个"。
        float[] radiusOf = NodeRowMath.RadiusPerNode(nodes);

        // 【C 层】守门排 = 有 boss 的那一排。留作诊断用（哪些 × 属于"必须堵"的结构）。
        _guardRowZ = float.NaN;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].Kind == MapNodeKind.Boss)
            {
                _guardRowZ = nodes[i].OffsetZ;
                break;
            }
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            float width;
            bool ownArt = SpawnNode(nodes[i], origin, radiusOf[i], out width);
            if (nodes[i].Kind == MapNodeKind.Blocked) blockedCount++;
            if (ownArt)
            {
                withOwnArt++;

                // 【实测而不是靠算】宽度是"这张贴图的比例 × 立牌高度"，换一张更宽的图就会变。
                // 断言（场景 Q）钉的是**宽度预算**这条设计约束，抓不住"某张图超预算"，
                // 所以这里按真实解析出来的图再量一次 —— 越界当场告警，别等玩家在走廊里撞见。
                if (!NodeBillboardMath.FitsCorridor(corridorHalfWidth, nodes[i].OffsetX, width))
                {
                    overflow += "\n    · " + nodes[i].Id + "  宽 " + width.ToString("0.000")
                                + " m，偏移 " + nodes[i].OffsetX.ToString("0.00")
                                + " m ⇒ 超出墙面 " + NodeBillboardMath.CorridorOverflow(
                                    corridorHalfWidth, nodes[i].OffsetX, width).ToString("0.000") + " m";
                }
            }
        }

        Debug.Log("[GameFlowHost] 已布置 " + nodes.Count + " 个地图节点立牌"
                  + "（专属立绘 " + withOwnArt + " / 兜底剪影 " + (nodes.Count - withOwnArt)
                  + " / 其中禁行 " + blockedCount + "）。\n"
                  + NodeLayout.Report(nodes), this);

        // 起点后方封口（S112）：不许一直往回走。
        SpawnBackstop(origin);

        if (overflow.Length > 0)
        {
            Debug.LogWarning("[GameFlowHost] ⚠ 有节点立牌会插进墙里（走廊净半宽 "
                             + corridorHalfWidth.ToString("0.00") + " m）：" + overflow
                             + "\n    处理办法（按优先级）：① 把该节点往走廊中线挪（改 NodeMapGenerator.SlotX）；"
                             + "② 调小 nodeArtHeight；③ 换一张更窄的立绘。", this);
        }
    }

    /// <summary>
    /// 摆一个节点立牌。返回它有没有用上专属立绘（给日志统计）；
    /// <paramref name="width"/> 输出立牌的实际世界宽度（米），供调用方做插墙体检。
    ///
    /// 【S16：方块 → 立牌】旧版是 CreatePrimitive(Cube)，那带来一个真 bug ——
    /// **方块自带 BoxCollider**，于是它在走廊里是一堵能撞的墙，玩家得绕着走。
    /// 而节点的语义是"走到附近就触发"，本来就不该挡路。立牌不带任何碰撞体。
    ///
    /// 【★ 2026-10-17 唯一的例外：禁行节点（×）必须挡路】
    /// 用户的要求是"× 表示无法通过，且**也确实无法**从此处通过"。
    /// 所以这一种节点被刻意做成"能撞的" —— 而且不用 BoxCollider，用 **CapsuleCollider**：
    /// 立牌每帧都会绕 Y 轴转向相机（NodeView.FaceCamera），而胶囊绕 Y 轴旋转
    /// **在 XZ 平面上的投影不变**。换成 Box 的话，玩家绕到侧面时那堵"墙"会跟着转，
    /// 从 1.05 m 宽变成 0.30 m 宽 —— 同一块挡板，能不能过去取决于你站在哪儿。
    /// 这是"看不见的墙会随视角变形"那类最难查的 bug，用胶囊从根上避掉。
    ///
    /// 【贴地偏移为什么是 0】立牌的 pivot 在底边，position.y 直接就是脚底。
    /// 方块版要传 scale.y * 0.5f（原点在心里），换形状就得跟着换这一行。
    /// </summary>
    /// <summary>
    /// 起点后方 2.2 米的封口（S112）。
    ///
    /// 【为什么需要】走廊没有后墙时，玩家可以一直往回走 —— 退出关卡、走到没有地面的地方，
    /// 或者只是无意义地后退几十米。用户的要求是"至少不能一直后退，要有个度"。
    ///
    /// 【为什么立一块碑而不是放隐形墙】隐形墙撞上去没有任何反馈，玩家会以为撞进了 bug；
    /// 一块碑既看得见、撞上去又会抖（复用 × 的那套反馈），读起来就是"来路被封住了"。
    /// 它用的是**未知碑**的外观：夜里和别的碑一样，白天也一样 —— 它本来就没有"真实图标"。
    /// </summary>
    private void SpawnBackstop(Transform origin)
    {
        const float distance = 2.2f;

        // 【★ 必须是"一排三块"，不是一块】
        // 挡板宽度 = 立牌宽（≈1.05 m），而走廊有 3.2 m —— 只立中间一块的话，
        // 两侧各留 1 m 的空隙，玩家（宽 0.56 m）侧身就能绕过去（用户实测报的就是这个）。
        // 三块按地图节点的槽位（−1.30 / 0 / +1.30）拼起来，缝隙只剩 0.25 m < 玩家宽度，才真的封死。
        // 尺寸和间距都直接复用 NodeMapGenerator.SlotX，避免"封口和地图节点对不齐"。
        GameObject group = new GameObject("[Backstop]");
        group.transform.SetParent(origin, false);
        group.transform.localPosition = new Vector3(0f, 0f, -distance);

        float height = NodeHeightFor(MapNodeKind.Event);
        float width = EnemyBillboardMath.WidthForHeight(EnemyArtLibrary.AspectOf(NodeArt.Unknown), height);

        for (int i = 0; i < NodeMapGenerator.SlotX.Length; i++)
        {
            GameObject go = new GameObject("[Backstop] " + i);
            go.transform.SetParent(group.transform, false);

            // 先摆位置再 Initialize：NodeView 会把当前 y 记成"脚底"，之后改 y 会被它每帧拉回来。
            go.transform.localPosition = new Vector3(NodeMapGenerator.SlotX[i], 0f, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, NodeBillboardMath.FixedFacingYaw, 0f);

            NodeView view = go.AddComponent<NodeView>();
            view.Initialize(NodeArt.Unknown, height, Color.white, NodeBillboardMath.FixedFacingYaw);

            NodeBlocker.Attach(go, width);
        }

        Debug.Log("[GameFlowHost] 起点后方 " + distance + " m 立了 " + NodeMapGenerator.SlotX.Length
                  + " 块封口碑（每块宽 " + width.ToString("0.00") + " m，缝隙 "
                  + (NodeMapGenerator.SlotX[1] - NodeMapGenerator.SlotX[0] - width).ToString("0.00")
                  + " m < 玩家宽）—— 不能一直往回走，也绕不到侧面。", this);
    }

    private bool SpawnNode(MapNodeSpec spec, Transform origin, float triggerRadius, out float width)
    {
        width = 0f;
        if (spec == null) return false;

        Vector3 desired = origin.position + origin.right * spec.OffsetX + origin.forward * spec.OffsetZ;

        // 外观预制体：Nodes/<kind> 优先（节点种类可各有一套），再退回通用 NodeMarker，
        // 都没有就代码自建。数值仍在 Resources/MarkerStyle.asset。
        GameObject nodePrefab = Resources.Load<GameObject>("Nodes/" + spec.Kind) ??
                                Resources.Load<GameObject>("Nodes/NodeMarker");
        GameObject node = nodePrefab != null ? Instantiate(nodePrefab) : new GameObject("[Node] " + spec.Id);
        node.name = "[Node] " + spec.Id;
        node.transform.position = SnapToGround(desired, 0f);

        // 【S19：走惰性属性，不再直接读字段】
        // 直读字段的风险是"谁先调谁踩雷"：SpawnNodes 曾经跑在 _nodeArt 赋值之前，
        // 于是这里拿到 null、每个节点渲染成整片纯色，而且一句错误都不报。
        // 惰性属性把这条路彻底堵死 —— 第一次用的时候自己建。
        NodeArtLibrary lib = NodeArt;
        string artKey = NodeArtLibrary.KeyFor(spec.Kind, spec.EventDefId);
        Sprite art = lib.Resolve(artKey);
        bool usingFallback = lib.IsFallback(art);
        if (usingFallback) ReportMissingNodeArt(artKey);

        // 配色只剩一个用途（同敌人）：走兜底剪影时才按种类染 ——
        // 有专属立绘的节点不染色，图自己说明了自己是什么。
        Color tint = usingFallback ? NodeArtLibrary.ColorForKind(spec.Kind) : Color.white;

        NodeView view = node.GetComponent<NodeView>();
        if (view == null) view = node.AddComponent<NodeView>();
        else view.MarkFromPrefab();
        // 固定朝向，不跟相机转（S23）。理由与代价见 NodeBillboardMath.FixedFacingYaw。
        // 身高按种类给（S61）：精英 1.08、boss 1.18 —— 走廊里一眼看出"这块比别的重"。
        // 宽度随之变大，所以仍然要过 FitsCorridor（下面那段运行期告警会接住）。
        view.Initialize(art, NodeHeightFor(spec.Kind), tint, NodeBillboardMath.FixedFacingYaw);

        // C 层：先挂上"未知碑"，具体显示哪张由 ApplyNightToNodes 按距离决定。
        // 缺图时 Unknown 返回 null —— 那时 SetUnknownArt(null) 等于不遮蔽，节点照常显示真实图标。
        view.SetUnknownArt(NodeArt.Unknown);

        // 记账。**禁行节点也要记** —— 它没有触发器，谁来告诉它"这一排用完了"？
        // 答案就是这张表：清扫扫的是"已消耗集合"，× 一旦被同排连带标记，
        // 它的立牌和挡板就在这里被收走（见 SweepResolvedNodes）。
        MapNodeEntry entry = new MapNodeEntry();
        entry.Id = spec.Id;
        entry.View = view;
        entry.Kind = spec.Kind;

        // 黑夜里的例外：火堆与 boss。判定放在这里（而不是 Update 里查 id 字符串）——
        // 它是"这个节点是什么"的一部分，摆的时候就知道，没必要每帧再猜一次。
        bool isRest = spec.EventDefId == NodeArtLibrary.RestSiteEventId;
        entry.NightExempt = isRest || spec.Kind == MapNodeKind.Boss;

        _nodes.Add(entry);

        // 火堆的长明光：它要在漆黑走廊里被一眼找到（用户要求"只能看到火堆和 boss"）。
        // 别的事件节点不给光 —— 问号藏在黑暗里才有"走过去看看"的价值。
        //
        // range 给到 10 m 而不是贴着立牌的 3~4 m：光的用处是**照亮它周围那一段墙**，
        // 于是从 17 m 外看过去是一小片暖色，而不是"一个没被压暗的图标"。
        // 走廊是直的、没有隔壁房间，所以不担心穿墙误照。
        if (isRest)
        {
            view.SetGlow(new Color(1f, 0.72f, 0.38f), 8f, 6.5f);

            // 【建出来就要按当前夜色定亮度】SetGlow 会先点亮到设计值 6.5，
            // 而白天这条路根本不该有光。等 NightModeDirector 下一次 Apply 才灭就晚了 ——
            // 摆节点的这一帧走廊已经被照出一圈暖色（这就是用户看到的问题）。
            float night = _night != null ? _night.Darkness : (_nightWanted ? 1f : 0f);
            view.ApplyGlowNight(night);
        }

        width = EnemyBillboardMath.WidthForHeight(EnemyArtLibrary.AspectOf(art), NodeHeightFor(spec.Kind));

        // ——— 禁行节点：不装触发器，改装一块挡板 ———
        if (spec.Kind == MapNodeKind.Blocked)
        {
            view.SetBobbing(false);       // 一堵墙不该像在呼吸 —— 那是"可交互"的信号
            entry.Blocker = BuildBlocker(node.transform, width);
            return !usingFallback;
        }

        // 【为什么不给它 View】立牌的淡出由 SweepResolvedNodes 统一播 ——
        // 同排三个必须同一帧一起走，各自播就会散成三拍。见 MapNodeTrigger.Retire。
        MapNodeTrigger trigger = node.AddComponent<MapNodeTrigger>();

        // 黑夜契约（S113）：每踏进一个节点结算一次代价 —— 火堆是回复，其余是失血。
        // 挂在触发器上而不是轮询节点位置：Fire() 是唯一的"进去了"时机，
        // 演出后补发也只走它一次。
        trigger.Entered = OnNodeEntered;

        // 【★ S82 踩过的坑：origin 有两个身份，不能混用】
        // origin 只该用来**算坐标**（position/right/forward）。而触发器的 Target 是
        // "拿谁的位置和节点比距离"——那是**玩家**。S82 把 origin 从玩家改成地图原点之后，
        // 这里跟着传了 origin，于是判定变成"节点到原点的距离"，永远大于半径：
        // 节点立在走廊里、玩家从它身上走过去，一点反应都没有（用户实测报的就是这个）。
        Transform triggerTarget = _player != null ? _player.transform : origin;

        if (spec.Kind == MapNodeKind.Shop)
        {
            trigger.ConfigureShop(Flow, triggerTarget, spec.Id, triggerRadius);
        }
        else if (spec.Kind == MapNodeKind.Event)
        {
            trigger.ConfigureEvent(Flow, triggerTarget, spec.Id, spec.EventDefId, triggerRadius);
        }
        else if (MapNodeSpec.IsCombat(spec.Kind))
        {
            // 普通敌人 / 精英 / boss 走同一条（S61）：进战斗的行为完全一样，
            // 区别只在种类（决定立牌、体型、日志）与掉落件数。
            trigger.ConfigureCombat(Flow, triggerTarget, spec.Id, spec.EncounterId, triggerRadius,
                                    spec.RewardRelicCount, spec.Kind);
        }
        else
        {
            // 【★ 兜底必须报错，不能"默认当成敌人"】
            // 2026-10-22：加了 MapNodeKind.Shop 之后，这里的 else 把它配成了敌人 ——
            // 玩家踩商店直接进战斗，而且**不报任何错**。枚举加了值，
            // 每一处按枚举分叉的地方都得跟；靠"默认分支"接住的写法迟早会静默出错。
            Debug.LogError("[GameFlowHost] 未处理的节点类型 " + spec.Kind + "（节点 " + spec.Id
                           + "）—— 这个节点将不会有任何作用");
        }

        return !usingFallback;
    }

    /// <summary>
    /// 某个节点种类没有专属立绘时报一次（同一 key 只报一次）。
    ///
    /// 【为什么必须是 Warning 而不是 Log】缺图的表现不是"看不见"，而是"看起来还挺正常"——
    /// 一枚按种类染色的地图钉。这种"错得很像对的"状态最该吵。
    /// </summary>
    private void ReportMissingNodeArt(string key)
    {
        if (string.IsNullOrEmpty(key) || !_missingNodeArt.Add(key)) return;

        Debug.LogWarning("[NodeArt] 节点种类「" + key + "」没有专属立绘，正在用兜底地图钉（按种类染色）。"
                         + "放一张 Assets/Resources/Nodes/" + key + ".png 即可"
                         + "（512×512、透明背景；工具见 Tools/node-art/finish_node_icon.py）。", this);
    }

    /// <summary>
    /// 立牌高度按节点种类给（S61）。**这是"走进去之前就能看出轻重"的唯一手段** ——
    /// 颜色和图案在走廊尽头只有几十个像素高，尺寸差是唯一还看得见的信号。
    ///
    /// 【为什么只加 8% / 18%】节点立在走廊两侧，宽度 = 高度 × 图片宽高比，
    /// 而宽度直接受墙面约束（FitsCorridor）。1.18 倍时 boss 立牌宽约 1.24 m，
    /// 在 x=0 的位置仍有余量；再大就会开始插墙，得不偿失。
    /// </summary>
    private float NodeHeightFor(MapNodeKind kind)
    {
        if (kind == MapNodeKind.Boss) return nodeArtHeight * 1.18f;
        if (kind == MapNodeKind.Elite) return nodeArtHeight * 1.08f;
        return nodeArtHeight;
    }

    /// <summary>
    /// 给禁行节点装一块**真的挡路**的挡板（实现见 NodeBlocker —— 探针也要调它，
    /// 所以不能把尺寸埋在这里，否则"测的"和"跑的"就不是同一块板）。
    ///
    /// 返回那块胶囊，交给调用方记在 MapNodeEntry 里 —— 整排消耗时要当场把它关掉。
    /// </summary>
    private CapsuleCollider BuildBlocker(Transform node, float width)
    {
        CapsuleCollider capsule = NodeBlocker.Attach(node.gameObject, width);

        Debug.Log("[GameFlowHost] 禁行节点 " + node.name + " 已装挡板：宽 "
                  + width.ToString("0.000") + " m（= 立牌宽），高 "
                  + NodeBlocker.Height.ToString("0.00") + " m。", this);

        return capsule;
    }

    /// <summary>
    /// 给**每一个**敌人立一块 2D 立牌（S10 起支持多敌，S14 起从方块改成立牌）。
    ///
    /// 【为什么必须按逻辑层的敌人列表来生成】
    /// 场上站着几个敌人，事实来源只有一处：`CombatState.Enemies`（遭遇里的 id 序列解析出来的）。
    /// 表现层自己数一遍、或者写死一个，都会和"实际上有几个能打"对不上 —— 那就成了
    /// "看到两个敌人、只能打到一个"。
    ///
    /// 【为什么贴地时不再加"半个高度"】
    /// 立牌的网格原点就在底边（见 EnemyView.SignQuad），position.y 直接就是脚底。
    /// 旧的方块版要传 scale.y * 0.5f，是因为方块的原点在心里 —— 换形状就得跟着换这一行。
    ///
    /// 【配色只剩一个用途】有专属立绘的敌人**不染色**（立绘自己说明了自己是什么）；
    /// 只有走兜底剪影时才按种类色号染 —— 于是"同种同色、异种异色"（EnemyPaletteMath）
    /// 在还没有美术资源时依然成立，不至于站出两片分不清的阴影。
    ///
    /// 【横向铺开 + 镜头看中点】多敌时把它们左右摊开，并让相机看向它们的**中点**；
    /// 只盯第一个的话，第二只会贴在屏幕边上甚至出去。
    ///
    /// 【id 用 CombatantState.Id】出牌时 targetId 传的就是它，敌方行动、死亡事件也都靠它对齐。
    /// </summary>
    /// <summary>
    /// 找这个敌人该用的外观预制体：专属 → 通用 → null（代码自建）。
    ///
    /// 【为什么"专属优先"】这就是复用的用法：想要"每种敌人长得不一样"时，
    /// 不需要改任何代码 —— 复制通用预制体做一个 Variant、换掉材质，命名成 `Enemies/slime.prefab` 即可。
    /// 找不到专属的就退回通用，所以加一种敌人不必先做美术。
    /// </summary>
    private static GameObject LoadEnemyPrefab(string speciesId)
    {
        if (!string.IsNullOrEmpty(speciesId))
        {
            GameObject bySpecies = Resources.Load<GameObject>("Enemies/" + speciesId);
            if (bySpecies != null) return bySpecies;
        }
        return Resources.Load<GameObject>("Enemies/EnemyBillboard");
    }

    /// <summary>上一次生成立牌时对应的节点 id。用来挡住"同一场生成两遍"。</summary>
    private string _lastSpawnNodeId;

    private void SpawnEnemyVisuals()
    {
        // 【★ 防重复生成 —— 2026-10-27 实测】
        // 日志里同一帧出现两条完全相同的「敌人生成 2 个：bloater#1, crawler#2」。
        // 两次生成会各自建一套立牌，而 `_enemies` 只记得后一批 —— 前一批成了孤儿：
        // 战斗结束只销毁记录在案的那批，于是"已经回到探索，怪物还站在场上"。
        string nodeId = Flow.Combat != null ? Flow.Combat.PendingNodeId : null;
        if (!string.IsNullOrEmpty(nodeId) && nodeId == _lastSpawnNodeId && _enemies.Count > 0)
        {
            Debug.Log("[GameFlowHost] 同一节点重复请求生成立牌，已忽略（节点 " + nodeId + "）");
            return;
        }
        _lastSpawnNodeId = nodeId;

        // 上一场的残留先清掉（正常情况下 Update 已经清过了，这里是兜底）
        ClearEnemyVisuals();
        if (_player == null) return;

        CombatManager manager = Flow.Combat.Manager;
        if (manager == null || manager.State == null) return;

        List<CombatantState> enemies = manager.State.LivingEnemies();
        Transform t = _player.transform;

        // ——— 立牌宽度先算出来：选位要回答"这块地塞不塞得下这一排" ———
        //
        // 【为什么从下面的建循环里提前搬上来】原先 widest 是"边建边算"，
        // 而选位发生在建之前 —— 没有宽度就不知道这排要多宽的净空，只能盲放在
        // "玩家前方 3 米"。实测 node_r8l 那场正是因此把两只敌人放进了墙里：
        //   需要半宽 1.535 m，射线实测两侧墙在 −0.059 / +0.073 m（墙厚 0.13）。
        Sprite[] arts = new Sprite[enemies.Count];
        float widest = 0f;        // 本场最宽的立牌（选位与插墙体检都要用）
        string sizes = "";

        for (int i = 0; i < enemies.Count; i++)
        {
            arts[i] = _enemyArt != null ? _enemyArt.Resolve(enemies[i].SpecId) : null;

            float w = EnemyBillboardMath.WidthForHeight(EnemyArtLibrary.AspectOf(arts[i]), enemyHeight);
            if (w > widest) widest = w;

            sizes += (i > 0 ? "、" : "") + enemies[i].SpecId
                     + " " + w.ToString("0.00")
                     + "×" + enemyHeight.ToString("0.00");
        }

        // ——— 排面：战场地 or 走廊兜底（S17）———
        //
        // 【为什么两种摆法用不同的坐标基准】
        //   走廊兜底 = "玩家前方 N 米"，跟着玩家走。走廊是匀质的，站哪儿都一样。
        //   战场地   = **绝对坐标**。紧邻交叉口那块宽地面只有在特定位置上才成立，
        //              用相对坐标的话玩家早停半米、敌人就退到墙外去了。
        bool useArena = _arena != null && _arena.IsValid;

        Vector3 lineCenter;      // 排面中点（y 只是占位，落地高度下面统一算）
        Vector3 lateral;         // 排面铺开的方向（水平；槽位沿它排）
        float spread;            // 相邻两个敌人的中心距
        float floorHalf;         // 这块地上的可用半宽（用来做插墙体检）
        string staging;

        if (useArena)
        {
            lineCenter = new Vector3(_spawnPos.x + _arena.EnemyLineOffsetX, t.position.y,
                                     _spawnPos.z + _arena.EnemyLineOffsetZ);
            lateral = Vector3.right;   // 战场地沿世界 X 铺开（S17：那块地是沿 X 铺的）
            spread = _arena.EnemySpacing;
            floorHalf = _arena.FloorHalfWidth;
            staging = "场地「" + _arena.DisplayName + "」排面 (" + lineCenter.x.ToString("0.0")
                      + ", " + lineCenter.z.ToString("0.0") + ")，可用半宽 "
                      + floorHalf.ToString("0.00") + " m";
        }
        else
        {
            spread = enemySpacing;
            floorHalf = corridorHalfWidth;

            // 节点位置：玩家是**走进**这个节点才开战的。
            // 取不到（立牌已销毁 / id 对不上）时退回玩家脚下 —— 至少不会抛。
            Vector3 nodePos;
            if (!TryNodePosition(Flow.Combat.PendingNodeId, out nodePos)) nodePos = t.position;

            // ——— S32：排面**完全锚到节点** ———
            //
            // 【为什么还要再定一次】上一版是"玩家 + 前方 3 m"，于是两样东西都跟着玩家跑：
            //   ① 位置：同节点两次进战斗，落点不同
            //   ② 高度：槽位 y 取了 `t.position.y`（玩家身高 0.58）⇒ **整排悬空 0.58 m**
            // 日志里"焦点 (0,0,7.40) 而槽位 z=10.03"就是这一串的余波：两者算自不同基准。
            //
            // 现在：位置 = 节点位置 + 排面朝向 × 固定偏移；高度 = 节点高度（地面）。
            // 玩家只剩"被转过去看"这一个职责 —— 朝向本来就该由相机适配。
            // 前推距离可调（MarkerStyle.rowForwardOffset）：改这一个数就能整体调远近。
            float RowForwardOffset = MarkerStyle.Current != null
                ? MarkerStyle.Current.rowForwardOffset
                : 2.2f;

            // 【★ 不再测量、不再推导 —— 直接按"排"算】
            // 这一版之前的做法（量净空选轴、按 hint 定轴、按交叉方向推）每一版都能在某个
            // 边角情况下判错，而错法都是"横向挪出去 2 米"：本次日志就是槽位 x=0.90、
            // 节点 x=-1.30 —— 整排被推到了右侧。
            //
            // 用户给的定义最稳：**一排节点的中点 + 沿走廊前推固定距离**。
            // 这条关卡是直走廊（沿 Z 走、宽 4 米），所以：
            //   · 排的方向 = X（一排的三个节点沿 X 并排）
            //   · 走廊轴向 = Z（排的垂直方向）
            // 完全不依赖玩家站在哪、看哪。
            Vector3 rowCenter = RowCenter(nodePos, 1.2f);          // 同排节点的水平中点

            // 【S74：方向不再问"玩家站在哪"】这条走廊只能往 +Z 走，排面永远摆在节点前方。
            //
            // 原来的写法是 `nodePos.z >= 玩家.z ? +1 : -1`。正常走进节点时这个判断是对的
            // （玩家一定在节点后方），但**读档恢复战斗**时它完全不可信：
            // 存档里的位置来自"上一次存档点"，可能离这个节点还有十几米、也可能已经越过它。
            // 于是敌人被摆到十几米外（或者干脆摆到身后），而这时战斗已经开始、
            // 移动被锁死 —— 玩家只能隔着走廊看着两只怪。
            const float forwardSign = 1f;
            lineCenter = new Vector3(rowCenter.x, nodePos.y, nodePos.z)
                         + new Vector3(0f, 0f, forwardSign * RowForwardOffset);

            // 排面沿 X 展开（垂直于走廊），交给下游槽位公式
            lateral = new Vector3(1f, 0f, 0f);

            // 【S101：这里原来调 PickCorridorLine 扫 8 个方向找落点，已删除】
            // 它的两个 out（中心 / 横轴）在 S32 之后就被上面这几行**完全覆盖**，
            // 只剩一句诊断串还在用 —— 也就是说它每次开战都白跑一趟射线扫描，
            // 结果从不影响摆位。留着比删掉更危险：后来人会以为"排面位置是它算的"。
            // 现在这句描述直接读**真正生效的那三个量**，不会和摆位脱节。
            staging = "走廊排面（锚到节点）：同排中点 (" + rowCenter.x.ToString("0.0")
                      + ", " + rowCenter.z.ToString("0.0") + ") 沿 +Z 前推 "
                      + RowForwardOffset.ToString("0.00") + " m ⇒ 排面中心 ("
                      + lineCenter.x.ToString("0.0") + ", " + lineCenter.z.ToString("0.0") + ")";

            // 排面定在节点上之后，把视线转过去 —— 由视角适配战场，不是反过来。
            FacePlayerToward(lineCenter);
        }

        // ——— 槽位（水平）与落地平面（竖直）：S28 拆成两步 ———
        //
        // 【为什么要拆】原先每个敌人各自 SnapToGround —— 谁脚下是什么就站什么高度。
        // 但排面是**一条线**，落地面也必须是**一个平面**：
        // 各自贴地会得到一排参差不齐的立牌（名牌跟着各自高度走、镜头还要迁就一条斜线），
        // 遇到台阶/箱子时最外侧那只可能比旁边高出半米 —— 就是"高低差"的来源。
        // 现在：先算 count 个槽位的水平位置 → 逐槽**只采高度** → 取中位数为本场唯一平面。
        Vector3[] slots = new Vector3[enemies.Count];
        float[] supports = new float[enemies.Count];
        int missedGround = 0;

        for (int i = 0; i < enemies.Count; i++)
        {
            float offsetX = (i - (enemies.Count - 1) * 0.5f) * spread;

            // 【两种摆法必须共用这一条槽位公式】它们该差的只有"中点从哪来、往哪个方向铺"。
            // S17 出过"战场地沿 t.right 铺、玩家转身后排面插进墙里"，就是因为两条路径各写了一份。
            // 【y 用 lineCenter.y（节点地面），不要用 t.position.y（玩家身高 0.58）】
            // 后者让整排悬空 —— 日志里槽位 y 一直等于玩家 y 就是这个原因。
            slots[i] = new Vector3(lineCenter.x, lineCenter.y, lineCenter.z) + lateral * offsetX;

            if (!TrySupportHeight(slots[i], out supports[i])) missedGround++;
        }

        // ——— 诊断 + 兜底：敌人不能贴脸（2026-10-25）———
        //
        // 【为什么要有这段】用户截图里敌人几乎站在脸上，而"位置固定"这条已经改过两轮 ——
        // 光靠看截图推不出来是轴选错了、还是槽位算错了。所以这里做两件事：
        //   ① 打一行几何数据（玩家 / 节点 / 轴 / 排面中心 / 横轴 / 最近距离），
        //      出问题时把这一行贴出来就能定位；
        //   ② 兜底：最近的那只离玩家不足 2 m 就把整排往前推 ——
        //      宁可偏离一点理想位置，也不能让敌人堵在镜头前。
        const float MinEnemyDistance = 2.0f;

        for (int pass = 0; pass < 2; pass++)
        {
            float nearest = float.MaxValue;
            for (int i = 0; i < enemies.Count; i++)
            {
                Vector3 d = slots[i] - t.position;
                d.y = 0f;
                if (d.magnitude < nearest) nearest = d.magnitude;
            }

            if (pass == 0)
            {
                Vector3 dbgNode;
                if (!TryNodePosition(Flow.Combat.PendingNodeId, out dbgNode)) dbgNode = Vector3.zero;

                Debug.Log("[Formation] 玩家 " + t.position.ToString("F2")
                          + "　节点 " + dbgNode.ToString("F2")
                          + "　排面中心 " + lineCenter.ToString("F2")
                          + "　横轴 " + lateral.ToString("F2")
                          + "　最近槽位 " + nearest.ToString("F2") + " m"
                          + "（" + enemies.Count + " 只，间距 " + spread.ToString("F2") + "）");

                // 每个槽位的位置：出问题时能直接看出整排铺到哪儿去了
                string slotDump = "";
                for (int i = 0; i < slots.Length; i++) slotDump += " " + slots[i].ToString("F2");
                Debug.Log("[Formation] 槽位" + slotDump);
            }

            if (nearest >= MinEnemyDistance) break;

            // 沿"排面朝向"往外推。朝向 = 横轴叉向上（和 lateral 的定义互逆）。
            Vector3 dir = Vector3.Cross(lateral, Vector3.up).normalized;
            lineCenter += dir * (MinEnemyDistance - nearest + 0.2f);

            Debug.LogWarning("[Formation] 最近槽位只有 " + nearest.ToString("F2")
                             + " m（< " + MinEnemyDistance + "）—— 整排已沿 " + dir.ToString("F2")
                             + " 前推，新中心 " + lineCenter.ToString("F2"), this);

            for (int i = 0; i < enemies.Count; i++)
            {
                float offsetX = (i - (enemies.Count - 1) * 0.5f) * spread;
                // 【y 用 lineCenter.y（节点地面），不要用 t.position.y（玩家身高 0.58）】
            // 后者让整排悬空 —— 日志里槽位 y 一直等于玩家 y 就是这个原因。
            slots[i] = new Vector3(lineCenter.x, lineCenter.y, lineCenter.z) + lateral * offsetX;
                float h;
                if (TrySupportHeight(slots[i], out h)) supports[i] = h;
            }
        }

        float maxDeviation;
        float formationY = ArenaMath.FormationPlane(supports, out maxDeviation);

        // 记住这条排面往哪个方向铺 —— 焦点重算要用它投影（见 _formationLateral 的说明）。
        _formationLateral = lateral;

        // 种类 id 列表：配色按**种类**给（同种同色），所以要先把种类列出来
        List<string> speciesIds = new List<string>();
        for (int i = 0; i < enemies.Count; i++) speciesIds.Add(enemies[i].SpecId);

        int withOwnArt = 0;

        // 立牌的朝向相机由这里显式交给每个敌人 —— 不靠 Camera.main 那条"相机必须带 MainCamera 标签"
        // 的隐形前提（见 EnemyView.SetCamera）。
        Camera enemyCamera = _camera != null ? _camera.GetComponentInChildren<Camera>() : null;
        if (enemyCamera == null) enemyCamera = Camera.main;

        // ——— 排面父物体（S30）：把这一排收成**一个整体** ———
        //
        // 【为什么值得多这么一个空物体】
        //   · 层级里读起来是"一条排面"，而不是"两个恰好站在一起的敌人"；
        //   · 要整体挪 / 转 / 缩放时，动一个 Transform，不是 N 个；
        //   · 相机焦点挂在它下面 ⇒ "焦点 = 这条排面的中心"在**结构上**成立，
        //     而不是"某个空物体的坐标恰好等于算出来的中点"（后者一改就漂，还不报错）。
        if (_enemyRoot == null) _enemyRoot = new GameObject("[Combat] 敌人排面").transform;
        _enemyRoot.SetParent(null, false);
        _enemyRoot.position = new Vector3(lineCenter.x, formationY, lineCenter.z);
        _enemyRoot.rotation = Quaternion.identity;

        for (int i = 0; i < enemies.Count; i++)
        {
            // 外观预制体的查找顺序（决定"复用"怎么用）：
            //   ① Enemies/<specId>      —— 这一种敌人的专属外观（做法：复制通用预制体做 Variant）
            //   ② Enemies/EnemyBillboard —— 所有敌人共用的通用外观
            //   ③ 都没有                    —— 代码自建（保证永远能跑）
            // 数值不在这里，在 Resources/MarkerStyle.asset。
            GameObject enemyPrefab = LoadEnemyPrefab(enemies[i].SpecId);
            GameObject go = enemyPrefab != null
                ? Instantiate(enemyPrefab)
                : new GameObject("[Combat] 敌人 " + enemies[i].Id);

            go.name = "[Combat] 敌人 " + enemies[i].Id;

            // 立牌 pivot 在底边 ⇒ 直接坐在平面高度上就是"脚踩地"，不需要再加半高
            go.transform.position = new Vector3(slots[i].x, formationY, slots[i].z);
            go.transform.SetParent(_enemyRoot, true);   // true = 保持世界位置不变

            Sprite art = arts[i];
            bool usingFallback = _enemyArt == null || _enemyArt.IsFallback(art);
            if (!usingFallback) withOwnArt++;

            // 【配色按**种类**给，不按序号（S13 修）】颜色只说"这是哪种敌人"，
            // 所以同种多敌必须长得一样。规则本身在 EnemyPaletteMath（纯函数，被无头断言钉着）。
            Color color = usingFallback
                ? EnemyPalette(EnemyPaletteMath.ColorSlot(speciesIds, i))
                : Color.white;

            EnemyView view = go.GetComponent<EnemyView>();
            if (view == null) view = go.AddComponent<EnemyView>();
            else view.MarkFromPrefab();          // 让 EnemyView 知道"该有插槽"
            view.CombatantId = enemies[i].Id;
            view.SetCamera(enemyCamera);
            view.Initialize(art, enemyHeight, color);

            // S27：世界空间血条交给屏幕空间名牌了（EnemyPlateView 里有完整理由）。
            // 两条同时存在 = 同一件事画两遍，而且世界条会随距离缩小。
            view.SetWorldBarVisible(false);

            _enemies.Add(view);
        }

        // ——— 焦点：排面中心 + 立牌半高（S28 改为"算出来"，不再对各敌人求平均）———
        //
        // 【为什么不用 view.FocusPoint 求平均】那等于"用每只敌人的站立中心求平均"。
        // 落地面统一之后两者数值相同，但**口径**不同：
        //   · 平均  → 依赖"每只都生成成功、每只高度都一样"；一只没生成、或者高度被
        //            地形拉开，焦点就偏了，而且偏了不报错；
        //   · 排面中心 → 只依赖排面本身，与敌人数量无关（只有 1 只时也正好在中心上）。
        // 而"排面中心"正是相机该对准的地方：这就是"视角统一向敌人所在位置偏移"的实现口径。
        //
        // 【为什么焦点 y 是 平面 + 半高，而不是 transform.position】立牌 pivot 在底边，
        // 而且此刻刚被 Initialize 压到"还没冒出来"的出场起点（地面下 0.95 米）。
        // 拿它当焦点会让镜头一进战斗就往地上扎（S14 实测约多下压 24°），
        // 而且焦点只算这一次、敌人升起来也不会更新，于是会一直低着。
        Vector3 focus = new Vector3(lineCenter.x, formationY + enemyHeight * 0.5f, lineCenter.z);

        // 敌人焦点（一个空物体）供相机使用：指向**排面中心**。
        // 单独用一个空物体而不是"拿第一个敌人的 transform"，是因为相机只会盯着一个点 ——
        // 多敌时那个点不属于任何一只敌人。
        if (_enemyFocus == null) _enemyFocus = new GameObject("[Combat] 敌人焦点").transform;
        _enemyFocus.SetParent(_enemyRoot, false);   // 挂在排面下：焦点从此是"这条排面的中心"
        _enemyFocus.position = focus;

        // 打一条：多敌遭遇"配错了"（只站着一个）最不容易被发现，所以把数量念出来。
        // 顺带念出每块立牌的尺寸 —— 配了一张特别宽的图导致两只敌人互相重叠时，第一眼看的就是这里。
        // 焦点高度也念出来：它决定镜头俯角，正是"一进战斗视角就下移"那类问题唯一的现场证据。
        string ids = "";
        for (int i = 0; i < enemies.Count; i++)
        {
            if (i > 0) ids += "、";
            ids += enemies[i].Id;
        }
        // 落地高度差单独念一条：这是"排面看起来一高一低"唯一能查的证据（S28）。
        string floorLine = "；落地平面 y = " + formationY.ToString("F3")
                           + "（各槽最大偏差 " + maxDeviation.ToString("0.000") + " m，允许 "
                           + ArenaMath.MaxHeightSpread.ToString("0.00") + " m）"
                           + (missedGround > 0
                               ? "，其中 " + missedGround + " 个槽没采到地面（用玩家脚下高度兜底）"
                               : "");

        // 【S98：把"玩家 ↔ 排面"的距离也念出来】"读档后敌人比存档时远"这类问题，
        // 唯一的现场证据就是这两个坐标；不念出来就只能靠肉眼看截图猜。
        // 走进去打和读档接着打，这一行里的距离必须一样。
        string playerPos = _player != null ? _player.transform.position.ToString("F2") : "（无玩家）";
        float toPlayer = _player != null
            ? Vector3.Distance(_player.transform.position, _enemyFocus.position)
            : -1f;

        Debug.Log("[GameFlowHost] 敌人生成 " + _enemies.Count + " 个：" + ids
                  + "（专属立绘 " + withOwnArt + " / 兜底剪影 " + (_enemies.Count - withOwnArt) + "）"
                  + "；尺寸 " + sizes
                  + "；焦点 " + _enemyFocus.position.ToString("F2")
                  + "（= 排面中心 + 立牌半高，决定战斗取景）"
                  + "；玩家 " + playerPos + " ⇒ 到焦点 " + toPlayer.ToString("0.00") + " m"
                  + "\n    " + staging + "；间距 " + spread.ToString("0.00") + " m" + floorLine);

        // 【高低差超了就点名】全体已经压在同一个平面上，所以"偏差最大的那只"就是
        // 视觉上悬空/陷进去的那只。这条警告要能直接指导下一步动作，不能只说"有问题"。
        if (ArenaMath.HeightSpreadExcess(maxDeviation) > 0f)
        {
            Debug.LogWarning("[GameFlowHost] 本场排面的落地高度差 " + maxDeviation.ToString("0.000")
                             + " m 超过允许的 " + ArenaMath.MaxHeightSpread.ToString("0.00")
                             + " m —— 这块地不平（台阶 / 箱子 / 坡）。"
                             + "全体已压在同一个平面（中位数）上，但偏差最大的那只在画面上会显得悬空或陷入。"
                             + "处理顺序：① 把 EnemyLineOffsetX/Z 挪到平整地面；"
                             + "② 若整块场地都这样，给它单独配一个 CombatArena；"
                             + "③ 偏差超过 0.5 m 时优先改场地，不要靠压平糊过去。");
        }

        CheckEnemyFraming(slots, formationY, enemyCamera);

        VerifyEnemyLine(enemies.Count, spread, widest, lineCenter, lateral, floorHalf, useArena);
    }

    /// <summary>
    /// 取景体检（S28）：镜头锁定**收敛之后**的那套位姿下，每只敌人的**名牌锚点**
    /// 是否都落在画面里（留 10% 余量）。
    ///
    /// 【为什么要在"生成这一刻"就算】"有一只敌人的血条不见了"最常见的成因不是 UI 坏了，
    /// 而是它跑出了画面 —— 改了间距 / 改了立牌高 / 改了触发半径都会出现，
    /// 而且**一条错误都不报**。这里把结论直接写进日志，把"用眼睛去发现"变成"启动就能看见"。
    ///
    /// 【为什么用 TryGetAimPoint 而不是当前 rotation】生成敌人的时候镜头还没转过来
    /// （它靠 Slerp 转 ~0.3 秒），拿当前朝向算会得到一堆假失败。
    /// 锁定期间相机位置是不变的（只转），所以"收敛后看向焦点"就是终态。
    ///
    /// 【它和 EnemyPlateView 的夹取是什么关系】这里负责**报警**（设计值有问题就改设计），
    /// 名牌层的夹取负责**兜底**（万一还是出界，把它拽回屏幕边缘，不至于完全看不到）。
    /// 两层各管一段：一层说"该修"，一层保证"不瞎"。
    /// </summary>
    private void CheckEnemyFraming(Vector3[] slots, float formationY, Camera cam)
    {
        if (cam == null || slots == null || slots.Length == 0) return;

        Vector3 lookAt;
        if (_camera == null || !_camera.TryGetAimPoint(out lookAt))
        {
            lookAt = cam.transform.position + cam.transform.forward;
        }

        // 【锚点必须与 EnemyView.PlateAnchorWorld 同口径】所以用那个公开常量，
        // 不在这里另写一个 1.02 —— 两边各写一个，漂移时的表现只是"体检说没事、实际跑出去了"。
        float[] xs = new float[slots.Length];
        float[] ys = new float[slots.Length];
        float[] zs = new float[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            xs[i] = slots[i].x;
            ys[i] = formationY + enemyHeight * EnemyView.PlateAnchorRatio;
            zs[i] = slots[i].z;
        }

        ArenaMath.FramingReport r = ArenaMath.CheckFraming(
            cam.transform.position.x, cam.transform.position.y, cam.transform.position.z,
            lookAt.x, lookAt.y, lookAt.z,
            cam.fieldOfView, cam.aspect, xs, ys, zs, 0.90f);

        float tight = Mathf.Max(r.MaxHorizRatio, r.MaxVertRatio);
        string numbers = "水平 " + r.MaxHorizRatio.ToString("0.00")
                         + " / 竖直 " + r.MaxVertRatio.ToString("0.00")
                         + "（1.00 = 贴边，允许 0.90）";

        if (r.AllInside)
        {
            Debug.Log("[GameFlowHost] 取景体检：排面 " + slots.Length + " 只的名牌锚点全在画面内"
                      + "（最贴边 " + tight.ToString("0.00") + "；" + numbers + "）");
            return;
        }

        Debug.LogWarning("[GameFlowHost] 取景体检：有敌人跑出画面"
                         + (r.AnyBehind ? "（且有敌人在相机背后）" : "")
                         + "。最紧的是第 " + (r.TightestIndex + 1) + " 只，最贴边 "
                         + tight.ToString("0.00") + "；" + numbers
                         + "。\n    调整顺序：① 缩小 EnemySpacing（排面铺太开）；"
                         + "② 挪 EnemyLineOffsetX（排面偏到锥形边上）；"
                         + "③ 减小 enemyHeight（画面装不下这个高度）。"
                         + "\n    名牌层还有夹取兜底，不会完全看不到 —— 但那时位置是被「拽」回来的，不该当正解。");
    }

    /// <summary>
    /// 敌人排面的插墙体检（S17 重写）。
    ///
    /// 【为什么要"实测 + 算"两遍，而不是只算一遍】
    /// 两者抓的是不同的错：
    ///   **算**用的是场地表里的 `FloorHalfWidth` 与宽度预算 —— 抓"设计约束被违反"，
    ///     但它抓不住"场地表里那个半宽本身填错了"。
    ///   **实测**从这里向左右各打一条射线问"墙在哪" —— 抓"表里的数和真实几何对不上"。
    /// 两遍都过才算真的放得下。S16 那次"1.7 米必然插墙"就是只算了一遍，而且算错了 ——
    /// 全程没有一条射线问过墙在哪儿。
    ///
    /// 【为什么还要报"这块地能站几只"】单看一个半宽数字没有判断力。
    /// "这块地够站 5 只、这仗只有 2 只" —— 一眼就知道还有多少空间没用上，
    /// 也就知道"要不要把这一场搬到宽处"这个决定值不值。
    /// </summary>
    private void VerifyEnemyLine(int count, float spread, float widest, Vector3 lineCenter,
                                 Vector3 lateral, float floorHalf, bool useArena)
    {
        if (count <= 0 || widest <= 0f) return;

        float required = ArenaMath.RequiredHalfWidth(count, spread, widest);
        float computedOverflow = required - floorHalf;

        float groundY = SnapToGround(lineCenter, 0f).y;
        float measured;
        float measuredLeft, measuredRight;
        // 【沿排面自己的横轴量】排面可以是斜的（玩家面朝墙时会被换到 135°，横轴就是对角线），
        // 这时按世界 X 量出来的"墙的距离"根本不是这条排面的净空。
        // 2026-10-22 实测：斜排面下这里报"余量 −0.77 m / 这块地最多站 1 只" —— 纯假警告，
        // 而它看起来像真的场地问题，比不报还糟。
        MeasureRoomAlong(new Vector3(lineCenter.x, groundY, lineCenter.z), lateral,
                         out measuredLeft, out measuredRight);
        measured = Mathf.Min(measuredLeft, measuredRight);

        float measuredOverflow = required - measured;

        Debug.Log("[GameFlowHost] 排面体检：" + count + " 只 × 间距 " + spread.ToString("0.00")
                  + " m，最宽的立牌 " + widest.ToString("0.000") + " m ⇒ 需要半宽 "
                  + required.ToString("0.000") + " m"
                  + "；表里给的 " + floorHalf.ToString("0.000") + " m（余量 "
                  + (-computedOverflow).ToString("0.000") + " m）"
                  + "；射线实测墙在 −" + measuredLeft.ToString("0.000") + " / +"
                  + measuredRight.ToString("0.000") + " m（余量 "
                  + (-measuredOverflow).ToString("0.000") + " m）"
                  + "\n    这块地按当前间距最多站 "
                  + ArenaMath.MaxEnemiesWithoutOverlap(widest, measured) + " 只互不重叠的敌人；"
                  + "只站 " + count + " 只时能把间距拉到 "
                  + ArenaMath.MaxSpacing(count, widest, measured).ToString("0.00") + " m");

        // ——— 第三遍：**看得见**吗（只有战场地需要）———
        //
        // 【前两遍都过了，敌人仍然可能看不见】前两遍量的都是"脚下有没有地板、左右有没有墙" ——
        // 那是**物理空间**。而交叉口那块宽地面有个陷阱：**地板在那儿 ≠ 从走廊里看得见它**。
        // 视线会被**走廊自己左墙的末端**挡住，可见范围是以那个墙角为顶点的锥形。
        // S17 第一版出图就是这样：排面中心放在 −2.0，最左边那只黏液怪有一半藏在墙后面 ——
        // 而前两遍体检全是"通过"（那片地板确实存在，也确实够宽）。
        if (useArena && _arena != null)
        {
            float nodeZ = PrototypeContent.NodeOffsetZ(_mapNodes, Flow.Combat.PendingNodeId);
            float visLeft, visRight;
            ArenaMath.VisibleSpanWorstCase(nodeZ, NodeLayout.TriggerRadius, _arena,
                                           out visLeft, out visRight);
            visLeft += _spawnPos.x;      // 场地的偏移是相对出生点的；排面中心用的是世界坐标
            visRight += _spawnPos.x;

            float visMargin = ArenaMath.VisibleMargin(count, spread, widest,
                                                      lineCenter.x, visLeft, visRight);
            float visHalf = (visRight - visLeft) * 0.5f;

            //  注意这里报的是 VisibleMargin（带符号的余量），不是 VisibleOverflow 取负：
            //  后者是"出界量"，两侧都够时恒为 0，会把这排敌人显示成「余量 0.000 m / 刚好卡住」。
            Debug.Log("[GameFlowHost] 排面可见性：站在触发圆上**最不利的那一点**看过去，"
                      + "排面 z 处能看见 x ∈ [" + visLeft.ToString("0.000") + ", "
                      + visRight.ToString("0.000") + "]（可见半宽 " + visHalf.ToString("0.000")
                      + " m）⇒ 余量 " + visMargin.ToString("0.000") + " m"
                      + "（玩家停机位是触发圆上的任意一点，所以这里取的是整个圆的最坏情况）");

            if (visMargin < 0f)
            {
                Debug.LogWarning("[GameFlowHost] ⚠ 敌人有一截在走廊墙角的后面（看得见的是物理空间，"
                                 + "不等于看得见的地板）：超出 " + (-visMargin).ToString("0.000")
                                 + " m。\n    处理办法：① 把 EnemyLineOffsetX 往走廊中线靠；"
                                 + "② 把 EnemyLineOffsetZ 往交叉口深处挪（锥形越远越宽）；"
                                 + "③ 把触发节点往走廊口挪（玩家离口越近，锥形越宽）。", this);
            }
        }

        if (measuredOverflow > 0f)
        {
            Debug.LogWarning("[GameFlowHost] ⚠ 敌人立牌会插进墙里（" + (useArena ? "战场地" : "走廊兜底")
                             + "）：需要半宽 " + required.ToString("0.000") + " m，实测只有 "
                             + measured.ToString("0.000") + " m，超出 " + measuredOverflow.ToString("0.000") + " m。"
                             + "\n    处理办法：① 调小间距（当前 " + spread.ToString("0.00") + "）；"
                             + "② 调小 enemyHeight；③ 换一张更窄的立绘；"
                             + "④ 把这场的节点挪到更宽的地面上（见 PrototypeContent.BuildArenas）。", this);
        }
    }

    /// <summary>
    /// 从某一点向左右各打一条水平射线，返回两侧到墙的距离。
    /// 【为什么在腰高打】立牌脚下是地、头顶是天花板，只有腰高那一圈是"横向空间"。
    /// 【为什么要 QueryTriggerInteraction.Ignore】节点触发是距离轮询，不依赖触发器；
    /// 但场景里万一有别的触发器，会把"墙在哪"答错。
    /// </summary>
    private void MeasureRoomOnX(Vector3 groundPoint, out float left, out float right)
    {
        Physics.SyncTransforms();

        Vector3 o = new Vector3(groundPoint.x, groundPoint.y + 1.0f, groundPoint.z);
        const float max = 40f;

        left = max;
        right = max;

        RaycastHit h;
        if (Physics.Raycast(o, Vector3.left, out h, max, ~0, QueryTriggerInteraction.Ignore)) left = h.distance;
        if (Physics.Raycast(o, Vector3.right, out h, max, ~0, QueryTriggerInteraction.Ignore)) right = h.distance;
    }

    /// <summary>
    /// 沿任意水平方向量两侧净空（<see cref="MeasureRoomOnX"/> 的通用版）。
    ///
    /// 【为什么要通用版】走廊兜底要往好几个方向试落点（正前方塞不下就试侧面），
    /// 而每一试都要沿"那条排面自己的横轴"量 —— 写死世界 X 就只能试正面一种。
    /// </summary>
    private void MeasureRoomAlong(Vector3 groundPoint, Vector3 lateral, out float neg, out float pos)
    {
        Physics.SyncTransforms();

        Vector3 o = new Vector3(groundPoint.x, groundPoint.y + 1.0f, groundPoint.z);
        const float max = 40f;

        neg = max;
        pos = max;

        RaycastHit h;
        if (Physics.Raycast(o, -lateral, out h, max, ~0, QueryTriggerInteraction.Ignore)) neg = h.distance;
        if (Physics.Raycast(o, lateral, out h, max, ~0, QueryTriggerInteraction.Ignore)) pos = h.distance;
    }

    /// <summary>
    /// 把玩家朝向转到面对排面（进战斗时一次性）。
    ///
    /// 【为什么需要它】排面锚定在走廊上之后，它可能出现在玩家侧后方 ——
    /// 而这是**正确**的（战场由地形决定，不由你刚才在看哪）。所以由视角去适配：
    /// 转一次朝向，让 FPS 视线自然落到敌人身上。之后玩家仍可自由转视角。
    /// </summary>
    private void FacePlayerToward(Vector3 target)
    {
        // 【★ 相机是独立根节点，不是 Player 的子物体】
        // 2026-10-23 实测：只转 Player 的话画面完全不动（相机自己在外面），
        // 玩家看到的就是"敌人全在背后、视角还拉不回去"。
        // 所以两边都转：Player 负责"朝哪"（射线/交互读它），相机负责"看到哪"。
        if (_player != null)
        {
            Vector3 to = target - _player.transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.0001f)
            {
                _player.transform.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);

                // 【★ 必须同时写 PlayerData.CameraYaw】相机在 CameraController 里**每帧**按
                // `CameraYaw/Pitch` 重算 rotation —— 只转 transform 的话，下一帧就被抹掉。
                // 也就是说这段"把视线转过去"以前其实从来没真正生效过：
                // 战斗里看着像对的，是因为相机锁了敌人焦点（SetLookTarget）走了另一条路。
                if (_player.Data != null)
                {
                    _player.Data.CameraYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                }
            }
        }

        Camera cam = Camera.main;
        if (cam == null) return;

        Vector3 toCam = target - cam.transform.position;
        toCam.y = 0f;
        if (toCam.sqrMagnitude < 0.0001f) return;

        cam.transform.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
    }

    /// <summary>
    /// 同排节点的水平中点：Z 相近（同一排）的所有节点的平均 (x, z)。
    ///
    /// 【为什么取中点而不是取"中间那个节点"】一排可能是 1 个、2 个或 3 个节点，
    /// 取平均对这三种情况都成立，不需要判断"中间"是谁。
    /// 用平均值也让"一排三个"时排面正好落在走廊中轴上（节点的 X 通常关于中轴对称）。
    /// </summary>
    private Vector3 RowCenter(Vector3 anchor, float rowToleranceZ)
    {
        if (_nodes == null || _nodes.Count == 0) return anchor;

        float sumX = 0f;
        float sumZ = 0f;
        int count = 0;

        for (int i = 0; i < _nodes.Count; i++)
        {
            if (_nodes[i] == null || _nodes[i].View == null) continue;

            Vector3 p = _nodes[i].View.transform.position;
            if (Mathf.Abs(p.z - anchor.z) > rowToleranceZ) continue;

            sumX += p.x;
            sumZ += p.z;
            count++;
        }

        if (count == 0) return anchor;
        return new Vector3(sumX / count, anchor.y, sumZ / count);
    }

    /// <summary>按实例 id 找立牌的世界位置（找不到就是 false，调用方要能接受）。</summary>
    private bool TryNodePosition(string nodeId, out Vector3 pos)
    {
        pos = Vector3.zero;
        if (string.IsNullOrEmpty(nodeId) || _nodes == null) return false;

        for (int i = 0; i < _nodes.Count; i++)
        {
            if (_nodes[i] == null || _nodes[i].Id != nodeId || _nodes[i].View == null) continue;
            pos = _nodes[i].View.transform.position;
            return true;
        }
        return false;
    }

    /// <summary>
    /// 把焦点重新收到**还站着的敌人**所占范围的中点上。
    ///
    /// 【为什么需要】排面按 2 只摆开时，两只各在中心两侧；其中一只倒下之后，
    /// 相机还盯着原来那条排面的中点，于是幸存的那只**永久**偏在屏幕一侧
    /// （S30 实测 node_r8l：孢子死后，黏液怪的铭牌落在画布宽度约 0.25 处）。
    ///
    /// 【为什么每帧算也不抖】敌人站在固定的槽位上不会移动，所以这个中点只在"死亡那一下"跳一次；
    /// 而相机本来就用 Slerp 追焦点，玩家看到的是**一次平滑的重新取景**，不是硬切。
    ///
    /// 【口径】取存活者的**横向范围中点**（min+max)/2，不是平均值：
    /// 平均值会被"某只位置偏了"带歪，而范围中点只关心"这一批占多宽"。
    /// </summary>
    private void RefreshFocusOnSurvivors()
    {
        CombatManager manager = Flow.Combat.Manager;
        if (manager == null || manager.State == null) return;

        float min = float.MaxValue;
        float max = float.MinValue;
        int alive = 0;

        // 【沿排面横轴投影，不写死 x】排面可能沿世界 Z 铺开（玩家面朝 ±X 时就是这样），
        // 那种情况下"只看 x"会让这个函数完全空转，而且**不报错**。
        Vector3 axis = _formationLateral.sqrMagnitude > 0.0001f
            ? _formationLateral.normalized
            : Vector3.right;

        for (int i = 0; i < _enemies.Count; i++)
        {
            EnemyView view = _enemies[i];
            if (view == null) continue;

            CombatantState st = null;
            for (int k = 0; k < manager.State.Enemies.Count; k++)
            {
                CombatantState cand = manager.State.Enemies[k];
                if (cand != null && cand.Id == view.CombatantId) { st = cand; break; }
            }

            if (st == null || !st.IsAlive) continue;

            float t = Vector3.Dot(view.transform.position, axis);
            if (t < min) min = t;
            if (t > max) max = t;
            alive++;
        }

        if (alive == 0) return;

        Vector3 p = _enemyFocus.position;
        float cur = Vector3.Dot(p, axis);
        _enemyFocus.position = p + axis * (((min + max) * 0.5f) - cur);
    }

    private void ClearEnemyVisuals()
    {
        for (int i = 0; i < _enemies.Count; i++)
        {
            if (_enemies[i] != null) Destroy(_enemies[i].gameObject);
        }
        _enemies.Clear();
    }

    /// <summary>
    /// 收起 / 展开全部地图节点标记（战斗时收起）。
    /// 【为什么要判 null】已消耗的节点会自己 Destroy，列表里会留下 Unity 的"假 null"。
    /// </summary>
    private void SetNodeMarkersVisible(bool visible)
    {
        for (int i = 0; i < _nodes.Count; i++)
        {
            NodeView view = _nodes[i].View;
            if (view != null) view.SetVisible(visible);
        }
    }

    /// <summary>
    /// 把"已消耗"的节点从场上收走 —— **整排一起**。
    ///
    /// 【为什么不是每个触发器自己播淡出】
    /// 一排放三个，玩家只踩了其中一个。另外两个（还有一个可能是 ×）是被
    /// `RunContext.ResolveNode` 连带标记的，它们各自的触发器只会在 Tick 开头
    /// 发现"我已消耗"然后退役 —— 让它们各自去播淡出，就会变成"谁先轮询到谁先消失"，
    /// 一排散成三拍。这里扫的是**同一份集合**，所以同一帧一起走。
    ///
    /// 【× 的挡板为什么当场失效，不等淡出播完】
    /// 淡出要 0.35 秒，而玩家此刻就站在这一排前面，下一秒就要往前走。
    /// 让一块正在变透明的挡板继续卡人，读起来是"看起来没了但撞得到"。
    ///
    /// 【为什么每一帧都扫】
    /// 消耗可以由三条路发起（踩敌人 / 点事件 / 触发器确认），
    /// 与其在三个地方各喊一句"刷新一下"，不如让它自己收敛 —— 27 个条目的循环可以忽略。
    /// </summary>
    private void SweepResolvedNodes()
    {
        if (Flow == null || _nodes.Count == 0) return;

        for (int i = 0; i < _nodes.Count; i++)
        {
            MapNodeEntry e = _nodes[i];
            if (e.Retired) continue;

            // 已销毁的立牌在列表里留下的是 Unity 的"假 null"，`== null` 能认出来。
            if (e.View == null) { e.Retired = true; continue; }

            if (!Flow.Run.IsNodeResolved(e.Id)) continue;

            e.Retired = true;
            e.View.Consume();
            if (e.Blocker != null) e.Blocker.enabled = false;
        }
    }

    /// <summary>
    /// 场上还有没有正在播死亡立牌的敌人。有的话清场要等（见 Update 里的判断）——
    /// 否则"被打倒"这件事只播到一半就被抹掉，玩家看不到它倒。
    /// 【为什么要判 null】倒完的敌人会自己 Destroy，列表里会留下 Unity 的"假 null"。
    /// </summary>
    private bool AnyEnemyDying()
    {
        for (int i = 0; i < _enemies.Count; i++)
        {
            EnemyView e = _enemies[i];
            if (e != null && e.IsDying) return true;
        }
        return false;
    }

    /// <summary>
    /// 从上方往下打射线，把物体放到地表上。
    /// 硬编码 y 会在换场景/换地面高度时立刻出错（原场景地面就在 y=-1.02，不在 0），
    /// 所以让物理来回答"地面在哪"。
    ///
    /// 【2026-10-16 换成走廊场景后重写：不能用最近命中】
    /// 原来用的是 `Physics.Raycast`（取**最近**的命中）。在没有天花板的地面上它是对的，
    /// 但导入的走廊场景**有顶棚**（实测 y=3.09）：从上方打下来的第一条射线命中的是天花板，
    /// 于是节点方块和敌人立牌全被放到房顶上 —— 期望 y=0，实际 y=3.09。
    ///
    /// 改成 RaycastAll，只取**不高于目标点 1 米**的命中里最高的那个，也就是脚下真正的支撑面。
    /// 这个"1 米"不是拍脑袋：玩家站的地面到它头顶就是 1 米，再高就不可能是脚下的东西了。
    ///
    /// 【为什么还要排除玩家自己】玩家身上有碰撞体，它的顶面比地板高，
    /// 一旦被算进"支撑面"就会把节点顶到玩家头上。
    /// </summary>
    private Vector3 SnapToGround(Vector3 desired, float halfHeight)
    {
        float groundY;
        if (!TrySupportHeight(desired, out groundY)) return desired;
        return new Vector3(desired.x, groundY + halfHeight, desired.z);
    }

    /// <summary>
    /// 只问"这一点脚下的地面有多高"，不改坐标。返回 false = 脚下没有地面。
    ///
    /// 【为什么从 SnapToGround 里拆出来（S28）】一个排面只允许**一个**落地高度，
    /// 所以必须先"逐槽只采高度"，再由 ArenaMath.FormationPlane 统一定下来 ——
    /// 边问边定就没有"统一"可言了（那正是改造前每个敌人各站各高度的写法）。
    ///
    /// 过滤规则与改造前完全一致，两条都有原因：
    ///   · 跳过玩家自己的碰撞体：玩家站在落点上时，射线最先打到的是自己；
    ///   · 跳过比 desired 高 1 米以上的点：那是顶棚/横梁，不是脚下地面。
    /// </summary>
    private bool TrySupportHeight(Vector3 at, out float groundY)
    {
        Physics.SyncTransforms();

        RaycastHit[] hs = Physics.RaycastAll(new Vector3(at.x, at.y + 20f, at.z), Vector3.down, 60f);
        float support = float.MinValue;
        for (int i = 0; i < hs.Length; i++)
        {
            if (_player != null && hs[i].collider.transform.IsChildOf(_player.transform)) continue;
            if (hs[i].point.y > at.y + 1.0f) continue;
            if (hs[i].point.y > support) support = hs[i].point.y;
        }

        groundY = support == float.MinValue ? at.y : support;
        return support != float.MinValue;
    }
}
