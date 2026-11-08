// 表现层 · 商店面板（S31）· 卡面网格版
//
// 【为什么是卡面网格，不是行列表】第一版做成了"名字 + 效果 + 价格"的行，
// 900px 宽的一行里 460px 只放了个名字 —— 大量留白，而**卡面才是货架上真正的信息**：
// 费用、类型、插画、效果全在一张图上，玩家能横向比较。
//
// 【为什么不直接用 CardView】CardView 自带拖拽/抬起/倾斜/扇形排布，它假设自己在**手牌**里。
// 塞进货架会把"点一下买"变成"拖出去打出"。所以这里写一个**静态卡面**：
// 只借它的配色（CardPalette）和图（CardArtLibrary），交互只有"点一下"。
//
// 【它只管"买"，不再管"选牌删牌"】S31 起，删牌和升级共用 `DeckPickerView`：
// 买下删牌服务 → 立挂起位 → 宿主弹出选牌面板（叠在商店之上）。
// 好处是"从牌库里挑一张"只有一份实现，不会出现"商店里能删、休息处不能删"这种分裂。
//
// 【三个已经踩过的坑，别改回去】
//   ① 压暗层必须和面板一起开关（挂在视图根上会常驻：屏幕发灰 + 吃掉全屏点击）
//   ② `UiKit.Panel` 的 raycastTarget 默认 false（装饰块），当按钮的必须自己打开
//   ③ 卡面与固定按钮的矩形不许重叠（uGUI 只认 sibling 顺序）

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class ShopPanelView : MonoBehaviour
{
    private const float PanelW = 760f;
    private const float PanelH = 870f;

    private const float TileW = 200f;
    private const float TileH = 280f;
    private const float GapX = 24f;
    private const float GapY = 46f;
    private const float GridX = 56f;
    private const float GridY = 116f;

    private const int Columns = 3;

    private static readonly Color ServiceColor = new Color(0.86f, 0.72f, 0.28f);

    private GameFlow _flow;
    private Func<string, Sprite> _art;

    private GameObject _root;
    private RectTransform _gridRt;
    private Text _goldText;
    private Text _titleText;
    private Text _blurbText;
    private Text _messageText;

    private int _builtCount = -1;

    /// <summary>上次构建时已售出的件数。**售出状态变了必须重建** ——
    /// 2026-10-22 反馈："商品售完后还会显示"。因为买下时 Offers.Count 没变、
    /// 只改了 Sold 标志，而重建只看数量，于是"已售出"那一版根本没被画出来。</summary>
    private int _builtSold = -1;

    public static ShopPanelView Create(Transform parent)
    {
        GameObject go = new GameObject("ShopPanel", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        ShopPanelView view = go.AddComponent<ShopPanelView>();
        view.BuildFrame();
        return view;
    }

    public void Bind(GameFlow flow, Func<string, Sprite> art)
    {
        _flow = flow;
        _art = art;
    }

    // ————————————————————————————————————————————————

    private void BuildFrame()
    {
        UiKit.Stretch((RectTransform)transform);

        RectTransform content = UiKit.Rect("ShopContent", transform);
        UiKit.Stretch(content);

        Image dim = UiKit.Panel("Dim", content, 0, new Color(0f, 0f, 0f, 0.70f));
        UiKit.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        RectTransform panel = UiKit.Rect("Panel", content);
        UiKit.Anchor(panel, 0.5f, 0.5f, Vector2.zero, new Vector2(PanelW, PanelH));

        Image bg = UiKit.Panel("Bg", panel, 14, new Color(0.08f, 0.08f, 0.11f, 0.99f));
        UiKit.Stretch(bg.rectTransform);
        UiKit.Edge("Edge", panel, 14, 2, new Color(0.85f, 0.72f, 0.40f, 0.55f));

        _titleText = UiKit.Label("Title", panel, 24, FontStyle.Bold, TextAnchor.UpperLeft,
                                 new Color(0.96f, 0.90f, 0.76f));
        UiKit.Place(_titleText.rectTransform, 28f, 16f, 460f, 32f);
        _titleText.text = "行脚商人";

        _goldText = UiKit.Label("Gold", panel, 22, FontStyle.Bold, TextAnchor.UpperRight,
                                new Color(0.96f, 0.80f, 0.36f));
        UiKit.Place(_goldText.rectTransform, PanelW - 228f, 16f, 200f, 32f);

        _blurbText = UiKit.Label("Blurb", panel, 14, FontStyle.Normal, TextAnchor.UpperLeft,
                                 new Color(0.72f, 0.72f, 0.76f));
        UiKit.Place(_blurbText.rectTransform, 28f, 50f, PanelW - 56f, 40f);
        _blurbText.horizontalOverflow = HorizontalWrapMode.Wrap;

        _gridRt = UiKit.Rect("Grid", panel);
        UiKit.Place(_gridRt, 0f, GridY, PanelW, TileH * 2 + GapY + 40f);

        _messageText = UiKit.Label("Message", panel, 15, FontStyle.Bold, TextAnchor.MiddleLeft,
                                   new Color(0.95f, 0.55f, 0.42f));
        UiKit.Place(_messageText.rectTransform, 28f, 762f, 400f, 26f);

        Image closeBg = UiKit.Panel("Close", panel, 10, new Color(0.20f, 0.20f, 0.26f, 1f));
        UiKit.Place(closeBg.rectTransform, PanelW - 150f, 806f, 122f, 46f);
        UiKit.Edge("Edge", closeBg.transform, 10, 2, new Color(1f, 1f, 1f, 0.16f));
        closeBg.raycastTarget = true;   // ★ Panel() 默认关射线

        Text closeText = UiKit.Label("Text", closeBg.transform, 17, FontStyle.Bold,
                                     TextAnchor.MiddleCenter, new Color(0.92f, 0.92f, 0.95f));
        UiKit.Stretch(closeText.rectTransform);
        closeText.text = "离开";

        Button closeBtn = closeBg.gameObject.AddComponent<Button>();
        closeBtn.targetGraphic = closeBg;
        closeBtn.onClick.AddListener(OnCloseClicked);

        _root = content.gameObject;
        _root.SetActive(false);
    }

    private void Update()
    {
        if (_flow == null) return;

        ShopModal shop = _flow.Shop;
        bool open = shop != null && shop.Session != null;

        if (_root != null && _root.activeSelf != open) _root.SetActive(open);
        if (!open) { _builtCount = -1; return; }

        ShopSession session = shop.Session;

        int soldCount = 0;
        for (int i = 0; i < session.Offers.Count; i++) if (session.Offers[i].Sold) soldCount++;

        if (_builtCount != session.Offers.Count || _builtSold != soldCount) Rebuild(session.Offers);

        _titleText.text = shop.Title;
        _blurbText.text = shop.Blurb;
        _goldText.text = "◆ " + session.Gold;
        _messageText.text = session.Message == null ? "" : session.Message;

        for (int i = 0; i < session.Offers.Count; i++)
        {
            ShopOffer offer = session.Offers[i];
            if (offer.Sold) continue;      // 空槽自带配色，不再参与"买不起"的压暗

            float dim = session.Gold < offer.Price ? 0.55f : 1f;
            Image bg = _gridRt.GetChild(i) != null ? _gridRt.GetChild(i).GetComponentInChildren<Image>() : null;
            if (bg != null) bg.color = new Color(0.14f, 0.14f, 0.18f, dim);
        }
    }

    // ———————————————————————————————————————————————— 重建

    private void Rebuild(List<ShopOffer> offers)
    {
        for (int i = _gridRt.childCount - 1; i >= 0; i--) Destroy(_gridRt.GetChild(i).gameObject);

        for (int i = 0; i < offers.Count; i++)
        {
            int index = i;
            ShopOffer offer = offers[i];
            CardSpec spec = SpecOf(offer);

            RectTransform tile = NewTile(i, out Image bg);

            // 【售出 = 空槽】不再保留卡面。理由：卖掉的牌留在货架上也点不了，
            // 却还在跟其它商品抢注意力；而"已售出"三个字写在卡面中间时，
            // 玩家第一眼看到的仍然是那张牌。
            if (offer.Sold)
            {
                BuildSoldSlot(tile, bg);
                continue;
            }

            FillTile(tile, bg, spec, offer,
                     offer.IsCard ? EffectLine(spec) : "从牌库里删掉一张牌（永久）",
                     offer.IsCard ? TypeNameOf(spec) : "服务",
                     offer.IsCard && spec != null ? spec.Cost : -1,
                     !offer.IsCard);

            Text price = UiKit.Label("Price", tile, 19, FontStyle.Bold, TextAnchor.MiddleCenter,
                                     new Color(0.96f, 0.80f, 0.36f));
            UiKit.Place(price.rectTransform, 0f, TileH + 6f, TileW, 26f);
            price.text = "◆ " + offer.Price;

            Button btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(delegate { OnOfferClicked(index); });

            // hover 抬起：扫一眼就能读这张牌。Target 指整格，价格跟着一起动。
            ShopTileHover hover = bg.gameObject.AddComponent<ShopTileHover>();
            hover.Target = tile;
            hover.CaptureRest();
        }

        _builtCount = offers.Count;

        // 【★ 必须写回售出件数】漏了这一行的后果不是"少重建一次"，而是**每帧都重建**：
        // 条件是 `_builtSold != soldCount`，它恒为 -1 ⇒ 恒成立 ⇒ 每帧把 6 张卡面销毁重建一遍。
        // 表现是"点了没反应" —— 指针按下与抬起之间，按钮已经被销毁了。
        // 2026-10-23 真机踩到。教训：**加进重建条件的每一个字段，都要在重建末尾写回**，
        // 否则就退化成"每帧重建"，而它的症状（点不动）看起来像输入问题。
        int soldNow = 0;
        for (int i = 0; i < offers.Count; i++) if (offers[i].Sold) soldNow++;
        _builtSold = soldNow;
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
        bg.raycastTarget = true;   // ★ 整张卡面就是按钮

        return tile;
    }

    /// <summary>把一张卡画成静态卡面：类型色条 + 费用球 + 名字 + 类型 + 卡面 + 效果。</summary>
    private void FillTile(RectTransform tile, Image bg, CardSpec spec, ShopOffer offer,
                          string effect, string typeName, int cost, bool isService)
    {
        Color accent = isService ? ServiceColor : CardPalette.Accent(spec);

        Image strip = UiKit.Panel("Strip", tile, 4, accent);
        UiKit.Place(strip.rectTransform, 8f, 8f, TileW - 16f, 5f);
        strip.raycastTarget = false;

        if (cost >= 0)
        {
            Image orb = UiKit.Circle("Cost", tile, 44, new Color(0.10f, 0.12f, 0.24f, 0.95f));
            UiKit.Place(orb.rectTransform, 10f, 18f, 44f, 44f);
            orb.raycastTarget = false;

            Text costText = UiKit.Label("Text", orb.transform, 22, FontStyle.Bold,
                                        TextAnchor.MiddleCenter, Color.white);
            UiKit.Stretch(costText.rectTransform);
            costText.text = cost.ToString();
        }

        string title = isService ? "删掉一张牌" : TextOf(spec, offer.CardId);

        Text nameText = UiKit.Label("Name", tile, 17, FontStyle.Bold, TextAnchor.UpperLeft,
                                    new Color(0.96f, 0.94f, 0.88f));
        UiKit.Place(nameText.rectTransform, cost >= 0 ? 60f : 14f, 20f, TileW - 70f, 26f);
        nameText.text = title;

        Text typeText = UiKit.Label("Type", tile, 12, FontStyle.Bold, TextAnchor.UpperLeft,
                                    new Color(accent.r, accent.g, accent.b, 0.95f));
        UiKit.Place(typeText.rectTransform, cost >= 0 ? 60f : 14f, 46f, TileW - 70f, 18f);
        typeText.text = typeName;

        // ——— 卡面区：**必须有"面"，图只是它的装饰** ———
        //
        // 【为什么不能"有图才画"】31 张卡里只有 3 张有插画，且兜底图可能没配
        // （`CardArtLibrary.Resolve` 在兜底也为空时返回 null）。按"有图才画"处理，
        // 绝大多数卡在货架上就只剩一段文字 —— 那不是卡面，是列表项。
        float faceTop = 66f;
        float faceH = 96f;

        Image face = UiKit.Panel("Face", tile, 6, new Color(accent.r, accent.g, accent.b, 0.20f));
        UiKit.Place(face.rectTransform, 12f, faceTop, TileW - 24f, faceH);
        face.raycastTarget = false;

        Text glyph = UiKit.Label("Glyph", face.transform, 46, FontStyle.Bold,
                                 TextAnchor.MiddleCenter, new Color(accent.r, accent.g, accent.b, 0.62f));
        UiKit.Stretch(glyph.rectTransform);
        glyph.text = GlyphOf(typeName, isService);

        string cardId = offer != null && offer.IsCard ? offer.CardId : null;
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
        UiKit.Place(effectText.rectTransform, 14f, faceTop + faceH + 6f, TileW - 28f, TileH - faceTop - faceH - 16f);
        effectText.horizontalOverflow = HorizontalWrapMode.Wrap;
        effectText.verticalOverflow = VerticalWrapMode.Truncate;
        effectText.text = effect;
    }

    /// <summary>没有插画时卡面上的那个大字。一个字符就够认，而且不会挤。</summary>
    private static string GlyphOf(string typeName, bool isService)
    {
        if (isService) return "服";
        if (typeName == "攻击") return "攻";
        if (typeName == "能力") return "能";
        return "技";
    }

    /// <summary>
    /// 已售出 = **一个空槽**，不是"盖了戳的卡"。
    ///
    /// 【为什么位子要留着】整格消失会让货架重排，玩家会以为"本来就只卖四件"，
    /// 也失去了"这格曾经有货"的信息。空槽保留位置，只是不再画卡面。
    /// </summary>
    private void BuildSoldSlot(RectTransform tile, Image bg)
    {
        bg.color = new Color(0.085f, 0.085f, 0.11f, 1f);
        bg.raycastTarget = false;      // 卖掉的格子不该再吃点击

        Image inset = UiKit.Panel("Inset", tile, 8, new Color(0.06f, 0.06f, 0.08f, 1f));
        UiKit.Place(inset.rectTransform, 10f, 10f, TileW - 20f, TileH - 20f);
        UiKit.Edge("Edge", inset.transform, 8, 1, new Color(1f, 1f, 1f, 0.07f));
        inset.raycastTarget = false;

        Text stamp = UiKit.Label("Stamp", tile, 20, FontStyle.Bold,
                                 TextAnchor.MiddleCenter, new Color(0.42f, 0.40f, 0.40f));
        UiKit.Place(stamp.rectTransform, 0f, TileH * 0.5f - 16f, TileW, 32f);
        stamp.text = "已售出";
        stamp.raycastTarget = false;
    }

    // ———————————————————————————————————————————————— 数据

    private CardSpec SpecOf(ShopOffer offer)
    {
        if (offer == null || !offer.IsCard || _flow == null || _flow.Library == null) return null;
        CardSpec spec;
        return _flow.Library.TryGet(offer.CardId, out spec) ? spec : null;
    }

    private static string EffectLine(CardSpec spec)
    {
        if (spec == null) return "";
        return CardText.Detailed(spec);
    }

    private static string TypeNameOf(CardSpec spec)
    {
        return spec == null ? "" : CardText.TypeName(spec.Type);
    }

    private static string TextOf(CardSpec spec, string fallback)
    {
        if (spec == null) return fallback;
        return string.IsNullOrEmpty(spec.DisplayName) ? fallback : spec.DisplayName;
    }

    // ———————————————————————————————————————————————— 点击

    private void OnOfferClicked(int index)
    {
        if (_flow == null || _flow.Shop == null) return;
        _flow.Shop.TryBuy(index);
    }

    private void OnCloseClicked()
    {
        if (_flow == null || _flow.Shop == null) return;
        _flow.Shop.Close();
    }
}
