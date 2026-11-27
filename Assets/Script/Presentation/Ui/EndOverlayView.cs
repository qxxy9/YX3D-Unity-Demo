// L4 表现层 · 结束界面（S69）
//
// 【为什么它必须存在】在此之前，玩家血量归零之后游戏什么都不说：
// 战斗结束 → 回到走廊 → 继续走、继续踩节点（血是 0）。而打死 boss 也只是静默地把层数 +1。
// 一局没有结尾，前面做的所有内容都缺一个"句号"。
//
// 【为什么和开始界面用同一张背景】它们是一件事的两端（进来 / 出去）。
// 共用一张图 + 不同的压暗程度和标题，比两个风格不同的屏更像同一个游戏。
//
// 【为什么统计只写四行】结束界面要回答的是"这一局我干了什么"，
// 不是"把 RunContext 全打印出来"。四行能在一秒内读完：
//   打到第几排 / 打了几场 / 击败几个 / 金币与遗物。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class EndOverlayView : MonoBehaviour
{
    private Text _title;
    private Text _subtitle;
    private readonly List<Text> _lines = new List<Text>();
    private Button _primary;
    private Text _primaryLabel;
    private Button _secondary;
    private Text _secondaryLabel;

    public System.Action PrimaryClicked;
    public System.Action SecondaryClicked;

    public static EndOverlayView Create(Transform parent)
    {
        GameObject go = new GameObject("EndOverlay", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        EndOverlayView view = go.AddComponent<EndOverlayView>();
        view.Build();
        return view;
    }

    /// <summary>
    /// 显示。lines 最多四行统计（多传的会被丢弃 —— 版面是固定的，不做滚动）。
    /// </summary>
    public void Show(bool defeat, string subtitle, IList<string> lines,
                     string primaryLabel, string secondaryLabel)
    {
        _title.text = defeat ? "陨落" : "通关";
        _title.color = defeat
            ? new Color(0.86f, 0.55f, 0.50f)
            : new Color(0.94f, 0.86f, 0.60f);

        _subtitle.text = subtitle ?? "";

        for (int i = 0; i < _lines.Count; i++)
        {
            bool used = lines != null && i < lines.Count;
            _lines[i].gameObject.SetActive(used);
            if (used) _lines[i].text = lines[i];
        }

        _primaryLabel.text = primaryLabel;
        _secondaryLabel.text = secondaryLabel ?? "";
        _secondary.gameObject.SetActive(!string.IsNullOrEmpty(secondaryLabel));

        gameObject.SetActive(true);
        transform.SetAsLastSibling();
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    public bool IsOpen { get { return gameObject.activeSelf; } }

    // ———————————————————————————————————————————————— 构建

    private void Build()
    {
        UiRoot.Ensure();

        RectTransform root = (RectTransform)transform;
        UiKit.Stretch(root);

        // 和开始界面同一张图，但压得更狠：这一屏的重点是数字，不是风景。
        Sprite art = Resources.Load<Sprite>("UI/StartBackground");

        RectTransform bgRoot = UiKit.Rect("Background", root);
        UiKit.Stretch(bgRoot);

        Image tone = UiKit.Panel("Tone", bgRoot, 0, new Color(0.05f, 0.045f, 0.05f, 1f));
        UiKit.Stretch(tone.rectTransform);
        tone.raycastTarget = false;

        if (art != null)
        {
            RectTransform artRt = UiKit.Rect("Art", bgRoot);
            artRt.anchorMin = new Vector2(0.5f, 0.5f);
            artRt.anchorMax = new Vector2(0.5f, 0.5f);
            artRt.pivot = new Vector2(0.5f, 0.5f);
            artRt.sizeDelta = Vector2.zero;

            Image image = artRt.gameObject.AddComponent<Image>();
            image.sprite = art;
            image.color = new Color(0.72f, 0.70f, 0.72f, 1f);   // 稍压一点饱和与亮度
            image.raycastTarget = false;

            AspectRatioFitter fit = artRt.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = art.rect.width / Mathf.Max(1f, art.rect.height);
        }

        Image scrim = UiKit.Panel("Scrim", root, 0, new Color(0.02f, 0.02f, 0.025f, 0.72f));
        scrim.sprite = UiSprites.Solid();
        UiKit.Stretch(scrim.rectTransform);
        scrim.raycastTarget = true;

        _title = UiKit.Label("Title", root, 76, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        UiKit.Anchor(_title.rectTransform, 0.5f, 0.5f, new Vector2(0f, 214f), new Vector2(1200f, 100f));
        _title.text = "";
        AddShadow(_title, 0.8f);

        _subtitle = UiKit.Label("Subtitle", root, 20, FontStyle.Normal, TextAnchor.MiddleCenter,
                                new Color(0.72f, 0.73f, 0.78f));
        UiKit.Anchor(_subtitle.rectTransform, 0.5f, 0.5f, new Vector2(0f, 148f), new Vector2(1200f, 28f));
        AddShadow(_subtitle, 0.85f);

        // 四行统计：固定位置建好，Show 时按需开关。
        // 【为什么不动态建】建/销毁 Text 会在结束这一帧造成一次布局抖动，
        // 而这一屏正是玩家盯着看的时刻。
        for (int i = 0; i < 4; i++)
        {
            Text line = UiKit.Label("Line" + i, root, 19, FontStyle.Normal, TextAnchor.MiddleCenter,
                                    new Color(0.88f, 0.86f, 0.80f));
            UiKit.Anchor(line.rectTransform, 0.5f, 0.5f,
                         new Vector2(0f, 78f - i * 30f), new Vector2(1200f, 26f));
            line.text = "";
            line.gameObject.SetActive(false);
            AddShadow(line, 0.85f);
            _lines.Add(line);
        }

        _primary = MakeButton("Primary", root, new Vector2(0f, -96f), new Vector2(360f, 68f),
                              new Color(0.20f, 0.42f, 0.34f), out _primaryLabel);
        _primary.onClick.AddListener(delegate { if (PrimaryClicked != null) PrimaryClicked(); });

        _secondary = MakeButton("Secondary", root, new Vector2(0f, -180f), new Vector2(300f, 52f),
                                new Color(0.26f, 0.26f, 0.30f), out _secondaryLabel);
        _secondary.onClick.AddListener(delegate { if (SecondaryClicked != null) SecondaryClicked(); });

        gameObject.SetActive(false);
    }

    private static void AddShadow(Text text, float alpha)
    {
        if (text == null) return;

        Shadow shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, alpha);
        shadow.effectDistance = new Vector2(0f, -2f);
        shadow.useGraphicAlpha = true;
    }

    private Button MakeButton(string name, Transform parent, Vector2 pos, Vector2 size,
                              Color tint, out Text label)
    {
        RectTransform rt = UiKit.Rect(name, parent);
        UiKit.Anchor(rt, 0.5f, 0.5f, pos, size);

        Image bg = UiKit.Panel("Bg", rt, 12, tint);
        UiKit.Stretch(bg.rectTransform);
        bg.raycastTarget = true;

        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;

        label = UiKit.Label("Label", rt, 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        UiKit.Stretch(label.rectTransform);
        label.text = "";

        return button;
    }
}
