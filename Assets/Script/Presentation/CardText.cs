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

    /// <summary>
    /// 一行**人读得懂**的效果摘要（S105）。用于图鉴那种"一格里要说明它干什么"的场合。
    ///
    /// 【为什么不直接复用 Brief】Brief 输出的是 `[Damage(6)]` —— 那是给日志看的枚举名。
    /// 玩家在图鉴里看到 "Damage(6)" 只会觉得这游戏没做完。
    ///
    /// 【为什么取 Detailed 的第一行】Detailed 已经处理了三件麻烦事：多段伤害合并成 ×N、
    /// 空 Effects 的「翻检」、目标前缀（"对所有敌人…"）。另写一套摘要等于把这三点重做一遍，
    /// 而且两处迟早会在"怎么描述"上分叉 —— 图鉴说的和卡面说的不一致，比没有图鉴更糟。
    /// 多行时用 "…" 收尾，想看全的在下面详情条里。
    /// </summary>
    public static string OneLine(CardSpec spec)
    {
        string full = Detailed(spec);
        if (string.IsNullOrEmpty(full)) return "";

        int cut = full.IndexOf('\n');
        return cut < 0 ? full : full.Substring(0, cut) + " …";
    }

    /// <summary>
    /// 完整效果描述，多行。用于选择面板的大卡片。
    ///
    /// 【多段伤害要合并成 "×N"】「双刃」是用两个 Damage(4) 表达的，原样逐条输出就是两行
    /// 「造成 4 点伤害 / 造成 4 点伤害」—— 读起来像排版出错，也看不出这是"打两次"。
    ///
    /// 【为什么是 ×N 而不是把数值加起来】这两段是**各自结算**的：各自过一次护甲、
    /// 各自触发一次荆棘。写成「造成 8 点伤害」是错的——玩家会以为那是一记重击，
    /// 对着荆棘守卫用下去，实际吃两次反伤却以为只该吃一次。
    /// 所以只合并在**结算行为完全相同**的时候（相邻、Kind 相同、数值相同）。
    /// </summary>
    public static string Detailed(CardSpec spec)
    {
        return Detailed(spec, null, null, null);
    }

    /// <summary>
    /// 带战斗状态的版本：伤害数字换成**实际会打出多少**（S114）。
    ///
    /// 【为什么必须复用 DamageMath.PreviewAmount】那个函数是被意图预告同一套公式
    /// 喂出来的（力量 +100 / 易伤 ×1.5 / 虚弱 ×0.75），而 HeadlessSim 用真实管线做对照。
    /// 卡面若自己写一遍 `6 * 1.5`，某天改了百分比或钩子顺序，卡面就会开始"预告一个数、
    /// 打出另一个数"—— 两边日志都正常，只有玩家觉得手感不对。
    ///
    /// 多段伤害（×N）每一段都吃同一次修正，所以预览也只需要算一次。
    /// </summary>
    public static string Detailed(CardSpec spec, CombatantState source, CombatantState target)
    {
        return Detailed(spec, null, source, target);
    }

    /// <summary>
    /// 带**整场战斗状态**的版本（S116）：条件伤害（手牌越少越疼 / 按护甲算 / 弃牌数）
    /// 也能显示成"现在打出去会是多少"，而不是让玩家自己去套公式。
    ///
    /// 【为什么必须把 CombatState 传进来】这三类伤害数值取决于手牌数、护甲、本回合弃牌数 ——
    /// 它们都不在 EffectSpec 上，也不在"施法者/目标"这两个人身上。少这个参数就只能写公式。
    /// </summary>
    public static string Detailed(CardSpec spec, CombatState state, CombatantState source, CombatantState target)
    {
        if (spec == null) return "（无效果）";

        // 【★ 空 Effects 不等于没有效果】「翻检」的产出是"一次选择请求"，
        // 它把三张候选、去向、可选放弃全放在 DiscoverPoolId 指向的卡池上，
        // 所以 Effects 是空的。原来这里直接返回"（无效果）"—— 牌组的起始牌里
        // 就躺着一张写着"无效果"的牌，玩家完全不知道它干什么。
        //
        // 判据是"效果从哪来"，而不是"Effects 是否为空"。
        // 【S64】只有"被弃置时"效果的牌，Effects 也是空的 —— 不能因为主效果为空就写「无效果」。
        bool hasPlay = spec.Effects != null && spec.Effects.Count > 0;
        bool hasDiscard = spec.DiscardEffects != null && spec.DiscardEffects.Length > 0;
        bool hasPilePick = spec.PickFromDiscardCount > 0;

        if (!hasPlay && !hasDiscard && !hasPilePick)
        {
            if (!string.IsNullOrEmpty(spec.DiscoverPoolId))
                return "从三张随机牌中选一张，加入本场手牌";
            return "（无效果）";
        }

        string s = "";
        bool first = true;

        int playCount = hasPlay ? spec.Effects.Count : 0;
        for (int i = 0; i < playCount; i++)
        {
            EffectSpec e = spec.Effects[i];

            int repeat = 1;
            if (e.Kind == EffectKind.Damage)
            {
                while (i + repeat < spec.Effects.Count
                       && spec.Effects[i + repeat].Kind == EffectKind.Damage
                       && spec.Effects[i + repeat].Magnitude == e.Magnitude)
                {
                    repeat++;
                }
            }

            if (!first) s += "\n";
            first = false;

            // 只有"源"非空才算预览：没有玩家状态时（图鉴、选牌面板）显示基础值。
            int previewDamage = -1;
            if (source != null)
            {
                int raw = RawDamageFor(e, state, source);
                if (raw >= 0) previewDamage = DamageMath.PreviewAmount(raw, source, target);
            }

            s += Describe(e, spec.Target, repeat, previewDamage);

            i += repeat - 1;      // 已经被这一行代表过的条目跳过
        }

        // 「从手牌选牌」：**只写数量，不写"必须"**（S64 按用户意见改）。
        //
        // 【为什么不写"必须"】玩家在面板上看到的是「选 1 张 / 1 张」+ 灰按钮，
        // "必须"这个词不额外提供任何信息，反而让卡面变长。
        // 真正需要区分的是"能不能少选"：那由「至多」两个字表达，而且只出现在 AtMost 卡上。
        // 换句话说：有「至多」= 可以少选；没有 = 必须选满。这比到处写"必须"干净。
        if (spec.PickFromHand != null)
        {
            HandPickSpec pick = spec.PickFromHand;
            string action = pick.Outcome == HandPickOutcome.Exhaust ? "消耗" : "弃掉";

            s += "\n" + (pick.Rule == HandPickRule.AtMost ? "至多" : "")
                 + action + " " + pick.Count + " 张手牌";
        }

        // 「从弃牌堆选一张放回牌堆顶」（S65）。必须写清"放回哪里"——
        // 只写"从弃牌堆选一张"的话，玩家会以为是拿回手牌（那是完全不同的强度）。
        if (spec.PickFromDiscardCount > 0)
        {
            s += "\n从弃牌堆选 " + spec.PickFromDiscardCount + " 张，放到抽牌堆顶";
        }

        // 「被弃置时」：这张牌以"被弃置"离开手牌时触发的效果（S64）。
        // 必须写在卡面上 —— 它是**这张牌为什么值得进弃牌流**的唯一说明，
        // 藏起来的话玩家只会觉得"这张牌怎么突然给了我一张牌"。
        if (spec.DiscardEffects != null && spec.DiscardEffects.Length > 0)
        {
            s += "\n被弃置时：";
            for (int i = 0; i < spec.DiscardEffects.Length; i++)
            {
                if (i > 0) s += "、";
                s += Describe(spec.DiscardEffects[i], spec.Target);
            }
        }

        // 「消耗」必须写在卡面上：它是**代价**，不写等于藏了一个后果。
        // 能力牌不写 —— 那是"按类型天然如此"，写出来每张能力牌都要多一行。
        if (spec.Exhaust) s += "\n消耗：本场不再出现";

        // S92：内容自带的一行说明（诅咒遗物的代价）。
        // 放在最后，因为它是对上面效果的补充而不是效果本身。
        if (!string.IsNullOrEmpty(spec.Note)) s += "\n" + spec.Note;

        return s;
    }

    /// <summary>
    /// 这一条效果"基础伤害"是多少（还没过力量 / 易伤 / 虚弱）。-1 = 不是伤害类效果。
    ///
    /// 【公式必须与执行器逐字一致】这里的每一个乘加都对应 EffectExecutor 里的一行。
    /// 抄错一处，玩家就会看到"算出来 15、打出去 18" —— 而两边都不报错。
    /// 所以常量也直接引用执行器的 public const，不在这里重写 3 / 4 / 1。
    ///
    /// 【★ 手牌要按"打出去之后"算】CardResolver 是**先离手、再结算**（S57 那条注释），
    /// 所以执行效果时 Hand.Count 已经比现在少 1。预览若直接用当前手牌数，
    /// 每张"缺手牌"牌都会少预告 3 点 —— 差得不多，但正好每次都差。
    /// </summary>
    private static int RawDamageFor(EffectSpec e, CombatState state, CombatantState source)
    {
        switch (e.Kind)
        {
            case EffectKind.Damage:
                return e.Magnitude;

            case EffectKind.DamageFromMissingHand:
                if (state == null) return -1;
                int missing = state.HandSize - state.Hand.Count + 1;
                if (missing < 0) missing = 0;
                return e.Magnitude + DamageFromMissingHandExecutor.PerMissingCard * missing;

            case EffectKind.DamageFromOwnBlock:
                if (source == null) return -1;
                int block = source.Block > 0 ? source.Block : 0;
                return block * DamageFromOwnBlockExecutor.PerBlockPoint + e.Magnitude;

            case EffectKind.DamageFromDiscards:
                if (state == null) return -1;
                int discards = state.DiscardsThisTurn > 0 ? state.DiscardsThisTurn : 0;
                return e.Magnitude + DamageFromDiscardsExecutor.PerDiscard * discards;

            case EffectKind.DamageFromBlock:
                if (source == null) return -1;
                int half = source.Block / 2;
                return half > e.Magnitude ? half : e.Magnitude;

            default:
                return -1;
        }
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
        return Describe(e, target, 1);
    }

    /// <summary>
    /// 带次数（多段）的版本。repeat 只对 Damage 有意义 —— 其它效果重复写本来就是
    /// "各自独立的两件事"，逐条列出更清楚。
    /// </summary>
    public static string Describe(EffectSpec e, TargetKind target, int repeat)
    {
        return Describe(e, target, repeat, -1);
    }

    /// <summary>
    /// shownDamage 是**试算出来的实际伤害**（-1 = 不预览，按卡面原值显示）。
    /// S116 起它同时也服务条件伤害（按手牌数 / 护甲 / 弃牌数算的那几种）。
    ///
    /// 【只显示最终值，不标修正量（S115 按用户要求）】第一版写成「造成 12 点伤害（+6）」，
    /// 玩家的反馈是"括号里的东西不需要" —— 卡面本来就窄，多出来的括号挤掉的是描述本身。
    /// 修正量并没有因此丢失：力量/虚弱/易伤在状态栏和敌人牌子上都看得见，
    /// 卡面只要回答"这一下会掉多少血"就够了。
    /// </summary>
    public static string Describe(EffectSpec e, TargetKind target, int repeat, int shownDamage)
    {
        if (repeat < 1) repeat = 1;

        switch (e.Kind)
        {
            case EffectKind.Damage:
                // 【S64】全体伤害必须写「对所有敌人」——「炸药包」是 1 费 4 伤，
                // 不写的话读起来像一张单体废牌（「顺劈斩」也一直缺这两个字）。
                int shown = shownDamage >= 0 ? shownDamage : e.Magnitude;
                return (target == TargetKind.EnemyAll ? "对所有敌人造成 " : "造成 ")
                       + shown + " 点伤害" + (repeat > 1 ? " ×" + repeat : "");
            // 【护甲不需要预览，因为没有任何东西改它】全项目的护甲来源只有
            // EffectExecutor（卡面原值）、RelicHooks（战斗开始一次性）、Fortify（回合开始）。
            // 没有"敏捷 / 脆弱"这类按点加成，所以卡面数字恒等于实际值。
            // 哪天加了那种状态，就在这里按 source 的层数乘一次 —— 与 Damage 同一条口径。
            case EffectKind.Block: return "获得 " + e.Magnitude + " 点护甲";
            case EffectKind.Draw: return "抽 " + e.Magnitude + " 张牌";
            case EffectKind.Heal: return "回复 " + e.Magnitude + " 点生命";
            case EffectKind.ApplyStatus:
                return (target == TargetKind.Self ? "获得 " : "施加 ")
                       + StatusName(e.Status) + " ×" + e.Magnitude;
            case EffectKind.Rest:
                // 【S71】负数 = 代价（开箱的锈钉）。文案不能跟着写"回复 -8 点"。
                return e.Magnitude >= 0
                    ? "回复 " + e.Magnitude + " 点生命"
                    : "失去 " + (-e.Magnitude) + " 点生命";

            // S114：战斗内的"付代价"。文案与事件层一致，玩家不需要学两套说法。
            case EffectKind.LoseHp: return "失去 " + e.Magnitude + " 点生命";
            case EffectKind.Upgrade: return "强化牌组中的一张牌";
            case EffectKind.GainEnergy: return "获得 " + e.Magnitude + " 点能量";

            // 【S52】S49 加的两个效果原先落到 default，卡面上直接印出 `RemoveBlock(0)`
            // 和 `Cleanse(0)` —— 英文枚举名，玩家完全读不懂。
            case EffectKind.RemoveBlock: return "清除目标所有护甲";
            case EffectKind.Cleanse: return "移除自身所有负面状态";

            // Magnitude 在这里是**保底值**（伤害 = max(护甲/2, 保底)）。
            // 说明里必须把保底写出来：只写"按护甲算"的话，玩家把它的甲打破后
            // 会以为这招废了，实际它仍然打得出保底那么多。
            //
            // 【S116】有战斗状态时前半句换成**算出来的数**，括号里继续说明算法 ——
            // 只写"造成一半护甲的伤害"，玩家还得自己除一次才知道现在打多少。
            case EffectKind.DamageFromBlock:
                return shownDamage >= 0
                    ? "造成 " + shownDamage + " 点伤害（按护甲的一半算，不少于 " + e.Magnitude + "）"
                    : "造成一半护甲的伤害（不少于 " + e.Magnitude + "）";

            case EffectKind.ShuffleDiscardIntoDraw: return "把弃牌堆全部洗回抽牌堆";

            // 盾击（S103）：必须写清"消耗"—— 否则玩家会以为护甲还在，
            // 下一回合被打穿时会觉得"我明明有 12 点甲"。
            case EffectKind.DamageFromOwnBlock:
                if (shownDamage >= 0)
                    return "造成 " + shownDamage + " 点伤害（并消耗全部护甲）";
                return e.Magnitude > 0
                    ? "造成等同于当前护甲的伤害 +" + e.Magnitude + "（并消耗全部护甲）"
                    : "造成等同于当前护甲的伤害（并消耗全部护甲）";

            // 清空弹匣（S103）：把"每张多少"念出来，并把"本回合"讲明 ——
            // 跨回合累加会让这张牌变成一个越拖越强的怪东西。
            case EffectKind.DamageFromDiscards:
                return "造成 " + (shownDamage >= 0 ? shownDamage : e.Magnitude)
                       + " 点伤害；本回合你每弃过 1 张牌，再 +"
                       + DamageFromDiscardsExecutor.PerDiscard;

            // 手牌越少越疼：必须把**基准**写出来。
            // 只写"每少 1 张 +3"的话，玩家不知道是相对几张少 —— 是相对"手牌上限"。
            case EffectKind.DamageFromMissingHand:
                return "造成 " + (shownDamage >= 0 ? shownDamage : e.Magnitude)
                       + " 点伤害；你的手牌比上限每少 1 张，+"
                       + DamageFromMissingHandExecutor.PerMissingCard;

            case EffectKind.GainRelic:
                return e.Magnitude > 1 ? "获得 " + e.Magnitude + " 件遗物" : "获得一件遗物";

            // S92：指定遗物（血锈的祭坛）。卡名就是遗物名，所以这里不重复名字 ——
            // 真正的代价写在 CardSpec.Note 上，由 Detailed 接在后面。
            case EffectKind.GainRelicById:
                return "获得这件遗物";

            // S72：事件的"价签"。两句话必须分别读得懂 —— 一个"我付出"，一个"我得到"。
            case EffectKind.GainGold:
                return "获得 " + e.Magnitude + " 金币";
            case EffectKind.SpendGold:
                return "花费 " + e.Magnitude + " 金币";
            // 兜底：加新 EffectKind 却忘了写中文时会落到这里。
            // 特意不用 e.ToString()（那会印出英文枚举名，看起来像"这游戏没做完"），
            // 而是一条用户看得懂的说明；真正的把关交给无头断言 AH1（每种效果都必须有中文）。
            default: return "（该效果暂无说明）";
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
