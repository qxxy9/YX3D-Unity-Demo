// L4 表现层 · 卡牌文本（纯字符串，不碰任何状态）
//
// 提取出来的理由：战斗 HUD 和卡牌选择面板都要回答"这张牌干什么"。
// 各写一份的话，将来加了新 EffectKind 必然漏掉其中一处 —— 而且不会报错，只会显示得难看。
//
// 表现层允许用 switch（逻辑层禁止）—— 见 上层模式状态机设计.md「enum 只当 key 不写 switch」。
// 这里 switch 的是"显示成什么中文"，不是"该执行哪个行为"，所以是对的用法。

using Yx3d.Logic;

public static class CardText
{
    /// <summary>一行效果摘要。用于手牌那种窄按钮。</summary>
    public static string Brief(CardSpec spec)
    {
        if (spec == null || spec.Effects == null || spec.Effects.Count == 0) return "";
        return "[" + spec.Effects[0].ToString() + "]";
    }

    /// <summary>完整效果描述，多行。用于选择面板的大卡片。</summary>
    public static string Detailed(CardSpec spec)
    {
        if (spec == null || spec.Effects == null || spec.Effects.Count == 0) return "（无效果）";

        string s = "";
        for (int i = 0; i < spec.Effects.Count; i++)
        {
            if (i > 0) s += "\n";
            s += Describe(spec.Effects[i], spec.Target);
        }
        return s;
    }

    public static string Describe(EffectSpec e)
    {
        return Describe(e, TargetKind.None);
    }

    /// <summary>
    /// 带目标的效果描述。**唯一的差别是"施加"还是"获得"**。
    ///
    /// 【为什么必须分开】同一个 ApplyStatus，打在敌人身上是「施加 易伤 ×2」（负面），
    /// 打在自己身上是「获得 力量 ×2」（正面强化）。S30 的能力牌全靠这条读起来才像"强化自己"，
    /// 否则一张紫色能力牌的说明书会写着"施加 力量"，玩家第一反应是"给自己上负面？"。
    /// </summary>
    public static string Describe(EffectSpec e, TargetKind target)
    {
        switch (e.Kind)
        {
            case EffectKind.Damage: return "造成 " + e.Magnitude + " 点伤害";
            case EffectKind.Block: return "获得 " + e.Magnitude + " 点护甲";
            case EffectKind.Draw: return "抽 " + e.Magnitude + " 张牌";
            case EffectKind.Heal: return "回复 " + e.Magnitude + " 点生命";
            case EffectKind.ApplyStatus:
                return (target == TargetKind.Self ? "获得 " : "施加 ")
                       + StatusName(e.Status) + " ×" + e.Magnitude;
            case EffectKind.Rest: return "回复 " + e.Magnitude + " 点生命";
            case EffectKind.Upgrade: return "强化牌组中的一张牌";
            case EffectKind.GainRelic:
                return e.Magnitude > 1 ? "获得 " + e.Magnitude + " 件遗物" : "获得一件遗物";
            default: return e.ToString();
        }
    }

    /// <summary>
    /// 卡牌类型的显示名。**唯一来源** —— 卡面角标读这里，以后做卡池筛选也读这里。
    /// 颜色（CardPalette.Accent）与文字必须成对出现：只靠颜色的话，
    /// 色觉障碍的玩家和小尺寸截图都分不出攻击与技能。
    /// </summary>
    public static string TypeName(CardType type)
    {
        switch (type)
        {
            case CardType.Attack: return "攻击";
            case CardType.Skill: return "技能";
            case CardType.Power: return "能力";
            case CardType.Event: return "事件";
            default: return "？";
        }
    }

    /// <summary>
    /// 状态显示名。**查状态表，不在这里再抄一份**。
    ///
    /// 【为什么不能各写一份】原先这里有个 switch，CombatantState 里也有一个 switch，
    /// StatusCatalog 又是第三处 —— 三份清单里加一种状态只需改两处，
    /// 剩下那处不会报错，只会显示成 `Deferred` 这种枚举名。
    /// 现在唯一来源是 StatusCatalog.NameOf。
    /// </summary>
    private static string StatusName(StatusKind kind)
    {
        return StatusCatalog.NameOf(kind);
    }
}
