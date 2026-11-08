// L4 表现层 · 卡牌网格布局（纯标量，**不 using UnityEngine**）
//
// 【为什么单独抽出来（与 EnemyPoseMath 同一个理由）】
// 牌组面板要放得下任意张卡：起始 7 张，一路收战利品到 30+ 张，调试时还可能更多。
// 而"牌多了会不会溢出面板 / 互相重叠 / 跑出可视区"是 **离线看不见**的问题 ——
// 它恰好是纯数学。抽成纯函数后，Tools/HeadlessSim 可以直接断言：
//     · 任意张数都不溢出容器        · 任意两张都不重叠
//     · 整体恒居中                  · 0 张不崩
// 于是"牌组面板会不会画崩"从"Play 看一眼"变成编译 + 断言守着的事。
// 这是 S12 之后确立的模式：表现层里的纯计算，抽出来让无头工程编译它。
//
// 【放不下时怎么办 —— 刻意不做静默兜底】
// 缩放从 maxScale 往下试，找到第一个放得下的比例。若连 minScale 都放不下，
// 就用 minScale 并把 Overflow 置真 —— **让"放不下"成为一个可观测的标志**，
// 面板据此显示提示（"牌太多，已缩到最小显示"）。静默溢出等于把问题藏起来，
// 而这类"藏起来"正是本项目吃过亏的地方。

/// <summary>一张卡在网格里的中心位置（相对网格中心，y 向上为正）。</summary>
public struct CardSlot
{
    public float X;
    public float Y;
}

/// <summary>一次网格解算的结果。</summary>
public struct CardGrid
{
    public int Count;

    public int Columns;
    public int Rows;

    /// <summary>实际使用的缩放系数（相对传入的基础卡尺寸）。</summary>
    public float Scale;

    // 基础尺寸（未缩放），存下来是为了 SlotAt 不必再传一遍
    public float CardWidth;
    public float CardHeight;
    public float Gap;

    /// <summary>整体占用（已缩放，含间距）。断言"不溢出"就是拿它和容器比。</summary>
    public float Width;
    public float Height;

    /// <summary>连 minScale 都放不下。面板应显式提示，而不是让卡片画出界。</summary>
    public bool Overflow;

    public float ScaledCardWidth { get { return CardWidth * Scale; } }
    public float ScaledCardHeight { get { return CardHeight * Scale; } }
    public float ScaledGap { get { return Gap * Scale; } }
}

public static class CardGridLayout
{
    /// <summary>
    /// 解算一个"尽量大、但必须放得下"的网格。
    /// </summary>
    /// <param name="count">卡片张数。</param>
    /// <param name="availWidth">容器可用宽。</param>
    /// <param name="availHeight">容器可用高。</param>
    /// <param name="cardWidth">单卡基础宽（未缩放）。</param>
    /// <param name="cardHeight">单卡基础高（未缩放）。</param>
    /// <param name="gap">卡片间距（未缩放）。</param>
    /// <param name="maxScale">缩放上限（通常 1 = 不放大）。</param>
    /// <param name="minScale">缩放下限（再小就宁可提示 Overflow）。</param>
    /// <param name="scaleStep">搜索步长（从上限往下试）。</param>
    public static CardGrid Solve(int count, float availWidth, float availHeight,
                                 float cardWidth, float cardHeight, float gap,
                                 float maxScale, float minScale, float scaleStep)
    {
        CardGrid g;
        g.Count = count < 0 ? 0 : count;
        g.CardWidth = cardWidth > 0f ? cardWidth : 1f;
        g.CardHeight = cardHeight > 0f ? cardHeight : 1f;
        g.Gap = gap > 0f ? gap : 0f;
        g.Overflow = false;

        if (g.Count == 0)
        {
            g.Columns = 0;
            g.Rows = 0;
            g.Scale = 1f;
            g.Width = 0f;
            g.Height = 0f;
            return g;
        }

        // 容器尺寸无效（例如面板还没布局出来）时给个"什么都没放"的安全值，
        // 不要拿 0 去除、也不要算出一个荒唐的缩放。
        if (availWidth <= 0f || availHeight <= 0f)
        {
            g.Columns = 0;
            g.Rows = 0;
            g.Scale = 1f;
            g.Width = 0f;
            g.Height = 0f;
            g.Overflow = true;
            return g;
        }

        float hi = maxScale > 0f ? maxScale : 1f;
        float lo = minScale > 0f ? minScale : 0.1f;
        if (lo > hi) lo = hi;

        float step = scaleStep > 0.0005f ? scaleStep : 0.005f;

        float chosen = lo;
        bool found = false;

        // 从大到小试。列数由缩放**和**可用宽共同决定，所以"缩小"会同时
        // 让每张卡变小、又让一行塞得下更多张 —— 高度是双重下降的，扫描一遍就够。
        for (float s = hi; s >= lo - 0.0001f; s -= step)
        {
            if (Fits(g.Count, availWidth, availHeight, g.CardWidth, g.CardHeight, g.Gap, s))
            {
                chosen = s;
                found = true;
                break;
            }
        }

        if (!found)
        {
            chosen = lo;
            g.Overflow = true;      // 连下限都放不下 —— 显式暴露，不静默
        }

        int cols = ColumnsFor(g.Count, availWidth, g.CardWidth, g.Gap, chosen);
        int rows = (g.Count + cols - 1) / cols;

        g.Columns = cols;
        g.Rows = rows;
        g.Scale = chosen;
        g.Width = cols * g.CardWidth * chosen + (cols - 1) * g.Gap * chosen;
        g.Height = rows * g.CardHeight * chosen + (rows - 1) * g.Gap * chosen;
        return g;
    }

    /// <summary>
    /// 第 index 张卡的中心（相对网格中心）。
    ///
    /// 整体居中、**行内左对齐** —— 刻意不做"每行各自居中"：那会让最后一行
    /// 比上面几行矮一截居中，看着像金字塔、也让人以为牌序有意义。
    /// </summary>
    public static CardSlot SlotAt(int index, CardGrid grid)
    {
        CardSlot slot;
        slot.X = 0f;
        slot.Y = 0f;

        if (grid.Columns <= 0 || grid.Rows <= 0) return slot;
        if (index < 0 || index >= grid.Count) return slot;

        int col = index % grid.Columns;
        int row = index / grid.Columns;

        float cw = grid.ScaledCardWidth;
        float ch = grid.ScaledCardHeight;
        float gs = grid.ScaledGap;

        float totalW = grid.Columns * cw + (grid.Columns - 1) * gs;
        float totalH = grid.Rows * ch + (grid.Rows - 1) * gs;

        slot.X = -totalW * 0.5f + cw * 0.5f + col * (cw + gs);
        slot.Y = totalH * 0.5f - ch * 0.5f - row * (ch + gs);   // y 向上为正，第一行在顶部
        return slot;
    }

    // ————————————————————————————————————————————————
    //  内部
    // ————————————————————————————————————————————————

    /// <summary>一行能放几张。由"总宽 = cols*卡宽 + (cols-1)*间距 ≤ 可用宽"反解。</summary>
    public static int ColumnsFor(int count, float availWidth, float cardWidth, float gap, float scale)
    {
        if (count <= 0) return 0;

        float unit = (cardWidth + gap) * scale;
        if (unit <= 0.0001f) return count;                  // 退化保护：别除零

        float usable = availWidth + gap * scale;             // (cols-1) 个间距里多算一个
        int cols = (int)(usable / unit);
        if (cols < 1) cols = 1;
        if (cols > count) cols = count;                      // 空列没有意义
        return cols;
    }

    private static bool Fits(int count, float availWidth, float availHeight,
                             float cardWidth, float cardHeight, float gap, float scale)
    {
        int cols = ColumnsFor(count, availWidth, cardWidth, gap, scale);
        if (cols <= 0) return false;

        int rows = (count + cols - 1) / cols;

        float w = cols * cardWidth * scale + (cols - 1) * gap * scale;
        float h = rows * cardHeight * scale + (rows - 1) * gap * scale;

        // 容差 0.01：浮点误差不该让"刚好放得下"被判成放不下
        return w <= availWidth + 0.01f && h <= availHeight + 0.01f;
    }
}
