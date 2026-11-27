// L4 表现层 · 手牌容器（屏幕下方扇形排布）
//
// 战斗手牌和「事件类」选项卡共用这一个容器 —— 因为本作的核心主张就是
// "事件选项也是牌"，那它们在视觉上本来就该是同一个东西。
//
// 【布局是"算目标、由卡片自己插值过去"】
// 这里每帧只写每张卡的目标姿态，CardView 自己平滑过去。
// 姿态分两半：**卡位**（横向排布，决定命中区在哪）和**抬起量**（只动卡面）。
// 分成两半是刻意的 —— 命中区必须钉死在卡位上，否则悬停会让它从指针底下溜走，
// 两张重叠的牌就会每帧互抢 Enter/Exit，看起来像抽搐（详见 CardView 文件头）。
//
// 【z 顺序由扇形决定：离中心越远越靠下】
// S23 之前这里是"牌序照抄成层序"（右边的压左边）。左半边恰好等于"靠中心的压靠边的"，
// 右半边完全反过来 —— 同一手牌出现两种叠法，中间那张被两侧各切一块，读起来像被推倒的一摞。
// 现在层序由 CardFanLayout.SiblingIndex 给出，规则只有一条：离中心越远越靠下。
// 于是每张牌只会被**朝中心那一侧**的邻牌压住，左右对称（这是用户报的那个"奇偶"问题的答案）。
//
// 【没有悬停/选中时，没有置顶者】
// 原先默认把最右边那张置顶（`topIndex = n - 1`），那正是"右压左"的来源。
// 现在 topIndex 可以是 −1：没人被指到时，叠放完全由扇形决定。
//
// 【z 顺序只在真正变化时才重排】
// uGUI 的 SetSiblingIndex 会触发重建，每帧调会拖垮帧率。
// 所以记住上一次的置顶者，没换人就不动。
//
// 【手牌多了怎么办】间距会被压缩（最多压到卡宽的 32%），仍然铺不下才溢出 ——
// 原型阶段 5 张牌远到不了这个极限，先不做分页/滚动。

using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Yx3d.Logic;

public class CardHandView : MonoBehaviour
{
    public const float CardW = CardView.Width;
    public const float CardH = CardView.Height;
    public const float BottomMargin = 16f;

    /// <summary>相邻两牌的中心距（未缩放）。卡宽 190 → 间距 152 时每张露出约 80%。</summary>
    public const float Spacing = 152f;
    public const float ArcDrop = 18f;
    public const float MaxTilt = 8f;
    public const float HoverLift = 62f;
    public const float SelectedLift = 92f;
    public const float HoverScale = 1.08f;
    public const float SelectedScale = 1.12f;

    /// <summary>被拖拽时卡面的放大倍数（比"选中"再大一点，一眼看出它离手了）。</summary>
    public const float DragScale = 1.3f;

    public System.Action<CardView> CardClicked;
    public System.Action<CardView> CardRightClicked;

    /// <summary>拖拽开始 / 移动 / 结束。位置是屏幕坐标（拖拽期间指针由卡牌捕获，挡板收不到）。</summary>
    public System.Action<CardView, Vector2> CardDragBegan;
    public System.Action<CardView, Vector2> CardDragged;
    public System.Action<CardView, Vector2> CardDragEnded;

    private RectTransform _root;
    private readonly List<CardView> _views = new List<CardView>();
    private Sprite _art;
    private System.Func<string, Sprite> _artOf;
    private string _signature;
    private int _selectedUid;
    private int _dragUid;
    private int _lastTop = -2;
    private bool _snapPending;
    private float _scale = 1f;
    private float _spacing = Spacing;

    public int Count { get { return _views.Count; } }

    public static CardHandView Create(RectTransform parent)
    {
        GameObject go = new GameObject("Hand", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        CardHandView view = go.AddComponent<CardHandView>();
        view.Build();
        return view;
    }

    /// <summary>手牌整体缩放。位置类常量（间距 / 抬起 / 边距）一并按它缩放 ——
    /// 否则卡片变大后只会互相压得更厉害。
    ///
    /// 卡面文字靠 localScale 等比放大，不会糊：uGUI 的 Text 走动态字体，
    /// 缩放后按新的实际字号重新生成字形，而不是把位图拉大。
    /// </summary>
    public void SetScale(float scale)
    {
        if (scale < 0.4f) scale = 0.4f;
        _scale = scale;
    }

    /// <summary>
    /// 相邻两张牌的中心距（未缩放单位）。它决定重叠多少：
    /// 卡宽 190，间距 152 → 每张露出 80% 左右。嫌挤就把它调大（最大到卡宽 = 完全不重叠）。
    /// </summary>
    public void SetSpacing(float spacing)
    {
        _spacing = Mathf.Max(spacing, 40f);
    }

    /// <summary>
    /// 缺图时用的**默认图**。真正的"每卡一张图"走 SetArtResolver ——
    /// 这里保留它，是为了"没有解析器"时也有东西可画（无头/临时场景）。
    /// </summary>
    public void SetArt(Sprite art)
    {
        if (_art == art) return;
        _art = art;
        _signature = null;   // 强制下次 Sync 重建
    }

    /// <summary>
    /// 按卡 id 取图（"每卡独立插画"的入口）。为 null 时退回 SetArt 给的那张默认图。
    /// 换解析器要重建，因为已建好的卡不会自己重取图。
    /// </summary>
    public void SetArtResolver(System.Func<string, Sprite> artOf)
    {
        _artOf = artOf;
        _signature = null;
    }

    // ———————————————————————————————————————————— 拖拽
    //
    // 位置换算放在这里，因为"手牌的坐标系"只有本类知道：
    // 屏幕坐标 → 手牌根节点的局部坐标，就是卡片的 anchoredPosition
    // （根节点是零尺寸、pivot 在底部中心，卡片的 anchor 也落在同一点）。
    //
    // 拖拽期间**不做插值**（直接 SnapToTarget）：跟手是拖拽的手感底线，
    // 缓动会让卡片像被橡皮筋拽着，反而不像"手里拿着它"。

    public void BeginCardDrag(CardView view, Vector2 screenPosition)
    {
        if (view == null || view.Card == null) return;

        _dragUid = view.Card.Uid;
        _lastTop = -2;                       // 强制下一帧重排：拖拽的那张必须排到最上层
        MoveDraggedTo(screenPosition);
    }

    public void DragCard(Vector2 screenPosition)
    {
        if (_dragUid == 0) return;
        MoveDraggedTo(screenPosition);
    }

    public void EndCardDrag()
    {
        if (_dragUid == 0) return;
        _dragUid = 0;
        _lastTop = -2;                       // 松手后把叠放顺序还回去
    }

    private void MoveDraggedTo(Vector2 screenPosition)
    {
        CardView view = ViewOfUid(_dragUid);
        if (view == null) return;

        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, screenPosition, UiRoot.UiCamera, out local))
            return;

        // lift 传 0：拖拽时卡片的位置完全由指针决定，不再叠"抬起"那一段
        view.SetTarget(local, 0f, 0f, DragScale * _scale);
        view.SnapToTarget();
    }

    /// <summary>按索引取手牌视图（S114：卡面伤害预览要遍历一整手牌）。</summary>
    public CardView ViewAt(int index)
    {
        return index >= 0 && index < _views.Count ? _views[index] : null;
    }

    public CardView ViewOfUid(int uid)
    {
        int index = IndexOfUid(uid);
        return index >= 0 ? _views[index] : null;
    }

    /// <summary>每帧调用。内容变了才重建，其余只更新状态与布局目标。</summary>
    // 只读入参：手牌容器从不改这串牌（要改也是走意图通道）。
    // 收 IReadOnlyList 而不是 IList，是为了让"选项列表"这种只读投影也能直接传进来。
    public void Sync(IReadOnlyList<CardInstance> cards, System.Func<CardInstance, CardSpec> specOf,
                     System.Func<CardInstance, bool> playableOf, int selectedUid)
    {
        // 单选是"出牌"那条路的常态，转到多选重载 —— 只留一份实现。
        Sync(cards, specOf, playableOf, new int[] { selectedUid });
    }

    /// <summary>
    /// 多选版本，给"从手牌选 N 张"的模态用（S58）。
    /// 出牌那条路仍走单选重载，两者共用同一份实现，避免选中态出现两套规则。
    /// </summary>
    public void Sync(IReadOnlyList<CardInstance> cards, System.Func<CardInstance, CardSpec> specOf,
                     System.Func<CardInstance, bool> playableOf, IList<int> selectedUids)
    {
        string sig = Signature(cards);
        if (sig != _signature)
        {
            _signature = sig;
            Rebuild(cards, specOf);
            _snapPending = true;
        }

        for (int i = 0; i < _views.Count; i++)
        {
            CardView v = _views[i];
            v.SetPlayable(playableOf == null || playableOf(v.Card));

            bool picked = false;
            if (v.Card != null && selectedUids != null)
            {
                for (int k = 0; k < selectedUids.Count; k++)
                {
                    if (selectedUids[k] == v.Card.Uid) { picked = true; break; }
                }
            }

            v.SetSelected(picked);
        }

        // 手牌整体布局要"围绕选中的那张"排开（见 Layout），多选时取第一个。
        _selectedUid = selectedUids != null && selectedUids.Count > 0 ? selectedUids[0] : 0;
        Layout();

        if (_snapPending)
        {
            _snapPending = false;
            for (int i = 0; i < _views.Count; i++) _views[i].SnapToTarget();
        }
    }

    // ————————————————————————————————————————————————

    private void Build()
    {
        _root = (RectTransform)transform;
        _root.anchorMin = new Vector2(0.5f, 0f);
        _root.anchorMax = new Vector2(0.5f, 0f);
        _root.pivot = new Vector2(0.5f, 0f);
        _root.anchoredPosition = Vector2.zero;
        _root.sizeDelta = Vector2.zero;
    }

    private void Rebuild(IReadOnlyList<CardInstance> cards, System.Func<CardInstance, CardSpec> specOf)
    {
        for (int i = 0; i < _views.Count; i++)
        {
            if (_views[i] != null) Destroy(_views[i].gameObject);
        }
        _views.Clear();
        _lastTop = -2;

        if (cards == null) return;

        for (int i = 0; i < cards.Count; i++)
        {
            CardInstance card = cards[i];
            CardSpec spec = specOf != null ? specOf(card) : null;

            // 每张卡自己去问一次"我的图是哪张" —— 解析器内部有缓存，这里不必操心开销。
            Sprite art = _artOf != null && card != null ? _artOf(card.DefId) : _art;

            CardView view = CardView.Create(_root, card, spec, art);
            view.Clicked = RaiseClicked;
            view.RightClicked = RaiseRightClicked;
            view.DragBegan = RaiseDragBegan;
            view.Dragged = RaiseDragged;
            view.DragEnded = RaiseDragEnded;
            _views.Add(view);
        }
    }

    private void Layout()
    {
        int n = _views.Count;
        if (n == 0) return;

        float s = _scale;
        float cardW = CardW * s;

        float spacing = _spacing * s;
        float maxWidth = UiRoot.RefWidth - 120f;
        float needed = (n - 1) * spacing + cardW;
        if (needed > maxWidth && n > 1)
        {
            spacing = Mathf.Max((maxWidth - cardW) / (n - 1), cardW * 0.32f);
        }

        int hoverIndex = HoverIndex();

        // 没有悬停/选中/拖拽时 topIndex = −1（没有置顶者）。
        // 见文件头：原先这里兜到 n−1，等于默认"最右边压在最上面"，正是那个错的叠法。
        int topIndex = _dragUid != 0 ? IndexOfUid(_dragUid)
                     : (_selectedUid > 0 ? IndexOfUid(_selectedUid) : hoverIndex);

        for (int i = 0; i < n; i++)
        {
            CardView v = _views[i];

            // 正在被拖拽的那张：位置完全由指针决定，布局不许覆盖它
            if (_dragUid != 0 && v.Card != null && v.Card.Uid == _dragUid) continue;

            // 卡位 / 倾斜 / 弧形抬升全部来自纯几何（CardFanLayout，被无头断言钉着）。
            // 注意 Y 以"最低点"为基准：最外侧坐在 BottomMargin 上，中心抬高 ArcDrop。
            // 反过来写（中心为基准、两侧下沉）会让最外两张掉到屏幕外面去 —— S23 之前就是这样。
            FanSlot slot = CardFanLayout.SlotAt(i, n, spacing, BottomMargin * s, ArcDrop * s, MaxTilt);

            // 抬起只作用在卡面上：负值 = 给被选中的那张让位而下沉
            float rot = slot.Rotation;
            float scale = s;
            float lift = 0f;

            if (v.Selected)
            {
                lift = SelectedLift * s;
                scale *= SelectedScale;
                rot *= 0.25f;                 // 选中的牌摆正，方便看描述
            }
            else if (i == hoverIndex)
            {
                lift = HoverLift * s;
                scale *= HoverScale;
                rot *= 0.5f;
            }
            else if (_selectedUid > 0)
            {
                lift = -22f * s;
                scale *= 0.96f;
            }

            v.SetTarget(new Vector2(slot.X, slot.Y), lift, rot, scale);
        }

        if (topIndex != _lastTop)
        {
            _lastTop = topIndex;
            ApplyStackOrder(n, topIndex);
        }
    }

    /// <summary>
    /// 把"谁压在谁上面"写进 sibling 顺序。
    ///
    /// uGUI 里 sibling 越靠后画得越上层。基础顺序来自 CardFanLayout.SiblingIndex
    /// （离中心越远越靠下），再把被悬停/选中/拖拽的那张提到最后。
    ///
    /// ⚠ 这里原先写的是 SetSiblingIndex((i - topIndex + n) % n)，那把置顶者排到了第 0 位
    /// （= 最下层，被邻居盖住），命中顺序也和看到的上下关系相反 —— 指针进入重叠区时
    /// 抬起的那张会被邻居抢走 Enter，两张牌每帧互抢。S23 保持"置顶者 = 最后一个 sibling"。
    /// </summary>
    private void ApplyStackOrder(int n, int topIndex)
    {
        for (int i = 0; i < n; i++)
        {
            _views[i].transform.SetSiblingIndex(CardFanLayout.SiblingIndex(i, n));
        }

        if (topIndex >= 0 && topIndex < n) _views[topIndex].transform.SetAsLastSibling();
    }

    /// <summary>
    /// 哪张牌被悬停。命中区（CardView 根节点）是钉死的，不随抬起移动，
    /// 所以同一时刻只可能有一张处于 Hovered —— 这里返回的一定是唯一解。
    /// </summary>
    private int HoverIndex()
    {
        for (int i = 0; i < _views.Count; i++)
        {
            if (_views[i].Hovered) return i;
        }
        return -1;
    }

    private int IndexOfUid(int uid)
    {
        for (int i = 0; i < _views.Count; i++)
        {
            CardInstance c = _views[i].Card;
            if (c != null && c.Uid == uid) return i;
        }
        return -1;
    }

    private static string Signature(IReadOnlyList<CardInstance> cards)
    {
        if (cards == null) return "0";

        StringBuilder sb = new StringBuilder();
        sb.Append(cards.Count);
        for (int i = 0; i < cards.Count; i++)
        {
            sb.Append('|');
            CardInstance c = cards[i];
            if (c != null) sb.Append(c.Uid).Append(':').Append(c.DefId);
        }
        return sb.ToString();
    }

    private void RaiseClicked(CardView view)
    {
        if (CardClicked != null) CardClicked(view);
    }

    private void RaiseRightClicked(CardView view)
    {
        if (CardRightClicked != null) CardRightClicked(view);
    }

    private void RaiseDragBegan(CardView view, Vector2 screenPosition)
    {
        if (CardDragBegan != null) CardDragBegan(view, screenPosition);
    }

    private void RaiseDragged(CardView view, Vector2 screenPosition)
    {
        if (CardDragged != null) CardDragged(view, screenPosition);
    }

    private void RaiseDragEnded(CardView view, Vector2 screenPosition)
    {
        if (CardDragEnded != null) CardDragEnded(view, screenPosition);
    }
}
