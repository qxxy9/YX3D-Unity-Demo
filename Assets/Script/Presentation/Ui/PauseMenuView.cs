// 表现层 · 局内暂停菜单（S130）
//
// 【为什么必须有】
// 之前只有 F10 一个隐藏快捷键能回开始界面，而且它**不存档** ——
// 按下去当前这局就没了。玩家想在局内退出、或者调一下音量，没有任何入口。
//
// 这个菜单做三件事，不多做：
//   1. 继续（Esc 再按一次也关）
//   2. 音乐 / 音效两条音量（分开存 PlayerPrefs）
//   3. 保存并回到开始界面
//
// 【为什么音量只有两条】底噪归"音乐"那一档 —— 它和 BGM 同属氛围，
// 不是"我做了什么"的反馈。玩家想的是"吵不吵"，不是"是哪种声音"。
//
// 【为什么打开时要 timeScale = 0】回合制战斗本身不动，但第一人称是可以一直走的。
// 不冻结的话，菜单开着玩家还能在走廊里跑。
//
// 【★ 关于 sprite = UiSprites.Solid()】
// UiKit.Panel 只负责建一个带 Image 的节点 + 圆角，**不设 sprite**。
// 而 uGUI 的 Image 在 sprite 为 null 时**什么都不画** —— 于是遮罩和面板背景
// 会完全透明，看起来像"菜单没背景、只有几行字飘在场景上"。
// 每一块纯色都要显式给 Solid()，这是本项目里所有纯色面板的共同前提。

using System;
using UnityEngine;
using UnityEngine.UI;

public sealed class PauseMenuView : MonoBehaviour
{
    private const float PanelW = 560f;
    private const float PanelH = 540f;

    private static readonly Color PanelBg = new Color(0.10f, 0.105f, 0.125f, 0.98f);
    private static readonly Color TrackBg = new Color(0.17f, 0.175f, 0.20f);
    private static readonly Color FillCol = new Color(0.62f, 0.52f, 0.30f);
    private static readonly Color HandleCol = new Color(0.94f, 0.91f, 0.83f);

    /// <summary>点了「继续」。</summary>
    public Action ResumeRequested;

    /// <summary>点了「回主界面」—— 宿主负责存档与切场景。</summary>
    public Action MenuRequested;

    private GameObject _panel;
    private Text _musicValue;
    private Text _sfxValue;
    private Text _sensValue;

    /// <summary>整个视图是否可见（含遮罩）。</summary>
    public bool Visible { get { return gameObject.activeSelf; } }

    public static PauseMenuView Create(Transform parent)
    {
        GameObject go = new GameObject("PauseMenu", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        PauseMenuView view = go.AddComponent<PauseMenuView>();
        view.Build();
        view.Hide();
        return view;
    }

    /// <summary>
    /// 【S130 修：必须关整个 gameObject，不能只关面板】
    /// 遮罩（Scrim）是 root 的直接子节点，原先只 SetActive 面板的话，
    /// 遮罩会**一直留在屏幕上** —— 表现为"游戏一开始就全黑、卡牌点不动，但 Esc 又能打开菜单"。
    /// 现在关的是自己这个节点，遮罩、面板、按钮一起走。
    /// </summary>
    public void Show()
    {
        gameObject.SetActive(true);
        RefreshValues();
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    // ———————————————————————————————————————————————— 构建

    private void Build()
    {
        RectTransform root = (RectTransform)transform;
        UiKit.Stretch(root);

        // 遮罩：铺满全屏，挡住下面所有点击。
        // raycastTarget 必须开 —— 不然菜单开着还能点到后面的牌和按钮。
        // 【★ 必须是 Simple】UiKit.Panel 默认给 Image.Type.Sliced，而 Sliced 要求 sprite 带 border。
        // Solid() 是一张 4×4 无边框的图 —— Sliced + 无 border 在 Unity 里**什么都画不出来**，
        // 而且不报错。表现就是"遮罩尺寸、颜色全对，屏幕上却一点没变暗"。
        Image scrim = UiKit.Panel("Scrim", root, 0, new Color(0.03f, 0.03f, 0.035f, 0.82f));
        // 【不覆盖 sprite】Panel 给的 FillRect 是能画的；覆盖成 Solid() 之后反而不渲染。
        scrim.type = Image.Type.Simple;
        UiKit.Stretch(scrim.rectTransform);
        scrim.raycastTarget = true;

        RectTransform panel = UiKit.Rect("Panel", root);
        UiKit.Anchor(panel, 0.5f, 0.5f, Vector2.zero, new Vector2(PanelW, PanelH));
        _panel = panel.gameObject;

        // 【不要设 Solid】Panel 已经给了带圆角的 FillRect —— 覆盖成纯色方块会把圆角抹平。
        Image bg = UiKit.Panel("Bg", panel, 18, PanelBg);
        UiKit.Stretch(bg.rectTransform);
        bg.raycastTarget = true;

        Image edge = UiKit.Edge("Edge", panel, 18, 2, new Color(1f, 1f, 1f, 0.10f));
        if (edge != null) edge.raycastTarget = false;

        Text title = UiKit.Label("Title", panel, 30, FontStyle.Bold, TextAnchor.MiddleCenter,
                                 new Color(0.93f, 0.90f, 0.80f));
        UiKit.Anchor(title.rectTransform, 0.5f, 0.5f, new Vector2(0f, 190f), new Vector2(PanelW - 40f, 42f));
        title.text = "暂停";

        Text hint = UiKit.Label("Hint", panel, 14, FontStyle.Normal, TextAnchor.MiddleCenter,
                                new Color(0.58f, 0.60f, 0.66f));
        UiKit.Anchor(hint.rectTransform, 0.5f, 0.5f, new Vector2(0f, 162f), new Vector2(PanelW - 40f, 20f));
        hint.text = "按 Esc 继续游戏";

        // ——— 音量两条 + 灵敏度一条 ———
        MakeRow(panel, "音乐", 128f, 0f, 1f, MusicPlayer.Volume,
                Percent, delegate (float v) { MusicPlayer.Volume = v; RefreshValues(); }, out _musicValue);

        MakeRow(panel, "音效", 62f, 0f, 1f, SfxPlayer.Volume,
                Percent, delegate (float v) { SfxPlayer.Volume = v; RefreshValues(); }, out _sfxValue);

        MakeRow(panel, "鼠标灵敏度", 0f, PlayerInputReader.MinSensitivity, PlayerInputReader.MaxSensitivity,
                PlayerInputReader.Sensitivity, OneDecimal,
                delegate (float v) { PlayerInputReader.Sensitivity = v; RefreshValues(); }, out _sensValue);

        // ——— 按钮 ———
        Button resume = MakeButton("Resume", panel, new Vector2(0f, -112f), new Vector2(340f, 60f),
                                   new Color(0.20f, 0.42f, 0.34f));
        resume.onClick.AddListener(delegate
        {
            Hide();
            if (ResumeRequested != null) ResumeRequested();
            else Time.timeScale = 1f;
        });
        SetButtonLabel(resume, "继续");

        Button menu = MakeButton("Menu", panel, new Vector2(0f, -196f), new Vector2(320f, 48f),
                                 new Color(0.26f, 0.19f, 0.19f));
        menu.onClick.AddListener(delegate
        {
            Hide();
            if (MenuRequested != null) MenuRequested();
        });
        SetButtonLabel(menu, "保存并回到开始界面");
    }

    private static string Percent(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }

    private static string OneDecimal(float v) { return v.ToString("0.0"); }

    /// <summary>
    /// 一行：左边标签 + 右边数值 + 下面整条滑条。
    /// 【为什么带 min/max】音量是 0–1，鼠标灵敏度是 0.5–6.0 —— 滑条不能假设归一化。
    /// </summary>
    private void MakeRow(Transform parent, string label, float y,
                         float min, float max, float initial,
                         Func<float, string> format,
                         UnityEngine.Events.UnityAction<float> onChange, out Text valueText)
    {
        Text name = UiKit.Label(label, parent, 19, FontStyle.Normal, TextAnchor.MiddleLeft,
                                new Color(0.82f, 0.84f, 0.88f));
        UiKit.Anchor(name.rectTransform, 0.5f, 0.5f, new Vector2(-170f, y), new Vector2(160f, 26f));
        name.text = label;

        valueText = UiKit.Label("Val", parent, 17, FontStyle.Bold, TextAnchor.MiddleRight,
                                new Color(0.72f, 0.74f, 0.80f));
        UiKit.Anchor(valueText.rectTransform, 0.5f, 0.5f, new Vector2(196f, y), new Vector2(96f, 26f));
        if (valueText != null) valueText.text = format(initial);

        MakeSlider("Slider_" + label, parent, new Vector2(0f, y - 30f), min, max, initial, onChange);
    }

    private void MakeSlider(string name, Transform parent, Vector2 pos,
                            float min, float max, float value,
                            UnityEngine.Events.UnityAction<float> onChange)
    {
        RectTransform rt = UiKit.Rect(name, parent);
        UiKit.Anchor(rt, 0.5f, 0.5f, pos, new Vector2(440f, 22f));

        Image track = UiKit.Panel("Track", rt, 10, TrackBg);
        UiKit.Stretch(track.rectTransform);
        track.raycastTarget = false;

        // 已填充：它的宽度由 Slider 根据 anchor 自动改
        RectTransform fillArea = UiKit.Rect("FillArea", rt);
        fillArea.anchorMin = new Vector2(0f, 0.30f);
        fillArea.anchorMax = new Vector2(1f, 0.70f);
        fillArea.offsetMin = new Vector2(8f, 0f);
        fillArea.offsetMax = new Vector2(-8f, 0f);

        Image fill = UiKit.Panel("Fill", fillArea, 8, FillCol);
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = Vector2.zero;
        fill.rectTransform.offsetMax = Vector2.zero;
        fill.raycastTarget = false;

        // 手柄：拖动的时候只有它需要吃射线
        RectTransform handleArea = UiKit.Rect("HandleArea", rt);
        handleArea.anchorMin = new Vector2(0f, 0f);
        handleArea.anchorMax = new Vector2(1f, 1f);
        handleArea.offsetMin = new Vector2(12f, 0f);
        handleArea.offsetMax = new Vector2(-12f, 0f);

        Image handle = UiKit.Panel("Handle", handleArea, 11, HandleCol);
        handle.rectTransform.sizeDelta = new Vector2(22f, 22f);
        handle.raycastTarget = true;

        Slider slider = rt.gameObject.AddComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = Mathf.Max(min + 0.0001f, max);
        slider.value = Mathf.Clamp(value, min, max);
        if (onChange != null) slider.onValueChanged.AddListener(onChange);
    }

    private Button MakeButton(string name, Transform parent, Vector2 pos, Vector2 size, Color tint)
    {
        RectTransform rt = UiKit.Rect(name, parent);
        UiKit.Anchor(rt, 0.5f, 0.5f, pos, size);

        Image bg = UiKit.Panel("Bg", rt, 12, tint);
        UiKit.Stretch(bg.rectTransform);
        bg.raycastTarget = true;

        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;

        Text label = UiKit.Label("Label", rt, 22, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        UiKit.Stretch(label.rectTransform);
        label.raycastTarget = false;
        label.text = "";

        return button;
    }

    private static void SetButtonLabel(Button button, string text)
    {
        Text label = button != null ? button.GetComponentInChildren<Text>() : null;
        if (label != null) label.text = text;
    }

    private void RefreshValues()
    {
        if (_musicValue != null) _musicValue.text = Percent(MusicPlayer.Volume);
        if (_sfxValue != null) _sfxValue.text = Percent(SfxPlayer.Volume);
        if (_sensValue != null) _sensValue.text = OneDecimal(PlayerInputReader.Sensitivity);
    }
}
