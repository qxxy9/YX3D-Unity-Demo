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

    [Tooltip("开战时敌人生成在玩家前方多远。")]
    [SerializeField] private float enemySpawnDistance = 3.0f;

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

    /// <summary>商店面板（S31）。每帧读 Flow.Shop.Session，null 就隐藏。</summary>
    private ShopPanelView _shopPanel;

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
    private EnemyPlateView _plates;
    private RelicBarView _relicBar;

    /// <summary>遗物资产表。遗物栏读它的 `Icon`（S26 留下的那个挂点）。</summary>
    private RelicCatalogAsset _relicAsset;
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
        _player = FindObjectOfType<Player>();
        if (_player == null)
        {
            // Showcase / OverView 这类演示场景里没有 Player，安静退出即可，不要刷错误
            Debug.LogWarning("[GameFlowHost] 本场景没有 Player，流程宿主不启用。");
            enabled = false;
            return;
        }

        _camera = FindObjectOfType<CameraController>();

        // 出生点记一份 —— 战场地的坐标是相对它的（与节点布局同一约定）。
        // 必须在任何东西移动之前取。
        _spawnPos = _player.transform.position;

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

        BuildFlow();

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

        _presenter = new CombatPresenter();
        BuildUi();

        Flow.Initialize(GameModeId.Exploration);
        _lastMode = Flow.Modes.CurrentId;
        SyncInputLocks();

        Debug.Log("[GameFlowHost] 就绪。探索中 —— 节点是**立牌**（S16 起，原来是可以撞的方块）：" +
                  "走进去强制开战 / 抛出选项卡。**消耗是整排的**（S20 起）：" +
                  "这一排选了一个，同排另外两个（含 ×）一起消失。" +
                  "**地图每局随机**（S21 起）：位置不变、排里装什么变；本局种子见上一条日志。" +
                  "**Tab=查看牌组/牌堆**，Esc 关闭。战斗奖励 " +
                  (Flow.HasRewardPool ? "已启用" : "未启用") + "。", this);
    }

    private void Update()
    {
        if (Flow == null) return;

        float dt = Time.deltaTime;

        // ⓪ 节拍器先走：它决定这一帧逻辑能不能推进（见 CombatBeatPlayer 的说明）。
        _beats.Tick(dt);
        SyncCombatBeats();

        // ① 稳态跑一帧 → 安全点提交 → 发战斗奖励。顺序是编排层的事，这里不拆开调。
        Flow.Tick(dt);

        ApplyModeEdges();           // ②
        SyncInputLocks();           // ③
        SweepResolvedNodes();       // ④ 已消耗的节点（整排）收走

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

    private void BuildFlow()
    {
        Flow = new GameFlow();

        // 内容来源是「双轨」的：
        //   资产路径（优先）—— 跑一次菜单 yx3d/生成原型资产 后，改数值/加卡不用重编译
        //   代码路径（兜底）—— 没生成过就用 PrototypeContent，保证"点 Play 就能跑"
        // 两条路产出同构的 ICardLibrary / IEventNodeCatalog —— 模式机与结算器
        // 都不需要知道内容从哪来，这正是分层的回报。
        CardLibraryAsset cardAsset = Resources.Load<CardLibraryAsset>(DataPaths.CardLibrary);
        Flow.Library = cardAsset != null && cardAsset.Cards.Count > 0
            ? cardAsset.BuildLibrary()
            : PrototypeContent.BuildLibrary();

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

        foreach (CardPool codePool in PrototypeContent.BuildPools().All)
        {
            CardPoolDef def = Resources.Load<CardPoolDef>(DataPaths.PoolResourcesDir + "/" + codePool.Id);

            if (def != null && def.Pool.Count > 0)
            {
                poolCatalog.Add(def.BuildPool());
                poolsFromAsset++;
            }
            else
            {
                poolCatalog.Add(codePool);
            }
        }

        Flow.Pools = poolCatalog;

        Debug.Log("[GameFlowHost] 卡池 " + poolCatalog.Count + " 份（其中 " + poolsFromAsset + " 份来自资产）");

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

        // 基值 -> 种子 -> 当前血 -> 开局遗物。**顺序不能换**：
        // GrantRelic 会按"上限涨了多少"同步补当前血，所以当前血必须先是一个有效值。
        Flow.Run.Gold = PrototypeContent.StartingGold;
        Flow.Run.BossNodeId = NodeIds.Boss;   // 打赢它 = 这一层结束（层数 +1）
        // 每场的金币不再在这里配：它取决于节点层级与敌型，由 MapNodeTrigger 进战斗前写入。
        // 这里留 0 —— 装配漏了就不会发光，问题能立刻看见。
        Flow.Run.CombatGoldReward = 0;

        Flow.Run.SetBaseStats(PrototypeContent.PlayerMaxHp, PrototypeContent.EnergyPerTurn,
                              PrototypeContent.HandSize);
        Flow.Run.Seed = ResolveRunSeed();
        Flow.Run.PlayerHp = PrototypeContent.PlayerMaxHp;

        List<string> startingRelics =
            PrototypeContent.PickStartingRelics(Flow.Relics, Flow.Run.Rng, PrototypeContent.StartingRelicCount);
        for (int i = 0; i < startingRelics.Count; i++)
        {
            Flow.Run.GrantRelic(startingRelics[i]);
        }

        // 打出来：改完遗物表发现"怎么没生效"，第一件事是看这局到底发了什么
        Debug.Log("[GameFlowHost] 开局遗物 " + startingRelics.Count + " 件：" + string.Join(" / ", startingRelics)
                  + "　=> 上限 " + Flow.Run.PlayerMaxHp + " HP，能量 " + Flow.Run.EnergyPerTurn
                  + "，手牌 " + Flow.Run.HandSize);

        Flow.Run.Deck.Clear();
        Flow.Run.Deck.AddRange(PrototypeContent.BuildPlayerDeck());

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

        _relicBar = RelicBarView.Create(layer);
        _relicBar.Bind(Flow, _relicAsset);

        // 查看面板单独一层，而且**必须最后建**：uGUI 靠 sibling 顺序决定前后，
        // 它要盖在卡牌看板与状态面板之上。
        //
        // 这一层用 blocksClicks=false 建：挡板由面板自己那块（alpha 0.58）的遮罩承担 ——
        // CreateLayer 的挡板是几乎全透明的，压不住底下的画面，看牌组时太吵。
        RectTransform overlayLayer = UiRoot.CreateLayer("DeckOverlayLayer", false);
        _deckView = DeckOverlayView.Create(overlayLayer);

        // 商店面板：放在最上面一层 —— 它压住场景，也压住手牌。
        RectTransform shopLayer = UiRoot.CreateLayer("ShopLayer", false);
        _shopPanel = ShopPanelView.Create(shopLayer);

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

        // 三元里不能直接放方法组（编译器推不出委托类型），所以显式转一下
        System.Func<string, Sprite> artOf =
            _cardArt != null ? (System.Func<string, Sprite>)_cardArt.Resolve : null;

        _deckView.Bind(Flow, artOf, _cardArt != null ? _cardArt.Fallback : null);
        _deckView.SetFaithfulPileOrder(faithfulPileOrder);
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

        // 【顺序很重要】先解析本场用哪块战场地，再摆敌人 ——
        // 排面的位置和间距都由它决定。
        // 触发它的那场战斗是哪个节点，事实只在一处：CombatContext.PendingNodeId
        // （进战斗时由 CombatMode 写进去的）。
        _arena = PrototypeContent.ArenaForNode(Flow.Combat.PendingNodeId);

        // 地图标记收起来 —— 否则敌人（开在身前 3 米）会正好站在下一个节点标记的位置上，
        // 画面上是"敌人站在篝火里"。见 _nodes 的注释。
        SetNodeMarkersVisible(false);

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

        SetNodeMarkersVisible(true);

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
        bool uiOpen = (_deckView != null && _deckView.IsOpen) || shopOpen;

        _player.Data.MovementLocked = modeLock || uiOpen;

        // 拖卡期间也要停掉"按住左键转视角"：拖动时左键必然是按住状态，
        // 不拦的话拖一张牌上移会把镜头一起甩上去。
        // 这条判断放在组合根（唯一同时认识表现层和 PlayerData 的地方），
        // 输入层只管读 PlayerData.LookLocked 这个结果。
        // 【S31：战斗内不再锁视角】
        // 原先 LookLocked 含 modeLock ⇒ 一进战斗鼠标就转不动，打完才恢复。
        // 那是"用锁输入来保证看到敌人"的做法，代价是把玩家的视角自由拿走了。
        // 现在战场是锚在走廊上的（见 PickCorridorLine），玩家想看哪看哪；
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
    private void SpawnNodes()
    {
        // 【S21：手写教学关 → 按种子生成】
        // 位置恒定、内容随机（见 NodeMapGenerator 文件头）。这里只负责"把表交给生成器"
        // 和"把结果记下来"：整排消耗与战场地都要读同一张表，所以存进 _mapNodes。
        NodeMapPlan plan = new NodeMapPlan();
        _mapNodes = NodeMapGenerator.Build(Flow.Run.Seed, plan);
        List<MapNodeSpec> nodes = _mapNodes;
        if (nodes == null) return;

        // S31：第 1 层放 2 个商店。位置沿用生成器算好的（借事件节点的位），只改 Kind。
        int shops = PrototypeContent.PlaceShopNodes(nodes, PrototypeContent.MaxShopsPerAct);
        Debug.Log("[GameFlowHost] 本局地图 " + plan + "；商店节点 " + shops + " 个");

        Debug.Log("[GameFlowHost] 本局地图 " + plan, this);

        // 【S20：把"整排消耗"这条规则接上】
        // 一个节点被消耗，同排剩下的两个也不该继续拦玩家 —— 那是关卡规则，
        // 所以记账在 RunContext.ResolveNode 里；"谁和谁同排"由内容层算（NodeRowMath.RowIdsOf）。
        // 这里只负责把两头接起来。**不接的后果**是 ResolveNode 退化成"只消耗自己"，
        // 也就是回到 S19 的行为 —— 不报错、只是那一排永远不会整排消失。
        Flow.Run.RowResolver = delegate (string id) { return NodeRowMath.RowIdsOf(nodes, id); };

        Transform origin = _player.transform;
        int withOwnArt = 0;
        int blockedCount = 0;
        string overflow = "";

        // 每个节点该用多大触发半径 —— 横排比单排小（见 NodeRowMath）。
        // 必须由内容层给，不能在这里拍：NodeLayout.Check 用的是同一个函数的结果，
        // 两边不一致的后果是"校验过了、游戏里还是同帧踩两个"。
        float[] radiusOf = NodeRowMath.RadiusPerNode(nodes);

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
    private bool SpawnNode(MapNodeSpec spec, Transform origin, float triggerRadius, out float width)
    {
        width = 0f;
        if (spec == null) return false;

        Vector3 desired = origin.position + origin.right * spec.OffsetX + origin.forward * spec.OffsetZ;

        GameObject node = new GameObject("[Node] " + spec.Id);
        node.transform.position = SnapToGround(desired, 0f);

        // 【S19：走惰性属性，不再直接读字段】
        // 直读字段的风险是"谁先调谁踩雷"：SpawnNodes 曾经跑在 _nodeArt 赋值之前，
        // 于是这里拿到 null、每个节点渲染成整片纯色，而且一句错误都不报。
        // 惰性属性把这条路彻底堵死 —— 第一次用的时候自己建。
        NodeArtLibrary lib = NodeArt;
        Sprite art = lib.Resolve(NodeArtLibrary.KeyFor(spec.Kind, spec.EventDefId));
        bool usingFallback = lib.IsFallback(art);

        // 配色只剩一个用途（同敌人）：走兜底剪影时才按种类染 ——
        // 有专属立绘的节点不染色，图自己说明了自己是什么。
        Color tint = usingFallback ? NodeArtLibrary.ColorForKind(spec.Kind) : Color.white;

        NodeView view = node.AddComponent<NodeView>();
        // 固定朝向，不跟相机转（S23）。理由与代价见 NodeBillboardMath.FixedFacingYaw。
        view.Initialize(art, nodeArtHeight, tint, NodeBillboardMath.FixedFacingYaw);

        // 记账。**禁行节点也要记** —— 它没有触发器，谁来告诉它"这一排用完了"？
        // 答案就是这张表：清扫扫的是"已消耗集合"，× 一旦被同排连带标记，
        // 它的立牌和挡板就在这里被收走（见 SweepResolvedNodes）。
        MapNodeEntry entry = new MapNodeEntry();
        entry.Id = spec.Id;
        entry.View = view;
        _nodes.Add(entry);

        width = EnemyBillboardMath.WidthForHeight(EnemyArtLibrary.AspectOf(art), nodeArtHeight);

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

        if (spec.Kind == MapNodeKind.Shop)
        {
            trigger.ConfigureShop(Flow, origin, spec.Id, triggerRadius);
        }
        else if (spec.Kind == MapNodeKind.Event)
        {
            trigger.ConfigureEvent(Flow, origin, spec.Id, spec.EventDefId, triggerRadius);
        }
        else if (spec.Kind == MapNodeKind.Enemy)
        {
            trigger.ConfigureEnemy(Flow, origin, spec.Id, spec.EncounterId, triggerRadius,
                                   spec.RewardRelicCount);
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

            float requiredHalf = ArenaMath.RequiredHalfWidth(enemies.Count, spread, widest);
            // 节点位置：玩家是**走进**这个节点才开战的，所以"节点在哪一侧"就是"他往哪走"。
            // 用它定方向符号比用玩家朝向可靠 —— 朝向可以是随便扭的，走向不会。
            Vector3 nodePos;
            if (!TryNodePosition(Flow.Combat.PendingNodeId, out nodePos)) nodePos = t.position;

            lineCenter = PickCorridorLine(t, requiredHalf, out lateral, out staging, nodePos);

            // ——— S32：排面**完全锚到节点** ———
            //
            // 【为什么还要再定一次】上一版是"玩家 + 前方 3 m"，于是两样东西都跟着玩家跑：
            //   ① 位置：同节点两次进战斗，落点不同
            //   ② 高度：槽位 y 取了 `t.position.y`（玩家身高 0.58）⇒ **整排悬空 0.58 m**
            // 日志里"焦点 (0,0,7.40) 而槽位 z=10.03"就是这一串的余波：两者算自不同基准。
            //
            // 现在：位置 = 节点位置 + 排面朝向 × 固定偏移；高度 = 节点高度（地面）。
            // 玩家只剩"被转过去看"这一个职责 —— 朝向本来就该由相机适配。
            const float RowForwardOffset = 2.2f;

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
            float forwardSign = nodePos.z >= t.position.z ? 1f : -1f;
            lineCenter = new Vector3(rowCenter.x, nodePos.y, nodePos.z)
                         + new Vector3(0f, 0f, forwardSign * RowForwardOffset);

            // 排面沿 X 展开（垂直于走廊），交给下游槽位公式
            lateral = new Vector3(1f, 0f, 0f);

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
            GameObject go = new GameObject("[Combat] 敌人 " + enemies[i].Id);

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

            EnemyView view = go.AddComponent<EnemyView>();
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

        Debug.Log("[GameFlowHost] 敌人生成 " + _enemies.Count + " 个：" + ids
                  + "（专属立绘 " + withOwnArt + " / 兜底剪影 " + (_enemies.Count - withOwnArt) + "）"
                  + "；尺寸 " + sizes
                  + "；焦点 " + _enemyFocus.position.ToString("F2")
                  + "（= 排面中心 + 立牌半高，决定战斗取景）"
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
                         + "③ 加大 enemySpawnDistance / 减小 enemyHeight（画面装不下两个高度）。"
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
    /// 在走廊里给排面找一个**塞得下**的落点，并把它摆到两侧墙的**中点**上。
    ///
    /// 【为什么需要它 —— 2026-10-21 实测事故】
    /// 走廊兜底原来是"玩家前方 3 米"，一句校验都没有。玩家贴着墙触发时整排直接进了墙里：
    ///   node_r8l：射线实测两侧墙在 −0.059 / +0.073 m（墙厚 0.13），
    ///   而这条排面"需要半宽 1.535 m" ⇒ 两只敌人埋在墙里，其中一只连画面都出不去。
    ///
    /// 【为什么是"移到净空中点"，而不是"整体往旁边挪一点"】
    /// 排面在走廊里"居中"的唯一定义就是**两侧墙余量相等**。玩家站在哪儿不该影响它 ——
    /// 贴着墙走是常态，如果排面跟着玩家的 x 走，同一场战斗每次的取景都不一样。
    ///
    /// 【候选顺序】以玩家朝向为基准按 45° 一圈，**按夹角从小到大试**：
    /// 先保住"敌人出现在正前方"这条观感，正前方塞不下才退到侧后，最后才退到背后。
    /// 每个方向再试 3 个距离（设计值 / 近 0.6 / 远 0.6）——
    /// 因为挡路的往往是局部的东西（门框、立柱、长椅），换个深度就通了。
    /// </summary>
    /// <summary>
    /// 走廊轴向：从某点沿世界 X / Z 各量一次净空，取更长的那个轴，并指向更开阔的一侧。
    ///
    /// 【为什么用"世界轴"而不是玩家的前向】走廊是正交的（沿 X 或 Z 走），
    /// 而玩家朝向是连续的 —— 用它当方向输入，会把"任意角度"引进一个本来只有四个方向的布局。
    /// 这正是"转一下视角敌人就换位置"的根源。
    /// </summary>
    private Vector3 CorridorAxis(Vector3 at, Vector3 forward, Vector3 hint)
    {
        // 玩家可能刚被传送过：不同步就射线，拿到的是上一帧的碰撞体位置，轴会量错。
        Physics.SyncTransforms();

        float groundY = SnapToGround(at, 0f).y;
        Vector3 probe = new Vector3(at.x, groundY, at.z);

        float nx, px, nz, pz;
        MeasureRoomAlong(probe, Vector3.right, out nx, out px);
        MeasureRoomAlong(probe, Vector3.forward, out nz, out pz);

        float spanX = nx + px;
        float spanZ = nz + pz;

        // 【★ 轴由 hint 决定，不由射线决定 —— 2026-10-25 实测】
        // 日志：玩家 (0.78, 11.98)、横轴 (0,0,1) ⇒ 轴被判成了 ±X（垂直于走廊），
        // 整排于是沿走廊铺开、还被"挪到中点"推出 7.8 m。
        // 原因：场景的墙在 y+1.0 处**打不到碰撞体**（射线一路到 40 m 上限），
        // 两个方向都返回上限 ⇒ spanX == spanZ ⇒ `spanX >= spanZ` 兜底挑到 X。
        //
        // 所以轴向**不能靠射线猜**：用"玩家 → 节点"的主分量定（节点是沿走廊走到的地方），
        // 射线只在后面判"这条方向通不通、够不够宽"。
        // 【留 30% 余量再判，别用 >=】hint 是斜的（45°）时 |x| 与 |z| 几乎相等，
        // 用 >= 会随手挑到 X（垂直于走廊）。分不出高下时退回净空更大的那个轴：
        // 射线虽然量不到墙（都打上限），但这个兜底在本关卡里恰好指向走廊（Z）。
        float ax = Mathf.Abs(hint.x);
        float az = Mathf.Abs(hint.z);

        Vector3 axis = ax > az * 1.3f ? Vector3.right
                     : (az > ax * 1.3f ? Vector3.forward
                                       : (spanZ >= spanX ? Vector3.forward : Vector3.right));

        // 【符号必须跟随"前进方向"，不能取"更开阔的一侧"】
        // 走廊两头都是通的（40 m 对 40 m），取"更开阔"等于随机挑一头 ——
        // 玩家朝另一头走时，敌人就整排出现在背后（2026-10-23 实测）。
        // 用玩家朝向在该轴上的投影定符号：轴是**离散**的（只有 ±X / ±Z 两种可能），
        // 所以"同一段走廊、同一个前进方向"仍然得到同一个位置 —— 位置依然是稳定可复现的。
        // 先用"玩家 → 节点"定符号：节点是他走进去的地方，方向最可靠。
        // 节点几乎贴在脚下时（<0.5 m）再退回玩家朝向。
        Vector3 toNode = hint - at;
        toNode.y = 0f;
        if (toNode.sqrMagnitude > 0.25f)
        {
            float dn = Vector3.Dot(toNode, axis);
            if (Mathf.Abs(dn) > 0.001f) return dn > 0f ? axis : -axis;
        }

        float dot = Vector3.Dot(forward, axis);
        if (Mathf.Abs(dot) > 0.001f) return dot > 0f ? axis : -axis;

        // 恰好垂直于走廊（比如贴着墙横着站）：退回"更开阔的一侧"
        bool useX = spanX >= spanZ;
        return useX ? (px >= nx ? Vector3.right : Vector3.left)
                    : (pz >= nz ? Vector3.forward : Vector3.back);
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

    private Vector3 PickCorridorLine(Transform player, float requiredHalf,
                                     out Vector3 lateral, out string note, Vector3 hint)
    {
        float[] yaws = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        float[] dists = { enemySpawnDistance, enemySpawnDistance - 0.6f, enemySpawnDistance + 0.6f };

        // 【★ 2026-10-23 修正：方向来自**走廊**，不来自玩家朝向】
        //
        // 之前这里用的是 `player.forward`。后果：同一个节点，玩家面朝哪儿就摆哪儿 ——
        // 面朝墙时被判为"前方不通"、换到 135°，排面横轴随之变成对角线，
        // 敌人散到奇怪的位置、取景也跟着歪（用户截图：敌人名片贴在远处墙上）。
        //
        // 正确的输入是**地形**：从玩家位置沿世界 X / Z 各量一次净空，**长的那个就是走廊轴向**
        // （这条走廊 40 多米长、4 米宽，一眼分得出）。排面沿走廊轴放、横轴垂直于它 ——
        // 于是"同一个节点、同一段走廊"，不管玩家看哪儿，排面都落在同一个地方。
        //
        // 玩家朝向由**相机**去适配（见 FacePlayerToward）：视角本来就是"看哪里"的机制，
        // 让它去适应战场，而不是让战场去适应视角。
        Vector3 look = player.forward;
        look.y = 0f;
        if (look.sqrMagnitude < 0.0001f) look = Vector3.forward;
        look.Normalize();

        Vector3 forward = CorridorAxis(player.position, look, hint);

        float bestSpan = -1f;
        Vector3 bestCenter = player.position + forward * enemySpawnDistance;
        Vector3 bestLateral = Vector3.Cross(Vector3.up, forward).normalized;

        // 【★ 为什么必须先判"这条方向通不通" —— 2026-10-22 实测事故】
        // 第一版只校验"排面宽度方向"的净空，于是玩家**面朝墙**时彻底失效：
        // 排面的横轴这时与世界 Z 平行（走廊方向），量出来"两侧墙 −25 / +22 m，很宽"，
        // 判据通过 —— 可落点其实在墙外 3 米，两只敌人站在建筑外面的空地上。
        // 宽度够 ≠ 那个地方到得了。所以先用一条从玩家眼睛射向落点的射线把方向筛掉。
        Physics.SyncTransforms();
        Vector3 eye = new Vector3(player.position.x, player.position.y + 1.0f, player.position.z);

        // 有没有任何一条候选方向是"通的"。用来区分两种失败：
        //   全都不通   → 玩家被卡在角落里，得换落点策略；
        //   通但太窄   → 这块地放不下这排，得缩间距。
        bool anyOpenLine = false;

        for (int y = 0; y < yaws.Length; y++)
        {
            Vector3 dir = Quaternion.Euler(0f, yaws[y], 0f) * forward;
            Vector3 lat = Vector3.Cross(Vector3.up, dir).normalized;

            for (int d = 0; d < dists.Length; d++)
            {
                float dist = dists[d];

                // 玩家 → 落点 这条线上有东西（墙/柱/货架），这个方向就换掉。
                // 留 0.15 m 余量：落点贴着墙面时不该被判"撞墙"，但真正穿墙必须判出来。
                RaycastHit blockHit;
                if (Physics.Raycast(eye, dir, out blockHit, dist - 0.15f, ~0, QueryTriggerInteraction.Ignore))
                {
                    continue;          // 这个方向穿墙，换方向
                }

                anyOpenLine = true;    // 至少"玩家 → 这里"是通的

                Vector3 probe = player.position + dir * dist;
                float gy = SnapToGround(probe, 0f).y;

                float neg, pos;
                MeasureRoomAlong(new Vector3(probe.x, gy, probe.z), lat, out neg, out pos);

                float span = Mathf.Min(neg, pos);
                if (span > bestSpan)
                {
                    bestSpan = span;
                    bestLateral = lat;
                    bestCenter = probe;
                }

                if (span >= requiredHalf)
                {
                    // 两侧墙的中点：偏移量 = 两侧净空之差的一半（正 = 往该方向的正侧挪）
                    // 【夹取】净空是对称的（都打不到墙时 neg/pos 都是 40），
                    // 中点偏移会变成 0；但一旦只有一侧打到墙，mid 可以大到几十米 ——
                    // 实测就被推过 7.8 m。这里限制在 ±2 m：居中是为了不贴墙，不是为了搬家。
                    float mid = Mathf.Clamp((pos - neg) * 0.5f, -2f, 2f);
                    float netHalf = (neg + pos) * 0.5f;

                    lateral = lat;
                    note = "走廊排面（玩家前方 " + dists[d].ToString("0.00") + " m，"
                           + (Mathf.Abs(yaws[y]) < 0.01f ? "正前方" : "偏 " + yaws[y].ToString("0") + "°")
                           + "）：两侧墙 −" + neg.ToString("0.00") + " / +" + pos.ToString("0.00")
                           + " m，已挪到净空中点（偏移 " + mid.ToString("+0.00;-0.00") + " m），净半宽 "
                           + netHalf.ToString("0.00") + " m ≥ 需要 " + requiredHalf.ToString("0.00") + " m";

                    return new Vector3(probe.x + lat.x * mid, player.position.y, probe.z + lat.z * mid);
                }
            }
        }

        // 一个候选都不合格：退回"最好的一处"，并把失败原因连数字一起写清楚。
        // 【为什么要分两种说法】"方向被墙挡住"和"地方够宽但太窄"是两种不同的场地问题：
        // 前者该换落点/换朝向，后者该缩间距。混成一句话，看日志的人就不知道该改哪个。
        // 【为什么不静默】"敌人埋在墙里"在画面上只表现为"看起来怪"，报不出原因；
        // 而这条日志直接给出"需要多宽 / 最好只有多宽"，下一步该改什么一目了然。
        lateral = bestLateral;
        note = "走廊排面（玩家前方 " + enemySpawnDistance.ToString("0.00") + " m）：★ "
               + (anyOpenLine
                   ? "候选落点都太窄 —— 最好的一处净半宽只有 " + Mathf.Max(bestSpan, 0f).ToString("0.00")
                     + " m，而这条排面需要 " + requiredHalf.ToString("0.00") + " m"
                     + "（处理：缩 EnemySpacing，或给这块地单独配 CombatArena）"
                   : "8 个方向全被挡住 —— 玩家周围没有一条 3 m 的直线通路"
                     + "（处理：检查是否卡在墙角/道具后面）")
               + "；已退回设计值，排面可能插进墙里";

        return new Vector3(bestCenter.x, player.position.y, bestCenter.z);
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
