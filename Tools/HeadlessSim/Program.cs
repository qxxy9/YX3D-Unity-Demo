// yx3d 无头战斗验证 —— 验收标准 1 的落地程序
//
// 编译：dotnet build  "E:/unity/yx3d/Tools/HeadlessSim"
// 运行：dotnet run --project "E:/unity/yx3d/Tools/HeadlessSim"
//
// 这个程序完全不依赖 Unity，直接编译 Assets/Script/Logic/** 下的源码。
// 它跑通 = "逻辑层不引用 UnityEngine，能在控制台无头跑完一场最小战斗并输出结果" 被证明。

using System;
using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Headless
{
    public static class Program
    {
        private static int _failed;
        private static int _passed;

        /// <summary>跨场景收集全部事件，供回归断言扫描（例：绝不允许出现"自己打自己"）。</summary>
        private static readonly List<IGameEvent> _allEvents = new List<IGameEvent>();

        public static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            Banner("yx3d · 无头战斗验证");

            ScenarioA_FullBattle();
            ScenarioB_ModifierPipeline();
            ScenarioC_GuardsAndDeterminism();

            Console.WriteLine();
            Console.WriteLine("========================================================");
            Console.WriteLine("  断言：通过 " + _passed + " 项，失败 " + _failed + " 项");
            Console.WriteLine("========================================================");

            return _failed == 0 ? 0 : 1;
        }

        // ══════════════════════════════════════════════════════════
        //  场景 A：跑完一整场最小战斗（主线验收）
        // ══════════════════════════════════════════════════════════
        private static void ScenarioA_FullBattle()
        {
            Banner("场景 A · 打完一整场战斗（玩家 60HP / 7 张牌  vs  黏液怪 24HP）");

            InMemoryCardLibrary lib = FixtureCards.BuildLibrary();
            CombatFactory factory = new CombatFactory(lib);
            CardResolver resolver = factory.CreateResolver();
            CombatState st = factory.Create(FixtureCards.BuildSlimeEncounter(), seed: 20261012, energyPerTurn: 3);

            Console.WriteLine("牌库 " + lib.Count + " 张；战斗 seed=20261012");
            Console.WriteLine();

            int seq = 0;

            EventSink boot = new EventSink();
            st.BeginCombat(boot);
            PrintLog(ref seq, "开战", boot);

            int turnGuard = 0;
            while (st.Outcome == CombatOutcome.Ongoing && turnGuard++ < 30)
            {
                EventSink turnSink = new EventSink();
                st.BeginPlayerTurn(turnSink);
                PrintLog(ref seq, "回合开始", turnSink);

                // 出牌策略：能付得起就打，优先费用最高的攻击牌（重击先于打击）
                int playGuard = 0;
                while (playGuard++ < 20)
                {
                    CardInstance chosen = null;
                    CardSpec chosenSpec = null;
                    int chosenCost = -1;

                    for (int i = 0; i < st.Hand.Count; i++)
                    {
                        CardSpec spec;
                        string reason;
                        if (!resolver.CanPlay(st, st.Hand[i], out spec, out reason)) continue;
                        if (spec.Type != CardType.Attack) continue;

                        int cost = st.Hand[i].EffectiveCost(spec);
                        if (cost > chosenCost)
                        {
                            chosen = st.Hand[i];
                            chosenSpec = spec;
                            chosenCost = cost;
                        }
                    }

                    if (chosen == null) break;

                    EventSink s = resolver.ResolvePlayCard(st, chosen, null);
                    PrintLog(ref seq, "出牌 " + chosenSpec.DisplayName, s);
                    if (s.Count == 0) break;
                }

                if (CheckOutcome(st, ref seq)) break;

                EventSink endSink = new EventSink();
                st.EndPlayerTurn(endSink);
                PrintLog(ref seq, "回合结束", endSink);

                if (CheckOutcome(st, ref seq)) break;

                EventSink enemySink = new EventSink();
                st.RunEnemyTurn(enemySink, resolver, lib);
                PrintLog(ref seq, "敌人回合", enemySink);

                if (CheckOutcome(st, ref seq)) break;

                EventSink cleanSink = new EventSink();
                st.Cleanup(cleanSink);
                PrintLog(ref seq, "清算", cleanSink);
            }

            Console.WriteLine();
            Console.WriteLine("  ▶ 战斗结束：outcome=" + CombatState.OutcomeText(st.Outcome)
                              + "  用时 " + st.Turn + " 回合"
                              + "  玩家剩余 " + st.Player.Hp + "/" + st.Player.MaxHp + " HP"
                              + "  敌人剩余 " + st.LivingEnemies().Count + " 只");

            Assert(st.Outcome == CombatOutcome.Victory, "A1 战斗应判定为胜利");
            Assert(st.Turn <= 5, "A2 24 血敌人在 5 回合内应能解决（实际 " + st.Turn + " 回合）");
            Assert(seq > 10, "A3 应产出足够多的事件（实际 " + seq + " 个）");

            // ——— 回归断言：第一版 headless 就是靠这两条抓到了"无目标攻击牌回退成打自己"的 bug ———
            int selfHits = 0;
            int enemyHitsOnPlayer = 0;
            int playsAfterEnemyDeath = 0;
            bool enemyDead = false;
            for (int i = 0; i < _allEvents.Count; i++)
            {
                if (_allEvents[i] is DamageDealtEvent d)
                {
                    if (d.SourceId == d.TargetId) selfHits++;
                    if (d.SourceId == "slime" && d.TargetId == "player") enemyHitsOnPlayer++;
                }
                if (_allEvents[i] is EnemyDiedEvent) enemyDead = true;
                if (enemyDead && _allEvents[i] is CardPlayedEvent c && c.SourceId == "player") playsAfterEnemyDeath++;
            }

            Console.WriteLine();
            Console.WriteLine("  回归扫描：自伤事件 " + selfHits + " 个；敌人命中玩家 " + enemyHitsOnPlayer
                              + " 次；敌人死后玩家仍出牌 " + playsAfterEnemyDeath + " 次");

            Assert(selfHits == 0, "A4 不允许出现 src==tgt 的自伤事件（攻击牌无目标时必须拒绝出牌）");
            Assert(playsAfterEnemyDeath == 0, "A5 敌人已死则不应再接受出牌");
            Assert(st.Player.Hp == st.Player.MaxHp - 7 * enemyHitsOnPlayer,
                   "A6 玩家掉血应全部来自敌人（实际 " + st.Player.Hp + "/" + st.Player.MaxHp
                   + "，敌人命中 " + enemyHitsOnPlayer + " 次）");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 B：修饰器管线的数字是否与写死的顺序一致
        // ══════════════════════════════════════════════════════════
        private static void ScenarioB_ModifierPipeline()
        {
            Banner("场景 B · 修饰器管线（基础 → 力量 → 易伤×1.5 → 虚弱×0.75 → 护甲 → 钳制）");

            DamageService svc = new DamageService();

            // 纯基础：6
            {
                CombatantState a = new CombatantState("a", "A", true, 50);
                CombatantState b = new CombatantState("b", "B", false, 50);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  基础       6 伤害  → 实扣 " + dealt + "，目标剩 " + b.Hp);
                Assert(dealt == 6 && b.Hp == 44, "B1 基础伤害应为 6");
            }

            // 力量 +3：9
            {
                CombatantState a = new CombatantState("a", "A", true, 50);
                CombatantState b = new CombatantState("b", "B", false, 50);
                a.AddStatus(StatusKind.Strength, 3);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  力量+3     6 伤害  → 实扣 " + dealt + "，目标剩 " + b.Hp);
                Assert(dealt == 9, "B2 力量 +3 后应为 9");
            }

            // 易伤 ×1.5：9
            {
                CombatantState a = new CombatantState("a", "A", true, 50);
                CombatantState b = new CombatantState("b", "B", false, 50);
                b.AddStatus(StatusKind.Vulnerable, 2);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  易伤×1.5   6 伤害  → 实扣 " + dealt + "，目标剩 " + b.Hp);
                Assert(dealt == 9, "B3 易伤后应为 9");
            }

            // 虚弱 ×0.75：4（向下取整）
            {
                CombatantState a = new CombatantState("a", "A", true, 50);
                CombatantState b = new CombatantState("b", "B", false, 50);
                a.AddStatus(StatusKind.Weak, 1);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  虚弱×0.75  6 伤害  → 实扣 " + dealt + "（向下取整），目标剩 " + b.Hp);
                Assert(dealt == 4, "B4 虚弱后应为 4（向下取整）");
            }

            // 护甲吸收：护甲 10 > 伤害 6 → 实扣 0，护甲剩 4
            {
                CombatantState a = new CombatantState("a", "A", true, 50);
                CombatantState b = new CombatantState("b", "B", false, 50);
                b.Block = 10;
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  护甲10     6 伤害  → 实扣 " + dealt + "，护甲剩 " + b.Block + "，血 " + b.Hp);
                Assert(dealt == 0 && b.Block == 4 && b.Hp == 50, "B5 护甲应吃掉全部伤害");
            }

            // 顺序验证：力量+2 且 易伤 → (6+2)*1.5 = 12；若顺序反了会得到 6*1.5+2 = 11
            {
                CombatantState a = new CombatantState("a", "A", true, 50);
                CombatantState b = new CombatantState("b", "B", false, 50);
                a.AddStatus(StatusKind.Strength, 2);
                b.AddStatus(StatusKind.Vulnerable, 1);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  力量+2+易伤 6 伤害  → 实扣 " + dealt + "（(6+2)×1.5=12；顺序反了会得 11）");
                Assert(dealt == 12, "B6 加成必须在乘区之前");
            }
        }

        // ══════════════════════════════════════════════════════════
        //  场景 C：防炸闸 + 可复现性
        // ══════════════════════════════════════════════════════════
        private static void ScenarioC_GuardsAndDeterminism()
        {
            Banner("场景 C · 防炸栈（限数/限深/去重）+ 种子可复现");

            // 限数
            {
                EventSink s = new EventSink();
                for (int i = 0; i < EventSink.MaxEvents + 50; i++)
                {
                    s.Emit(new HealedEvent("x", 1));
                }
                Console.WriteLine("  限数：发 " + (EventSink.MaxEvents + 50) + " 个 → 留下 " + s.Count
                                  + "，Truncated=" + s.Truncated);
                Assert(s.Count == EventSink.MaxEvents && s.Truncated, "C1 事件数应被截断在 " + EventSink.MaxEvents);
            }

            // 限深
            {
                EventSink s = new EventSink();
                bool ok = true;
                for (int i = 0; i < EventSink.MaxDepth; i++) ok &= s.TryEnter();
                bool overflow = s.TryEnter();
                Console.WriteLine("  限深：连续进入 " + EventSink.MaxDepth + " 层成功=" + ok
                                  + "，第 " + (EventSink.MaxDepth + 1) + " 层被拒=" + (!overflow)
                                  + "，DepthExceeded=" + s.DepthExceeded);
                Assert(ok && !overflow && s.DepthExceeded, "C2 第 " + (EventSink.MaxDepth + 1) + " 层应被拒绝");
            }

            // 去重
            {
                EventSink s = new EventSink();
                s.EmitOnce(new HealedEvent("x", 1), "same-key");
                s.EmitOnce(new HealedEvent("x", 1), "same-key");
                s.EmitOnce(new HealedEvent("x", 1), "other-key");
                Console.WriteLine("  去重：同 key 发 2 次 + 异 key 1 次 → 留下 " + s.Count + " 个");
                Assert(s.Count == 2, "C3 同 key 只应留下一个事件");
            }

            // 可复现：同 seed 两次洗牌结果必须一致
            {
                List<int> a = new List<int>();
                List<int> b = new List<int>();
                for (int i = 0; i < 20; i++) { a.Add(i); b.Add(i); }
                new Rng(777).Shuffle(a);
                new Rng(777).Shuffle(b);
                string sa = string.Join(",", a);
                string sb = string.Join(",", b);
                Console.WriteLine("  seed=777 两次洗牌一致：" + (sa == sb));
                Assert(sa == sb, "C4 同种子必须产出同序列（否则 headless 与 Unity 对不上）");

                List<int> c = new List<int>();
                for (int i = 0; i < 20; i++) c.Add(i);
                new Rng(778).Shuffle(c);
                Assert(sa != string.Join(",", c), "C5 不同种子应产出不同序列");
            }

            // 事件类卡牌在战斗中必须被显式拒绝（卡表配错要立刻炸）
            {
                bool threw = false;
                try
                {
                    InMemoryCardLibrary lib = FixtureCards.BuildLibrary();
                    CombatFactory f = new CombatFactory(lib);
                    CardResolver r = f.CreateResolver();
                    CombatState st = f.Create(FixtureCards.BuildSlimeEncounter(), 1, 3);
                    EventSink s = new EventSink();
                    st.BeginCombat(s);
                    st.BeginPlayerTurn(s);

                    CardInstance fake = new CardInstance(st.NextUid(), FixtureCards.Rest);
                    st.AddToHand(fake);
                    st.Energy = 99;
                    r.ResolvePlayCard(st, fake, null);
                }
                catch (InvalidOperationException)
                {
                    threw = true;
                }
                Console.WriteLine("  事件卡在战斗内被拒绝：" + threw);
                Assert(threw, "C6 「休息」卡不应能在战斗内打出");
            }
        }

        // ══════════════════════════════════════════════════════════
        //  输出与断言辅助
        // ══════════════════════════════════════════════════════════

        private static bool CheckOutcome(CombatState st, ref int seq)
        {
            EventSink s = new EventSink();
            bool ended = st.EvaluateOutcome(s);
            PrintLog(ref seq, "判定", s);
            return ended;
        }

        private static void PrintLog(ref int seq, string tag, EventSink sink)
        {
            if (sink == null || sink.Count == 0)
            {
                if (sink != null && sink.Truncated)
                {
                    Console.WriteLine("      ⚠ 事件被截断（超过 " + EventSink.MaxEvents + " 个）");
                }
                return;
            }

            for (int i = 0; i < sink.Count; i++)
            {
                seq++;
                _allEvents.Add(sink.Log[i]);
                Console.WriteLine("  [" + seq.ToString("D3") + "] " + tag.PadRight(10) + " " + Describe(sink.Log[i]));
            }

            if (sink.Truncated)
            {
                Console.WriteLine("      ⚠ 事件被截断（超过 " + EventSink.MaxEvents + " 个）");
            }
        }

        private static string Describe(IGameEvent e)
        {
            // 事件都是 readonly struct，装箱后能用 is 模式匹配做类型分派。
            // 表现层允许用类型分派；逻辑层不允许（那边必须表驱动）。
            if (e is CombatStartedEvent cs)
                return "CombatStarted{encounter=" + cs.EncounterId + ",playerMaxHp=" + cs.PlayerMaxHp
                       + ",enemies=" + cs.EnemyCount + "}";

            if (e is TurnStartedEvent ts)
                return "TurnStarted{turn=" + ts.Turn + ",who=" + ts.CombatantId + "}";

            if (e is TurnEndedEvent te)
                return "TurnEnded{turn=" + te.Turn + ",who=" + te.CombatantId + "}";

            if (e is CardPlayedEvent cp)
                return "CardPlayed{src=" + cp.SourceId + ",card=" + cp.CardId + "#" + cp.CardUid
                       + ",cost=" + cp.CostPaid + ",tgt=" + (cp.TargetId ?? "-") + "}";

            if (e is CardsDrawnEvent cd)
                return "CardsDrawn{owner=" + cd.OwnerId + ",count=" + cd.Count + "}";

            if (e is DamageDealtEvent dd)
                return "DamageDealt{src=" + (dd.SourceId ?? "-") + ",tgt=" + dd.TargetId
                       + ",amount=" + dd.Amount + ",blockAbsorbed=" + dd.BlockAbsorbed
                       + ",lethal=" + (dd.Lethal ? "true" : "false") + "}";

            if (e is BlockGainedEvent bg)
                return "BlockGained{tgt=" + bg.TargetId + ",amount=" + bg.Amount + "}";

            if (e is HealedEvent he)
                return "Healed{tgt=" + he.TargetId + ",amount=" + he.Amount + "}";

            if (e is StatusAppliedEvent sa)
                return "StatusApplied{tgt=" + sa.TargetId + ",status=" + sa.Status + ",stacks=" + sa.Stacks + "}";

            if (e is EnemyDiedEvent ed)
                return "EnemyDied{id=" + ed.CombatantId + "}";

            if (e is CombatEndedEvent ce)
                return "CombatEnded{outcome=" + CombatState.OutcomeText(ce.Outcome)
                       + ",turns=" + ce.Turns + ",playerHp=" + ce.PlayerHpRemaining + "}";

            if (e is ChoiceOfferedEvent co)
                return "ChoiceOffered{node=" + co.NodeId + ",options=" + co.OptionCount + "}";

            if (e is ChoiceResolvedEvent cr)
                return "ChoiceResolved{node=" + cr.NodeId + ",chosen=" + cr.ChosenCardId + "}";

            return e.GetType().Name;
        }

        private static void Banner(string title)
        {
            Console.WriteLine();
            Console.WriteLine("========================================================");
            Console.WriteLine("  " + title);
            Console.WriteLine("========================================================");
        }

        private static void Assert(bool condition, string label)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("      ✓ " + label);
            }
            else
            {
                _failed++;
                Console.WriteLine("      ✗ 失败：" + label);
            }
        }
    }
}
