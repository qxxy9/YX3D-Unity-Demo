// L4 表现层 · 角色选择（S102）
//
// 【为什么它在开始界面之后、而不是并排在一起】开始界面的"继续 / 新的一局"是**流程**决策，
// 角色是**这一局的内容**决策。混在一屏里，玩家会分不清"我点角色会不会把存档覆盖掉"。
// 分成两层之后，顺序本身就在回答这个问题：先决定"要不要开新局"，再决定"用谁"。
//
// 【为什么是纯渲染，不查卡库/遗物表】它只接收已经拼好的字符串。
// 这样这一页不依赖内容层 —— 内容改了（换卡名、换遗物描述）不需要动界面，
// 而"摘要怎么写"留在 StartSceneHost 一处，不会出现"界面里写的和实际发的不一致"。
// 这类不一致最恶心：玩家按摘要选了角色，进游戏发现起手牌不是那几张。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>选择界面上的一张角色卡（已拼好的文字，View 只负责摆）。</summary>
public struct CharacterChoice
{
    public string Id;
    public string Name;
    public string Tagline;
    public string RelicLine;
    public string AccentHex;
}

public class CharacterSelectView : MonoBehaviour
{
    /// <summary>选了谁。参数是角色 id。</summary>
    public System.Action<string> Chosen;

    /// <summary>点了返回。</summary>
    public System.Action Cancelled;

    /// <summary>黑夜模式的勾（S112）。只存 Tick，框和文字建完就不动了。</summary>
    private Image _nightTick;

    public static CharacterSelectView Create(Transform parent, List<CharacterChoice> choices)
    {
        GameObject go = new GameObject("CharacterSelect", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        CharacterSelectView view = go.AddComponent<CharacterSelectView>();
        view.Build(choices);
        return view;
    }

    public void Open()
    {
        gameObject.SetActive(true);
        transform.SetAsLastSibling();

        // 每次打开都对一次：玩家可能刚在局内设置里改过。
        RefreshNightTick();
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    public bool IsOpen { get { return gameObject.activeSelf; } }

    // ———————————————————————————————————————————————— 构建

    private void Build(List<CharacterChoice> choices)
    {
        UiRoot.Ensure();

        RectTransform root = (RectTransform)transform;
        UiKit.Stretch(root);

        // 压暗层：**必须是唯一吃射线的满屏元素**。
        // 它挡住底下的开始界面（否则"新的一局"按钮还能被点到，而你以为自己在选角色）。
        Image scrim = UiKit.Panel("Scrim", root, 0, new Color(0.02f, 0.021f, 0.028f, 0.78f));
        UiKit.Stretch(scrim.rectTransform);
        scrim.raycastTarget = true;

        Text title = UiKit.Label("Title", root, 34, FontStyle.Bold, TextAnchor.MiddleCenter,
                                 new Color(0.96f, 0.93f, 0.84f));
        // 副标题删掉之后，标题在"卡片顶(=306) 到 画布顶"这段里居中：中心 392、高 56 ⇒ 底 364，不会压到卡片。
        UiKit.Anchor(title.rectTransform, 0.5f, 0.5f, new Vector2(0f, 392f), new Vector2(1200f, 56f));
        title.text = "选择一位角色";

        // 【S112：删掉副标题】原来这里有一行"两个人走的是同一条走廊，但手里的牌不是同一副。
        // 点一张卡，以他开局。" —— 用户要求删掉。它确实多余：卡片上已经写了角色名、
        // 定位和遗物，"点一张卡"也是卡牌界面的常识。

        // ——— 卡片 ———
        // 【为什么宽度写死 480】两张卡 + 间距 48 = 1008，在 1920 参考宽度里居中还有余量；
        // 用 LayoutGroup 反而会让"卡片里嵌文本换行"和"父级自适应"互相打架。
        // 高度 640 是**立绘让出来的**：立绘区 440 高，剩下 200 给三行字足够。
        const float cardW = 480f;
        const float cardH = 640f;
        const float gap = 48f;

        int n = choices != null ? choices.Count : 0;
        float totalW = n * cardW + (n - 1) * gap;
        float startX = -totalW * 0.5f + cardW * 0.5f;

        for (int i = 0; i < n; i++)
        {
            float x = startX + i * (cardW + gap);
            BuildCard(root, choices[i], new Vector2(x, -14f), new Vector2(cardW, cardH));
        }

        Button back = MakeTextButton("Back", root, "返回", new Vector2(0f, -366f), new Vector2(200f, 48f),
                                     new Color(0.18f, 0.19f, 0.22f));
        back.onClick.AddListener(OnCancel);

        // ——— 黑夜模式（S112）———
        // 【为什么放在这里】选角色本身就是"这一局怎么开"的配置步骤，和它同属开局前的一次决定；
        // 而且黑夜模式会改地图结构（非守门排的 × 换成内容），必须在生成之前定。
        // 放在开始界面反而错位：那一屏是"继续 / 新的一局"二选一，还没决定要不要开局。
        //
        // 【注意它只覆盖"新的一局"这条路径】点「继续」不会经过这里 —— 读档后要改，
        // 用局内的 Esc / F2 / 右上角「设置」（那一处只改观感，地图已生成）。
        BuildNightToggle(root);
    }

    private void BuildNightToggle(Transform root)
    {
        RectTransform row = UiKit.Rect("NightRow", root);

        // 【★ 为什么锚右下角而不是放在返回按钮下面】
        // 第一版放 (0,−430)：那是按 1920×1080 的参考高度算的，可实际窗口是宽屏
        // （Game View 常见 1080×480 这种），CanvasScaler 按宽度缩放后垂直可用范围
        // 只有 ±240 左右 —— −430 直接掉出屏幕，玩家看到的是"勾选框贴在最底边"。
        // 锚点用 (1,0)（右下）就不受这个影响：无论画布多扁，它都贴着右下角。
        // 卡片总宽 1008、屏幕 1920，右侧本来就有 450 的空白，正好放它。
        UiKit.Anchor(row, 1f, 0f, new Vector2(-210f, 72f), new Vector2(360f, 44f));

        Button button = row.gameObject.AddComponent<Button>();

        // 透明命中区：没有它按钮点不动（targetGraphic 为空时 UGUI 不接收点击）。
        Image hit = UiKit.Panel("Hit", row, 0, new Color(1f, 1f, 1f, 0.004f));
        UiKit.Stretch(hit.rectTransform);
        hit.raycastTarget = true;
        button.targetGraphic = hit;
        button.onClick.AddListener(OnToggleNight);

        Image box = UiKit.Panel("Box", row, 6, new Color(0.17f, 0.18f, 0.21f));
        UiKit.Anchor(box.rectTransform, 0.5f, 0.5f, new Vector2(-60f, 0f), new Vector2(28f, 28f));

        _nightTick = UiKit.Panel("Tick", box.rectTransform, 4, new Color(0.52f, 0.80f, 0.62f));
        UiKit.Anchor(_nightTick.rectTransform, 0.5f, 0.5f, Vector2.zero, new Vector2(15f, 15f));

        Text label = UiKit.Label("Label", row, 22, FontStyle.Normal, TextAnchor.MiddleLeft,
                                 new Color(0.88f, 0.87f, 0.82f));
        // 左边缘从 -40 开始（框的右沿在 -46）—— 第一版写成 170 宽、中心 20，
        // 左边缘落在 -65，正好压在框上，看着像"文字从框里长出来"。
        UiKit.Anchor(label.rectTransform, 0.5f, 0.5f, new Vector2(20f, 0f), new Vector2(120f, 28f));
        label.text = "黑夜模式";

        RefreshNightTick();
    }

    private void OnToggleNight()
    {
        NightModeSetting.Enabled = !NightModeSetting.Enabled;
        RefreshNightTick();
    }

    private void RefreshNightTick()
    {
        if (_nightTick != null) _nightTick.enabled = NightModeSetting.Enabled;
    }

    private void BuildCard(Transform parent, CharacterChoice c, Vector2 pos, Vector2 size)
    {
        Color accent = ParseColor(c.AccentHex, new Color(0.78f, 0.72f, 0.56f));

        RectTransform card = UiKit.Rect("Card_" + c.Id, parent);
        UiKit.Anchor(card, 0.5f, 0.5f, pos, size);

        // 底色略偏该角色的主色 —— 两张卡一眼就能分开，不是靠读字。
        Image bg = UiKit.Panel("Bg", card, 14,
                               new Color(0.085f + accent.r * 0.10f,
                                         0.086f + accent.g * 0.10f,
                                         0.098f + accent.b * 0.10f, 1f));
        UiKit.Stretch(bg.rectTransform);
        bg.raycastTarget = true;

        // 立绘：卡片的**上半部分**。它是这一页唯一"读得比文字快"的东西，
        // 所以给足高度（500 / 640 = 78%）—— 文字只剩三行，多出来的高度全给图。
        const float artH = 500f;
        Sprite art = Resources.Load<Sprite>("Characters/" + c.Id);

        RectTransform artRt = UiKit.Rect("Art", card);
        UiKit.Anchor(artRt, 0.5f, 1f, new Vector2(0f, 0f), new Vector2(size.x - 8f, artH));

        if (art != null)
        {
            Image image = artRt.gameObject.AddComponent<Image>();
            image.sprite = art;
            image.raycastTarget = false;
            // preserveAspect = 按短边 fit 进这块矩形：立绘是竖构图，
            // 在没有它的情况下会被横向拉宽（比例一错，人物立刻变形）。
            image.preserveAspect = true;
        }
        else
        {
            // 缺图兜底：一块主色薄雾。**不要留白** —— 白洞看起来像布局坏了。
            Image placeholder = UiKit.Panel("ArtPlaceholder", artRt, 10,
                                            new Color(accent.r, accent.g, accent.b, 0.12f));
            UiKit.Stretch(placeholder.rectTransform);
            placeholder.raycastTarget = false;
        }

        // 左侧竖条：主色的第二处用法（只靠文字颜色标身份太弱了）。
        Image stripe = UiKit.Panel("Stripe", card, 3, accent);
        UiKit.Anchor(stripe.rectTransform, 0f, 0.5f, new Vector2(8f, 0f), new Vector2(4f, size.y - 24f));
        stripe.raycastTarget = false;

        // 整张卡就是按钮 —— 比"卡片 + 底部小按钮"好点得多（命中区大，也不会误点到卡片却以为没反应）。
        Button button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;
        string id = c.Id;
        button.onClick.AddListener(delegate { if (Chosen != null) Chosen(id); });

        // ——— 文字区：从卡片顶部往下 508 起（立绘 500 + 8 间距）———
        //
        // 【S102c：只剩三行 —— 名字 / 描述 / 遗物】
        // 用户的原话是"只需要保留描述和遗物就行"。血量、能量、手牌、起手牌组全部撤掉：
        // 那些数字**在这一页没有决策价值** —— 玩家还没打过，60 血和 52 血对他来说只是两个数；
        // 而起手七张牌的名字连成一串，读起来比立绘慢得多。真正的差异交给立绘与那句描述。
        const float innerLeft = 30f;
        float innerW = size.x - innerLeft - 26f;

        Text name = UiKit.Label("Name", card, 28, FontStyle.Bold, TextAnchor.UpperLeft, accent);
        UiKit.Anchor(name.rectTransform, 0f, 1f, new Vector2(innerLeft, -504f), new Vector2(innerW, 38f));
        name.text = c.Name;

        Text tagline = UiKit.Label("Tagline", card, 15, FontStyle.Normal, TextAnchor.UpperLeft,
                                   new Color(0.80f, 0.79f, 0.74f));
        UiKit.Anchor(tagline.rectTransform, 0f, 1f, new Vector2(innerLeft, -544f), new Vector2(innerW, 26f));
        tagline.horizontalOverflow = HorizontalWrapMode.Wrap;
        tagline.verticalOverflow = VerticalWrapMode.Truncate;
        tagline.text = c.Tagline;

        // 遗物这一行**带一句效果**（S102d）：名字本身说明不了任何事 ——
        // "铁环"和"宽口牌袋"在读的人眼里都是三个字。而这两件恰好是两个角色
        // 最早能感觉到的差异（开场 6 甲 / 每回合多抽一张），藏起来等于把选择依据藏起来。
        // 效果文字来自遗物表本身（RelicSpec.Description），不在这里另写一份文案。
        Text relic = UiKit.Label("Relic", card, 14, FontStyle.Normal, TextAnchor.UpperLeft,
                                 new Color(0.74f, 0.78f, 0.64f));
        UiKit.Anchor(relic.rectTransform, 0f, 1f, new Vector2(innerLeft, -576f), new Vector2(innerW, 40f));
        relic.horizontalOverflow = HorizontalWrapMode.Wrap;
        relic.verticalOverflow = VerticalWrapMode.Truncate;
        relic.lineSpacing = 1.1f;
        relic.text = c.RelicLine;

    }

    private Button MakeTextButton(string name, Transform parent, string label, Vector2 pos, Vector2 size,
                                  Color tint)
    {
        RectTransform rt = UiKit.Rect(name, parent);
        UiKit.Anchor(rt, 0.5f, 0.5f, pos, size);

        Image bg = UiKit.Panel("Bg", rt, 10, tint);
        UiKit.Stretch(bg.rectTransform);
        bg.raycastTarget = true;

        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;

        Text text = UiKit.Label("Label", rt, 17, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        UiKit.Stretch(text.rectTransform);
        text.text = label;

        return button;
    }

    private static Color ParseColor(string hex, Color fallback)
    {
        if (string.IsNullOrEmpty(hex)) return fallback;

        Color c;
        if (!ColorUtility.TryParseHtmlString(hex, out c)) return fallback;
        return c;
    }

    private void OnCancel()
    {
        if (Cancelled != null) Cancelled();
    }
}
