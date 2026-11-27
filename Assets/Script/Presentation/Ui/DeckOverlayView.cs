// L4 表现层 · 牌组 / 牌堆查看面板
//
// 【为什么需要】2026-10-14 那次困惑（"翻检是不是抽不到顺劈斩"）的根因之一：
// **全工程没有任何界面能看牌组内容** —— 左上角只有一个「牌组 N 张」的数字。
// 于是"我到底有哪些牌 / 还剩什么没抽到"只能靠记忆。这个面板补上那个入口。
//
// 【它只读】一个字段都不写回逻辑层。看牌组不该有游戏后果。
// 数据来源三条，全部是只读引用：
//   · 牌组     → RunContext.Deck（List<string>，升级已经把 defId 换成 *_plus）
//   · 抽牌堆   → CombatState.DrawPile（真实 CardInstance）
//   · 弃牌堆   → CombatState.DiscardPile
//
// 【★ 抽牌堆刻意不显示抽取顺序】
// DrawPile 的**尾部就是下一张要抽的牌**（CombatState.Draw 从尾部取）。
// 原样照抄等于把"下一张是什么"直接告诉玩家 —— 那不是 UI 细节，是**难度变化**
// （能算牌 = 能规划，杀戮尖塔刻意不给你这个信息）。
// 所以抽/弃牌堆默认按名称排序显示，只回答"还有什么"，不回答"下一个是什么"。
// 调试时想看成序：GameFlowHost 上有 faithfulPileOrder 开关。
//
// 【面板里的牌不做 hover 抬起】
// CardView 的悬停抬起会把命中区一起往上长（见 CardView 文件头的说明）。
// 在网格里，第一行的卡往上长就会罩住页签栏 —— 那正是"换个方式让按钮点不到"
// （和历史那个"命中区罩住敌人"同源）。所以这里 lift 恒为 0，悬停只改颜色。
//
// 【位置算在哪】网格解算全在 CardGridLayout（纯标量、被无头断言钉着）：
// 不溢出 / 不重叠 / 居中 这三条是断言证明过的，不是"看着差不多"。

using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class DeckOverlayView : MonoBehaviour
{
    public enum Tab
    {
        Draw = 0,
        Discard = 1,
        Deck = 2,

        /// <summary>本场已离场的牌（能力牌 / 消耗牌）。战斗外没有意义，跟着前后两页一起隐藏。</summary>
        Exhaust = 3,
    }

    private const float GridGap = 18f;
    private const float MinScale = 0.30f;
    private const float ScaleStep = 0.01f;

    private GameFlow _flow;
    private System.Func<string, Sprite> _artOf;
    private Sprite _fallbackArt;
    private bool _faithfulPileOrder;

    private RectTransform _panel;
    private RectTransform _content;
    private RectTransform _grid;
    private Text _title;
    private Text _hint;
    private Text _empty;

    private const int TabCount = 4;

    private readonly Button[] _tabButtons = new Button[TabCount];
    private readonly Image[] _tabBgs = new Image[TabCount];
    private readonly Text[] _tabLabels = new Text[TabCount];

    private readonly List<CardView> _cards = new List<CardView>();
    private readonly List<CardInstance> _buffer = new List<CardInstance>();

    private Tab _tab = Tab.Deck;
    private string _signature;

    public bool IsOpen { get { return gameObject.activeSelf; } }

    // ————————————————————————————————————————————————

    public static DeckOverlayView Create(Transform parent)
    {
        GameObject go = new GameObject("DeckOverlay", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        DeckOverlayView view = go.AddComponent<DeckOverlayView>();
        view.Build();
        go.SetActive(false);          // 默认关着
        return view;
    }

    public void Bind(GameFlow flow, System.Func<string, Sprite> artOf, Sprite fallbackArt)
    {
        _flow = flow;
        _artOf = artOf;
        _fallbackArt = fallbackArt;
        _signature = null;
    }

    /// <summary>
    /// 是否忠实显示抽/弃牌堆的**真实顺序**（默认关）。
    /// 打开它 = 告诉玩家"下一张抽什么"，是难度变化，不是显示偏好。
    /// </summary>
    public void SetFaithfulPileOrder(bool value)
    {
        _faithfulPileOrder = value;
        _signature = null;
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (gameObject.activeSelf) return;
        gameObject.SetActive(true);
        _signature = null;            // 关着的时候没刷新过，重开必须重建
        Refresh(true);
    }

    public void Close()
    {
        if (!gameObject.activeSelf) return;
        gameObject.SetActive(false);
    }

    // ———————————————————————————————————————————————— 构建

    private void Build()
    {
        UiRoot.Ensure();

        RectTransform root = (RectTransform)transform;
        Stretch(root);

        // 遮罩：压在下面的一层，点它 = 关闭。alpha 不设 0（同 UiRoot 的约定：
        // 某些平台会优化掉 alpha=0 的射线检测）。
        RectTransform backdrop = NewRect("Backdrop", root);
        Stretch(backdrop);
        Image bg = backdrop.gameObject.AddComponent<Image>();
        bg.sprite = UiSprites.Solid();
        bg.color = new Color(0f, 0f, 0f, 0.58f);
        bg.raycastTarget = true;
        PointerCatcher catcher = backdrop.gameObject.AddComponent<PointerCatcher>();
        catcher.Clicked = OnBackdropClicked;

        _panel = NewRect("Panel", root);
        _panel.anchorMin = new Vector2(0.05f, 0.08f);
        _panel.anchorMax = new Vector2(0.95f, 0.92f);
        _panel.pivot = new Vector2(0.5f, 0.5f);
        _panel.offsetMin = Vector2.zero;
        _panel.offsetMax = Vector2.zero;

        Image panelBg = _panel.gameObject.AddComponent<Image>();
        panelBg.sprite = UiSprites.FillRect(16);
        panelBg.type = Image.Type.Sliced;
        panelBg.color = new Color(0.075f, 0.073f, 0.092f, 0.98f);
        panelBg.raycastTarget = true;      // 面板内点击不穿透到遮罩（否则点面板=点背景=关掉）

        Image edge = NewChild<Image>("Edge", _panel);
        edge.sprite = UiSprites.OutlineRect(16, 2);
        edge.type = Image.Type.Sliced;
        edge.color = new Color(1f, 1f, 1f, 0.14f);
        Stretch(edge.rectTransform);
        edge.raycastTarget = false;

        _title = NewText("Title", _panel, 24, FontStyle.Bold, TextAnchor.MiddleLeft,
                         new Color(0.97f, 0.95f, 0.88f));
        TopLeft(_title.rectTransform, 24f, -14f, 900f, 40f);

        BuildCloseButton();

        // 页签栏（四个都建好，非战斗时把前三个藏起来）
        for (int i = 0; i < TabCount; i++)
        {
            int index = i;
            RectTransform rt = NewRect("Tab" + i, _panel);
            TopLeft(rt, 24f + i * 200f, -62f, 188f, 44f);

            _tabBgs[i] = rt.gameObject.AddComponent<Image>();
            _tabBgs[i].sprite = UiSprites.FillRect(10);
            _tabBgs[i].type = Image.Type.Sliced;

            _tabButtons[i] = rt.gameObject.AddComponent<Button>();
            _tabButtons[i].targetGraphic = _tabBgs[i];
            _tabButtons[i].onClick.AddListener(delegate { OnTabClicked(index); });

            _tabLabels[i] = NewText("Label", rt, 17, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            Stretch(_tabLabels[i].rectTransform);
        }

        _content = NewRect("Content", _panel);
        _content.anchorMin = Vector2.zero;
        _content.anchorMax = Vector2.one;
        _content.pivot = new Vector2(0.5f, 0.5f);
        _content.offsetMin = new Vector2(24f, 56f);       // 左 / 下（给底部提示留位）
        _content.offsetMax = new Vector2(-24f, -118f);    // 右 / 上（给标题+页签留位）

        // 网格原点：零尺寸、锚在内容区中心。CardView 的 anchor 是 (0.5,0)，
        // 父节点零尺寸时它的锚点就落在父节点原点上 —— 于是"卡片中心 = 我给的中心"，
        // CardGridLayout 的纯数学输出可以原样用（不必再换算父矩形高度）。
        _grid = NewRect("Grid", _content);
        _grid.anchorMin = new Vector2(0.5f, 0.5f);
        _grid.anchorMax = new Vector2(0.5f, 0.5f);
        _grid.pivot = new Vector2(0.5f, 0.5f);
        _grid.anchoredPosition = Vector2.zero;
        _grid.sizeDelta = Vector2.zero;

        _empty = NewText("Empty", _content, 20, FontStyle.Normal, TextAnchor.MiddleCenter,
                         new Color(0.62f, 0.62f, 0.66f));
        Stretch(_empty.rectTransform);

        _hint = NewText("Hint", _panel, 15, FontStyle.Normal, TextAnchor.MiddleLeft,
                        new Color(0.62f, 0.64f, 0.70f));
        _hint.horizontalOverflow = HorizontalWrapMode.Wrap;
        _hint.rectTransform.anchorMin = new Vector2(0f, 0f);
        _hint.rectTransform.anchorMax = new Vector2(1f, 0f);
        _hint.rectTransform.pivot = new Vector2(0.5f, 0f);
        _hint.rectTransform.offsetMin = new Vector2(24f, 14f);
        _hint.rectTransform.offsetMax = new Vector2(-24f, 48f);
    }

    private void BuildCloseButton()
    {
        RectTransform rt = NewRect("Close", _panel);
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-20f, -16f);
        rt.sizeDelta = new Vector2(104f, 38f);

        Image bg = rt.gameObject.AddComponent<Image>();
        bg.sprite = UiSprites.FillRect(10);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.32f, 0.20f, 0.20f);

        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;
        button.onClick.AddListener(Close);

        Text label = NewText("Label", rt, 17, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        Stretch(label.rectTransform);
        label.text = "关闭";
    }

    // ———————————————————————————————————————————————— 刷新

    private void Update()
    {
        // 面板开着的时候牌堆会变（抽牌 / 弃牌 / 打牌），所以每帧对齐；签名没变就不重建。
        Refresh(false);
    }

    private void Refresh(bool force)
    {
        if (_flow == null) return;

        // 【★ S89：判据改成"当前模式是不是战斗"】
        // 原来判的是 `_flow.Combat.Manager != null` —— 而**战斗结束后没有任何地方把它置空**
        // （全代码库搜不到 `Manager = null`）。于是打过第一场之后，这个值永远是 true：
        // 探索时点开牌组，会看到「抽牌堆 / 弃牌堆 / 已消耗」三页，内容还是上一场战斗的残留。
        // 用户看到的就是这个：在走廊里看卡组，顶上有「已消耗 0」。
        bool inCombat = _flow.Modes.CurrentId == GameModeId.Combat;

        // 非战斗时只留「牌组」这一页 —— 其余三页（含**已消耗**）都没有意义。
        // 【为什么循环上界从 3 改成 TabCount】原来是 `i < 3`，正好漏掉索引 3 = 已消耗，
        // 于是"非战斗"时唯一露着的反而是最没意义的那一页。
        for (int i = 0; i < TabCount; i++)
        {
            bool show = inCombat || (Tab)i == Tab.Deck;
            if (_tabButtons[i] != null && _tabButtons[i].gameObject.activeSelf != show)
                _tabButtons[i].gameObject.SetActive(show);
        }

        if (!inCombat && _tab != Tab.Deck) _tab = Tab.Deck;

        Collect(_buffer);

        string sig = Signature(_tab, _buffer);
        if (!force && sig == _signature)
        {
            UpdateTabVisuals(inCombat);
            return;
        }
        _signature = sig;

        Layout(_buffer);
        UpdateTabVisuals(inCombat);
    }

    /// <summary>
    /// 取当前页签的牌。牌组走 RunContext.Deck（升级已换成 *_plus 的 defId，所以看得见升级），
    /// 两个牌堆走 CombatState 的真实实例。
    /// </summary>
    private void Collect(List<CardInstance> into)
    {
        into.Clear();

        if (_tab == Tab.Deck)
        {
            List<string> deck = _flow.Run.Deck;
            for (int i = 0; i < deck.Count; i++)
            {
                // uid 用**负数**：明确这是"为了显示而造的投影"，不可能和战斗内的真实
                // 实例（uid 从 1 起）撞号。查看面板不参与出牌，所以没有副作用。
                into.Add(new CardInstance(-(i + 1), deck[i]));
            }
        }
        else
        {
            CombatState state = _flow.Combat.Manager != null ? _flow.Combat.Manager.State : null;
            List<CardInstance> pile = state == null ? null
                                    : (_tab == Tab.Draw ? state.DrawPile
                                       : (_tab == Tab.Discard ? state.DiscardPile : state.ExhaustPile));
            if (pile != null) into.AddRange(pile);
        }

        // 牌组永远按名称排序（把同名卡聚在一起，本来就是看牌组最想要的）。
        // 两个牌堆：默认也排序 —— 这是"不泄露抽取顺序"的落地；faithfulPileOrder 打开才保序。
        bool sort = _tab == Tab.Deck || !_faithfulPileOrder;
        if (sort) into.Sort(CompareCards);
    }

    private int CompareCards(CardInstance a, CardInstance b)
    {
        string na = NameOf(a);
        string nb = NameOf(b);
        int c = string.CompareOrdinal(na, nb);
        if (c != 0) return c;
        return string.CompareOrdinal(a != null ? a.DefId : "", b != null ? b.DefId : "");
    }

    private string NameOf(CardInstance card)
    {
        CardSpec spec = SpecOf(card);
        if (spec != null && !string.IsNullOrEmpty(spec.DisplayName)) return spec.DisplayName;
        return card != null ? card.DefId : "";
    }

    private CardSpec SpecOf(CardInstance card)
    {
        if (card == null || _flow == null || _flow.Library == null) return null;
        CardSpec spec;
        return _flow.Library.TryGet(card.DefId, out spec) ? spec : null;
    }

    private void Layout(List<CardInstance> cards)
    {
        for (int i = 0; i < _cards.Count; i++)
        {
            if (_cards[i] != null) Destroy(_cards[i].gameObject);
        }
        _cards.Clear();

        int count = cards.Count;

        _title.text = TitleOf(count);
        _empty.gameObject.SetActive(count == 0);
        if (count == 0)
        {
            _empty.text = _tab == Tab.Deck ? "牌组是空的" : "这里还没有牌";
        }

        if (count == 0) return;

        Vector2 avail = _content.rect.size;
        CardGrid grid = CardGridLayout.Solve(count, avail.x, avail.y,
                                            CardView.Width, CardView.Height, GridGap,
                                            1f, MinScale, ScaleStep);

        if (grid.Columns <= 0)
        {
            // 内容区还没布局出来（首帧）。下一帧签名没变不会再进来，所以这里显式留个空，
            // 免得"面板开着但永远空白"。强制下一次刷新。
            _signature = null;
            return;
        }

        for (int i = 0; i < count; i++)
        {
            CardInstance card = cards[i];
            CardSpec spec = SpecOf(card);
            Sprite art = _artOf != null && card != null ? _artOf(card.DefId) : _fallbackArt;

            CardView view = CardView.Create(_grid, card, spec, art);
            // 刻意不接 Clicked / Drag* —— 查看面板里的牌是只读的，点它不该有任何后果。

            CardSlot slot = CardGridLayout.SlotAt(i, grid);
            // lift 恒为 0：悬停抬起会让命中区往上长，而第一行往上长就会罩住页签栏。
            // 卡片 anchor 是 (0.5,0)，中心在 cy 时底边在 cy - 半高。
            view.SetTarget(new Vector2(slot.X, slot.Y - grid.ScaledCardHeight * 0.5f),
                           0f, 0f, grid.Scale);
            view.SnapToTarget();

            _cards.Add(view);
        }

        _hint.text = HintOf(grid, count);
    }

    private string TitleOf(int count)
    {
        switch (_tab)
        {
            case Tab.Draw: return "抽牌堆 · " + count + " 张　（还没抽到的）";
            case Tab.Discard: return "弃牌堆 · " + count + " 张";
            case Tab.Exhaust: return "已消耗 · " + count + " 张　（这些牌本场不会再出现）";
            default: return "牌组 · " + count + " 张";
        }
    }

    private string HintOf(CardGrid grid, int count)
    {
        string s = "Tab 或 Esc 关闭　·　点击面板外也可关闭";

        if (_tab != Tab.Deck && !_faithfulPileOrder)
            s += "　·　只显示内容，按名称排序（不显示抽取顺序）";

        if (grid.Overflow)
            s += "　·　<color=#F0C060>牌太多，已缩到最小显示；再缩小也放不下更多了</color>";

        return s;
    }

    private void UpdateTabVisuals(bool inCombat)
    {
        string[] names = { "抽牌堆", "弃牌堆", "牌组", "已消耗" };

        for (int i = 0; i < TabCount; i++)
        {
            if (_tabBgs[i] == null) continue;

            bool active = (Tab)i == _tab;
            _tabBgs[i].color = active
                ? new Color(0.34f, 0.42f, 0.60f)
                : new Color(0.16f, 0.16f, 0.20f);

            int n = CountOf((Tab)i, inCombat);
            _tabLabels[i].text = names[i] + " " + n;
        }
    }

    private int CountOf(Tab tab, bool inCombat)
    {
        if (tab == Tab.Deck) return _flow.Run.Deck.Count;

        if (!inCombat) return 0;
        CombatState state = _flow.Combat.Manager != null ? _flow.Combat.Manager.State : null;
        if (state == null) return 0;
        if (tab == Tab.Draw) return state.DrawPile.Count;
        if (tab == Tab.Discard) return state.DiscardPile.Count;
        return state.ExhaustPile.Count;
    }

    private static string Signature(Tab tab, List<CardInstance> cards)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append((int)tab).Append('#').Append(cards.Count);
        for (int i = 0; i < cards.Count; i++)
        {
            CardInstance c = cards[i];
            if (c == null) continue;
            sb.Append('|').Append(c.DefId).Append(':').Append(c.Upgraded ? '1' : '0');
        }
        return sb.ToString();
    }

    private void OnTabClicked(int index)
    {
        Tab wanted = (Tab)index;
        if (wanted == _tab) return;
        _tab = wanted;
        _signature = null;
        Refresh(true);
    }

    private void OnBackdropClicked(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left) Close();
    }

    // ———————————————————————————————————————————————— 布局辅助

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static T NewChild<T>(string name, RectTransform parent) where T : Component
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.AddComponent<T>();
    }

    private static Text NewText(string name, RectTransform parent, int size, FontStyle style,
                                TextAnchor anchor, Color color)
    {
        Text t = NewChild<Text>(name, parent);
        t.font = UiRoot.UiFont;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = color;
        t.supportRichText = true;
        t.raycastTarget = false;
        return t;
    }

    private static void TopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
