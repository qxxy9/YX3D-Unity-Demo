// 表现层 · 读档续战的站位判定（S97）· 纯标量，不引引擎
//
// 【它解决的问题】同一场战斗，"走进去打"和"读档接着打"玩家到敌人的距离必须一样。
// 走进去的那一刻玩家是**踩在触发圈上**才开战的（离节点 0~1.4 m），
// 而读档时如果按"节点后方 N 米"去估，就会永远比原来远 1~2 米 —— 用户实测到的正是这个。
//
// 解法：存档里本来就记着开战那一刻的坐标（SaveNow 读的是当时玩家的 transform），
// 能还原就直接还原。**但必须有上限** —— 老档 / 异常路径里的坐标可能离这个节点十几米，
// 那正是 S74 当初引入"估计站位"要解决的问题。于是判据变成一句可测的话：
//
//     存档坐标离节点 ≤ MaxStandOffset ⇒ 这是开战时的站位，原样还原
//     否则                          ⇒ 不像是这个节点的站位，退回估计值
//
// 为什么单独一个文件：它是不带引擎类型的纯算术，可以进无头工程被断言（见场景 RS）。
// 这类"看着对、其实差两米"的规则，只能靠断言守。

using System;

public static class CombatResumeMath
{
    /// <summary>
    /// 存档坐标离节点多远以内，才算"这就是他开战时的站位"。
    ///
    /// 【2 米是怎么来的】触发半径 NodeLayout.TriggerRadius = 1.4 m ——
    /// 正常开战那一刻玩家离节点绝不超过 1.4 m（横排更小，0.585）。留 0.6 m 余量给
    /// "一帧走多了 / 斜着走"，取 2。
    ///
    /// 【为什么从 3 收到 2（2026-11-20）】踩过一次真事故：瞬移被 CharacterController 拽回，
    /// 存档里被写进了**出生点**坐标 —— 出生点离第一个节点正好 3.0 m，于是"刚好通过"，
    /// 读档把玩家放在出生点开打，敌人远在 5.2 m 外。把阈值收到 2 之后，这种坏坐标会被拒，
    /// 退回"节点后方 2 m"的估计站位（4.2 m），至少是个正常的战斗取景。
    /// </summary>
    public const float MaxStandOffset = 2.0f;

    /// <summary>
    /// 存档坐标能不能当作开战站位。返回离节点的水平距离（米），便于日志与断言。
    /// </summary>
    public static bool CanRestoreStand(float savedX, float savedZ, float nodeX, float nodeZ,
                                       out float offset)
    {
        float dx = savedX - nodeX;
        float dz = savedZ - nodeZ;
        offset = (float)Math.Sqrt(dx * dx + dz * dz);
        return offset <= MaxStandOffset;
    }
}
