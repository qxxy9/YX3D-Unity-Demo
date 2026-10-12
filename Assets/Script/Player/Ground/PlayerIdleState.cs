/// <summary>
/// 待机：只负责动画开关。
/// 不覆写 PlanarVelocity = 本帧水平速度为零 = 不动。
/// 注意这里没有"停止移动"的代码 —— 不动是 Motor.BeginFrame() 之后的默认状态。
/// </summary>
public class PlayerIdleState : PlayerGroundState
{
    public PlayerIdleState(Player _player, PlayerStateMachine _stateMachine, string _animBoolName)
        : base(_player, _stateMachine, PlayerStateId.Idle, _animBoolName)
    {
    }
}
