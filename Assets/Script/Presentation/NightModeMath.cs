// L4 表现层 · 黑夜模式的纯数学（**不 using UnityEngine**）
//
// 【为什么单独一个文件、且不许 using UnityEngine】
// 与 NodeBillboardMath / EnemyBillboardMath / CombatResumeMath 同一个模式：
// 这里每条都是**标量函数**，抽出来就能被 Tools/HeadlessSim 直接编译并断言。
// 黑夜模式的三个关键判断 —— "多远开始看不见""暗到什么程度""多久过渡完" ——
// 全是纯数字关系，不该藏在 MonoBehaviour 的 Update 里靠肉眼调。
//
// 【它替代了什么】
// 用户的原话是："场景变黑、节点无法看清，只能看到火堆和 boss，让玩家不知道自己会去哪里。"
// 这句话里其实有三条独立的规则，混在一起做就会变成"整体调个亮度"：
//   ① 距离 —— 近处看得见、远处看不见（VisibilityForDistance）
//   ② 明度 —— 还在视野里的东西也要压暗，否则黑背景上会浮着一堆亮图标（TintForDarkness）
//   ③ 过渡 —— 开/关不能硬切（Approach）
// 分开写之后，每条都能单独调、单独被断言，也才不会互相抵消。
//
// 【为什么可见度用 smoothstep 而不是线性】
// 线性淡出在"开始变淡"和"刚好消失"两处都有折角：前者像有一道看不见的圈在扫过走廊，
// 后者会让人盯着一个突然没掉的地方。smoothstep 两端导数为 0，肉眼读起来是"雾渐渐厚了"。

public static class NightModeMath
{
    // ————————————————————————————————————————————————
    //  默认值（MarkerStyle 没配或配成 0 时用这一套）
    // ————————————————————————————————————————————————

    /// <summary>这个距离以内，节点完全清楚（米）。</summary>
    public const float DefaultNearDistance = 4.5f;

    /// <summary>这个距离以外，节点完全看不见（米）。</summary>
    public const float DefaultFarDistance = 11f;

    /// <summary>被黑夜压暗时，立牌颜色保留的比例（1 = 不压暗，0 = 纯黑）。</summary>
    public const float DefaultTintFloor = 0.30f;

    /// <summary>走到这个距离以内才揭晓节点类型（米）。C 层。</summary>
    public const float DefaultRevealDistance = 7f;

    /// <summary>开关黑夜的过渡时长（秒）。</summary>
    public const float DefaultTransitionSeconds = 1.6f;

    /// <summary>
    /// 黑夜契约：每踏进一个节点失去多少生命（S113）。0 = 不扣。
    ///
    /// 【为什么默认 3】一层大约 7 排、每排踩 1 个节点 ⇒ 约 21 点代价，
    /// 而一层里通常有 1~2 个篝火（+6 各一次）⇒ 净亏 9~15 点。
    /// 相对 60 上限是"必须规划路线"的量级：乱走会死，但也撑得住。
    /// </summary>
    public const int DefaultNodeHpCost = 3;

    /// <summary>黑夜契约：篝火处回复多少生命（S113）。</summary>
    public const int DefaultRestHpGain = 6;

    // ————————————————————————————————————————————————
    //  距离 → 可见度
    // ————————————————————————————————————————————————

    /// <summary>
    /// 距离（米）→ 立牌可见度（0~1）。near 以内为 1，far 以外为 0，中间平滑下降。
    ///
    /// 【为什么参数是水平距离，不是三维距离】
    /// 立牌的根在脚底，玩家眼睛在 1.6 m 高。用三维距离会让"同一排、不同身高"的节点
    /// 淡出时机不一样（boss 立牌 1.18 m 高，篝火 1.05 m）—— 一排里三块牌子
    /// 各淡各的，读起来像在闪烁。走廊是平的，水平距离才对应"我离它还有几步"。
    ///
    /// 【参数非法时为什么是硬边而不是报错】
    /// far ≤ near 只可能是调参调错（比如把 near 填得比 far 大）。这时退回"硬边"：
    /// 近处全亮、远处全没 —— 仍然可用，且不会出现"永远半透明"这种查不出来的怪状态。
    /// </summary>
    public static float VisibilityForDistance(float distance, float near, float far)
    {
        if (distance <= near) return 1f;
        if (far <= near) return 0f;
        if (distance >= far) return 0f;

        float t = (distance - near) / (far - near);
        return 1f - SmoothStep01(t);
    }

    // ————————————————————————————————————————————————
    //  暗度 → 颜色系数
    // ————————————————————————————————————————————————

    /// <summary>
    /// 全局黑夜进度（0=白天，1=全黑）→ 立牌颜色的乘数。
    ///
    /// 【为什么不是直接乘 0】
    /// 立牌的 shader 是 unlit 的（yx3d/EnemyBillboard），不吃场景灯光 —— 所以"关灯"
    /// 对它们完全无效，必须手动把颜色压下去。但压到 0 就成了纯黑剪影，
    /// 在漆黑走廊里连轮廓都读不出来（尤其 boss 立牌，玩家需要提前看见"那里有个大的"）。
    /// 留 floor 的比例，让它读成"夜色里的暗红/暗金"，而不是"什么都没了"。
    /// </summary>
    public static float TintForDarkness(float darkness, float floor)
    {
        float d = Clamp01(darkness);
        float f = Clamp01(floor);
        return 1f + (f - 1f) * d;
    }

    // ————————————————————————————————————————————————
    //  过渡
    // ————————————————————————————————————————————————

    /// <summary>
    /// 以固定速度把 current 推向 target。
    ///
    /// 【为什么不用 Mathf.Lerp(a, b, dt * k)】
    /// 那是指数逼近：参数一改，"过渡时长"就从"秒"变成"一个说不清的快慢系数"，
    /// 而且永远差最后一点点（0.98 永远到不了 1）。这里用"每秒走 1/seconds"，
    /// 过渡时长就是字面意义上的秒数，且**一定**会精确抵达 target。
    /// </summary>
    public static float Approach(float current, float target, float deltaTime, float seconds)
    {
        if (seconds <= 0f) return target;
        if (deltaTime <= 0f) return current;

        float step = deltaTime / seconds;
        if (current < target)
        {
            float next = current + step;
            return next > target ? target : next;
        }

        if (current > target)
        {
            float next = current - step;
            return next < target ? target : next;
        }

        return target;
    }

    // ————————————————————————————————————————————————
    //  揭晓（C 层）
    // ————————————————————————————————————————————————

    /// <summary>
    /// 这一格现在该不该显示真实图标（而不是"未知碑"）。
    ///
    /// 【白天为什么恒揭晓】白天本来就是"看得见"的，遮蔽只在夜里成立。
    /// 用 darkness 而不是一个 bool，是为了让过渡期间的揭晓点固定在"天还黑着"的时候：
    /// 若等到 darkness = 0.5 才揭晓，玩家会看到"天色亮到一半，整排图标同时变脸"。
    /// 0.35 落在过渡的前段，眼睛还在适应明暗，注意不到那一下。
    ///
    /// 【为什么是 &lt;=】站在 reveal 边界上应该已经知道了 —— 否则玩家会看到
    /// "再往前半步图标才变"，读起来像触发距离的 bug，而不像揭晓。
    /// </summary>
    public static bool ShouldReveal(float distance, float revealDistance, float darkness)
    {
        if (darkness < 0.35f) return true;
        return distance <= revealDistance;
    }

    // ————————————————————————————————————————————————
    //  小工具
    // ————————————————————————————————————————————————

    public static float Clamp01(float v)
    {
        if (v < 0f) return 0f;
        if (v > 1f) return 1f;
        return v;
    }

    /// <summary>经典 3t²−2t³：两端一阶导为 0，所以淡入淡出的起止都不"折角"。</summary>
    public static float SmoothStep01(float t)
    {
        float v = Clamp01(t);
        return v * v * (3f - 2f * v);
    }
}
