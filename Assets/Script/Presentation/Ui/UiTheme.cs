// L4 表现层 · UI 主题的读取层（S55）
//
// 【三层关系】
//   代码（结构）  →  UiKit.Panel(..., radius: 10, color: 具体值)
//   主题（数值）  →  UiTheme.Radius(10) / UiTheme.Font(17) / UiTheme.Gold
//   资产（可调）  →  Resources/UiStyle.asset
//
// 【为什么所有方法都要判 Style == null】资产可能被删、被改名、还没生成。
// 那时候必须**静默回退默认值**，游戏照常跑 —— 主题是可选的调参入口，不是运行依赖。
// 反过来说：如果这里抛异常或返回 0，表现会是"整个 UI 字号变 0"这种灾难，
// 而原因只是少了一个 .asset。
//
// 【为什么缩放而不是绝对值】视图里写的是 `Size = 17`，它们之间有相对关系
// （17 是正文、13 是小字、34 是标题）。改成"资产里存三个绝对字号"就丢掉了这层关系，
// 而且每加一处文字都要先去资产里加一个字段。缩放保住相对关系，一处改全局动。

using UnityEngine;

public static class UiTheme
{
    /// <summary>当前生效的主题。null = 用代码默认值。</summary>
    public static UiStyleAsset Style { get; private set; }

    public static bool Loaded { get { return Style != null; } }

    public static void Load(UiStyleAsset style) { Style = style; }

    // ——— 缩放 ———

    public static int Font(int size)
    {
        if (Style == null) return size;
        return Mathf.Max(6, Mathf.RoundToInt(size * Style.fontScale));
    }

    public static int Radius(int radius)
    {
        if (Style == null || radius <= 0) return radius;
        return Mathf.Max(0, Mathf.RoundToInt(radius * Style.cornerScale));
    }

    public static int EdgeWidth(int width)
    {
        if (Style == null) return width;
        return Mathf.Max(1, Mathf.RoundToInt(width * Style.edgeScale));
    }

    // ——— 强调色（未载入时用与资产默认值相同的常量） ———

    public static Color CardAttack
    {
        get { return Style != null ? Style.cardAttack : new Color(0.85f, 0.35f, 0.19f); }
    }

    public static Color CardSkill
    {
        get { return Style != null ? Style.cardSkill : new Color(0.22f, 0.54f, 0.87f); }
    }

    public static Color CardPower
    {
        get { return Style != null ? Style.cardPower : new Color(0.50f, 0.47f, 0.87f); }
    }

    public static Color CardEvent
    {
        get { return Style != null ? Style.cardEvent : new Color(0.39f, 0.60f, 0.13f); }
    }

    public static Color Hp
    {
        get { return Style != null ? Style.hp : new Color(0.78f, 0.25f, 0.22f); }
    }

    public static Color Block
    {
        get { return Style != null ? Style.block : new Color(0.30f, 0.53f, 0.78f); }
    }

    public static Color Energy
    {
        get { return Style != null ? Style.energy : new Color(0.93f, 0.74f, 0.32f); }
    }

    public static Color Gold
    {
        get { return Style != null ? Style.gold : new Color(0.96f, 0.80f, 0.36f); }
    }

    /// <summary>启动时打一行，确认主题到底有没有被读到。</summary>
    public static string Describe()
    {
        if (Style == null) return "未载入（用代码默认值）";

        return "字号 ×" + Style.fontScale.ToString("F2")
             + "，圆角 ×" + Style.cornerScale.ToString("F2")
             + "，描边 ×" + Style.edgeScale.ToString("F2");
    }
}
