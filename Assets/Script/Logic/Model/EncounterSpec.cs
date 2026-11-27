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

        public EncounterSpec(string id, int playerMaxHp, int handSize,
                             List<string> playerDeck, List<EnemySpec> enemies)
        {
            Id = id;
            PlayerMaxHp = playerMaxHp;
            HandSize = handSize;
            PlayerDeck = playerDeck ?? new List<string>();
            Enemies = enemies ?? new List<EnemySpec>();
        }
    }
}
