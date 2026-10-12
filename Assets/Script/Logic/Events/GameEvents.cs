// L1 逻辑层 · 具体事件（纯 C# readonly struct）
//
// 命名约定：全部以 Event 结尾，方便表现层用 switch/字典派发（表现层允许用 switch，
// 逻辑层禁止 —— 见 上层模式状态机设计.md「enum 只当 key 不写 switch」）。

namespace Yx3d.Logic
{
    public enum CombatOutcome
    {
        Ongoing = 0,
        Victory = 1,
        Defeat = 2,
    }

    public readonly struct CombatStartedEvent : IGameEvent
    {
        public readonly string EncounterId;
        public readonly string PlayerId;
        public readonly int PlayerMaxHp;
        public readonly int EnemyCount;

        public CombatStartedEvent(string encounterId, string playerId, int playerMaxHp, int enemyCount)
        {
            EncounterId = encounterId;
            PlayerId = playerId;
            PlayerMaxHp = playerMaxHp;
            EnemyCount = enemyCount;
        }
    }

    public readonly struct TurnStartedEvent : IGameEvent
    {
        public readonly int Turn;
        public readonly string CombatantId;

        public TurnStartedEvent(int turn, string combatantId)
        {
            Turn = turn;
            CombatantId = combatantId;
        }
    }

    public readonly struct TurnEndedEvent : IGameEvent
    {
        public readonly int Turn;
        public readonly string CombatantId;

        public TurnEndedEvent(int turn, string combatantId)
        {
            Turn = turn;
            CombatantId = combatantId;
        }
    }

    public readonly struct CardPlayedEvent : IGameEvent
    {
        public readonly string SourceId;
        public readonly string CardId;
        public readonly int CardUid;
        public readonly int CostPaid;
        public readonly string TargetId;

        public CardPlayedEvent(string sourceId, string cardId, int cardUid, int costPaid, string targetId)
        {
            SourceId = sourceId;
            CardId = cardId;
            CardUid = cardUid;
            CostPaid = costPaid;
            TargetId = targetId;
        }
    }

    public readonly struct CardsDrawnEvent : IGameEvent
    {
        public readonly string OwnerId;
        public readonly int Count;

        public CardsDrawnEvent(string ownerId, int count)
        {
            OwnerId = ownerId;
            Count = count;
        }
    }

    public readonly struct DamageDealtEvent : IGameEvent
    {
        public readonly string SourceId;
        public readonly string TargetId;
        public readonly int Amount;         // 真正扣到血上的量（护甲吸收后）
        public readonly int BlockAbsorbed;  // 被护甲吃掉的量
        public readonly bool Lethal;

        public DamageDealtEvent(string sourceId, string targetId, int amount, int blockAbsorbed, bool lethal)
        {
            SourceId = sourceId;
            TargetId = targetId;
            Amount = amount;
            BlockAbsorbed = blockAbsorbed;
            Lethal = lethal;
        }
    }

    public readonly struct BlockGainedEvent : IGameEvent
    {
        public readonly string TargetId;
        public readonly int Amount;

        public BlockGainedEvent(string targetId, int amount)
        {
            TargetId = targetId;
            Amount = amount;
        }
    }

    public readonly struct HealedEvent : IGameEvent
    {
        public readonly string TargetId;
        public readonly int Amount;

        public HealedEvent(string targetId, int amount)
        {
            TargetId = targetId;
            Amount = amount;
        }
    }

    public readonly struct StatusAppliedEvent : IGameEvent
    {
        public readonly string TargetId;
        public readonly StatusKind Status;
        public readonly int Stacks;

        public StatusAppliedEvent(string targetId, StatusKind status, int stacks)
        {
            TargetId = targetId;
            Status = status;
            Stacks = stacks;
        }
    }

    public readonly struct EnemyDiedEvent : IGameEvent
    {
        public readonly string CombatantId;

        public EnemyDiedEvent(string combatantId)
        {
            CombatantId = combatantId;
        }
    }

    public readonly struct CombatEndedEvent : IGameEvent
    {
        public readonly CombatOutcome Outcome;
        public readonly int Turns;
        public readonly int PlayerHpRemaining;

        public CombatEndedEvent(CombatOutcome outcome, int turns, int playerHpRemaining)
        {
            Outcome = outcome;
            Turns = turns;
            PlayerHpRemaining = playerHpRemaining;
        }
    }

    // ——— 以下两个事件属于「事件类节点」（休息处 / 宝箱）的卡牌化选择。
    //     放在 L1 而非 L4，是为了让 S4/S5 加事件节点时不必回头改逻辑层。

    public readonly struct ChoiceOfferedEvent : IGameEvent
    {
        public readonly string NodeId;
        public readonly int OptionCount;

        public ChoiceOfferedEvent(string nodeId, int optionCount)
        {
            NodeId = nodeId;
            OptionCount = optionCount;
        }
    }

    public readonly struct ChoiceResolvedEvent : IGameEvent
    {
        public readonly string NodeId;
        public readonly string ChosenCardId;

        public ChoiceResolvedEvent(string nodeId, string chosenCardId)
        {
            NodeId = nodeId;
            ChosenCardId = chosenCardId;
        }
    }
}
