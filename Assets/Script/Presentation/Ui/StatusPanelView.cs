// L4 表现层 · 状态面板（左上角）
//
// 探索时是操作提示，战斗时是遭遇/阶段/回合/双方血量/能量。
// 它只读 GameFlow 与 Presenter —— 一个字段都不写。
//
// 血量为什么读 Presenter 而不是 CombatState：
// 战斗结束那一帧 Manager 已经不在了，但事件流水可能还剩几条没播完。
// Presenter 持有自己的引用，能把最后一击的数字播完（S3 踩过的坑）。

using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class StatusPanelView : MonoBehaviour
{
    private GameFlow _flow;
    private CombatPresenter _presenter;
    private Text _title;
    private Text _body;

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

        RectTransform rt = (RectTransform)transform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(24f, -24f);
        rt.sizeDelta = new Vector2(360f, 248f);   // S10 逐敌一行；S24 又加了一行遗物

        Image bg = gameObject.AddComponent<Image>();
        bg.sprite = UiSprites.FillRect(12);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.06f, 0.06f, 0.08f, 0.72f);
        bg.raycastTarget = false;

        Image edge = NewChild<Image>("Edge", rt);
        edge.sprite = UiSprites.OutlineRect(12, 2);
        edge.type = Image.Type.Sliced;
        edge.color = new Color(1f, 1f, 1f, 0.12f);
        Stretch(edge.rectTransform);
        edge.raycastTarget = false;

        _title = NewChild<Text>("Title", rt);
        _title.font = UiRoot.UiFont;
        _title.fontSize = 19;
        _title.fontStyle = FontStyle.Bold;
        _title.color = new Color(0.97f, 0.95f, 0.88f);
        _title.raycastTarget = false;
        Place(_title.rectTransform, 16f, 12f, 328f, 26f);

        _body = NewChild<Text>("Body", rt);
        _body.font = UiRoot.UiFont;
        _body.fontSize = 14;
        _body.color = new Color(0.82f, 0.85f, 0.90f);
        _body.supportRichText = true;
        _body.raycastTarget = false;
        _body.horizontalOverflow = HorizontalWrapMode.Wrap;
        _body.verticalOverflow = VerticalWrapMode.Truncate;
        Place(_body.rectTransform, 16f, 44f, 328f, 192f);
    }

    private void Update()
    {
        if (_flow == null || _title == null) return;

        CombatManager manager = _flow.Combat.Manager;

        if (_presenter != null && _presenter.InCombat && manager != null && manager.State != null)
        {
            DrawCombat(manager);
            return;
        }

        DrawExplore();
    }

    private void DrawCombat(CombatManager manager)
    {
        CombatState state = manager.State;

        _title.text = "战斗 · " + (_flow.Combat.EncounterId ?? "-");

        // 【S27：这里不再显示血量 / 护甲 / 能量 / 逐敌一行】
        // 那些数字已经搬到真正的 HUD 上了（左下角玩家状态条、敌人头顶名牌）。
        // 两块地方同时显示同一组数字，最大的问题不是重复，是**它们可能不同步**
        // （这块读 CombatState、那块读 Presenter，中间隔着一个播放延迟）——
        // 玩家会看到左上写 "18 / 30"、左下写 "12 / 30"，然后不知道该信哪个。
        // 这块面板从此只回答"现在是什么阶段、最近发生了什么"。
        _body.text =
            "阶段 " + (manager.PhaseLabel ?? "-") + "    回合 " + state.Turn + "\n" +
            "敌 " + AliveCount(state) + " / " + state.Enemies.Count + " 只存活\n" +
            (string.IsNullOrEmpty(_presenter.LastLine) ? "" : "<color=#9FE1CB>» " + _presenter.LastLine + "</color>") +
            "\n" + RelicLine();
    }

    private static int AliveCount(CombatState state)
    {
        int n = 0;
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].IsAlive) n++;
        }
        return n;
    }

    /// <summary>
    /// 遗物一行（S24）。只读 `Run.Relics`（id）→ 表（显示名），不存副本：
    /// 存副本就会出现"捡到了但面板没变"，而两边都说自己是对的。
    ///
    /// 为什么不做成图标栏：现在没有遗物图标资源，画方块图标等于让玩家记住"第 3 个方块是啥"，
    /// 比文字更差。等有图标了再换，接口（这一行）不用变。
    /// </summary>
    private string RelicLine()
    {
        IList<string> owned = _flow.Run.Relics;
        if (owned == null || owned.Count == 0) return "遗物  无";

        // 带上件数（S25）：有了掉落之后，"我到底有几件"变成一个会被频繁问的问题，
        // 数一串名字比读一个数字慢得多。
        StringBuilder sb = new StringBuilder("遗物  ");
        sb.Append(owned.Count).Append(" 件  ");
        for (int i = 0; i < owned.Count; i++)
        {
            if (i > 0) sb.Append(" · ");
            sb.Append(RelicName(owned[i]));
        }
        return sb.ToString();
    }

    private string RelicName(string relicId)
    {
        if (_flow.Relics != null)
        {
            RelicSpec spec;
            if (_flow.Relics.TryGet(relicId, out spec)) return spec.DisplayName;
        }
        return relicId;   // 表里查不到就把 id 显示出来 —— 比显示空白好，至少能对着日志查
    }

    /// <summary>
    /// 一行"刚刚发生了什么"（S25），只用于探索态。
    ///
    /// 【为什么读 Choice.History，而不是另开一份"最近消息"】
    /// 那份流水本来就是**非战斗事件**的落点（休息 / 升级 / 开箱 / 战斗奖励 / boss 掉落都写进去），
    /// 而且跨节点保留 —— 表现层早就在用它回答"刚才那次选了什么"。
    /// 再开一份只会变成两处都能显示、两处都可能不同步。
    ///
    /// 【为什么这件小事值得一行字】
    /// S25 之前"升级失败"是完全不可见的：卡片打出去、面板关掉、什么都不说。
    /// 现在开箱会真改遗物列表，但那个列表在左上角、字号 14，玩家不一定会去看它 ——
    /// 于是"我开了个箱子"和"我拿到了什么"之间就少了一次确认。
    ///
    /// 只往回找最近一条，所以它说的是"最近"，不是"这一帧"。节点用完就收摊了，
    /// 这条字会一直留到下一次有话说为止 —— 这是刻意的，它是一份小记录，不是弹窗。
    /// </summary>
    private string NoticeLine()
    {
        if (_flow.Choice == null) return null;

        IList<IGameEvent> history = _flow.Choice.History;
        if (history == null) return null;

        for (int i = history.Count - 1; i >= 0; i--)
        {
            if (history[i] is RelicGainedEvent gained)
            {
                return "✦ 获得遗物「" + RelicName(gained.RelicId) + "」，共 " + gained.OwnedCount + " 件";
            }
            if (history[i] is RelicDropDeclinedEvent declined) return "✦ " + declined.Reason;
            if (history[i] is UpgradeDeclinedEvent upgradeDeclined) return "✦ " + upgradeDeclined.Reason;
        }
        return null;
    }

    private void DrawExplore()
    {
        _title.text = "探索中";

        string notice = NoticeLine();

        _body.text =
            "WASD 移动，<b>按住左键</b>拖鼠标转视角\n" +
            "<b>Tab</b> 查看牌组 / 抽牌堆 / 弃牌堆\n" +
            "蓝方块 = 敌人（走进去强制开战，打赢有战利品）\n" +
            "绿方块 = 事件节点（走进去抛出选项卡）\n" +
            "牌组 " + _flow.Run.Deck.Count + " 张" +
            "    已收战利品 " + _flow.Run.RewardsTaken +
            "    已做选择 " + _flow.Run.ChoicesMade + "\n" +
            RelicLine() +
            (string.IsNullOrEmpty(notice) ? "" : "\n<color=#E8C97A>" + notice + "</color>");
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

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
