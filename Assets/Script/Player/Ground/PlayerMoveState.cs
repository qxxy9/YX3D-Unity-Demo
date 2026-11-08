using UnityEngine;

/// <summary>
/// 移动：唯一要做的就是把"我要以多快的速度往哪走"告诉 Motor。
/// 位移物理本身在 Motor 里，不在这里 —— 所以空中状态将来可以复用同一份。
///
/// 脚步声、移动粒子、冲刺消耗等"只有移动时才发生的事"写在这里。
/// </summary>
public class PlayerMoveState : PlayerGroundState
{
    public PlayerMoveState(Player _player, PlayerStateMachine _stateMachine, string _animBoolName)
        : base(_player, _stateMachine, PlayerStateId.Move, _animBoolName)
    {
    }

    /// <summary>
    /// 相机相对移动：按 W 是"往视线正前方走"，不是"往世界 +Z 走"。
    /// 这是第一人称的必要条件 —— 否则转过头以后 WASD 的方向就错了。
    /// 只取 yaw，不带 pitch：抬头时不能往天上走。
    /// </summary>
    protected override Vector3 PlanarVelocity
    {
        get
        {
            Quaternion yawOnly = Quaternion.Euler(0f, player.Data.CameraYaw, 0f);
            return yawOnly * player.Data.MoveAxis * player.Data.MoveSpeed;
        }
    }
}
