// L1 逻辑层 · 敌人意图预告（纯 C#，不引用 UnityEngine）
//
// 【为什么"预告"必须住在逻辑层，而不是表现层自己算一遍】
// 敌人这回合会做什么，取决于**牌组下标**（`Deck[(Turn-1) % Count]`）。
// 如果 UI 自己再算一次，它算错了没人知道 —— 玩家看到"攻击 7"，实际挨了 11，
// 而且两边都有代码、日志都正常，只有玩家觉得手感不对。
// 所以：
//   · 下标算法只写在 `ActionIndex` 一处，`RunEnemyTurn` 与 `Preview` 都调它；
//   · 伤害数字用 `DamageMath.PreviewAmount`，与真实管线共用同一组修正公式；
//   · HeadlessSim 场景 Z 会真的跑一场，比对"预告的那张牌 / 那个数字"与实到的一致。
//
// 【为什么预告里不做护甲抵扣】
// 意图回答的是"这一下有多重"，不是"我实际会掉多少血"。护甲是玩家这一回合的选择结果，
// 把它算进去，数字会随玩家出牌不断跳动 —— Slay the Spire 也是打在你护甲上的那个原始数。
//
// 【为什么 Damage 是合计而不是每段】
// 现有敌人卡都只有一段伤害。但"2×3"这种多段卡将来一定会有，
// 所以 Hits 单独记着段数：显示层可以写 "2×3"，而 Damage 仍然是显示用的总量。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    /// <summary>敌人这一回合要做的事。`Exists == false` 表示查不到（死敌、没牌组、卡表里没有）。</summary>
    public sealed class EnemyIntent
    {
        public static readonly EnemyIntent None = new EnemyIntent();

        public bool Exists;
        public string CardId;
        public string CardName;

        /// <summary>合计伤害（已含力量 / 虚弱 / 易伤，未扣护甲）。</summary>
        public int Damage;

        /// <summary>伤害段数。1 = 单段。</summary>
        public int Hits;

        /// <summary>会给自己加的护甲。</summary>
        public int Block;

        /// <summary>会往玩家身上挂的状态（种类 + 层数）。空表 = 没有。</summary>
        public readonly List<StatusStack> Debuffs = new List<StatusStack>();

        public bool IsAttack { get { return Damage > 0; } }
        public bool IsDefend { get { return Block > 0; } }
        public bool HasDebuff { get { return Debuffs.Count > 0; } }

        public override string ToString()
        {
            if (!Exists) return "无";
            return CardId + "(dmg " + Damage + "×" + Hits + ", block " + Block + ", debuff " + Debuffs.Count + ")";
        }
    }

    public struct StatusStack
    {
        public StatusKind Kind;
        public int Stacks;

        public StatusStack(StatusKind kind, int stacks)
        {
            Kind = kind;
            Stacks = stacks;
        }
    }

    /// <summary>
    /// 敌人"这一回合出哪张牌"的**唯一入口**（S41）。
    ///
    /// 【为什么必须唯一】意图预告和真正出手如果各写一遍选招逻辑，
    /// 某天加条件（比如半血换表）只会改到其中一边 —— 玩家看到的预告就和实际不符。
    /// 那种 bug 不会报错，只会让"读意图做决策"这个核心玩法失效。
    /// </summary>
    public static class EnemyActionPicker
    {
        /// <summary>这只敌人现在该用哪张招式表（考虑血量阈值）。</summary>
        public static List<string> DeckFor(EnemySpec spec, CombatantState enemy)
        {
            if (enemy == null) return DeckFor(spec, 0, 0);
            return DeckFor(spec, enemy.Hp, enemy.MaxHp);
        }

        /// <summary>
        /// 纯整数版本：**为了能被无头断言直接调用**（不需要造一个 CombatantState）。
        /// 规则只有一条：血量百分比 ≤ 阈值时换成暴走表。
        /// </summary>
        public static List<string> DeckFor(EnemySpec spec, int hp, int maxHp)
        {
            if (spec == null) return null;

            bool hasEnrage = spec.EnragedAtHpPercent > 0
                             && spec.EnragedDeck != null && spec.EnragedDeck.Count > 0;
            if (!hasEnrage || maxHp <= 0) return spec.Deck;

            // 用乘法比较，避免浮点：Hp / MaxHp <= pct / 100
            if (hp * 100 <= maxHp * spec.EnragedAtHpPercent) return spec.EnragedDeck;

            return spec.Deck;
        }

        /// <summary>这一回合实际出的卡 id。取不到返回 null。</summary>
        public static string PickCard(EnemySpec spec, CombatantState enemy, int turn)
        {
            List<string> deck = DeckFor(spec, enemy);
            if (deck == null || deck.Count == 0) return null;

            int index = EnemyIntentPreview.ActionIndex(turn, deck.Count);
            if (index < 0) return null;

            return deck[index];
        }
    }

    public static class EnemyIntentPreview
    {
        /// <summary>
        /// 牌组下标。**这是"预告"与"实际出手"之间唯一的约定**，两边都只能走这里。
        ///
        /// 【为什么要处理 turn &lt;= 0】`(turn-1) % count` 在 turn=0 时是 -1，
        /// 直接拿去做数组下标会抛 IndexOutOfRange。正常流程 Turn 从 1 起，
        /// 但探针与测试会直接写 Turn，把负数变成"从最后一张开始"比崩掉好。
        /// </summary>
        public static int ActionIndex(int turn, int deckCount)
        {
            if (deckCount <= 0) return -1;

            int i = (turn - 1) % deckCount;
            if (i < 0) i += deckCount;
            return i;
        }

        public static EnemyIntent Preview(CombatState state, CombatantState enemy, EnemySpec spec, ICardLibrary library)
        {
            if (state == null || enemy == null || library == null) return EnemyIntent.None;
            if (enemy.IsDead || enemy.IsPlayer) return EnemyIntent.None;
            List<string> deck = EnemyActionPicker.DeckFor(spec, enemy);
            if (deck == null || deck.Count == 0) return EnemyIntent.None;

            int index = ActionIndex(state.Turn, deck.Count);
            if (index < 0) return EnemyIntent.None;

            string cardId = deck[index];
            CardSpec card;
            if (!library.TryGet(cardId, out card)) return EnemyIntent.None;

            EnemyIntent intent = new EnemyIntent
            {
                Exists = true,
                CardId = cardId,
                CardName = card.DisplayName,
            };

            IReadOnlyList<EffectSpec> effects = card.Effects;
            for (int i = 0; i < effects.Count; i++)
            {
                EffectSpec e = effects[i];

                switch (e.Kind)
                {
                    case EffectKind.Damage:
                        intent.Damage += DamageMath.PreviewAmount(e.Magnitude, enemy, state.Player);
                        intent.Hits++;
                        break;

                    case EffectKind.Block:
                        intent.Block += e.Magnitude;
                        break;

                    // 【S33】按护甲算的伤害也要进预告，否则玩家看到的是"这回合它不攻击"，
                    // 然后被砸 9+ 点 —— 预告与实际不符比不预告更糟。
                    // 用当前护甲估算（护甲在它自己回合开始时会保留，预告就是那一刻的事实）。
                    case EffectKind.DamageFromBlock:
                    {
                        int half = enemy.Block / 2;
                        int amount = half > e.Magnitude ? half : e.Magnitude;
                        intent.Damage += DamageMath.PreviewAmount(amount, enemy, state.Player);
                        intent.Hits++;
                        break;
                    }

                    case EffectKind.ApplyStatus:
                        intent.Debuffs.Add(new StatusStack(e.Status, e.Magnitude));
                        break;
                }
            }

            return intent;
        }
    }
}
