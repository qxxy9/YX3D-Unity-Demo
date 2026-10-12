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

        public EnemySpec(string id, string displayName, int hp, List<string> deck)
        {
            Id = id;
            DisplayName = displayName;
            Hp = hp;
            Deck = deck ?? new List<string>();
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
