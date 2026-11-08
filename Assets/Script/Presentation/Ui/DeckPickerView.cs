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
        UiKit.Place(_blurbText.rectTransform, 28f, 50f, PanelW - 56f, 40f);
        _blurbText.horizontalOverflow = HorizontalWrapMode.Wrap;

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
        _root.SetActive(false);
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
        if (!open) { _page = 0; _builtSession = null; _builtPage = -1; return; }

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
        _blurbText.text = session.Blurb;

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
}
