using UnityEngine;

/// <summary>
/// 状态基类（L3）。
/// 状态只做三件事：开关自己的动画、跑自己的每帧逻辑、声明自己能不能被打断。
/// 它不读输入，也不判断"别的状态该不该来" —— 那是转移表的事。
/// </summary>
public abstract class PlayerState
{
    protected Player player;
    protected PlayerStateMachine stateMachine;

    /// <summary>Animator 参数名转 hash 后缓存。避免每帧字符串查表。</summary>
    protected readonly int animHash;

    public PlayerStateId Id { get; }

    /// <summary>默认优先级（普通状态用这个）。</summary>
    public const int DefaultPriority = 50;

    /// <summary>
    /// 本状态的优先级。同帧多个请求冲突时，目标状态优先级高的赢。
    ///
    /// 放在 state 上而不是放在请求里：行为的载体是 state，
    /// "这个行为有多霸道"同样是 state 的固有属性 —— 与谁请求它无关。
    /// 需要霸道的状态（受击 80、死亡 100）override 这个属性即可。
    /// </summary>
    public virtual int Priority => DefaultPriority;

    protected PlayerState(Player _player, PlayerStateMachine _stateMachine,
                          PlayerStateId _id, string animBoolName)
    {
        player = _player;
        stateMachine = _stateMachine;
        Id = _id;
        animHash = Animator.StringToHash(animBoolName);
    }

    public virtual void Enter()
    {
        player.Anim?.SetBool(animHash, true);
    }

    public virtual void Update()
    {
    }

    public virtual void Exit()
    {
        player.Anim?.SetBool(animHash, false);
    }

    /// <summary>闸门③之一：能否从 from 进入我。默认允许；冷却中/已死亡等状态可 override 拒绝。</summary>
    public virtual bool CanEnter(PlayerStateId from) => true;

    /// <summary>闸门③之二：我此刻能否被打断。攻击后摇这类状态 override 成 false。</summary>
    public virtual bool CanExit(PlayerStateId to) => true;
}
