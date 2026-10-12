// L1 逻辑层 · 战斗运行时状态（纯 C#）
//
// 【本类只做三件事】持有数据 / 提供"给定操作算出状态怎么变"的原子操作 / 发事件。
// 【本类刻意不做的事】不做流程编排（那是 L3 的 TurnPhaseMachine）、不碰动画（L4）、
//                     不判断输入（L5）。所以这里找不到"回合循环"——循环由驱动者决定。
//
// 依据：架构设计.md Q1 —— CombatManager(门面+数据所有者) vs TurnPhaseMachine(编排者) 职责分离；
//       "不要用一个巨型 Manager + switch"。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public sealed class CombatState
    {
        // ——— 静态配置 ———
        public readonly string EncounterId;
        public readonly int HandSize;
        public readonly int EnergyPerTurn;

        // ——— 参战者 ———
        public readonly CombatantState Player;
        public readonly List<CombatantState> Enemies = new List<CombatantState>();

        // ——— 牌堆 ———
        public readonly List<CardInstance> DrawPile = new List<CardInstance>();
        public readonly List<CardInstance> Hand = new List<CardInstance>();
        public readonly List<CardInstance> DiscardPile = new List<CardInstance>();

        // ——— 回合状态 ———
        public int Turn;
        public int Energy;
        public int StartingPlayerHp;
        public bool PlayerTurnActive;

        public readonly Rng Rng;

        public CombatOutcome Outcome { get; private set; }

        private int _nextUid = 1;

        public CombatState(EncounterSpec spec, ICardLibrary library, Rng rng, int energyPerTurn)
        {
            EncounterId = spec.Id;
            HandSize = spec.HandSize > 0 ? spec.HandSize : 5;
            EnergyPerTurn = energyPerTurn;
            Rng = rng;
            Outcome = CombatOutcome.Ongoing;

            Player = new CombatantState("player", "玩家", true, spec.PlayerMaxHp);
            StartingPlayerHp = Player.Hp;

            for (int i = 0; i < spec.Enemies.Count; i++)
            {
                EnemySpec e = spec.Enemies[i];
                Enemies.Add(new CombatantState(e.Id, e.DisplayName, false, e.Hp));
            }

            // 实例化牌组：同一张 DefId 出现多次就产生多个 Uid
            for (int i = 0; i < spec.PlayerDeck.Count; i++)
            {
                string defId = spec.PlayerDeck[i];
                if (!library.TryGet(defId, out CardSpec _spec))
                {
                    throw new KeyNotFoundException("牌组引用了不存在的卡牌 id：" + defId);
                }
                DrawPile.Add(new CardInstance(NextUid(), defId));
            }
        }

        public int NextUid() { return _nextUid++; }

        public List<CombatantState> LivingEnemies()
        {
            List<CombatantState> list = new List<CombatantState>();
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (Enemies[i].IsAlive) list.Add(Enemies[i]);
            }
            return list;
        }

        public CombatantState FirstLivingEnemy()
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (Enemies[i].IsAlive) return Enemies[i];
            }
            return null;
        }

        public CardInstance FindInHand(int uid)
        {
            for (int i = 0; i < Hand.Count; i++)
            {
                if (Hand[i].Uid == uid) return Hand[i];
            }
            return null;
        }

        // ————————————————————————————————————————————————
        //  原子操作 —— 由驱动者（L3 阶段机 或 headless 脚本）按顺序调用
        // ————————————————————————————————————————————————

        /// <summary>开战：洗牌 + 发 CombatStartedEvent。之后必须调 BeginPlayerTurn。</summary>
        public void BeginCombat(EventSink sink)
        {
            Rng.Shuffle(DrawPile);
            sink.Emit(new CombatStartedEvent(EncounterId, Player.Id, Player.MaxHp, Enemies.Count));
        }

        /// <summary>玩家回合开始：回合数 +1、能量回满、护甲清零、抽满手牌。</summary>
        public void BeginPlayerTurn(EventSink sink)
        {
            Turn++;
            Energy = EnergyPerTurn;
            PlayerTurnActive = true;
            Player.Block = 0;   // 护甲只在"自己回合内"有效，回合开始清零
            sink.Emit(new TurnStartedEvent(Turn, Player.Id));
            if (Hand.Count < HandSize) Draw(sink, HandSize - Hand.Count);
        }

        public void EndPlayerTurn(EventSink sink)
        {
            PlayerTurnActive = false;
            sink.Emit(new TurnEndedEvent(Turn, Player.Id));
            DiscardHand();
        }

        /// <summary>所有敌人依次行动（最小闭环：每个敌人循环打自己牌组里的下一张）。</summary>
        public void RunEnemyTurn(EventSink sink, CardResolver resolver, ICardLibrary library)
        {
            sink.Emit(new TurnStartedEvent(Turn, "enemies"));

            List<CombatantState> alive = LivingEnemies();
            for (int i = 0; i < alive.Count; i++)
            {
                CombatantState enemy = alive[i];
                if (enemy.IsDead) continue;

                EnemySpec spec = FindEnemySpec(enemy.Id);
                if (spec == null || spec.Deck.Count == 0) continue;

                // 敌人行动按回合数轮转取卡，保证可复现
                string cardId = spec.Deck[(Turn - 1) % spec.Deck.Count];
                CardSpec cardSpec;
                if (!library.TryGet(cardId, out cardSpec)) continue;

                resolver.ResolveEnemyAction(sink, enemy, cardSpec, Player);
                CheckDeaths(sink);
                if (Player.IsDead) break;
            }

            sink.Emit(new TurnEndedEvent(Turn, "enemies"));
        }

        /// <summary>
        /// 回合结束：敌人护甲清零、状态层数衰减。放在阶段机 Cleanup 里调。
        /// 注意玩家护甲不在这里清 —— 玩家护甲的生命周期是"到自己的下个回合开始"，
        /// 由 BeginPlayerTurn 负责。写在这里会让护甲少挡一次敌人攻击。
        /// </summary>
        public void Cleanup(EventSink sink)
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                CombatantState e = Enemies[i];
                e.Block = 0;
                DecayStatus(e);
            }

            DecayStatus(Player);
            CheckDeaths(sink);
        }

        private readonly HashSet<string> _announcedDeaths = new HashSet<string>();

        /// <summary>
        /// 把"本回合刚死的敌人"转成 EnemyDiedEvent。幂等：同一个 id 只发一次。
        /// 之所以单独抽出来，是因为死亡可能由伤害、DoT、主动检查等多种途径触发，
        /// 散在各处判断早晚会漏。
        /// </summary>
        public void CheckDeaths(EventSink sink)
        {
            if (sink == null) return;
            for (int i = 0; i < Enemies.Count; i++)
            {
                CombatantState e = Enemies[i];
                if (e.IsDead && _announcedDeaths.Add(e.Id))
                {
                    sink.Emit(new EnemyDiedEvent(e.Id));
                }
            }
        }

        /// <summary>判定胜负并写入 Outcome。返回是否已结束。</summary>
        public bool EvaluateOutcome(EventSink sink)
        {
            if (Outcome != CombatOutcome.Ongoing) return true;

            if (Player.IsDead)
            {
                Outcome = CombatOutcome.Defeat;
            }
            else if (LivingEnemies().Count == 0)
            {
                Outcome = CombatOutcome.Victory;
            }
            else
            {
                return false;
            }

            sink.Emit(new CombatEndedEvent(Outcome, Turn, Player.Hp));
            return true;
        }

        // ————————————————————————————————————————————————
        //  抽牌 / 弃牌
        // ————————————————————————————————————————————————

        public void Draw(EventSink sink, int count)
        {
            int drawn = 0;
            for (int i = 0; i < count; i++)
            {
                if (Hand.Count >= HandSize + 5) break;   // 手牌上限保护，防无限抽
                if (DrawPile.Count == 0)
                {
                    if (DiscardPile.Count == 0) break;
                    ReshuffleDiscardIntoDraw();
                }
                int last = DrawPile.Count - 1;
                Hand.Add(DrawPile[last]);
                DrawPile.RemoveAt(last);
                drawn++;
            }
            if (drawn > 0) sink.Emit(new CardsDrawnEvent(Player.Id, drawn));
        }

        public void DiscardHand()
        {
            for (int i = 0; i < Hand.Count; i++) DiscardPile.Add(Hand[i]);
            Hand.Clear();
        }

        public void MoveToDiscard(CardInstance card)
        {
            Hand.Remove(card);
            DiscardPile.Add(card);
        }

        private void ReshuffleDiscardIntoDraw()
        {
            DrawPile.AddRange(DiscardPile);
            DiscardPile.Clear();
            Rng.Shuffle(DrawPile);
        }

        /// <summary>把一张已存在的卡加入手牌（升级/获得时用）。</summary>
        public void AddToHand(CardInstance card)
        {
            Hand.Add(card);
        }

        // ————————————————————————————————————————————————

        private readonly List<EnemySpec> _enemySpecs = new List<EnemySpec>();

        /// <summary>由 CombatFactory 注入，供 RunEnemyTurn 反查敌人牌组。</summary>
        public void SetEnemySpecs(List<EnemySpec> specs)
        {
            _enemySpecs.Clear();
            if (specs != null) _enemySpecs.AddRange(specs);
        }

        private EnemySpec FindEnemySpec(string id)
        {
            for (int i = 0; i < _enemySpecs.Count; i++)
            {
                if (_enemySpecs[i].Id == id) return _enemySpecs[i];
            }
            return null;
        }

        /// <summary>每回合结束衰减一层（最小闭环用"层数-1"这种最简模型）。</summary>
        private static void DecayStatus(CombatantState c)
        {
            if (c.Vulnerable > 0) c.Vulnerable--;
            if (c.Weak > 0) c.Weak--;
        }

        public static string OutcomeText(CombatOutcome outcome)
        {
            switch (outcome)
            {
                case CombatOutcome.Victory: return "victory";
                case CombatOutcome.Defeat: return "defeat";
                default: return "ongoing";
            }
        }
    }
}
