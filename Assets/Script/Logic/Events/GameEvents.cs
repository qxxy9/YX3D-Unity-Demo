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

    /// <summary>弃牌堆被洗回抽牌堆（S65）。Count = 洗了几张。</summary>
    public readonly struct CardsReshuffledEvent : IGameEvent
    {
        public readonly string OwnerId;
        public readonly int Count;

        public CardsReshuffledEvent(string ownerId, int count)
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

    /// <summary>
    /// 一张牌本场离场（能力牌或"消耗"牌）。
    /// 表现层可以据此播"牌烧掉"的效果；现在没人监听，但事件先在，接动画时不用改逻辑层。
    /// </summary>
    public readonly struct CardExhaustedEvent : IGameEvent
    {
        public readonly string PlayerId;
        public readonly string CardDefId;
        public readonly int Uid;

        public CardExhaustedEvent(string playerId, string cardDefId, int uid)
        {
            PlayerId = playerId;
            CardDefId = cardDefId;
            Uid = uid;
        }
    }

    /// <summary>护甲被清空（破甲）。Amount = 被清掉的量，用于界面上"溅掉"的数字。</summary>
    public readonly struct BlockLostEvent : IGameEvent
    {
        public readonly string TargetId;
        public readonly int Amount;

        public BlockLostEvent(string targetId, int amount)
        {
            TargetId = targetId;
            Amount = amount;
        }
    }

    /// <summary>一个负面状态被净化掉。Amount = 清掉的层数。</summary>
    public readonly struct StatusCleansedEvent : IGameEvent
    {
        public readonly string TargetId;
        public readonly StatusKind Status;
        public readonly int Amount;

        public StatusCleansedEvent(string targetId, StatusKind status, int amount)
        {
            TargetId = targetId;
            Status = status;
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

    /// <summary>战斗中某个参战者获得能量（战斗牌效果 GainEnergy）。</summary>
    public readonly struct EnergyGainedEvent : IGameEvent
    {
        public readonly string CombatantId;
        public readonly int Amount;

        public EnergyGainedEvent(string combatantId, int amount)
        {
            CombatantId = combatantId;
            Amount = amount;
        }
    }

    /// <summary>
    /// 牌组里新增了一张牌（战斗奖励；将来的商店购买/事件赠卡也走它）。
    /// DeckSize 是**加入之后**的张数 —— 断言"确实多了一张"不必再去别处查。
    /// </summary>
    public readonly struct CardGainedEvent : IGameEvent
    {
        public readonly string CardId;
        public readonly int DeckSize;

        public CardGainedEvent(string cardId, int deckSize)
        {
            CardId = cardId;
            DeckSize = deckSize;
        }
    }

    /// <summary>
    /// 战斗手牌里新增了一张牌（局内发现）。
    /// 刻意与 CardGainedEvent 分开：那个是"进了牌库、下一场还在"，这个是"只在这一场"。
    /// HandSize 是**加入之后**的张数 —— 断言"确实多了一张"不必再去别处查。
    /// </summary>
    public readonly struct CardAddedToHandEvent : IGameEvent
    {
        public readonly string CardId;
        public readonly int HandSize;

        public CardAddedToHandEvent(string cardId, int handSize)
        {
            CardId = cardId;
            HandSize = handSize;
        }
    }

    /// <summary>牌组里第 DeckIndex 项由 FromId 换成了 ToId。</summary>
    public readonly struct CardUpgradedEvent : IGameEvent
    {
        public readonly int DeckIndex;
        public readonly string FromId;
        public readonly string ToId;

        public CardUpgradedEvent(int deckIndex, string fromId, string toId)
        {
            DeckIndex = deckIndex;
            FromId = fromId;
            ToId = toId;
        }
    }

    /// <summary>
    /// 升级没做成（牌组里没有可升级的牌）。
    /// 单独一个事件而不是"什么都不发"：静默会让玩家以为卡了，也会让回归断言无从下手。
    /// </summary>
    public readonly struct UpgradeDeclinedEvent : IGameEvent
    {
        public readonly string Reason;

        public UpgradeDeclinedEvent(string reason)
        {
            Reason = reason;
        }
    }

    /// <summary>
    /// 获得一件遗物（S25）。
    /// OwnedCount 是**收下之后**的件数 —— 断言"确实多了一件"不必再去别处查。
    ///
    /// 【为什么不复用 CardGainedEvent】那张是牌（有费用、有去向、进牌库），
    /// 遗物是跨整局生效的一件被动。表现层要给它们不同的文案与不同的落点，
    /// 合成一个事件就得在这里加 `if (是个遗物)`，而那正是"enum 只当 key"要避免的。
    /// </summary>
    public readonly struct RelicGainedEvent : IGameEvent
    {
        public readonly string RelicId;
        public readonly int OwnedCount;

        public RelicGainedEvent(string relicId, int ownedCount)
        {
            RelicId = relicId;
            OwnedCount = ownedCount;
        }
    }

    /// <summary>
    /// 这次没掉出遗物（池子已全持有 / 局内没装表）。
    /// 与 UpgradeDeclinedEvent 同一条理由：**不许静默**。
    /// 没有它，"开了一个宝箱但什么都没加"只能靠玩家自己怀疑。
    /// </summary>
    public readonly struct RelicDropDeclinedEvent : IGameEvent
    {
        public readonly string Reason;

        public RelicDropDeclinedEvent(string reason)
        {
            Reason = reason;
        }
    }
}
