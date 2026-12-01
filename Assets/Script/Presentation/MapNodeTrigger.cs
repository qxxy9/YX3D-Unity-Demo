// L4 表现层 · 地图节点触发器
//
// 本作的一个形态决定（用户 2026-10-12 明确）：
//   敌人节点**不提供"绕开"选项**。"去不去"是玩家用 WASD 走位决定的 ——
//   不走进触发半径就等于没去；走进去了就必须打。这跟杀戮尖塔的选路逻辑一致。
//
// 【S4】触发器现在服务两种节点，两者只差"走进半径后发哪个请求"：
//   敌人节点 → 请求进入战斗
//   事件节点 → 请求压入 CardChoice 模态（休息处 / 宝箱 / 问号都走这条）
// 所以仍然是同一个组件、同一套距离轮询，没有长出第二套触发逻辑。
//
// 为什么用距离轮询而不是 OnTriggerEnter：
//   CharacterController 不是 Rigidbody，触发器消息的触发条件（谁有刚体、谁在动）
//   是这个原型阶段最容易踩的坑；半径判定更直观，也不需要额外的 Collider/Rigidbody 配置。
//
// ————————————————————————————————————————————————————————
// 【S16 修：同帧两个节点一起发火，会让其中一个**永久哑掉**】
// ————————————————————————————————————————————————————————
// 用户实测报的问题。成因不在这个类，而在"安全点只认一个请求"这条既有机制：
//
//   ① 玩家站进两个半径的重叠区（旧布局：半径 2.0、两个节点只隔 2.4 米）；
//   ② 两个节点在同一帧各 Post 一个 ModeRequest；
//   ③ GameModeMachine.Commit 按优先级择优，**只取一个**，把信箱整个清空 ——
//      输掉的那个请求被**静默丢弃**，一句日志都没有；
//   ④ 但输的那个节点的本地状态已经改成"我发过火了"，于是它以后
//      走上去没反应、也不会消失。**看得见、踩不响**。
//
// 三道修，缺一道都不够：
//   ① **几何**：节点间距改为 > 2 × 半径（NodeLayout + 场景 Q 断言 + 宿主启动校验）。
//      这是真正的解法 —— 让"同时进两个半径"根本不成立。
//   ② **同帧只放一个**（下面 _lastFireFrame）：即使有人把节点摆错了，也不会再丢请求 ——
//      被挡下的那个是**在改状态之前**返回的，一点损失都没有，等模态关掉自然轮到自己。
//   ③ **不再"发火即永久锁死"**：改成"确认生效才记账"，而且记在 `RunContext` 里
//      （当年那个记账方法 `MarkNodeResolved` 早就写好了，S16 之前**全代码库没有一个人调它** ——
//      所以 `IsNodeResolved` 恒为 false，节点永远不会消失。现在它叫 `ResolveNode`）。
//
// 注意 ② 和 ③ 都不去猜"安全点把请求给了谁"：节点这一侧**分辨不出**谁赢了
// （输家也观察得到模态起来了）。这是刻意的 —— 节点不该知道安全点内部怎么裁决。
// 能分辨的那一件事是几何，所以它由 ① 承担。

// ————————————————————————————————————————————————————————
// 【S20：消耗变成"整排"的 —— 本类因此不再负责让立牌消失】
// ————————————————————————————————————————————————————————
// 用户要求："每一排有一个节点触发了，这一排就要消失"。
// 于是确认生效之后调的是 `RunContext.ResolveNode`，它会把**同排三个**一起记进
// 已消耗集合（排规则在编排层；"谁和谁同排"由内容层 NodeRowMath.RowIdsOf 给）。
//
// 立牌的淡出因此从本类挪走了：同排那两个**没被踩过**的节点只会在 Tick 开头
// 看到"我已消耗"然后退役，它们各自去播淡出就会变成"谁先发现谁先消失"——
// 一排放三个就散成三拍。现在统一由 GameFlowHost.SweepResolvedNodes 扫同一份集合，
// 天然是同一帧一起走。

using UnityEngine;
using Yx3d.Content;
using Yx3d.Orchestration;

public class MapNodeTrigger : MonoBehaviour
{
    public MapNodeKind Kind = MapNodeKind.Enemy;

    /// <summary>场景节点实例 id。用于"踩过一次就不再触发"（记在 RunContext 里）。</summary>
    public string NodeId;

    /// <summary>Kind = Enemy 时用：打哪场遭遇。</summary>
    public string EncounterId;

    /// <summary>Kind = Event 时用：用哪份事件定义（决定标题 / 描述 / 选项卡）。</summary>
    public string EventDefId;

    /// <summary>
    /// Kind = Enemy 时用：打赢这一场掉几件遗物（S25）。0 = 不掉。
    /// 数值不是这里定的 —— 它来自 MapNodeSpec.RewardRelicCount，本类只是原样转交。
    /// </summary>
    public int RewardRelicCount;

    /// <summary>
    /// 触发半径。默认值取自 NodeLayout —— 布局间距是按它算的，
    /// 在 Inspector 里改它等于改了"两个节点会不会重叠"这条前提，改完要重跑 verify.sh。
    /// </summary>
    public float Radius = NodeLayout.TriggerRadius;

    public Transform Target;

    /// <summary>
    /// 真正踏进一个节点时通知宿主（S113）。参数是节点种类与事件定义 id（非事件为 null）。
    ///
    /// 【为什么由这里上报，而不是宿主自己轮询】"踏进节点"只有一个时机，就是 Fire()。
    /// 宿主轮询节点状态得自己维护"这个进过没有"，那是第二份真相，迟早和 _posted 走岔。
    ///
    /// 【为什么不塞进 GameFlow / ModeRequest】那是编排层，它不该认识
    /// "哪种事件算篝火"这种内容语义。这里只负责说一声，判断留给宿主。
    /// </summary>
    public System.Action<MapNodeKind, string> Entered;

    /// <summary>
    /// 上一次发火的帧号。**静态**，因为"同帧只能有一个节点发火"本来就是
    /// 跨节点的一条约束 —— 每个实例各存一份没有任何意义。
    /// </summary>
    private static int _lastFireFrame = -1;

    private GameFlow _flow;
    private bool _posted;          // 已发出请求，正在等它生效
    private int _postedFrames;
    private bool _retired;         // 已消耗，不再工作（立牌在播淡出）

    /// <summary>揭晓演出进行中（S112）。期间不发请求，等它播完。</summary>
    private bool _revealing;
    private float _revealDoneAt;

    /// <summary>演出播完了、还欠一次"进这个节点"的请求（S112）。</summary>
    private bool _revealPending;

    /// <summary>
    /// 有几个节点正在播揭晓演出。宿主据此**锁住移动**。
    ///
    /// 【为什么必须锁】用户实测：触碰节点后要等 0.42 秒才进战斗，而这段时间还能走 ——
    /// 人已经走出去了、战斗才在身后弹出来，看起来就像"从节点上穿过去了"。
    /// 演出是"停下来看清它是什么"的一次停顿，不是边走边播的过场。
    ///
    /// 【为什么用静态计数而不是事件】宿主每帧都在算 MovementLocked，
    /// 读一个 bool 比维护订阅/退订（还要防场景切换泄漏）简单得多。
    /// </summary>
    private static int _revealingCount;

    public static bool AnyRevealing { get { return _revealingCount > 0; } }

    /// <summary>
    /// 请求发出后等几帧还没生效就重新武装。
    /// 【为什么要有这个】请求有极小概率被更高优先级的请求挤掉（安全点只认一个）。
    /// 没有这个兜底，节点会永远卡在"发过了"的状态里 —— 又是一次静默哑掉。
    /// 正常情况下 1~2 帧就够（安全点每帧一次）。
    /// </summary>
    private const int PostConfirmFrames = 8;

    public void ConfigureEnemy(GameFlow flow, Transform target, string nodeId, string encounterId, float radius,
                               int rewardRelicCount = 0)
    {
        ConfigureCombat(flow, target, nodeId, encounterId, radius, rewardRelicCount, MapNodeKind.Enemy);
    }

    /// <summary>
    /// 战斗类节点（S61）：普通敌人 / 精英 / boss **只有种类不同，行为完全一样** ——
    /// 都是"走进去就进战斗"。种类留在这里的用途只有一个：日志与排查时能看出踩的是什么。
    ///
    /// 【为什么不给精英/boss 各写一个 Configure 方法】那会是三份一模一样的赋值。
    /// 反过来，也不能让它们落进 Tick 的 else 分支 —— 见下面那段注释。
    /// </summary>
    public void ConfigureCombat(GameFlow flow, Transform target, string nodeId, string encounterId, float radius,
                                int rewardRelicCount, MapNodeKind kind)
    {
        _flow = flow;
        Target = target;
        Kind = kind;
        NodeId = nodeId;
        EncounterId = encounterId;
        RewardRelicCount = rewardRelicCount;
        Radius = radius;
    }

    /// <summary>
    /// 商店节点（S31）。和事件的区别**只在进去之后推哪个模态**，
    /// 所以配置项几乎一样 —— 没有 EventDefId 而已（货是进店时现组的）。
    ///
    /// 【为什么必须有这个方法】没有它，创建触发器的那个 if/else 会把 Shop 落到
    /// "配成敌人"的分支上：玩家踩商店 → 进战斗。2026-10-22 真机就是这么表现的
    /// （"绿色的节点碰了却出敌人"）。类型枚举加了值，**每一处按枚举分叉的地方都要跟**。
    /// </summary>
    public void ConfigureShop(GameFlow flow, Transform target, string nodeId, float radius)
    {
        _flow = flow;
        Target = target;
        Kind = MapNodeKind.Shop;
        NodeId = nodeId;
        EventDefId = null;
        Radius = radius;
    }

    public void ConfigureEvent(GameFlow flow, Transform target, string nodeId, string eventDefId, float radius)
    {
        _flow = flow;
        Target = target;
        Kind = MapNodeKind.Event;
        NodeId = nodeId;
        EventDefId = eventDefId;
        Radius = radius;
    }

    /// <summary>
    /// 禁行节点（×）**不该走到这里** —— 它由 GameFlowHost.SpawnNode 直接返回，
    /// 根本不装触发器。这条护栏是给"以后有人手滑给它挂上"用的：
    /// 一旦挂上，它会走下面那个 else 分支当成敌人节点去请求战斗 —— 那场面很难查。
    ///
    /// 放在 Update 里而不是 Awake：Awake 在 AddComponent 那一刻就跑，
    /// 那时 Kind 还是默认的 Enemy，检查永远不成立（假护栏）。
    /// </summary>
    private void Update()
    {
        if (Kind == MapNodeKind.Blocked)
        {
            Debug.LogError("[MapNodeTrigger] 禁行节点 " + NodeId
                           + " 身上挂了触发器 —— 它不该触发任何东西。已自动停用。", this);
            enabled = false;
            return;
        }

        Tick();
    }

    private void Tick()
    {
        if (_flow == null) return;

        // ——— 已消耗：交给立牌播淡出，自己不再工作 ———
        if (_retired) return;

        // ——— 揭晓演出进行中：等它播完再发请求（S112）———
        // 这 0.42 秒是玩家唯一一次"看清这块碑是什么"的机会 ——
        // 播完立刻进战斗/事件，画面就被面板或战场盖住了。
        if (_revealing)
        {
            if (Time.time < _revealDoneAt) return;
            _revealing = false;
            _revealingCount = Mathf.Max(0, _revealingCount - 1);

            // 【★ 演完不能再判半径】演出要 0.42 秒，玩家边走边看早就走出触发圈了。
            // 第一版演完又回头判了一次距离，于是变成"演了、没进、节点从此哑掉"——
            // 用户实测"我从一个节点上穿过去了"就是它。
            // 现在只记一笔"欠一次请求"，交给下面的待发分支发（那里不再看距离）。
            _revealPending = true;
        }

        if (_flow.Run.IsNodeResolved(NodeId))
        {
            Retire();
            return;
        }

        // ——— 请求已发出：核对它有没有真的生效 ———
        if (_posted)
        {
            if (TookEffect())
            {
                // 消耗**这一整排**（排规则在 RunContext.ResolveNode 里，不是在这里）。
                // 同排另外两个的触发器会在各自的 Tick 开头看到"已消耗"，自己退役。
                // S16 之前全代码库没有一个人调过记账方法 —— 所以节点永远不会消失。
                _flow.Run.ResolveNode(NodeId);
                Retire();
                return;
            }

            _postedFrames++;
            if (_postedFrames > PostConfirmFrames)
            {
                Debug.LogWarning("[MapNodeTrigger] 节点 " + NodeId
                                 + " 发请求后 " + PostConfirmFrames
                                 + " 帧仍未生效 —— 多半是被同帧更高优先级的请求挤掉了。已重新武装。");
                _posted = false;
                _postedFrames = 0;
            }
            return;
        }

        // ——— 待发状态 ———

        // 只在探索态、且没有模态压着的时候才触发 —— 战斗中 / 正看卡牌时路过不该再触发
        if (_flow.Modes.CurrentId != GameModeId.Exploration) return;
        if (_flow.Modes.HasModal) return;

        // 同帧只允许一个节点发火。**必须放在改任何状态之前** ——
        // 被挡下的节点因此毫无损失，等赢家的模态关掉就轮到自己（先 A 后 B，而不是同时）。
        if (_lastFireFrame == Time.frameCount) return;

        // ——— 演出欠下的那次请求（S112）———
        // 不判距离：玩家已经"决定走进去"了，演出期间走出去也算数。
        if (_revealPending)
        {
            _revealPending = false;
            Fire();
            return;
        }

        Vector3 delta = transform.position - Target.position;
        delta.y = 0f;

        // ——— 判定形状：横排用矩形，单排用圆（S112 修）———
        //
        // 【为什么横排不能用圆】圆半径是"槽距 ÷ 2 × 0.9"（防止相邻两圆重叠），
        // 于是相邻两块碑之间必然留 1.30 − 2×0.585 = 0.13 m 的空当。
        // 之前把这条空当当成"比玩家宽 0.56 还窄，走不过去"——那是拿**身体宽度**去比
        // 一个**点距离**判定，结论不成立：玩家中心正好从 x=±0.65 走过去时，
        // 到两边都在 0.585 之外，一块都不触发。用户录像里"穿过一个节点"就是这个。
        //
        // 横向容差取 Radius ÷ RadiusSafety = 槽距的一半（0.65），相邻两块正好接触，
        // 整排无缝；纵向仍用半径。接触线上两块都满足——同帧只发一个（_lastFireFrame），
        // 另一个下一帧会因为"已经进战斗"被挡住，不会连进两场。
        if (Radius < NodeLayout.TriggerRadius - 0.001f)
        {
            float lateralLimit = Radius / NodeRowMath.RadiusSafety;

            if (Mathf.Abs(delta.x) > lateralLimit || Mathf.Abs(delta.z) > Radius) return;
        }
        else
        {
            if (delta.sqrMagnitude > Radius * Radius) return;
        }

        // ——— 夜里是"未知碑"：先揭晓，再发请求（S112）———
        // 白天（或已经揭晓过）这里什么都不做，走原来的即时触发。
        NodeView view = GetComponent<NodeView>();
        if (view != null && !view.IsRevealed)
        {
            view.PlayReveal();
            _revealing = true;
            _revealingCount++;
            _revealDoneAt = Time.time + NodeView.RevealSeconds;
            return;      // 不占 _lastFireFrame：这一刻还没"发火"
        }

        Fire();
    }

    /// <summary>
    /// 真正发出"我要进这个节点"的请求（S112 抽出来，因为现在有两个调用点：
    /// 即时触发，和揭晓演出播完之后）。
    /// </summary>
    private void Fire()
    {
        // 【必须在 Post 之前】战斗节点会在这里立刻存盘（CombatNodeEntering），
        // 而"踏进这一下"的代价应当已经落账 —— 否则玩家在加载画面强关程序，
        // 重进后会发现代价没扣（或者更糟：读档后重进同一场又扣一次）。
        if (Entered != null) Entered(Kind, EventDefId);

        _lastFireFrame = Time.frameCount;
        _posted = true;
        _postedFrames = 0;

        // 只发请求，不做任何切换动作 —— 切换由模式机在安全点处理。
        if (Kind == MapNodeKind.Shop)
        {
            // 商店：一个**场景**，不是一次选择 —— 所以推的是自己的模态，不是 CardChoice。
            _flow.Modes.Post(ModeRequest.PushModal(
                ModalId.Shop,
                "shop",
                ModePriority.MapNode,
                PrototypeContent.BuildShopPayload(_flow.Library, PrototypeContent.BuildPools(),
                                                  _flow.Run.Rng)));

            Debug.Log("[MapNodeTrigger] 走进商店节点 " + NodeId);
        }
        else if (Kind == MapNodeKind.Event)
        {
            _flow.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice,
                "node",
                ModePriority.MapNode,
                CardChoicePayload.FromEventNode(NodeId, EventDefId)));

            Debug.Log("[MapNodeTrigger] 走进事件节点 " + NodeId + "（定义：" + EventDefId + "）");
        }
        else if (MapNodeSpec.IsCombat(Kind))
        {
            // 这一场给多少金币 **在进战斗之前**定下来：数量取决于节点层级与敌型，
            // 而这两样只有触发的时候知道（战斗结束时手里只剩一个已结束的 CombatState）。
            _flow.Run.CombatGoldReward = PrototypeContent.GoldFor(EncounterId, _flow.Run.Act);

            // 存档点（S66）：**先落盘、再进战斗**。顺序不能反 ——
            // 反过来的话，如果玩家在战斗第一帧就关掉程序，档里会是"没有待打节点"，
            // 下次进来他就站在走廊里，而这一排其实还没打（节点也没被消耗）。
            // 把"我正压在这个节点上"先写进去，重进才能从头打这一场。
            if (_flow.CombatNodeEntering != null) _flow.CombatNodeEntering(NodeId, EncounterId);

            _flow.Modes.Post(ModeRequest.EnterMode(
                GameModeId.Combat,
                "node",
                ModePriority.MapNode,
                new CombatEntryPayload(NodeId, EncounterId, RewardRelicCount,
                                       Kind == MapNodeKind.Boss)));

            Debug.Log("[MapNodeTrigger] 走进" + KindName(Kind) + "节点 " + NodeId
                      + "，已请求进入战斗（遭遇：" + EncounterId
                      + (RewardRelicCount > 0 ? "，胜利掉 " + RewardRelicCount + " 件遗物" : "") + "）");
        }
        else
        {
            // 【★ 兜底必须报错，不能"默认当成敌人"】
            // 加了新种类而这里没跟上时，最坏的结果不是"没反应"，而是"踩商店进了战斗"
            // （2026-10-22 真机发生过）。所以这里宁可吵，也不猜。
            Debug.LogError("[MapNodeTrigger] 未处理的节点类型 " + Kind + "（节点 " + NodeId + "）");
        }
    }

    private void OnDisable()
    {
        // 演出没播完就被收起（切场景 / 整排消耗）：把计数还回去，
        // 否则移动会被一个已经不存在的节点永久锁住。
        if (_revealing)
        {
            _revealing = false;
            _revealingCount = Mathf.Max(0, _revealingCount - 1);
        }
    }

    /// <summary>日志用的中文种类名。只服务于可读性，不参与任何判断。</summary>
    private static string KindName(MapNodeKind kind)
    {
        if (kind == MapNodeKind.Elite) return "精英";
        if (kind == MapNodeKind.Boss) return "boss";
        if (kind == MapNodeKind.Event) return "事件";
        if (kind == MapNodeKind.Shop) return "商店";
        return "战斗";
    }

    /// <summary>
    /// 请求是不是真的起作用了：已经离开探索态（进战斗 或 模态压上来了）。
    /// </summary>
    private bool TookEffect()
    {
        return _flow.Modes.CurrentId != GameModeId.Exploration || _flow.Modes.HasModal;
    }

    /// <summary>
    /// 退役：自己不再工作。
    ///
    /// 【★ 2026-10-17 起它不再负责"让立牌消失"】
    /// 消失这件事挪到了 GameFlowHost 的清扫里（见 SweepResolvedNodes）。
    /// 原因是"整排一起消失"：同排三个里有两个是**没被踩过**的，
    /// 它们的触发器只会在 Tick 开头发现"我已消耗"然后走到这里 ——
    /// 让每个触发器各自去播淡出，就会变成"谁先发现谁先消失"，
    /// 一排放三个就散成三拍。清扫扫的是"已消耗集合"，天然是同一帧一起走。
    ///
    /// 这里刻意**不用 SetActive(false)**：那会跳过淡出，节点"啪"一下没了，
    /// 而旁边两个还在慢慢淡 —— 又是散的。
    /// </summary>
    private void Retire()
    {
        _retired = true;
        enabled = false;
    }
}
