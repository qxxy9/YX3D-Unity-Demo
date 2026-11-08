using UnityEngine;

/// <summary>
/// 角色运行时数据（L0）。
///
/// 注意：必须是普通类，不能做成 ScriptableObject ——
/// 运行时改 SO 字段会永久落盘，退出 Play 模式后值还在，是 Unity 的经典坑。
/// </summary>
public class PlayerData
{
    /// <summary>本帧摇杆输入，已钳制到长度 1，松手时为 (0,0,0)。</summary>
    public Vector3 MoveAxis { get; set; }

    /// <summary>朝向。停止输入时保留上一次朝向，角色不会突然转正。</summary>
    public Vector3 FacingDir { get; set; }

    /// <summary>移动速度（配置值）。由 Player 在 Start 灌入，运行时不参与"是否在移动"的判断。</summary>
    public float MoveSpeed { get; set; }

    /// <summary>是否着地。由 PlayerMotor 每帧写入。</summary>
    public bool IsGrounded { get; set; }

    /// <summary>是否有移动意图。判"该不该动"一律看这个，不要看 MoveSpeed。</summary>
    public bool HasMoveInput => MoveAxis.sqrMagnitude > 0.0001f;

    /// <summary>
    /// 相机水平角（度）。由 PlayerInputReader 写，CameraController 与角色朝向读。
    /// 放这里而不是放相机自己身上，是为了让「表现层只读数据」这条规则成立 ——
    /// 相机只读 PlayerData，不反向写。
    /// </summary>
    public float CameraYaw { get; set; }

    /// <summary>相机俯仰角（度），钳制在 ±80°。同样由输入层写。</summary>
    public float CameraPitch { get; set; }

    /// <summary>
    /// 移动锁。模态层（如卡牌选择面板弹出时）把它置 true，输入层轮询到就把意图清零。
    /// 用"轮询一个 bool"而不是"发事件通知" —— 少一条通知链就少一处顺序不确定。
    /// </summary>
    public bool MovementLocked { get; set; }

    /// <summary>
    /// 视角锁。战斗与卡牌选择期间置 true —— 输入层不再把鼠标位移写进 CameraYaw/Pitch，
    /// 相机改由表现层接管（战斗时平滑转向敌人）。
    ///
    /// 【为什么和 MovementLocked 分开】目前两者同源（都是 GameFlow.ShouldLockMovement），
    /// 但语义不同："能走但不能转视角"（过场演出）与"能转视角但不能走"（被束缚）
    /// 都是真实存在的组合。合成一个字段，将来一定会为了其中一种情况回来拆它。
    ///
    /// 【它解决的具体问题】玩家点下方的手牌时鼠标要往下扫，如果不锁视角，
    /// 画面会跟着一路往下翻 —— 一边打牌一边还得把镜头抬回来找敌人。
    /// </summary>
    public bool LookLocked { get; set; }

    public bool isFighting { get; set; }

}
