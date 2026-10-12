using UnityEngine;

/// <summary>
/// 地面状态父层：共享"把移动意愿交给 Motor"这一件事 —— 提交逻辑只写这一遍。
///
/// 差异（动还是不动、动多快）由子类覆写 PlanarVelocity 表达，不用 if 区分。
/// 加一个"站着但不能走"的地面状态（如战斗中待机）= 新建一个不覆写的子类，零判断代码。
/// </summary>
public abstract class PlayerGroundState : PlayerState
{
    protected PlayerGroundState(Player _player, PlayerStateMachine _stateMachine,
                                PlayerStateId _id, string _animBoolName)
        : base(_player, _stateMachine, _id, _animBoolName)
    {
    }

    /// <summary>
    /// 本状态本帧想要的水平速度（世界空间，y 分量被忽略）。
    /// 默认零 = 不动。想让某个地面状态不能走，不覆写它就是了。
    /// </summary>
    protected virtual Vector3 PlanarVelocity => Vector3.zero;

    public override void Update()
    {
        player.Motor.SetMoveVelocity(PlanarVelocity);
    }
}
