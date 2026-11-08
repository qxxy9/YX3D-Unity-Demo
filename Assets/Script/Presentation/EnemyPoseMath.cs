// L4 表现层 · 敌人站姿的纯几何（本工程唯一不 using UnityEngine 的表现层文件）
//
// 【为什么单独拆成一个文件】
// 2026-10-14 修的是个纯观感 bug：「敌人受击后不知道是变小了还是往后移了」。
// 但它的正中央是**纯标量数学** —— 给定血量比例、受击进度、脚底高度，
// 算出这个方块该多高、中心该在哪。拆出来之后，它就能被 Tools/HeadlessSim
// 直接编译并断言：EnemyView 是 MonoBehaviour，在控制台里跑不起来；纯函数可以。
//
// 于是核心不变量（**底边永远贴地、脚印永远不变**）从"我说它对"变成了
// 编译期 + 断言守着的事。这不是为了好看 —— 是因为上一版就是靠"看着差不多"活下来的。
//
// 【旧实现为什么必然被读成「后退」】
// 方块是绕**中心**缩放的，而位置在生成时定死、之后不再改。所以缩小 d 倍时
// 底边会上抬 (1-d)·H/2 —— 满血到空血就是 **31 cm**，同时宽度缩到 55%。
//
// 单目透视下，玩家判断"远近"只有两条线索，而它们恰好就是被破坏的那两条：
//   · 视觉尺寸（真实尺寸 / 距离）—— 变小与挪远完全一致，无法区分
//   · **脚底还贴不贴地 + 脚印宽度** —— 这是唯一能区分的一组
// 旧实现把第 2 条也毁了，于是"被揍扁了"被读成"它站远了、还浮起来了"。
//
// 【修法】三条一起：
//   ① 只压高度（x/z 不动）—— 脚印不变 ⇒ 距离线索完好，不可能被读成后退
//   ② 底边按脚底锚定 —— 接触点稳定，不与地面脱开
//   ③ 受击瞬间再快速压低一下再回弹 —— 明确"挨了一下"，而不是"换了大小"
//
// 【不许 using UnityEngine】这不是口头约定：本文件被 HeadlessSim 直接编译，
// 引了引擎就编不过。（与 Logic 层 noEngineReferences 是同一个思路，只是这把更小的锁。）

/// <summary>一个敌人的站姿（不含颜色）。全部是标量，所以能在无头工程里被断言。</summary>
public struct EnemyPose
{
    /// <summary>
    /// x/z 缩放系数。**只受悬停高亮影响，绝不受血量/受击影响。**
    /// 这是"距离线索"的载体：只要它不变，"变矮"就不可能被读成"后退"。
    /// </summary>
    public float Footprint;

    /// <summary>y 缩放系数（相对基础高度）。血量越低越小、受击瞬间更小。</summary>
    public float HeightScale;

    /// <summary>世界空间下的实际高度。</summary>
    public float Height;

    /// <summary>
    /// 方块中心该放的世界 y。由 <see cref="EnemyPoseMath.FootAnchoredCenterY"/> 反推，
    /// 所以底边 = CenterY - Height/2 恒等于传入的脚底高度。
    /// </summary>
    public float CenterY;

    /// <summary>底边实际落在哪个世界 y —— 断言贴地不变量时直接读这个。</summary>
    public float BottomY { get { return CenterY - Height * 0.5f; } }
}

public static class EnemyPoseMath
{
    /// <summary>
    /// 一次算完整个站姿。
    /// </summary>
    /// <param name="hpRatio">剩余血量比例（越界会被夹到 [0,1]）。</param>
    /// <param name="minHeightScale">空血时的高度系数（1 = 不压；0.62 = 压到 62% 高）。</param>
    /// <param name="hitProgress">受击进度：0 = 刚挨打（压得最深），1 = 已恢复。</param>
    /// <param name="hitDepth">受击瞬间额外压低的幅度（0 = 不压）。</param>
    /// <param name="hoverGrow">悬停高亮的放大倍数（1 = 不放大）。</param>
    /// <param name="footY">脚底该落的**世界** y（由生成时贴地那一刻确定，之后不变）。</param>
    /// <param name="baseHeight">满血时的世界高度（= 基础 localScale.y，前提是物体没有带缩放的父级）。</param>
    public static EnemyPose Solve(
        float hpRatio, float minHeightScale,
        float hitProgress, float hitDepth,
        float hoverGrow, float footY, float baseHeight)
    {
        float grow = hoverGrow <= 0f ? 1f : hoverGrow;   // 0 多是"没配"的意思，别把敌人缩成 0

        float heightScale = HeightScale(hpRatio, minHeightScale)
                            * HitSquash(hitProgress, hitDepth)
                            * grow;

        float height = baseHeight * heightScale;

        EnemyPose pose;
        // x/z 只吃悬停高亮 —— 血量与受击一个字都不许改它，这是本轮修复的全部要点
        pose.Footprint = grow;
        pose.HeightScale = heightScale;
        pose.Height = height;
        pose.CenterY = FootAnchoredCenterY(footY, height);
        return pose;
    }

    /// <summary>
    /// 血量比例 → 高度系数。1 = 满血原高，minHeightScale = 空血高度。
    /// 输入会被夹到 [0,1]：伤害结算与表现回放是两条独立的线，
    /// 中间任何一步算出越界值都不该让敌人变成**负高度**（那会翻面，比不缩还难看）。
    /// </summary>
    public static float HeightScale(float hpRatio, float minHeightScale)
    {
        float r = Clamp01(hpRatio);
        return minHeightScale + (1f - minHeightScale) * r;
    }

    /// <summary>
    /// 受击瞬间的额外压低系数（1 = 没被压）。
    /// 与闪白共用同一个计时器，于是"白一下"和"扁一下"是同一拍，读起来是一次挨打。
    /// progress 同样夹到 [0,1] —— 计时器可能会走成负数。
    /// </summary>
    public static float HitSquash(float progress, float depth)
    {
        float p = Clamp01(progress);
        return 1f - depth * (1f - p);
    }

    /// <summary>
    /// **这是本轮修复的核心**：底边贴地 —— 给定脚底应有的世界 y 与当前高度，反推中心该在哪。
    ///
    /// 中心随高度一起走，所以底边恒等于 footY。
    /// 旧实现是"中心不动、只改 scale"，于是底边随高度上抬 —— 那正是被读成"后退"的几何原因。
    /// </summary>
    public static float FootAnchoredCenterY(float footY, float height)
    {
        return footY + height * 0.5f;
    }

    private static float Clamp01(float v)
    {
        if (v < 0f) return 0f;
        if (v > 1f) return 1f;
        return v;
    }
}
