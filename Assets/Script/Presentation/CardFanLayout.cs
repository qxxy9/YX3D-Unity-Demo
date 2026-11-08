// L4 表现层 · 手牌扇形布局（纯标量，**不 using UnityEngine**）
//
// 【为什么单独一个文件】
// 与 EnemyBillboardMath / NodeBillboardMath / CardGridLayout 同一个模式：
// 手牌"摆在哪 / 转多少 / 谁压在谁上面"全是标量运算，抽出来之后 Tools/HeadlessSim
// 可以直接断言 —— 不必开编辑器拿眼睛看。而"叠放顺序错了"恰恰是**肉眼很难定义**的东西：
// 看着别扭，但说不出哪张错了。写成"离中心越远越靠下"就可以断。
//
// 【S23 修的是什么】
// 原先的叠放顺序是 `SetSiblingIndex(i)` —— 牌序照抄成层序，右边的压住左边的。
// 那在**左半边**恰好等于"靠中心的压住靠边的"（看着像扇子），
// 但在**右半边完全反过来**：最靠外的那张压在它内侧那张上面。
// 于是同一个手牌左右两种叠法，中间那张被两侧各切掉一块，读起来像"牌被推倒了一摞"。
// 用户的原话是"是不是按奇偶摆的"—— 奇数张时有明确的中心牌，问题还藏得住；
// 偶数张时中心落在两张之间，左右不对称就藏不住了。
//
// 【正确的不变式】离手牌中心越远，越靠下层。
// 于是每张牌只会被**朝中心那一侧**的邻牌压住（另一侧永远压不到它），
// 左右完全对称，这就是扇形手牌该有的样子。
//
// 【y 为什么要以"最低点"为基准】
// 原先是 `BottomMargin - |t| * ArcDrop`：以中心为基准、两边往下沉。
// 而 ArcDrop(18×1.25=22.5) > BottomMargin(16×1.25=20)，
// 于是最外两张的底边落在 y = −2.5 —— **被屏幕底边切掉一条**，
// 切掉的正好是圆角与边框，看起来像"牌没摆好"。
// 正确写法是反过来：最外侧坐在 BottomMargin 上，中心抬高 ArcDrop。
// 这样"最低点恒等于 BottomMargin"，牌永远不会出屏，与卡数无关。

/// <summary>一张牌在手牌里的目标姿态。X / Y 是卡位（相对手牌底部中心），Rotation 绕底边中心。</summary>
public struct FanSlot
{
    public float X;
    public float Y;

    /// <summary>绕 Z 的倾斜角（度）。左负右正，像握在手里的一把牌。</summary>
    public float Rotation;
}

public static class CardFanLayout
{
    /// <summary>
    /// 第 index 张牌的卡位。
    /// </summary>
    /// <param name="index">0 = 最左。</param>
    /// <param name="count">总张数。</param>
    /// <param name="spacing">相邻两张的中心距（已含整体缩放）。</param>
    /// <param name="bottomMargin">最外侧那张的底边离屏幕底部的距离（已含缩放）。</param>
    /// <param name="arcRise">中心比两侧高多少（已含缩放）。</param>
    /// <param name="maxTilt">最外侧那张的倾斜角（度）。</param>
    public static FanSlot SlotAt(int index, int count, float spacing, float bottomMargin,
                                 float arcRise, float maxTilt)
    {
        FanSlot s;
        s.X = 0f;
        s.Y = bottomMargin;
        s.Rotation = 0f;

        if (count <= 0) return s;
        if (index < 0) index = 0;
        if (index >= count) index = count - 1;

        // t ∈ [−1, 1]，两端为 ±1；奇数张时正中那张恰为 0。
        // 用它算 X / Y / 倾斜，所以牌数变化时三样自动保持对称。
        float half = (count - 1) * 0.5f;
        float t = count == 1 ? 0f : (index - half) / half;

        s.X = (index - half) * spacing;

        // 以最低点为基准往上抬（见文件头：反过来会把最外侧切掉）
        float lift = 1f - (t < 0f ? -t : t);
        s.Y = bottomMargin + lift * arcRise;

        // 【负号是"外张"，不是笔误】
        // uGUI 里绕 Z 的**正**角是逆时针，也就是"顶端向左倒"。
        // 扇形手牌要的是**顶部向外张开**：左半边的牌顶端向左倒（正角）、右半边向右倒（负角）。
        // 写成 s.Rotation = t * maxTilt 就是**内倾** —— 两边顶端朝中心倒。
        // 内倾配上"每张露出 80%"，会让每张牌的上半部分全挤在中心附近，
        // 读起来正是用户报的"被两侧各切成一块"。S23 之前就是 t * maxTilt。
        s.Rotation = -t * maxTilt;
        return s;
    }

    /// <summary>
    /// 第 index 张牌该有的**叠放序号**（0 = 最底层，count−1 = 最上层）。
    ///
    /// 唯一的规则：离中心越远越靠下。
    /// 偶数张时中心落在两张之间，它们的距离相同 —— 约定**右边那张高一层**，
    /// 与"牌序从左到右"一致；这不影响对称性，因为那两张都会只被对方压住一次。
    ///
    /// 实现用计数而不是解析式：count 最大也就十几张，O(n²) 换来的是
    /// "不用证明公式"—— 每个返回值都是直接数出来的，改规则也不会算错。
    /// </summary>
    public static int SiblingIndex(int index, int count)
    {
        if (count <= 1) return 0;
        if (index < 0) index = 0;
        if (index >= count) index = count - 1;

        int mine = Rank(index, count);

        int below = 0;
        for (int i = 0; i < count; i++)
        {
            if (i != index && Rank(i, count) < mine) below++;
        }
        return below;
    }

    /// <summary>
    /// 排序键：**越大越靠上层**。等于"2×离中心的距离"，距离越小 → 键越大。
    ///
    /// 为什么要 ×2：偶数张时中心在两张之间，它俩的距离相同，必须有一个额外的
    /// 一位来分先后（右侧 +1）。不乘 2 的话右侧那个 +1 会和相邻档位撞上。
    /// </summary>
    private static int Rank(int index, int count)
    {
        int center2 = count - 1;                    // 2 × 中心下标（偶数时是".5"的两倍）
        int dist2 = 2 * index - center2;
        if (dist2 < 0) dist2 = -dist2;

        int bias = 2 * index > center2 ? 1 : 0;     // 中心右侧那张高一层
        return 2 * (count - 1 - dist2) + bias;
    }
}
