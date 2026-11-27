// L4 表现层 · 「从弃牌堆选一张」的模态（S65）
//
// 【为什么需要它，而不是复用牌堆面板】牌堆面板（DeckOverlayView）是**只读**的：
// 它打开时不能点任何东西，也没有"选了之后会发生什么"。这里需要的是相反的东西 ——
// 一次必须做完的选择，而且选项来自弃牌堆。
//
// 【为什么不复用「选牌」那套黑幕】那套的选项是**手牌**（已经摆在屏幕下方，点就行），
// 而弃牌堆里的牌平时看不见 —— 所以这里必须自己把牌摆出来。
//
// 【为什么没有"取消"按钮】打出「打捞」之后，这次选择是牌的一部分，不是可选操作。
// 取消等于"白打一张牌"，那不该是一个按钮能做到的事。想不选就别打这张牌。

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Yx3d.Logic;

public class DiscardPickOverlayView : MonoBehaviour
{
    private const int GridGap = 14;
    private const float MinScale = 0.5f;
    private const float ScaleStep = 0.05f;

    private RectTransform _panel;
    private RectTransform _content;
    private RectTransform _grid;
    private Text _title;
    private Text _hint;

    private readonly List<CardView> _cards = new List<CardView>();
    private string _signature;
    private bool _built;

    private Func<string, Sprite> _artOf;
    private Sprite _fallback;
    private ICardLibrary _library;
    private Action<int> _onPick;

    public static DiscardPickOverlayView Create(Transform parent)
    {
        GameObject go = new GameObject("DiscardPickOverlay", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        DiscardPickOverlayView view = go.AddComponent<DiscardPickOverlayView>();
        view.Build();
        return view;
    }

    /// <summary>
    /// 每帧同步。牌堆内容没变就不重建。
    /// 卡面图/卡库每次传进来（而不是 Bind 一次）—— 它们的来源是组合根，
    /// 而这层不该知道"什么时候才装配好"。赋值本身很便宜，且不参与重建签名。
    /// </summary>
    private void Build()
    {
        UiRoot.Ensure();

        RectTransform root = (RectTransform)transform;
        UiKit.Stretch(root);

        // 遮罩吃射线：这张模态期间下面的手牌 / 结束回合都不该被点到。
        // （UiKit.Panel 默认关射线，所以显式打开。）
        Image dim = UiKit.Panel("Backdrop", root, 0, new Color(0f, 0f, 0f, 0.66f));
        dim.sprite = UiSprites.Solid();
        dim.raycastTarget = true;
        UiKit.Stretch(dim.rectTransform);

        _panel = UiKit.Rect("Panel", root);
        _panel.anchorMin = new Vector2(0.05f, 0.10f);
        _panel.anchorMax = new Vector2(0.95f, 0.90f);
        _panel.pivot = new Vector2(0.5f, 0.5f);
        _panel.offsetMin = Vector2.zero;
        _panel.offsetMax = Vector2.zero;

        Image panelBg = UiKit.Panel("Bg", _panel, 16, new Color(0.075f, 0.073f, 0.092f, 0.98f));
        UiKit.Stretch(panelBg.rectTransform);
        panelBg.raycastTarget = true;      // 面板内点击不穿透（否则点到空白就落到底下的东西上）

        Image edge = UiKit.Edge("Edge", _panel, 16, 2, new Color(1f, 1f, 1f, 0.14f));
        edge.raycastTarget = false;

        _title = UiKit.Label("Title", _panel, 24, FontStyle.Bold, TextAnchor.MiddleLeft,
                             new Color(0.97f, 0.95f, 0.88f));
        _title.rectTransform.anchorMin = new Vector2(0f, 1f);
        _title.rectTransform.anchorMax = new Vector2(1f, 1f);
        _title.rectTransform.pivot = new Vector2(0.5f, 1f);
        _title.rectTransform.offsetMin = new Vector2(28f, -56f);
        _title.rectTransform.offsetMax = new Vector2(-28f, -14f);
        _title.text = "";

        _content = UiKit.Rect("Content", _panel);
        _content.anchorMin = Vector2.zero;
        _content.anchorMax = Vector2.one;
        _content.pivot = new Vector2(0.5f, 0.5f);
        _content.offsetMin = new Vector2(24f, 56f);
        _content.offsetMax = new Vector2(-24f, -72f);

        // 网格原点：零尺寸、锚在内容区中心 —— CardGridLayout 的输出可以原样用。
        _grid = UiKit.Rect("Grid", _content);
        _grid.anchorMin = new Vector2(0.5f, 0.5f);
        _grid.anchorMax = new Vector2(0.5f, 0.5f);
        _grid.pivot = new Vector2(0.5f, 0.5f);
        _grid.anchoredPosition = Vector2.zero;
        _grid.sizeDelta = Vector2.zero;

        _hint = UiKit.Label("Hint", _panel, 15, FontStyle.Normal, TextAnchor.MiddleLeft,
                            new Color(0.62f, 0.64f, 0.70f));
        _hint.rectTransform.anchorMin = new Vector2(0f, 0f);
        _hint.rectTransform.anchorMax = new Vector2(1f, 0f);
        _hint.rectTransform.pivot = new Vector2(0.5f, 0f);
        _hint.rectTransform.offsetMin = new Vector2(28f, 16f);
        _hint.rectTransform.offsetMax = new Vector2(-28f, 46f);

        _built = true;
        gameObject.SetActive(false);
    }

    /// <summary>每帧同步。牌堆内容没变就不重建。</summary>
    public void SetState(bool visible, IList<CardInstance> pile,
                         Func<string, Sprite> artOf, Sprite fallback, ICardLibrary library,
                         Action<int> onPick)
    {
        if (!_built) return;

        visible = visible && pile != null && pile.Count > 0;
        if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        if (!visible) return;

        // 卡面图/卡库每次传进来（它们的来源是组合根）。赋值不参与重建签名。
        _artOf = artOf;
        _fallback = fallback;
        _library = library;
        _onPick = onPick;

        // 和选牌面板同样的层级修正：敌人名牌是 raycast 的，会把面板盖住。
        if (transform.GetSiblingIndex() != transform.parent.childCount - 1)
            transform.SetAsLastSibling();

        string sig = Signature(pile);
        if (sig == _signature) return;
        _signature = sig;

        Rebuild(pile);
    }

    private string Signature(IList<CardInstance> pile)
    {
        // uid + defId：只比数量不够 —— 弃一张又放回一张时数量不变、内容变了。
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append(pile.Count);
        for (int i = 0; i < pile.Count; i++)
        {
            sb.Append('|').Append(pile[i].Uid).Append(':').Append(pile[i].DefId);
        }
        return sb.ToString();
    }

    private void Rebuild(IList<CardInstance> pile)
    {
        for (int i = 0; i < _cards.Count; i++)
        {
            if (_cards[i] != null) Destroy(_cards[i].gameObject);
        }
        _cards.Clear();

        int count = pile.Count;
        _title.text = "从弃牌堆选一张　·　共 " + count + " 张";
        _hint.text = "选中的牌会放到抽牌堆顶 —— 下一次抽牌就能抽到它。";

        Vector2 avail = _content.rect.size;
        CardGrid grid = CardGridLayout.Solve(count, avail.x, avail.y,
                                             CardView.Width, CardView.Height, GridGap,
                                             1f, MinScale, ScaleStep);

        if (grid.Columns <= 0)
        {
            // 内容区还没布局出来（首帧），下一帧再来。
            _signature = null;
            return;
        }

        for (int i = 0; i < count; i++)
        {
            CardInstance card = pile[i];
            if (card == null) continue;

            CardSpec spec = null;
            if (_library != null) _library.TryGet(card.DefId, out spec);

            Sprite art = _artOf != null ? _artOf(card.DefId) : _fallback;

            CardView view = CardView.Create(_grid, card, spec, art);
            view.Clicked = OnCardClicked;

            CardSlot slot = CardGridLayout.SlotAt(i, grid);
            view.SetTarget(new Vector2(slot.X, slot.Y - grid.ScaledCardHeight * 0.5f), 0f, 0f, grid.Scale);
            view.SnapToTarget();

            _cards.Add(view);
        }
    }

    private void OnCardClicked(CardView view)
    {
        if (view == null || view.Card == null) return;
        if (_onPick != null) _onPick(view.Card.Uid);
    }
}
