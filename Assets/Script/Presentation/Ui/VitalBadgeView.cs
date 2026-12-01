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

    /// <summary>徽章本体（底板 + 圆点 + 数字）。战斗中只关它，不关自己。</summary>
    private Image _plaque;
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

        _plaque = UiKit.Panel("Plaque", rt, 12, PlaqueColor);
        UiKit.Stretch(_plaque.rectTransform);
        UiKit.Edge("Edge", _plaque.transform, 12, 2, new Color(1f, 1f, 1f, 0.10f));

        // 【S136】从"红圆点"换成心形。
        // 圆点没有任何"血"的语义 —— 上面那个金币徽章也是圆点，两个长得一样，
        // 光看形状分不出哪个是钱哪个是命。心形不需要解释。
        //
        // 【为什么不用字符 ❤】字体缺字会显示成方块，而这个项目用的是系统字体。
        // 心形贴图由 UiSprites.Heart 程序化生成（隐函数，无美术资源）。
        //
        // 【必须是 Simple】Panel 默认给 Sliced，而 Sliced 要求 sprite 带 border；
        // 心形是无边框的小图，用 Sliced 会**什么都画不出来且不报错**（S130 踩过同一个坑）。
        RectTransform heartRt = UiKit.Rect("Heart", _plaque.transform);
        UiKit.Anchor(heartRt, 0f, 0.5f, new Vector2(16f, 0f), new Vector2(24f, 24f));
        _dot = heartRt.gameObject.AddComponent<Image>();
        _dot.sprite = UiSprites.Heart(48);
        _dot.type = Image.Type.Simple;
        _dot.color = DangerColor;
        _dot.raycastTarget = false;

        _value = UiKit.Label("Value", _plaque.transform, 24, FontStyle.Bold,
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

        // 【S135 修的 bug：原来关的是 gameObject 自己】
        // Refresh 由本组件的 Update 驱动。一旦 SetActive(false)，Update 就停了 ——
        // 于是「打完第一场战斗之后血条再也不会回来」（用户实测到的那一幕）。
        // 现在只关内部的 Plaque：Update 照常跑，出战斗那一帧就能自己打开。
        if (_plaque != null && _plaque.gameObject.activeSelf == inCombat)
        {
            _plaque.gameObject.SetActive(!inCombat);
        }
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
