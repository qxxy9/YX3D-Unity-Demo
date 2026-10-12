/// <summary>
/// 角色状态 ID。状态机按此索引状态实例，请求也按此指定目标。
/// 加新状态时在这里加一项，然后写一个新状态类 —— 已有状态类不需要改。
/// </summary>
public enum PlayerStateId
{
    Idle = 0,
    Move = 1,
    Combat = 2,
}

/// <summary>
/// 意图 ID。输入层只产生意图，不直接指定目标状态 —— 由转移表决定意图落到哪个状态。
/// </summary>
public enum IntentId
{
    Idle = 0,
    Move = 1,
}
