// L4 表现层 · 地图节点立牌的纯几何（**不 using UnityEngine**）
//
// 【它替代了什么】
// S16 之前，地图节点是 CreatePrimitive(Cube) 出来的方块（绿=事件、蓝=战斗）。
// 现在和敌人一样是 2D 立牌 —— 同一个理由（对标《菇域幽城》"手绘 2D 交织于 3D 空间"），
// 顺带丢掉一个真 bug：**那个方块自带 BoxCollider**，所以它在走廊里是一堵能撞的墙，
// 玩家得绕着走。立牌不需要碰撞体（走到附近由距离触发），这个障碍物就没了。
//
// 【为什么单独一个文件、且不许 using UnityEngine】
// 与 EnemyBillboardMath / EnemyPoseMath / CardGridLayout 同一个模式：
// 这里每条都是**标量函数**，抽出来就能被 Tools/HeadlessSim 直接编译并断言。
// NodeView 是 MonoBehaviour，在控制台里跑不起来；纯函数可以。
//
// 【和 EnemyBillboardMath 的分工】
// 朝向（YawToFaceCamera）、按比例求宽（WidthForHeight）这些**完全一样**，
// 所以直接复用，不在文件里抄第二份 —— 抄一份出来迟早会两边不一致。
// 这里只放节点**独有**的两件事：待机浮动、被消耗时的消失动作。
//
// 【"放不放得下"也被收进来了】
// 用户提的问题之一是"要不要把场景放大一点便于放下"。它其实是一条**可计算**的规则：
//   横向偏移 + 立牌半宽 ≤ 走廊半宽
// 而不是一个靠眼睛试的观感问题。所以做成 FitsCorridor，由断言守着（场景 Q）。

using System;

public static class NodeBillboardMath
{
    // ————————————————————————————————————————————————
    //  朝向（节点**不** billboard）
    // ————————————————————————————————————————————————

    /// <summary>
    /// 地图节点立牌的固定朝向（绕 Y，度）。0 = 正面朝 −Z，也就是朝向玩家进来的那一头。
    ///
    /// 【为什么节点不跟着玩家转，而敌人跟着转】
    /// 敌人是**活物**：它面向你，是"它注意到你了"的一部分，转动本身在讲故事。
    /// 节点是**场景里的标识**（篝火、宝箱、岔路牌）—— 它原地不动、不看你，
    /// 才会被读成"这里有个东西"，而不是"有个东西在盯着我"。
    ///
    /// 实测的第一人称里，billboard 节点的毛病很具体：走道里每 2.4 m 一排，
    /// 玩家只要左右偏半步，整排牌子就一起扭一下；横着走时像一圈贴纸在追着你的脸转。
    /// 而走廊是**直的**，节点摆在正中或两侧槽位，本来就该像立式指示牌那样统一朝向来路。
    ///
    /// 【固定朝向的代价，以及为什么可以接受】
    /// 一张 Quad 没有厚度，从正侧面看是一条线。但 shader 是 Cull Off（双面），
    /// 所以从侧后方看到的是同一张贴图的镜像——对图形类图标（篝火/宝箱/红叉）没有阅读障碍，
    /// 只有带文字的图会反，而节点的图里没有字。
    /// 走廊又是一条直线、玩家几乎总是朝 +Z 前进，所以"看到侧面"这个态本来就很少出现。
    ///
    /// 【这个常量为什么放在纯几何文件里】
    /// 它要能被 Tools/HeadlessSim 直接读到（场景 V 断言"朝向与玩家位置无关"）。
    /// 塞在 NodeView 里就只能靠肉眼看，而"肉眼看不出它在慢慢转"正是这次要根治的问题。
    /// </summary>
    public const float FixedFacingYaw = 0f;

    // ————————————————————————————————————————————————
    //  待机浮动
    // ————————————————————————————————————————————————

    /// <summary>
    /// 待机时上下浮动的高度偏移（米）。**正弦**，所以：周期整数倍处精确为 0、不跳变，
    /// 且永远不超过 amplitude。
    ///
    /// 【为什么节点要浮、敌人不浮】
    /// 敌人是"活物"，静止反而像贴纸；节点是**道具/标记**，静止会和场景里的门、招牌混在一起
    /// 看不出来是可以走过去触发的。轻微浮动是最省事也最不会出错的"这是一个可交互物"信号 ——
    /// 它不动几何、不动比例，只改 y。
    ///
    /// 【为什么不能用 Mathf.Sin 之外的随机抖动】随机抖动不可复现，
    /// 多个节点会各抖各的、看起来像画面在抖；而且它没法被断言。
    /// </summary>
    public static float IdleBob(float t, float amplitude, float period)
    {
        if (period <= 0f) return 0f;
        float a = amplitude < 0f ? 0f : amplitude;
        return a * (float)Math.Sin(2.0 * Math.PI * t / period);
    }

    // ————————————————————————————————————————————————
    //  被消耗（拿到东西 / 打完这一场）
    // ————————————————————————————————————————————————

    /// <summary>消耗动作的默认时长（秒）。比敌人死亡的 1.0 秒短 —— 这是"收走"，不是"打倒"。</summary>
    public const float ConsumeDefaultDuration = 0.55f;

    /// <summary>
    /// 消耗淡出：前 holdFraction 段**保持不透明**，之后线性淡到 0。
    ///
    /// 【为什么前段要停一下】立刻开始淡出的话，玩家只看到"东西没了"，
    /// 看不到"是**我刚刚**把这个节点用掉了"。停半拍是那件事的因果。
    /// 与敌人死亡（DeathFade）是同一条曲线、同一个理由，只是时长更短。
    /// </summary>
    public static float ConsumeFade(float t, float holdFraction)
    {
        float p = Clamp01(t);
        float h = Clamp01(holdFraction);
        if (p <= h) return 1f;
        if (h >= 1f) return 0f;
        return 1f - (p - h) / (1f - h);
    }

    /// <summary>
    /// 消耗时的缩放：起手先"胀"一下（overshoot），再收掉。
    ///
    /// 【为什么不能只是缩小】只缩小读起来像"它自己瘪了"。
    /// 先胀一下才是"被我摘走了"——和出场用 EaseOutBack 是同一个道理（那一下回弹是"弹出来"的唯一证据）。
    /// 结束时必须**精确到 0**，否则会留下一块看不见但还在渲染、还在被射线打到的东西。
    /// </summary>
    public static float ConsumePop(float t)
    {
        float p = Clamp01(t);
        if (p >= 1f) return 0f;
        if (p <= ConsumePopPeakAt) return 1f + ConsumePopPeak * (p / ConsumePopPeakAt);
        return (1f + ConsumePopPeak) * (1f - (p - ConsumePopPeakAt) / (1f - ConsumePopPeakAt));
    }

    /// <summary>收掉时往上飘的高度（米）。"被拿走"是往上的，不是往下沉。</summary>
    public static float ConsumeRise(float t, float rise)
    {
        float p = Clamp01(t);
        float r = rise < 0f ? 0f : rise;
        return r * p * p;      // 加速上飘：先慢后快，读起来像"被吸走"
    }

    /// <summary>胀到最大的时刻（进度比例）与超出量。</summary>
    public const float ConsumePopPeakAt = 0.22f;
    public const float ConsumePopPeak = 0.18f;

    // ————————————————————————————————————————————————
    //  能不能放下
    // ————————————————————————————————————————————————

    /// <summary>
    /// 一个立在走廊里的立牌会不会插墙。
    ///
    /// 【为什么这是几何而不是观感】"偏移 + 半宽 ≤ 半宽路面"是个不等式，
    /// 越界就是**有一半贴图穿进墙里**（还是两面都穿：一侧穿墙、另一侧贴脸）。
    /// 用户在走廊里实际看到的就是这个。所以它有确定答案，应该被断言而不是靠试。
    ///
    /// 【为什么半宽要单独传，而不是由高度算】调用方才知道用哪张贴图
    /// （贴图比例不同，同样高度下宽度不同）。这里不替调用方猜。
    /// </summary>
    public static bool FitsCorridor(float corridorHalfWidth, float lateralOffset, float billboardWidth)
    {
        if (corridorHalfWidth <= 0f) return false;
        float half = (billboardWidth < 0f ? 0f : billboardWidth) * 0.5f;
        float reach = Math.Abs(lateralOffset) + half;
        return reach <= corridorHalfWidth;
    }

    /// <summary>插墙时超出多少米（≤0 表示放得下）。用来在日志里说清"超出多少"。</summary>
    public static float CorridorOverflow(float corridorHalfWidth, float lateralOffset, float billboardWidth)
    {
        if (corridorHalfWidth <= 0f) return 0f;
        float half = (billboardWidth < 0f ? 0f : billboardWidth) * 0.5f;
        return Math.Abs(lateralOffset) + half - corridorHalfWidth;
    }

    // ————————————————————————————————————————————————
    //  内部工具
    // ————————————————————————————————————————————————

    private static float Clamp01(float v)
    {
        if (v < 0f) return 0f;
        if (v > 1f) return 1f;
        return v;
    }
}
