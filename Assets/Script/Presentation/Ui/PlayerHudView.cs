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

    private static readonly Color HpColor = new Color(0.78f, 0.25f, 0.22f);
    private static readonly Color HpLowColor = new Color(0.94f, 0.40f, 0.26f);
    private static readonly Color BlockColor = new Color(0.30f, 0.53f, 0.78f);
    private static readonly Color EnergyColor = new Color(0.93f, 0.74f, 0.32f);

    private GameFlow _flow;
    private CombatPresenter _presenter;

    private GameObject _content;
    private Text _hpText;

    /// <summary>金币（S31）。和血量同一套口径：读的是**局内**余额（Run.Gold），不是战斗内的。</summary>
    private Text _goldText;
    private Image _hpFill;
    private RectTransform _hpFillRt;
    private GameObject _blockBadge;
    private Text _blockText;
    private GameObject _energyOrb;
    private Text _energyText;
    private Text _energyMax;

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

        // ——— 金币（S31）———
        // 放在护甲徽章右边：它和护甲一样是"跨战斗保留的持有物"，视觉上归一组。
        // 【为什么不做图标】现在还没有美术资源 —— 一个"◆"字符 + 数字已经够读，
        // 比画一个只有占位框的图标诚实。
        _goldText = UiKit.Label("Gold", contentRt, 17, FontStyle.Bold, TextAnchor.MiddleLeft,
                                new Color(0.96f, 0.80f, 0.36f));
        UiKit.Place(_goldText.rectTransform, 120f, 72f, 110f, 26f);
        _goldText.text = "◆ 0";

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

        int hp = _presenter.PlayerHp;
        int max = Mathf.Max(1, _presenter.PlayerMaxHp);
        float ratio = Mathf.Clamp01((float)hp / max);

        _hpText.text = hp + " / " + max;

        if (_goldText != null && _flow.Run != null) _goldText.text = "◆ " + _flow.Run.Gold;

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
    }

    private void SetVisible(bool visible)
    {
        if (_content != null && _content.activeSelf != visible) _content.SetActive(visible);
    }
}
