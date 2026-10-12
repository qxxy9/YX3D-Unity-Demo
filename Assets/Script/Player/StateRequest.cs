/// <summary>
/// 状态切换请求。谁都能发，发出后只进信箱，不立刻切换。
/// 真正的 Exit/Enter 发生在状态机 Tick 的帧末安全点。
///
/// 注意：这里**没有** priority 字段。优先级是目标状态自己的属性
/// （见 PlayerState.Priority），不由请求方决定 —— 否则同一个数字会散到每个调用点，
/// 新增状态时还容易忘写或写不一致。
///
/// source 保留下来是为了**按来源门控**（眩晕/对话时禁掉玩家输入）。
/// 这和优先级是两个维度：门控管"谁在说话"，优先级管"这个状态有多霸道"。
/// </summary>
public readonly struct StateRequest
{
    public readonly PlayerStateId Target;
    public readonly string Source;   // "input" / "logic" / "physics"

    public StateRequest(PlayerStateId target, string source)
    {
        Target = target;
        Source = source;
    }
}
