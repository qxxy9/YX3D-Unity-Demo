// L4 表现层 · 开始界面（S67）
//
// 【为什么是"覆盖层"而不是一个独立场景】主角、地图、战斗全都装配在 SampleScene 里。
// 单开一个开始场景，就得把"进游戏"做成一次场景切换，而切换后还要把已经装配好的
// 那一大坨（Flow / 节点 / UI）重来一遍 —— 那是把复杂度花在流程上，不是花在游戏上。
//
// 【为什么它在"局已经建好之后"才显示】恢复存档的那条路（S66）本来就是"开局即恢复"。
// 让开始界面压在它上面，"继续"就只是"关掉这一层"，零成本、零重复逻辑。
// 代价是：界面显示期间局已经在后台跑着（玩家能看见走廊），所以必须锁输入。
//
// 【为什么"新的一局"要点两次】它会覆盖已有存档。第二次点击时按钮文字会变，
// 这是唯一一个不弹第二个面板就能表达"这一步不可撤销"的办法。

using UnityEngine;
using UnityEngine.UI;

public class StartOverlayView : MonoBehaviour
{
    private Text _summary;
    private Text _primaryLabel;
    private Text _secondaryLabel;
    private Text _footer;

    private Button _primary;
    private Button _secondary;
    private Button _codex;

    private bool _confirmingNewRun;

    public System.Action ContinueClicked;
    public System.Action NewRunClicked;

    /// <summary>点「图鉴」（S104）。</summary>
    public System.Action CodexClicked;

    public static StartOverlayView Create(Transform parent)
    {
        GameObject go = new GameObject("StartOverlay", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        StartOverlayView view = go.AddComponent<StartOverlayView>();
        view.Build();
        return view;
    }

    /// <summary>
    /// 接管**场景里已经摆好的**那套 UI（S75）。
    ///
    /// 【为什么要有这条路】原来整个界面是代码搭的，想在编辑器里拖一下标题位置、换个按钮大小
    /// 都只能改代码再进 Play 看。现在可以先用「Tools/烘焙开始界面到场景」把层级生成出来、
    /// 之后就在场景里直接调，运行时这里只做"按名字把控件接上"。
    ///
    /// 【按名字找，不按索引】名字是这套层级的契约（Summary / Primary/Label …）。
    /// 改名字会让这里返回 false，然后回退到代码构建 —— 表现是"界面冒出一份新的"，
    /// 比"静默丢掉绑定"更容易发现。
    /// </summary>
    public bool BindExisting()
    {
        _summary = FindComponent<Text>("Summary");
        _footer = FindComponent<Text>("Footer");
        _primaryLabel = FindComponent<Text>("Primary/Label");
        _secondaryLabel = FindComponent<Text>("Secondary/Label");
        _primary = FindComponent<Button>("Primary");
        _secondary = FindComponent<Button>("Secondary");

        if (_summary == null || _footer == null || _primaryLabel == null || _secondaryLabel == null
            || _primary == null || _secondary == null)
        {
            Debug.LogWarning("[StartOverlay] 场景里的层级不完整（需要 Summary / Footer / "
                             + "Primary(+Label) / Secondary(+Label)）—— 回退到代码构建。", this);
            return false;
        }

        _primary.onClick.AddListener(OnPrimary);
        _secondary.onClick.AddListener(OnSecondary);

        // 【烘焙界面里通常没有「图鉴」】它是 S104 才加的，而场景里的那套 UI 是更早烘的。
        // 找不到就**当场补一个**，而不是让"图鉴按钮只在非烘焙路径下存在"——
        // 那种差别会让"我这台机器上没有图鉴"变成一个查不出来的谜。
        //
        // 【★ S110：位置不能再写死】烘焙出来的那套是**手工调过的**：场景里实测
        // Primary (0,−40) 360×68、Secondary (0,−142) 360×68，而代码默认是 (0,−36)/(0,−116)、340×64。
        // 原来这里硬编码 (0,−196)/340×64，于是运行时补出来的图鉴按钮比烘焙版窄一圈、位置还偏 ——
        // 表现是"两个旧按钮 + 一个明显没对齐的新按钮"。用户看到这个就只能重新烘焙一次，
        // 而重烘焙会把他的手工布局整个推翻（ClearOld 删了重建，回到代码默认值）。
        // 这就是"每次改完都要重新烘焙"的真正原因。
        //
        // 现在按 Secondary 的**实际矩形**往下推一格：不论烘焙版是什么位置和尺寸，补出来的都对齐。
        _codex = FindComponent<Button>("Codex");
        if (_codex == null)
        {
            RectTransform secRt = (RectTransform)_secondary.transform;
            RectTransform priRt = (RectTransform)_primary.transform;

            Vector2 size = secRt.sizeDelta;

            // 步距 = Primary 与 Secondary 的实际间距（同一套布局里的自然节奏）。
            // 算不出来（比如两者重叠）就退回"一个按钮高 + 32"。
            float step = priRt.anchoredPosition.y - secRt.anchoredPosition.y;
            if (step <= size.y * 0.5f) step = size.y + 32f;

            Vector2 pos = secRt.anchoredPosition + new Vector2(0f, -step);

            Text codexLabel;
            _codex = MakeButton("Codex", transform, "图鉴", pos, size,
                                new Color(0.22f, 0.23f, 0.28f), out codexLabel);
        }

        _codex.onClick.AddListener(OnCodex);

        return true;
    }

    private T FindComponent<T>(string path) where T : Component
    {
        Transform t = transform.Find(path);
        return t != null ? t.GetComponent<T>() : null;
    }

    /// <summary>显示。hasSave = 有可继续的存档（决定按钮是"继续/新的一局"还是单个"开始"）。</summary>
    public void Show(bool hasSave, string summary, string footer)
    {
        _confirmingNewRun = false;

        _summary.text = string.IsNullOrEmpty(summary) ? "" : summary;
        _footer.text = footer ?? "";

        _primaryLabel.text = hasSave ? "继续" : "开始";
        _secondaryLabel.text = "新的一局";
        _secondary.gameObject.SetActive(hasSave);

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

        // ——— 背景（S69）———
        // Resources/UI/StartBackground 是一张 16:9 的走廊插画（对着游戏里那条走廊画的）。
        // 缺图时退回纯深色 —— 这条兜底很重要：美术资源不进版本库时，界面不该变成透明。
        //
        // 【为什么用 AspectRatioFitter 而不是直接拉伸】图是 16:9，屏幕不一定是。
        // 直接拉会在超宽屏上把人拉扁；EnvelopeParent 是"cover"语义：保持比例、铺满、多余的裁掉。
        Sprite art = Resources.Load<Sprite>("UI/StartBackground");

        RectTransform bgRoot = UiKit.Rect("Background", root);
        UiKit.Stretch(bgRoot);

        Image tone = UiKit.Panel("Tone", bgRoot, 0, new Color(0.045f, 0.043f, 0.055f, 1f));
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
            image.raycastTarget = false;

            AspectRatioFitter fit = artRt.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = art.rect.width / Mathf.Max(1f, art.rect.height);
        }

        // 压暗一层：插画本身偏暗，但标题和按钮还是需要稳定的对比度。
        // raycastTarget 打开 —— 它是最上面那层铺满屏的东西，负责挡住下面的一切点击。
        Image scrim = UiKit.Panel("Scrim", root, 0, new Color(0.02f, 0.021f, 0.028f, 0.42f));
        scrim.sprite = UiSprites.Solid();
        UiKit.Stretch(scrim.rectTransform);
        scrim.raycastTarget = true;

        Text title = UiKit.Label("Title", root, 72, FontStyle.Bold, TextAnchor.MiddleCenter,
                                 new Color(0.96f, 0.93f, 0.84f));
        UiKit.Anchor(title.rectTransform, 0.5f, 0.5f, new Vector2(0f, 168f), new Vector2(1200f, 96f));
        title.text = "YX3D";
        AddShadow(title, 0.75f);

        Text subtitle = UiKit.Label("Subtitle", root, 20, FontStyle.Normal, TextAnchor.MiddleCenter,
                                    new Color(0.62f, 0.64f, 0.70f));
        UiKit.Anchor(subtitle.rectTransform, 0.5f, 0.5f, new Vector2(0f, 108f), new Vector2(1200f, 30f));
        subtitle.text = "第一人称 3D 卡牌 · 爬塔";

        _summary = UiKit.Label("Summary", root, 18, FontStyle.Normal, TextAnchor.MiddleCenter,
                               new Color(0.86f, 0.84f, 0.78f));
        UiKit.Anchor(_summary.rectTransform, 0.5f, 0.5f, new Vector2(0f, 46f), new Vector2(1200f, 28f));
        _summary.text = "";
        AddShadow(_summary, 0.85f);

        // 【S107：三个按钮统一成同一尺寸】原来是 360×68 / 280×52 / 240×48 三档，
        // 看上去像"排版没对齐"而不是"主次分明"。现在统一 340×64，主次只靠**颜色**区分 ——
        // 尺寸是结构，颜色是层级，这两件事不该混着用。
        const float buttonW = 340f;
        const float buttonH = 64f;

        _primary = MakeButton("Primary", root, "开始", new Vector2(0f, -36f), new Vector2(buttonW, buttonH),
                              new Color(0.20f, 0.42f, 0.34f), out _primaryLabel);
        _primary.onClick.AddListener(OnPrimary);

        _secondary = MakeButton("Secondary", root, "新的一局", new Vector2(0f, -116f), new Vector2(buttonW, buttonH),
                                new Color(0.32f, 0.20f, 0.20f), out _secondaryLabel);
        _secondary.onClick.AddListener(OnSecondary);

        // 图鉴（S104）：位置固定在"新的一局"下面一格，**不随有无存档移动** ——
        // 它是"看看这游戏里有什么"，和"要不要续上"是两件事，不该跟着按钮组跳来跳去。
        Text codexLabel;
        _codex = MakeButton("Codex", root, "图鉴", new Vector2(0f, -196f), new Vector2(buttonW, buttonH),
                            new Color(0.22f, 0.23f, 0.28f), out codexLabel);
        _codex.onClick.AddListener(OnCodex);

        _footer = UiKit.Label("Footer", root, 14, FontStyle.Normal, TextAnchor.MiddleCenter,
                              new Color(0.45f, 0.46f, 0.50f));
        UiKit.Anchor(_footer.rectTransform, 0.5f, 0f, new Vector2(0f, 40f), new Vector2(1200f, 22f));
        _footer.text = "";

        // ——— 黑夜模式（S114：入口已移除）———
        // 它现在是**存档属性**，读档按存档走；新局按 NightModeSetting 里记住的值。
        // 界面上不再提供开关：用户明确"主界面那个选项可以去掉"。
        // 想整体关掉这个玩法，改 MarkerStyle.nightMode（开发者开关）。
    }

    /// <summary>
    /// 给文字加一层投影。
    ///
    /// 【为什么需要】背景换成插画之后，标题和进度行会压在"亮处的蘑菇/雾"上 ——
    /// 有些区域的亮度比文字还高，纯色字直接糊掉。投影比"再加一层黑幕"好在：
    /// 它只在字周围压暗，不会把整张图都调灰。
    /// </summary>
    private static void AddShadow(Text text, float alpha)
    {
        if (text == null) return;

        Shadow shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, alpha);
        shadow.effectDistance = new Vector2(0f, -2f);
        shadow.useGraphicAlpha = true;
    }

    private Button MakeButton(string name, Transform parent, string label, Vector2 pos, Vector2 size,
                              Color tint, out Text text)
    {
        RectTransform rt = UiKit.Rect(name, parent);
        UiKit.Anchor(rt, 0.5f, 0.5f, pos, size);

        Image bg = UiKit.Panel("Bg", rt, 12, tint);
        // 【必须 Stretch】UiKit.Panel 造出来的 Rect 尺寸是 0（它只负责"一块带圆角的图"），
        // 铺满是调用方的事。忘了这一步的症状是"按钮能点、但看不见" —— 命中区还在。
        UiKit.Stretch(bg.rectTransform);
        bg.raycastTarget = true;      // UiKit.Panel 默认关射线，按钮底图必须打开

        // 悬停/按下的颜色变化靠 Button 的 ColorTint 默认过渡（targetGraphic = bg）。
        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;

        text = UiKit.Label("Label", rt, 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        UiKit.Stretch(text.rectTransform);
        text.text = label;

        return button;
    }


    // ———————————————————————————————————————————————— 交互

    private void OnPrimary()
    {
        if (ContinueClicked != null) ContinueClicked();
    }

    private void OnCodex()
    {
        if (CodexClicked != null) CodexClicked();
    }

    private void OnSecondary()
    {
        // 第一次点击只是"把手放上去"，第二次才真的覆盖。
        if (!_confirmingNewRun)
        {
            _confirmingNewRun = true;
            _secondaryLabel.text = "再点一次：覆盖存档";
            return;
        }

        if (NewRunClicked != null) NewRunClicked();
    }
}
