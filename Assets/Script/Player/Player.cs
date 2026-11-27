using UnityEngine;

/// <summary>
/// 角色宿主（L4）：拥有数据、能力与状态机，并把它们组装起来。
/// 它不做游戏判断，只负责"把东西建好、每帧驱动一次"。
///
/// 每帧三段式（顺序不能换）：
///   ① Motor.BeginFrame()  —— 清空登记，默认谁都不动（opt-in）
///   ② StateMachine.Tick() —— 当前状态登记本帧要做什么（Commit 安全点在末尾）
///   ③ Motor.Apply()       —— 合并重力，一次性提交位移
/// </summary>
public class Player : MonoBehaviour
{
    [Header("配置")]
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float gravity = -20f;
    [SerializeField] private float turnSpeed = 12f;

    public PlayerData Data { get; } = new PlayerData();
    public PlayerMotor Motor { get; } = new PlayerMotor();
    public Animator Anim { get; private set; }
    public CharacterController Controller { get; private set; }
    public PlayerStateMachine StateMachine { get; private set; }

    private void Awake()
    {
        Anim = GetComponentInChildren<Animator>();
        Controller = GetComponent<CharacterController>();
        StateMachine = new PlayerStateMachine();

        Motor.Bind(Controller, transform, gravity, turnSpeed);

        Data.MoveSpeed = moveSpeed;
        Data.FacingDir = transform.forward;

        if (Anim == null)
            Debug.LogWarning("[Player] 未找到 Animator，动画开关会被跳过。" +
                             "请在 Player 上挂 Animator 并指定 Controller。", this);

        if (Controller == null)
            Debug.LogError("[Player] 未找到 CharacterController，角色无法移动。", this);
    }

    private void Start()
    {
        // 顺序很重要：先注册全部状态，再 Initialize
        StateMachine.Register(new PlayerIdleState(this, StateMachine, "idle"));
        StateMachine.Register(new PlayerMoveState(this, StateMachine, "move"));
        StateMachine.Register(new PlayerCombatState(this, StateMachine, "combat"));
        StateMachine.Initialize(PlayerStateId.Idle);
    }

    private void Update()
    {
        Motor.BeginFrame();                 // ① 默认不动
        StateMachine.Tick();                // ② 状态登记本帧要做什么
        Motor.Apply(Time.deltaTime);        // ③ 一次性提交

        Data.IsGrounded = Motor.IsGrounded;
        Data.FacingDir = Motor.FacingDir;
    }

    /// <summary>
    /// 撞到了实体（挡板 / 墙）。第一个参数是被撞的碰撞体，第二个是墙面法线。
    ///
    /// 【为什么玩家层只上报、不判断"撞的是什么"】挡板属于地图节点（表现层），
    /// 而 Player 是 L1/L2 —— 让玩家层认识 NodeView 会把依赖方向反过来。
    /// 这里只负责说"我撞了一个东西、法线朝这"，由宿主决定要不要给反馈。
    /// </summary>
    public System.Action<Collider, Vector3> HitWall;

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        // 只报"侧面撞墙"。踩在地面上也是碰撞，但那是站立，不是撞。
        if (Mathf.Abs(hit.normal.y) > 0.6f) return;

        if (HitWall != null) HitWall(hit.collider, hit.normal);
    }

    /// <summary>
    /// 输入层唯一的写入口。每帧调用，包括松手时的 (0,0,0)。
    /// 只记录"玩家想往哪走"，不保证角色会走 —— 会不会走由当前状态决定。
    /// </summary>
    public void SetMoveIntent(Vector3 axis)
    {
        Data.MoveAxis = Vector3.ClampMagnitude(axis, 1f);
    }

    /// <summary>
    /// 进入战斗：由敌人检测 / 上层 GameMode 调用。
    /// 走旁路（不经转移表），因为触发源是战斗逻辑而不是玩家意图。
    /// </summary>
    public void EnterCombat()
    {
        Data.isFighting = true;
        StateMachine.Request(new StateRequest(PlayerStateId.Combat, "logic"));
    }

    /// <summary>退出战斗，回到待机。同样走旁路。</summary>
    public void ExitCombat()
    {
        Data.isFighting = false;
        StateMachine.Request(new StateRequest(PlayerStateId.Idle, "logic"));
    }
}
