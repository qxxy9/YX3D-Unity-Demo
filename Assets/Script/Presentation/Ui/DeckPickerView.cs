// 表现层 · 选牌面板（S31）：休息处升级 / 商店删牌共用
//
// 【它和商店面板的关系】视觉语言一致（同样的卡面、同样的分页），但职责不同：
// 商店是"买东西"，这里是"做决定"—— 所以没有价格，只有卡面和一个"放弃"。
//
// 【两个出口，缺一不可】选一张 / 放弃。两者都会清掉挂起位。
// 没有"随便关掉"这条路：关不掉（没有右上角叉），只能通过按钮离开 ——
// 否则玩家关掉窗口之后，事件节点已消耗、效果却没发生。
//
// 【为什么要分页】整副牌 10~20 张，一屏放不下。分页比缩放更诚实：
// 缩小到能一屏放下，卡面上的效果字就没人看得清了。

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class DeckPickerView : MonoBehaviour
{
    private const float PanelW = 900f;
    private const float PanelH = 700f;

    private const float TileW = 200f;
    private const float TileH = 280f;
    private const float GapX = 24f;
    private const float GapY = 30f;
    private const float GridX = 96f;
    private const float GridY = 116f;

    private const int Columns = 3;
    private const int PageSize = 6;

    private GameFlow _flow;
    private Func<string, Sprite> _art;

    private GameObject _root;
    private RectTransform _gridRt;
    private Text _titleText;
    private Text _blurbText;
    private Text _pageText;
    private Image _prevBg;
    private Image _nextBg;
    private Text _cancelText;

    private DeckPickSession _builtSession;
    private int _builtPage = -1;
    private int _page;

    // ——— 悬浮对照板（S70）———
    //
    // 【为什么是两张真卡，不是一段文字】升级后的那张牌在数据层本来就是一张完整的 CardSpec
    // （`UpgradedIntoId` 指向它，升级面板的候选也只收"有升级版"的牌）。既然有现成的卡面组件，
    // 就没理由把"9 点伤害"降格成一行文本 —— 玩家想知道的是"这张牌会变成什么样"，
    // 而不是"两个数字差多少"。并排两张真卡，费用/类型/美术/描述全都自带。
    private const float CompareW = 460f;
    private const float CompareH = 336f;
    private const float CompareBottom = 26f;

    /// <summary>两卡中心距（卡宽 190 + 间隙 56）的一半 —— 左右对称摆在中间。</summary>
    private const float CompareHalfStep = 123f;

    private RectTransform _contentRt;
    private RectTransform _compareRt;
    private CardView _cardNow;
    private CardView _cardNext;
    private Text _labelNow;
    private Text _labelNext;
    private int _hoverIndex = -1;

    public static DeckPickerView Create(Transform parent)
    {
        GameObject go = new GameObject("DeckPicker", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        DeckPickerView view = go.AddComponent<DeckPickerView>();
        view.BuildFrame();
        return view;
    }

    public void Bind(GameFlow flow, Func<string, Sprite> art)
    {
        _flow = flow;
        _art = art;
    }

    private void BuildFrame()
    {
        UiKit.Stretch((RectTransform)transform);

        RectTransform content = UiKit.Rect("DeckPickContent", transform);
        UiKit.Stretch(content);

        Image dim = UiKit.Panel("Dim", content, 0, new Color(0f, 0f, 0f, 0.70f));
        UiKit.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        RectTransform panel = UiKit.Rect("Panel", content);
        UiKit.Anchor(panel, 0.5f, 0.5f, Vector2.zero, new Vector2(PanelW, PanelH));

        Image bg = UiKit.Panel("Bg", panel, 14, new Color(0.08f, 0.08f, 0.11f, 0.99f));
        UiKit.Stretch(bg.rectTransform);
        UiKit.Edge("Edge", panel, 14, 2, new Color(0.60f, 0.78f, 0.95f, 0.55f));

        _titleText = UiKit.Label("Title", panel, 24, FontStyle.Bold, TextAnchor.UpperLeft,
                                 new Color(0.90f, 0.94f, 1f));
        UiKit.Place(_titleText.rectTransform, 28f, 16f, 620f, 32f);

        _blurbText = UiKit.Label("Blurb", panel, 14, FontStyle.Normal, TextAnchor.UpperLeft,
                                 new Color(0.72f, 0.72f, 0.76f));
        // 高度给到 56（原来是 40）：升级模式下末尾那句"悬停可看对照"可能让它折成两行。
        // 网格从 GridY=116 开始，56 高的框底边在 106 —— 还留 10px 余量。
        UiKit.Place(_blurbText.rectTransform, 28f, 50f, PanelW - 56f, 56f);
        _blurbText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _blurbText.verticalOverflow = VerticalWrapMode.Overflow;

        _gridRt = UiKit.Rect("Grid", panel);
        UiKit.Place(_gridRt, 0f, GridY, PanelW, TileH * 2 + GapY + 40f);

        _pageText = UiKit.Label("Page", panel, 14, FontStyle.Bold, TextAnchor.MiddleCenter,
                                new Color(0.80f, 0.80f, 0.86f));
        UiKit.Place(_pageText.rectTransform, PanelW - 460f, 620f, 90f, 46f);

        _prevBg = MakeButton(panel, PanelW - 520f, 50f, "◀", delegate { _page--; _builtPage = -1; });
        _nextBg = MakeButton(panel, PanelW - 370f, 50f, "▶", delegate { _page++; _builtPage = -1; });
        Image cancelBg = MakeButton(panel, PanelW - 230f, 180f, "放弃", OnCancelClicked);
        _cancelText = cancelBg.GetComponentInChildren<Text>();

        _root = content.gameObject;

        BuildCompare(content);
        _root.SetActive(false);
    }

    /// <summary>
    /// 悬浮对照板（S70）。**最后创建** = 画在最上层（Unity 的 UI 顺序就是 hierarchy 顺序）。
    ///
    /// 【为什么不在卡面上把两段字挤在一起】牌面文字区只有 102 px 高，"升级后 + 现在"
    /// 两段必须降到 11 号字才塞得下 —— 那是"为了让所有信息同时在场"牺牲了可读性。
    /// 而玩家看一张牌的时候，眼睛只需要盯这一张：悬浮给他一块大得多的空间，
    /// 还能把**变化的行**单独标出来（这是挤在卡面上做不到的）。
    /// </summary>
    private void BuildCompare(RectTransform content)
    {
        _contentRt = content;

        _compareRt = UiKit.Rect("Compare", content);
        _compareRt.anchorMin = new Vector2(0.5f, 0.5f);
        _compareRt.anchorMax = new Vector2(0.5f, 0.5f);
        _compareRt.pivot = new Vector2(0f, 1f);        // 左上角对着锚点，方便"挂在指针右下"
        _compareRt.sizeDelta = new Vector2(CompareW, CompareH);

        // 【一整组都不吃射线】它盖在卡砖上，能吃射线就会让"点看起来在牌上"的位置点空。
        // 用 CanvasGroup 而不是逐个关 raycastTarget：CardView 内部自带一块命中板，
        // 逐个关容易漏一个，而漏掉的那一个就正好是最上面那块。
        CanvasGroup group = _compareRt.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        Image bg = UiKit.Panel("Bg", _compareRt, 12, new Color(0.06f, 0.06f, 0.09f, 0.98f));
        UiKit.Stretch(bg.rectTransform);
        UiKit.Edge("Edge", _compareRt, 12, 2, new Color(0.88f, 0.76f, 0.42f, 0.55f));

        _labelNow = UiKit.Label("LabelNow", _compareRt, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
                                new Color(0.66f, 0.66f, 0.72f));
        UiKit.Place(_labelNow.rectTransform, 0f, 12f, CompareW * 0.5f, 22f);
        _labelNow.text = "现在";

        _labelNext = UiKit.Label("LabelNext", _compareRt, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
                                 new Color(0.92f, 0.79f, 0.44f));
        UiKit.Place(_labelNext.rectTransform, CompareW * 0.5f, 12f, CompareW * 0.5f, 22f);
        _labelNext.text = "升级后";

        // 中间那个箭头：两列各占一半，箭头骑在中缝上
        Text arrow = UiKit.Label("Arrow", _compareRt, 22, FontStyle.Bold, TextAnchor.MiddleCenter,
                                 new Color(0.92f, 0.79f, 0.44f, 0.85f));
        UiKit.Place(arrow.rectTransform, CompareW * 0.5f - 24f, CompareH * 0.5f - 12f, 48f, 30f);
        arrow.text = "→";

        // 卡面组件复用战斗手牌那一套（190×264，自带名称/费用/类型/美术/描述）。
        // 先传空：构造要求 card/spec，而此刻还不知道要显示哪张牌（hover 时才填）。
        // CardPalette.Accent(null) 是灰色兜底，不会炸。
        _cardNow = CardView.Create(_compareRt, null, null, null);
        PlaceCompareCard(_cardNow, -CompareHalfStep);

        _cardNext = CardView.Create(_compareRt, null, null, null);
        PlaceCompareCard(_cardNext, CompareHalfStep);

        _compareRt.gameObject.SetActive(false);
    }

    /// <summary>
    /// 把一张卡摆进对照板。
    /// 【为什么要 SetTarget + SnapToTarget】CardView.Update 每帧把 anchoredPosition
    /// lerp 回它自己的 `_slotPos`（默认 (0,0)）—— 只设 anchoredPosition 会被下一帧拽回原点。
    /// </summary>
    private static void PlaceCompareCard(CardView card, float x)
    {
        card.SetTarget(new Vector2(x, CompareBottom), 0f, 0f, 1f);
        card.SnapToTarget();
    }

    private Image MakeButton(RectTransform panel, float x, float w, string label, Action onClick)
    {
        Image bgImg = UiKit.Panel("Btn_" + label, panel, 10, new Color(0.20f, 0.20f, 0.26f, 1f));
        UiKit.Place(bgImg.rectTransform, x, 620f, w, 46f);
        UiKit.Edge("Edge", bgImg.transform, 10, 2, new Color(1f, 1f, 1f, 0.16f));
        bgImg.raycastTarget = true;

        Text t = UiKit.Label("Text", bgImg.transform, 17, FontStyle.Bold,
                             TextAnchor.MiddleCenter, new Color(0.92f, 0.92f, 0.95f));
        UiKit.Stretch(t.rectTransform);
        t.text = label;

        Button btn = bgImg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bgImg;
        btn.onClick.AddListener(delegate { onClick(); });

        return bgImg;
    }

    private void Update()
    {
        if (_flow == null) return;

        DeckPickModal modal = _flow.DeckPick;
        DeckPickSession session = modal != null ? modal.Session : null;
        bool open = session != null;

        if (_root != null && _root.activeSelf != open) _root.SetActive(open);

        // 【必须显式收】_compare 是 content 的子物体，_root 关掉时它只是"被一起关"，
        // activeSelf 仍是 true —— 下次面板打开会连上上一次那张牌的对照板一起弹出来。
        if (!open) { _page = 0; _builtSession = null; _builtPage = -1; HideCompare(); return; }

        // 没得选：Enter 里已经 Cancel 过（挂起位清了），这里只负责把面板关掉。
        if (session.IsEmpty) { modal.Finish(); return; }

        int pages = (session.Count + PageSize - 1) / PageSize;
        if (_page >= pages) _page = pages - 1;
        if (_page < 0) _page = 0;

        if (!ReferenceEquals(_builtSession, session) || _builtPage != _page)
        {
            Rebuild(session);
        }

        _titleText.text = session.Title;

        // 【为什么要加这句提示】悬浮是个"藏着"的交互 —— 不给提示的话，
        // 玩家只会看到卡面写着现在的数值，根本不知道还能看升级后的。
        // 只有升级模式加：删牌没有"之后"，那是纯噪音。
        _blurbText.text = session.Blurb
                          + (session.Purpose == DeckPickPurpose.Upgrade ? "　鼠标悬停在牌上可看升级前后对照。" : "");

        // 【措辞要跟后果一致】删牌是**付过钱**的，放弃等于钱白花 —— 必须写出来。
        // 升级是白得的，写"放弃"就够了。
        if (_cancelText != null)
        {
            _cancelText.text = session.Purpose == DeckPickPurpose.Remove ? "放弃（不退款）" : "放弃";
        }

        _pageText.text = pages > 1 ? (_page + 1) + " / " + pages : "";
        SetVisible(_prevBg, pages > 1);
        SetVisible(_nextBg, pages > 1);
    }

    private static void SetVisible(Image img, bool visible)
    {
        if (img != null && img.gameObject.activeSelf != visible) img.gameObject.SetActive(visible);
    }

    private void Rebuild(DeckPickSession session)
    {
        // 砖全都要重建 —— 旧的悬浮探针会跟着一起没，但**不会**收到 OnPointerExit。
        // 所以这里必须主动收一次，否则翻页后对照板会停在上一次那张牌上。
        HideCompare();

        for (int i = _gridRt.childCount - 1; i >= 0; i--) Destroy(_gridRt.GetChild(i).gameObject);

        int start = _page * PageSize;
        int end = Mathf.Min(start + PageSize, session.Count);

        for (int k = start; k < end; k++)
        {
            int deckIndex = session.Indices[k];       // ★ 用**牌库下标**，同名三张才分得开
            string cardId = _flow.Run.Deck[deckIndex];

            CardSpec spec;
            _flow.Library.TryGet(cardId, out spec);

            Image tileBg;
            RectTransform tile = NewTile(k - start, out tileBg);
            FillTile(tile, spec, cardId);

            // 【为什么不用 GetComponentInChildren】它返回的是"第一个" Image ——
            // 而卡面的第一个子物体是那条类型色条。按钮会挂到 5px 高的条上，几乎点不到。
            Button btn = tileBg.gameObject.AddComponent<Button>();
            btn.targetGraphic = tileBg;
            btn.onClick.AddListener(delegate { OnPicked(deckIndex); });

            // 【为什么挂在 tileBg 上，而不是外面那层空 RectTransform】EventSystem 派发
            // pointerEnter 时只调**最近的**那个实现了该接口的 GameObject（GetEventHandler
            // 从命中点向上找第一个），而 Button 本身就是 IPointerEnterHandler ——
            // 它挡在外面，挂在父节点上的探针永远收不到事件。同一 GameObject 上的多个
            // 实现者则会被**全部**调用（Execute 遍历该物体的全部组件），所以必须同层。
            DeckTileHover hover = tileBg.gameObject.AddComponent<DeckTileHover>();
            hover.DeckIndex = deckIndex;
            hover.Entered = OnTileHover;
            hover.Exited = HideCompare;
        }

        _builtSession = session;
        _builtPage = _page;
    }

    private RectTransform NewTile(int slot, out Image bg)
    {
        int col = slot % Columns;
        int row = slot / Columns;

        RectTransform tile = UiKit.Rect("Tile" + slot, _gridRt);
        UiKit.Place(tile, GridX + col * (TileW + GapX), row * (TileH + GapY), TileW, TileH);

        bg = UiKit.Panel("Bg", tile, 10, new Color(0.14f, 0.14f, 0.18f, 1f));
        UiKit.Stretch(bg.rectTransform);
        UiKit.Edge("Edge", bg.rectTransform, 10, 2, new Color(1f, 1f, 1f, 0.14f));
        bg.raycastTarget = true;

        return tile;
    }

    private void FillTile(RectTransform tile, CardSpec spec, string cardId)
    {
        Color accent = CardPalette.Accent(spec);

        Image strip = UiKit.Panel("Strip", tile, 4, accent);
        UiKit.Place(strip.rectTransform, 8f, 8f, TileW - 16f, 5f);
        strip.raycastTarget = false;

        if (spec != null)
        {
            Image orb = UiKit.Circle("Cost", tile, 44, new Color(0.10f, 0.12f, 0.24f, 0.95f));
            UiKit.Place(orb.rectTransform, 10f, 18f, 44f, 44f);
            orb.raycastTarget = false;

            Text costText = UiKit.Label("Text", orb.transform, 22, FontStyle.Bold,
                                        TextAnchor.MiddleCenter, Color.white);
            UiKit.Stretch(costText.rectTransform);
            costText.text = spec.Cost.ToString();
        }

        Text nameText = UiKit.Label("Name", tile, 17, FontStyle.Bold, TextAnchor.UpperLeft,
                                    new Color(0.96f, 0.94f, 0.88f));
        UiKit.Place(nameText.rectTransform, spec != null ? 60f : 14f, 20f, TileW - 70f, 26f);
        nameText.text = spec != null ? spec.DisplayName : cardId;

        Text typeText = UiKit.Label("Type", tile, 12, FontStyle.Bold, TextAnchor.UpperLeft,
                                    new Color(accent.r, accent.g, accent.b, 0.95f));
        UiKit.Place(typeText.rectTransform, spec != null ? 60f : 14f, 46f, TileW - 70f, 18f);
        typeText.text = spec != null ? CardText.TypeName(spec.Type) : "";

        // 卡面区（同商店）：有图用图，没图画类型色块 + 大字
        Image face = UiKit.Panel("Face", tile, 6, new Color(accent.r, accent.g, accent.b, 0.20f));
        UiKit.Place(face.rectTransform, 12f, 66f, TileW - 24f, 96f);
        face.raycastTarget = false;

        Text glyph = UiKit.Label("Glyph", face.transform, 46, FontStyle.Bold,
                                 TextAnchor.MiddleCenter, new Color(accent.r, accent.g, accent.b, 0.62f));
        UiKit.Stretch(glyph.rectTransform);
        glyph.text = spec == null ? "?" : GlyphOf(spec.Type);

        if (_art != null && !string.IsNullOrEmpty(cardId))
        {
            Sprite sprite = _art(cardId);
            if (sprite != null)
            {
                face.sprite = sprite;
                face.type = Image.Type.Simple;
                face.color = Color.white;
                face.preserveAspect = true;
                glyph.gameObject.SetActive(false);
            }
        }

        Text effectText = UiKit.Label("Effect", tile, 13, FontStyle.Normal, TextAnchor.UpperLeft,
                                      new Color(0.80f, 0.80f, 0.85f));
        UiKit.Place(effectText.rectTransform, 14f, 168f, TileW - 28f, TileH - 178f);
        effectText.horizontalOverflow = HorizontalWrapMode.Wrap;
        effectText.verticalOverflow = VerticalWrapMode.Truncate;

        // 卡面只写"现在"的效果，和删牌模式一模一样（S70）。
        // "升级后会变成什么"搬到了悬浮对照板 —— 见 BuildCompare 里的理由。
        effectText.text = spec != null ? CardText.Detailed(spec) : "";
    }

    private static string GlyphOf(CardType type)
    {
        if (type == CardType.Attack) return "攻";
        if (type == CardType.Power) return "能";
        return "技";
    }

    private void OnPicked(int deckIndex)
    {
        if (_flow == null || _flow.DeckPick == null || _flow.DeckPick.Session == null) return;

        _flow.DeckPick.Session.Pick(deckIndex);
        _flow.DeckPick.Finish();
    }

    private void OnCancelClicked()
    {
        if (_flow == null || _flow.DeckPick == null) return;

        if (_flow.DeckPick.Session != null) _flow.DeckPick.Session.Cancel();
        _flow.DeckPick.Finish();
    }

    // ——— 悬浮对照板（S70）———

    /// <summary>
    /// 指针进到某块卡砖上。
    ///
    /// 【只在"升级"模式下弹】删牌模式没有"之后"这回事，弹一块写着「这张牌没有升级版」的
    /// 板子只是噪音。删牌时卡面本来就写着完整效果，够看了。
    /// </summary>
    private void OnTileHover(int deckIndex)
    {
        if (_flow == null || _flow.DeckPick == null || _flow.Library == null) return;

        DeckPickSession session = _flow.DeckPick.Session;
        if (session == null || session.Purpose != DeckPickPurpose.Upgrade) return;
        if (deckIndex < 0 || deckIndex >= _flow.Run.Deck.Count) return;

        string cardId = _flow.Run.Deck[deckIndex];

        CardSpec spec;
        if (!_flow.Library.TryGet(cardId, out spec) || spec == null) return;

        if (_hoverIndex == deckIndex && _compareRt.gameObject.activeSelf)
        {
            PlaceCompare();       // 同一张牌重复进入：只挪位置，不重算内容
            return;
        }

        CardSpec upgraded = null;
        if (!string.IsNullOrEmpty(spec.UpgradedIntoId))
        {
            _flow.Library.TryGet(spec.UpgradedIntoId, out upgraded);
        }

        // 【查不到升级版就不弹】候选表只收「有 UpgradedIntoId」的牌，所以正常情况下
        // 这里不会走到。真走到了说明数据表漏配 —— 此时宁可什么都不显示，
        // 也不要并排摆两张一模一样的牌（那会让人以为"升级没效果"）。
        if (upgraded == null) { HideCompare(); return; }

        _hoverIndex = deckIndex;

        // 【美术按"牌"不按"等级"】strike_plus 没有自己的图，Resolve 会落到默认卡图；
        // 而右边那张应该是"同一张牌变强了"，不是"另一张牌"。所以两张都用基础卡的图。
        Sprite art = _art != null ? _art(cardId) : null;

        _cardNow.SetCard(new CardInstance(0, cardId), spec, art);
        _cardNext.SetCard(new CardInstance(0, spec.UpgradedIntoId), upgraded, art);

        _compareRt.gameObject.SetActive(true);
        PlaceCompare();
    }

    private void HideCompare()
    {
        _hoverIndex = -1;
        if (_compareRt != null && _compareRt.gameObject.activeSelf) _compareRt.gameObject.SetActive(false);
    }

    /// <summary>
    /// 挂在指针右下（放不下就翻到左侧/上方），并夹在屏幕内。
    /// 用 ScreenPointToLocalPointInRectangle 而不用 mousePosition 直接换算：
    /// 后者要自己乘除 CanvasScaler 的 scaleFactor，而那是随时会被改的参数。
    /// </summary>
    private void PlaceCompare()
    {
        if (_contentRt == null) return;

        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _contentRt, Input.mousePosition, null, out local)) return;

        Vector2 size = _compareRt.sizeDelta;
        float halfW = _contentRt.rect.width * 0.5f;
        float halfH = _contentRt.rect.height * 0.5f;

        const float gap = 18f;
        const float margin = 16f;

        Vector2 pos = local + new Vector2(gap, -14f);        // 左上角落在指针右下

        if (pos.x + size.x > halfW - margin) pos.x = local.x - gap - size.x;
        if (pos.y - size.y < -halfH + margin) pos.y = local.y + size.y + 14f;

        // 两侧都放不下（极窄屏）时，宁可压住一点也不能出界
        float minX = -halfW + margin;
        float maxX = halfW - margin - size.x;
        pos.x = maxX < minX ? minX : Mathf.Clamp(pos.x, minX, maxX);

        float maxY = halfH - margin;
        float minY = -halfH + margin + size.y;
        pos.y = maxY < minY ? maxY : Mathf.Clamp(pos.y, minY, maxY);

        _compareRt.anchoredPosition = pos;
    }
}
