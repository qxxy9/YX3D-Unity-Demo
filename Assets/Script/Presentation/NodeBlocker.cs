// L4 表现层 · 禁行节点的挡板
//
// 单独成类只有一个理由：**它要被两处调用** ——
//   · GameFlowHost.SpawnNode（真游戏里）
//   · 批处理探针（量"到底挡不挡得住"的那次实测）
// 如果探针自己再写一遍尺寸，那测出来的就不是游戏里那块挡板了 ——
// "测的和跑的不是同一个东西"是本项目已经踩过一次的坑（见 _output 里 S17 的坐标系事故）。

using UnityEngine;
using Yx3d.Content;

public static class NodeBlocker
{
    /// <summary>
    /// 挡板高度（米）。玩家碰撞体高 1.6（与探针里 Physics.CheckCapsule 用的是同一个数）。
    ///
    /// 【为什么不能矮一点】CharacterController 有 stepOffset（默认 0.3），
    /// 挡板矮于它就能被"跨"上去 —— 那正是"看起来挡了、其实能过"的典型失效。
    /// </summary>
    public const float Height = 1.60f;

    /// <summary>
    /// 给禁行节点装一块真的挡路的挡板，返回它。
    ///
    /// 【为什么是胶囊不是盒子】立牌每帧绕 Y 轴转向相机（NodeView.FaceCamera）。
    /// 胶囊绕 Y 旋转的 XZ 投影**不变**；盒子会跟着转 —— 玩家绕到侧面时那堵"墙"
    /// 会从 1.05 m 宽变成 0.30 m 宽。同一块挡板，能不能过去取决于你站在哪儿，
    /// 这是最难查的一类 bug，用胶囊从根上避掉。
    ///
    /// 【为什么半径取立牌宽的 1/2】挡板比图宽 = 玩家被看不见的东西挡住；
    /// 比图窄 = 能从图的边上穿过去，"确实无法通过"就成了假话。取等宽是唯一不用解释的选择。
    /// </summary>
    public static CapsuleCollider Attach(GameObject node, float billboardWidth)
    {
        if (node == null) return null;

        CapsuleCollider capsule = node.AddComponent<CapsuleCollider>();
        capsule.direction = 1;                          // 1 = Y 轴
        capsule.radius = billboardWidth * 0.5f;
        capsule.height = Height;
        capsule.center = new Vector3(0f, Height * 0.5f, 0f);
        capsule.isTrigger = false;                      // ← 必须是实体，触发器挡不住 CharacterController

        return capsule;
    }

    /// <summary>
    /// 挡板在 XZ 平面上占住的半宽（米）。
    /// = 立牌半宽 + 玩家半宽 —— 因为玩家的**身体**也有宽度，贴边站也会被卡住。
    /// </summary>
    public static float BlockedHalfSpan(float billboardWidth)
    {
        return billboardWidth * 0.5f + NodeRowMath.PlayerWidth * 0.5f;
    }
}
