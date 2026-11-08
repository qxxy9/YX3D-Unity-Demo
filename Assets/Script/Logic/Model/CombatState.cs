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

        /// <summary>
        /// 伤害结算服务。回合边界要它来结算"延迟伤害"这类到期债务（见 StatusRuntime）。
        /// 【为什么是必填】空值兜底会让延迟伤害静默不结算 —— 记了账却永不扣，
        /// 表现是"这个角色的被动好像没生效"，而日志里什么都没有。
        /// </summary>
        public readonly IDamageService Damage;

        public CombatOutcome Outcome { get; private set; }

        private int _nextUid = 1;

        /// <summary>
        /// 造一场战斗。
        /// <paramref name="deckOverride"/> 不为 null 时用它当玩家牌组。
        ///
        /// 【为什么需要这个参数 —— S4 补】
        /// EncounterSpec.PlayerDeck 是"遭遇自带的牌组"，而玩家真正的牌组是 RunContext.Deck
        /// （休息处的「升级」改的就是它）。两者若不打通，"升级一张牌"在下一场战斗里根本看不见 ——
        /// 数据改了、界面也提示了，但打起来还是老样子，属于最难自查的那类 bug。
        /// 这里让局内牌组优先，遭遇牌组只作为"没传时的默认值"。
        ///
        /// 【handSizeOverride 是 S24 补的 —— 它修的是一个"死字段"】
        /// 在此之前 `RunContext.HandSize` 存在、宿主也写了，但**没有任何地方读它**：
        /// 手牌上限一直来自 EncounterSpec。于是"手牌 +1 的遗物"写不出来，
        /// 而改了 Run.HandSize 看不到效果也不报错。现在沿用 deckOverride 的同一套优先级：
        /// 局内（派生自遗物）> 遭遇默认 > 5。
        ///
        /// 【maxHpOverride 同一条优先级】"最大生命 +12"的遗物若不算进这里，
        /// 战斗里看到的仍是遭遇写的 60 —— 遗物只改了局内那一份，两处对不上。
        /// </summary>
        public CombatState(EncounterSpec spec, ICardLibrary library, Rng rng, int energyPerTurn,
                           IDamageService damage, IList<string> deckOverride = null,
                           int handSizeOverride = 0, int maxHpOverride = 0)
        {
            EncounterId = spec.Id;
            HandSize = handSizeOverride > 0
                ? handSizeOverride
                : (spec.HandSize > 0 ? spec.HandSize : 5);
            EnergyPerTurn = energyPerTurn;
            Rng = rng;
            Damage = damage;
            Outcome = CombatOutcome.Ongoing;

            int maxHp = maxHpOverride > 0 ? maxHpOverride : spec.PlayerMaxHp;
            Player = new CombatantState("player", null, "玩家", true, maxHp);
            StartingPlayerHp = Player.Hp;

            BuildEnemies(spec.Enemies);

            // 实例化牌组：同一张 DefId 出现多次就产生多个 Uid
            List<string> deck = deckOverride != null ? new List<string>(deckOverride) : spec.PlayerDeck;

            for (int i = 0; i < deck.Count; i++)
            {
                string defId = deck[i];
                if (!library.TryGet(defId, out CardSpec _spec))
                {
                    throw new KeyNotFoundException("牌组引用了不存在的卡牌 id：" + defId);
                }
                DrawPile.Add(new CardInstance(NextUid(), defId));
            }
        }

        /// <summary>
        /// 按遭遇里的敌人列表建参战者，并给每只生成**唯一**的实例 id。
        ///
        /// 【2026-10-14 修：原先这里直接拿种类 id 当参战者 id】
        ///     Enemies.Add(new CombatantState(e.Id, e.DisplayName, false, e.Hp));
        /// 于是一写两串相同的敌人 id（同种多敌）就撞号，而且是**静默**地撞：
        /// 死亡事件少发、单体牌点到第二只却打第一只、AOE 的第二条伤害事件被去重吃掉。
        /// 详见 CombatantState.SpecId 的说明。
        ///
        /// 现在的规则：实例 id = `&lt;种类id&gt;#&lt;该种类第几只&gt;`（从 1 起）。
        /// 用"第几只"而不是"第几个位置"，是为了避免误导 ——
        /// 遭遇 [黏液怪, 孢子兽, 黏液怪] 应该得到 slime#1 / spore#1 / slime#2，
        /// 而不是 slime#1 / spore#2 / slime#3（后者会让人以为场上有 3 只黏液怪）。
        /// </summary>
        private void BuildEnemies(List<EnemySpec> enemies)
        {
            // 先数一遍每种出现几只 —— 只为了决定"显示名要不要带序号"
            Dictionary<string, int> speciesTotal = new Dictionary<string, int>();
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemySpec e = enemies[i];
                if (e == null || string.IsNullOrEmpty(e.Id)) continue;

                int n;
                speciesTotal.TryGetValue(e.Id, out n);
                speciesTotal[e.Id] = n + 1;
            }

            for (int i = 0; i < enemies.Count; i++)
            {
                EnemySpec e = enemies[i];
                if (e == null) continue;

                // 序号 = 已经建好的同种数量 + 1（n 很小，线性数一遍就够，不必再开一个表）
                int ordinal = 1;
                for (int k = 0; k < Enemies.Count; k++)
                {
                    if (Enemies[k].SpecId == e.Id) ordinal++;
                }

                // 显示名只在**同种多于一只**时带序号。
                // 序号是为了消歧，不重复就不需要 —— 所以单敌仍是干净的"黏液怪"。
                int total;
                speciesTotal.TryGetValue(e.Id, out total);
                string display = total > 1 ? e.DisplayName + " " + ordinal : e.DisplayName;

                Enemies.Add(new CombatantState(
                    CombatantState.MakeInstanceId(e.Id, ordinal), e.Id, display, false, e.Hp));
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

        /// <summary>
        /// 开战：洗牌 + 发 CombatStartedEvent。之后必须调 BeginPlayerTurn。
        ///
        /// 【战斗钩子为什么不在这里跑】`BeginPlayerTurn` 会把玩家护甲清零（护甲是"本回合的保护"），
        /// 所以"战斗开始获得 6 护甲"若在这里加，会在同一帧被清掉 —— 跑了、没留下、不报错。
        /// 钩子的调用点因此放在第一回合的 BeginPlayerTurn 里（清甲之后、抽牌之前）。
        /// </summary>
        public void BeginCombat(EventSink sink)
        {
            Rng.Shuffle(DrawPile);
            sink.Emit(new CombatStartedEvent(EncounterId, Player.Id, Player.MaxHp, Enemies.Count));
        }

        // ——— 战斗钩子（遗物用）———
        //
        // 【实例来源】CombatLoadout 每场新建一批，由 CombatMode 装进来。
        // 绝不复用上一场的实例 —— 钩子里几乎一定有计数器（"本场第一次受伤时"），
        // 复用会表现为"上一场触发过，这场再也不触发"，而且不报错（11 号文档 §3.3）。
        private readonly List<ICombatHook> _combatHooks = new List<ICombatHook>();
        private bool _combatHooksRan;

        public void SetCombatHooks(IList<ICombatHook> hooks)
        {
            _combatHooks.Clear();
            _combatHooksRan = false;
            if (hooks == null) return;
            for (int i = 0; i < hooks.Count; i++)
            {
                if (hooks[i] != null) _combatHooks.Add(hooks[i]);
            }
        }

        /// <summary>本场是否已经跑过战斗钩子（场景 W 的 W5/W10 用它证"只跑一次"）。</summary>
        public bool CombatHooksRan { get { return _combatHooksRan; } }

        /// <summary>
        /// 玩家回合开始：回合数 +1、能量回满、护甲清零、跑状态钩子、跑战斗钩子、抽满手牌。
        ///
        /// 【顺序是有讲究的】
        /// ① 先清护甲 —— 护甲是"本回合的保护"，不是"上一回合欠账的抵押"。
        /// ② 再跑状态钩子 —— 延迟伤害在这里到期。它必须在清甲之后：
        ///    否则玩家可以用上一轮剩的护甲顶掉上一轮的延迟伤害，等于这条机制不存在。
        /// ③ 然后跑战斗钩子（**只第一回合跑一次**）—— 必须在清甲之后，
        ///    否则"战斗开始给护甲"会被同一帧清掉；必须在抽牌之前，"多抽一张"才影响第一手牌。
        /// ④ 最后抽牌 —— 抽到的牌不该影响本回合刚开始的结算。
        /// </summary>
        public void BeginPlayerTurn(EventSink sink)
        {
            Turn++;
            Energy = EnergyPerTurn;
            PlayerTurnActive = true;
            Player.Block = 0;   // 护甲只在"自己回合内"有效，回合开始清零
            sink.Emit(new TurnStartedEvent(Turn, Player.Id));
            StatusRuntime.OnTurnStart(this, sink, Player, Damage);
            RunCombatHooksOnce(sink);
            if (Hand.Count < HandSize) Draw(sink, HandSize - Hand.Count);
        }

        /// <summary>
        /// 战斗钩子本场只跑一次，且只在第一回合。
        /// 用标志位而不是"Turn == 1"判断：Turn 可能被外部改（测试里直接写 Turn），
        /// 标志位只认"我跑过了"，不依赖别的字段是否被人动过。
        /// </summary>
        private void RunCombatHooksOnce(EventSink sink)
        {
            if (_combatHooksRan) return;
            _combatHooksRan = true;

            for (int i = 0; i < _combatHooks.Count; i++)
            {
                _combatHooks[i].OnCombatBegin(this, sink);
            }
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

                // 敌人自己的回合开始：延迟伤害到期（敌人的账也在它自己行动前结）。
                // 必须在"它出手"之前 —— 一个已经该倒下的敌人不该再打你一下。
                StatusRuntime.OnTurnStart(this, sink, enemy, Damage);
                CheckDeaths(sink);
                if (enemy.IsDead) continue;

                // 【必须用 SpecId 反查】敌人牌组挂在"种类"上，而 enemy.Id 是实例 id。
                // 用实例 id 去查永远查不到（slime#1 不在种类表里）—— 那会让敌人**全部不出手**，
                // 而且是静默的：没有报错，只是每回合什么都不发生。
                EnemySpec spec = FindEnemySpec(enemy.SpecId);
                if (spec == null || spec.Deck.Count == 0) continue;

                // 敌人行动按回合数轮转取卡，保证可复现。
                // 下标算法走 EnemyIntentPreview.ActionIndex —— 意图预告读的是同一处，
                // 两边各写一遍 `(Turn-1)%Count` 的话，某天改轮转规则会让"预告的牌"与"真打的牌"分家。
                string cardId = spec.Deck[EnemyIntentPreview.ActionIndex(Turn, spec.Deck.Count)];
                CardSpec cardSpec;
                if (!library.TryGet(cardId, out cardSpec)) continue;

                resolver.ResolveEnemyAction(sink, enemy, cardSpec, Player);
                CheckDeaths(sink);
                if (Player.IsDead) break;
            }

            sink.Emit(new TurnEndedEvent(Turn, "enemies"));
        }

        /// <summary>
        /// 回合结束：敌人护甲清零、状态按表衰减。放在阶段机 Cleanup 里调。
        /// 注意玩家护甲不在这里清 —— 玩家护甲的生命周期是"到自己的下个回合开始"，
        /// 由 BeginPlayerTurn 负责。写在这里会让护甲少挡一次敌人攻击。
        ///
        /// 【衰减规则从哪来】2026-10-18 起全部来自 StatusCatalog 表项（Decay 字段），
        /// 这里不再有"哪个状态减一层"的知识 —— 加一种带计时的状态不用回来改这段。
        /// </summary>
        public void Cleanup(EventSink sink)
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                CombatantState e = Enemies[i];
                e.Block = 0;
                StatusRuntime.OnRoundEnd(this, sink, e);
            }

            StatusRuntime.OnRoundEnd(this, sink, Player);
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

        /// <summary>
        /// 按**种类 id**反查敌人牌组（不是实例 id —— 见调用处的说明）。
        /// 两只同种敌人会查到同一份 EnemySpec，这是对的：它们本来就是同一种。
        /// </summary>
        private EnemySpec FindEnemySpec(string specId)
        {
            if (string.IsNullOrEmpty(specId)) return null;
            for (int i = 0; i < _enemySpecs.Count; i++)
            {
                if (_enemySpecs[i].Id == specId) return _enemySpecs[i];
            }
            return null;
        }

        /// <summary>
        /// 这只敌人**这回合**会做什么（给意图 UI 用）。查不到就返回 `None`，不抛 ——
        /// 死了的敌人、没有牌组的敌人都是正常状态，不该让 UI 崩掉。
        ///
        /// 【为什么是 CombatState 上的方法】牌组挂在种类表（私有），
        /// 外部要拿只能通过这里 —— 于是"意图从哪来"只有一个入口。
        /// </summary>
        public EnemyIntent PreviewIntent(CombatantState enemy, ICardLibrary library)
        {
            if (enemy == null) return EnemyIntent.None;
            return EnemyIntentPreview.Preview(this, enemy, FindEnemySpec(enemy.SpecId), library);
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
