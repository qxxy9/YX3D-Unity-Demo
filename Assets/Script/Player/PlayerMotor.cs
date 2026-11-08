using UnityEngine;

/// <summary>
/// 移动能力层（L1），只提供"动词"，不自己每帧决定做什么。
///
/// 关键约定 —— opt-in：
///   每帧开头 BeginFrame() 把"本帧想走的速度"清零，
///   谁想动谁用 SetMoveVelocity() 登记，帧末 Apply() 一次性提交。
///   没有任何状态登记 = 速度 0 = 角色站住。
///
/// 于是"战斗中不能走""眩晕时不能走"不需要任何 if ——
/// 那个状态不去登记速度即可。判据 = 加一个动作后已有状态类不需要改（增声明，不是加判断）。
///
/// 转向同样是 opt-in（2026-10-12 改）：
///   原来只要登记了速度就无条件朝移动方向转 —— 那是第三人称的做法。
///   第一人称下按 A 侧移会让身体左转，与"身体朝向 = 相机 yaw"直接打架。
///   所以转向也改成登记制：SetFacing(quat)。不登记 = 不转。
///
/// 不认识 PlayerData —— 数据是意图、登记是权限，两者不同，见 10-动作归属与Motor降级.md。
/// </summary>
public class PlayerMotor
{
    private CharacterController _controller;
    private Transform _self;
    private float _gravity;
    private float _turnSpeed;

    private Vector3 _planarVelocity;      // 本帧水平速度，由状态登记
    private bool _registered;             // 本帧是否有人登记过速度
    private float _verticalVelocity;      // 重力累积，跨帧保留

    private Quaternion _facing;           // 本帧要转到的朝向，由状态登记
    private bool _facingRegistered;       // 本帧是否有人登记过朝向

    /// <summary>最近一帧 Move 之后的着地结果，由 Player 同步进 PlayerData.IsGrounded。</summary>
    public bool IsGrounded { get; private set; }

    /// <summary>当前朝向。只在有人登记朝向时才更新，停止时保留上一次值。</summary>
    public Vector3 FacingDir { get; private set; }

    public void Bind(CharacterController controller, Transform self, float gravity, float turnSpeed)
    {
        _controller = controller;
        _self = self;
        _gravity = gravity;
        _turnSpeed = turnSpeed;
        FacingDir = self != null ? self.forward : Vector3.forward;
    }

    /// <summary>每帧开头调用，清掉上一帧的登记。没人重新登记的就是不做。</summary>
    public void BeginFrame()
    {
        _planarVelocity = Vector3.zero;
        _registered = false;
        _facingRegistered = false;
    }

    /// <summary>
    /// 状态登记本帧想要的水平速度（世界空间，y 分量会被忽略）。
    /// 不调用就是不动 —— 这是全局"禁止移动"机制的唯一实现。
    /// </summary>
    public void SetMoveVelocity(Vector3 planar)
    {
        _planarVelocity = planar;
        _registered = true;
    }

    /// <summary>
    /// 状态登记本帧想要的身体朝向。不登记 = 不转向（保持上一帧朝向）。
    /// 第一人称下由 PlayerGroundState 统一登记成"相机的 yaw"。
    /// </summary>
    public void SetFacing(Quaternion facing)
    {
        _facing = facing;
        _facingRegistered = true;
    }

    /// <summary>
    /// 帧末统一提交：合并重力与转向，一帧只做一次 controller.Move。
    /// 多次 Move 会重复做碰撞检测，既浪费又可能因为穿透检测产生抖动。
    /// </summary>
    public void Apply(float deltaTime)
    {
        if (_controller == null) return;

        bool grounded = _controller.isGrounded;

        // 重力与贴地是物理约束，不属于角色动作，任何状态都门不住它 —— 跳跃/受击/被控都要往下掉。
        // 着地时给一个小的向下速度做吸附，否则下坡时角色会飘。
        if (grounded && _verticalVelocity < 0f)
            _verticalVelocity = -2f;

        _verticalVelocity += _gravity * deltaTime;

        Vector3 velocity = _planarVelocity;
        velocity.y = _verticalVelocity;

        _controller.Move(velocity * deltaTime);

        // Move 之后 isGrounded 才是本帧的真实值
        IsGrounded = _controller.isGrounded;

        // 转向只在本帧有人登记时发生（opt-in）
        if (_facingRegistered && _self != null)
        {
            _self.rotation = Quaternion.Slerp(_self.rotation, _facing, _turnSpeed * deltaTime);
            FacingDir = _facing * Vector3.forward;
        }
    }
}
