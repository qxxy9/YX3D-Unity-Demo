// L4 表现层 · 层数徽章（左上角，S80）
//
// 【为什么要这个】
// 用户打完第一层 boss、进到第二层，看到 boss 关旁边站着一只小怪，问"为什么 boss 关会有小怪"。
// 答案是：那根本不是第一层的 boss —— 是第二层的守门人（守卫 + 腐蚀蛛）。
// 而玩家看不出自己在第几层，因为：
//   ① 第二层原来就是**同一条走廊**（换层只是把玩家瞬移回起点）；
//   ② 界面上没有任何"你在第几层"的字样。
//
// 所以这个徽章不是为了好看，是为了让"第几层"变成可见事实 ——
// 没有它，任何跨层的设计（更强的守门人、不同的地图）都会被误读成 bug。
//
// 【为什么放在左上角、而不是并进金币徽章】
// 【S90 改：从左上搬到右上、金币下面】
// 原来放左上角，理由是"进度比资源更靠前"。但左上角是**遗物栏**（(24,-18)），
// 徽章直接压住了它 —— 遗物是玩家随时要认的东西，被盖住比"进度排第一"更糟。
// 现在和金币竖排：钱 → 层数 → 血量，三块都是整局信息，排成一列反而更好读。

using UnityEngine;
using UnityEngine.UI;
using Yx3d.Orchestration;

public class ActBadgeView : MonoBehaviour
{
    private const float W = 176f;
    private const float H = 44f;

    private static readonly Color PlaqueColor = new Color(0.06f, 0.07f, 0.09f, 0.82f);
    private static readonly Color TextColor = new Color(0.90f, 0.88f, 0.82f);

    private GameFlow _flow;
    private Text _value;
    private int _lastAct = int.MinValue;

    public static ActBadgeView Create(Transform parent)
    {
        GameObject go = new GameObject("ActBadge", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        ActBadgeView view = go.AddComponent<ActBadgeView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow)
    {
        _flow = flow;
        _lastAct = int.MinValue;

        // 立刻刷一次：否则要等第一帧 Update 才出现文字
        Refresh(true);
    }

    private void Build()
    {
        UiRoot.Ensure();

        RectTransform rt = (RectTransform)transform;
        // 【S90：从左搬到右】左上角是遗物栏（RelicBarView 在 (24,-18)），
        // 层数徽章原来正好压在上面。改到右上角、金币下面竖排 —— 三者都是"整局信息"，
        // 排成一列读起来是一件事：还有多少钱 / 我在第几层 / 还剩多少血。
        UiKit.Anchor(rt, 1f, 1f, new Vector2(-24f, -86f), new Vector2(W, H));

        Image plaque = UiKit.Panel("Plaque", rt, 12, PlaqueColor);
        UiKit.Stretch(plaque.rectTransform);
        UiKit.Edge("Edge", plaque.transform, 12, 2, new Color(1f, 1f, 1f, 0.10f));

        // 一行写全："第 2 层"。不写"共 2 层"—— 层数以后会变，
        // 而"还剩几层"属于结束界面该说的话，不该占常驻位置。
        _value = UiKit.Label("Value", plaque.transform, 24, FontStyle.Bold,
                             TextAnchor.MiddleCenter, TextColor);
        UiKit.Stretch(_value.rectTransform);
        _value.text = "第 1 层";
        _value.raycastTarget = false;
    }

    private void Update()
    {
        Refresh(false);
    }

    private void Refresh(bool force)
    {
        if (_flow == null || _flow.Run == null || _value == null) return;

        int act = _flow.Run.Act;
        if (!force && act == _lastAct) return;

        _lastAct = act;
        _value.text = "第 " + act + " 层";
    }
}
