// L4 表现层 · 玩家状态条（左下角，S27）
//
// 三样东西：血量（条 + 数字）、护甲（徽章）、能量（球）。
//
// 【为什么血量读 Presenter 而不是 CombatState】
// 与 StatusPanelView 同一条理由（S3 的坑）：战斗结束那一帧 Manager 已经置空，
// 但事件流水还剩几条没播完。Presenter 自己按事件累加血量，能把最后一击播完再放手。
// 如果这里读 `state.Player.Hp`，最后一击会**跳过动画直接见底**，看起来像"突然死了"。
//
// 【护甲与能量为什么读 CombatState】
// 这两样没有"逐条播报"的需求，而 Presenter 不持有它们 —— 硬从事件里反推等于再实现一遍结算。
//
// 【为什么不在探索态显示】
// 血量在探索态是**跨战斗的**（Run.PlayerHp），与战斗内"这场遭遇的上限"不是一个口径。
// 这轮只做战斗内，探索态整块隐藏 —— 宁可少显示，不要显示一个会误导的数字。
//
// 【★ 一个必须避开的坑】状态条不能把**自己所在的 GameObject** 关掉。
// 关掉之后 MonoBehaviour.Update 不再执行，于是再也没有机会把自己打开 ——
// 表现是"打完第一场战斗之后，HUD 永远不再出现"。所以显隐只作用在内层容器上。

using UnityEngine;
using UnityEngine.UI;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class PlayerHudView : MonoBehaviour
{
    private const float PanelW = 424f;
    private const float PanelH = 136f;
    private const float BarW = 280f;
    private const float BarH = 18f;

    // 【S55】三色进 UI 主题（属性形式见 CardView 的说明）。
    // 低血色**不进主题**：它不是"风格"，而是"快死了"的警示信号，
    // 调色板时不该被顺手改掉 —— 那是玩法信息，不是外观。
    private static Color HpColor { get { return UiTheme.Hp; } }
    private static readonly Color HpLowColor = new Color(0.94f, 0.40f, 0.26f);
    private static Color BlockColor { get { return UiTheme.Block; } }
    private static Color EnergyColor { get { return UiTheme.Energy; } }

    private GameFlow _flow;
    private CombatPresenter _presenter;

    /// <summary>状态 chip 行（力量 / 虚弱 / 易伤 / 荆棘 / 加固 …）。见 StatusChipsView 文件头。</summary>
    private StatusChipsView _statusChips;

    private GameObject _content;
    private Text _hpText;

    private Image _hpFill;
    private RectTransform _hpFillRt;
    private GameObject _blockBadge;
    private Text _blockText;
    private GameObject _energyOrb;
    private Text _energyText;
    private Text _energyMax;

    /// <summary>
    /// 牌堆剩余（"抽 5 · 弃 3"）。
    /// 【为什么必须有】卡牌游戏里"还剩几张能抽"直接决定这一回合要不要赌 ——
    /// 之前这个信息只藏在「打开牌组面板」的第三层，等于玩家每回合都在盲打。
    /// 它是回合内状态，所以挂在战斗 HUD 上，而不是金币那种整局资源旁边。
    /// </summary>
    private Text _pileText;

    public static PlayerHudView Create(Transform parent)
    {
        GameObject go = new GameObject("PlayerHud", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        PlayerHudView view = go.AddComponent<PlayerHudView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow, CombatPresenter presenter)
    {
        _flow = flow;
        _presenter = presenter;
    }

    // ————————————————————————————————————————————————

    private void Build()
    {
        UiRoot.Ensure();

        RectTransform rt = (RectTransform)transform;
        UiKit.Anchor(rt, 0f, 0f, new Vector2(24f, 24f), new Vector2(PanelW, PanelH));

        _content = UiKit.Rect("Content", transform).gameObject;
        RectTransform contentRt = (RectTransform)_content.transform;
        UiKit.Stretch(contentRt);

        Image bg = UiKit.Panel("Bg", contentRt, 14, new Color(0.06f, 0.06f, 0.08f, 0.80f));
        UiKit.Stretch(bg.rectTransform);
        UiKit.Edge("Edge", contentRt, 14, 2, new Color(1f, 1f, 1f, 0.12f));

        Text name = UiKit.Label("Name", contentRt, 18, FontStyle.Bold, TextAnchor.UpperLeft,
                                new Color(0.93f, 0.91f, 0.86f));
        UiKit.Place(name.rectTransform, 16f, 10f, 150f, 26f);
        name.text = "旅人";

        _hpText = UiKit.Label("Hp", contentRt, 21, FontStyle.Bold, TextAnchor.UpperRight,
                              new Color(0.98f, 0.94f, 0.88f));
        UiKit.Place(_hpText.rectTransform, 166f, 8f, 130f, 28f);

        // 血条：槽 + 填充。填充用宽度而不是 fillAmount ——
        // fillAmount 走 Image 的 Filled 模式，会把圆角切平，看起来像进度条不像血条。
        Image track = UiKit.Panel("HpTrack", contentRt, 9, new Color(0.13f, 0.13f, 0.16f, 0.95f));
        UiKit.Place(track.rectTransform, 16f, 46f, BarW, BarH);

        _hpFill = UiKit.Panel("HpFill", track.transform, 7, HpColor);
        _hpFillRt = _hpFill.rectTransform;
        _hpFillRt.anchorMin = new Vector2(0f, 0.5f);
        _hpFillRt.anchorMax = new Vector2(0f, 0.5f);
        _hpFillRt.pivot = new Vector2(0f, 0.5f);
        _hpFillRt.anchoredPosition = new Vector2(2f, 0f);
        _hpFillRt.sizeDelta = new Vector2(BarW - 4f, BarH - 4f);

        // ——— 护甲徽章：0 时整块隐藏 ———
        // 留着一个"护甲 0"会让玩家以为护甲系统坏了（明明有徽章却不动）。
        Image badge = UiKit.Panel("Block", contentRt, 8, BlockColor);
        _blockBadge = badge.gameObject;
        UiKit.Place(badge.rectTransform, 16f, 72f, 96f, 26f);
        UiKit.Edge("Edge", badge.transform, 8, 2, new Color(1f, 1f, 1f, 0.22f));

        _blockText = UiKit.Label("Text", badge.transform, 15, FontStyle.Bold,
                                 TextAnchor.MiddleCenter, Color.white);
        UiKit.Stretch(_blockText.rectTransform);

        // 【S52】金币已搬到右上角的 GoldBadgeView（见那个文件头）：
        // 它是整局资源、探索时也要看，挂在这块"只在战斗内显示"的面板里既小又会被一起隐藏。

        // ——— 能量球 ———
        RectTransform orbRt = UiKit.Rect("Energy", contentRt);
        UiKit.Anchor(orbRt, 0f, 1f, new Vector2(312f, -30f), new Vector2(84f, 84f));
        _energyOrb = orbRt.gameObject;

        Image disc = UiKit.Circle("Disc", orbRt, 84, EnergyColor);
        UiKit.Stretch(disc.rectTransform);
        UiKit.Ring("Ring", orbRt, 84, 2, new Color(1f, 1f, 1f, 0.30f));

        _energyText = UiKit.Label("Value", orbRt, 32, FontStyle.Bold,
                                  TextAnchor.MiddleCenter, new Color(0.16f, 0.11f, 0.03f));
        UiKit.Place(_energyText.rectTransform, 0f, 14f, 84f, 38f);

        _energyMax = UiKit.Label("Max", orbRt, 13, FontStyle.Bold,
                                 TextAnchor.MiddleCenter, new Color(0.28f, 0.20f, 0.05f));
        UiKit.Place(_energyMax.rectTransform, 0f, 50f, 84f, 18f);

        // ——— 牌堆剩余（S127）———
        // 贴在能量球正下方：它和能量是同一类信息（"这一回合我还能做什么"），
        // 放在一起玩家扫一眼就够，不用去别处找。
        _pileText = UiKit.Label("Piles", contentRt, 12, FontStyle.Normal,
                                TextAnchor.MiddleCenter, new Color(0.72f, 0.74f, 0.80f, 0.85f));
        UiKit.Anchor(_pileText.rectTransform, 0f, 1f, new Vector2(306f, -118f), new Vector2(96f, 18f));

        // ——— 状态 chip 行（S51）———
        // 放在 HUD 面板正上方：看血量的那一眼就能顺带扫到状态，不用抬头。
        //
        // 【★ S53 修正】上一版这里写着"它是面板的子物体，所以 SetVisible(false) 时会一起隐藏"，
        // 但 SetParent 传的是 transform（根），而 SetVisible 只关 _content —— 注释和实现不一致。
        // 后果：战斗结束后整块 HUD 消失，**状态 chip 行留在原地**，一直显示上一场的
        // "力量 2 / 虚弱 1"，看起来像"状态跨战斗继承了"。而这个 bug 只在真机上看得见
        // （无头测试没有 GameObject），所以它活了两个版本。
        //
        // 现在真的挂到 _content 下，坐标换算成 content 内坐标：
        // content 是 stretch 的、左下 pivot (0,0)，所以 x 从 24 改 0、y 从 24+PanelH+8 改 PanelH+8。
        GameObject chipsAnchor = new GameObject("StatusChipsAnchor", typeof(RectTransform));
        chipsAnchor.transform.SetParent(_content.transform, false);
        RectTransform chipsRt = (RectTransform)chipsAnchor.transform;
        UiKit.Anchor(chipsRt, 0f, 0f, new Vector2(0f, PanelH + 8f), new Vector2(PanelW, 24f));

        _statusChips = StatusChipsView.Create(chipsRt, PanelW, true, true);

        SetVisible(false);
    }

    private void Update()
    {
        if (_flow == null || _presenter == null) return;

        CombatManager manager = _flow.Combat.Manager;

        if (!_presenter.InCombat || manager == null || manager.State == null)
        {
            SetVisible(false);
            return;
        }

        CombatState state = manager.State;
        SetVisible(true);

        if (_statusChips != null) _statusChips.Refresh(state.Player);

        int hp = _presenter.PlayerHp;
        int max = Mathf.Max(1, _presenter.PlayerMaxHp);
        float ratio = Mathf.Clamp01((float)hp / max);

        _hpText.text = hp + " / " + max;

        float fillW = (BarW - 4f) * ratio;
        _hpFillRt.sizeDelta = new Vector2(fillW, BarH - 4f);

        // 低血变**亮**而不是变暗：快死的时候玩家需要的是"更刺眼"，不是"更淡"。
        _hpFill.color = ratio <= 0.3f ? HpLowColor : HpColor;

        int block = state.Player.Block;
        if (block > 0)
        {
            if (!_blockBadge.activeSelf) _blockBadge.SetActive(true);
            _blockText.text = "护甲 " + block;
        }
        else if (_blockBadge.activeSelf)
        {
            _blockBadge.SetActive(false);
        }

        _energyText.text = state.Energy.ToString();
        _energyMax.text = "/ " + state.EnergyPerTurn;

        // 牌堆剩余：抽牌堆为空时标黄 —— 那是"这回合再抽就要洗牌"的信号，
        // 玩家据此判断要不要现在就把手上的牌打完。
        if (_pileText != null)
        {
            int drawCount = state.DrawPile != null ? state.DrawPile.Count : 0;
            int discardCount = state.DiscardPile != null ? state.DiscardPile.Count : 0;
            _pileText.text = "抽 " + drawCount + " · 弃 " + discardCount;
            _pileText.color = drawCount == 0
                ? new Color(0.92f, 0.78f, 0.42f, 0.95f)
                : new Color(0.72f, 0.74f, 0.80f, 0.85f);
        }
    }

    private void SetVisible(bool visible)
    {
        if (_content != null && _content.activeSelf != visible) _content.SetActive(visible);
    }
}
