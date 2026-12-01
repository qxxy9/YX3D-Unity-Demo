using UnityEngine;

/// <summary>
/// 输入后端（L5）—— 全工程唯一允许出现 UnityEngine.Input 的地方。
/// 只负责"把原始输入加工成意图"，不判断该不该进某个状态。
///
/// 一次性输入（跳/攻击/翻滚）将来也应加在这里，走缓冲 + TryConsume，
/// 禁止裸 GetButtonDown 散落到各个状态类里。
/// </summary>
public class PlayerInputReader : MonoBehaviour
{
    [Header("视角")]
    // ——— 鼠标灵敏度（S131）———
    //
    // 【为什么从 SerializeField 改成 PlayerPrefs】原来它只能在 Inspector 里调，
    // 玩家拿到成品之后完全没办法 —— 而第一人称的灵敏度不合手是"玩不下去"级别的问题
    // （有人会晕 3D），不是锦上添花。
    //
    // 【为什么不用实例字段】暂停菜单要在运行时改它，而且改完要跨场景保留。
    // 静态属性 + PlayerPrefs 一次解决两件事。
    private const string SensitivityKey = "yx3d.mouse.sensitivity";
    public const float MinSensitivity = 0.5f;
    public const float MaxSensitivity = 6f;
    private const float DefaultSensitivity = 2.2f;

    private static float _sensitivity = -1f;

    public static float Sensitivity
    {
        get
        {
            if (_sensitivity < 0f)
                _sensitivity = PlayerPrefs.GetFloat(SensitivityKey, DefaultSensitivity);
            return _sensitivity;
        }
        set
        {
            _sensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
            PlayerPrefs.SetFloat(SensitivityKey, _sensitivity);
        }
    }

    /// <summary>
    /// 必须按住鼠标左键才转视角（2026-10-13 用户定稿）。
    ///
    /// 【为什么本作要这样】鼠标在本作里同时是"看"和"点牌"两个工具：
    /// 手牌在屏幕下方，若视角始终跟着鼠标，玩家把鼠标移下去点牌时画面就一路往下翻。
    /// 改成按住左键才转，鼠标平时是自由的 —— 可以随手划过卡牌而不带动画面。
    /// 想改回"鼠标始终转视角"就把这个开关关掉。
    /// </summary>
    [SerializeField] private bool lookOnlyWhileHoldingMouse = true;

    /// <summary>
    /// 进入 Play 的头几帧不读鼠标，并把俯仰角按到平视。
    ///
    /// 【为什么需要】编辑器里点 Play 的那一刻鼠标往往还在动（也可能刚切进 Game 视图），
    /// Unity 会把这段位移算进头一两帧的 Mouse X/Y 增量里 —— 结果一开局镜头就是歪的
    /// （2026-10-13 用户反馈"开始游戏时必须是平视"）。初始角度本身是 0，
    /// 唯一能把它顶歪的就是这个开局尖峰，所以这里两头都堵：不读 + 复位。
    ///
    /// 只影响开头几帧，之后每帧照常，正常操作感觉不到。
    /// 用自增计数而不是 Time.frameCount —— 后者在编辑器里的起始值不保证是 0。
    /// </summary>
    private const int LookWarmupFrames = 3;

    // ———————————————————————————————————————————— UI 键
    //
    // 【为什么 UI 快捷键也放在这个文件】因为铁律是"全工程只有这里允许读 UnityEngine.Input"，
    // 而"打开查看面板"也是玩家输入。放在别处就得再开一个读 Input 的文件，铁律当场破。
    //
    // 【本类只抛"玩家按了键"，不知道面板存不存在、是开是关】那个判断在表现层（宿主订阅后调 Toggle）。
    // 输入层一旦开始关心 UI 状态，就又变成两个事实来源了。
    //
    // 【键位为什么不是 D / B】WASD 是移动键 —— 用 D 会导致"往右走时顺手弹出面板"。
    // Tab 与移动/视角都不冲突（很多同类游戏也用它看牌组/背包）。
    // 两个键都是 SerializeField，想换在 Inspector 改即可，不用动代码。

    [Header("UI 键")]
    [Tooltip("打开 / 关闭「查看牌组」面板。避免用 WASD —— 那是移动键。")]
    [SerializeField] private KeyCode deckToggleKey = KeyCode.Tab;

    [Tooltip("关闭「查看牌组」面板。")]
    // 【S130 改：不再用 Esc】Esc 现在是全局暂停键。
    // 两个 Update 都监听 Esc 时，谁先跑不确定 —— 会出现"关掉牌组的同时弹出暂停菜单"。
    // 牌组本来就是 Tab 一键开关（OnDeckToggleRequested 内部判断 IsOpen），
    // 所以 Esc 这一路收回去，统一由 GameFlowHost 按"最上层先关"的顺序处理。
    [SerializeField] private KeyCode deckCloseKey = KeyCode.None;

    /// <summary>玩家按下了"开关查看面板"。只上报，不判断。为 null 时静默丢弃。</summary>
    public System.Action DeckToggleRequested;

    /// <summary>玩家按下了"关掉面板"。</summary>
    public System.Action DeckCloseRequested;

    private Player _player;
    private int _framesSeen;

    private void Awake()
    {
        _player = GetComponent<Player>();
    }

    private void Update()
    {
        if (_player == null) return;

        PlayerData data = _player.Data;

        // ——— UI 键 ———
        //
        // ⚠ 位置很关键：**必须放在下面那处 MovementLocked 提前 return 之前**。
        // 面板打开时 MovementLocked 为真，那段会直接 return —— 把这段放到后面
        // 就等于"面板一打开，开关就再也按不动了"，只能靠鼠标去点关闭按钮逃出来。
        // （2026-10-14 写这段时特意先确认了这条路径。）
        if (Input.GetKeyDown(deckToggleKey) && DeckToggleRequested != null) DeckToggleRequested();
        if (Input.GetKeyDown(deckCloseKey) && DeckCloseRequested != null) DeckCloseRequested();

        bool lookReady = ++_framesSeen > LookWarmupFrames;
        if (!lookReady) data.CameraPitch = 0f;          // 开局几帧钉死平视

        // ——— 视角 ———
        // 只有这一个文件读输入，所以鼠标也必须在这里读，读到的结果写进 PlayerData。
        // 相机那边只读不写，表现层只读这条规则才成立。
        //
        // LookLocked 期间不读鼠标：此时朝向由表现层接管（战斗时盯着敌人）
        // 或玩家正在拖卡（拖拽时禁转，否则"按住左键拖牌"会顺手把镜头甩走）。
        bool holding = !lookOnlyWhileHoldingMouse || Input.GetMouseButton(0);

        if (!data.LookLocked && lookReady && holding)
        {
            data.CameraYaw += Input.GetAxis("Mouse X") * Sensitivity;
            data.CameraPitch = Mathf.Clamp(
                data.CameraPitch - Input.GetAxis("Mouse Y") * Sensitivity,
                -80f, 80f);
        }

        // ——— 移动锁 ———
        // 模态层（卡牌选择面板）把 MovementLocked 置 true 时：
        //   ① 意图清零 → MoveState 算出来的速度是 0 → 站住（opt-in 机制自动生效）
        //   ② 直接 return，连 Intent 都不发 → 不做无意义的状态转移请求
        // 刻意不用 StateMachine.InputEnabled 那条闸门：一个动作用一个机制就够，
        // 两套并行会变成两个事实来源。InputEnabled 保留给将来"整段禁用输入"的场合。
        if (data.MovementLocked)
        {
            _player.SetMoveIntent(Vector3.zero);
            return;
        }

        Vector3 axis = new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));

        // 每帧无条件写（含零值）—— 这是"意图"，不是命令。
        // 松手时要写 0，否则会保留上一次的方向导致"粘键"。
        _player.SetMoveIntent(axis);

        // 意图不直接指定目标状态，上层不负责转移表匹配；
        // 冲突谁赢由目标状态的 Priority 决定，这里都不管。
        _player.StateMachine.RequestIntent(
            data.HasMoveInput ? IntentId.Move : IntentId.Idle, "input");
    }
}
