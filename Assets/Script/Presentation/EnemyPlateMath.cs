// L4 表现层 · 敌人名牌的几何（纯数学，不碰 UnityEngine）
//
// 【为什么单独抽出来】S56 修的是一个"两处各自算宽度"的 bug：
// 深色槽按 `PlateW - 20` 做（200 宽），血条填充按 `PlateW - 4` 算（216 宽），
// 于是满血时血条比槽还宽 16 px，视觉上就是"血条戳出了边框"。
//
// 这类错**永远不会报错**，也永远不会被逻辑测试发现 —— 它只在屏幕上发生。
// 唯一能根治的办法是让"槽多宽、填充多宽"只有一份定义，且这份定义是纯函数（可断言）。
//
// 与 CardGridLayout / EnemyBillboardMath 同一个路子：几何做成纯数学，进无头测试。

public static class EnemyPlateMath
{
    /// <summary>名牌整体宽度。</summary>
    public const float PlateW = 220f;

    /// <summary>血条槽相对名牌的左右内缩。</summary>
    public const float TrackInset = 10f;

    /// <summary>血条槽宽度。填充宽度的上限就是它。</summary>
    public const float TrackW = PlateW - TrackInset * 2f;

    /// <summary>填充相对槽的内缩（左右各 2 px，所以总扣 4）。</summary>
    public const float FillInset = 4f;

    /// <summary>填充可用最大宽度（满血时）。</summary>
    public const float FillMaxW = TrackW - FillInset;

    /// <summary>按血量比例算填充宽度。ratio 会被夹到 0~1，于是永远不会越界。</summary>
    public static float FillWidth(float ratio)
    {
        if (ratio < 0f) ratio = 0f;
        if (ratio > 1f) ratio = 1f;

        return FillMaxW * ratio;
    }
}
