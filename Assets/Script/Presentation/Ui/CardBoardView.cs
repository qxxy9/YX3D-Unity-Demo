// L4 表现层 · 卡牌看板（手牌 + 两段式选择）
//
// 【本作的核心差异在这一层露脸】
// 战斗手牌和「事件类」选项卡走的是**同一个** CardHandView。因为"事件选项也是牌"
// 本来就意味着它们该长得一样、也一样的操作方式。
//
// 【两段式选择的规则（点击）】
//   第一次点一张牌   → 选中（抬起 + 高亮 + 其余让位）
//   需要目标的牌     → 鼠标移到目标身上点它 → 打出
//   不需要目标的牌   → 再点这张牌本身 → 打出
//   点空白 / 右键    → 取消选中
// 统一两段式（而不是"无目标牌一点就出"）的理由：给玩家一个反悔的机会，
// 也让两种牌的心智模型一致 —— 不会出现"有些牌点一下就飞了"的意外。
//
// 【拖拽出牌（2026-10-13 用户定稿：两种方式并存）】
//   按住一张牌往外拖 → 卡面跟手（不插值）、排到最上层、放大一点
//   需要目标的牌     → 松手落在敌人身上 = 打出；落在别处 = 收回手牌
//   不需要目标的牌   → 松手在"手牌顶沿之上"= 打出；松回手牌区 = 取消
// "落空就收回"是刻意的：不替玩家猜目标，也不因为手抖就打出去。
// 两种方式最后都汇到 PlayCard 一个出口，状态不各算一套。
//
// 【选中状态是纯表现层的】
// 它没有逻辑后果（牌还没打出去），所以不属于 L1/L3，也就没资格进 CombatState。
// 一旦打出，走的仍然是 PlayerActionQueue / CardChoiceQueue 这条意图通道。

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class CardBoardView : MonoBehaviour
{
    private GameFlow _flow;
    private CardHandView _hand;
    private RectTransform _blocker;
    private PointerCatcher _catcher;
    private Button _endTurn;
    private RectTransform _endTurnRt;
    private Text _titleText;
    private Text _descText;
    private Sprite _art;
    private System.Func<string, Sprite> _artOf;

    private int _selectedUid;
    private bool _awaitingTarget;
    private EnemyView _hoveredEnemy;

    private CardView _dragCard;      // 正在被拖的那张（null = 没在拖）
    private Vector2 _dragPointer;
    private float _cardScale = 1f;

    public static CardBoardView Create(Transform parent)
    {
        GameObject go = new GameObject("CardBoard", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        CardBoardView view = go.AddComponent<CardBoardView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow) { _flow = flow; }

    /// <summary>缺图时用的默认图（透传给手牌容器）。</summary>
    public void SetArt(Sprite art) { _art = art; }

    /// <summary>
    /// 「每卡独立插画」的入口：按卡 id 取图（透传给手牌容器）。
    /// 组合根（GameFlowHost）在这里塞一个 CardArtLibrary.Resolve —— 看板本身不认识图从哪来。
    /// </summary>
    public void SetArtResolver(System.Func<string, Sprite> artOf)
    {
        _artOf = artOf;
        if (_hand != null) _hand.SetArtResolver(artOf);
    }

    /// <summary>手牌整体缩放（卡面与间距同步）。透传给手牌容器。</summary>
    public void SetCardScale(float scale)
    {
        _cardScale = scale;
        if (_hand != null) _hand.SetScale(scale);
    }

    /// <summary>相邻两牌的中心距（未缩放）。调大 = 重叠更少。</summary>
    public void SetCardSpacing(float spacing)
    {
        if (_hand != null) _hand.SetSpacing(spacing);
    }

    /// <summary>此刻是否在等玩家指一个目标（敌人视觉据此亮起来）。</summary>
    public bool AwaitingTarget { get { return _awaitingTarget; } }

    /// <summary>
    /// 是否正在拖一张牌。宿主用它临时禁掉"按住左键转视角" ——
    /// 不然"按住左键拖牌"会顺手把镜头一起甩走。
    /// </summary>
    public bool DraggingCard { get { return _dragCard != null; } }

    // ————————————————————————————————————————————————

    private void Build()
    {
        UiRoot.Ensure();

        RectTransform root = (RectTransform)transform;
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.pivot = new Vector2(0.5f, 0.5f);
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;

        // 挡板铺在最底层：手牌要能盖在它上面、优先接到点击
        GameObject blockerGo = new GameObject("Blocker", typeof(RectTransform));
        blockerGo.transform.SetParent(root, false);
        _blocker = (RectTransform)blockerGo.transform;
        _blocker.anchorMin = Vector2.zero;
        _blocker.anchorMax = Vector2.one;
        _blocker.offsetMin = Vector2.zero;
        _blocker.offsetMax = Vector2.zero;

        Image blockerImg = blockerGo.AddComponent<Image>();
        blockerImg.sprite = UiSprites.Solid();
        blockerImg.color = new Color(0f, 0f, 0f, 0.004f);   // 见 UiRoot 里对 alpha 的说明
        blockerImg.raycastTarget = true;

        PointerCatcher catcher = blockerGo.AddComponent<PointerCatcher>();
        catcher.Clicked = OnBlockerClicked;
        _catcher = catcher;

        _hand = CardHandView.Create(root);
        _hand.CardClicked = OnCardClicked;
        _hand.CardRightClicked = OnCardRightClicked;
        _hand.CardDragBegan = OnCardDragBegan;
        _hand.CardDragged = OnCardDragged;
        _hand.CardDragEnded = OnCardDragEnded;

        BuildEndTurnButton(root);
        BuildBanner(root);
    }

    private void BuildEndTurnButton(RectTransform root)
    {
        _endTurnRt = NewRect("EndTurn", root);
        Anchor(_endTurnRt, 1f, 0f, new Vector2(-70f, 74f), new Vector2(230f, 68f));

        Image bg = _endTurnRt.gameObject.AddComponent<Image>();
        bg.sprite = UiSprites.FillRect(14);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.26f, 0.44f, 0.64f);

        _endTurn = _endTurnRt.gameObject.AddComponent<Button>();
        _endTurn.targetGraphic = bg;
        _endTurn.onClick.AddListener(OnEndTurnClicked);

        Text label = NewText("Label", _endTurnRt, 22, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        Stretch(label.rectTransform);
        label.text = "结束回合";
    }

    private void BuildBanner(RectTransform root)
    {
        _titleText = NewText("Title", root, 34, FontStyle.Bold, TextAnchor.MiddleCenter,
                             new Color(0.96f, 0.93f, 0.80f));
        Anchor(_titleText.rectTransform, 0.5f, 1f, new Vector2(0f, -132f), new Vector2(960f, 52f));

        _descText = NewText("Desc", root, 19, FontStyle.Normal, TextAnchor.UpperCenter,
                            new Color(0.76f, 0.75f, 0.70f));
        Anchor(_descText.rectTransform, 0.5f, 1f, new Vector2(0f, -192f), new Vector2(960f, 84f));
        _descText.horizontalOverflow = HorizontalWrapMode.Wrap;
    }

    // ————————————————————————————————————————————————

    private void Update()
    {
        if (_flow == null) return;

        CardChoiceContext choice = _flow.Choice;
        CombatManager manager = _flow.Combat.Manager;
        bool combatLive = _flow.Combat.Active && manager != null && manager.State != null;

        if (choice != null && choice.Active) SyncChoice(choice);
        else if (combatLive) SyncCombat(manager);
        else SyncIdle();

        SyncTargetHover();
    }

    private void SyncCombat(CombatManager manager)
    {
        CombatState state = manager.State;

        // 【★ 2026-11-04：可点性只有这一处真源】
        // 之前我在 Update 开头另写了一个 SyncEndTurnInteractable（按 PhaseLabel 判），
        // 而这里每帧又无条件写 `_endTurn.interactable = canAct` —— **后者覆盖前者**，
        // 于是按钮永远可点，锁形同虚设。
        //
        // 一个属性有两处写，等于没有真源；调试时你会一直盯着没生效的那处。
        // 现在只在这里写，并把"表现还在播"也算进不可点。
        bool presentationIdle = manager.PresentationBusy == null || !manager.PresentationBusy();
        bool canAct = manager.PlayerTurnActive && !manager.IsOver && presentationIdle;

        SetEndTurnVisible(true);
        _endTurn.interactable = canAct;

        _titleText.text = "";
        _descText.text = Hint(canAct, state);

        CombatManager m = manager;
        _hand.SetArt(_art);
        _hand.Sync(state.Hand, m.GetSpec,
                   delegate (CardInstance c) { return canAct && IsPlayable(m, c); },
                   _selectedUid);
    }

    private void SyncChoice(CardChoiceContext choice)
    {
        SetEndTurnVisible(false);

        _titleText.text = string.IsNullOrEmpty(choice.Title) ? "" : choice.Title;
        _descText.text = !string.IsNullOrEmpty(choice.LastError)
            ? "<color=#F09595>⚠ " + choice.LastError + "</color>"
            : (string.IsNullOrEmpty(choice.Description) ? "打出一张牌 = 做出选择" : choice.Description);

        _hand.SetArt(_art);

        // 手牌容器只认识"一串牌"（它还同时显示战斗手牌），所以这里把选项投影成牌再交给它。
        // 去向留在 CardChoiceContext 里，UI 需要时按 uid 查（见 AcceptVerb / WantsTargetFor）。
        _hand.Sync(choice.OptionCards, SpecOf, null, _selectedUid);
    }

    private void SyncIdle()
    {
        SetEndTurnVisible(false);
        _titleText.text = "";
        _descText.text = "";
        _hand.Sync(null, null, null, 0);
    }

    private string Hint(bool canAct, CombatState state)
    {
        if (!canAct)
        {
            return _flow.Combat.Manager != null ? _flow.Combat.Manager.PhaseLabel : "";
        }

        if (_selectedUid == 0) return "点击一张牌选中它";
        if (_awaitingTarget) return "现在点一个敌人";
        return "再点一次这张牌，" + AcceptVerb;
    }

    /// <summary>
    /// 这次选择的"确定"用哪个动词。由**去向**决定，于是三种去向各有一句准确的话：
    /// 收进牌组 / 拿进手牌 / 做出选择。
    ///
    /// 替代了原先那个 InRewardChoice —— 那个只会回答"是不是奖励"，
    /// 而现在同一套选择机制有三种后果，是/否不够用了。
    /// </summary>
    private string AcceptVerb
    {
        get
        {
            if (!InChoiceMode) return "打出";

            switch (_flow.Choice.MainDestination)
            {
                case CardOptionDestination.AddToDeck: return "把它收进牌组";
                case CardOptionDestination.AddToHand: return "把它拿进手牌";
                default: return "做出选择";
            }
        }
    }

    /// <summary>
    /// 此刻是不是"卡牌化选择"模态（选项是牌，但打出它是"做出选择"，不是"对谁使用"）。
    /// </summary>
    private bool InChoiceMode
    {
        get { return _flow != null && _flow.Choice != null && _flow.Choice.Active; }
    }

    /// <summary>
    /// 选中/拖起这张牌之后，要不要问玩家"打谁"。
    ///
    /// 【选择模态里一律不问 —— 否则会卡死】奖励 / 问号 / 局内发现的候选里都有**战斗牌**，
    /// 若按牌自己的 Target 判断，攻击牌会进入"请点一个敌人"，而此刻可能根本没有敌人
    /// （战斗奖励是在战斗结束之后发的）—— 玩家会被困在一个永远点不中的目标选择里，
    /// 连「略过」都选不了。语义上也对：选择是"收下/采纳这张牌"，不是"对它挑一个目标"。
    ///
    /// 这原先只对"奖励"生效，是因为当时只有一个消费者。现在三个消费者共用这条规则，
    /// 所以判据从"是不是奖励"换成了"是不是在选择" —— 更宽，也更准确。
    /// （将来真要做"选一张牌立刻对某目标打出"，那才需要按去向再细分。）
    /// </summary>
    private bool WantsTargetFor(CardSpec spec)
    {
        if (InChoiceMode) return false;
        return NeedsTarget(spec);
    }

    // ————————————————————————————————————————————————

    private void OnCardClicked(CardView view)
    {
        if (view == null || view.Card == null) return;
        if (!view.Playable) return;

        if (_selectedUid == view.Card.Uid)
        {
            // 同一张牌再点一次 = 确认。但"需要目标"的牌不能这样确认 ——
            // 它必须真的指到一个敌人，否则就是替玩家猜了一个目标。
            // 所以这时把它当成"取消"：也给玩家一条退路（比如指针懒得挪回空白处）。
            if (_awaitingTarget)
            {
                ClearSelection();
                return;
            }

            PlaySelected(null);
            return;
        }

        _selectedUid = view.Card.Uid;
        _awaitingTarget = WantsTargetFor(view.Spec);
    }

    private void OnCardRightClicked(CardView view) { ClearSelection(); }

    // ———————————————————————————————————————————— 拖拽出牌
    //
    // 和点击两段式并存，两条路最后都汇到 PlayCard。
    // 拖拽期间的状态：
    //   _dragCard 非空  → 卡面跟手、指针位置由拖拽事件提供、宿主禁掉"按住左键转视角"
    //   _awaitingTarget → 需要目标的牌被拖起来时置 true，敌人因此亮起"可选"的金色

    private void OnCardDragBegan(CardView view, Vector2 screenPosition)
    {
        if (view == null || view.Card == null) return;
        if (_dragCard != null) return;                       // 只允许一张在手

        _dragCard = view;
        _dragPointer = screenPosition;
        _hand.BeginCardDrag(view, screenPosition);

        // 拖拽本身就是"选择"：清掉点击选中态，免得两套状态互相解释
        _selectedUid = 0;
        _awaitingTarget = WantsTargetFor(view.Spec);
    }

    private void OnCardDragged(CardView view, Vector2 screenPosition)
    {
        if (_dragCard == null) return;
        _dragPointer = screenPosition;
        _hand.DragCard(screenPosition);
    }

    private void OnCardDragEnded(CardView view, Vector2 screenPosition)
    {
        if (_dragCard == null) return;

        CardView card = _dragCard;
        _dragCard = null;
        _hand.EndCardDrag();
        _awaitingTarget = false;
        SyncTargetHover();                                   // 立刻撤掉敌人的高亮

        if (_flow == null || card.Card == null || !card.Playable) return;

        if (WantsTargetFor(card.Spec))
        {
            // 需要目标的牌：松手必须落在敌人身上，否则回收（不替玩家猜目标）
            EnemyView target = EnemyView.Pick(UiRoot.ActiveCamera(), screenPosition);
            if (target == null || string.IsNullOrEmpty(target.CombatantId))
            {
                Debug.Log("[CardBoard] 拖拽落空，手牌收回");
                return;
            }

            Debug.Log("[CardBoard] 拖拽打出 → 目标 " + target.CombatantId);
            PlayCard(card.Card.Uid, target.CombatantId);
            return;
        }

        // 不需要目标的牌：松手在"手牌区之上"才算打出，松回手牌区就是取消
        if (ReleasedAboveHand(screenPosition))
        {
            PlayCard(card.Card.Uid, null);
            return;
        }

        Debug.Log("[CardBoard] 拖拽落回手牌区，取消打出");
    }

    /// <summary>松手位置是否在手牌顶沿之上（也就是"甩出去"了）。</summary>
    private bool ReleasedAboveHand(Vector2 screenPosition)
    {
        RectTransform hand = _hand != null ? _hand.transform as RectTransform : null;
        if (hand == null) return false;

        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(hand, screenPosition, UiRoot.UiCamera, out local))
            return false;

        // 手牌顶沿 = 边距 + 弧形抬升 + 卡高。**必须带上 ArcDrop**：
        // S23 起手牌的基准是最外侧那张的底边，中心比它高 ArcDrop，
        // 漏掉这一项会让"松手位置在正中那张的顶沿上方"被误判成"还在手牌里"。
        return local.y > (CardHandView.BottomMargin + CardHandView.ArcDrop + CardHandView.CardH) * _cardScale;
    }

    /// <summary>
    /// 挡板收到点击。它有两种含义，看此刻在不在挑目标：
    ///   在挑目标 → 这一下是"打这个敌人"；点空了则等于取消
    ///   不在挑   → 取消选中
    /// </summary>
    private void OnBlockerClicked(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Right)
        {
            ClearSelection();
            return;
        }

        if (eventData.button != PointerEventData.InputButton.Left) return;

        if (_awaitingTarget)
        {
            EnemyView target = EnemyView.Pick(UiRoot.ActiveCamera(), eventData.position);
            if (target != null && !string.IsNullOrEmpty(target.CombatantId))
            {
                Debug.Log("[CardBoard] 选定目标 → " + target.CombatantId);
                PlaySelected(target.CombatantId);
                return;
            }
        }

        ClearSelection();
    }

    /// <summary>
    /// 挑目标时"指着谁"。uGUI 的 pointer 事件到不了 3D 物体
    /// （铺满屏的挡板在 EventSystem 排序里永远排在物理射线前面，详见 UiRoot 的说明），
    /// 所以这里自己打射线 —— 顺带把"指着谁就亮谁"也一起做了。
    /// </summary>
    private void SyncTargetHover()
    {
        EnemyView hit = null;

        if (_awaitingTarget)
        {
            Vector2 position;
            if (TryGetPointer(out position))
                hit = EnemyView.Pick(UiRoot.ActiveCamera(), position);
        }

        if (ReferenceEquals(hit, _hoveredEnemy)) return;

        // 注意用的是 Unity 的 != ：敌人被销毁后它是"假 null"，不会在这里炸
        if (_hoveredEnemy != null) _hoveredEnemy.SetHovered(false);
        _hoveredEnemy = hit;
        if (_hoveredEnemy != null) _hoveredEnemy.SetHovered(true);
    }

    /// <summary>
    /// 指针位置从哪来。
    ///
    /// 拖拽期间指针被卡牌"捕获"，全屏挡板收不到移动事件（HasPointer 会是 false），
    /// 所以那时必须用拖拽事件带出来的位置；其余时刻由挡板提供。
    /// </summary>
    private bool TryGetPointer(out Vector2 position)
    {
        if (_dragCard != null)
        {
            position = _dragPointer;
            return true;
        }

        if (_catcher != null && _catcher.HasPointer)
        {
            position = _catcher.Position;
            return true;
        }

        position = Vector2.zero;
        return false;
    }

    private void OnEndTurnClicked()
    {
        ClearSelection();
        if (_flow != null && _flow.Combat != null) _flow.Combat.Actions.RequestEndTurn("ui");
    }

    private void PlaySelected(string targetId)
    {
        int uid = _selectedUid;
        ClearSelection();
        PlayCard(uid, targetId);
    }

    /// <summary>
    /// 出牌的唯一出口 —— 点击两段式与拖拽都汇到这里。
    /// 走的仍然是意图通道（PlayerActionQueue / CardChoiceQueue），表现层只发请求。
    /// </summary>
    private void PlayCard(int uid, string targetId)
    {
        if (uid == 0 || _flow == null) return;

        if (_flow.Choice != null && _flow.Choice.Active)
        {
            _flow.Choices.Request(uid, "ui");
            return;
        }

        _flow.Combat.Actions.RequestPlayCard(uid, targetId, "ui");
    }

    /// <summary>
    /// 从外面取消"正在选中一张牌 / 正在挑目标"。
    /// 宿主在打开查看面板时调它 —— 不调的话：面板盖住了手牌，但"待选目标"状态还在，
    /// 敌人会一直亮着金色（面板挡住了 pointer 移动，SyncTargetHover 会停在上一次的结果上）。
    /// </summary>
    public void CancelSelection()
    {
        ClearSelection();
    }

    private void ClearSelection()
    {
        _selectedUid = 0;
        _awaitingTarget = false;
    }

    private static bool NeedsTarget(CardSpec spec)
    {
        if (spec == null) return false;
        return spec.Target == TargetKind.EnemySingle || spec.Target == TargetKind.EnemyAll;
    }

    private static bool IsPlayable(CombatManager manager, CardInstance card)
    {
        string reason;
        return manager.CanPlay(card, out reason);
    }

    private CardSpec SpecOf(CardInstance card)
    {
        if (card == null || _flow == null || _flow.Library == null) return null;

        CardSpec spec;
        return _flow.Library.TryGet(card.DefId, out spec) ? spec : null;
    }

    private void SetEndTurnVisible(bool visible)
    {
        if (_endTurnRt == null) return;
        if (_endTurnRt.gameObject.activeSelf != visible) _endTurnRt.gameObject.SetActive(visible);
    }

    // ———————————————————————————————————————————— 布局辅助

    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Anchor(RectTransform rt, float ax, float ay, Vector2 offset, Vector2 size)
    {
        rt.anchorMin = new Vector2(ax, ay);
        rt.anchorMax = new Vector2(ax, ay);
        rt.pivot = new Vector2(ax, ay);
        rt.anchoredPosition = offset;
        rt.sizeDelta = size;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Text NewText(string name, Transform parent, int size, FontStyle style,
                                TextAnchor anchor, Color color)
    {
        RectTransform rt = NewRect(name, parent);
        Text t = rt.gameObject.AddComponent<Text>();
        t.font = UiRoot.UiFont;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = color;
        t.supportRichText = true;
        t.raycastTarget = false;
        return t;
    }
}
