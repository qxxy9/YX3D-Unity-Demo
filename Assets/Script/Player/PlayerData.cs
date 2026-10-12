using UnityEngine;

/// <summary>
/// 角色运行时数据（L0）。
///
/// 注意：必须是普通类，不能做成 ScriptableObject ——
/// 运行时改 SO 字段会永久落盘，退出 Play 模式后值还在，是 Unity 的经典坑。
/// </summary>
public class PlayerData
{
    /// <summary>本帧摇杆输入，已钳制到长度 1，松手时为 (0,0,0)。</summary>
    public Vector3 MoveAxis { get; set; }

    /// <summary>朝向。停止输入时保留上一次朝向，角色不会突然转正。</summary>
    public Vector3 FacingDir { get; set; }

    /// <summary>移动速度（配置值）。由 Player 在 Start 灌入，运行时不参与"是否在移动"的判断。</summary>
    public float MoveSpeed { get; set; }

    /// <summary>是否着地。由 PlayerMotor 每帧写入。</summary>
    public bool IsGrounded { get; set; }

    /// <summary>是否有移动意图。判"该不该动"一律看这个，不要看 MoveSpeed。</summary>
    public bool HasMoveInput => MoveAxis.sqrMagnitude > 0.0001f;


    public bool isFighting { get; set; }

}
