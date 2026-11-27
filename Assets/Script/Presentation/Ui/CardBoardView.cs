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

using System.Collections.Generic;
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

    /// <summary>选牌模态（S58）：黑幕 + 进度 + 确认。</summary>
    private HandPickOverlayView _pickOverlay;

    /// <summary>从弃牌堆选一张的模态（S65）：把弃牌堆的牌摆出来点。</summary>
    private DiscardPickOverlayView _discardOverlay;

    /// <summary>敌人名牌（S59）：选牌期间要关掉它的射线，否则它会吃掉点手牌的点击。</summary>
    private EnemyPlateView _plates;

    /// <summary>这次选牌里玩家**盯上**的牌（还没提交）。UID 列表，最多到待办要求的张数。</summary>
    private readonly List<int> _pickedUids = new List<int>();

    /// <summary>打捞时展示的候选（弃牌堆去掉"刚打出的那张"，S65 修）。</summary>
    private readonly List<CardInstance> _discardCandidates = new List<CardInstance>();

    /// <summary>最近一次"操作被拒"的提示（S57）。显示 2.2 秒后自己消失。</summary>
    private string _rejectLine;
    private float _rejectLeft;
    private int _lastRejectSeq;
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

    /// <summary>由宿主接线（S59）：选牌模态期间要临时关掉名牌的射线。</summary>
    public void SetPlates(EnemyPlateView plates) { _plates = plates; }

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

        // 选牌模态（S58）。建在最后 = 面板在最上层；它内部把黑幕插到第 0 层，
        // 于是手牌盖在黑幕之上（可见可点），而确认按钮盖在手牌之上（点得到）。
        _pickOverlay = HandPickOverlayView.Create(transform);
        _pickOverlay.Confirmed = OnConfirmPick;
        // 【S60】不再接 Rejected：按钮不合法时直接不可点（interactable=false），
        // 没有"点了被拒"这条路径 —— 也就没有需要解释的拒绝原因。

        // 弃牌堆选取（S65）。同样建在最后，并在 SetState 里每帧校正层级。
        _discardOverlay = DiscardPickOverlayView.Create(transform);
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

        // 侦测"操作被拒"：逻辑层用自增序号通知，这里负责"显示 2.2 秒"这件事。
        // 逻辑层不认识"秒"（纯 C#），时长归表现层定 —— 这条分工别反过来。
        if (manager != null && manager.RejectSeq != _lastRejectSeq)
        {
            _lastRejectSeq = manager.RejectSeq;
            ShowReject(manager.LastReject);
        }

        if (_rejectLeft > 0f) _rejectLeft -= Time.deltaTime;

        if (choice != null && choice.Active) SyncChoice(choice);
        else if (combatLive) SyncCombat(manager);
        else SyncIdle();

        SyncTargetHover();
        RefreshHandPreview();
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
        bool picking = manager.HasPendingHandPick;
        // 【S65】从弃牌堆选牌也是一个必须做完的模态，和选牌同等对待。
        bool pickingPile = manager.HasPendingDiscardPick;
        bool canAct = manager.PlayerTurnActive && !manager.IsOver && presentationIdle;

        SetEndTurnVisible(true);
        // 选牌没完成时结束回合应该是灰的 —— 逻辑层也会拒（TurnPhases），
        // 但"按钮还亮着、点了没反应"是最差的手感。
        _endTurn.interactable = canAct && !picking && !pickingPile;

        _titleText.text = "";

        // 【S52】这里原来显示"点击一张牌选中它 / 现在点一个敌人 / 再点一次这张牌，打出"。
        // 三句话都在描述一个**玩家一按就会明白**的操作，而它挂在屏幕中线偏上、16 px 灰字，
        // 恰好压在敌人名牌与战场之间 —— 信息价值接近 0，遮挡代价却是实打实的。
        // 状态本身是自明的：选中时卡会抬起、待选目标时敌人有高亮，不需要文字转述。
        //
        // 【S56 例外：选牌待办】"还要选 1 张"是**规则约束**，不是操作转述 ——
        // 玩家必须知道还差几张、以及能不能少选，否则会以为是卡住了。
        // 选牌模态接管提示：标题/进度/确认都在右侧那块面板上，中线不再重复说一遍。
        // 只有"操作被拒"仍然走中线 —— 它是瞬时的，塞进面板会覆盖掉进度。
        if (_rejectLeft > 0f) _descText.text = "<color=#F09595>⚠ " + _rejectLine + "</color>";
        else _descText.text = "";

        CombatManager m = manager;
        _hand.SetArt(_art);
        // 选牌时**整手牌都可点**：这时点的不是"出牌"，而是"交出这一张"，
        // 用 IsPlayable（能量/目标）去筛会漏掉那些打不出来的牌 —— 而它们往往正是想消耗掉的。
        if (picking)
        {
            // 已选的 uid 可能因为别的原因离开手牌（比如上一张选牌提交后的结算）——
            // 不清掉的话进度会显示成"已选 3 / 2"。
            for (int i = _pickedUids.Count - 1; i >= 0; i--)
            {
                bool stillInHand = false;
                for (int k = 0; k < state.Hand.Count; k++)
                {
                    if (state.Hand[k].Uid == _pickedUids[i]) { stillInHand = true; break; }
                }

                if (!stillInHand) _pickedUids.RemoveAt(i);
            }

            // 上限按"这次还要选几张"算，而不是规格里的 Count ——
            // 中途提交过（或者规则被夹过）时，剩余张数才是真正能再选的数量。
            if (_pickedUids.Count > manager.HandPickLeft)
                _pickedUids.RemoveRange(manager.HandPickLeft, _pickedUids.Count - manager.HandPickLeft);

            _hand.Sync(state.Hand, m.GetSpec, delegate (CardInstance c) { return true; }, _pickedUids);
            _pickOverlay.SetState(true, manager.PendingHandPick, _pickedUids.Count, manager.HandPickLeft);

            // 名牌不接射线：它可命中是为了状态 chip 悬停，但选牌时它会抢走点手牌的点击。
            if (_plates != null) _plates.SetInteractive(false);
        }
        else
        {
            if (_pickOverlay != null) _pickOverlay.SetState(false, null, 0, 0);
            if (_pickedUids.Count > 0) _pickedUids.Clear();
            if (_plates != null) _plates.SetInteractive(true);

            _hand.Sync(state.Hand, m.GetSpec,
                       delegate (CardInstance c) { return canAct && !pickingPile && IsPlayable(m, c); },
                       _selectedUid);
        }

        // ——— 从弃牌堆选一张（S65）———
        // 和选牌模态互斥（逻辑层也不允许两张待办同时挂着），所以这里直接跟在后面判。
        if (pickingPile)
        {
            if (_discardOverlay != null)
            {
                // 【S65 修】候选里**不含刚打出的这张牌** —— 逻辑层也拒（TryPickDiscardCard），
                // 但界面上还摆着它就是"看得见点不动"，比不摆更糟。
                _discardCandidates.Clear();
                int exclude = manager.DiscardPickExcludeUid;
                for (int i = 0; i < state.DiscardPile.Count; i++)
                {
                    if (state.DiscardPile[i].Uid == exclude) continue;
                    _discardCandidates.Add(state.DiscardPile[i]);
                }

                _discardOverlay.SetState(true, _discardCandidates, _artOf, _art,
                                         _flow != null ? _flow.Library : null, OnPickDiscardCard);
            }
        }
        else if (_discardOverlay != null)
        {
            _discardOverlay.SetState(false, null, null, null, null, null);
        }
    }

    /// <summary>按了「弃牌堆」里的一张：把 uid 交给待办（它会放到抽牌堆顶）。</summary>
    private void OnPickDiscardCard(int uid)
    {
        CombatManager manager = _flow != null && _flow.Combat != null ? _flow.Combat.Manager : null;
        if (manager == null || !manager.HasPendingDiscardPick) return;

        _flow.Combat.Actions.RequestPickDiscardCard(uid, "ui");
    }

    private void SyncChoice(CardChoiceContext choice)
    {
        SetEndTurnVisible(false);
        if (_discardOverlay != null) _discardOverlay.SetState(false, null, null, null, null, null);

        // 【S94：事件仍然是卡面，只是"标题 + 描述"让位给 EventBannerView】
        // S93 曾把事件选项做成文字行 —— 那是错的：文字行在 1080 高度里挤成一坨，
        // 还把这游戏最拿手的卡面赶出了事件。现在只把横幅让出去，卡片一张不少。
        // 判据与那块牌子同源：有 EventDefId 才是事件节点推上来的模态。
        bool eventChoice = !string.IsNullOrEmpty(choice.EventDefId);
        string error = string.IsNullOrEmpty(choice.LastError)
            ? null
            : "<color=#F09595>⚠ " + choice.LastError + "</color>";

        if (eventChoice)
        {
            // 标题与描述由 EventBannerView 那块牌子负责（它压在屏幕上沿）。
            // **但出错原因不能一起让出去** —— 那是"节点配错了 / 付不起"唯一的可见出口，
            // 所以它仍然留在这条横幅上，位置比牌子靠下，两块不打架。
            _titleText.text = "";
            _descText.text = error ?? "";
        }
        else
        {
            _titleText.text = string.IsNullOrEmpty(choice.Title) ? "" : choice.Title;
            // 只显示两种：**出错的红色原因**，以及选项本身自带的说明（如"选择一张牌加入牌组"）。
            // 兜底那句"打出一张牌 = 做出选择"删了（S52）：选项就在手上，这句话不提供任何信息。
            _descText.text = error ?? (choice.Description ?? "");
        }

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
        if (_discardOverlay != null) _discardOverlay.SetState(false, null, null, null, null, null);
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

    /// <summary>按了「确认」：把标记的牌逐张交给待办。</summary>
    ///
    /// 【为什么逐张入队而不是一次提交一批】意图结构只有一个 CardUid，
    /// 扩成数组要动 PlayerActionIntent 与所有构造点。而逐张入队的行为等价 ——
    /// 玩家阶段的 while 一帧最多消费 8 个意图，N ≤ 2 会在一帧内处理完，
    /// 每张都单独校验（在手牌、待办还在），失败会走 NoteReject 显示原因。
    private void OnConfirmPick()
    {
        CombatManager manager = _flow != null && _flow.Combat != null ? _flow.Combat.Manager : null;
        if (manager == null || !manager.HasPendingHandPick) return;

        // 先复制一份再清空：清空后本帧内 _pickedUids 不该再被读到旧值
        int[] uids = _pickedUids.ToArray();
        _pickedUids.Clear();

        int left = manager.HandPickLeft;

        // 【S60 修：少选也要一次按完】AtMost 下选了 1 张就按确认时，待办只消耗掉 1 张、
        // 还剩 1 张的额度 —— 面板会重新弹出来显示 0/1，玩家得再按一次确认才能退出。
        // 观感上就是"按了确认没结束"，很容易以为是卡住。这里在提交后补一条"结束"意图：
        // 队列按顺序消费，选牌先执行、结束随后，一帧内收尾。
        // Exactly 不会走到这里（按钮只在 picked == need 时可点，uids.Length == left）。
        for (int i = 0; i < uids.Length; i++)
            _flow.Combat.Actions.RequestPickHandCard(uids[i], "ui");

        if (uids.Length < left)
            _flow.Combat.Actions.RequestFinishHandPick("ui");
    }

    /// <summary>显示一条"为什么不能这样做"的提示。</summary>
    private void ShowReject(string reason)
    {
        if (string.IsNullOrEmpty(reason)) return;

        _rejectLine = reason;
        _rejectLeft = 2.2f;
    }

    private void OnCardClicked(CardView view)
    {
        if (view == null || view.Card == null) return;

        // 不可点的牌原来直接 return —— 玩家只看到"点了没反应"。
        // 现在把**规则原因**说出来（能量不足 / 不是你的回合 / 还有选牌没完成…）。
        if (!view.Playable)
        {
            CombatManager whyManager = _flow != null && _flow.Combat != null ? _flow.Combat.Manager : null;
            if (whyManager != null)
            {
                string reason;
                if (!whyManager.CanPlay(view.Card, out reason) || !string.IsNullOrEmpty(reason))
                    ShowReject(reason ?? "现在不能打出这张牌");
            }
            return;
        }

        // ——— 选牌模态优先：这时点牌只是"标记/取消标记"，不提交 ———
        // 【S58 改）原来是"点两下立刻消耗"，没有回头路也没有仪式感。
        // 现在是"点选 → 攒够 → 按确认"，误触还能再点一次取消。
        CombatManager pickingManager = _flow != null && _flow.Combat != null ? _flow.Combat.Manager : null;
        if (pickingManager != null && pickingManager.HasPendingHandPick)
        {
            int uid = view.Card.Uid;
            int index = _pickedUids.IndexOf(uid);

            if (index >= 0)
            {
                _pickedUids.RemoveAt(index);              // 再点一次 = 取消标记
            }
            else if (_pickedUids.Count < pickingManager.HandPickLeft)
            {
                _pickedUids.Add(uid);
            }
            else
            {
                ShowReject("最多只能选 " + pickingManager.HandPickLeft + " 张");
            }

            return;
        }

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

        // 选牌中：点空白 = 清掉所有标记（**不提交**）。
        // 提交只能走右侧面板的「确认」—— 这样"点空白"永远是安全动作，
        // 玩家可以在紧张的时候随手点一下而不会误消耗。
        CombatManager blankManager = _flow != null && _flow.Combat != null ? _flow.Combat.Manager : null;
        if (blankManager != null && blankManager.HasPendingHandPick)
        {
            _pickedUids.Clear();
            ClearSelection();
            return;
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
    /// 刷新整手牌的伤害数字（S114）。
    ///
    /// 【为什么是"整手牌"而不是只刷选中的那张】虚弱/力量是**玩家身上**的修正，
    /// 它同时改所有攻击牌的数字。只刷选中的那张，会出现"两张一样的打击，一张写 6 一张写 5"——
    /// 玩家会以为卡坏了。而目标易伤只影响"正指向的那张"，其余仍按自身修正显示。
    ///
    /// 【为什么每帧调也不心疼】CardView.SetPreview 先比引用，没变就直接返回，
    /// 不重建文本；真正改文本只在状态或目标变的那一刻发生。
    /// </summary>
    private void RefreshHandPreview()
    {
        CombatState st = _flow != null && _flow.Combat != null && _flow.Combat.Manager != null
            ? _flow.Combat.Manager.State : null;
        if (st == null || _hand == null) return;

        // 悬停目标只在"需要指向单个敌人"时有意义；AOE / 自身牌不吃目标易伤。
        CombatantState hovered = null;
        if (_hoveredEnemy != null && !string.IsNullOrEmpty(_hoveredEnemy.CombatantId))
        {
            for (int i = 0; i < st.Enemies.Count; i++)
            {
                if (st.Enemies[i].Id == _hoveredEnemy.CombatantId) { hovered = st.Enemies[i]; break; }
            }
        }

        for (int i = 0; i < _hand.Count; i++)
        {
            CardView v = _hand.ViewAt(i);
            if (v == null || v.Spec == null) continue;

            bool aiming = v == _dragCard || (v.Card != null && v.Card.Uid == _selectedUid);
            bool single = v.Spec.Target == TargetKind.EnemySingle;

            v.SetPreview(st, st.Player, aiming && single ? hovered : null);
        }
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

    /// <summary>
    /// 由敌人名牌（uGUI）调用：正在等目标时，直接选中这只敌人。
    ///
    /// 【为什么需要这条路】名牌从 S51 起可命中（否则状态 chip 没法悬停出说明），
    /// 而它盖在 3D 拾取之上 —— 不转发的话，玩家点"敌人头顶那块牌子"会**什么都不发生**，
    /// 变成一个看得见点不动的死区。这里把它接回同一条出牌通道，行为与点立绘一致。
    /// 不在等目标时返回 false，调用方当作"点空白"处理即可。
    /// </summary>
    public bool TryPickTargetFromUi(string combatantId)
    {
        if (!_awaitingTarget || string.IsNullOrEmpty(combatantId)) return false;

        PlaySelected(combatantId);
        return true;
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
