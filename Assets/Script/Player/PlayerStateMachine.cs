using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 角色状态机（L3 编排层）。
///
/// 对外只有两个入口：
///   Request()       —— 任意来源都能发，只进信箱，零副作用
///   RequestIntent() —— 输入层专用，过门控 + 查转移表
///
/// 真正的 Exit/Enter 只在 Tick() 末尾的 Commit() 里发生 —— 这是唯一的安全点，
/// 因此不可能出现"在某个状态的 Update 中途切换"导致的重入。
/// </summary>
public class PlayerStateMachine
{
    private readonly Dictionary<PlayerStateId, PlayerState> _states =new Dictionary<PlayerStateId, PlayerState>();

    private readonly List<StateRequest> _inbox = new List<StateRequest>();

    private PlayerState _current;

    /// <summary>
    /// 闸门①：来源门控。眩晕 / 对话 / 暂停时置 false，玩家输入整体失效。
    /// 只拦 source == "input" 的请求，战斗逻辑 / 物理的请求不受影响。
    /// </summary>
    public bool InputEnabled { get; set; } = true;

    public PlayerStateId CurrentId => _current != null ? _current.Id : PlayerStateId.Idle;

    /// <summary>
    /// 闸门②：转移表 (当前状态, 意图) → 目标状态。
    /// 表里没有的边 = 非法，自动拒绝，不需要写任何排除代码。
    /// 加新动作 = 在这里加几条，已有状态类零改动。
    /// </summary>
    private static readonly Dictionary<(PlayerStateId, IntentId), PlayerStateId> Table =new Dictionary<(PlayerStateId, IntentId), PlayerStateId>
    {
        { (PlayerStateId.Idle, IntentId.Move), PlayerStateId.Move },
        { (PlayerStateId.Move, IntentId.Idle), PlayerStateId.Idle },
    };

    //状态初始注册
    public void Register(PlayerState state)
    {
        _states[state.Id] = state;
    }

    public void Initialize(PlayerStateId start)
    {
        _current = _states[start];
        _current.Enter();
    }

    /// <summary>任意来源发起切换请求。零副作用，只入队。</summary>
    public void Request(in StateRequest request)
    {
        _inbox.Add(request);
    }

    /// <summary>意图入口：过门控 → 查表 → 入队。优先级不由这里决定，由目标状态决定。</summary>
    public void RequestIntent(IntentId intent, string source)
    {
        if (source == "input" && !InputEnabled) return;                                   // 闸门①
        if (_current == null) return;
        if (!Table.TryGetValue((_current.Id, intent), out PlayerStateId target)) return;  // 闸门②

        Request(new StateRequest(target, source));
    }

    /// <summary>每帧唯一驱动点。</summary>
    public void Tick()
    {
        _current?.Update();
        Commit();
    }

    private void Commit()
    {
        if (_inbox.Count == 0 || _current == null) return;

        // 仲裁：同帧多个请求，目标状态优先级高的赢。
        // 优先级取自目标状态自己（PlayerState.Priority），不是请求自带的
        StateRequest winner = _inbox[0];
        int best = PriorityOf(winner.Target);

        for (int i = 1; i < _inbox.Count; i++)
        {
            int priority = PriorityOf(_inbox[i].Target);
            if (priority > best)
            {
                winner = _inbox[i];
                best = priority;
            }
        }
        _inbox.Clear();

        if (winner.Target == _current.Id) return;
        if (!_current.CanExit(winner.Target)) return;                    // 闸门③
        if (!_states[winner.Target].CanEnter(_current.Id)) return;

        _current.Exit();
        _current = _states[winner.Target];
        _current.Enter();
    }

    /// <summary>取目标状态的优先级。未注册的状态按默认值处理，避免 KeyNotFound。</summary>
    private int PriorityOf(PlayerStateId id)
    {
        return _states.TryGetValue(id, out PlayerState state)
            ? state.Priority
            : PlayerState.DefaultPriority;
    }
}
