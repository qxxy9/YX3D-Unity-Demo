using UnityEngine;

/// <summary>
/// 移动能力层（L1）：只提供"动词"，不自己每帧决定做什么。
///
/// 关键约定 —— opt-in：
///   每帧开头 BeginFrame() 把"本帧想走的速度"清零，
///   谁想动谁调 SetMoveVelocity() 登记，帧末 Apply() 一次性提交。
///   没有任何状态登记 = 速度 0 = 角色站住。
///
/// 于是"战斗中不能走""眩晕时不能走"不需要任何 if ——
/// 那个状态不去登记速度即可。门控 = 有没有人声明要动，而不是条件排除。
///
/// 不认识 PlayerData、不读输入意图：意图归数据层，权限归状态层，这里只管物理。
/// </summary>
public class PlayerMotor
{
    private CharacterController _controller;
    private Transform _self;
    private float _gravity;
    private float _turnSpeed;

    private Vector3 _planarVelocity;      // 本帧水平速度，由状态登记
    private bool _registered;             // 本帧是否有人登记
    private float _verticalVelocity;      // 重力累积，跨帧保留

    /// <summary>上一帧 Move 之后的着地结果。由 Player 同步给 PlayerData.IsGrounded。</summary>
    public bool IsGrounded { get; private set; }

    /// <summary>当前朝向。只有真的移动过才会更新，静止时保留上一次朝向。</summary>
    public Vector3 FacingDir { get; private set; }

    public void Bind(CharacterController controller, Transform self, float gravity, float turnSpeed)
    {
        _controller = controller;
        _self = self;
        _gravity = gravity;
        _turnSpeed = turnSpeed;
        FacingDir = self != null ? self.forward : Vector3.forward;
    }

    /// <summary>每帧开头调用：清空上一帧的登记。没被重新登记的就是不动。</summary>
    public void BeginFrame()
    {
        _planarVelocity = Vector3.zero;
        _registered = false;
    }

    /// <summary>
    /// 状态登记本帧想要的水平速度（世界空间，y 分量会被忽略）。
    /// 不调用就是不动 —— 这是全部"禁止移动"机制的唯一实现。
    /// </summary>
    public void SetMoveVelocity(Vector3 planar)
    {
        _planarVelocity = planar;
        _registered = true;
    }

    /// <summary>
    /// 帧末统一提交：合并重力、转向，一帧只调一次 controller.Move
    /// （多次 Move 会重复做碰撞求解，既耗性能又容易引起抖动）。
    /// </summary>
    public void Apply(float deltaTime)
    {
        if (_controller == null) return;

        bool grounded = _controller.isGrounded;

        // 重力属于物理约束，不受任何状态门控 —— 空中/地面/受击/战斗都要下落。
        // 着地时给一个小的向下速度贴地，避免下坡时角色弹起。
        if (grounded && _verticalVelocity < 0f)
            _verticalVelocity = -2f;

        _verticalVelocity += _gravity * deltaTime;

        Vector3 velocity = _planarVelocity;
        velocity.y = _verticalVelocity;

        _controller.Move(velocity * deltaTime);

        // Move 之后 isGrounded 才是本帧的真实值
        IsGrounded = _controller.isGrounded;

        // 朝向：只有本帧真的登记了非零速度才转向
        if (_registered && _planarVelocity.sqrMagnitude > 0.0001f)
        {
            Vector3 dir = _planarVelocity.normalized;
            FacingDir = dir;

            Quaternion target = Quaternion.LookRotation(dir);
            _self.rotation = Quaternion.Slerp(_self.rotation, target, _turnSpeed * deltaTime);
        }
    }
}
