// L4 表现层 · 金币徽章（右上角，S52）
//
// 【为什么从玩家状态条里搬出来】
// 金币原来挤在左下角状态条内部，17 px 字，紧挨着护甲徽章 —— 三个问题：
//   ① 太小：它是"我这局攒了多少"这种需要一眼读到的数字，不该比血量小一半
//   ② 位置错：血量/护甲/能量是**战斗内**资源，金币是**整局**资源，
//      混在同一块面板里会让人以为它也在战斗结束时清零
//   ③ 探索时看不见：状态条只在战斗内显示，而金币恰恰是在探索时（商店前）最需要看
//
// 【为什么不是 PlayerHudView 的子物体】
// 状态条整块在战斗外隐藏（见 PlayerHudView 文件头的说明）。金币要常驻，
// 就不该挂在"会整体关闭"的那个根下面 —— 否则探索时它跟着一起消失。
//
// 【为什么数字不用图标】
// 现在有 Icons 目录但没有金币图标，硬画一个只有空框的占位图不如一个金色"◆"诚实。
// 以后画了图，只要把 Coin 里的字符换成 Image 即可，外部接口不变。

using UnityEngine;
using UnityEngine.UI;
using Yx3d.Orchestration;

public class GoldBadgeView : MonoBehaviour
{
    private const float W = 176f;
    private const float H = 58f;
    private const float CoinD = 34f;

    private static Color GoldColor { get { return UiTheme.Gold; } }
    private static readonly Color PlaqueColor = new Color(0.06f, 0.07f, 0.09f, 0.82f);

    private GameFlow _flow;
    private Text _value;
    private int _lastGold = int.MinValue;

    public static GoldBadgeView Create(Transform parent)
    {
        GameObject go = new GameObject("GoldBadge", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        GoldBadgeView view = go.AddComponent<GoldBadgeView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow) { _flow = flow; _lastGold = int.MinValue; }

    private void Build()
    {
        UiRoot.Ensure();

        RectTransform rt = (RectTransform)transform;
        UiKit.Anchor(rt, 1f, 1f, new Vector2(-24f, -20f), new Vector2(W, H));

        // 底板：半透明深色，圆角。金币是要"顺手看一眼"的数字，
        // 直接压在场景上（尤其亮的地板上）会读不清。
        Image plaque = UiKit.Panel("Plaque", rt, 14, PlaqueColor);
        UiKit.Stretch(plaque.rectTransform);
        UiKit.Edge("Edge", plaque.transform, 14, 2, new Color(1f, 1f, 1f, 0.10f));

        // 金币本身：一个金色圆 + 中心一个菱形（现在没有美术资源，字符最省）
        Image coin = UiKit.Circle("Coin", plaque.transform, (int)CoinD, GoldColor);
        UiKit.Anchor(coin.rectTransform, 0f, 0.5f, new Vector2(14f, 0f), new Vector2(CoinD, CoinD));

        Text mark = UiKit.Label("Mark", coin.transform, 17, FontStyle.Bold,
                                TextAnchor.MiddleCenter, new Color(0.24f, 0.16f, 0.03f));
        UiKit.Stretch(mark.rectTransform);
        mark.text = "◆";
        mark.raycastTarget = false;

        _value = UiKit.Label("Value", plaque.transform, 30, FontStyle.Bold,
                             TextAnchor.MiddleLeft, GoldColor);
        UiKit.Place(_value.rectTransform, 14f + CoinD + 12f, 13f, W - CoinD - 46f, 34f);
        _value.text = "0";
        _value.raycastTarget = false;
    }

    private void Update()
    {
        if (_flow == null || _flow.Run == null || _value == null) return;

        int gold = _flow.Run.Gold;

        // 变了才写：uGUI 的 Text.text 赋值即使内容相同也会触发脏标记与重建
        if (gold == _lastGold) return;

        int previous = _lastGold;
        _lastGold = gold;
        _value.text = gold.ToString();

        // 【只认"变多"】花钱也响的话，一进商店连买三样就是"叮叮叮"，
        // 还和点击音叠在一起。变少的反馈交给数字本身与点击音。
        // 【第一次不响】previous == int.MinValue 是刚建立基线（开局/读档），
        // 那不是"获得了金币"，只是"读到了金币"。
        if (previous != int.MinValue && gold > previous)
        {
            SfxPlayer.Play(SfxId.Gold, 0.7f);
        }
    }
}
