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

        /// <summary>
        /// 本场已离场的牌（能力牌 / 消耗牌）。**刻意不是"牌堆"** ——
        /// 它不参与抽牌、不参与 ReshuffleDiscardIntoDraw，只做"这场发生过什么"的记录
        /// 和查看面板的一页。名字仍叫 Pile 是为了和 DrawPile/DiscardPile 读起来一致。
        /// </summary>
        public readonly List<CardInstance> ExhaustPile = new List<CardInstance>();

        // ——— 回合状态 ———
        public int Turn;

        /// <summary>
        /// 本回合玩家**主动**弃掉的牌数（S103）。
        ///
        /// 【口径】只由 <see cref="MoveToDiscard"/> 累加（选牌弃、弃一张都算），
        /// 不包括 <see cref="DiscardHand"/>（回合结束整手清掉）。理由见那张牌的说明。
        ///
        /// 【为什么放在 CombatState 而不是 CardSpec 侧】它是"这一场、这一回合"的状态，
        /// 必须跟着战斗走；写在卡上就得每张牌自己记，重复十几次还会漏清零。
        /// </summary>
        public int DiscardsThisTurn;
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

            BuildEnemies(spec.Enemies, spec.EnemyHpScale);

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
        private void BuildEnemies(List<EnemySpec> enemies, float hpScale)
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

                // 【血量倍率】多敌遭遇按 EncounterSpec.EnemyHpScale 打折（S126）。
                // 单挑/精英/boss 的倍率都是 1，所以它们的数值一个都没变 ——
                // 只有"双敌/三敌"这种数量劣势的遭遇才动。
                int hp = e.Hp;
                if (hpScale != 1f && hpScale > 0f)
                {
                    hp = (int)System.Math.Round(e.Hp * (double)hpScale);
                    if (hp < 1) hp = 1;
                }

                Enemies.Add(new CombatantState(
                    CombatantState.MakeInstanceId(e.Id, ordinal), e.Id, display, false, hp));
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
            // 每场战斗都是全新的消耗记录。CombatState 一般是每场新建的，
            // 但这一行让"复用同一个 state 打第二场"也不会带上一场的账。
            ExhaustPile.Clear();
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

        /// <summary>玩家回合结束的钩子（S92）。与 _combatHooks 同理：每场新建、绝不复用。</summary>
        private readonly List<ITurnEndHook> _turnEndHooks = new List<ITurnEndHook>();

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

            // 计数器必须在这里清零，而不是在回合结束 —— 回合结束时弃牌堆还会被扫一遍，
            // 清在那里会让"上回合弃的牌"漏进这一回合。
            DiscardsThisTurn = 0;

            Energy = EnergyPerTurn;
            PlayerTurnActive = true;
            Player.Block = 0;   // 护甲只在"自己回合内"有效，回合开始清零
            sink.Emit(new TurnStartedEvent(Turn, Player.Id));
            StatusRuntime.OnTurnStart(this, sink, Player, Damage);
            if (Hand.Count < HandSize) Draw(sink, HandSize - Hand.Count);

            // 【★ 战斗钩子必须排在"补满手牌"之后】
            // 否则"战斗开始抽 N 张"会被补牌逻辑吃掉：先抽 2 张（手牌 2），
            // 再补 3 张补到上限 5 —— 净效果为 0，遗物写了等于没写。
            // 护甲类钩子（铁环）放在这里也正确：此刻甲刚被清空，正是"开场护甲"该加的时机。
            RunCombatHooksOnce(sink);

            // 【S132】延迟伤害就挂在上面的 OnTurnStart 上 —— 它可能把玩家打死。
            // 这里立刻判一次，否则玩家会带着 0 血拿到手牌和能量：
            // 界面上能出牌、能点「结束回合」，等于对一个已经死了的人开放操作。
            //
            // 【为什么放在 Logic 层而不是只在 CombatManager 包一层】
            // 放在这里，任何调用方（包括 headless 测试直接调 CombatState）都覆盖到；
            // 只包在编排层的话，测试走另一条路，永远测不出这个 bug —— CN9 第一次就栽在这。
            EvaluateOutcome(sink);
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

            // 【S92：回合结束钩子】放在发事件与弃手牌**之后** ——
            // 它们是"这一轮已经结束"的追加结算，先让 TurnEnded 与弃牌把状态收干净，
            // 再让遗物往这个干净的状态上加（"回合结束叠力量"要叠到下一回合去）。
            RunTurnEndHooks(sink);

            // 锐气（S125）：只在本回合有效的伤害加成，回合结束后归零。
            // 放在遗物钩子之后 —— 回合结束结算的伤害（如果有）仍然吃得到它。
            StatusRuntime.OnPlayerTurnEnd(this, sink, Player);
        }

        /// <summary>
        /// 玩家回合结束的遗物钩子（S92）。
        ///
        /// 【为什么不复用 _combatHooks】那是"战斗开始只跑一次"的时机，
        /// 合并会需要 if (是不是第一回合) —— 两条时机本来就不该长成同一个接口（见 ITurnEndHook）。
        /// </summary>
        private void RunTurnEndHooks(EventSink sink)
        {
            for (int i = 0; i < _turnEndHooks.Count; i++)
            {
                _turnEndHooks[i].OnTurnEnd(this, sink);
            }
        }

        /// <summary>装这一场的回合结束钩子（每场新建，见 CombatLoadout）。</summary>
        public void SetTurnEndHooks(IList<ITurnEndHook> hooks)
        {
            _turnEndHooks.Clear();
            if (hooks == null) return;
            for (int i = 0; i < hooks.Count; i++)
            {
                if (hooks[i] != null) _turnEndHooks.Add(hooks[i]);
            }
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

                // 【S86】新回合开始，旧护甲作废 —— 和玩家在 BeginPlayerTurn 清甲对称。
                // 必须在 OnTurnStart 之前：加固（Fortify）之类的钩子要在清完之后才加。
                enemy.Block = 0;

                // 敌人自己的回合开始：延迟伤害到期（敌人的账也在它自己行动前结）。
                // 必须在"它出手"之前 —— 一个已经该倒下的敌人不该再打你一下。
                StatusRuntime.OnTurnStart(this, sink, enemy, Damage);
                CheckDeaths(sink);
                if (enemy.IsDead) continue;

                // 【必须用 SpecId 反查】敌人牌组挂在"种类"上，而 enemy.Id 是实例 id。
                // 用实例 id 去查永远查不到（slime#1 不在种类表里）—— 那会让敌人**全部不出手**，
                // 而且是静默的：没有报错，只是每回合什么都不发生。
                EnemySpec spec = FindEnemySpec(enemy.SpecId);
                if (spec == null) continue;

                // 敌人行动按回合数轮转取卡，保证可复现。
                // 下标算法走 EnemyIntentPreview.ActionIndex —— 意图预告读的是同一处，
                // 两边各写一遍 `(Turn-1)%Count` 的话，某天改轮转规则会让"预告的牌"与"真打的牌"分家。
                // 选招走 EnemyActionPicker（唯一入口）：它同时考虑"血量阈值换表"。
                // 意图预告读的是同一处，所以预告与实际不会分家。
                string cardId = EnemyActionPicker.PickCard(spec, enemy, Turn);
                if (string.IsNullOrEmpty(cardId)) continue;

                CardSpec cardSpec;
                if (!library.TryGet(cardId, out cardSpec)) continue;

                resolver.ResolveEnemyAction(sink, enemy, cardSpec, Player);
                CheckDeaths(sink);
                if (Player.IsDead) break;
            }

            sink.Emit(new TurnEndedEvent(Turn, "enemies"));
        }

        /// <summary>
        /// 回合结束：状态按表衰减、判死。放在阶段机 Cleanup 里调。
        ///
        /// 【★ S86：敌人护甲不在这里清了】
        /// 这里在阶段序列里紧跟在**敌人回合**之后（CombatStart → TurnStart → PlayerAction
        /// → TurnEnd → EnemyTurn → **Cleanup** → 回到 TurnStart）。所以"在这里清敌人护甲"
        /// 等于：敌人这回合刚给自己叠的甲，下一帧就被抹掉 —— 玩家一次也看不到，
        /// 攻击也从来没被那层甲挡过。表现就是用户报的"意图上有护甲图标，但敌人身上没有甲"。
        ///
        /// 现在敌人护甲在**自己回合开始时**清（RunEnemyTurn 里），和玩家护甲在
        /// BeginPlayerTurn 清零是对称的：护甲的有效期是"到自己的下个回合开始"。
        /// 于是敌人在它回合叠的甲，会完整地活过玩家的整个回合。
        ///
        /// 【衰减规则从哪来】2026-10-18 起全部来自 StatusCatalog 表项（Decay 字段），
        /// 这里不再有"哪个状态减一层"的知识 —— 加一种带计时的状态不用回来改这段。
        /// </summary>
        public void Cleanup(EventSink sink)
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                StatusRuntime.OnRoundEnd(this, sink, Enemies[i]);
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

            // 【S103：只统计"主动弃牌"，回合结束的整手弃置不算】
            // 这张牌（清空弹匣）读的就是这个数：它想奖励"我为了循环主动扔掉的牌"，
            // 而不是"系统在回合末帮我清掉的手牌"。所以 DiscardHand() 里刻意不累加。
            DiscardsThisTurn++;
        }

        /// <summary>
        /// 把一张牌从弃牌堆放到**抽牌堆顶**（S65）——下一次抽牌就会抽到它。
        ///
        /// 【"顶"是哪一个下标】抽牌走 `DrawPile[Count - 1]`（见 Draw），
        /// 所以"顶"在列表**末尾**，放回去用 `Add`。这个约定只在这一处写清楚：
        /// 写在两处（这里一个、Draw 一个）早晚会有一个被改成 `Insert(0, ...)`，
        /// 而那种错不会报错，只会变成"我明明放上去了，下一张却不是它"。
        /// </summary>
        public void PutOnTopOfDrawPile(CardInstance card)
        {
            if (card == null) return;
            DiscardPile.Remove(card);
            DrawPile.Add(card);
        }

        /// <summary>
        /// 打出后本场离场：从手牌移除、记进 ExhaustPile，**不进弃牌堆**。
        ///
        /// 【为什么必须和 MoveToDiscard 分开】进弃牌堆的牌会在抽牌堆空时被洗回来 ——
        /// 能力牌（力量 +2）一旦能被洗回来，就变成"每两回合白拿 2 点力量"，
        /// 那不是一个能力该有的强度；消耗牌同理，一次性的代价会直接消失。
        /// </summary>
        public void ExhaustCard(CardInstance card, EventSink sink)
        {
            Hand.Remove(card);
            ExhaustPile.Add(card);

            if (sink != null)
                sink.Emit(new CardExhaustedEvent(Player.Id, card.DefId, card.Uid));
        }

        private void ReshuffleDiscardIntoDraw()
        {
            DrawPile.AddRange(DiscardPile);
            DiscardPile.Clear();
            Rng.Shuffle(DrawPile);
        }

        /// <summary>
        /// 主动把整个弃牌堆洗进抽牌堆（S65，「倾囊」那张牌用）。
        ///
        /// 【为什么和自动洗牌共用一个实现】规则必须完全一致 ——
        /// 自动洗牌（抽牌堆空时）和主动洗牌（玩家打牌）在玩家眼里就是同一件事，
        /// 两份实现迟早会在"洗不洗"上分叉（比如一份洗、一份只是 Append），
        /// 而那种差别只有"我明明洗了，下一张却不是随机"能看出来。
        /// </summary>
        public void ShuffleDiscardIntoDraw(EventSink sink)
        {
            if (DiscardPile.Count == 0) return;

            int moved = DiscardPile.Count;
            ReshuffleDiscardIntoDraw();

            if (sink != null) sink.Emit(new CardsReshuffledEvent(Player.Id, moved));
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
