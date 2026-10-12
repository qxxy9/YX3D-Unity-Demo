/// <summary>
/// 战斗中：角色不可自由移动。
///
/// 关键点 —— 这里**没有任何禁止移动的代码**。
/// 它只是不去登记水平速度：Motor 每帧开头清零，没人登记就是 0，角色自然站住。
/// 加上转移表里没有 (Combat, Move) 这条边，玩家按 WASD 连请求都不会生成。
///
/// 将来战斗内的表现（举武器、待机呼吸、被指令驱动的前冲）写在这个状态的 Update 里，
/// 需要位移时同样只是调一次 Motor.SetMoveVelocity()，不需要解开任何门控。
/// </summary>
public class PlayerCombatState : PlayerState
{
    public PlayerCombatState(Player _player, PlayerStateMachine _stateMachine, string _animBoolName)
        : base(_player, _stateMachine, PlayerStateId.Combat, _animBoolName)
    {
    }
}
