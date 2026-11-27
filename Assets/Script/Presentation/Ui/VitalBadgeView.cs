// L4 表现层 · 血量徽章（左上角，S89）
//
// 【为什么需要它】
// 血量原来只在**战斗内**可见（PlayerHudView 整块在战斗外隐藏）。
// 于是在走廊里遇到「开箱 −8 血」「搜刮 −6 血」这类事件时，玩家判断不了"这一下要不要紧" ——
// 要么凭记忆，要么直接不看。用户报的就是这个："局外完全无法看到血量导致一些事件很难判断是否安全。"
//
// 【为什么单独一个徽章，而不是让状态条常驻】
// 状态条里是血量/护甲/能量三件**战斗内**资源；护甲和能量在探索时恒为 0，
// 让它们常驻只会显示两个没意义的 0。血量是唯一"整局都有效"的那一个，单独拎出来。
//
// 【为什么放右上角、层数徽章下面】
// 金币 → 层数 → 血量 竖排一列，三块都是"整局信息"。
// 左上角留给遗物栏（那里本来就有一排图标，塞徽章会把它们盖住）。
//
// 【为什么低血要变色】"是否安全"这个判断靠读数字太慢 —— 一眼看到红色就够。

using UnityEngine;
using UnityEngine.UI;
using Yx3d.Orchestration;

public class VitalBadgeView : MonoBehaviour
{
    private const float W = 176f;
    private const float H = 52f;

    /// <summary>血量低于这个比例时变成告警色（"再挨一下就要出事"）。</summary>
    private const float DangerRatio = 0.3f;

    private const float WarnRatio = 0.6f;

    private static readonly Color PlaqueColor = new Color(0.06f, 0.07f, 0.09f, 0.82f);
    private static readonly Color SafeColor = new Color(0.90f, 0.88f, 0.82f);
    private static readonly Color DangerColor = new Color(0.86f, 0.31f, 0.27f);
    private static readonly Color WarnColor = new Color(0.90f, 0.66f, 0.28f);

    private GameFlow _flow;
    private Text _value;
    private Image _dot;
    private int _lastHp = int.MinValue;
    private int _lastMax = int.MinValue;

    public static VitalBadgeView Create(Transform parent)
    {
        GameObject go = new GameObject("VitalBadge", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        VitalBadgeView view = go.AddComponent<VitalBadgeView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow)
    {
        _flow = flow;
        _lastHp = int.MinValue;
        _lastMax = int.MinValue;
        Refresh(true);
    }

    private void Build()
    {
        UiRoot.Ensure();

        RectTransform rt = (RectTransform)transform;
        // 【S90】右上角、层数徽章下面（金币 (-20) → 层数 (-86) → 血量 (-138)）。
        UiKit.Anchor(rt, 1f, 1f, new Vector2(-24f, -138f), new Vector2(W, H));

        Image plaque = UiKit.Panel("Plaque", rt, 12, PlaqueColor);
        UiKit.Stretch(plaque.rectTransform);
        UiKit.Edge("Edge", plaque.transform, 12, 2, new Color(1f, 1f, 1f, 0.10f));

        // 一个小圆点当"血"的符号：现在没有心形图标，圆比字符稳（字体缺字会显示方块）
        _dot = UiKit.Circle("Dot", plaque.transform, 22, DangerColor);
        UiKit.Anchor(_dot.rectTransform, 0f, 0.5f, new Vector2(15f, 0f), new Vector2(22f, 22f));

        _value = UiKit.Label("Value", plaque.transform, 24, FontStyle.Bold,
                             TextAnchor.MiddleLeft, SafeColor);
        UiKit.Place(_value.rectTransform, 15f + 22f + 12f, 12f, W - 22f - 42f, 28f);
        _value.text = "-";
        _value.raycastTarget = false;
    }

    private void Update()
    {
        Refresh(false);
    }

    private void Refresh(bool force)
    {
        if (_flow == null || _flow.Run == null || _value == null) return;

        // 战斗中不显示：左下角的状态条已经有一份更详细的血量（还带护甲/能量）。
        // 两块同时出现会让"哪个才是真的"变成一个问题。
        bool inCombat = _flow.Modes.CurrentId == GameModeId.Combat;
        if (gameObject.activeSelf == inCombat) gameObject.SetActive(!inCombat);
        if (inCombat) return;

        int hp = _flow.Run.PlayerHp;
        int max = _flow.Run.PlayerMaxHp;
        if (!force && hp == _lastHp && max == _lastMax) return;

        _lastHp = hp;
        _lastMax = max;

        _value.text = hp + " / " + max;

        float ratio = max > 0 ? hp / (float)max : 1f;
        Color c = ratio <= DangerRatio ? DangerColor : (ratio <= WarnRatio ? WarnColor : SafeColor);
        _value.color = c;
        _dot.color = ratio <= DangerRatio ? DangerColor : (ratio <= WarnRatio ? WarnColor : new Color(0.72f, 0.24f, 0.22f));
    }
}
