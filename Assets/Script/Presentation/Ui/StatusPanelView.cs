// L4 表现层 · 状态浮层（左上角一行 + 屏幕上方一条临时提示）
//
// 【S50：从"一块文字面板"改成"浮层"】
// 原来这里是 360×248 的深色面板，常驻显示：阶段 / 回合 / 存活数 / 最近事件 / 遗物清单 /
// 操作说明 / 牌组统计。一进游戏就有一大块字占着左上角，而其中**大部分信息已经有更好的载体**：
//   · 血量 / 护甲 / 能量 / 金币   → 左下角 PlayerHudView
//   · 敌人血条与意图             → 敌人头顶名牌 EnemyPlateView
//   · 遗物                       → 底部 RelicBarView（chip + 悬停说明）
//   · 牌组 / 抽牌堆 / 弃牌堆      → Tab 打开的 DeckOverlayView
// 剩下真正独有的只有两样：**现在是第几回合**，以及**刚刚发生了什么**。于是：
//   · 回合 + 阶段 → 左上角一行小字（无底板、半透明）
//   · 刚刚发生的事 → 屏幕上方一条提示，2.4 秒后淡出（不再常驻）
//   · 操作说明     → 进游戏后显示 8 秒，然后淡出（第一次看得到，之后不碍事）
//
// 【为什么血量读 Presenter 而不是 CombatState】
// 战斗结束那一帧 Manager 已经不在了，但事件流水可能还剩几条没播完。
// Presenter 持有自己的引用，能把最后一击的数字播完（S3 踩过的坑）。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class StatusPanelView : MonoBehaviour
{
    /// <summary>操作说明显示多久（秒）。之后淡出，不再占版面。</summary>
    private const float HintSeconds = 8f;

    /// <summary>一条事件提示停留多久（秒，含最后 0.7 秒淡出）。</summary>
    private const float ToastSeconds = 2.4f;

    private GameFlow _flow;
    private CombatPresenter _presenter;

    private Text _hint;
    private Text _toast;
    private CanvasGroup _toastGroup;

    private string _lastToastLine;
    private float _toastLeft;
    private float _hintLeft = HintSeconds;

    public static StatusPanelView Create(Transform parent)
    {
        GameObject go = new GameObject("StatusPanel", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        StatusPanelView view = go.AddComponent<StatusPanelView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow) { _flow = flow; }

    public void SetPresenter(CombatPresenter presenter) { _presenter = presenter; }

    // ————————————————————————————————————————————————

    private void Build()
    {
        UiRoot.Ensure();

        // 根节点不要任何图形 —— 它只是两块文字的容器。
        // （原来这里挂着一块 alpha 0.72 的深色底板，正是"一块碍眼的字"的来源。）
        RectTransform rt = (RectTransform)transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        // ——— 左上角：一行状态（无底板、半透明） ———
        _hint = NewChild<Text>("Hint", rt);
        _hint.font = UiRoot.UiFont;
        _hint.fontSize = 15;
        _hint.fontStyle = FontStyle.Bold;
        _hint.color = HintColor(0.55f);
        _hint.alignment = TextAnchor.UpperLeft;
        _hint.horizontalOverflow = HorizontalWrapMode.Overflow;
        _hint.verticalOverflow = VerticalWrapMode.Overflow;
        _hint.raycastTarget = false;
        // S52：遗物栏搬到左上角（24, -18，高 56）之后，这一行要让到它下面，
        // 否则"回合 3 · 玩家行动"会和遗物 chip 叠在一起。
        Place(_hint.rectTransform, 26f, 18f + 56f + 8f, 760f, 26f);

        // ——— 屏幕上方：一条临时提示 ———
        _toast = NewChild<Text>("Toast", rt);
        _toast.font = UiRoot.UiFont;
        _toast.fontSize = 20;
        _toast.fontStyle = FontStyle.Bold;
        _toast.color = new Color(0.62f, 0.88f, 0.79f);
        _toast.alignment = TextAnchor.MiddleCenter;
        _toast.supportRichText = true;
        _toast.horizontalOverflow = HorizontalWrapMode.Overflow;
        _toast.verticalOverflow = VerticalWrapMode.Overflow;
        _toast.raycastTarget = false;

        RectTransform toastRt = _toast.rectTransform;
        toastRt.anchorMin = new Vector2(0.5f, 1f);
        toastRt.anchorMax = new Vector2(0.5f, 1f);
        toastRt.pivot = new Vector2(0.5f, 1f);
        toastRt.anchoredPosition = new Vector2(0f, -104f);
        toastRt.sizeDelta = new Vector2(1100f, 34f);

        _toastGroup = _toast.gameObject.AddComponent<CanvasGroup>();
        _toastGroup.alpha = 0f;
        _toastGroup.blocksRaycasts = false;
        _toastGroup.interactable = false;
    }

    private void Update()
    {
        if (_flow == null || _hint == null) return;

        float dt = Time.deltaTime;
        CombatManager manager = _flow.Combat.Manager;
        bool inCombat = _presenter != null && _presenter.InCombat
                        && manager != null && manager.State != null;

        if (inCombat)
        {
            // 战斗里只留"第几回合、现在谁的回合"—— 两件玩家需要随时知道的事。
            // 存活数不写：敌人死了名牌会消失，数字在这里反而是噪音。
            _hint.text = "回合 " + manager.State.Turn + " · " + (manager.PhaseLabel ?? "-");
            _hint.color = HintColor(0.55f);
            _hintLeft = 0f;                   // 打起来就不需要操作说明了
        }
        else
        {
            TickExploreHint(dt);
        }

        TickToast(dt);
    }

    /// <summary>探索态：操作说明只活 8 秒，最后 1.6 秒淡出。</summary>
    private void TickExploreHint(float dt)
    {
        if (_hintLeft <= 0f)
        {
            if (_hint.text.Length > 0) _hint.text = "";
            return;
        }

        _hintLeft -= dt;
        _hint.text = "WASD 移动 · 按住左键转视角 · Tab 看牌组";
        _hint.color = HintColor(Mathf.Clamp01(_hintLeft / 1.6f) * 0.62f);
    }

    /// <summary>
    /// 提示：只保留"别处没有反馈"的事件（放弃遗物 / 放弃升级）。
    ///
    /// 【S51：战斗流水不再走这里】原先还会显示 Presenter 的 LastLine（"你使用了打击，
    /// 造成 6 点伤害"），结果是**每一次伤害都在屏幕上方弹一条**，正好压在敌人名牌与意图上。
    /// 而那些信息本来就有更好的表达：血条在动、名牌在更新。文字只是重复一遍，还挡视线。
    /// </summary>
    private void TickToast(float dt)
    {
        string line = NoticeLine();

        if (!string.IsNullOrEmpty(line) && line != _lastToastLine)
        {
            _lastToastLine = line;
            _toastLeft = ToastSeconds;
            _toast.text = line;
        }

        if (_toastLeft > 0f)
        {
            _toastLeft -= dt;
            _toastGroup.alpha = Mathf.Clamp01(_toastLeft / 0.7f);   // 最后 0.7 秒淡出
        }
        else if (_toastGroup.alpha != 0f)
        {
            _toastGroup.alpha = 0f;
        }
    }

    private static Color HintColor(float alpha)
    {
        return new Color(0.86f, 0.88f, 0.92f, alpha);
    }

    /// <summary>
    /// 最近一次"主动放弃"的原因（放弃遗物 / 放弃升级）。
    /// 这两类没有对应的战斗事件流水，所以单独从历史里捞 —— 否则玩家点完就再也没有反馈。
    /// </summary>
    private string NoticeLine()
    {
        if (_flow == null || _flow.Choice == null) return null;

        IList<IGameEvent> history = _flow.Choice.History;
        if (history == null) return null;

        for (int i = history.Count - 1; i >= 0; i--)
        {
            // 遗物名不写了：底部遗物栏刚多出一个 chip，再念一遍名字是冗余；
            // 而且这里要读遗物表，读不到还得兜底 —— 多一个失败点换不来信息。
            if (history[i] is RelicGainedEvent gained) return "✦ 获得遗物（共 " + gained.OwnedCount + " 件）";
            if (history[i] is RelicDropDeclinedEvent declined) return "✦ " + declined.Reason;
            if (history[i] is UpgradeDeclinedEvent upgradeDeclined) return "✦ " + upgradeDeclined.Reason;
        }
        return null;
    }

    // ————————————————————————————————————————————

    private static T NewChild<T>(string name, RectTransform parent) where T : Component
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.AddComponent<T>();
    }

    private static void Place(RectTransform rt, float x, float top, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -top);
        rt.sizeDelta = new Vector2(w, h);
    }
}
