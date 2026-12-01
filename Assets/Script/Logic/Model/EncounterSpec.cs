// L1 逻辑层 · 遭遇定义（纯 C#，CardDef/EncounterDef 的纯投影）

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public sealed class EnemySpec
    {
        public string Id;
        public string DisplayName;
        public int Hp;

        /// <summary>敌人的行动卡 id 列表，循环使用（最小闭环：一张"猛击"）。</summary>
        public List<string> Deck;

        // ——— 条件行动（S41）———
        //
        // 【为什么是"血量阈值 + 另一张表"，而不是脚本】
        // 敌人行为现在是**数据驱动**的：一只敌人 = 血量 + 一张按顺序轮转的招式表。
        // 条件分支如果做成脚本，就退回到"每种敌人一个类"，加敌人要写代码、也进不了数据表。
        // 这里只加两个字段，表达力覆盖了绝大多数"Boss 二阶段"式的需求：
        //   血量 ≤ 阈值 → 改用另一张表（同样是顺序轮转）
        //
        // 【为什么不支持"任意条件"】那需要一门小型表达式语言。等真的需要
        // （比如"队友死亡后狂暴""每三回合放大招"）再加，别提前造 DSL。

        /// <summary>血量降到这个百分比（含）时改用 <see cref="EnragedDeck"/>。0 = 不启用。</summary>
        public int EnragedAtHpPercent;

        /// <summary>暴走后的招式表。为空则视为"没有二阶段"。</summary>
        public List<string> EnragedDeck;

        public EnemySpec(string id, string displayName, int hp, List<string> deck)
        {
            Id = id;
            DisplayName = displayName;
            Hp = hp;
            Deck = deck ?? new List<string>();
        }

        /// <summary>带二阶段的敌人：血量降到 enragedAtHpPercent 后改用 enragedDeck。</summary>
        public EnemySpec(string id, string displayName, int hp, List<string> deck,
                         int enragedAtHpPercent, List<string> enragedDeck)
            : this(id, displayName, hp, deck)
        {
            EnragedAtHpPercent = enragedAtHpPercent;
            EnragedDeck = enragedDeck;
        }
    }

    public sealed class EncounterSpec
    {
        public string Id;
        public int PlayerMaxHp;
        public int HandSize;

        /// <summary>玩家本场牌组（CardSpec.Id 列表）。</summary>
        public List<string> PlayerDeck;

        public List<EnemySpec> Enemies;

        /// <summary>
        /// 本场敌人的血量倍率（默认 1，不影响任何现有遭遇）。
        ///
        /// 【为什么需要它】敌人数量是**乘法级**的难度：玩家每回合 3 点能量、清不掉两只，
        /// 但敌方行动次数直接翻倍。实测（初始牌组 ×8 局）：单敌 8/8，双敌 1–3/8，三敌 0/8 ——
        /// 这不是"某个敌人太强"，是"数量"。
        ///
        /// 而同一个 EnemySpec 既出现在单挑里也出现在双敌里，改它的血量会两头一起动。
        /// 所以倍率必须挂在**遭遇**上，而不是敌人上：单挑保持原值，多敌时打折补偿。
        /// </summary>
        public float EnemyHpScale = 1f;

        public EncounterSpec(string id, int playerMaxHp, int handSize,
                             List<string> playerDeck, List<EnemySpec> enemies,
                             float enemyHpScale = 1f)
        {
            Id = id;
            PlayerMaxHp = playerMaxHp;
            HandSize = handSize;
            PlayerDeck = playerDeck ?? new List<string>();
            Enemies = enemies ?? new List<EnemySpec>();
            EnemyHpScale = enemyHpScale > 0f ? enemyHpScale : 1f;
        }
    }
}
