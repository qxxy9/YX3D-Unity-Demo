// L4 表现层 · UI 小零件（运行时搭界面用）
//
// 【为什么要有这个文件】
// S27 之前每个 View 都自带一份 NewRect / Place / Stretch / NewText ——
// 三份同名私有方法，改一处对齐规则要改三遍，而且它们**看起来**一样、细节各不同
// （锚点、pivot、是否 raycastTarget）。界面越多，这种"各自复制一份"越贵。
//
// 这里只放"没有设计判断"的东西：矩形、圆角块、条、文字。
// 一旦某个控件有业务含义（血量怎么变色、意图怎么排版），它必须回到自己的 View 里 ——
// 放进来就会变成"谁都能改的公共垃圾桶"。
//
// 【约定】
//   · 所有控件默认 `raycastTarget = false`，需要接点击的显式打开；
//     uGUI 的透明图默认会挡射线，漏掉一次就是"牌点不动"（S22 踩过）。
//   · 锚点一律用 `Anchor` 显式写，不用 layout group ——
//     这些面板尺寸都是设计值，自动布局会让像素位置随内容跳动。

using UnityEngine;
using UnityEngine.UI;

public static class UiKit
{
    public static RectTransform Rect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    /// <summary>左上角为锚点的定位（本项目绝大多数面板都按"离左上角多远"来摆）。</summary>
    public static void Place(RectTransform rt, float x, float top, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -top);
        rt.sizeDelta = new Vector2(w, h);
    }

    public static void Anchor(RectTransform rt, float ax, float ay, Vector2 offset, Vector2 size)
    {
        rt.anchorMin = new Vector2(ax, ay);
        rt.anchorMax = new Vector2(ax, ay);
        rt.pivot = new Vector2(ax, ay);
        rt.anchoredPosition = offset;
        rt.sizeDelta = size;
    }

    public static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    public static Text Label(string name, Transform parent, int size, FontStyle style,
                             TextAnchor anchor, Color color)
    {
        RectTransform rt = Rect(name, parent);
        Text t = rt.gameObject.AddComponent<Text>();
        t.font = UiRoot.UiFont;
        // 字号统一走主题缩放：20 个视图里写的是相对大小（13 小字 / 17 正文 / 34 标题），
        // 于是"整体放大一点"只需要改资产里一个数，相对关系不会乱。
        t.fontSize = UiTheme.Font(size);
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = color;
        t.supportRichText = true;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    /// <summary>圆角实心块（面板底 / 徽章底 / 血条槽）。</summary>
    /// <summary>
    /// 圆角纯色块。**这是"装饰"用的：raycastTarget 被关掉了。**
    ///
    /// 【要当按钮用的必须自己打开】2026-10-22 真机踩到：商店面板的「离开」和货位行
    /// 都用它建，结果整个面板一个都点不动 —— 不是布局、不是 EventSystem，
    /// 而是这些 Image 从来没有接收射线的资格。而同一块面板里的压暗层因为**显式**
    /// 设了 raycastTarget = true，反而把全屏点击都吃掉了。
    /// 一句话：**能看见 ≠ 能点**，网格与命中在 uGUI 里是两套东西。
    /// </summary>
    public static Image Panel(string name, Transform parent, int radius, Color color)
    {
        RectTransform rt = Rect(name, parent);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = UiSprites.FillRect(UiTheme.Radius(radius));
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>圆角描边块（面板边缘）。铺满父级，不带内边距。</summary>
    public static Image Edge(string name, Transform parent, int radius, int width, Color color)
    {
        Image img = Panel(name, parent, radius, color);
        img.sprite = UiSprites.OutlineRect(UiTheme.Radius(radius), UiTheme.EdgeWidth(width));
        Stretch(img.rectTransform);
        return img;
    }

    /// <summary>圆（能量球 / 状态点）。</summary>
    public static Image Circle(string name, Transform parent, int diameter, Color color)
    {
        RectTransform rt = Rect(name, parent);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = UiSprites.FillCircle(diameter);
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>圆环（能量球外圈）。</summary>
    public static Image Ring(string name, Transform parent, int diameter, int width, Color color)
    {
        RectTransform rt = Rect(name, parent);
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = UiSprites.OutlineCircle(diameter, UiTheme.EdgeWidth(width));
        img.color = color;
        img.raycastTarget = false;
        Stretch(rt);
        return img;
    }
}
