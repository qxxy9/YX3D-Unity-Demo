// L4 表现层 · 单张卡牌的 uGUI 视图
//
// 卡面构成（自顶向下）：费用圆 / 卡名条 / 插画区 / 描述框，外框颜色 = 卡牌类型。
// 除了插画之外全部程序化生成 —— 换一张卡，框和圆自动就是对的。
//
// 【两层结构：卡位（=命中区） / 卡面】—— 这不是为了好看，是为了"悬停不抖"
//   根节点 _rt  ：位置 = 卡位，**静止**。它自带一块透明 Image，就是本卡的命中区。
//                 只有"手牌收放"（打出一张，剩下的滑过去）才缓动它的位置。
//                 rect 尺寸跟着卡片状态算（见 ApplyHitRect），但底边始终钉在卡位上。
//   _visual     ：抬起 / 倾斜 / 缩放全部只作用在这一层，看得见的东西都挂在它下面。
//
// 为什么命中区绝不能整体跟着抬起：
//   悬停会让卡抬起。如果命中矩形整个跟着抬，指针（没动）就掉出了矩形外，
//   uGUI 下一帧把 Enter 发给旁边那张牌 → 两张牌每帧互相抢 Enter/Exit，
//   表现就是"鼠标停在重叠处时卡牌疯狂抽搐"。底边钉在卡位上，指针就永远不会被甩出去。
//
// 命中区 = 卡位 ∪ 卡面当前矩形（见 ApplyHitRect）：抬起来的那截也点得到，
// 但**只有抬起的那张**才向上长，手牌上方的空间仍然是空的。
// 这一点踩过：一开始让所有卡的命中区固定加高，结果那块加高区罩住了
// 屏幕中部的敌人 —— 选目标时怎么点都点在牌上，等于换个方式重现"选不中敌人"。
//
// 【它不认识逻辑】只读 CardSpec + CardInstance 这两个纯数据对象；
// 点击只往外抛事件，谁处理是上层的事。这就是"表现层只读"的落地方式。
//
// 【两种出牌方式并存】点击两段式（点选中 → 点目标 / 再点自己）与拖拽
// （按住拖到目标上松手）。两者由 uGUI 的拖拽阈值分开：位移超过阈值才走 BeginDrag，
// 没超过就只走 Click —— 引擎已经分好了，本类不需要自己写死区判断。
// 本类只把事件往外抛；"这次拖拽算不算打出"是 CardBoardView 的判断。
//
// 【为什么动画用插值而不是 DOTween】
// 项目没装 DOTween，也不值得为"抬起 / 倾斜 / 放大"三个值引入一个包。
// 1 - exp(-k·dt) 是指数收敛，与帧率无关，和"Lerp(a,b,0.2)"那种写法的差别
// 在高帧率下非常明显（后者会随帧率变快）。

using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Yx3d.Logic;

/// <summary>卡牌配色。按类型给强调色 —— 一眼能分出攻击牌和技能牌。</summary>
public static class CardPalette
{
    // 【S55】改成读 UI 主题：卡牌类型色是最常被调的一组
    // （"攻击太红/能力太淡"这种反馈），而它同时影响卡框、类型角标、卡池筛选。
    // 用属性而不是 static readonly 字段：字段在类型加载时求值一次，
    // 那时主题可能还没载入 —— 会永久锁在默认值上。
    public static Color Attack { get { return UiTheme.CardAttack; } }
    public static Color Skill { get { return UiTheme.CardSkill; } }
    public static Color Power { get { return UiTheme.CardPower; } }
    public static Color Event { get { return UiTheme.CardEvent; } }
    public static readonly Color Unknown = new Color(0.55f, 0.55f, 0.58f);

    public static Color Accent(CardSpec spec)
    {
        if (spec == null) return Unknown;
        switch (spec.Type)
        {
            case CardType.Attack: return Attack;
            case CardType.Skill: return Skill;
            case CardType.Power: return Power;
            case CardType.Event: return Event;
            default: return Unknown;
        }
    }
}

public class CardView : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler,
    IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public const float Width = 190f;
    public const float Height = 264f;

    private const float PadX = 10f;
    private const float NameTop = 9f;
    private const float NameH = 32f;
    private const float ArtTop = 47f;
    private const float ArtH = 118f;
    private const float DescTop = 171f;
    private const float DescH = 83f;
    private const float CostSize = 42f;
    private const float Smooth = 16f;

    private static readonly Regex Digits = new Regex(@"\d+", RegexOptions.Compiled);

    public CardInstance Card { get; private set; }
    public CardSpec Spec { get; private set; }
    public bool Hovered { get; private set; }
    public bool Selected { get; private set; }
    public bool Playable { get; private set; }

    /// <summary>左键点击。上层决定"这是选中还是打出"。**拖拽结束不会触发它。**</summary>
    public System.Action<CardView> Clicked;

    /// <summary>右键点击（取消选中）。</summary>
    public System.Action<CardView> RightClicked;

    // ——— 拖拽出牌（2026-10-13 增，与点击两段式并存） ———
    // 参数是屏幕坐标的指针位置：拖拽期间指针被本卡"捕获"，
    // 全屏挡板收不到移动事件，所以位置必须由拖拽事件自己带出来。

    public System.Action<CardView, Vector2> DragBegan;
    public System.Action<CardView, Vector2> Dragged;
    public System.Action<CardView, Vector2> DragEnded;

    private bool _dragging;
    private bool _wasDragging;

    private RectTransform _rt;         // 卡位（静止，带命中区）
    private RectTransform _visual;     // 卡面（抬起/倾斜/缩放都在这层）
    private Image _bg, _frame, _artBg, _art, _nameBar, _descBg, _cost;
    private Text _nameText, _costText, _descText;

    /// <summary>
    /// 卡面数字的预览上下文（S114）：当前玩家状态 + 当前指向的目标。
    /// 为空时显示卡面原值（图鉴、选牌面板、没有悬停目标时都走这条）。
    /// </summary>
    private CombatState _previewState;
    private CombatantState _previewSource;
    private CombatantState _previewTarget;
    private Image _typeBg;
    private Text _typeText;

    private Vector2 _slotPos;
    private float _lift;
    private float _targetRot;
    private float _targetScale = 1f;
    private bool _dirty = true;

    // ————————————————————————————————————————————————

    public static CardView Create(RectTransform parent, CardInstance card, CardSpec spec, Sprite art)
    {
        GameObject go = new GameObject("Card " + (card != null ? card.DefId : "?"), typeof(RectTransform));
        go.transform.SetParent(parent, false);

        CardView view = go.AddComponent<CardView>();
        view.Build(card, spec, art);
        return view;
    }

    /// <summary>
    /// 目标姿态。slotPos 是"卡位"（不动的那个位置），lift 是卡面相对卡位的抬起量。
    /// 分开传的理由见文件头：命中区跟着卡位长，不跟着抬起跑。
    /// </summary>
    public void SetTarget(Vector2 slotPosition, float lift, float rotation, float scale)
    {
        _slotPos = slotPosition;
        _lift = lift;
        _targetRot = rotation;
        _targetScale = scale;

        ApplyHitRect();
    }

    /// <summary>
    /// 命中区 = 卡位 ∪ 卡面当前所在的矩形。
    ///
    /// 为什么不直接跟着卡面走：卡面一抬起就会从指针底下溜走，uGUI 下一帧就把 Enter
    /// 发给旁边那张 —— 两张牌每帧互抢，表现就是抽搐。保住"卡位"这一块，指针永远不会被甩出去。
    ///
    /// 为什么还要跟着卡面往上长：抬起之后卡片确实跑到上面去了，那截也得点得到
    /// （"选中的牌再点一次"就靠它）。而且那截屏幕上本来画的就是这张卡，点它当然算它 ——
    /// 反过来说，**只有抬起的那张才往上长**，所以手牌上方的空间仍然是空的，
    /// 不会把屏幕中部的敌人罩住（这一点踩过：给所有卡都固定加高，等于换个方式挡住敌人）。
    /// </summary>
    private void ApplyHitRect()
    {
        if (_rt == null || _targetScale <= 0f) return;

        Vector2 want = new Vector2(Width * _targetScale,
                                   Height * _targetScale + Mathf.Max(0f, _lift));

        // 变了才写：sizeDelta 每帧写会触发 Canvas 重建
        if (_rt.sizeDelta != want) _rt.sizeDelta = want;
    }

    /// <summary>首帧直接吸附到目标姿态，避免从 (0,0) 飞进来。</summary>
    public void SnapToTarget()    {
        if (_rt == null) return;
        _rt.anchoredPosition = _slotPos;

        if (_visual == null) return;
        _visual.anchoredPosition = new Vector2(0f, _lift);
        _visual.localEulerAngles = new Vector3(0f, 0f, _targetRot);
        _visual.localScale = new Vector3(_targetScale, _targetScale, 1f);
    }

    public void SetPlayable(bool value)
    {
        if (Playable == value) return;
        Playable = value;
        _dirty = true;
    }

    public void SetSelected(bool value)
    {
        if (Selected == value) return;
        Selected = value;
        _dirty = true;
    }

    /// <summary>
    /// 换一张牌，复用同一个卡面（S70）。
    ///
    /// 【为什么不是每次销毁重建】悬浮预览会在指针移动时不停换内容 ——
    /// 每换一次就 Destroy + 重建十几个 UI 对象，GC 会跟着指针抖。
    /// 卡面的结构（名称/费用/描述/类型/边框）本来就和"是哪张牌"无关，只是内容不同。
    /// </summary>
    public void SetCard(CardInstance card, CardSpec spec, Sprite art)
    {
        Card = card;
        Spec = spec;

        if (_art != null)
        {
            _art.sprite = art;
            _art.enabled = art != null;
        }

        ApplyContent();
        ApplyVisual();
    }

    /// <summary>
    /// 设定"这张牌现在指向谁"（S114）。数字会按实际修正重算 ——
    /// 6 点伤害打在有易伤的敌人身上，卡面就写 9（+3）。
    ///
    /// 【为什么 target 可以为空】没有悬停目标时仍要显示**自身修正**（力量 / 虚弱）：
    /// 玩家身上挂着虚弱时，打谁都是那个被削过的数，看不见就等于骗人。
    /// </summary>
    public void SetPreview(CombatState state, CombatantState source, CombatantState target)
    {
        if (ReferenceEquals(_previewState, state)
            && ReferenceEquals(_previewSource, source)
            && ReferenceEquals(_previewTarget, target)) return;

        _previewState = state;
        _previewSource = source;
        _previewTarget = target;
        ApplyContent();
    }

    // ————————————————————————————————————————————————

    private void Build(CardInstance card, CardSpec spec, Sprite art)
    {
        Card = card;
        Spec = spec;
        Playable = true;

        _rt = (RectTransform)transform;
        _rt.anchorMin = new Vector2(0.5f, 0f);
        _rt.anchorMax = new Vector2(0.5f, 0f);
        _rt.pivot = new Vector2(0.5f, 0f);
        _rt.anchoredPosition = Vector2.zero;
        _rt.sizeDelta = new Vector2(Width, Height);

        // 命中区：铺在根节点上的透明挡板。它是本卡唯一的 raycastTarget，
        // 位置由"卡位"决定，永不动画 —— 这是悬停稳定的前提。
        // alpha 不设 0：某些平台下 alpha=0 的 Image 会被优化掉射线检测（同 UiRoot 的约定）。
        Image hit = gameObject.AddComponent<Image>();
        hit.sprite = UiSprites.Solid();
        hit.color = new Color(0f, 0f, 0f, 0.004f);
        hit.raycastTarget = true;

        // 卡面：所有看得见的东西都挂在这层，整体做抬起 / 倾斜 / 缩放。
        // 它贴在卡位底部（正好一张卡的高度），多出来的那截是命中区。
        _visual = NewChildRect(transform, "Visual");
        _visual.anchorMin = new Vector2(0.5f, 0f);
        _visual.anchorMax = new Vector2(0.5f, 0f);
        _visual.pivot = new Vector2(0.5f, 0f);
        _visual.anchoredPosition = Vector2.zero;
        _visual.sizeDelta = new Vector2(Width, Height);

        _bg = AddImage("Bg", UiSprites.FillRect(14), Stretch(_visual), false);

        _artBg = AddImage("ArtBg", UiSprites.FillRect(8),
                          Place(_visual, PadX, ArtTop, Width - PadX * 2f, ArtH), false);

        _art = AddImage("Art", null,
                        Place(_visual, PadX + 3f, ArtTop + 3f, Width - PadX * 2f - 6f, ArtH - 6f), false);
        _art.sprite = art;
        _art.preserveAspect = true;
        _art.enabled = art != null;

        _nameBar = AddImage("NameBar", UiSprites.FillRect(6),
                            Place(_visual, PadX, NameTop, Width - PadX * 2f, NameH), false);

        _nameText = AddText("Name", Place(_visual, PadX + 6f, NameTop, Width - PadX * 2f - 12f, NameH),
                            19, FontStyle.Bold, TextAnchor.MiddleCenter);

        _descBg = AddImage("DescBg", UiSprites.FillRect(8),
                           Place(_visual, PadX, DescTop, Width - PadX * 2f, DescH), false);

        _descText = AddText("Desc", Place(_visual, PadX + 8f, DescTop + 7f, Width - PadX * 2f - 16f, DescH - 14f),
                            15, FontStyle.Normal, TextAnchor.UpperCenter);
        _descText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _descText.verticalOverflow = VerticalWrapMode.Truncate;

        // 描边先建、费用圆后建 —— sibling 越靠后越在上层，
        // 费用圆要压在边框之上，否则圆角会把圆心切掉一块。
        _frame = AddImage("Frame", UiSprites.OutlineRect(14, 3), Stretch(_visual), false);

        // 费用圆骑在左上角上（一半在卡外），像一枚角标 —— 也避免挤占卡名条的宽度
        _cost = AddImage("Cost", UiSprites.FillCircle((int)CostSize), TopLeft(_visual, 0f, 0f), false);
        _cost.rectTransform.sizeDelta = new Vector2(CostSize, CostSize);

        _costText = AddText("CostText", TopLeft(_visual, 0f, 0f), (int)(CostSize * 0.5f),
                            FontStyle.Bold, TextAnchor.MiddleCenter);
        _costText.rectTransform.sizeDelta = new Vector2(CostSize, CostSize);

        // 类型角标（S30）：骑在卡名条右上角，和左上角的费用圆对称。
        // 【为什么卡框已经有颜色了还要加字】颜色只说"这是哪一类"，而它有两个硬伤：
        //   ① 色觉障碍分不出红/紫；② 截图缩到一半，3 px 的描边色差就没了。
        // 文字标签是那条"任何情况下都读得出来"的兜底。
        _typeBg = AddImage("TypeBg", UiSprites.FillRect(6),
                           Place(_visual, Width - PadX - 48f, NameTop + 6f, 46f, 20f), false);
        _typeText = AddText("TypeText", Place(_visual, Width - PadX - 48f, NameTop + 6f, 46f, 20f),
                            12, FontStyle.Bold, TextAnchor.MiddleCenter);
        _typeText.raycastTarget = false;

        ApplyContent();
        ApplyVisual();
    }

    private void ApplyContent()
    {
        if (_nameText != null) _nameText.text = Spec != null ? Spec.DisplayName : "???";
        if (_costText != null) _costText.text = Card != null && Spec != null ? Card.EffectiveCost(Spec).ToString() : "-";
        if (_descText != null)
        {
            _descText.text = Spec != null
                ? HighlightNumbers(CardText.Detailed(Spec, _previewState, _previewSource, _previewTarget))
                : "";
        }

        if (_typeBg != null && _typeText != null && Spec != null)
        {
            Color accent = CardPalette.Accent(Spec);
            _typeBg.color = new Color(accent.r, accent.g, accent.b, 0.92f);
            _typeText.text = CardText.TypeName(Spec.Type);
            _typeText.color = Color.white;
        }
    }

    private void Update()
    {
        if (_rt == null) return;

        float k = 1f - Mathf.Exp(-Smooth * Time.deltaTime);

        // 卡位：只有手牌收放（打出一张，剩下的滑过去）会动它
        _rt.anchoredPosition = Vector2.Lerp(_rt.anchoredPosition, _slotPos, k);

        // 卡面：抬起 / 倾斜 / 缩放。命中区不在这条链上，所以指针不会被"甩出去"。
        if (_visual != null)
        {
            _visual.anchoredPosition = Vector2.Lerp(_visual.anchoredPosition, new Vector2(0f, _lift), k);
            _visual.localScale = Vector3.Lerp(_visual.localScale,
                                              new Vector3(_targetScale, _targetScale, 1f), k);

            Vector3 euler = _visual.localEulerAngles;
            _visual.localEulerAngles = new Vector3(euler.x, euler.y, Mathf.LerpAngle(euler.z, _targetRot, k));
        }

        if (_dirty)
        {
            _dirty = false;
            ApplyVisual();
        }
    }

    private void ApplyVisual()
    {
        if (_bg == null) return;

        Color accent = CardPalette.Accent(Spec);
        float dim = Playable ? 1f : 0.38f;

        Color surface = new Color(0.115f, 0.110f, 0.138f);
        Color band = new Color(0.178f, 0.170f, 0.208f);
        Color highlight = new Color(1f, 0.90f, 0.56f);
        bool lit = Playable && (Selected || Hovered);   // 不可打出的牌保持灰暗，悬停也不点亮

        _bg.color = Dim(surface, dim);
        _frame.color = Dim(lit ? highlight : accent, lit ? 1f : dim);
        _artBg.color = Dim(new Color(0.058f, 0.056f, 0.075f), dim);
        _nameBar.color = Dim(band, dim);
        _descBg.color = Dim(band, dim);
        _cost.color = Dim(Selected ? highlight : accent, Selected ? 1f : dim);

        _nameText.color = Dim(lit ? highlight : new Color(0.97f, 0.95f, 0.88f), dim);
        _costText.color = Dim(Selected ? new Color(0.13f, 0.11f, 0.10f) : Color.white, dim);
        _descText.color = Dim(new Color(0.87f, 0.87f, 0.90f), dim);

        if (_art != null) _art.color = new Color(1f, 1f, 1f, Playable ? 1f : 0.45f);
    }

    /// <summary>把描述里的数字染成暖色 —— 卡面上最先被眼睛抓到的应该是数值。</summary>
    private static string HighlightNumbers(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return Digits.Replace(text, "<color=#FFD98A><b>$0</b></color>");
    }

    // ———————————————————————————————————————————— 布局辅助

    private static RectTransform Stretch(Transform parent)
    {
        RectTransform rt = NewChildRect(parent, "s");
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    /// <summary>锚在左上角，按"距左边 x / 距顶边 top"摆放。</summary>
    private static RectTransform Place(Transform parent, float x, float top, float w, float h)
    {
        RectTransform rt = TopLeft(parent, x, -top);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    private static RectTransform TopLeft(Transform parent, float x, float y)
    {
        RectTransform rt = NewChildRect(parent, "s");
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y);
        return rt;
    }

    private static RectTransform NewChildRect(Transform parent, string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static Image AddImage(string name, Sprite sprite, RectTransform rt, bool receivesClicks)
    {
        rt.gameObject.name = name;
        Image img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = receivesClicks;
        if (sprite != null && sprite.border != Vector4.zero) img.type = Image.Type.Sliced;
        return img;
    }

    private static Text AddText(string name, RectTransform rt, int size, FontStyle style, TextAnchor anchor)
    {
        rt.gameObject.name = name;
        Text t = rt.gameObject.AddComponent<Text>();
        t.font = UiRoot.UiFont;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.supportRichText = true;
        t.raycastTarget = false;
        return t;
    }

    private static Color Dim(Color c, float k)
    {
        return new Color(c.r * k, c.g * k, c.b * k, c.a);
    }

    // ———————————————————————————————————————————— 输入

    public void OnPointerEnter(PointerEventData eventData) { Hovered = true; _dirty = true; }

    public void OnPointerExit(PointerEventData eventData) { Hovered = false; _dirty = true; }

    /// <summary>
    /// 记下这次"按下-抬起"到底算点击还是算拖拽。
    ///
    /// uGUI 的动作顺序是 Up → Click/Drop → EndDrag，所以在 OnPointerClick 里
    /// 没法知道后面会不会来一个 EndDrag —— 只能在这一步先把 eventData.dragging 记下来。
    /// 不记的话：拖一张牌出去再松手，会因为"松手位置不在原地"而多触发一次选中。
    ///
    /// 复位点有两个，缺一不可：
    ///   按下时复位 —— 拖到空处松手走的是 Drop 分支、**不会触发 Click**，
    ///                 那个标志就会一直挂着，把下一次点击吃掉。
    ///   结束拖拽时复位 —— 正常路径。
    /// </summary>
    public void OnPointerDown(PointerEventData eventData)
    {
        _wasDragging = false;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        _wasDragging = eventData.dragging;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_wasDragging)
        {
            _wasDragging = false;
            return;
        }

        if (eventData.button == PointerEventData.InputButton.Right)
        {
            if (RightClicked != null) RightClicked(this);
            return;
        }

        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (Clicked != null) Clicked(this);
    }

    // 拖拽的阈值由 uGUI 管（EventSystem.pixelDragThreshold，默认 10 像素）：
    // 没超过阈值就只走 Click，超过了才走 BeginDrag。所以"点一下"和"拖出去"
    // 是引擎自己分开的，本类不需要自己写死区判断。

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (Card == null || !Playable) return;
        if (eventData.button != PointerEventData.InputButton.Left) return;

        _dragging = true;
        if (DragBegan != null) DragBegan(this, eventData.position);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!_dragging) return;
        if (Dragged != null) Dragged(this, eventData.position);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!_dragging) return;
        _dragging = false;
        _wasDragging = false;
        if (DragEnded != null) DragEnded(this, eventData.position);
    }
}
