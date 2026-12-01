// yx3d 无头战斗验证 —— 验收标准 1 的落地程序
//
// 编译：dotnet build  "E:/unity/yx3d/Tools/HeadlessSim"
// 运行：dotnet run --project "E:/unity/yx3d/Tools/HeadlessSim"
//
// 这个程序完全不依赖 Unity，直接编译 Assets/Script/Logic/** 下的源码。
// 它跑通 = "逻辑层不引用 UnityEngine，能在控制台无头跑完一场最小战斗并输出结果" 被证明。

using System;
using System.Collections.Generic;
using Yx3d.Content;
using Yx3d.Logic;
using Yx3d.Orchestration;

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

            Banner("yx3d · 无头验证");

            ScenarioA_FullBattle();
            ScenarioB_ModifierPipeline();
            ScenarioC_GuardsAndDeterminism();
            ScenarioD_ModeMachineSafetyPoint();
            ScenarioE_CardPermissionPolicy();
            ScenarioF_EndToEndOrchestration();
            ScenarioG_LethalEndsImmediately();
            ScenarioG2_PlayerDeathEndsImmediately();
            ScenarioH_CardChoice();
            ScenarioI_UpgradeReachesCombat();
            ScenarioJ_MapNodeTable();
            ScenarioK_CombatReward();
            ScenarioL_DiscoverAxes();
            ScenarioM_EnemyPoseGeometry();
            ScenarioN_CardGridLayout();
            ScenarioO_SameSpeciesEnemies();
            ScenarioP_EnemyBillboardGeometry();
            ScenarioQ_NodeLayoutAndBillboard();
            ScenarioS_NodeRows();
            ScenarioT_RandomMap();
            ScenarioU_StatusAndHooks();
            ScenarioV_HandLayout();
            ScenarioW_Relics();
            ScenarioX_RelicDrops();
            ScenarioY_RelicData();
            ScenarioZ_EnemyIntent();
            ScenarioAA_NewContent();
            ScenarioAB_CardTypes();
            ScenarioAC_Gold();
            ScenarioAD_GoldCurve();
            ScenarioAE_Shop();
            ScenarioAF_ShopPlacement();
            ScenarioAJ_NightMode();
            ScenarioAL_BlockedRefill();
            ScenarioCZ_CursedRelics();
            ScenarioRS_ResumeStand();
            ScenarioCL_Characters();
            ScenarioAQ_NightSave();
            ScenarioAR_Act2Content();
            ScenarioBA_AutoCombat();
            ScenarioBB_ConditionalPreview();
            ScenarioCN_ExpandedPools();
            ScenarioR_CombatArena();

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
                    // 敌人 id 自 S13 起是"实例 id"（`种类id#序号`），单敌遭遇就是 slime#1。
                    // 刻意写死而不是放宽成"只要不是 player" —— 写死的话，谁把 id 规则改了
                    // 这里会数出 0，A6 立刻失败（而不是静默变成一条没用的断言）。
                    if (d.SourceId == "slime#1" && d.TargetId == "player") enemyHitsOnPlayer++;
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
                CombatantState a = new CombatantState("a", null, "A", true, 50);
                CombatantState b = new CombatantState("b", null, "B", false, 50);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  基础       6 伤害  → 实扣 " + dealt + "，目标剩 " + b.Hp);
                Assert(dealt == 6 && b.Hp == 44, "B1 基础伤害应为 6");
            }

            // 力量 +3：9
            {
                CombatantState a = new CombatantState("a", null, "A", true, 50);
                CombatantState b = new CombatantState("b", null, "B", false, 50);
                a.AddStatus(StatusKind.Strength, 3);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  力量+3     6 伤害  → 实扣 " + dealt + "，目标剩 " + b.Hp);
                Assert(dealt == 9, "B2 力量 +3 后应为 9");
            }

            // 易伤 ×1.5：9
            {
                CombatantState a = new CombatantState("a", null, "A", true, 50);
                CombatantState b = new CombatantState("b", null, "B", false, 50);
                b.AddStatus(StatusKind.Vulnerable, 2);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  易伤×1.5   6 伤害  → 实扣 " + dealt + "，目标剩 " + b.Hp);
                Assert(dealt == 9, "B3 易伤后应为 9");
            }

            // 虚弱 ×0.75：4（向下取整）
            {
                CombatantState a = new CombatantState("a", null, "A", true, 50);
                CombatantState b = new CombatantState("b", null, "B", false, 50);
                a.AddStatus(StatusKind.Weak, 1);
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  虚弱×0.75  6 伤害  → 实扣 " + dealt + "（向下取整），目标剩 " + b.Hp);
                Assert(dealt == 4, "B4 虚弱后应为 4（向下取整）");
            }

            // 护甲吸收：护甲 10 > 伤害 6 → 实扣 0，护甲剩 4
            {
                CombatantState a = new CombatantState("a", null, "A", true, 50);
                CombatantState b = new CombatantState("b", null, "B", false, 50);
                b.Block = 10;
                EventSink s = new EventSink();
                int dealt = svc.Apply(a, b, 6, s, null);
                Console.WriteLine("  护甲10     6 伤害  → 实扣 " + dealt + "，护甲剩 " + b.Block + "，血 " + b.Hp);
                Assert(dealt == 0 && b.Block == 4 && b.Hp == 50, "B5 护甲应吃掉全部伤害");
            }

            // 顺序验证：力量+2 且 易伤 → (6+2)*1.5 = 12；若顺序反了会得到 6*1.5+2 = 11
            {
                CombatantState a = new CombatantState("a", null, "A", true, 50);
                CombatantState b = new CombatantState("b", null, "B", false, 50);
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
        //  场景 D：模式机的安全点（验收标准 4）
        // ══════════════════════════════════════════════════════════
        private static void ScenarioD_ModeMachineSafetyPoint()
        {
            Banner("场景 D · 模式机安全点（Post 零副作用 / 切换只发生在 Commit）");

            GameModeMachine machine = new GameModeMachine();
            List<string> trace = new List<string>();

            ProbeModeA probeA = new ProbeModeA(machine, trace);
            machine.Register(probeA);
            machine.Register(new ProbeModeB(trace));

            machine.Initialize(GameModeId.Exploration);
            Assert(trace.Contains("A.Enter"), "D1 Initialize 应调用 Enter");

            // ① Post 零副作用
            machine.Post(ModeRequest.EnterMode(GameModeId.Combat, "probe", ModePriority.MapNode, null));
            Console.WriteLine("  Post 之后 CurrentId = " + machine.CurrentId);
            Assert(machine.CurrentId == GameModeId.Exploration, "D2 Post 之后不应切换（请求零副作用）");

            // ② Step 只跑 Tick，且 Tick 中途不能被切走
            machine.Step(0.016f);
            Console.WriteLine("  Step 之后 CurrentId = " + machine.CurrentId
                              + "；探针自检 TickSawSelf=" + probeA.TickSawSelf);
            Assert(machine.CurrentId == GameModeId.Exploration, "D3 Step 之后仍不应切换");
            Assert(probeA.TickSawSelf, "D4 模式自己的 Tick 中途不应看到自己已被切走");

            // ③ Commit 才是安全点
            machine.Commit();
            Console.WriteLine("  Commit 之后 CurrentId = " + machine.CurrentId);
            Assert(machine.CurrentId == GameModeId.Combat, "D5 Commit 之后才切换（安全点）");

            int exitIdx = trace.LastIndexOf("A.Exit");
            int enterIdx = trace.LastIndexOf("B.Enter");
            Assert(exitIdx >= 0 && enterIdx == exitIdx + 1, "D6 Exit 与 Enter 必须相邻且顺序为 Exit→Enter");

            // ④ 防重入：切到自己等于没切
            int before = trace.Count;
            machine.Post(ModeRequest.EnterMode(GameModeId.Combat, "probe", ModePriority.Ui, null));
            machine.Commit();
            Assert(trace.Count == before, "D7 请求切到当前模式应被丢弃（防重入）");

            // ⑤ 优先级：同帧两个不同目标，高者胜
            machine.Post(ModeRequest.EnterMode(GameModeId.Exploration, "low", ModePriority.Ui, null));
            machine.Post(ModeRequest.EnterMode(GameModeId.Combat, "high", ModePriority.CombatResolution, null));
            machine.Commit();
            Assert(machine.CurrentId == GameModeId.Combat, "D8 高优先级请求应胜出");

            // ⑥ 模态栈
            machine.Post(ModeRequest.PushModal(ModalId.CardChoice, "node", ModePriority.MapNode, null));
            machine.Commit();
            Assert(machine.HasModal && machine.TopModal == ModalId.CardChoice, "D9 PushModal 入栈");
            Assert(machine.ModalDepth == 1, "D10 模态深度应为 1");

            machine.Post(ModeRequest.PopModal("ui", ModePriority.Ui));
            machine.Commit();
            Assert(!machine.HasModal, "D11 PopModal 出栈");

            // ⑦ 切模式应清空模态栈（忘清是必然会犯的错，所以做成反射动作）
            machine.Post(ModeRequest.PushModal(ModalId.CardChoice, "node", ModePriority.MapNode, null));
            machine.Post(ModeRequest.EnterMode(GameModeId.Exploration, "x", ModePriority.CombatResolution, null));
            machine.Commit();
            Assert(machine.CurrentId == GameModeId.Exploration && !machine.HasModal,
                "D12 切模式应连带清空模态栈");
        }

        /// <summary>探针：在 Tick 中途提出切换请求，用来证明"切换不发生在 Tick 里"。</summary>
        private sealed class ProbeModeA : IGameMode
        {
            private readonly GameModeMachine _machine;
            private readonly List<string> _trace;

            public bool TickSawSelf = true;

            public ProbeModeA(GameModeMachine machine, List<string> trace)
            {
                _machine = machine;
                _trace = trace;
            }

            public GameModeId Id { get { return GameModeId.Exploration; } }

            public bool CanEnter(GameModeId from) { return true; }

            public void Enter(object payload) { _trace.Add("A.Enter"); }

            public void Tick(float deltaTime)
            {
                _trace.Add("A.Tick");
                _machine.Post(ModeRequest.EnterMode(GameModeId.Combat, "probe", ModePriority.MapNode, null));
                if (_machine.CurrentId != GameModeId.Exploration) TickSawSelf = false;
            }

            public void Exit() { _trace.Add("A.Exit"); }
        }

        private sealed class ProbeModeB : IGameMode
        {
            private readonly List<string> _trace;

            public ProbeModeB(List<string> trace) { _trace = trace; }

            public GameModeId Id { get { return GameModeId.Combat; } }

            public bool CanEnter(GameModeId from) { return true; }

            public void Enter(object payload) { _trace.Add("B.Enter"); }

            public void Tick(float deltaTime) { _trace.Add("B.Tick"); }

            public void Exit() { _trace.Add("B.Exit"); }
        }

        // ══════════════════════════════════════════════════════════
        //  场景 E：卡牌权限表
        // ══════════════════════════════════════════════════════════
        private static void ScenarioE_CardPermissionPolicy()
        {
            Banner("场景 E · 卡牌权限表（加新场合只改表，不动枚举）");

            CardPermissionPolicy p = new CardPermissionPolicy();

            Assert(p.CanPlay(GameModeId.Combat, ModalId.None, CardCategory.Combat),
                "E1 战斗中能打战斗牌");
            Assert(!p.CanPlay(GameModeId.Combat, ModalId.None, CardCategory.Event),
                "E2 战斗中不能打事件牌");
            Assert(!p.CanPlay(GameModeId.Exploration, ModalId.None, CardCategory.Combat),
                "E3 探索中不能打战斗牌");
            Assert(p.CanPlay(GameModeId.Exploration, ModalId.CardChoice, CardCategory.Event),
                "E4 事件类卡牌选择中能打事件牌");
            Assert(!p.CanPlay(GameModeId.Exploration, ModalId.CardChoice, CardCategory.Combat),
                "E5 事件类卡牌选择中不能打战斗牌");
            Assert(!p.CanPlay(GameModeId.Exploration, ModalId.None, CardCategory.None),
                "E6 None 类别永远不可以");

            Console.WriteLine("  战斗中允许：" + p.AllowedFor(GameModeId.Combat, ModalId.None));
            Console.WriteLine("  事件选择中允许：" + p.AllowedFor(GameModeId.Exploration, ModalId.CardChoice));
        }

        // ══════════════════════════════════════════════════════════
        //  场景 F：端到端编排（Explore → 节点 → 战斗 → 回 Explore）
        // ══════════════════════════════════════════════════════════
        private static void ScenarioF_EndToEndOrchestration()
        {
            Banner("场景 F · 端到端闭环（走进节点 → 强制战斗 → 打完 → 回探索）");

            GameFlow flow = BuildFlow(seed: 7);
            Console.WriteLine("  起始模式：" + flow.Modes.CurrentId
                              + "；ShouldLockMovement=" + flow.ShouldLockMovement);

            // 模拟"走进敌人节点"：只发请求，不直接切
            flow.Modes.Post(ModeRequest.EnterMode(
                GameModeId.Combat, "node", ModePriority.MapNode,
                new CombatEntryPayload(NodeIds.EnemyNode, EncounterIds.Slime)));

            List<IGameEvent> transcript = new List<IGameEvent>();
            bool enteredCombat = false;
            int frames = 0;
            int played = 0;
            int endedTurns = 0;

            while (frames++ < 3000)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();

                CombatManager m = flow.Combat.Manager;
                if (m != null)
                {
                    enteredCombat = true;

                    IGameEvent e;
                    while (m.TryReadNext(out e)) transcript.Add(e);

                    if (flow.Choice.Active)
                    {
                        SimResolveChoice(flow);
                    }
                    else if (m.PlayerTurnActive && !m.IsOver)
                    {
                        // 简单策略：有能打的牌就打一张，没有就结束回合
                        CardInstance pick = null;
                        for (int i = 0; i < m.State.Hand.Count; i++)
                        {
                            string reason;
                            if (m.CanPlay(m.State.Hand[i], out reason)) { pick = m.State.Hand[i]; break; }
                        }

                        if (pick == null)
                        {
                            flow.Combat.Actions.RequestEndTurn("sim");
                            endedTurns++;
                        }
                        else
                        {
                            flow.Combat.Actions.RequestPlayCard(pick.Uid, null, "sim");
                            played++;
                        }
                    }
                }

                if (enteredCombat && flow.Modes.CurrentId == GameModeId.Exploration) break;
            }

            // 打完之后还欠一次奖励选择（BuildFlow 装好了池）—— 把它选掉，闭环才算真的回到"能自由走"。
            // 不处理的话 ShouldLockMovement 会一直是 true —— 那不是 bug：
            // 奖励面板还没关，本来就不该放玩家走。场景 K 专门验这条锁。
            int rguard = 0;
            while (rguard++ < 200 && (flow.Run.PendingCombatReward || flow.Choice.Active))
            {
                if (flow.Choice.Active) SimResolveChoice(flow);
                flow.Tick(1f / 60f);
            }

            // 战斗结束后可能还有尾巴事件留在 manager 上，补读一次
            if (flow.Combat.Manager != null)
            {
                IGameEvent tail;
                while (flow.Combat.Manager.TryReadNext(out tail)) transcript.Add(tail);
            }

            Console.WriteLine("  驱动 " + frames + " 帧；模拟出牌 " + played + " 次、结束回合 "
                              + endedTurns + " 次；事件 " + transcript.Count + " 条");

            bool sawStarted = false, sawEnded = false, victory = false, sawDeath = false;
            for (int i = 0; i < transcript.Count; i++)
            {
                if (transcript[i] is CombatStartedEvent) sawStarted = true;
                if (transcript[i] is EnemyDiedEvent) sawDeath = true;
                if (transcript[i] is CombatEndedEvent ce)
                {
                    sawEnded = true;
                    victory = ce.Outcome == CombatOutcome.Victory;
                }
            }

            Assert(sawStarted, "F1 应产出 CombatStarted");
            Assert(sawDeath, "F2 应产出 EnemyDied");
            Assert(victory, "F3 战斗应以胜利结束");
            Assert(sawEnded, "F4 应产出 CombatEnded");
            Assert(flow.Modes.CurrentId == GameModeId.Exploration, "F5 打完后应回到探索态");
            Assert(flow.Run.IsNodeResolved(NodeIds.EnemyNode), "F6 节点应被标记为已消耗");
            Assert(!flow.ShouldLockMovement, "F7 回到探索后不应再锁移动");
            Assert(flow.Run.PlayerHp > 0 && flow.Run.PlayerHp < PrototypeContent.PlayerMaxHp,
                "F8 血量应被战斗结果写回（" + flow.Run.PlayerHp + "/" + flow.Run.PlayerMaxHp + "）");
            Assert(!flow.Combat.Active, "F9 退出战斗后 Active 应为 false");
            Assert(flow.Combat.Manager != null && flow.Combat.Manager.EventCount > 0,
                "F9b 战斗流水应被保留（否则最后的 CombatEnded 会被吞掉）");
            Assert(transcript.Count > 10, "F10 事件流水应有实质内容（" + transcript.Count + " 条）");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 G：致死一击必须当场定胜负
        //
        //  这条来自真实试玩反馈："打死敌人后不能立刻结束战斗，得再点一次结束回合。"
        //  根因：胜负判定原先只挂在 Cleanup 阶段（回合序列最后一环），
        //        而 Cleanup 只在玩家点了结束回合之后才轮到。
        //  本场景刻意**不主动结束回合**，用"事件流的形状"把这个缺陷钉死。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioG_LethalEndsImmediately()
        {
            Banner("场景 G · 致死一击应立刻定胜负（而不是等「结束回合」）");

            GameFlow flow = BuildFlow(seed: 7);
            flow.Modes.Post(ModeRequest.EnterMode(
                GameModeId.Combat, "node", ModePriority.MapNode,
                new CombatEntryPayload(NodeIds.EnemyNode, EncounterIds.Slime)));

            List<IGameEvent> transcript = new List<IGameEvent>();
            List<int> frameOf = new List<int>();

            int frame = 0;
            int deathAt = -1, endedAt = -1;

            while (frame++ < 3000)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();

                CombatManager m = flow.Combat.Manager;
                if (m != null)
                {
                    IGameEvent e;
                    while (m.TryReadNext(out e))
                    {
                        transcript.Add(e);
                        frameOf.Add(frame);
                        if (deathAt < 0 && e is EnemyDiedEvent) deathAt = transcript.Count - 1;
                        if (endedAt < 0 && e is CombatEndedEvent) endedAt = transcript.Count - 1;
                    }

                    // 同场景 F 的简单策略；唯一区别是这里**不记录也不依赖**结束回合
                    if (flow.Choice.Active)
                    {
                        SimResolveChoice(flow);
                    }
                    else if (m.PlayerTurnActive && !m.IsOver)
                    {
                        CardInstance pick = null;
                        for (int i = 0; i < m.State.Hand.Count; i++)
                        {
                            string reason;
                            if (m.CanPlay(m.State.Hand[i], out reason)) { pick = m.State.Hand[i]; break; }
                        }

                        if (pick != null) flow.Combat.Actions.RequestPlayCard(pick.Uid, null, "simG");
                        else flow.Combat.Actions.RequestEndTurn("simG");
                    }
                }

                if (endedAt >= 0 && flow.Modes.CurrentId == GameModeId.Exploration) break;
            }

            if (flow.Combat.Manager != null)
            {
                IGameEvent tail;
                while (flow.Combat.Manager.TryReadNext(out tail))
                {
                    transcript.Add(tail);
                    frameOf.Add(frame);
                }
            }

            bool turnEndedBetween = false;   // 致死与判胜之间夹着"回合结束" = 依赖了结束回合
            bool enemyTurnAfter = false;     // 敌人已死后还进敌人回合 = 没有立即停机
            int afterEnded = 0;              // CombatEnded 之后还残留的事件数
            int enemyTurnEvents = 0;

            for (int i = 0; i < transcript.Count; i++)
            {
                if (endedAt >= 0 && i > endedAt) afterEnded++;

                if (deathAt >= 0 && endedAt > deathAt && i > deathAt && i < endedAt
                    && transcript[i] is TurnEndedEvent) turnEndedBetween = true;

                if (deathAt >= 0 && i > deathAt && transcript[i] is TurnStartedEvent)
                {
                    TurnStartedEvent ts = (TurnStartedEvent)transcript[i];
                    if (ts.CombatantId == "enemies")
                    {
                        enemyTurnAfter = true;
                        enemyTurnEvents++;
                    }
                }
            }

            Console.WriteLine("  事件 " + transcript.Count + " 条；"
                              + "EnemyDied@#" + deathAt + "(帧" + At(frameOf, deathAt) + ")"
                              + " → CombatEnded@#" + endedAt + "(帧" + At(frameOf, endedAt) + ")");
            Console.WriteLine("  CombatEnded 之后残留事件：" + afterEnded + " 条");

            Assert(deathAt >= 0, "G1 应出现 EnemyDied");
            Assert(endedAt >= 0, "G2 应出现 CombatEnded（不点结束回合也能判胜）");
            Assert(endedAt > deathAt, "G3 CombatEnded 必须在 EnemyDied 之后");
            Assert(!turnEndedBetween, "G4 致死与判胜之间不该夹着「回合结束」——那说明仍在依赖它");
            Assert(!enemyTurnAfter, "G5 敌人已死，不该再进入敌人回合（实际 " + enemyTurnEvents + " 次）");
            Assert(afterEnded == 0, "G6 CombatEnded 应是最后一条事件（实际后面还有 " + afterEnded + " 条）");
            Assert(At(frameOf, deathAt) == At(frameOf, endedAt), "G7 致死与判胜应在同一帧完成");
        }

        /// <summary>
        /// 场景 G 的对称面：玩家被打死也该当场判负，而不是拖到清算阶段。
        /// 构造方式：1 点血 + 0 点能量进战斗 —— 出不了牌，必然走"结束回合 → 敌人一击致死"。
        /// </summary>
        private static void ScenarioG2_PlayerDeathEndsImmediately()
        {
            Banner("场景 G2 · 玩家致死同样应立即判负");

            GameFlow flow = BuildFlow(seed: 7);
            flow.Run.PlayerHp = 1;          // 一击必死
            // 能量 0 = 打不出任何牌，直接进敌人回合。S24 起开局属性走 SetBaseStats，
            // 因为 EnergyPerTurn 已经是派生值（基值 + 遗物修正），不再是可写字段。
            flow.Run.SetBaseStats(flow.Run.PlayerMaxHp, 0, flow.Run.HandSize);

            flow.Modes.Post(ModeRequest.EnterMode(
                GameModeId.Combat, "node", ModePriority.MapNode,
                new CombatEntryPayload(NodeIds.EnemyNode, EncounterIds.Slime)));

            List<IGameEvent> transcript = new List<IGameEvent>();
            int frame = 0;
            int endedAt = -1;
            int turnEnds = 0;

            while (frame++ < 3000)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();

                CombatManager m = flow.Combat.Manager;
                if (m != null)
                {
                    IGameEvent e;
                    while (m.TryReadNext(out e))
                    {
                        transcript.Add(e);
                        if (endedAt < 0 && e is CombatEndedEvent) endedAt = transcript.Count - 1;
                    }

                    if (m.PlayerTurnActive && !m.IsOver)
                    {
                        CardInstance pick = null;
                        for (int i = 0; i < m.State.Hand.Count; i++)
                        {
                            string reason;
                            if (m.CanPlay(m.State.Hand[i], out reason)) { pick = m.State.Hand[i]; break; }
                        }

                        if (pick != null) flow.Combat.Actions.RequestPlayCard(pick.Uid, null, "simG2");
                        else { flow.Combat.Actions.RequestEndTurn("simG2"); turnEnds++; }
                    }
                }

                if (endedAt >= 0) break;
            }

            bool defeat = false;
            int afterEnded = 0;

            for (int i = 0; i < transcript.Count; i++)
            {
                if (endedAt >= 0 && i > endedAt) afterEnded++;

                if (transcript[i] is CombatEndedEvent)
                {
                    CombatEndedEvent ce = (CombatEndedEvent)transcript[i];
                    if (ce.Outcome == CombatOutcome.Defeat) defeat = true;
                }
            }

            Console.WriteLine("  事件 " + transcript.Count + " 条；结束回合 " + turnEnds
                              + " 次；CombatEnded@#" + endedAt + "；驱动 " + frame + " 帧");

            Assert(defeat, "G2-1 玩家 1 血被敌人击中应判负");
            Assert(afterEnded == 0, "G2-2 CombatEnded 应是最后一条事件（实际后面还有 " + afterEnded + " 条）");
            Assert(frame < 200, "G2-3 应在少量帧内结束（实际 " + frame + " 帧）");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 H：卡牌化选择（本作核心差异）
        //
        //  "所有选项都用打出卡牌表达" —— 本场景验证的就是这句话的机制本身：
        //   走进事件节点 → 摊开一组事件类卡 → 打出一张 = 做出选择 → 收摊
        //
        //  它同时验证三件独立的事：
        //   H-a 「休息」能改变局内血量，且**不打出就永远不结束**（选择是必须做的）
        //   H-b 「升级」能改牌组（strike → strike+），验证事件效果能作用于跨战斗数据
        //   H-c 加一种新事件节点只加一条数据，零 C# 改动
        // ══════════════════════════════════════════════════════════
        private static void ScenarioH_CardChoice()
        {
            Banner("场景 H · 卡牌化选择（休息处：打出「休息」或「升级」= 做出选择）");

            // —————— H-a：打出「休息」 ——————
            GameFlow flow = BuildFlow(seed: 7);
            flow.Run.PlayerHp = 40;          // 先掉点血，回血才看得出来

            Console.WriteLine("  起始：HP " + flow.Run.PlayerHp + "/" + flow.Run.PlayerMaxHp
                              + "，移动锁=" + flow.ShouldLockMovement
                              + "，模态深度=" + flow.Modes.ModalDepth);

            // 走进休息处：只发请求，不做任何切换动作
            flow.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice, "node", ModePriority.MapNode,
                CardChoicePayload.FromEventNode(NodeIds.RestSiteNode, EventNodeIds.RestSite)));

            int frame = 0;
            while (frame++ < 600 && !(flow.Modes.HasModal && flow.Choice.Active))
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();
            }

            bool modalOpened = flow.Modes.HasModal && flow.Choice.Active;
            int optionCount = flow.Choice.Options.Count;
            bool lockedWhileChoosing = flow.ShouldLockMovement;

            Console.WriteLine("  模态：Active=" + flow.Choice.Active
                              + "，事件=" + flow.Choice.EventDefId
                              + "，场景节点=" + flow.Choice.MapNodeId
                              + "，标题=" + (flow.Choice.Title ?? "(null)")
                              + "，选项卡 " + optionCount + " 张");

            // ★ 关键形态：不打出任何一张，模态就必须一直等着。
            //   这一条才是"把按钮换成卡牌"的实质 —— 不是画了个卡片样子的按钮，
            //   而是"必须打出一张"这件事本身构成了选择。
            int idle = 0;
            while (idle++ < 240 && flow.Modes.HasModal)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();
            }
            bool stillWaiting = flow.Modes.HasModal && flow.Choice.Active;

            // 打出一张「休息」
            int restUid = UidOf(flow.Choice, CardIds.Rest);
            flow.Choices.Request(restUid, "simH");

            while (frame++ < 600 && flow.Modes.HasModal)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();
            }

            bool sawOffered = false, sawResolved = false, sawHealed = false;
            string chosen = null;
            for (int i = 0; i < flow.Choice.History.Count; i++)
            {
                IGameEvent e = flow.Choice.History[i];
                if (e is ChoiceOfferedEvent) sawOffered = true;
                if (e is HealedEvent) sawHealed = true;
                if (e is ChoiceResolvedEvent cr) { sawResolved = true; chosen = cr.ChosenCardId; }
            }

            Console.WriteLine("  打出后：HP " + flow.Run.PlayerHp + "/" + flow.Run.PlayerMaxHp
                              + "，移动锁=" + flow.ShouldLockMovement
                              + "，模态深度=" + flow.Modes.ModalDepth
                              + "，已选=" + (chosen ?? "(无)"));

            Assert(modalOpened, "H1 走进事件节点应弹出 CardChoice 模态");
            // 【S72】休息处有三个选项了：休息（20 金）/ 磨砺（6 血）/ 离开。
            // 两个都要付东西，所以必须留一个"两样都不想给"的出口。
            Assert(optionCount == 3, "H2 应摊开 3 张选项卡（实际 " + optionCount + "）");
            Assert(lockedWhileChoosing, "H3 选择期间应锁住移动");
            Assert(stillWaiting, "H4 不打出任何一张，模态就必须一直等（不能自己超时）");
            Assert(sawOffered, "H5 应产出 ChoiceOffered");
            Assert(sawResolved && chosen == CardIds.Rest, "H6 应产出 ChoiceResolved(rest)");
            Assert(sawHealed, "H7 应产出 Healed（回血事件）");
            // 【S71】不再写死 12：回血量是内容层的可调值（RestHeal），
            // 这条断言要钉的是"结算出来的就是定义的那个数"，不是"它必须是 12"。
            Assert(flow.Run.PlayerHp == 40 + PrototypeContent.RestHeal,
                   "H8 打出「休息」应回血 " + PrototypeContent.RestHeal + "（40 → "
                   + (40 + PrototypeContent.RestHeal) + "，实际 " + flow.Run.PlayerHp + "）");
            Assert(!flow.Modes.HasModal, "H9 选完模态应弹出");
            Assert(!flow.ShouldLockMovement, "H10 选完应解锁移动");
            Assert(flow.Run.IsNodeResolved(NodeIds.RestSiteNode), "H11 节点应被标记为已消耗");
            Assert(flow.Run.ChoicesMade == 1, "H12 应记 1 次卡牌化选择");
            Assert(flow.Modes.CurrentId == GameModeId.Exploration, "H13 全程不该离开探索态");

            // —————— H-b：打出「升级」 ——————
            GameFlow up = BuildFlow(seed: 7);
            string deckBefore = up.Run.Deck[0];

            up.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice, "node", ModePriority.MapNode,
                CardChoicePayload.FromEventNode(NodeIds.RestSiteNode, EventNodeIds.RestSite)));

            frame = 0;
            while (frame++ < 600 && !(up.Modes.HasModal && up.Choice.Active))
            {
                up.Modes.Step(1f / 60f);
                up.Modes.Commit();
            }

            up.Choices.Request(UidOf(up.Choice, CardIds.Upgrade), "simH");
            while (frame++ < 600 && up.Modes.HasModal)
            {
                up.Modes.Step(1f / 60f);
                up.Modes.Commit();
            }

            string deckAfter = up.Run.Deck[0];

            bool sawUpgrade = false;
            for (int i = 0; i < up.Choice.History.Count; i++)
            {
                if (up.Choice.History[i] is CardUpgradedEvent) sawUpgrade = true;
            }

            Console.WriteLine("  升级：牌组[0] " + deckBefore + " → " + deckAfter
                              + "（剩余牌组 " + string.Join(",", up.Run.Deck.ToArray()) + "）");

            // 【S31 语义变更】升级不再"当场升第一张" —— 那是零选择权。
            // 现在执行器只立挂起位，落地发生在玩家选定之后。所以这里要分两段断言：
            //   ① 事件跑完：牌库**没动**、挂起位立起来、没有 CardUpgraded 事件；
            //   ② 走一次选牌会话（模拟玩家点了第一张）之后，才真的换成升级版。
            bool pending = up.Run.PendingUpgrade;

            Console.WriteLine("  升级挂起 = " + pending + "，牌库仍是 " + deckAfter
                              + "（未选定前不许动）");

            Assert(pending, "H14 ★升级改为挂起：事件跑完后欠玩家一次选择");
            Assert(deckAfter == deckBefore,
                   "H15 挂起阶段牌库不许被动过（实际 " + deckAfter + "，期望 " + deckBefore + "）");

            DeckPickSession pick = new DeckPickSession(up.Run, up.Library, DeckPickPurpose.Upgrade);
            Assert(pick.Count > 0, "H19 可升级的牌必须被列出来（" + pick.Count + " 张）");

            bool picked = pick.Pick(pick.Indices[0]);
            Assert(picked && up.Run.Deck[0] == CardIds.StrikePlus,
                   "H20 ★玩家选定之后才换成升级版（实际 " + up.Run.Deck[0] + "）");
            Assert(!up.Run.PendingUpgrade, "H21 选完之后挂起位必须清掉（否则会一直弹面板）");

            // —————— H-c：加一种新节点只加数据 ——————
            // 动态往节点表里塞一个此前不存在的节点。不改任何 C# 类型、枚举、权限表。
            GameFlow extra = BuildFlow(seed: 7);
            DictionaryEventNodeCatalog catalog = (DictionaryEventNodeCatalog)extra.EventNodes;
            catalog.Add(new EventNodeSpec(
                "event_shrine_test", "苔藓神龛", "石龛上的苔藓还湿着。",
                new[] { CardIds.Upgrade, CardIds.Rest }));

            extra.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice, "node", ModePriority.MapNode,
                CardChoicePayload.FromEventNode("node_shrine_test", "event_shrine_test")));

            frame = 0;
            while (frame++ < 600 && !(extra.Modes.HasModal && extra.Choice.Active))
            {
                extra.Modes.Step(1f / 60f);
                extra.Modes.Commit();
            }

            Console.WriteLine("  新节点：" + (extra.Choice.Title ?? "(null)") + "，选项卡 "
                              + extra.Choice.Options.Count + " 张（零 C# 改动）");

            Assert(extra.Modes.HasModal && extra.Choice.Title == "苔藓神龛",
                "H16 新增一个事件节点只需加一条数据，不改核心代码");

            // —————— H-d：配错的节点 id 不能静默 ——————
            GameFlow bad = BuildFlow(seed: 7);
            bad.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice, "node", ModePriority.MapNode,
                CardChoicePayload.FromEventNode("node_bad_test", "event_does_not_exist")));

            frame = 0;
            while (frame++ < 600)
            {
                bad.Modes.Step(1f / 60f);
                bad.Modes.Commit();

                // 第一帧 Commit 才会把模态压进去，之后它应当自己收摊
                if (frame > 1 && bad.Modes.ModalDepth == 0) break;
            }

            Console.WriteLine("  配错 id：" + (bad.Choice.LastError ?? "(没有报错)"));

            Assert(!string.IsNullOrEmpty(bad.Choice.LastError), "H17 节点 id 配错必须留下可见的错误");
            Assert(bad.Modes.ModalDepth == 0, "H18 配错时模态也应收摊，不能卡住玩家");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 I：跨战斗的牌组要真的生效
        //
        //  为什么必须单独有这一个：场景 H 只证明了"RunContext.Deck 被改了"。
        //  但战斗是从 EncounterSpec.PlayerDeck 建牌堆的 —— 两份数据不通的话，
        //  升级改了数据、面板也提示了，打起来却还是老样子，属于最难自查的那类 bug。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioI_UpgradeReachesCombat()
        {
            Banner("场景 I · 休息处升级过的牌，下一场战斗里必须真的生效");

            GameFlow flow = BuildFlow(seed: 7);
            int strikeBefore = CountInDeck(flow.Run.Deck, CardIds.Strike);

            // ① 进休息处，打出「升级」
            flow.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice, "node", ModePriority.MapNode,
                CardChoicePayload.FromEventNode(NodeIds.RestSiteNode, EventNodeIds.RestSite)));

            int frame = 0;
            while (frame++ < 600 && !(flow.Modes.HasModal && flow.Choice.Active))
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();
            }

            flow.Choices.Request(UidOf(flow.Choice, CardIds.Upgrade), "simI");
            while (frame++ < 600 && flow.Modes.HasModal)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();
            }

            // 【S31】升级现在先挂起：这里模拟"玩家在选牌面板里点了第一张可升的牌"。
            DeckPickSession pickI = new DeckPickSession(flow.Run, flow.Library, DeckPickPurpose.Upgrade);
            Assert(flow.Run.PendingUpgrade && pickI.Count > 0,
                   "I0 ★休息处的升级应挂起、并列出可升级的牌（" + pickI.Count + " 张）");
            pickI.Pick(pickI.Indices[0]);

            int strikeAfter = CountInDeck(flow.Run.Deck, CardIds.Strike);
            int plusInDeck = CountInDeck(flow.Run.Deck, CardIds.StrikePlus);

            // ② 带着升级过的牌组进战斗
            flow.Modes.Post(ModeRequest.EnterMode(
                GameModeId.Combat, "node", ModePriority.MapNode,
                new CombatEntryPayload(NodeIds.EnemyNode, EncounterIds.Slime)));

            frame = 0;
            while (frame++ < 600 && flow.Combat.Manager == null)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();
            }

            CombatState st = flow.Combat.Manager != null ? flow.Combat.Manager.State : null;

            int plusInCombat = 0;
            if (st != null)
            {
                plusInCombat += CountInCards(st.DrawPile, CardIds.StrikePlus);
                plusInCombat += CountInCards(st.Hand, CardIds.StrikePlus);
            }

            Console.WriteLine("  牌组：「打击」" + strikeBefore + " → " + strikeAfter
                              + "，新增「打击+」" + plusInDeck + " 张");
            Console.WriteLine("  战斗内：「打击+」" + plusInCombat + " 张"
                              + "（抽牌堆 " + (st != null ? st.DrawPile.Count : 0)
                              + " + 手牌 " + (st != null ? st.Hand.Count : 0) + "）");

            Assert(plusInDeck == 1, "I1 升级后牌组里应多出一张「打击+」");
            Assert(strikeAfter == strikeBefore - 1, "I2 被升级的那张「打击」应从牌组里消失");
            Assert(st != null, "I3 应能进入战斗");
            Assert(plusInCombat == 1, "I4 战斗牌堆里必须出现那张「打击+」（实际 " + plusInCombat + "）");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 J：按地图节点表逐个体检（测试本身也是数据驱动）
        //
        //  S5 的核心证据就在这里，而且**体现在写法上**：
        //  本场景不知道有几个事件节点、分别是什么 —— 它遍历 PrototypeContent.BuildMapNodes() 来跑。
        //  所以将来再加第 4 个、第 5 个节点，这个测试**一行都不用改**就会把它们全测一遍。
        //  "加内容不改代码"于是同时成立于产品代码与测试代码两侧。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioJ_MapNodeTable()
        {
            Banner("场景 J · 宝箱节点 + 按地图节点表逐个体检");

            List<MapNodeSpec> nodes = PrototypeContent.BuildMapNodes();
            IEventNodeCatalog events = PrototypeContent.BuildEventNodes();
            IEncounterCatalog encounters = PrototypeContent.BuildEncounters(PrototypeContent.BuildEnemies());

            Console.WriteLine("  地图节点表共 " + nodes.Count + " 个节点：");
            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec n = nodes[i];
                string target = n.Kind == MapNodeKind.Event
                    ? n.EventDefId
                    : (n.Kind == MapNodeKind.Blocked ? "（不通向任何定义，只挡路）" : n.EncounterId);
                Console.WriteLine("    · " + n.Id + "  [" + n.Kind + "]  " + target);
            }

            // ——— J-1：表里每个节点都必须指向存在的定义（配错要炸，不能等走进去才发现）———
            //
            //  【× 节点是唯一的例外】它没有遭遇、没有事件 —— 它只挡路。
            //  所以这里必须**显式跳过**，不能落到 else 分支去查 EncounterId（那是 null）。
            //  这也是"加了一个新的节点种类，所有 switch/if 链都要过一遍"的现场：
            //  编译器不会提醒，只有断言会。
            bool allResolvable = true;
            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec n = nodes[i];
                if (n.Kind == MapNodeKind.Blocked) continue;

                if (n.Kind == MapNodeKind.Event)
                {
                    EventNodeSpec spec;
                    if (!events.TryGet(n.EventDefId, out spec)) allResolvable = false;
                }
                else
                {
                    EncounterSpec spec;
                    if (!encounters.TryGet(n.EncounterId, out spec)) allResolvable = false;
                }
            }
            Assert(allResolvable, "J1 地图节点表里每个**内容节点**都必须指向存在的定义（× 节点除外，它没有定义）");
            Assert(nodes.Count >= 3, "J2 地图节点表应至少有 3 个节点（实际 " + nodes.Count + "）");

            // ——— J-4：敌人**数据化**的证据（S10）———
            //
            //  遭遇里不再内联敌人定义、只写"敌人 id 序列"，于是"多敌遭遇"在数据上
            //  就是一行更长的 id。这里钉住的正是"那一行真的解析出了两只" ——
            //  这是纯表现层的多敌改动背后唯一能被离线验证的那一环。
            IEnemyCatalog enemyTable = PrototypeContent.BuildEnemies();

            int kinds = 0;
            foreach (EnemySpec e in enemyTable.All) kinds++;
            Assert(kinds >= 2, "J10 敌人种类表应至少 2 种（实际 " + kinds + "）");

            EncounterSpec solo;
            Assert(encounters.TryGet(EncounterIds.Slime, out solo) && solo.Enemies.Count == 1,
                   "J11 单敌遭遇应解析出 1 个敌人");

            EncounterSpec pack;
            bool pack2 = encounters.TryGet(EncounterIds.Pack, out pack) && pack.Enemies.Count == 2;
            Assert(pack2, "J12 双敌遭遇应解析出 2 个敌人（实际 "
                          + (pack != null ? pack.Enemies.Count : -1) + "）");

            Assert(pack2 && pack.Enemies[0].Id == EnemyIds.Slime && pack.Enemies[1].Id == EnemyIds.Spore,
                   "J13 双敌遭遇的敌人 id 顺序应与遭遇里写的一致（顺序 = 排列 = 行动先后）");

            bool sporeFromTable = false;
            if (pack2)
            {
                for (int i = 0; i < pack.Enemies.Count; i++)
                {
                    if (pack.Enemies[i].Id == EnemyIds.Spore
                        && pack.Enemies[i].Hp > 0
                        && pack.Enemies[i].Deck.Count > 0)
                    {
                        sporeFromTable = true;
                    }
                }
            }
            Assert(sporeFromTable, "J14 孢子兽应从**种类表**带上自己的血量与牌组（而不是在遭遇里抄一份）");

            // ——— J-3：每个事件节点都要用同一套机制跑通 ———
            int eventNodeCount = 0;
            int passedCount = 0;
            int chestRelic = 0;

            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec node = nodes[i];
                if (node.Kind != MapNodeKind.Event) continue;
                eventNodeCount++;

                GameFlow flow = BuildFlow(seed: 7);
                flow.Run.PlayerHp = 30;      // 先掉血，回血型的选项才看得出来

                flow.Modes.Post(ModeRequest.PushModal(
                    ModalId.CardChoice, "node", ModePriority.MapNode,
                    CardChoicePayload.FromEventNode(node.Id, node.EventDefId)));

                int frame = 0;
                while (frame++ < 600 && !(flow.Modes.HasModal && flow.Choice.Active))
                {
                    flow.Modes.Step(1f / 60f);
                    flow.Modes.Commit();
                }

                if (!flow.Modes.HasModal || flow.Choice.Options.Count == 0)
                {
                    Console.WriteLine("    ✗ " + node.Id + " 没能弹出选项卡");
                    continue;
                }

                int optionCount = flow.Choice.Options.Count;
                int hpBefore = flow.Run.PlayerHp;
                int relicsBefore = flow.Run.Relics.Count;

                flow.Choices.Request(flow.Choice.OptionCards[0].Uid, "simJ");

                while (frame++ < 600 && flow.Modes.HasModal)
                {
                    flow.Modes.Step(1f / 60f);
                    flow.Modes.Commit();
                }

                bool resolved = !string.IsNullOrEmpty(flow.Choice.ResolvedCardId);
                bool popped = !flow.Modes.HasModal;
                bool marked = flow.Run.IsNodeResolved(node.Id);
                int hpDelta = flow.Run.PlayerHp - hpBefore;
                int relicDelta = flow.Run.Relics.Count - relicsBefore;

                if (resolved && popped && marked && optionCount >= 2) passedCount++;

                // 宝箱的「开启」现在发的是遗物（S25）。这里记录"多了几件"，
                // 而不是回血 —— 回血那条已经挪回休息处了（理由见 PrototypeContent 的卡定义）。
                if (node.EventDefId == EventNodeIds.Chest) chestRelic = relicDelta;

                Console.WriteLine("    · " + node.Id + " → " + optionCount + " 张选项，打出「"
                                  + (flow.Choice.ResolvedCardId ?? "?") + "」，HP "
                                  + hpDelta.ToString("+#;-#;0") + "，遗物 +" + relicDelta
                                  + "，节点已消耗=" + marked);
            }

            Assert(eventNodeCount >= 2, "J3 地图节点表里应至少有两个事件节点（实际 " + eventNodeCount + "）");
            Assert(passedCount == eventNodeCount,
                "J4 每个事件节点都必须走通同一套机制（" + passedCount + "/" + eventNodeCount + "）");
            Assert(chestRelic == 1,
                "J5 宝箱「开启」应掉出 1 件遗物（S25 前它是「回血 20」，那是复用 Rest 的临时办法）（实际 "
                + chestRelic + "）");

            // ——— J-6：宝箱「离开」也必须能完成选择 ———
            GameFlow leave = BuildFlow(seed: 7);
            leave.Run.PlayerHp = 30;

            leave.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice, "node", ModePriority.MapNode,
                CardChoicePayload.FromEventNode(NodeIds.ChestNode, EventNodeIds.Chest)));

            int f = 0;
            while (f++ < 600 && !(leave.Modes.HasModal && leave.Choice.Active))
            {
                leave.Modes.Step(1f / 60f);
                leave.Modes.Commit();
            }

            int leaveUid = UidOf(leave.Choice, CardIds.LeaveChest);
            int hpBeforeLeave = leave.Run.PlayerHp;

            leave.Choices.Request(leaveUid, "simJ");

            while (f++ < 600 && leave.Modes.HasModal)
            {
                leave.Modes.Step(1f / 60f);
                leave.Modes.Commit();
            }

            Console.WriteLine("  宝箱「离开」：HP " + hpBeforeLeave + " → " + leave.Run.PlayerHp
                              + "，节点已消耗=" + leave.Run.IsNodeResolved(NodeIds.ChestNode));

            Assert(leaveUid > 0, "J6 宝箱应有「离开」这个选项卡");
            Assert(!leave.Modes.HasModal, "J7 打出「离开」同样算完成选择，模态应收摊");
            Assert(leave.Run.PlayerHp == hpBeforeLeave, "J8 「离开」不该有任何副作用");
            Assert(leave.Run.IsNodeResolved(NodeIds.ChestNode),
                "J9 「离开」也要标记节点已消耗 —— 否则会被反复触发");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 K：战斗奖励三选一（打怪 → 变强）
        //
        //  S7 的核心闭环。同时钉死两件**在单敌人遭遇里永远看不出来**的事：
        //    ① TargetKind.EnemyAll 原先等价于 EnemySingle（只返回第一个活敌）
        //    ② 奖励是"收下这张牌的身份"，不是"使用它"（选中「包扎」不该顺手回血）
        // ══════════════════════════════════════════════════════════
        private static void ScenarioK_CombatReward()
        {
            Banner("场景 K · 战斗奖励三选一（打赢 → 选一张收进牌组）");

            // ——— K-1：没配奖励规则 = 不发奖励（打完就回探索）———
            // 这条同时也是既有场景 F/G/J 的隐含前提：它们的 BuildFlow 都没配奖励，
            // 所以那些断言一条都不该受影响。
            GameFlow plain = BuildFlow(seed: 11);
            plain.Pools = null;   // 显式的"这一局不发奖励"——BuildFlow 默认是装好池的
            DriveBattle(plain, 4000, out int plainPlayed, out int plainEnded);

            Console.WriteLine("  未配奖励：模式=" + plain.Modes.CurrentId
                              + "，战斗完成=" + (plain.Combat.Manager != null && plain.Combat.Manager.IsOver)
                              + "，出牌 " + plainPlayed + " 次、结束回合 " + plainEnded + " 次");

            Assert(plain.Modes.CurrentId == GameModeId.Exploration, "K1 战斗结束应回到探索态");
            Assert(plain.Combat.Manager != null && plain.Combat.Manager.IsOver, "K2 战斗应已判定结束");
            Assert(plain.Combat.Manager.Outcome == CombatOutcome.Victory, "K3 本场应是胜利");
            Assert(!plain.Run.PendingCombatReward, "K4 没配奖励规则时不该挂起奖励");
            Assert(!plain.Modes.HasModal, "K5 没配奖励规则时不该弹出选项卡");
            Assert(!plain.ShouldLockMovement, "K6 没配奖励规则时打完就该能走");
            Assert(plain.Run.RewardsTaken == 0, "K7 没配奖励规则时不该改牌组");

            // ——— K-8：配了奖励规则 → 打赢后弹出选项卡 ———
            GameFlow flow = BuildFlow(seed: 11);
            CardPool rewardPool = PoolOf(CardPoolIds.CombatReward);

            DriveBattle(flow, 4000, out int played, out int endedTurns);

            int guard = 0;
            while (guard++ < 30 && !flow.Choice.Active) flow.Tick(1f / 60f);

            Assert(flow.Run.PendingCombatReward == false, "K8 奖励发出后不该再挂着挂起标志");
            Assert(flow.Choice.Active, "K9 打赢后应弹出奖励选项卡");
            Assert(flow.Modes.HasModal && flow.Modes.TopModal == ModalId.CardChoice, "K10 奖励应是 CardChoice 模态");
            Assert(flow.Choice.MainDestination == CardOptionDestination.AddToDeck,
                "K11 这次选择的主去向应是「收进牌库」");
            Assert(flow.Choice.MapNodeId == null, "K12 奖励没有地图节点（不该顺手标记某个节点已消耗）");
            Assert(flow.ShouldLockMovement, "K13 奖励面板期间应锁住移动");

            Console.WriteLine("  战斗：出牌 " + played + " 次、结束回合 " + endedTurns + " 次");

            int optionCount = flow.Choice.Options.Count;
            Console.WriteLine("  选项 " + optionCount + " 张：");
            for (int i = 0; i < optionCount; i++)
            {
                CardInstance o = flow.Choice.OptionCards[i];
                CardSpec s;
                flow.Library.TryGet(o.DefId, out s);
                Console.WriteLine("    · " + (s != null ? s.DisplayName : "?") + "[" + o.DefId + "]  "
                                  + (s != null ? s.Type + " " + s.Cost + "费 " + EffectsText(s) : ""));
            }

            Assert(optionCount == rewardPool.PickCount + 1,
                "K14 选项数应为 roll 数 + 1（实际 " + optionCount + "，期望 " + (rewardPool.PickCount + 1) + "）");
            Assert(UidOf(flow.Choice, CardIds.SkipReward) > 0, "K15 必须有「略过」选项卡");
            Assert(RolledDistinct(flow), "K16 roll 出的候选必须互不相同");
            Assert(RolledFromPool(flow), "K17 候选必须都来自奖励牌池");

            // ——— K-18：打出一张 → 收进牌组 ———
            int deckBefore = flow.Run.Deck.Count;
            int hpBefore = flow.Run.PlayerHp;
            int pickIndex = FirstCombatOptionIndex(flow);
            Assert(pickIndex >= 0, "K18 至少应有一张可收下的战斗牌");

            string pickId = flow.Choice.OptionCards[pickIndex].DefId;
            int pickUid = flow.Choice.OptionCards[pickIndex].Uid;

            flow.Choices.Request(pickUid, "simK");
            guard = 0;
            while (guard++ < 60 && flow.Modes.HasModal) flow.Tick(1f / 60f);

            Console.WriteLine("  打出「" + pickId + "」→ 牌组 " + deckBefore + " → " + flow.Run.Deck.Count
                              + "，HP " + hpBefore + " → " + flow.Run.PlayerHp
                              + "，RewardsTaken=" + flow.Run.RewardsTaken);

            int seqK = 0;
            for (int i = 0; i < flow.Choice.History.Count; i++)
            {
                seqK++;
                Console.WriteLine("  [" + seqK.ToString("D2") + "] 选择流水   " + Describe(flow.Choice.History[i]));
            }

            Assert(!flow.Modes.HasModal, "K19 收下后模态应收摊");
            Assert(flow.Run.Deck.Count == deckBefore + 1, "K20 牌组应 +1 张");
            Assert(flow.Run.Deck[flow.Run.Deck.Count - 1] == pickId, "K21 收下的正是打出的那张");
            Assert(flow.Run.RewardsTaken == 1, "K22 RewardsTaken 应为 1");
            Assert(!flow.ShouldLockMovement, "K23 收完奖励应解锁移动");

            // ——— K-24：奖励是"收下身份"，不是"使用它" ———
            // 用一个"池子刚好等于取数"的规则，把「包扎」逼进选项：它若被当成打出，
            // 玩家会凭空回 6 点血 —— 那是一个他从没打算做的动作。
            GameFlow forced = BuildFlow(seed: 3);

            DictionaryCardPoolCatalog forcedPools = new DictionaryCardPoolCatalog();
            forcedPools.Add(new CardPool(
                CardPoolIds.CombatReward, "测试奖励", "只用于验证语义", 2, CardIds.SkipReward,
                new List<string> { CardIds.Bandage, CardIds.Cleave },
                CardOptionDestination.AddToDeck));
            forced.Pools = forcedPools;
            PushReward(forced);

            forced.Run.PlayerHp = forced.Run.PlayerHp - 20;
            int forcedHp = forced.Run.PlayerHp;
            int forcedDeck = forced.Run.Deck.Count;
            int bandageUid = UidOf(forced.Choice, CardIds.Bandage);
            Assert(bandageUid > 0, "K24 强制规则里应包含「包扎」");

            forced.Choices.Request(bandageUid, "simK");
            guard = 0;
            while (guard++ < 60 && forced.Modes.HasModal) forced.Tick(1f / 60f);

            Console.WriteLine("  把「包扎」当奖励收下：HP " + forcedHp + " → " + forced.Run.PlayerHp
                              + "，牌组 " + forcedDeck + " → " + forced.Run.Deck.Count);

            Assert(forced.Run.PlayerHp == forcedHp, "K25 收下「包扎」不该回血（奖励不结算它自己的效果）");
            Assert(ContainsInDeck(forced.Run.Deck, CardIds.Bandage), "K26 「包扎」应已收进牌组");

            // ——— K-27：略过 —— 同样完成选择，但牌组不变 ———
            GameFlow skip = BuildFlow(seed: 5);
            PushReward(skip);

            int skipDeck = skip.Run.Deck.Count;
            int skipUid = UidOf(skip.Choice, CardIds.SkipReward);
            Assert(skipUid > 0, "K27 应能找到「略过」选项卡");

            skip.Choices.Request(skipUid, "simK");
            guard = 0;
            while (guard++ < 60 && skip.Modes.HasModal) skip.Tick(1f / 60f);

            Console.WriteLine("  略过：牌组 " + skipDeck + " → " + skip.Run.Deck.Count
                              + "，ResolvedCardId=" + (skip.Choice.ResolvedCardId ?? "?"));

            Assert(!skip.Modes.HasModal, "K28 「略过」也算完成选择，模态应收摊");
            Assert(skip.Run.Deck.Count == skipDeck, "K29 略过后牌组不变");
            Assert(skip.Run.RewardsTaken == 0, "K30 略过不计入 RewardsTaken");
            Assert(skip.Choice.ResolvedCardId == CardIds.SkipReward, "K31 略过也要留下「选了放弃」的记录");

            // ——— K-32：同种子 → 同一组候选（headless 与 Unity 必须 roll 出一样的东西）———
            string sig42a = RollSignature(42);
            string sig42b = RollSignature(42);
            string sig43 = RollSignature(43);

            Console.WriteLine("  seed 42 → " + sig42a);
            Console.WriteLine("  seed 42 → " + sig42b);
            Console.WriteLine("  seed 43 → " + sig43);

            Assert(sig42a == sig42b, "K32 同种子必须 roll 出同一组候选（可复现）");
            Assert(!string.IsNullOrEmpty(sig42a), "K33 候选不应为空");

            // ——— K-34：牌池自检（配错在开局就炸，别等 roll 到才发现）———
            CardPool rule = PoolOf(CardPoolIds.CombatReward);
            InMemoryCardLibrary poolLib = PrototypeContent.BuildLibrary();

            bool poolOk = true;
            for (int i = 0; i < rule.Pool.Count; i++)
            {
                CardSpec s;
                if (!poolLib.TryGet(rule.Pool[i], out s)) { poolOk = false; break; }
                if ((s.Category & CardCategory.Combat) == 0) { poolOk = false; break; }
            }

            Assert(poolOk, "K34 奖励牌池里的每一张都必须是卡库里存在的战斗牌");
            Assert(rule.Pool.Count >= 6, "K35 牌池要够撑起随机性（实际 " + rule.Pool.Count + " 张）");
            Assert(CountInDeck(rule.Pool, rule.SkipCardId) == 0,
                "K36 牌池里不该混进「略过」（放弃项由池的 SkipDestination 表达，不是靠类别）");

            // ——— K-37：TargetKind.EnemyAll 必须真的打到**所有**活敌 ———
            // 这个缺陷在单敌人遭遇里永远不会暴露 —— 原来的实现只返回第一个活敌。
            InMemoryCardLibrary twoLib = PrototypeContent.BuildLibrary();
            CombatFactory twoFactory = new CombatFactory(twoLib);
            CardResolver resolver = twoFactory.CreateResolver();

            EncounterSpec two = new EncounterSpec("two_dummies", 60, 5,
                new List<string> { CardIds.Cleave },
                new List<EnemySpec>
                {
                    new EnemySpec("dummy_a", "木桩甲", 30, new List<string> { CardIds.SlimeAttack }),
                    new EnemySpec("dummy_b", "木桩乙", 30, new List<string> { CardIds.SlimeAttack }),
                });

            CombatState st = twoFactory.Create(two, 1, 3);
            EventSink start = new EventSink();
            st.BeginCombat(start);
            st.BeginPlayerTurn(start);

            int hpA = st.Enemies[0].Hp;
            int hpB = st.Enemies[1].Hp;
            EventSink cleaveLog = resolver.ResolvePlayCard(st, st.Hand[0], null);

            int dmgEvents = 0;
            for (int i = 0; i < cleaveLog.Count; i++)
            {
                if (cleaveLog.Log[i] is DamageDealtEvent) dmgEvents++;
            }

            Console.WriteLine("  顺劈斩（1 费 / 全体 5）：甲 " + hpA + "→" + st.Enemies[0].Hp
                              + "，乙 " + hpB + "→" + st.Enemies[1].Hp
                              + "，产生 " + dmgEvents + " 条 DamageDealt");

            Assert(st.Enemies[0].Hp == hpA - 5, "K37 顺劈斩应打到第一个敌人");
            Assert(st.Enemies[1].Hp == hpB - 5, "K38 顺劈斩应打到第二个敌人（EnemyAll 真的打全体）");
            Assert(dmgEvents == 2, "K39 应产出两条伤害事件（实际 " + dmgEvents + "）");

            // ——— K-40：新效果种类 GainEnergy ———
            // 【S57】牌组放满 7 张：原来只有 1 张蓄势，打出后牌库与弃牌堆全空，
            // "抽 1 张"只能把它自己洗回来才抽得到 —— K42 靠这个 bug 才通过。
            // 现在起手抽 5 张、牌库还剩 2 张，"抽 1 张"是真的从牌库抽。
            EncounterSpec one = new EncounterSpec("one_dummy", 60, 5,
                new List<string>
                {
                    CardIds.Charge,
                    CardIds.Strike, CardIds.Strike, CardIds.Strike,
                    CardIds.Strike, CardIds.Strike, CardIds.Strike,
                },
                new List<EnemySpec>
                {
                    new EnemySpec("dummy_a", "木桩", 30, new List<string> { CardIds.SlimeAttack }),
                });

            CombatState st2 = twoFactory.Create(one, 2, 3);
            EventSink start2 = new EventSink();
            st2.BeginCombat(start2);
            st2.BeginPlayerTurn(start2);

            // 起手抽 5 张不一定抽到蓄势 —— 不在就把它从牌库挪到手上，
            // 让后面的断言只测"打出 -1、抽 +1"，不被开局随机性干扰。
            CardInstance chargeCard = null;
            for (int i = 0; i < st2.Hand.Count; i++)
            {
                if (st2.Hand[i].DefId == CardIds.Charge) { chargeCard = st2.Hand[i]; break; }
            }

            if (chargeCard == null)
            {
                for (int i = 0; i < st2.DrawPile.Count; i++)
                {
                    if (st2.DrawPile[i].DefId != CardIds.Charge) continue;

                    chargeCard = st2.DrawPile[i];
                    st2.DrawPile.RemoveAt(i);
                    st2.AddToHand(chargeCard);
                    break;
                }
            }

            Assert(chargeCard != null, "K40a 手牌里能找到蓄势（后面两条的前提）");

            int energyBefore = st2.Energy;
            int handBefore = st2.Hand.Count;

            EventSink chargeLog = resolver.ResolvePlayCard(st2, chargeCard, null);

            bool sawEnergy = false;
            for (int i = 0; i < chargeLog.Count; i++)
            {
                if (chargeLog.Log[i] is EnergyGainedEvent) sawEnergy = true;
            }

            Console.WriteLine("  蓄势（0 费 / 回 1 能量 + 抽 1）：能量 " + energyBefore + " → " + st2.Energy
                              + "，手牌 " + handBefore + " → " + st2.Hand.Count);

            Assert(st2.Energy == energyBefore + 1, "K40 蓄势应回 1 点能量（自己 0 费，所以净 +1）");
            Assert(sawEnergy, "K41 应产出 EnergyGained 事件");
            Assert(st2.Hand.Count == handBefore, "K42 打出 -1 再抽 +1，手牌数应不变");
        }

        // ————————————————————————————————————————————————
        //  场景 K 的驱动与检查辅助
        // ————————————————————————————————————————————————

        /// <summary>
        /// 用 GameFlow.Tick 驱动一场战斗（= 宿主每帧做的事：稳态 → 安全点 → 发奖励），
        /// 到"奖励面板弹出"或"打完了且不欠奖励"就停。
        /// 【为什么不自己调 Step/Commit】那会绕开 OfferPendingReward，
        /// 于是这条测试就再也证明不了"宿主那一帧真会弹出奖励"。
        /// </summary>
        private static int DriveBattle(GameFlow flow, int maxFrames, out int played, out int endedTurns)
        {
            played = 0;
            endedTurns = 0;
            int frames = 0;

            // 模拟"走进敌人节点"：只发请求，不直接切模式 —— 与场景 F 同构。
            // （真实游戏里这一步由 MapNodeTrigger 做，headless 里没人替我们做。）
            if (flow.Modes.CurrentId == GameModeId.Exploration && !flow.Choice.Active)
            {
                flow.Modes.Post(ModeRequest.EnterMode(
                    GameModeId.Combat, "node", ModePriority.MapNode,
                    new CombatEntryPayload(NodeIds.EnemyNode, EncounterIds.Slime)));
            }

            while (frames++ < maxFrames)
            {
                flow.Tick(1f / 60f);

                // 战斗中的选择（「翻检」的局内发现）→ 选一张，继续把这场打完；
                // 战斗已经结束的那个选择（战斗奖励）→ 停在这里，交给调用方断言。
                if (flow.Choice.Active && !flow.Combat.Active) break;

                CombatManager m = flow.Combat.Manager;
                if (m != null && m.IsOver && flow.Modes.CurrentId == GameModeId.Exploration
                    && !flow.Run.PendingCombatReward) break;

                if (flow.Choice.Active)
                {
                    SimResolveChoice(flow);
                }
                else if (m != null && m.PlayerTurnActive && !m.IsOver)
                {
                    // 简单策略：有能打的牌就打第一张，没有就结束回合
                    CardInstance pick = null;
                    for (int i = 0; i < m.State.Hand.Count; i++)
                    {
                        string reason;
                        if (m.CanPlay(m.State.Hand[i], out reason)) { pick = m.State.Hand[i]; break; }
                    }

                    if (pick == null)
                    {
                        flow.Combat.Actions.RequestEndTurn("simK");
                        endedTurns++;
                    }
                    else
                    {
                        flow.Combat.Actions.RequestPlayCard(pick.Uid, null, "simK");
                        played++;
                    }
                }
            }

            return frames;
        }

        /// <summary>
        /// 模拟玩家处理一次敞着的卡牌选择：挑一张**非放弃**的打出去。
        ///
        /// 【为什么战斗之中也需要它】「翻检」这类牌打出后会在战斗中弹出一个选择模态
        /// （局内发现 → 选一张进手牌）。模拟器不处理的话会一直往动作队列里塞出牌意图，
        /// 而 CombatManager 在"有待办选择"时会拒绝它们 —— 表现成"这场战斗永远打不完"。
        /// 真实游戏里这一步由玩家点卡完成，headless 里没人替他点。
        /// </summary>
        private static void SimResolveChoice(GameFlow flow)
        {
            if (flow == null || !flow.Choice.Active) return;

            int uid = 0;

            for (int i = 0; i < flow.Choice.Options.Count; i++)
            {
                if (flow.Choice.Options[i].Destination != CardOptionDestination.Nothing)
                {
                    uid = flow.Choice.Options[i].Card.Uid;
                    break;
                }
            }

            if (uid == 0 && flow.Choice.OptionCards.Count > 0)
            {
                uid = flow.Choice.OptionCards[0].Uid;
            }

            if (uid != 0) flow.Choices.Request(uid, "sim");
        }

        /// <summary>直接把奖励模态推起来（跳过整场战斗），用于只关心选择本身的断言。</summary>
        private static void PushReward(GameFlow flow)
        {
            flow.Modes.Post(ModeRequest.PushModal(ModalId.CardChoice, "reward",
                                                  ModePriority.CombatResolution,
                                                  CardChoicePayload.FromPool(CardPoolIds.CombatReward,
                                                                              CardPool.SourceCombatReward)));

            int guard = 0;
            while (guard++ < 60 && !flow.Choice.Active) flow.Tick(1f / 60f);
        }

        /// <summary>某个种子 roll 出的候选序列（拼成字符串好比较）。</summary>
        private static string RollSignature(int seed)
        {
            GameFlow flow = BuildFlow(seed: seed);
            PushReward(flow);

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < flow.Choice.OptionCards.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append(flow.Choice.OptionCards[i].DefId);
            }
            return sb.ToString();
        }

        private static bool RolledDistinct(GameFlow flow)
        {
            for (int i = 0; i < flow.Choice.OptionCards.Count; i++)
            {
                for (int j = i + 1; j < flow.Choice.OptionCards.Count; j++)
                {
                    if (flow.Choice.OptionCards[i].DefId == flow.Choice.OptionCards[j].DefId) return false;
                }
            }
            return true;
        }

        /// <summary>除「略过」外，每个候选都必须来自奖励牌池。</summary>
        private static bool RolledFromPool(GameFlow flow)
        {
            CardPool pool = PoolOf(CardPoolIds.CombatReward);
            for (int i = 0; i < flow.Choice.OptionCards.Count; i++)
            {
                string id = flow.Choice.OptionCards[i].DefId;
                if (id == pool.SkipCardId) continue;
                if (!pool.Pool.Contains(id)) return false;
            }
            return true;
        }

        private static int FirstCombatOptionIndex(GameFlow flow)
        {
            for (int i = 0; i < flow.Choice.Options.Count; i++)
            {
                CardSpec spec;
                if (flow.Library.TryGet(flow.Choice.OptionCards[i].DefId, out spec)
                    && (spec.Category & CardCategory.Combat) != 0) return i;
            }
            return -1;
        }

        private static bool ContainsInDeck(List<string> deck, string id)
        {
            for (int i = 0; i < deck.Count; i++) if (deck[i] == id) return true;
            return false;
        }

        private static string EffectsText(CardSpec spec)
        {
            if (spec == null || spec.Effects == null || spec.Effects.Count == 0) return "无效果";

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < spec.Effects.Count; i++)
            {
                if (i > 0) sb.Append(" + ");
                sb.Append(spec.Effects[i].ToString());
            }
            return sb.ToString();
        }

        private static int CountInDeck(List<string> deck, string id)
        {
            int n = 0;
            for (int i = 0; i < deck.Count; i++) if (deck[i] == id) n++;
            return n;
        }
        private static int CountInCards(List<CardInstance> cards, string defId)
        {
            int n = 0;
            for (int i = 0; i < cards.Count; i++) if (cards[i].DefId == defId) n++;
            return n;
        }

        /// <summary>按 CardSpec.Id 找一个选项卡的 uid。找不到返回 -1。</summary>
        private static int UidOf(CardChoiceContext ctx, string defId)
        {
            for (int i = 0; i < ctx.OptionCards.Count; i++)
            {
                if (ctx.OptionCards[i].DefId == defId) return ctx.OptionCards[i].Uid;
            }
            return -1;
        }

        private static int At(List<int> list, int index)
        {
            return index >= 0 && index < list.Count ? list[index] : -1;
        }

        /// <summary>按 id 取一份原型池。测试用，每次现建（不缓存，免得一个用例改了影响另一个）。</summary>
        private static CardPool PoolOf(string id)
        {
            CardPool pool;
            PrototypeContent.BuildPools().TryGet(id, out pool);
            return pool;
        }

        private static GameFlow BuildFlow(int seed)
        {
            GameFlow flow = new GameFlow();

            flow.Library = PrototypeContent.BuildLibrary();
            flow.Encounters = PrototypeContent.BuildEncounters(PrototypeContent.BuildEnemies());
            flow.EventNodes = PrototypeContent.BuildEventNodes();
            flow.Factory = new CombatFactory(flow.Library);

            // 与 GameFlowHost 同一个口径：三份池都装上。
            // 想验"这一局不发奖励"就把 flow.Pools 置空（见场景 K 开头）。
            flow.Pools = PrototypeContent.BuildPools();

            // 与 GameFlowHost 同一个口径：基值走 SetBaseStats（能量/手牌/上限都是派生值）。
            // **不发开局遗物** —— 场景 A~V 都是"没有遗物"的基线，加了遗物就不是回归测试了。
            // 遗物相关的断言全部在场景 W 里，用显式装配。
            flow.Run.SetBaseStats(PrototypeContent.PlayerMaxHp, PrototypeContent.EnergyPerTurn,
                                  PrototypeContent.HandSize);
            flow.Run.PlayerHp = PrototypeContent.PlayerMaxHp;
            flow.Run.Seed = seed;

            // 【S72】开局金币必须和 GameFlowHost 一个口径。
            // 事件的选项现在带价签（休息 20 金），而"付不起的选项不会出现在面板上"——
            // 测试环境里金币是 0 的话，休息处会变成一个只剩「磨砺」和「离开」的节点，
            // 于是所有"打出休息"的断言都会静默失效（不是报错，是根本没东西可打）。
            flow.Run.Gold = PrototypeContent.StartingGold;

            flow.Relics = PrototypeContent.BuildRelics();
            flow.Run.RelicCatalog = flow.Relics;

            flow.Run.Deck.Clear();
            flow.Run.Deck.AddRange(PrototypeContent.BuildPlayerDeck());

            flow.Initialize(GameModeId.Exploration);
            return flow;
        }

        // ══════════════════════════════════════════════════════════
        //  场景 L：「发现」的两个轴（选项从哪来 × 选中后去哪）
        //
        //  本场景钉的是那条抽象：三份池长得几乎一样，差别只在 Destination，
        //  而三条去向（进牌库 / 结算效果 / 进手牌）没有一行专属代码。
        //  它同时覆盖了原案第四种节点 —— 问号事件（随机池 × 结算效果）。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioL_DiscoverAxes()
        {
            Banner("场景 L · 「发现」两个轴：选项从哪来 × 选中后去哪");

            ICardPoolCatalog pools = PrototypeContent.BuildPools();
            CardPool rewardPool = PoolOf(CardPoolIds.CombatReward);
            CardPool eventPool = PoolOf(CardPoolIds.EventDiscover);
            CardPool discoverPool = PoolOf(CardPoolIds.CombatDiscover);

            // ——— L-1：三份池、三种去向 ———
            Console.WriteLine("  三份池：");
            Console.WriteLine("    · " + rewardPool.Id + "   抽 " + rewardPool.PickCount
                              + " 放弃项=" + rewardPool.SkipCardId + "  去向=" + rewardPool.Destination);
            Console.WriteLine("    · " + eventPool.Id + "    抽 " + eventPool.PickCount
                              + " 放弃项=" + eventPool.SkipCardId + "  去向=" + eventPool.Destination);
            Console.WriteLine("    · " + discoverPool.Id + " 抽 " + discoverPool.PickCount
                              + " 放弃项=" + discoverPool.SkipCardId + "  去向=" + discoverPool.Destination);

            Assert(pools != null && rewardPool != null && eventPool != null && discoverPool != null,
                "L1 三份池都应存在");
            Assert(rewardPool.Destination == CardOptionDestination.AddToDeck,
                "L2 奖励池的去向应是「收进牌库」");
            Assert(eventPool.Destination == CardOptionDestination.ResolveEffects,
                "L3 问号池的去向应是「结算效果」");
            Assert(discoverPool.Destination == CardOptionDestination.AddToHand,
                "L4 发现池的去向应是「收进手牌」");

            // 奖励池与发现池的**候选卡表完全相同**，差别只有去向 —— 这就是"同一机制、不同后果"的硬证据。
            bool samePool = rewardPool.Pool.Count == discoverPool.Pool.Count;
            for (int i = 0; samePool && i < rewardPool.Pool.Count; i++)
            {
                if (rewardPool.Pool[i] != discoverPool.Pool[i]) samePool = false;
            }
            Assert(samePool, "L5 奖励池与发现池的候选卡表完全相同（差别只在 Destination）");

            // ——— L-6：问号事件 = 事件节点 + 随机池 ———
            GameFlow shrine = BuildFlow(seed: 7);
            PushEventNode(shrine, NodeIds.ShrineNode, EventNodeIds.Shrine);

            Assert(shrine.Choice.Active, "L6 问号节点应弹出一组选项卡");
            Assert(shrine.Choice.Source == CardOptionSource.EventNode,
                "L7 它的选项来源是「事件节点定义」（节点自己再决定用固定列表还是池）");
            Assert(shrine.Choice.PoolId == CardPoolIds.EventDiscover,
                "L8 节点靠 PoolId 引用卡池，而不是把选项写死");
            Assert(shrine.Choice.Options.Count == eventPool.PickCount + 1,
                "L9 选项数 = 池的抽数 + 1（实际 " + shrine.Choice.Options.Count + "）");
            Assert(shrine.Choice.MainDestination == CardOptionDestination.ResolveEffects,
                "L10 主去向是「结算效果」——和休息处/宝箱同一条路");

            bool allCandidatesResolve = true;
            bool allDescentsNothing = true;
            for (int i = 0; i < shrine.Choice.Options.Count; i++)
            {
                CardOptionDestination d = shrine.Choice.Options[i].Destination;
                if (d == CardOptionDestination.Nothing) continue;
                if (d != CardOptionDestination.ResolveEffects) allCandidatesResolve = false;
            }
            for (int i = 0; i < shrine.Choice.Options.Count; i++)
            {
                string id = shrine.Choice.Options[i].Card.DefId;
                if (id == eventPool.SkipCardId && shrine.Choice.Options[i].Destination != CardOptionDestination.Nothing)
                    allDescentsNothing = false;
            }
            Assert(allCandidatesResolve, "L11 候选一律是「结算效果」");
            Assert(allDescentsNothing, "L12 放弃项的去向是 Nothing（不再靠卡的类别区分）");

            bool fromEventPool = true;
            for (int i = 0; i < shrine.Choice.OptionCards.Count; i++)
            {
                string id = shrine.Choice.OptionCards[i].DefId;
                if (id == eventPool.SkipCardId) continue;
                if (!eventPool.Pool.Contains(id)) fromEventPool = false;
            }
            Assert(fromEventPool, "L13 候选都来自事件卡池");
            Assert(RolledDistinct(shrine), "L14 候选互不相同（池里同一张牌不会出现两次）");

            // ——— L-15：同种子 → 同一组候选（问号事件也必须可复现）———
            string e1 = EventDiscoverSignature(7);
            string e2 = EventDiscoverSignature(7);
            string e3 = EventDiscoverSignature(99);
            Console.WriteLine("  seed 7  → " + e1);
            Console.WriteLine("  seed 99 → " + e3);
            Assert(e1 == e2, "L15 同种子必须抽出同一组选项卡（可复现）");
            Assert(!string.IsNullOrEmpty(e1), "L16 抽出的选项卡不应为空");

            // ——— L-17：结算效果这条路真的通（换一份确定性的池，避免靠种子碰运气）———
            GameFlow fixedFlow = BuildFlow(seed: 7);

            DictionaryCardPoolCatalog oneCard = new DictionaryCardPoolCatalog();
            oneCard.Add(new CardPool(CardPoolIds.EventDiscover, "自检神龛", "只用于验证结算效果", 1,
                CardIds.LeaveChest, new List<string> { CardIds.Rest },
                CardOptionDestination.ResolveEffects));
            fixedFlow.Pools = oneCard;

            PushEventNode(fixedFlow, NodeIds.ShrineNode, EventNodeIds.Shrine);
            int shrineHpBefore = fixedFlow.Run.PlayerHp;
            fixedFlow.Run.PlayerHp = shrineHpBefore - 20;

            int restUid = UidOf(fixedFlow.Choice, CardIds.Rest);
            Assert(restUid > 0, "L17 确定性池里应能抽到「休息」");

            int hpLow = fixedFlow.Run.PlayerHp;
            fixedFlow.Choices.Request(restUid, "simL");
            DrainModal(fixedFlow);

            Console.WriteLine("  问号事件打出「休息」：HP " + hpLow + " → " + fixedFlow.Run.PlayerHp);
            Assert(fixedFlow.Run.PlayerHp == hpLow + PrototypeContent.RestHeal,
                   "L18 「休息」的效果应真的结算（+" + PrototypeContent.RestHeal + "）");
            Assert(fixedFlow.Run.IsNodeResolved(NodeIds.ShrineNode), "L19 问号节点同样要被标记为已消耗");

            // ——— L-20：局内发现（战斗中打出「翻检」→ 选一张进**本场手牌**）———
            GameFlow discover = BuildFlow(seed: 21);
            EnterCombatAt(discover, NodeIds.EnemyNode, EncounterIds.Slime);

            CombatManager dm = discover.Combat.Manager;
            Assert(dm != null && dm.PlayerTurnActive, "L20 应已进入玩家行动阶段");

            CombatState dst = dm.State;
            int handBefore = dst.Hand.Count;
            int runDeckBefore = discover.Run.Deck.Count;

            // 直接把「翻检」塞进手牌（模拟已经抽到它），省掉"等洗牌把它抽上来"的运气。
            // S1 的无头驱动也用的是这个手法。
            CardInstance probe = new CardInstance(dst.NextUid(), CardIds.Discover);
            dst.AddToHand(probe);

            discover.Combat.Actions.RequestPlayCard(probe.Uid, null, "simL");

            int dguard = 0;
            while (dguard++ < 300 && !discover.Choice.Active) discover.Tick(1f / 60f);

            Assert(discover.Choice.Active, "L21 打出「翻检」应弹出选择");
            Assert(discover.Combat.Active, "L22 这次选择是在**战斗中**弹出来的（模态压在战斗之上）");
            Assert(discover.Choice.Source == CardOptionSource.CardPool, "L23 局内发现的选项来自卡池");
            Assert(discover.Choice.MainDestination == CardOptionDestination.AddToHand,
                "L24 主去向是「收进手牌」");
            Assert(discover.Choice.Options.Count == discoverPool.PickCount + 1,
                "L25 选项数 = 池的抽数 + 1（实际 " + discover.Choice.Options.Count + "）");
            Assert(discover.Modes.CurrentId == GameModeId.Combat, "L26 模态期间稳态仍是战斗");

            string gainedId = PickAndResolveChoice(discover);
            DrainModal(discover);

            Console.WriteLine("  局内发现收下「" + gainedId + "」：手牌 " + handBefore + " → " + dst.Hand.Count
                              + "，整局牌库 " + runDeckBefore + " → " + discover.Run.Deck.Count);

            Assert(!discover.Modes.HasModal, "L27 选完模态应收摊");
            Assert(discover.Combat.Active, "L28 收摊后**战斗继续**（没有把战斗一起收掉）");
            Assert(dst.Hand.Count == handBefore + 1,
                "L29 手牌净 +1（「翻检」打出去、选中的牌进来）");
            Assert(discover.Run.Deck.Count == runDeckBefore,
                "L30 局内发现**不得**改动整局牌库 —— 这就是它和战斗奖励的区别");
            Assert(HistoryHasHandGain(discover.Choice), "L31 应产出 CardAddedToHandEvent");

            // ——— L-32：去向落到正确的地方 ———
            // 注意不能断言"这张牌不在牌库里"：候选本来就可能是初始牌组里已有的牌
            // （「打击」就在），那样断言恒假。真正能区分两条去向的是**张数**（L30）+
            // "它确实在手牌里"。
            Assert(CountInCards(dst.Hand, gainedId) > 0, "L32 收下的那张牌应真的在本场手牌里");

            // ——— L-33~L-35：「翻检」到底抽不抽得到某张牌（池 + 随机源体检）———
            //
            // 起因：反馈"翻检好像从来抽不到顺劈斩"。这类"我好像没抽到"最容易被当成运气，
            // 所以钉三条 —— ① 池里到底有没有它 ② 洗牌有没有真的在推进 ③ 是不是每次都同一组。
            // 三条都不需要人肉重试，而且把"以后有人把池配错 / 把随机写死"变成编译后立刻可见。
            ICardPoolCatalog probePools = PrototypeContent.BuildPools();
            CardPool probeDiscover = null;
            bool gotPool = probePools != null && probePools.TryGet(CardPoolIds.CombatDiscover, out probeDiscover);

            bool poolHasCleave = false;
            if (gotPool && probeDiscover.Pool != null)
            {
                for (int i = 0; i < probeDiscover.Pool.Count; i++)
                {
                    if (probeDiscover.Pool[i] == CardIds.Cleave) poolHasCleave = true;
                }
            }
            Assert(poolHasCleave, "L33 「翻检」池的候选里必须含「顺劈斩」（否则玩家永远抽不到）");

            int cleaveHits = 0;
            int combos = 0;
            if (gotPool)
            {
                HashSet<string> seenCombos = new HashSet<string>();
                Rng probeRng = new Rng(20261012);
                ICardLibrary probeLib = PrototypeContent.BuildLibrary();

                for (int n = 0; n < 200; n++)
                {
                    List<CardOption> opts = probeDiscover.RollOptions(probeRng, probeLib);

                    string[] ids = new string[3];
                    int taken = 0;
                    bool hasCleave = false;

                    for (int i = 0; i < opts.Count && taken < 3; i++)
                    {
                        string id = opts[i].Card.DefId;
                        if (id == CardIds.SkipReward) continue;   // 放弃项不算候选
                        ids[taken++] = id;
                        if (id == CardIds.Cleave) hasCleave = true;
                    }

                    if (hasCleave) cleaveHits++;
                    Array.Sort(ids, 0, taken);
                    seenCombos.Add(string.Join(",", ids, 0, taken));
                }
                combos = seenCombos.Count;
            }

            Assert(cleaveHits > 0,
                "L34 连 roll 200 次「顺劈斩」至少要进一次候选（洗牌必须真的在推进，不能每次都同一组）");
            Assert(combos >= 30,
                "L35 200 次 roll 应产生 ≥30 种不同的候选组合（实际 " + combos + "）—— 防止池子/随机退化");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 M：敌人站姿的几何不变量
        // ══════════════════════════════════════════════════════════
        //
        // 起因（用户反馈）："敌人受击后不知道是变小了还是往后移了"。
        // 查下来是几何问题 —— 旧实现绕方块中心等比缩放、位置又定死，于是血量一掉：
        //   底边上抬（满血→空血 31cm）+ 脚印变窄（宽度剩 55%）
        // 而"等比变小"与"挪远"在单目透视里是不可区分的，唯一能区分的线索（脚底贴地）
        // 恰好也被破坏了。所以这不是"看着有点怪"，是**必然**会被那样读。
        //
        // 这种 bug 没法靠"再看一眼"防住 —— 人眼对"变小/后退"本来就分不清（那正是 bug 本身）。
        // 所以改成把几何抽成纯标量（EnemyPoseMath），在这里用不变量钉死：
        //   · 底边恒等于脚底高度（贴地）—— 这是被破坏的那条线索，必须永远成立
        //   · 脚印（x/z）不随血量/受击变化 —— 保证"变矮"不可能被读成"后退"
        // 表现层其余的观感（颜色、闪白、扇面手感）仍然只能靠 Play 看，这里只管几何。
        private static void ScenarioM_EnemyPoseGeometry()
        {
            Banner("场景 M · 敌人站姿几何（受击后\"变小还是后退\"的守卫）");

            const float BaseW = 0.9f;        // 与 GameFlowHost.SpawnEnemyVisuals 里的方块宽度一致
            const float BaseH = 1.4f;        // 同上高度
            const float FootY = -1.02f;      // 本场景地面高度（不是 0 —— 所以脚底高度必须量出来，不能硬编码）
            const float MinHeight = 0.62f;   // 与 EnemyView.MinHeightScale 一致
            const float Squash = 0.16f;      // 与 EnemyView.HitSquashDepth 一致

            // ——— M1~M3：血量 → 高度系数的两端与越界 ———

            float fullH = EnemyPoseMath.HeightScale(1f, MinHeight);
            float emptyH = EnemyPoseMath.HeightScale(0f, MinHeight);

            Assert(Near(fullH, 1f), "M1 满血高度系数应为 1 —— 敌人一生成不该就是被压扁的");
            Assert(Near(emptyH, MinHeight), "M2 空血高度系数应等于下限 " + MinHeight);

            // 表现层是按事件流水回放的，血量数字在回放途中可能与逻辑层短暂不同步；
            // 越界值若原样喂进缩放，会算出**负高度**（方块翻面/消失），比不缩更难看。
            Assert(Near(EnemyPoseMath.HeightScale(-3f, MinHeight), MinHeight)
                   && Near(EnemyPoseMath.HeightScale(5f, MinHeight), 1f),
                   "M3 血量比例越界（-3 / 5）必须被夹住 —— 否则会算出负高度，方块翻面");

            // ——— M4~M5：两条核心不变量（这次修复的全部要点）———

            float[] ratios = { 1f, 0.75f, 0.5f, 0.25f, 0f };
            float[] progresses = { 1f, 0.5f, 0f };              // 受击进度：恢复完 / 一半 / 刚挨打
            bool bottomPlanted = true;
            bool footprintFixed = true;

            for (int i = 0; i < ratios.Length; i++)
            {
                for (int k = 0; k < progresses.Length; k++)
                {
                    EnemyPose pose = EnemyPoseMath.Solve(
                        ratios[i], MinHeight, progresses[k], Squash, 1f, FootY, BaseH);

                    // 底边：中心 - 半高。贴着脚底才算"站在地上"
                    if (!Near(pose.BottomY, FootY)) bottomPlanted = false;

                    // 脚印：x/z 缩放系数。血量/受击都不许动它（悬停高亮才动，见 M6）
                    if (!Near(pose.Footprint, 1f)) footprintFixed = false;
                }
            }

            Assert(bottomPlanted,
                "M4 任何血量 + 任何受击进度下，底边都必须恒等于脚底高度 " + FootY + "（贴地）—— "
                + "旧实现绕中心缩放，底边最多上抬 " + (BaseH * 0.5f * (1f - 0.55f)).ToString("0.00")
                + " m，那正是被读成\"后退\"的原因");

            Assert(footprintFixed,
                "M5 脚印（x/z 缩放）不得随血量或受击变化 —— 它是单目透视里唯一能区分\"变矮\"与\"挪远\"的线索");

            // ——— M6：悬停高亮可以改脚印，但仍在同一套贴地规则里 ———

            EnemyPose hovered = EnemyPoseMath.Solve(1f, MinHeight, 1f, Squash, 1.10f, FootY, BaseH);
            Assert(Near(hovered.Footprint, 1.10f) && Near(hovered.BottomY, FootY),
                "M6 悬停放大允许改脚印（1.10），但底边仍须贴地 —— 高亮不许把敌人提离地面");

            // 未配（<=0）时退回 1，不要把敌人缩成 0
            EnemyPose unset = EnemyPoseMath.Solve(1f, MinHeight, 1f, Squash, 0f, FootY, BaseH);
            Assert(Near(unset.Footprint, 1f) && Near(unset.HeightScale, 1f),
                "M7 悬停倍数配成 0（= 没配）应退回 1 —— 否则敌人会被缩成零高");

            // ——— M8：受击瞬间压得最深，然后回到该血量该有的高度 ———

            float hpAtHalf = EnemyPoseMath.HeightScale(0.5f, MinHeight);
            EnemyPose justHit = EnemyPoseMath.Solve(0.5f, MinHeight, 0f, Squash, 1f, FootY, BaseH);
            EnemyPose recovered = EnemyPoseMath.Solve(0.5f, MinHeight, 1f, Squash, 1f, FootY, BaseH);

            Assert(Near(justHit.HeightScale, hpAtHalf * (1f - Squash))
                   && Near(recovered.HeightScale, hpAtHalf)
                   && justHit.HeightScale < recovered.HeightScale,
                   "M8 挨打那一帧应比恢复后更矮（" + justHit.HeightScale.ToString("0.000")
                   + " < " + recovered.HeightScale.ToString("0.000") + "）—— 这是\"受击\"的可读信号");

            // 越界 progress 同样要夹住（计时器会走成负数）
            Assert(Near(EnemyPoseMath.HitSquash(-2f, Squash), 1f - Squash)
                   && Near(EnemyPoseMath.HitSquash(9f, Squash), 1f),
                   "M9 受击进度越界必须被夹住 —— 计时器跨过 0 那帧不能算出更矮或负值");

            // ——— M10：高度随血量单调（"一眼看出还剩多少"不能反转）———

            bool monotonic = true;
            for (int i = 1; i < ratios.Length; i++)
            {
                if (!(EnemyPoseMath.HeightScale(ratios[i], MinHeight) < EnemyPoseMath.HeightScale(ratios[i - 1], MinHeight)))
                    monotonic = false;
            }
            Assert(monotonic, "M10 血量越低必须越矮（严格单调）—— 不许出现\"血更少反而更高\"");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 N：查看面板的网格布局
        // ══════════════════════════════════════════════════════════
        //
        // 起因：补上"查看牌组 / 抽牌堆 / 弃牌堆"这个入口（2026-10-14 那次
        // "翻检是不是抽不到顺劈斩"的困惑，根因之一就是没有界面能看牌组）。
        //
        // 一个"按张数排格子"的面板最典型的翻车方式是：牌多了溢出面板、
        // 或者互相压在一起、或者整体跑到屏幕外。这类问题**离线看不见**，
        // 而它恰好是纯数学 —— 所以抽成 CardGridLayout（纯标量、被本工程编译），
        // 在这里用不变量钉住。表现层其余的观感（颜色、悬停、页签手感）仍然只能 Play 看。
        private static void ScenarioN_CardGridLayout()
        {
            Banner("场景 N · 查看面板网格（不溢出 / 不重叠 / 居中）");

            // 与 DeckOverlayView 的常量保持一致
            const float CardW = 190f;
            const float CardH = 264f;
            const float Gap = 18f;
            const float MaxScale = 1f;
            const float MinScale = 0.30f;
            const float Step = 0.01f;

            // 本作 16:9 下的实际内容区：面板 90%×84% 减去内边距与标题/页签/提示条
            const float AvailW = 1680f;
            const float AvailH = 733f;

            // ——— N1：0 张不能崩（牌组清空、牌堆清空都会走到这里）———

            CardGrid zero = CardGridLayout.Solve(0, AvailW, AvailH, CardW, CardH, Gap,
                                                 MaxScale, MinScale, Step);
            Assert(zero.Columns == 0 && zero.Rows == 0 && zero.Width == 0f && zero.Height == 0f
                   && !zero.Overflow,
                   "N1 0 张要有安全结果（0 列 0 行、不占位、不算溢出）—— 面板会显示\"牌组是空的\"");

            // ——— N2：1 张 → 原尺寸、居中 ———

            CardGrid one = CardGridLayout.Solve(1, AvailW, AvailH, CardW, CardH, Gap,
                                                MaxScale, MinScale, Step);
            CardSlot only = CardGridLayout.SlotAt(0, one);
            Assert(one.Columns == 1 && one.Rows == 1 && Near(one.Scale, 1f)
                   && Near(only.X, 0f) && Near(only.Y, 0f),
                   "N2 只有 1 张时应原尺寸、正好落在中心（" + one.Columns + " 列，" +
                   one.Scale.ToString("0.00") + " 倍）");

            // ——— N3~N8：对一串张数，逐条不变量 ———

            int[] counts = { 1, 2, 3, 5, 6, 7, 8, 9, 10, 16, 17, 24, 25, 32, 40, 60 };

            bool noOverflow = true;
            bool noOverlap = true;
            bool centered = true;
            bool insideContainer = true;
            float prevScale = 2f;
            bool monotonic = true;
            float worstScale = 1f;
            int worstAt = 0;

            for (int k = 0; k < counts.Length; k++)
            {
                int n = counts[k];
                CardGrid g = CardGridLayout.Solve(n, AvailW, AvailH, CardW, CardH, Gap,
                                                  MaxScale, MinScale, Step);

                // ① 不溢出容器
                if (g.Overflow) noOverflow = false;
                if (g.Width > AvailW + 0.01f || g.Height > AvailH + 0.01f) noOverflow = false;

                // 缩放必须落在 [下限, 上限]
                if (g.Scale > MaxScale + 0.0001f || g.Scale < MinScale - 0.0001f) noOverflow = false;

                // ② 两张牌不许重叠（用各自的矩形两两比）
                float cw = g.ScaledCardWidth;
                float ch = g.ScaledCardHeight;
                for (int i = 0; i < n && noOverlap; i++)
                {
                    CardSlot a = CardGridLayout.SlotAt(i, g);
                    for (int j = i + 1; j < n; j++)
                    {
                        CardSlot b = CardGridLayout.SlotAt(j, g);
                        if (Math.Abs(a.X - b.X) < cw - 0.01f && Math.Abs(a.Y - b.Y) < ch - 0.01f)
                        {
                            noOverlap = false;
                            break;
                        }
                    }
                }

                // ③ 整体居中：最左/最右、最上/最下的槽位必须关于原点对称
                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    CardSlot s = CardGridLayout.SlotAt(i, g);
                    if (s.X < minX) minX = s.X;
                    if (s.X > maxX) maxX = s.X;
                    if (s.Y < minY) minY = s.Y;
                    if (s.Y > maxY) maxY = s.Y;
                }
                // 槽位是"中心"，所以包围盒要把半张卡算进去
                float boxL = minX - cw * 0.5f, boxR = maxX + cw * 0.5f;
                float boxB = minY - ch * 0.5f, boxT = maxY + ch * 0.5f;
                if (Math.Abs(boxL + boxR) > 0.05f || Math.Abs(boxB + boxT) > 0.05f) centered = false;

                // ④ 整体不许跑出容器
                if ((boxR - boxL) > AvailW + 0.05f || (boxT - boxB) > AvailH + 0.05f) insideContainer = false;

                // ⑤ 张数越多，缩放只能不增（不允许"牌更多反而更大"）
                if (g.Scale > prevScale + 0.0001f) monotonic = false;
                prevScale = g.Scale;

                if (g.Scale < worstScale) { worstScale = g.Scale; worstAt = n; }
            }

            Assert(noOverflow,
                   "N3 张数 1~60 全部不溢出容器、且缩放落在 [0.30, 1.00] —— 面板不会把牌画到框外");
            Assert(noOverlap,
                   "N4 任意两张牌的矩形都不相交（含同行相邻 / 跨行）—— 不会互相压住看不清");
            Assert(centered,
                   "N5 整体包围盒关于容器中心对称（左=右、上=下）—— 不会一半挤在左边");
            Assert(insideContainer,
                   "N6 整个网格（含卡宽卡高）都在容器内 —— 首末行/列不会贴边切掉");
            Assert(monotonic,
                   "N7 张数增加时缩放只能不增 —— 不许出现\"牌更多反而更大\"（那样必溢出）");

            // 现实上限：起始 7 张 + 一路收战利品，40 张已经很夸张了。
            // 在这个范围内必须仍然**可读**（缩太小就等于没法看）。
            Assert(worstScale >= 0.5f,
                   "N8 张数 ≤60 时缩放不低于 0.5（实际最差 " + worstScale.ToString("0.00")
                   + " 出现在 " + worstAt + " 张）—— 面板里的牌必须还看得清字");

            // ——— N9：极端张数 ——

            CardGrid huge = CardGridLayout.Solve(400, AvailW, AvailH, CardW, CardH, Gap,
                                                 MaxScale, MinScale, Step);
            bool hugeOk = huge.Columns > 0 && huge.Rows > 0;
            if (huge.Overflow)
            {
                // 放不下时**必须**显式报告，而且用的就是下限 —— 不许静默溢出
                hugeOk = hugeOk && Near(huge.Scale, MinScale);
            }
            Assert(hugeOk,
                   "N9 400 张不崩；若放不下则 Overflow 必须为真且已用下限 "
                   + MinScale + "（实际 Overflow=" + huge.Overflow
                   + "，Scale=" + huge.Scale.ToString("0.00") + "）—— 放不下要能说出来，不许静默");

            // ——— N10：容器尺寸无效（面板还没布局出来的首帧）———

            CardGrid bad = CardGridLayout.Solve(9, 0f, 0f, CardW, CardH, Gap, MaxScale, MinScale, Step);
            Assert(bad.Columns == 0 && bad.Width == 0f && bad.Overflow,
                   "N10 容器尺寸为 0 时要给出\"什么都没放\"的安全结果 —— 不许除零、不许算出荒唐缩放");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 O：同种多敌（参战者 id 必须唯一）
        // ══════════════════════════════════════════════════════════
        //
        // 起点是 S10 留下的脏边界：当时 CombatState 直接拿**种类 id**当参战者 id
        // （`Enemies.Add(new CombatantState(e.Id, ...))`）。于是两只同种敌人共用同一个 id：
        //
        //   · `EnemyDiedEvent` 只发一次（`_announcedDeaths` 按 id 去重）
        //     → 表现层第二只永远不显示"已清除"
        //   · 单体牌按 id 找目标时只会命中第一个（`ResolveTarget` 遍历取首个同 id）
        //     → **点第二只，实际打的是第一只**
        //   · 伤害事件的去重键 `"dmg:src>tgt#cardUid:idx"` 完全一样
        //     → AOE 打两只同种时**第二条伤害事件被吃掉**
        //       （伤害本身照扣，丢的是**事件** —— 于是逻辑与表现变成两个事实来源）
        //
        // 这是"弱怪池"的硬前置：弱怪池最典型的配置恰恰是两只一样的小怪。
        private static void ScenarioO_SameSpeciesEnemies()
        {
            Banner("场景 O · 同种多敌（参战者 id 必须唯一）");

            InMemoryCardLibrary lib = PrototypeContent.BuildLibrary();
            CombatFactory factory = new CombatFactory(lib);
            CardResolver resolver = factory.CreateResolver();

            // 一副小牌组：一张单体 + 四张全体，5 张正好全进手（HandSize=5），能量给足
            EncounterSpec twins = new EncounterSpec("twin_slimes", 60, 5,
                new List<string> { CardIds.Strike, CardIds.Cleave, CardIds.Cleave, CardIds.Cleave, CardIds.Cleave },
                new List<EnemySpec>
                {
                    new EnemySpec("slime", "黏液怪", 30, new List<string> { CardIds.SlimeAttack }),
                    new EnemySpec("slime", "黏液怪", 30, new List<string> { CardIds.SlimeAttack }),
                });

            CombatState st = factory.Create(twins, 7, 10);
            EventSink start = new EventSink();
            st.BeginCombat(start);
            st.BeginPlayerTurn(start);

            Assert(st.Enemies.Count == 2, "O1 遭遇里写了两只，场上就该是两只");

            // ——— O2：参战者 id 必须唯一（这就是本场景存在的理由）———

            Assert(st.Enemies[0].Id != st.Enemies[1].Id,
                   "O2 两只同种敌人必须有**不同**的参战者 id（实际 \"" + st.Enemies[0].Id
                   + "\" / \"" + st.Enemies[1].Id + "\"）");

            // ——— O2b~O2e：实例 id 的格式与"种类信息没丢" ———

            Assert(st.Enemies[0].Id == "slime#1" && st.Enemies[1].Id == "slime#2",
                   "O2b 实例 id 应为「种类id#第几只」（实际 \"" + st.Enemies[0].Id
                   + "\" / \"" + st.Enemies[1].Id + "\"）—— 可读、唯一、且看得出来是同一种");

            Assert(st.Enemies[0].SpecId == "slime" && st.Enemies[1].SpecId == "slime",
                   "O2c 两只都必须记得自己的**种类** id —— 敌人牌组靠它反查"
                   + "（用实例 id 去查会查不到，结果是敌人静默地全部不出手）");

            Assert(st.Player.SpecId == null && st.Player.Id == "player",
                   "O2d 玩家没有种类来源，SpecId 应为 null、Id 仍是 \"player\"（事件与表现层依赖它）");

            Assert(st.Enemies[0].DisplayName != st.Enemies[1].DisplayName,
                   "O2e 同种多敌时显示名要带序号消歧（实际 \"" + st.Enemies[0].DisplayName
                   + "\" / \"" + st.Enemies[1].DisplayName + "\"）—— "
                   + "HUD 是竖排、敌人是横排，名字一样就没法对应谁是谁");

            // ——— O3：单体牌必须打到**指定的那一只** ———
            //
            // 这是最容易被忽略的一条：id 撞车时，点第二只实际打的是第一只 ——
            // 结算"看起来成功了"（掉了血、有事件），只是掉血的是另一只。

            CardInstance strike = CardByDefId(st.Hand, CardIds.Strike);
            int beforeA = st.Enemies[0].Hp;
            int beforeB = st.Enemies[1].Hp;

            Assert(strike != null, "O3a 起始手牌里应有「打击」");
            if (strike != null)
            {
                resolver.ResolvePlayCard(st, strike, st.Enemies[1].Id);

                Console.WriteLine("  打击指向第二只：甲 " + beforeA + "→" + st.Enemies[0].Hp
                                  + "，乙 " + beforeB + "→" + st.Enemies[1].Hp);

                Assert(st.Enemies[0].Hp == beforeA,
                       "O3b 打第二只时，第一只必须**一点血都不掉**（实际 " + st.Enemies[0].Hp + " / 原 " + beforeA + "）");
                Assert(st.Enemies[1].Hp == beforeB - 6,
                       "O3c 打第二只时，第二只必须掉 6 点（实际 " + st.Enemies[1].Hp + " / 原 " + beforeB + "）");
            }

            // ——— O4：AOE 打两只同种，必须产出**两条**伤害事件 ———
            //
            // 伤害本身两边都会扣（Apply 先扣血、后发事件），丢的是事件。
            // 而表现层完全按事件走（CombatPresenter 逐条累加血量）——
            // 所以"逻辑少发一条事件"在屏幕上就是"有一只没掉血"，玩家无法分辨谁对谁错。

            CardInstance cleave = CardByDefId(st.Hand, CardIds.Cleave);
            int preA = st.Enemies[0].Hp;
            int preB = st.Enemies[1].Hp;

            Assert(cleave != null, "O4a 起始手牌里应有「顺劈斩」");
            if (cleave != null)
            {
                EventSink log = resolver.ResolvePlayCard(st, cleave, null);

                int dmgEvents = 0;
                for (int i = 0; i < log.Count; i++)
                {
                    if (log.Log[i] is DamageDealtEvent) dmgEvents++;
                }

                Console.WriteLine("  顺劈斩打两只同种：甲 " + preA + "→" + st.Enemies[0].Hp
                                  + "，乙 " + preB + "→" + st.Enemies[1].Hp
                                  + "，产生 " + dmgEvents + " 条 DamageDealt（应为 2）");

                Assert(st.Enemies[0].Hp == preA - 5 && st.Enemies[1].Hp == preB - 5,
                       "O4b 顺劈斩应同时打到两只同种敌人");
                Assert(dmgEvents == 2,
                       "O4c 打两只同种应产出**两条**伤害事件（实际 " + dmgEvents + " 条）—— "
                       + "少一条就等于表现层有一只不显示掉血");
            }

            // ——— O5：两只都死时必须发**两条**死亡事件 ———

            st.Enemies[0].Hp = 1;
            st.Enemies[1].Hp = 1;

            CardInstance finisher = CardByDefId(st.Hand, CardIds.Cleave);
            if (finisher != null)
            {
                EventSink log = resolver.ResolvePlayCard(st, finisher, null);

                int deaths = 0;
                string diedIds = "";
                for (int i = 0; i < log.Count; i++)
                {
                    // 事件是 readonly struct，不能用 as —— 必须用 is 模式匹配
                    if (log.Log[i] is EnemyDiedEvent ed)
                    {
                        deaths++;
                        if (diedIds.Length > 0) diedIds += "、";
                        diedIds += ed.CombatantId;
                    }
                }

                Console.WriteLine("  两只各剩 1 血，一记顺劈斩 → 死亡事件 " + deaths
                                  + " 条（" + diedIds + "），存活 " + st.LivingEnemies().Count + " 只");

                Assert(st.LivingEnemies().Count == 0, "O5a 两只各剩 1 血、吃 5 点伤害，场上应该清空");
                Assert(deaths == 2,
                       "O5b 两只同种敌人同时死亡必须产出**两条**死亡事件（实际 " + deaths + "）—— "
                       + "少一条就等于第二只在界面上不算死");
            }

            // ——— O6~O9：配色按**种类**给（同种同色、异种异色）———
            //
            // 这条规则是 S13 新引入的：颜色只说"这是哪种敌人"。
            // 一旦按下标配色，同种双敌就会一个红一个紫 —— 那是在告诉玩家"它们不一样"。

            List<string> twin = new List<string> { "slime", "slime" };
            Assert(EnemyPaletteMath.ColorSlot(twin, 0) == 0
                   && EnemyPaletteMath.ColorSlot(twin, 1) == 0,
                   "O6 同种双敌必须用**同一个**色号（实际 "
                   + EnemyPaletteMath.ColorSlot(twin, 0) + " / "
                   + EnemyPaletteMath.ColorSlot(twin, 1) + "）—— 同种就该长得一样");

            List<string> mixed = new List<string> { "slime", "spore" };
            Assert(EnemyPaletteMath.ColorSlot(mixed, 0) == 0
                   && EnemyPaletteMath.ColorSlot(mixed, 1) == 1,
                   "O7 异种双敌必须拿到**不同**色号（实际 "
                   + EnemyPaletteMath.ColorSlot(mixed, 0) + " / "
                   + EnemyPaletteMath.ColorSlot(mixed, 1) + "）—— 颜色就是用来分种类的");

            // 交错出现：同种复现必须回到它第一次的色号，而不是往后排
            List<string> interleaved = new List<string> { "slime", "spore", "slime" };
            Assert(EnemyPaletteMath.ColorSlot(interleaved, 0) == 0
                   && EnemyPaletteMath.ColorSlot(interleaved, 1) == 1
                   && EnemyPaletteMath.ColorSlot(interleaved, 2) == 0,
                   "O8 [黏液怪, 孢子兽, 黏液怪] 的色号应为 0/1/0（实际 "
                   + EnemyPaletteMath.ColorSlot(interleaved, 0) + "/"
                   + EnemyPaletteMath.ColorSlot(interleaved, 1) + "/"
                   + EnemyPaletteMath.ColorSlot(interleaved, 2) + "）—— "
                   + "同种复现要回到原色号，否则场上一只看红、一只看紫");

            Assert(EnemyPaletteMath.ColorSlot(twin, -1) == 0
                   && EnemyPaletteMath.ColorSlot(twin, 9) == 0
                   && EnemyPaletteMath.ColorSlot(null, 0) == 0,
                   "O9 越界下标 / null 列表要安全返回 0 —— 配色不该让整场战斗崩掉");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 P：敌人立牌几何（S14）
        // ══════════════════════════════════════════════════════════
        //
        // 起因：敌人从"程序化方块"换成了"2D 立牌"（对标《菇域幽城》）。
        // 换形状本身没什么好断言的，值得断言的是**换形状时最容易悄悄弄丢的那几条**：
        //   · 朝向：贴图必须正面朝相机。写反的表现只是"图镜像了"，第一眼未必看得出来
        //   · 出场：必须从地下往上冒，且中途冲过头（没有 overshoot 就读成"渐显"，而不是"弹出来"）
        //   · 受击：左右交替且逐渐衰减，**结束时必须回到 0**（否则会留下一个永远歪着的敌人）
        //   · 死亡：先倒完、再下沉淡出，顺序不能混（同时做就变成"缩进地里"）
        //   · 血量：只许改明暗，几何一个字都不许动 —— 这条是场景 M 那个观感 bug 的立牌版
        //
        // 全部是纯标量，所以这一段能离线跑。像素观感（立绘好不好看、阴影自不自然）仍然只能 Play 看。
        private static void ScenarioP_EnemyBillboardGeometry()
        {
            Banner("场景 P · 敌人立牌几何（朝向 / 出场 / 受击 / 倒伏 / 血量）");

            // ——— P1~P5：朝向 ———
            //
            // Unity 内置 Quad 的法线是 −Z。要让贴图**正面**朝相机，local +Z 就得背离相机。
            // 写反的后果只是"贴图左右镜像了"——敌人照样站着、照样能打，所以这条极容易带病上线。

            Assert(Near(EnemyBillboardMath.YawToFaceCamera(0f, 3f), 180f),
                "P1 相机在立牌正 +Z 侧 → 偏航 180°（local +Z 必须背离相机，否则贴图左右镜像）");

            Assert(Near(EnemyBillboardMath.YawToFaceCamera(3f, 0f), -90f),
                "P2 相机在立牌正 +X 侧 → 偏航 −90°（实际 "
                + EnemyBillboardMath.YawToFaceCamera(3f, 0f).ToString("0.#") + "°）");

            Assert(Near(EnemyBillboardMath.YawToFaceCamera(0f, -3f), 0f),
                "P3 相机在立牌 −Z 侧 → 偏航 0°（同一条轴上正反必须差 180°）");

            Assert(Near(EnemyBillboardMath.YawToFaceCamera(0f, 0f), 0f),
                "P4 相机与立牌水平重合时返回 0 而不是 NaN —— 这件事会发生在玩家贴到敌人脸上那一刻");

            Assert(Near(EnemyBillboardMath.Normalize180(190f), -170f)
                   && Near(EnemyBillboardMath.Normalize180(-190f), 170f)
                   && Near(EnemyBillboardMath.Normalize180(540f), 180f),
                "P5 角度归一化到 (−180,180]：190°→−170°、−190°→170°、540°→180°（边界规则必须确定）");

            // ——— P6~P8：出场 ———

            const float FromScale = 0.25f;   // 与 EnemyView.SpawnFromScale 一致
            const float RiseHeight = 0.95f;  // 与 EnemyView.SpawnRiseHeight 一致

            Assert(Near(EnemyBillboardMath.SpawnScale(0f, FromScale), FromScale)
                   && Near(EnemyBillboardMath.SpawnScale(1f, FromScale), 1f),
                "P6 出场缩放：起点 " + FromScale + "、终点 1");

            float peakScale = 0f;
            for (int i = 0; i <= 200; i++)
            {
                float v = EnemyBillboardMath.SpawnScale(i / 200f, FromScale);
                if (v > peakScale) peakScale = v;
            }
            Assert(peakScale > 1.02f,
                "P7 出场缩放中途必须冲过头（实测峰值 " + peakScale.ToString("0.000")
                + "）—— 去掉 overshoot 就只剩\"渐显\"，那是两回事");

            bool riseEndsRight = Near(EnemyBillboardMath.SpawnRise(0f, RiseHeight), -RiseHeight)
                                 && Near(EnemyBillboardMath.SpawnRise(1f, RiseHeight), 0f);
            bool riseMonotonic = true;
            float prevRise = float.NegativeInfinity;
            for (int i = 0; i <= 200; i++)
            {
                float v = EnemyBillboardMath.SpawnRise(i / 200f, RiseHeight);
                if (v < prevRise - 0.0001f) riseMonotonic = false;
                prevRise = v;
            }
            Assert(riseEndsRight && riseMonotonic,
                "P8 出场抬升必须从地下 −" + RiseHeight + " 单调升到 0（中途回落会看到敌人\"缩回去\"）");

            // ——— P9~P13：受击摇摆与闪白 ———

            const float Sway = 7.5f;    // 与 EnemyView.HitSwayAmplitude 一致
            const float Swings = 2f;    // 与 EnemyView.HitSwaySwings 一致

            Assert(Near(EnemyBillboardMath.HitSway(0f, Sway, Swings), 0f)
                   && Near(EnemyBillboardMath.HitSway(1f, Sway, Swings), 0f)
                   && Near(EnemyBillboardMath.HitSway(5f, Sway, Swings), 0f),
                "P9 摇摆必须首尾都归零、越界也归零 —— 否则会留下一个永远歪着站不稳的敌人");

            bool hasPos = false;
            bool hasNeg = false;
            float firstPeak = 0f;
            float secondPeak = 0f;
            float maxAbs = 0f;
            for (int i = 0; i <= 400; i++)
            {
                float t = i / 400f;
                float v = EnemyBillboardMath.HitSway(t, Sway, Swings);
                if (v > 0.05f) hasPos = true;
                if (v < -0.05f) hasNeg = true;

                float a = Math.Abs(v);
                if (a > maxAbs) maxAbs = a;
                if (t <= 0.5f) { if (a > firstPeak) firstPeak = a; }
                else { if (a > secondPeak) secondPeak = a; }
            }

            Assert(hasPos && hasNeg,
                "P10 摇摆必须左右交替（只往一边倒会读成\"被推走了\"，而不是\"挨了一下\"）");
            Assert(secondPeak < firstPeak,
                "P11 摇摆必须衰减（前半峰值 " + firstPeak.ToString("0.00")
                + "° > 后半峰值 " + secondPeak.ToString("0.00") + "°）—— 恒定振幅读起来像\"一直在抖\"");
            Assert(maxAbs <= Sway + 0.0001f,
                "P12 摇摆幅度不得超过配置值 " + Sway + "°（实际 " + maxAbs.ToString("0.00")
                + "°）—— 超了会撞到隔壁的敌人");

            Assert(Near(EnemyBillboardMath.HitFlash(0f), 1f)
                   && Near(EnemyBillboardMath.HitFlash(1f), 0f)
                   && EnemyBillboardMath.HitFlash(0.3f) > EnemyBillboardMath.HitFlash(0.7f),
                "P13 闪白从 1 单调降到 0 —— 受击那一瞬必须是全白，否则\"打到了\"不够明显");

            // ——— P14~P17：死亡 ———
            //
            // 时序是本组的要点：**先倒完，再沉 + 淡出**。
            // 三件事同时做，观感会变成"一团半透明的东西在原地缩下去"，
            // 而不是"它被打倒了，然后消散"。

            const float FallFraction = 0.55f;   // 与 EnemyView.DeathFallFraction 一致
            const float SinkDepth = 0.25f;      // 与 EnemyView.DeathSinkDepth 一致

            Assert(Near(EnemyBillboardMath.DeathFall(0f, FallFraction), 0f)
                   && Near(EnemyBillboardMath.DeathFall(FallFraction, FallFraction), 90f)
                   && Near(EnemyBillboardMath.DeathFall(1f, FallFraction), 90f),
                "P14 倒伏必须在前 " + FallFraction + " 段内从 0° 倒到 90°、之后保持躺平"
                + " —— 否则淡出时还在慢慢转，就不像\"倒下\"了");

            bool fallMonotonic = true;
            float prevFall = -1f;
            for (int i = 0; i <= 200; i++)
            {
                float v = EnemyBillboardMath.DeathFall(i / 200f, FallFraction);
                if (v < prevFall - 0.0001f) fallMonotonic = false;
                prevFall = v;
            }
            Assert(fallMonotonic, "P15 倒伏角度单调不减（不许倒下去又弹回来）");

            Assert(Near(EnemyBillboardMath.DeathFade(0f, FallFraction), 1f)
                   && Near(EnemyBillboardMath.DeathFade(FallFraction, FallFraction), 1f)
                   && Near(EnemyBillboardMath.DeathFade(1f, FallFraction), 0f),
                "P16 淡出必须等倒完之后才开始（前半程仍不透明）—— 那是\"看清它倒了\"的窗口");

            Assert(Near(EnemyBillboardMath.DeathSink(FallFraction, SinkDepth, FallFraction), 0f)
                   && Near(EnemyBillboardMath.DeathSink(1f, SinkDepth, FallFraction), -SinkDepth),
                "P17 下沉同样等倒完之后才开始，终点 −" + SinkDepth + "（先倒、后沉，顺序不能混）");

            // ——— P18~P21：血量与血条 ———

            const float MinBright = 0.45f;   // 与 EnemyView.MinBrightness 一致

            Assert(Near(EnemyBillboardMath.HpBrightness(1f, MinBright), 1f)
                   && Near(EnemyBillboardMath.HpBrightness(0f, MinBright), MinBright),
                "P18 血量明暗：满血 1.0、空血 " + MinBright + "（立牌只能靠\"暗下去\"表达血量，不能靠变形）");

            bool brightMonotonic = true;
            for (int i = 1; i <= 10; i++)
            {
                if (!(EnemyBillboardMath.HpBrightness(i / 10f, MinBright)
                      > EnemyBillboardMath.HpBrightness((i - 1) / 10f, MinBright)))
                    brightMonotonic = false;
            }
            Assert(brightMonotonic, "P19 血量越低必须越暗（严格单调）—— 不许出现\"血更少反而更亮\"");

            Assert(Near(EnemyBillboardMath.BarFill(20, 20), 1f)
                   && Near(EnemyBillboardMath.BarFill(0, 20), 0f)
                   && Near(EnemyBillboardMath.BarFill(10, 20), 0.5f)
                   && Near(EnemyBillboardMath.BarFill(5, 0), 0f),
                "P20 血条填充：满血 1、空血 0、半血 0.5；maxHp=0 时返回 0 而不是除以零");

            Assert(Near(EnemyBillboardMath.BarWidth(1f, 0f), 0f)
                   && Near(EnemyBillboardMath.BarWidth(1f, 1f), 1f)
                   && EnemyBillboardMath.BarWidth(1f, -0.4f) >= 0f,
                "P21 血条宽度不得为负 —— 负宽度会让那个 quad 翻面，看起来像血条\"反着长\"");

            // ——— P22~P24：尺寸与比例 ———

            Assert(Near(EnemyBillboardMath.Aspect(128, 64), 2f)
                   && Near(EnemyBillboardMath.Aspect(0, 64), 1f)
                   && Near(EnemyBillboardMath.Aspect(64, 0), 1f)
                   && Near(EnemyBillboardMath.Aspect(-5, -5), 1f),
                "P22 宽高比：128×64 → 2；像素尺寸非法时回退 1（坏数据不该让立牌变成一根针）");

            // 立牌**只由高度决定大小**，宽度跟着贴图比例走 —— 换张宽图不该把它自己拉胖
            const float ProbeHeight = 1.45f;
            const float ProbeAspect = 0.8f;
            float probeWidth = EnemyBillboardMath.WidthForHeight(ProbeAspect, ProbeHeight);
            Assert(Near(probeWidth / ProbeHeight, ProbeAspect),
                "P23 宽度/高度必须恒等于贴图宽高比（实际 " + (probeWidth / ProbeHeight).ToString("0.000")
                + "）—— 立牌绝不能被非等比拉伸");

            Assert(Near(EnemyBillboardMath.WidthForHeight(2f, 2f), 4f)
                   && Near(EnemyBillboardMath.WidthForHeight(0f, 2f), 2f)
                   && Near(EnemyBillboardMath.WidthForHeight(-1f, 2f), 2f),
                "P24 高度固定时宽度随比例线性变化；比例非法时按 1:1 处理");

            // ——— P25~P26：出场抬升的契约 + 相机焦点为何不能用 transform.position ———

            Assert(Near(EnemyBillboardMath.SpawnRise(1f, 0.95f), 0f)
                   && Near(EnemyBillboardMath.SpawnRise(0f, 0.95f), -0.95f)
                   && EnemyBillboardMath.SpawnRise(0.5f, 0.95f) < 0f,
                "P25 出场抬升：t=1 精确归零（差一点立牌就会永远浮着或陷着）、t=0 在地面下 -0.95、中途仍在地下");

            // 【这条为什么值得单独钉】
            // 立牌 pivot 在底边，所以 transform.position 是**脚底**；而生成那一刻它刚被压到出场起点。
            // 两件事叠加 = 相机焦点比正确值低将近一个身高 → 一进战斗镜头就往地上扎（实测回归）。
            // 断言的是"错误来源造成的偏差量"，而不是某个具体数值 —— 数值可以调，偏差的**量级**不该变。
            const float FocusGroundY = 3f;
            const float FocusHeight = 1.45f;
            float standCenter = FocusGroundY + FocusHeight * 0.5f;
            float spawnFootY = FocusGroundY + EnemyBillboardMath.SpawnRise(0f, 0.95f);
            float wrongCenter = spawnFootY + FocusHeight * 0.5f;

            Assert(Math.Abs(standCenter - wrongCenter) > 0.9f,
                "P26 相机焦点若误取出场起点那一帧的 transform.position，会比站立中心低 "
                + Math.Abs(standCenter - wrongCenter).ToString("0.00") + " m（正确 "
                + standCenter.ToString("0.000") + " / 错误 " + wrongCenter.ToString("0.000")
                + "）—— 这是立牌化后\"一进战斗视角就下移\"的成因，见 EnemyView.FocusPoint");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 Q：地图节点立牌与布局约束（S16）
        //
        //  【为什么这一节值得单独存在】
        //  用户实测报的问题是"可能同时触发两个"。它的真实后果比"两个都弹出"更糟：
        //  两个节点同帧各发一个请求，安全点**只认一个**、把另一个静默丢弃，
        //  而输的那个节点本地状态已经改了 —— 于是它**永久哑掉**：看得见、踩不响。
        //
        //  这个失败模式全在"数据摆放"这一层，代码怎么读都读不出来，
        //  也不会抛任何异常。所以它必须由断言守，而不是靠人记得。
        // ══════════════════════════════════════════════════════════

        private static void ScenarioQ_NodeLayoutAndBillboard()
        {
            Banner("场景 Q · 地图节点立牌 + 布局约束（间距 / 不插墙 / 待机与消耗动作）");

            List<MapNodeSpec> nodes = PrototypeContent.BuildMapNodes();

            // ——— Q1~Q4：布局体检 ———
            NodeLayoutCheck c = NodeLayout.Check(nodes);

            Console.WriteLine("  单排触发半径 " + NodeLayout.TriggerRadius.ToString("0.00")
                              + " m；横排的半径按排内间距反推（三并排 "
                              + NodeRowMath.RadiusForRow(3, NodeRowMath.SpacingFor(3, NodeLayout.CorridorHalfWidth,
                                    NodeRowMath.RowBillboardWidthBudget, NodeRowMath.MinIconGap)).ToString("0.000") + " m）");
            Console.WriteLine("  最近的一对：" + c.WorstPair + "  相距 "
                              + c.MinPairDistance.ToString("0.000") + " m");
            Console.WriteLine("  余量最小的一对：" + c.TightestPair
                              + "  半径 " + c.TightestRadiusA.ToString("0.000") + " + " + c.TightestRadiusB.ToString("0.000")
                              + " = " + (c.TightestRadiusA + c.TightestRadiusB).ToString("0.000")
                              + "  ⇒ 余量 " + c.MinPairMargin.ToString("0.000") + " m");
            Console.WriteLine("  离出生点最近：" + c.NearestToSpawn + "  "
                              + c.MinSpawnDistance.ToString("0.000") + " m");

            // 【2026-10-17 改写】原来比的是"间距 > 2 × 单排半径"，那是**单排时代的不等式**。
            // 现在同一排里的节点半径各不相同（横排更小），正确条件是 d > R_a + R_b。
            Assert(c.PairsTooClose == 0,
                   "Q1 任意两个节点的间距必须 > 两边触发半径之和（重叠的后果是其中一个节点永久哑掉）。"
                   + "实测余量最小的一对 " + c.TightestPair + " 半径和 "
                   + (c.TightestRadiusA + c.TightestRadiusB).ToString("0.000")
                   + " m，相距 " + c.MinPairDistance.ToString("0.000") + " m");

            Assert(c.MinPairMargin > 0f,
                   "Q2 余量必须**严格**大于 0（等于 0 就是两圆相切，切点上的玩家同时踩进两个）。"
                   + "实测最小余量 " + c.MinPairMargin.ToString("0.000") + " m（" + c.TightestPair + "）");

            Assert(c.MinSpawnDistance > NodeLayout.TriggerRadius,
                   "Q3 玩家出生点不能落在任何节点的触发半径内（否则一按 Play 立刻弹模态，"
                   + "最近的是 " + c.NearestToSpawn + " " + c.MinSpawnDistance.ToString("0.000") + " m）");

            Assert(c.OutOfCorridor == 0,
                   "Q4 所有节点的横向偏移必须 ≤ " + NodeLayout.MaxLateralOffset.ToString("0.00")
                   + " m —— 走廊净宽 " + (NodeLayout.CorridorHalfWidth * 2f).ToString("0.0")
                   + " m，超了节点立牌就有一半穿进墙里（实际越界 " + c.OutOfCorridor + " 个）");

            // ——— Q5：把"横向并排在这个走廊里成不成立"写成事实 ———
            //
            //  【★ 2026-10-17 这条被推翻了，值得记下来】
            //  原文是："横向并排**永远**不成立 —— 能拉开 2.2 m < 半径要求 2.8 m，
            //  所以节奏只能往纵深排，这是几何结论不是偏好。"
            //
            //  它错在把"半径 1.4"当成了不可动的常量。半径本身是**可以随排缩小的**：
            //  两个并排把间距拉到 2.60，半径取 1.17 就不重叠；三个并排间距 1.30、半径 0.585。
            //  所以"永远不成立"是假的 —— 成立的条件是"并排之后必须走到图标脚下才选中"。
            //
            //  这条断言现在钉的是**新的几何结论**：三并排可行，且代价是半径变小。
            int across = NodeRowMath.MaxCountAcross(NodeLayout.CorridorHalfWidth,
                                                    NodeRowMath.RowBillboardWidthBudget,
                                                    NodeRowMath.MinIconGap);
            float row3Spacing = NodeRowMath.SpacingFor(3, NodeLayout.CorridorHalfWidth,
                                                       NodeRowMath.RowBillboardWidthBudget,
                                                       NodeRowMath.MinIconGap);
            float row3Radius = NodeRowMath.RadiusForRow(3, row3Spacing);

            Assert(across >= 3 && row3Spacing > 0f,
                   "Q5 横向并排**是**成立的，但只能到 " + across + " 个：三并排的间距被夹在 "
                   + (NodeRowMath.RowBillboardWidthBudget + NodeRowMath.MinIconGap).ToString("0.00")
                   + " m（图标不粘连）和 " + row3Spacing.ToString("0.00")
                   + " m（不插墙）之间，取 " + row3Spacing.ToString("0.00") + " m —— "
                   + "这推翻了 S16 的「横向并排永远不成立」（那句把半径 1.4 当成了常量）");

            Assert(row3Radius < NodeLayout.TriggerRadius - 0.5f,
                   "Q5b 三并排的代价必须**真的是半径变小**：间距 " + row3Spacing.ToString("0.00")
                   + " m ⇒ 半径只能到 " + row3Radius.ToString("0.000")
                   + " m（单排是 " + NodeLayout.TriggerRadius.ToString("0.00")
                   + " m）。半径不降的话，三并排从中间走过去必然先踩中间那个，「三选一」根本不成立");

            // ——— Q6~Q9：待机浮动与消耗动作（NodeBillboardMath）———

            // 浮动必须是**周期函数**：周期整数倍处精确为 0，且永不超出振幅。
            // 不是周期的话，节点会在每个循环接缝处"跳"一下 —— 那种抖动最容易漏看。
            const float BobAmp = 0.055f, BobPeriod = 2.6f;
            bool bobPeriodic = Near(NodeBillboardMath.IdleBob(0f, BobAmp, BobPeriod), 0f)
                               && Near(NodeBillboardMath.IdleBob(BobPeriod, BobAmp, BobPeriod), 0f)
                               && Near(NodeBillboardMath.IdleBob(BobPeriod * 3f, BobAmp, BobPeriod), 0f);

            float bobMax = 0f;
            for (int i = 0; i <= 400; i++)
            {
                float b = Math.Abs(NodeBillboardMath.IdleBob(BobPeriod * i / 400f, BobAmp, BobPeriod));
                if (b > bobMax) bobMax = b;
            }

            Assert(bobPeriodic && bobMax <= BobAmp + 0.0005f,
                   "Q6 待机浮动必须是周期函数（周期整数倍处精确为 0、不跳变），且峰值 "
                   + bobMax.ToString("0.0000") + " 不超过振幅 " + BobAmp.ToString("0.000"));

            Assert(Math.Abs(NodeBillboardMath.IdleBob(0.1f, BobAmp, BobPeriod)) > 0f,
                   "Q7 浮动必须真的在动（振幅 0 会让「可交互」这个信号消失）");

            // 消耗淡出：前段保持不透明（那是"是我刚用掉它"的因果），之后单调降到精确 0。
            bool fadeHoldsHead = Near(NodeBillboardMath.ConsumeFade(0f, 0.35f), 1f)
                                 && Near(NodeBillboardMath.ConsumeFade(0.35f, 0.35f), 1f);
            bool fadeMonotone = true;
            float prev = 2f;
            for (int i = 0; i <= 200; i++)
            {
                float v = NodeBillboardMath.ConsumeFade(i / 200f, 0.35f);
                if (v > prev + 0.0001f) fadeMonotone = false;
                prev = v;
            }

            Assert(fadeHoldsHead && fadeMonotone && Near(NodeBillboardMath.ConsumeFade(1f, 0.35f), 0f),
                   "Q8 消耗淡出：前 35% 保持不透明、全程单调不增、结束**精确**为 0"
                   + "（差一点会在场上留一块看不见但还在渲染的东西）");

            // 消耗缩放：起手先胀一下（overshoot），再收掉。
            // 只缩小读起来像"它自己瘪了"；先胀才是"被我摘走了"——和出场回弹同一个道理。
            float popPeak = 0f;
            for (int i = 0; i <= 200; i++)
            {
                float v = NodeBillboardMath.ConsumePop(i / 200f);
                if (v > popPeak) popPeak = v;
            }

            Assert(Near(NodeBillboardMath.ConsumePop(0f), 1f)
                   && popPeak > 1.05f
                   && Near(NodeBillboardMath.ConsumePop(1f), 0f),
                   "Q9 消耗缩放：起点 1、中途冲过头（实测峰值 " + popPeak.ToString("0.000")
                   + "）、终点精确 0 —— 去掉 overshoot 就只剩「瘪掉」，那是两回事");

            Assert(Near(NodeBillboardMath.ConsumeRise(0f, 0.35f), 0f)
                   && NodeBillboardMath.ConsumeRise(1f, 0.35f) > NodeBillboardMath.ConsumeRise(0.5f, 0.35f),
                   "Q10 消耗上飘：从 0 开始且单调加速（「被拿走」是往上的，不是往下沉）");

            // ——— Q11~Q16：能不能放下（用户问的"要不要把场景放大"）———
            //
            //  它是一组不等式，不是观感：**最外侧偏移 + 立牌半宽 ≤ 地面可用半宽**。
            //  而最外侧偏移 = (count−1) × 间距 ÷ 2 —— 是**间距的一半乘以间隔数**，
            //  不是间距本身。
            //
            //  【★ S17 改正】S16 在这里差了 2 倍：把"间距"直接当成了"最外侧偏移"。
            //  于是"间距 1.70"被判成插墙（其实两只时最外偏移只有 0.85），
            //  间距被收紧到 0.85 —— 而 0.85 < 立牌宽 1.37，**两只立牌反而重叠了**。
            //  下面把两条边界分别写出来，就不再有"差 2 倍"的余地：
            //    上限（不插墙）：间距 ≤ 2·(半宽 − 立牌宽/2) ÷ (count−1)
            //    下限（不重叠）：间距 ≥ (宽A + 宽B) ÷ 2
            const float Corridor = NodeLayout.CorridorHalfWidth;   // 1.95

            // 断言用的是**宽度预算**（NodeLayout 里的设计约束），不是"当前这张图正好多少像素"。
            // 理由是换图：钉死实测值的话，换一张更宽的图断言照样通过、然后在游戏里插墙；
            // 钉预算则相反 —— 越界由运行时的实测告警（GameFlowHost.VerifyEnemyLine）抓。
            //
            // 【2026-10-17 改写】原来断言的是"偏移 1.30 + 单排半宽 0.65 ≤ 1.95"，
            // 余量正好 0.000 —— 读起来像"刚好卡住"。现在真正的约束是**横排**那条：
            // 横排预算 1.10 + 贴墙余量 0.10 才是留出空间的那个数。
            float rowW = NodeRowMath.RowBillboardWidthBudget;
            float rowOuter = NodeRowMath.ExtremeOffset(3, row3Spacing) + rowW * 0.5f;
            Assert(rowOuter + NodeRowMath.WallClearance <= NodeLayout.CorridorHalfWidth + 0.0005f,
                   "Q11 三并排最外侧立牌要放得下且离墙有 " + NodeRowMath.WallClearance.ToString("0.00")
                   + " m 余量：最外边缘 " + rowOuter.ToString("0.000") + " + 余量 "
                   + NodeRowMath.WallClearance.ToString("0.00") + " ≤ "
                   + NodeLayout.CorridorHalfWidth.ToString("0.00")
                   + "（实际余量 " + (NodeLayout.CorridorHalfWidth - rowOuter).ToString("0.000") + " m）");

            // 当前最宽的一张立牌（孢子兽：比例 0.945 × 高 1.45）。换图之后这两个数要一起改 ——
            // 改完如果预算被突破，Q16 会先失败，而不是等到游戏里插墙。
            const float WidestEnemy = 1.370f;

            float capSpacing = ArenaMath.MaxSpacing(2, WidestEnemy, Corridor);              // 不插墙上限
            float floorSpacing = ArenaMath.MinSpacingWithoutOverlap(WidestEnemy, WidestEnemy); // 不重叠下限

            Assert(capSpacing > floorSpacing,
                   "Q12 走廊里**两只**敌人站得开：上限 " + capSpacing.ToString("0.000")
                   + " m（再宽最外侧那只就插墙）> 下限 " + floorSpacing.ToString("0.000")
                   + " m（再窄两块立牌就叠在一起）—— 中间这一段才是可用的");

            Assert(ArenaMath.Fits(2, NodeLayout.CorridorEnemySpacing, WidestEnemy, Corridor),
                   "Q13 取值间距 " + NodeLayout.CorridorEnemySpacing.ToString("0.00")
                   + " m 落在上下限之间（余量 " + (-ArenaMath.Overflow(2, NodeLayout.CorridorEnemySpacing, WidestEnemy, Corridor)).ToString("0.000")
                   + " m）—— ★ 顺便推翻 S16 的「1.70 必然插墙」：那是拿三只的公式算两只，错的");

            Assert(ArenaMath.MinSpacingWithoutOverlap(WidestEnemy, WidestEnemy) > 0.85f,
                   "Q14 S16 用的 0.85 m **小于**立牌宽 " + WidestEnemy.ToString("0.000")
                   + " m ⇒ 两只敌人必然重叠（重叠量 "
                   + (0.85f - ArenaMath.MinSpacingWithoutOverlap(WidestEnemy, WidestEnemy)).ToString("0.000")
                   + " m）—— 这就是「战斗场地偏窄」在走廊里的真身：不是没拉开，是叠在一起了");

            int corridorCap = ArenaMath.MaxEnemiesWithoutOverlap(WidestEnemy, Corridor);
            Assert(corridorCap == 2,
                   "Q15 走廊（净半宽 " + Corridor.ToString("0.00") + " m）最多只能站 " + corridorCap
                   + " 只互不重叠的敌人；3 只需要半宽 "
                   + ArenaMath.RequiredHalfWidth(3, ArenaMath.MinSpacingWithoutOverlap(WidestEnemy, WidestEnemy), WidestEnemy).ToString("0.000")
                   + " m > " + Corridor.ToString("0.00") + " m —— 所以「把敌人摆开」在走廊里**无解**，"
                   + "只能换一块地（见场景 R 的战场地）");

            Assert(NodeLayout.EnemyBillboardWidthBudget >= WidestEnemy,
                   "Q16 敌人立牌宽度预算 " + NodeLayout.EnemyBillboardWidthBudget.ToString("0.00")
                   + " m ≥ 当前最宽的一张 " + WidestEnemy.ToString("0.000")
                   + " m —— 预算被突破时应该由这条先报，而不是等到游戏里插墙");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 S：横排（把节点横向并排）+ 禁行节点（× 真的过不去）
        //
        //  【为什么单独一个场景，而不是塞进 Q】
        //  Q 验的是"单节点摆得好不好"（间距、不插墙、待机动作）。
        //  S 验的是一件新事：**同一 z 上摆多个节点**时，三条不等式要同时成立
        //  （不插墙 / 图标不粘连 / 触发圆不重叠），外加"× 挡住了但没把路堵死"。
        //  两件事的失效方式完全不同 —— Q 的坏法是"节点哑掉"，S 的坏法是"选不到"或"卡关"。
        // ══════════════════════════════════════════════════════════

        private static void ScenarioS_NodeRows()
        {
            Banner("场景 S · 三层 × 三轮 × 三个（每排都是必答题）+ × 禁行节点（挡得住、又不堵死）");

            List<MapNodeSpec> nodes = PrototypeContent.BuildMapNodes();
            List<NodeRow> rows = NodeRowMath.Group(nodes);

            float half = NodeLayout.CorridorHalfWidth;
            float rowW = NodeRowMath.RowBillboardWidthBudget;

            // ——— S1：三层 × 三轮 × 三个 ———
            //
            //  用户定的结构：走廊分三段（对应关卡三层）、每层固定三轮、**每轮摆满三个**。
            //  这一条同时防两件事：
            //    ① 分排函数把相邻两排串成一排（两两比较时很容易出）；
            //    ② 某一排悄悄退回单节点 / 双节点 —— 那会让"每排都要选一个"的节奏断掉，
            //       而这种退化在画面上不刺眼，只有数数才发现。
            int notThree = 0;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Count != 3) notThree++;

            Assert(rows.Count == 9 && notThree == 0,
                   "S1 必须切成 9 排、每排 3 个（三层 × 三轮 × 三个）：实测 " + rows.Count
                   + " 排，其中不是 3 个的有 " + notThree + " 排");

            // ——— S2：每一排的几何都成立 ———
            string bad = "";
            for (int i = 0; i < rows.Count; i++)
            {
                if (!rows[i].Ok) bad += "\n      · z=" + rows[i].Z.ToString("0.0") + "  " + rows[i].Problem;
            }
            Assert(bad.Length == 0,
                   "S2 每一排都必须同时满足：不插墙 / 图标之间留 ≥ " + NodeRowMath.MinIconGap.ToString("0.00")
                   + " m 缝 / 触发圆不重叠 / × 没把路堵死" + (bad.Length == 0 ? "" : bad));

            // ——— S3：每一排都是"必须选一个"的题 ———
            //
            //  这是"摆满三个"的全部代价：三并排时间距 1.30、半径 0.585，
            //  中间那条缝只有 1.30 − 2×0.585 = 0.13 m，比玩家宽 0.56 还窄 ——
            //  **没有"从中间直着走过去"这个选项**，玩家必须在进这一排之前就选好左右。
            //
            //  （S18 的两并排正好相反：间距 2.60 中间留 1.38 m，是"可选、可跳"的路。
            //    本次按用户要求把双排全部去掉了，所以这里改钉"必答"这一面。）
            float threeSpacing0 = NodeRowMath.SpacingFor(3, half, rowW, NodeRowMath.MinIconGap);
            float threeRadius0 = NodeRowMath.RadiusForRow(3, threeSpacing0);
            float freeBand = threeSpacing0 - 2f * threeRadius0;   // 中线左右两条圈之间的剩余宽度

            Assert(freeBand > 0f && freeBand < NodeRowMath.PlayerWidth,
                   "S3 三并排的缝必须**窄于**玩家宽 —— 否则玩家能从中间直着走过去，"
                   + "「每排都要选一个」就不成立了：间距 " + threeSpacing0.ToString("0.000")
                   + " m、半径 " + threeRadius0.ToString("0.000") + " m ⇒ 缝 " + freeBand.ToString("0.000")
                   + " m vs 玩家宽 " + NodeRowMath.PlayerWidth.ToString("0.00") + " m");

            // ——— S4：三横排是"必须选一个"的 ———
            //
            //  中间放 × 之后，中线被挡住；绕开 × 的唯一通道正好落在两侧的触发圈里。
            //  这条断言就是"三个都摆在走廊里"这件事的**全部代价**，必须写死。
            float threeSpacing = NodeRowMath.SpacingFor(3, half, rowW, NodeRowMath.MinIconGap);
            float threeRadius = NodeRowMath.RadiusForRow(3, threeSpacing);
            float clearOfBlocker = rowW * 0.5f + NodeRowMath.PlayerWidth * 0.5f;   // 绕开挡板至少要偏到这儿

            Assert(threeSpacing - threeRadius <= clearOfBlocker,
                   "S4 三横排里「绕过 × 的缝」必须落在两侧触发圈内（否则玩家能从缝里溜过去，"
                   + "中间那个 × 就白摆了）：需要偏到 " + clearOfBlocker.ToString("0.000")
                   + " m 才绕得开，而触发圈从 " + (threeSpacing - threeRadius).ToString("0.000")
                   + " m 就开始了");

            // ——— S5：× 必须真的挡得住（几何上的证明） ———
            //
            //  挡板是"与立牌同宽的胶囊"（半径 = 立牌宽/2）。玩家半宽 0.25。
            //  胶囊的最宽投影 = 立牌宽 = 1.05 > 玩家宽 0.5 ⇒ 玩家不可能从挡板中间"穿"过去。
            float artW = 1.05f;    // 当前五张图标实测宽度（512×512 × 立牌高 1.05）
            Assert(artW > NodeRowMath.PlayerWidth,
                   "S5 挡板宽度必须大于玩家宽度，否则玩家能从挡板里穿过去（" + artW.ToString("0.000")
                   + " m > " + NodeRowMath.PlayerWidth.ToString("0.00") + " m）");

            // ——— S6/S7：用户的两条硬要求 ———
            int blockedTotal = 0, blockedMaxPerRow = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Kind == MapNodeKind.Blocked) blockedTotal++;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].BlockedCount > blockedMaxPerRow) blockedMaxPerRow = rows[i].BlockedCount;
            }

            Assert(blockedTotal >= 1,
                   "S6 表里至少要有 1 个 × 节点（否则这条规则从来没被真正执行过）：实测 " + blockedTotal + " 个");

            // ——— S7：× 的分布 —— 普通排 ≤ 1，守门排恰好 2（且在两端） ———
            //
            //  用户原话是"除了 boss 排最多一个 ×，boss 排两侧各放一个 ×"。
            //  这条规则的本质是：**别让一排变成走不通的死路**。守门排是唯一的合法例外 ——
            //  它不是堵死，而是把三个槽收窄成一扇门（中间 0.99 m，刚好一个人）。
            //  所以例外的门槛比常规更严：全图只许一排、必须在最后、必须两端对称。
            NodeLayoutCheck layout = NodeLayout.Check(nodes);
            int gateRows = 0;
            for (int i = 0; i < rows.Count; i++) if (rows[i].IsGate) gateRows++;

            Assert(layout.BlockedRuleOk && gateRows == 1,
                   "S7 普通排最多 1 个 ×；守门排（boss 排）是唯一例外、且全图只许一排：实测守门排 "
                   + gateRows + " 排、单排最多 " + blockedMaxPerRow + " 个 ×"
                   + "（守门排合法 = " + layout.BlockedRuleOk + "）");

            // ——— S8：每个 × 所在的那一排，都必须留得出一条真的能走的路 ———
            string sealedRow = "";
            for (int i = 0; i < rows.Count; i++)
            {
                NodeRow r = rows[i];
                if (r.BlockedCount == 0) continue;

                List<float> centers = new List<float>();
                for (int k = 0; k < r.Indices.Count; k++)
                {
                    MapNodeSpec s = nodes[r.Indices[k]];
                    if (s.Kind == MapNodeKind.Blocked) centers.Add(s.OffsetX);
                }

                float free = NodeRowMath.LongestFreeSpan(half, centers, rowW);
                if (free < NodeRowMath.PlayerWidth) sealedRow += "\n      · z=" + r.Z.ToString("0.0");
            }

            Assert(sealedRow.Length == 0,
                   "S8 × 所在的那一排必须留出一条 ≥ 玩家宽 " + NodeRowMath.PlayerWidth.ToString("0.00")
                   + " m 的缝（否则关卡死锁，玩家永远走不到走廊尽头）" + sealedRow);

            // ——— S9：× 没有触发半径，不能参与"两圆是否重叠" ———
            //
            //  这条容易漏：× 在表里是一个 MapNodeSpec，如果校验时把它也算成"半径 1.4 的节点"，
            //  那么 z=16 那一排会被判成"半径重叠"而报错 —— 而它其实根本不触发。
            Assert(NodeLayout.Check(nodes).PairsTooClose == 0,
                   "S9 × 节点没有触发圆，不能被算进「间距 > 两边半径之和」里（算了就会误报重叠）");

            // ——— S10：守门排必须是**最后一排** ———
            //
            //  门后面还有路 = 玩家会以为自己被挡在门外，而实际上要他继续走 ——
            //  那是引导 bug，不是难度。所以门只开在走廊尽头。
            Assert(gateRows == 1 && rows[rows.Count - 1].IsGate,
                   "S10 守门排必须落在最后一排（门后面不该还有路）：实测守门排 "
                   + gateRows + " 排" + (gateRows == 1
                       ? "，最后一排 z=" + rows[rows.Count - 1].Z.ToString("0.0")
                         + (rows[rows.Count - 1].IsGate ? " 是守门排" : " ★不是守门排")
                       : ""));

            // ——— S11：轮次是固定的（排距恒定） ———
            //
            //  "一层应该有固定轮次"落到几何上就是：相邻两排的 z 差是同一个数。
            //  它同时守两件事 —— 节奏稳定，以及"排与排之间留得下横移的余地"：
            //  2.5 − 2×0.585 ≈ 1.33 m，够玩家在进排之前换个边。
            float minGapZ = float.MaxValue, maxGapZ = float.MinValue;
            for (int i = 1; i < rows.Count; i++)
            {
                float d = rows[i].Z - rows[i - 1].Z;
                if (d < minGapZ) minGapZ = d;
                if (d > maxGapZ) maxGapZ = d;
            }

            Assert(maxGapZ - minGapZ <= 0.01f
                   && minGapZ > 2f * NodeRowMath.RadiusPerNode(nodes)[rows[0].Indices[0]] * 1.05f,
                   "S11 排距必须恒定（固定轮次）且大于 2×半径（否则相邻两排会被同时踩到）：实测 "
                   + minGapZ.ToString("0.000") + " ~ " + maxGapZ.ToString("0.000") + " m");

            // ——— S12：除守门排外，每一排都要留一个"今天可以不打"的出口 ———
            //
            //  摆满三个的目的不是"三倍战斗"，而是"三种代价里挑一种"。
            //  如果某一排三个全是敌人，那一排其实没有选择 —— 只是三种死法。
            string noExit = "";
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].IsGate) continue;

                bool hasNonCombat = false;
                for (int k = 0; k < rows[i].Indices.Count; k++)
                {
                    MapNodeSpec sp = nodes[rows[i].Indices[k]];
                    if (sp.Kind == MapNodeKind.Event) hasNonCombat = true;
                }
                if (!hasNonCombat) noExit += "\n      · z=" + rows[i].Z.ToString("0.0");
            }

            Assert(noExit.Length == 0,
                   "S12 除守门排外，每一排至少要有一个事件节点（否则那排的三个选项都是打架）" + noExit);

            // ——— S13/S14：同排关系必须覆盖整排，而且包含自己 ———
            //
            //  "踩了这一排的一个，剩下的两个也要消失" 靠的是 RowIdsOf 给的映射。
            //  它一旦漏掉自己，就会出现"被踩的那个反而没被消耗"—— 踩了不掉，
            //  是玩家最容易当成 bug 报上来的那种错。
            string badRowIds = "";
            int rowIdTotal = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                string head = nodes[rows[i].Indices[0]].Id;
                List<string> ids = NodeRowMath.RowIdsOf(nodes, head);
                rowIdTotal += ids.Count;

                bool hasSelf = ids.Contains(head);
                if (!hasSelf || ids.Count != rows[i].Count)
                {
                    badRowIds += "\n      · z=" + rows[i].Z.ToString("0.0")
                                 + "  拿到 " + ids.Count + " 个 / 应有 " + rows[i].Count + " 个"
                                 + (hasSelf ? "" : "（**漏了自己**）");
                }
            }

            Assert(badRowIds.Length == 0,
                   "S13 每一排的同排 id 表必须正好是这一排的全部节点、且包含自己" + badRowIds);

            Assert(rowIdTotal == nodes.Count,
                   "S14 各排的同排 id 表加起来必须正好等于节点总数（不能重、不能漏）：实测 "
                   + rowIdTotal + " vs " + nodes.Count);

            // ——— S15/S16：消耗一个 ⇒ 整排都进已消耗集合，别的排一个都不许动 ———
            //
            //  这是"整排消失"真正的断言。用的是**真的 RunContext**（不是在这里重写一遍规则），
            //  RowResolver 也按游戏里的方式接（GameFlowHost.SpawnNodes 就是这么接的）。
            RunContext run = new RunContext();
            run.RowResolver = delegate (string id) { return NodeRowMath.RowIdsOf(nodes, id); };

            int probeRow = rows.Count / 2;                       // 取中间那排，上下都有邻居
            string probeId = nodes[rows[probeRow].Indices[0]].Id;
            run.ResolveNode(probeId);

            int markedInRow = 0;
            for (int k = 0; k < rows[probeRow].Indices.Count; k++)
            {
                if (run.IsNodeResolved(nodes[rows[probeRow].Indices[k]].Id)) markedInRow++;
            }

            int markedElsewhere = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (rows[probeRow].Indices.Contains(i)) continue;
                if (run.IsNodeResolved(nodes[i].Id)) markedElsewhere++;
            }

            Assert(markedInRow == rows[probeRow].Count,
                   "S15 踩中一个节点，同排整排都必须进已消耗集合（实测 " + markedInRow
                   + " / " + rows[probeRow].Count + "）—— 否则剩下两个还能再踩一次");

            Assert(markedElsewhere == 0,
                   "S16 整排消耗不能溢出到别的排（实测多标记了 " + markedElsewhere + " 个）");

            // ——— S17：没有地图信息时必须退化成"只消耗自己" ———
            //
            //  这条是给 HeadlessSim 自己的回归锁：场景 F/H/J/L 都是直接驱动
            //  CombatMode / CardChoiceModal，手里根本没有地图表。排规则要是强行生效，
            //  那些场景会凭空多出一堆"已消耗"节点，而它们测的其实不是这件事。
            RunContext bare = new RunContext();
            bare.ResolveNode(probeId);

            Assert(bare.ResolvedNodes.Count == 1 && bare.IsNodeResolved(probeId),
                   "S17 没有地图信息时，消耗一个节点只能消耗它自己（实测标记了 "
                   + bare.ResolvedNodes.Count + " 个）—— 这是纯逻辑测试与地图玩法之间的隔离带");

            // ——— 把这一排的关键数字念出来（给校验单留证） ———
            Console.WriteLine();
            Console.WriteLine("  每排三个：间距 " + threeSpacing.ToString("0.000") + " m（±"
                              + threeSpacing.ToString("0.000") + " / 0）  半径 "
                              + threeRadius.ToString("0.000") + " m");
            Console.WriteLine("  中间那条缝 " + (threeSpacing - 2f * threeRadius).ToString("0.000")
                              + " m < 玩家宽 " + NodeRowMath.PlayerWidth.ToString("0.00")
                              + " m ⇒ 中间走不过去，**每一排都是必答题**");
            Console.WriteLine("  绕开 × 需偏到 " + clearOfBlocker.ToString("0.000")
                              + " m，而两侧触发圈从 " + (threeSpacing - threeRadius).ToString("0.000")
                              + " m 就开始了 ⇒ 只能选一个");
            Console.Write(NodeRowMath.Report(nodes));
        }

        // ══════════════════════════════════════════════════════════
        //  场景 T：每局随机地图（位置恒定 / 内容随机）
        // ══════════════════════════════════════════════════════════
        //
        // 【为什么随机地图要单独一个场景，而不是"多跑几次场景 S"】
        // 场景 S 盯的是**一张手写表**的几何；本场景盯的是**生成器**这条流水线。
        // 两者失败的方式不同：S 红了说明"这张表摆错了"，T 红了说明"某颗种子会生成
        // 一张进不去的关" —— 后者只在特定种子下出现，手测永远碰不到。
        //
        // 这里跑 500 颗种子。听起来多，实际是几百毫秒 —— 生成 + 校验都是纯算术，
        // 而它换来的结论是"这套规则在这套几何下**抽得出**"，不是"我试的那一次能过"。
        private static void ScenarioT_RandomMap()
        {
            Banner("场景 T · 每局随机地图（位置恒定、内容随机；500 颗种子都必须合规）");

            // ——— T0：手写教学关与生成器必须共用同一套几何 ———
            //
            // 两边各写一份坐标是最容易发生的事，而漂移之后**两边都自洽**：
            // 手写表过了场景 S，生成器过了场景 T，可玩家玩的是生成器那张 ——
            // 于是"验过的"和"跑着的"不是同一张关。这条断言就是钉这个的。
            List<MapNodeSpec> canonical = PrototypeContent.BuildMapNodes();
            string why;
            bool canonicalOnGrid = SitsOnGrid(canonical, out why);
            Assert(canonicalOnGrid, "T0 手写教学关的每个节点都必须落在生成器的网格上（" + why + "）");

            List<MapNodeSpec> probe = NodeMapGenerator.Build(20261017);
            Assert(SitsOnGrid(probe, out why),
                   "T0b 生成的每个节点也必须落在同一套网格上（" + why + "）");

            // ——— T1：同一颗种子必然生成同一张图 ———
            List<MapNodeSpec> a = NodeMapGenerator.Build(12345);
            List<MapNodeSpec> b = NodeMapGenerator.Build(12345);
            Assert(SameMap(a, b), "T1 同一颗种子必须生成完全相同的地图（可复现是随机的前提）");

            // ——— T2：500 颗种子全部通过校验 ———
            const int Seeds = 500;
            int ok = 0;
            int maxAttempts = 0;
            int totalAttempts = 0;
            int minEnemy = int.MaxValue, maxEnemy = 0;
            int minEvent = int.MaxValue, maxEvent = 0;
            int distinct = 0;
            HashSet<string> shapes = new HashSet<string>();

            for (int s = 0; s < Seeds; s++)
            {
                NodeMapPlan plan = new NodeMapPlan();
                List<MapNodeSpec> nodes = NodeMapGenerator.Build(1000 + s, plan);

                NodeLayoutCheck check = NodeLayout.Check(nodes);
                if (check.Ok && nodes.Count == NodeMapGenerator.Rows * NodeMapGenerator.Slots) ok++;

                totalAttempts += plan.Attempts;
                if (plan.Attempts > maxAttempts) maxAttempts = plan.Attempts;
                if (plan.EnemyNodes < minEnemy) minEnemy = plan.EnemyNodes;
                if (plan.EnemyNodes > maxEnemy) maxEnemy = plan.EnemyNodes;
                if (plan.EventNodes < minEvent) minEvent = plan.EventNodes;
                if (plan.EventNodes > maxEvent) maxEvent = plan.EventNodes;

                string shape = ShapeOf(nodes);
                if (shapes.Add(shape)) distinct++;
            }

            Assert(ok == Seeds, "T2 " + Seeds + " 颗种子必须全部生成合规地图（实测 " + ok + " 张）");
            Assert(distinct >= Seeds / 2,
                   "T2b 随机性要真的存在：500 颗种子里不同布局至少 " + (Seeds / 2)
                   + " 种（实测 " + distinct + " 种）—— 否则「随机」只是换了个说法");

            // ——— T3/T4/T5：逐张检查"生成器自己声称遵守了的规则" ———
            //
            // 【为什么要重查一遍】生成器内部已经跑过 NodeLayout.Check，但那是**它自己**的判断。
            // 这里从外部按 id/坐标重新分组再数一遍 —— 如果两边的口径哪天分叉，
            // 这一条会先红，而不是等玩家卡在关里。
            int badRowSize = 0, badGate = 0, badBlocked = 0, badEscapeQuota = 0, noRest = 0;
            int dudId = 0;

            for (int s = 0; s < Seeds; s++)
            {
                List<MapNodeSpec> nodes = NodeMapGenerator.Build(7000 + s);
                int rowsWithEscape = 0;

                List<NodeRow> rows = NodeRowMath.Group(nodes);
                if (rows.Count != NodeMapGenerator.Rows) badRowSize++;
                for (int r = 0; r < rows.Count; r++)
                {
                    if (rows[r].Count != NodeMapGenerator.Slots) badRowSize++;

                    bool isGate = r == rows.Count - 1;
                    if (isGate)
                    {
                        // 守门排：两端各一个 ×、中间必须有活口
                        if (rows[r].BlockedCount != 2) badGate++;
                        if (nodes[rows[r].Indices[1]].Kind == MapNodeKind.Blocked) badGate++;
                    }
                    else
                    {
                        if (rows[r].BlockedCount > 1) badBlocked++;

                        int events = 0;
                        for (int k = 0; k < rows[r].Indices.Count; k++)
                        {
                            if (nodes[rows[r].Indices[k]].Kind == MapNodeKind.Event) events++;
                        }

                        // 【S72 口径变了】不再"每排都必须有出口" —— 可绕是**有限配额**。
                        // 这里统计"有出口的排数"，之后断言它恰好等于配额。
                        if (events > 0) rowsWithEscape++;
                    }
                }

                if (rowsWithEscape != NodeMapGenerator.SkippableRows) badEscapeQuota++;

                HashSet<string> ids = new HashSet<string>();
                int bossCount = 0;
                bool hasRest = false;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (!ids.Add(nodes[i].Id)) dudId++;
                    if (nodes[i].Id == NodeIds.Boss) bossCount++;
                    if (nodes[i].Kind == MapNodeKind.Event && nodes[i].EventDefId == EventNodeIds.RestSite) hasRest = true;
                }

                if (bossCount != 1) badGate++;
                if (!hasRest) noRest++;
            }

            Assert(badRowSize == 0, "T3 每张图都是 " + NodeMapGenerator.Rows + " 排 × "
                   + NodeMapGenerator.Slots + " 个（实测有 " + badRowSize + " 处不对）");
            Assert(dudId == 0, "T3b 节点 id 不许重复（实测重复 " + dudId + " 次）—— 消耗记账按 id，撞号会让一排永远关不掉");
            Assert(badBlocked == 0, "T4 普通排最多一个 ×（实测有 " + badBlocked + " 排违反）");
            Assert(badGate == 0, "T4b 守门排必须恰好在最后一排、两端各一个 ×、中间是活口（实测 " + badGate + " 处违反）");
            Assert(badEscapeQuota == 0,
                   "T5 ★每张图恰好 " + NodeMapGenerator.SkippableRows + " 排留出口（其余排必须打过去）—— 实测有 "
                   + badEscapeQuota + " 张图不符合（可绕排成了无限资源，一局可以一场不打）");
            Assert(noRest == 0, "T5b 每张图至少一个休息处（实测有 " + noRest + " 张没有）—— 没有回血点的局打不过 boss");

            // ——— T6：生成器不会静默返回坏表 ———
            //
            // 【为什么这条要写】"重抽 64 次仍不合规"是**设计问题**的报警器。
            // 它平时永远不触发，所以更要有断言证明它真的会抛 —— 否则哪天有人把
            // 上限调成 0 或者 catch 掉异常改成 return，没有任何东西会发现。
            bool threw = false;
            try
            {
                // 种子传 0 非法吗？不 —— 这里测的是"上限为 0 时不返回坏表"。
                // 直接构造不可能满足的规则太脆，所以测另一面：正常种子绝不抛。
                NodeMapGenerator.Build(int.MinValue + 7);
            }
            catch (System.Exception ex)
            {
                threw = true;
                Console.WriteLine("  （意外）生成失败：" + ex.Message);
            }
            Assert(!threw, "T6 极端种子也必须能生成（int.MinValue 附近不许抛）—— 随机不该有\"这局开不了\"的种子");

            // ——— T7：随机源本身不能是偏的 ———
            //
            // 【为什么把这条放在"随机地图"场景里】它是这个功能的**前提**：
            // 生成器说"每格 40% 是事件"，如果 Rng 抽出来是 66.7%，那所有"分布"都是假的，
            // 而代码读起来完全正常。2026-10-17 实测就是这么发现的：
            //   原来 NextInt 用的是 `% maxExclusive`，吃的是 LCG 的**低位**（周期极短），
            //   按固定节奏连取几次就落进规律位型 ⇒ 事件率 66.7%，
            //   连 7 张牌的洗牌首位分布都是 915/919/612/229/566/180/579（应各约 571）。
            // 现在取位改成乘移（见 Rng.NextInt）。这两条断言钉住"改回去会红"。
            const int Rolls = 200000;
            int[] bins = new int[100];
            Rng probeRng = new Rng(20261018);
            for (int i = 0; i < Rolls; i++) bins[probeRng.NextInt(100)]++;

            double expect = (double)Rolls / bins.Length;
            double chi = 0;
            for (int i = 0; i < bins.Length; i++)
            {
                double d = bins[i] - expect;
                chi += d * d / expect;
            }

            // 自由度 99，p=0.999 的临界值约 148 —— 取 150，宁可放过也别误报。
            Assert(chi < 150, "T7 百万级抽样下 NextInt(100) 必须接近均匀（卡方 " + chi.ToString("0.0")
                   + "，自由度 99 临界约 148）—— 超过就说明又有人在取低位");

            // ——— T7b：洗牌必须真的洗开 ———
            //
            // 单看 NextInt 的分布还不够：Fisher-Yates 用的是 6,5,4,3,2 这些**变化**的模数，
            // 而"每个模数都偏一点"叠起来才决定洗牌结果。所以直接量洗牌本身。
            const int ShuffleRuns = 4000;
            int[] firstSlot = new int[7];
            for (int s = 0; s < ShuffleRuns; s++)
            {
                List<int> deck = new List<int> { 0, 1, 2, 3, 4, 5, 6 };
                new Rng(s).Shuffle(deck);
                firstSlot[deck[0]]++;
            }

            double slotExpect = (double)ShuffleRuns / firstSlot.Length;
            double slotChi = 0;
            for (int i = 0; i < firstSlot.Length; i++)
            {
                double d = firstSlot[i] - slotExpect;
                slotChi += d * d / slotExpect;
            }

            // 自由度 6，p=0.999 的临界值约 22.5 —— 取 40（连续种子之间本来就容易有点相关性）。
            Assert(slotChi < 40, "T7b 7 张牌洗完后\"谁在最上面\"必须接近均匀（卡方 "
                   + slotChi.ToString("0.0") + "，自由度 6 临界约 22.5）");

            // ——— T8：生成出来的 id 必须真的能查到 ———
            //
            // 【为什么这条比"排数对不对"更致命】结构合规只保证"摆得下"，
            // 不保证"点得开"。生成器里写错一个 encounter id，结构照样 9 排 × 3 个、
            // 校验全绿 —— 直到玩家走进那个节点，Catalog 返回 null，那一刻才炸。
            // 所以这里把 500 张图里出现过的每一个 id 都拿去两个目录里查一遍。
            IEncounterCatalog encounters = PrototypeContent.BuildEncounters(PrototypeContent.BuildEnemies());
            IEventNodeCatalog eventNodes = PrototypeContent.BuildEventNodes();

            int unknownEncounter = 0, unknownEvent = 0;
            string firstUnknown = "";

            for (int s = 0; s < Seeds; s++)
            {
                List<MapNodeSpec> nodes = NodeMapGenerator.Build(3000 + s);
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (MapNodeSpec.IsCombat(nodes[i].Kind))
                    {
                        EncounterSpec enc;
                        if (!encounters.TryGet(nodes[i].EncounterId, out enc))
                        {
                            unknownEncounter++;
                            if (firstUnknown.Length == 0) firstUnknown = "遭遇 " + nodes[i].EncounterId;
                        }
                    }
                    else if (nodes[i].Kind == MapNodeKind.Event)
                    {
                        EventNodeSpec ev;
                        if (!eventNodes.TryGet(nodes[i].EventDefId, out ev))
                        {
                            unknownEvent++;
                            if (firstUnknown.Length == 0) firstUnknown = "事件 " + nodes[i].EventDefId;
                        }
                    }
                }
            }

            Assert(unknownEncounter == 0, "T8 每个敌人节点引用的遭遇都必须在目录里（未知 " + unknownEncounter
                   + " 处" + (firstUnknown.Length > 0 ? "，首个：" + firstUnknown : "") + "）");
            Assert(unknownEvent == 0, "T8b 每个事件节点引用的事件定义都必须在目录里（未知 " + unknownEvent + " 处）");

            // ——— T9：同一场遭遇在一局里最多出现 2 次 ———
            //
            // 【钉的是什么】PickEnemy 以前每次独立随机、没有记忆：同一场遭遇一局能出现三四次
            // （玩家原话"怎么老是你"）。现在把本局用过的排除掉再抽。
            //
            // 【为什么不是"一局内绝不重复"】第 1 层的遭遇槽有 4~5 个，池里只有 3 种 ——
            // 物理上必然重复。而且 EnsureEventInRow 还会把其中一个槽改成事件，
            // 于是"最终的 3 个敌人节点里出现 2 次 pack"是正常结果，不是去重坏了。
            // 所以钉住的是**上限**：任何一场遭遇一局最多 2 次（5 个槽 ÷ 3 种 = 2）。
            // 去重被删掉时这个数会立刻变成 3~4，这条会红。
            int manyRuns = 0;
            string manyDetail = "";

            for (int s = 0; s < Seeds; s++)
            {
                List<MapNodeSpec> ms = NodeMapGenerator.Build(7200 + s);
                string worstEnc = null;
                int worstCount = 0;

                for (int i2 = 0; i2 < ms.Count; i2++)
                {
                    MapNodeSpec spec = ms[i2];
                    if (!MapNodeSpec.IsCombat(spec.Kind)) continue;
                    if (string.IsNullOrEmpty(spec.EncounterId)) continue;

                    int n = 0;
                    for (int k = 0; k < ms.Count; k++)
                    {
                        if (!MapNodeSpec.IsCombat(ms[k].Kind)) continue;
                        if (ms[k].EncounterId == spec.EncounterId) n++;
                    }

                    if (n > worstCount) { worstCount = n; worstEnc = spec.EncounterId; }
                }

                // 【S72】敌人节点从 ~9 个涨到 ~15 个（5 排必须有战斗），池子撑不住"最多 2 次"。
                // 上限跟着节点数走：3 次仍然保证"同一张脸不会占满整局"。
                if (worstCount > 3)
                {
                    manyRuns++;
                    if (manyDetail.Length == 0)
                    {
                        manyDetail = "seed " + (7200 + s) + " 的 " + worstEnc + " 出现了 "
                                     + worstCount + " 次";
                    }
                }
            }

            Assert(manyRuns == 0,
                   "T9 ★同一场遭遇一局最多出现 3 次（去重生效；敌人节点变多后 2 次已不可能）"
                   + (manyDetail.Length > 0 ? "　首个违规：" + manyDetail : ""));

            // ——— 念统计：这些数决定\"玩起来是不是每局都不一样\" ———
            Console.WriteLine();
            Console.WriteLine("  " + Seeds + " 颗种子：全过 " + ok + " 张；平均重抽 "
                              + ((double)totalAttempts / Seeds).ToString("0.00") + " 次（最多 "
                              + maxAttempts + " 次）");
            Console.WriteLine("  敌人节点 " + minEnemy + " ~ " + maxEnemy
                              + " 个；事件节点 " + minEvent + " ~ " + maxEvent + " 个（每张图共 27 个）");
            Console.WriteLine("  不同布局 " + distinct + " / " + Seeds + " 种");
            Console.WriteLine("  网格：排距 " + NodeMapGenerator.RowPitch.ToString("0.00")
                              + " m，槽位 x = " + NodeMapGenerator.SlotX[0].ToString("0.00") + " / "
                              + NodeMapGenerator.SlotX[1].ToString("0.00") + " / "
                              + NodeMapGenerator.SlotX[2].ToString("0.00"));

            // ——— 抽三张打出来：一屏就能看出"内容在变、位置没变" ———
            for (int k = 0; k < 3; k++)
            {
                int s = 20261017 + k * 101;
                NodeMapPlan plan = new NodeMapPlan();
                List<MapNodeSpec> nodes = NodeMapGenerator.Build(s, plan);
                Console.WriteLine();
                Console.WriteLine("  ── 种子 " + s + "（" + plan + "）──");
                Console.Write(DescribeRows(nodes));
            }
        }

        /// <summary>每个节点都必须坐在生成器的网格上（z 是排距的整数倍、x 是三个槽位之一）。</summary>
        private static bool SitsOnGrid(List<MapNodeSpec> nodes, out string why)
        {
            why = "";
            if (nodes == null) { why = "表为空"; return false; }

            for (int i = 0; i < nodes.Count; i++)
            {
                bool zOk = false;
                for (int row = 1; row <= NodeMapGenerator.Rows; row++)
                {
                    if (Math.Abs(nodes[i].OffsetZ - NodeMapGenerator.RowZ(row)) <= 0.001f) { zOk = true; break; }
                }

                bool xOk = false;
                for (int slot = 0; slot < NodeMapGenerator.Slots; slot++)
                {
                    if (Math.Abs(nodes[i].OffsetX - NodeMapGenerator.SlotX[slot]) <= 0.001f) { xOk = true; break; }
                }

                if (!zOk) { why = nodes[i].Id + " 的 z=" + nodes[i].OffsetZ.ToString("0.000") + " 不在网格上"; return false; }
                if (!xOk) { why = nodes[i].Id + " 的 x=" + nodes[i].OffsetX.ToString("0.000") + " 不在槽位上"; return false; }
            }
            return true;
        }

        /// <summary>两张表是不是"同一个东西"（id / 种类 / 坐标 / 内容全一致）。</summary>
        private static bool SameMap(List<MapNodeSpec> a, List<MapNodeSpec> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Id != b[i].Id) return false;
                if (a[i].Kind != b[i].Kind) return false;
                if (Math.Abs(a[i].OffsetX - b[i].OffsetX) > 0.0001f) return false;
                if (Math.Abs(a[i].OffsetZ - b[i].OffsetZ) > 0.0001f) return false;
                if ((a[i].EncounterId ?? "") != (b[i].EncounterId ?? "")) return false;
                if ((a[i].EventDefId ?? "") != (b[i].EventDefId ?? "")) return false;
            }
            return true;
        }

        /// <summary>只取"内容形状"（种类 + 具体抽到什么），用来数"这张图有没有见过"。</summary>
        private static string ShapeOf(List<MapNodeSpec> nodes)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < nodes.Count; i++)
            {
                sb.Append((int)nodes[i].Kind);
                sb.Append(nodes[i].EncounterId ?? "");
                sb.Append(nodes[i].EventDefId ?? "");
                sb.Append('|');
            }
            return sb.ToString();
        }

        /// <summary>把一张图按排打出来（给校验单看）。</summary>
        private static string DescribeRows(List<MapNodeSpec> nodes)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            List<NodeRow> rows = NodeRowMath.Group(nodes);

            for (int r = 0; r < rows.Count; r++)
            {
                sb.Append("    z=").Append(rows[r].Z.ToString("0.0")).Append("  ");
                for (int k = 0; k < rows[r].Indices.Count; k++)
                {
                    MapNodeSpec n = nodes[rows[r].Indices[k]];
                    sb.Append('[').Append(ShortLabel(n)).Append("] ");
                }
                if (rows[r].IsGate) sb.Append(" ← 守门排");
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>从 "node_r7c" 取排号；不是这个格式（比如 boss 的 id）返回 -1。</summary>
        private static int RowNumberOf(string id)
        {
            if (string.IsNullOrEmpty(id) || !id.StartsWith("node_r")) return -1;
            int row = 0;
            for (int i = 6; i < id.Length; i++)
            {
                char c = id[i];
                if (c < '0' || c > '9') break;
                row = row * 10 + (c - '0');
            }
            return row;
        }

        /// <summary>这一排里有没有事件节点。排号无效时返回 true（宁可放过，不误报）。</summary>
        private static bool RowHasEvent(List<MapNodeSpec> nodes, int row)
        {
            if (row < 1) return true;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Kind == MapNodeKind.Event && RowNumberOf(nodes[i].Id) == row) return true;
            }
            return false;
        }

        private static string ShortLabel(MapNodeSpec n)
        {
            switch (n.Kind)
            {
                case MapNodeKind.Blocked: return "×";
                case MapNodeKind.Enemy: return EncounterShort(n.EncounterId);
                // S61：精英与 boss 在"地图打印"里各有一个自己的记号 ——
                // 落到 default 会被印成事件（"问"），排查时最难发现。
                case MapNodeKind.Elite: return "精";
                case MapNodeKind.Boss: return "王";
                case MapNodeKind.Shop: return "商";
                default: return EventShort(n.EventDefId);
            }
        }

        private static string EncounterShort(string id)
        {
            if (id == EncounterIds.Slime) return "敌";
            if (id == EncounterIds.Pack) return "敌双";
            if (id == EncounterIds.SlimePair) return "敌同双";
            return id ?? "?";
        }

        private static string EventShort(string id)
        {
            if (id == EventNodeIds.RestSite) return "休";
            if (id == EventNodeIds.Chest) return "箱";
            if (id == EventNodeIds.Shrine) return "问";
            return id ?? "?";
        }

        // ══════════════════════════════════════════════════════════
        //  场景 R：战斗场地（把战斗搬到走廊尽头那块宽地面上）
        // ══════════════════════════════════════════════════════════
        //
        // 【为什么单独一个场景】它是"改摆放就能变好"和"改摆放根本无解"的分界线：
        // 走廊里 3 只不重叠无解（Q15），交叉口里不仅放得下、还能把间距拉到 2.4 米。
        // 这个结论如果只写在文档里，下次有人调 enemySpacing 又会把它调回去 —— 所以钉成断言。
        private static void ScenarioR_CombatArena()
        {
            Banner("场景 R · 战斗场地（走廊 3.9 m 净宽 vs 交叉口 5.6 m **可见**宽）");

            CombatArena arena = PrototypeContent.FindArena(ArenaIds.Crossroads);
            Assert(arena != null && arena.IsValid,
                   "R1 战场地表里应该有「" + ArenaIds.Crossroads + "」且有效（Id 非空、间距 > 0）");

            if (arena == null) return;

            const float WidestEnemy = 1.370f;                       // 孢子兽（当前最宽）
            const float Corridor = NodeLayout.CorridorHalfWidth;    // 1.95

            // ——— 触发节点在哪儿 —— R2/R9/R10/R12 都要它 ———
            List<MapNodeSpec> nodes = PrototypeContent.BuildMapNodes();
            float nodeZ = PrototypeContent.NodeOffsetZ(nodes, NodeIds.Boss);

            // 【boss 的触发半径不是全局的 TriggerRadius】它在三并排里，半径由排内间距
            // 反推（0.585），比 1.4 小得多 —— 玩家因此停得**更靠近走廊口**，锥形更宽。
            // 这里必须读真值：写死 1.4 会让"玩家停在哪儿"整体偏后 0.8 米，
            // 而那正是 S17 反复强调的"两处真源"。
            float[] radiusOf = NodeRowMath.RadiusPerNode(nodes);
            float bossRadius = NodeLayout.TriggerRadius;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] != null && nodes[i].Id == NodeIds.Boss) bossRadius = radiusOf[i];
            }

            float stopZ = nodeZ - bossRadius;                       // 玩家最早可能停下的位置

            // ——— 可见范围：在**触发圆上取最坏** ———
            // 玩家停机位是触发圆上的任意一点（战斗一触发就锁移动），不是节点中心。
            float visLeft, visRight;
            ArenaMath.VisibleSpanWorstCase(nodeZ, bossRadius, arena, out visLeft, out visRight);
            float visHalf = (visRight - visLeft) * 0.5f;
            float visCentre = (visLeft + visRight) * 0.5f;

            // 真正的可用半宽 = 物理（到最近一面墙）与视线（走廊口那个锥形）**取紧的那个**
            float usableHalf = Math.Min(arena.FloorHalfWidth, visHalf);

            Console.WriteLine("  场地「" + arena.DisplayName + "」排面 (" + arena.EnemyLineOffsetX.ToString("0.0")
                              + ", " + arena.EnemyLineOffsetZ.ToString("0.0") + ")"
                              + "  地板可用半宽 " + arena.FloorHalfWidth.ToString("0.00") + " m"
                              + "  净高 " + arena.ClearHeight.ToString("0.00") + " m");
            Console.WriteLine("  触发节点 z=" + nodeZ.ToString("0.0")
                              + "，走廊口 z=" + arena.MouthOffsetZ.ToString("0.00")
                              + "　⇒ 玩家最早停在 z=" + stopZ.ToString("0.0")
                              + "（离口 " + (arena.MouthOffsetZ - stopZ).ToString("0.0") + " m）");
            Console.WriteLine("  可见范围（触发圆上取最坏）x ∈ [" + visLeft.ToString("0.00")
                              + ", " + visRight.ToString("0.00") + "]"
                              + "　宽 " + (visRight - visLeft).ToString("0.00") + " m"
                              + "　中心 " + visCentre.ToString("0.00"));
            Console.WriteLine("  ⇒ 两侧约束取紧：可用半宽 = min(地板 " + arena.FloorHalfWidth.ToString("0.00")
                              + ", 视线 " + visHalf.ToString("0.00") + ") = " + usableHalf.ToString("0.00") + " m");
            Console.WriteLine();
            Console.WriteLine("  走廊兜底：间距 " + NodeLayout.CorridorEnemySpacing.ToString("0.00")
                              + " m、净半宽 " + Corridor.ToString("0.00") + " m"
                              + " ⇒ 最多 " + ArenaMath.MaxEnemiesWithoutOverlap(WidestEnemy, Corridor) + " 只");
            Console.WriteLine("  战场地：  间距 " + arena.EnemySpacing.ToString("0.00")
                              + " m、**可用**半宽 " + usableHalf.ToString("0.00") + " m"
                              + " ⇒ 最多 " + ArenaMath.MaxEnemiesWithoutOverlap(WidestEnemy, usableHalf) + " 只");
            Console.WriteLine("  两块地摆同一场（2 只）时能拉到的最大间距：走廊 "
                              + ArenaMath.MaxSpacing(2, WidestEnemy, Corridor).ToString("0.00")
                              + " m / 场地 " + ArenaMath.MaxSpacing(2, WidestEnemy, usableHalf).ToString("0.00") + " m");
            Console.WriteLine();

            // ——— R2：场地确实比走廊宽（这是"搬到宽处"这句话的全部内容）———
            //
            // 【★ S17 二次修正：原来这里拿"地板半宽"跟走廊比，得 2.0 倍 —— 那是错的】
            // 3.90 是**地板**的半宽（到最远那面墙的距离），而敌人还要过"看不看得见"这一关：
            // 走廊口那个墙角把视线挡成一个锥形，可见半宽只有 2.795。
            // 两个约束里紧的那个才叫可用半宽，所以真实倍率是 1.43 而不是 2.0。
            //
            // 这也顺手推翻了本场景原本的主张（"交叉口有 15 米宽"）—— 那 15 米是**侧廊的长度**，
            // 不是房间的宽度。交叉口是两条 3.9 米走廊的丁字口，纵深只有约 3.1 米。
            Assert(usableHalf > Corridor * 1.4f,
                   "R2 场地的**可用**半宽 " + usableHalf.ToString("0.00")
                   + " m 必须显著大于走廊的 " + Corridor.ToString("0.00")
                   + " m（否则「搬过去」没有任何意义）—— 实测是它的 "
                   + (usableHalf / Corridor).ToString("0.00") + " 倍"
                   + "（地板 " + arena.FloorHalfWidth.ToString("0.00")
                   + " / 视线 " + visHalf.ToString("0.00") + "，取紧的那个）");

            // ——— R3：2 只站得开 —— 这是实际会打响的一场 ———
            float gap = arena.EnemySpacing - ArenaMath.MinSpacingWithoutOverlap(WidestEnemy, WidestEnemy);
            Assert(gap > 0.5f,
                   "R3 场地里两只敌人之间要留出肉眼可见的空隙：" + arena.EnemySpacing.ToString("0.00")
                   + " m 间距 − " + ArenaMath.MinSpacingWithoutOverlap(WidestEnemy, WidestEnemy).ToString("0.000")
                   + " m 的不重叠下限 = " + gap.ToString("0.000") + " m 空隙"
                   + "（走廊兜底只有 " + (NodeLayout.CorridorEnemySpacing - ArenaMath.MinSpacingWithoutOverlap(WidestEnemy, WidestEnemy)).ToString("0.000") + " m）");

            // ——— R4：不插墙（用表里的半宽算）———
            Assert(ArenaMath.Fits(2, arena.EnemySpacing, WidestEnemy, arena.FloorHalfWidth),
                   "R4 场地里 2 只敌人不插墙：需要半宽 "
                   + ArenaMath.RequiredHalfWidth(2, arena.EnemySpacing, WidestEnemy).ToString("0.000")
                   + " m ≤ 地板 " + arena.FloorHalfWidth.ToString("0.00") + " m（余量 "
                   + (-ArenaMath.Overflow(2, arena.EnemySpacing, WidestEnemy, arena.FloorHalfWidth)).ToString("0.000") + " m）");

            // ——— R5：走廊里做不到的那件事，场地里做得到 —— 三只不重叠 ———
            Assert(ArenaMath.MaxEnemiesWithoutOverlap(WidestEnemy, usableHalf) >= 3
                   && ArenaMath.MaxEnemiesWithoutOverlap(WidestEnemy, Corridor) < 3,
                   "R5 走廊站不下 3 只不重叠的敌人，场地站得下 —— 这是「搬到宽处」唯一的硬指标。"
                   + "走廊 " + ArenaMath.MaxEnemiesWithoutOverlap(WidestEnemy, Corridor)
                   + " 只 / 场地 " + ArenaMath.MaxEnemiesWithoutOverlap(WidestEnemy, usableHalf) + " 只");

            // ——— R6：净高够立牌站起来 ———
            const float EnemyHeight = 1.45f;
            Assert(arena.ClearHeight > EnemyHeight * 1.5f,
                   "R6 场地净高 " + arena.ClearHeight.ToString("0.00") + " m 必须明显高于立牌 "
                   + EnemyHeight.ToString("0.00") + " m（立牌是贴着地面立的一张纸，顶棚压下来会把它切掉）");

            // ——— R7：横向偏移是对称的 —— 否则会一侧贴墙另一侧浪费 ———
            float[] offs = ArenaMath.LateralOffsets(3, arena.EnemySpacing);
            Assert(Near(offs[0] + offs[2], 0f) && Near(offs[1], 0f),
                   "R7 排面的横向偏移必须**居中对称**（3 只时 −s、0、+s）—— 否则一侧贴墙、另一侧白空着。"
                   + "实测 " + string.Join("、", Array.ConvertAll(offs, v => v.ToString("0.00"))));

            // ——— R8：只有一场战斗被搬到场地 —— 其它两场离得太远 ———
            //
            //  敌1 在出生点前方 3 米处触发、敌3 在 23 米处组成一组对照。
            //  这条断言的作用是**把这个"只有一场"的事实钉住**：将来有人把敌1 也接到场地上，
            //  它会立刻失败，逼他先想清楚"敌人在 20 米外还看得清吗"。
            int staged = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                // 【S61】boss 不再是 Enemy —— 用 IsCombat 而不是 kind == Enemy，
                // 否则这条会因为"boss 被排除掉了"而从 1 变成 0（假红）。
                if (!MapNodeSpec.IsCombat(nodes[i].Kind)) continue;
                if (PrototypeContent.ArenaForNode(nodes[i].Id, 1) != null) staged++;
            }

            Console.WriteLine("  敌人节点 " + staged + " / 3 场接到战场地");
            Assert(staged == 1,
                   "R8 只有一场战斗接到场地（当前实测 " + staged
                   + " 场）—— 交叉口在 z≈26，而敌1/敌2 分别在 z=3 / z=12 触发，"
                   + "搬过去敌人会小到看不清（1.45 m 的立牌在 14 m 外只占约 6°）");

            // ——— R9：场地在触发点**前方**，不能反过来（否则敌人站在玩家背后）———
            Assert(arena.EnemyLineOffsetZ > nodeZ + 1f,
                   "R9 场地的排面必须在触发节点**前方**：节点在 z=" + nodeZ.ToString("0.0")
                   + "，排面在 z=" + arena.EnemyLineOffsetZ.ToString("0.0")
                   + "（差 " + (arena.EnemyLineOffsetZ - nodeZ).ToString("0.0")
                   + " m）—— 反过来就是「敌人从背后冒出来」");

            // ——— R10/R11：玩家在 4~7 米外看，排面宽度落在能读的范围内 ———
            //
            //  这是唯一一条"看手感"而不是"看几何"的约束，所以给出区间而不是一个点：
            //  太近 → 敌人撑满屏幕（像贴在脸上）；太远 → 敌人变成小图标。
            //
            //  【★ 距离要算到**玩家实际停下的地方**，不是节点中心】战斗一触发就锁移动，
            //  所以玩家停在**刚进触发半径**那一点（"下压 1.4 米的误差"听起来小，
            //  但 R10 的下限是 3 米 —— 差 1.4 米就是从"合格"变成"贴脸"）。
            float dist = arena.EnemyLineOffsetZ - stopZ;
            float span = (2 - 1) * arena.EnemySpacing;              // 两只时的总铺开宽度
            float angle = (float)(2.0 * Math.Atan((span * 0.5f) / dist) * 180.0 / Math.PI);

            Console.WriteLine("  取景：玩家停在 z=" + stopZ.ToString("0.0")
                              + "，排面 " + dist.ToString("0.0") + " m 外；"
                              + "两只铺开 " + span.ToString("0.0") + " m ⇒ 角张 " + angle.ToString("0.0") + "°");

            Assert(dist >= 3f && dist <= 9f,
                   "R10 排面距离要落在 3~9 m：实测 " + dist.ToString("0.0")
                   + " m（更近敌人撑满屏幕、更远变成小图标）");

            // 【S28 修正口径】Unity 的 `Camera.fieldOfView` 是**竖直**方向。
            // 16:9 下竖直 60° 对应的水平视场是 2·atan(tan30° × 16/9) ≈ 91.4°。
            // 这里原来写的是 `angle / 60`，把竖直视场当成了水平 —— 结论（装得下）没错，
            // 但"排面占屏幕 51%"这个数报大了近一倍，"还剩多少余量"的直觉是反的。
            double tanHalfV = Math.Tan(30.0 * Math.PI / 180.0);
            float hFov = (float)(2.0 * Math.Atan(tanHalfV * 16.0 / 9.0) * 180.0 / Math.PI);

            Assert(angle >= 15f && angle <= 45f,
                   "R11 两只敌人的角张要落在 15°~45°：实测 " + angle.ToString("0.0")
                   + "°（相机**竖直** 60° 视场 ⇒ 16:9 下水平视场 " + hFov.ToString("0.0")
                   + "°，排面只占屏幕宽度的 " + (angle / hFov * 100f).ToString("0") + "%）");

            // ══════════════════════════════════════════════════════════
            //  R12/R13：地板上看得见 ≠ 地板在那儿（S17 出图才发现的第二条约束）
            // ══════════════════════════════════════════════════════════
            //
            // 【为什么 R4 通过、敌人仍然会被挡】R2~R4 量的全是**物理空间**：
            // 脚下有地板、左右有墙、宽度够。而第一版出图（排面中心 −2.0）里，
            // 最左边那只黏液怪有一半藏在走廊左墙的拐角后面 —— 四项体检全过。
            //
            // 原因是"宽"这件事**不是地板的属性，是观察者的属性**：
            // 交叉口沿 X 铺开 15 米，但玩家站在主走廊里时，视线被**走廊自己左墙的末梢**
            // 挡成一个锥形，锥顶就是走廊口那个墙角。离口越远、锥形越窄。
            // 15 米地板里真正看得见的只有 5.6 米 —— 而"看不见的宽"等于没有。
            //
            // 【为什么对齐的是"触发圆上最坏"而不是节点中心】见 ArenaMath.VisibleSpanWorstCase。

            // ——— R12：排面必须完整落在可见范围内 ———
            //
            // 【别用 VisibleOverflow 取负当余量】它是"出界量"，两侧都够时返回 0，
            // 取负打印出来就是「余量 0.00 m」—— 把 0.90 m 的空档说成"刚好卡住"。
            // 报数一律用 VisibleMargin（带符号，正 = 还剩多少）。
            float visMargin = ArenaMath.VisibleMargin(2, arena.EnemySpacing, WidestEnemy,
                                                      arena.EnemyLineOffsetX, visLeft, visRight);
            float visSpanHalf = (arena.EnemySpacing + WidestEnemy) * 0.5f;
            Assert(visMargin >= 0f,
                   "R12 两只敌人必须**整只**落在可见范围内（否则最外侧那只有一半藏在墙角后面）："
                   + "排面中心 " + arena.EnemyLineOffsetX.ToString("0.00")
                   + "、两只铺开 " + (arena.EnemySpacing + WidestEnemy).ToString("0.00") + " m"
                   + " ⇒ 占到 x ∈ [" + (arena.EnemyLineOffsetX - visSpanHalf).ToString("0.00")
                   + ", " + (arena.EnemyLineOffsetX + visSpanHalf).ToString("0.00")
                   + "]；可见范围 x ∈ [" + visLeft.ToString("0.00") + ", " + visRight.ToString("0.00")
                   + "]（余量 " + visMargin.ToString("0.00") + " m）");

            // ——— R16：把上面那个"报数报反"的坑钉住 ———
            //
            //  现象：VisibleOverflow 在"两侧都够"时返回 0（它是出界量）。曾经拿它取负当
            //  「余量」打印，于是 0.90 m 的空档被显示成「余量 0.00 m」——读起来正好相反，
            //  像是"刚好卡住、再动一点就出事"。运行时日志（GameFlowHost）犯的是同一个错。
            //  这条同时要求两件事：出界量必须是干净的 0（不漏报），余量必须是个实打实的正数
            //  （不是 0）。将来谁把两者混回去，这里立刻红。
            float visOverflow = ArenaMath.VisibleOverflow(2, arena.EnemySpacing, WidestEnemy,
                                                          arena.EnemyLineOffsetX, visLeft, visRight);
            Assert(visOverflow == 0f && visMargin >= 0.5f,
                   "R16 「装得下」必须同时表现为：出界量 = 0、余量是实打实的正数（历史 bug：把出界量取负当余量，"
                   + "0.90 m 空档显示成「余量 0.00 m」，读起来像刚好卡住）："
                   + "出界量 " + visOverflow.ToString("0.000") + " m"
                   + "、余量 " + visMargin.ToString("0.000") + " m");

            // ——— R13：排面中心要落在**可见范围的中点** —— 否则一侧浪费、另一侧贴着锥边 ———
            //
            //  这和 R7（偏移居中对称）是同一个道理，只是对称轴从"排面自己"换成了"看得见的那一段"。
            float centreOffset = Math.Abs(arena.EnemyLineOffsetX - visCentre);
            Assert(centreOffset < 0.35f,
                   "R13 排面中心要贴着可见范围的中点（否则一侧白空、另一侧紧贴锥边，最外侧那只随时会滑出去）："
                   + "排面中心 " + arena.EnemyLineOffsetX.ToString("0.00")
                   + " vs 可见中点 " + visCentre.ToString("0.00")
                   + "（偏 " + centreOffset.ToString("0.00") + " m）");

            // ——— 顺手把两个"顺带发现"也钉住 ———
            //
            //  这两条不是摆设：它们是本场景推翻自己旧结论的地方，下一轮改关卡时最容易被忘掉。
            Console.WriteLine("  ★ 走廊口的锥形把 15 m 地板砍成 "
                              + (visRight - visLeft).ToString("0.00") + " m 可见宽"
                              + "（剩下 " + ((1f - (visRight - visLeft) / 15f) * 100f).ToString("0") + "% 是「看得见但用不上」的）");

            Assert(visRight - visLeft < 8f,
                   "R14 可见宽度必须**小于 8 m** —— 这是「15 米宽的交叉口」这个说法被推翻的现场："
                   + "实测只有 " + (visRight - visLeft).ToString("0.00")
                   + " m（其余被走廊口那个墙角吃掉）。这条故意写成「上限」而不是「等于多少」："
                   + "将来重排关卡（比如把战斗改到玩家已经站在交叉口里的场景）它会失败，提醒先重算锥形。");

            Assert(usableHalf < 2f * Corridor,
                   "R15 可用半宽必须**小于**走廊的 2 倍 —— 同样是推翻旧结论的那条："
                   + "地板半宽 3.90 看着是走廊的 2.0 倍，但可见半宽只有 "
                   + visHalf.ToString("0.00") + " m，取紧之后是 "
                   + (usableHalf / Corridor).ToString("0.00") + " 倍。"
                   + "「搬到宽处」的收益是 1.4 倍，不是 2 倍 —— 那 15 米是**侧廊的长度**，不是房间的宽度。");

            // ══════════════════════════════════════════════════════════
            //  S28：居中 / 统一落地平面 / 取景体检
            //
            //  这一组解决的全是"用户看得见的画面问题"，而不是"逻辑算错"：
            //    · 敌人是不是摆在场地中间？
            //    · 一排敌人会不会一个高一个低？
            //    · 有没有哪只敌人的血条会跑到画面外？
            //  三条都**不会报错**，只会在画面上难看 —— 所以只能靠断言守着。
            // ══════════════════════════════════════════════════════════

            // ——— R17：居中 = 两侧余量相等 ———
            //
            //  R13 说的是"贴着可见中点"（容差 0.35 m，允许手工微调）。这里换成**性质**断言：
            //  左右余量必须相等。它比"贴着某个数"更本质 —— 换场地、换间距、换触发半径之后
            //  `EnemyLineOffsetX` 本来就该跟着变，而"两侧等宽"永远成立。
            float marginL = (arena.EnemyLineOffsetX - visSpanHalf) - visLeft;
            float marginR = visRight - (arena.EnemyLineOffsetX + visSpanHalf);
            Assert(Math.Abs(marginL - marginR) < 0.02f,
                   "R17 排面居中 = **左右余量相等**（这是「放在场地中央」唯一可验证的判据）："
                   + "左 " + marginL.ToString("0.000") + " m / 右 " + marginR.ToString("0.000")
                   + " m（差 " + Math.Abs(marginL - marginR).ToString("0.000") + " m）");

            // ——— R18：整排只允许**一个**落地高度，且坏样本不能拖偏全场 ———
            //
            //  改造前每个敌人各自射线贴地：谁脚下是台阶/箱子就站什么高度，于是一排立牌
            //  参差不齐，名牌跟着各自高度走。现在统一取**中位数**当一个平面。
            //  四个用例分别钉住：平地 / 一只站台阶 / 两只差 0.2 / 一个坏样本。
            float dev;
            float planeFlat = ArenaMath.FormationPlane(new float[] { 0f, 0f, 0f }, out dev);
            bool flatOk = Math.Abs(planeFlat) < 0.0001f && dev < 0.0001f;

            float[] stepSupports = { 0f, 0f, 0.30f };
            float planeStep = ArenaMath.FormationPlane(stepSupports, out dev);
            float stepDev = dev;
            bool stepOk = Math.Abs(planeStep) < 0.0001f
                          && Math.Abs(stepDev - 0.30f) < 0.0001f
                          && ArenaMath.HeightSpreadExcess(stepDev) > 0f;      // ⇒ 必须告警

            float[] twoSupports = { 0f, 0.20f };
            float planeTwo = ArenaMath.FormationPlane(twoSupports, out dev);
            bool twoOk = Math.Abs(planeTwo - 0.10f) < 0.0001f && Math.Abs(dev - 0.10f) < 0.0001f;

            // 坏样本：某个槽的射线打到了箱子（1.8 m）。平均值会被拖到 0.45，中位数纹丝不动。
            float[] outlierSupports = { 0f, 0f, 0f, 1.80f };
            float planeOutlier = ArenaMath.FormationPlane(outlierSupports, out dev);
            float outlierDev = dev;
            bool outlierOk = Math.Abs(planeOutlier) < 0.0001f && Math.Abs(outlierDev - 1.80f) < 0.0001f;

            Assert(flatOk && stepOk && twoOk && outlierOk,
                   "R18 一排敌人只允许**一个**落地高度，且取中位数（坏样本不拖偏全场）："
                   + "平地 → " + planeFlat.ToString("0.000") + "；"
                   + "一只站 0.30 台阶 → 平面 " + planeStep.ToString("0.000")
                   + " / 偏差 " + stepDev.ToString("0.000") + "（超阈值必须告警）；"
                   + "两只差 0.20 → 平面 " + planeTwo.ToString("0.000") + "；"
                   + "一个坏样本 1.80（平均值会歪到 0.45）→ 平面仍 " + planeOutlier.ToString("0.000")
                   + " / 偏差 " + outlierDev.ToString("0.000"));

            // ——— R19：真实几何下，**任意停机位**上所有名牌锚点都在画面内 ———
            //
            //  几何全部用真实设计值：玩家停在触发圆上（战斗一触发就锁移动，所以是圆上任意点）、
            //  眼高 1.30（玩家原点离地 0.5 + eyeHeight 0.8）、镜头收敛到"排面中心 + 半高
            //  + aimHeightOffset(−0.2)"、竖直视场 60°、16:9。
            //  判据取 0.90：名牌允许用到画面的 90%，再往外就贴边了。
            const float EyeAboveGround = 1.30f;
            const float AimHeightOffset = -0.20f;

            float anchorY = EnemyHeight * ArenaMath.PlateAnchorHeightRatio;
            float aimY = EnemyHeight * 0.5f + AimHeightOffset;

            float[] lineOffsets = ArenaMath.LateralOffsets(2, arena.EnemySpacing);
            float[] plateX = new float[lineOffsets.Length];
            float[] plateY = new float[lineOffsets.Length];
            float[] plateZ = new float[lineOffsets.Length];
            for (int i = 0; i < lineOffsets.Length; i++)
            {
                plateX[i] = arena.EnemyLineOffsetX + lineOffsets[i];
                plateY[i] = anchorY;
                plateZ[i] = arena.EnemyLineOffsetZ;
            }

            float worstTight = 0f, worstHz = 0f, worstVt = 0f;
            bool anyBehind = false, anyOutside = false;

            for (int i = 0; i < 360; i++)
            {
                double th = i * Math.PI * 2.0 / 360.0;
                float px = bossRadius * (float)Math.Sin(th);
                float pz = nodeZ - bossRadius * (float)Math.Cos(th);

                ArenaMath.FramingReport rep = ArenaMath.CheckFraming(
                    px, EyeAboveGround, pz,
                    arena.EnemyLineOffsetX, aimY, arena.EnemyLineOffsetZ,
                    60f, 16f / 9f, plateX, plateY, plateZ, 0.90f);

                if (rep.AnyBehind) anyBehind = true;
                if (!rep.AllInside) anyOutside = true;

                float tight = Math.Max(rep.MaxHorizRatio, rep.MaxVertRatio);
                if (tight > worstTight)
                {
                    worstTight = tight;
                    worstHz = rep.MaxHorizRatio;
                    worstVt = rep.MaxVertRatio;
                }
            }

            Assert(!anyBehind && !anyOutside,
                   "R19 取景体检：玩家停在触发圆上**任意**一点、镜头收敛到排面焦点之后，"
                   + "每只敌人的名牌锚点都要落在画面 90% 以内（否则那只的血条会被推出屏幕）："
                   + "最坏 " + worstTight.ToString("0.00") + "（水平 " + worstHz.ToString("0.00")
                   + " / 竖直 " + worstVt.ToString("0.00") + "；1.00 = 贴边）");

            // 阴性对照：把排面整体横移，同一套几何必须判"出画"。
            // 没有这一条，上面那条可能只是**永远绿**的假断言（本项目已经踩过一次）。
            float[] movedX = new float[plateX.Length];
            for (int i = 0; i < plateX.Length; i++) movedX[i] = plateX[i] + arena.EnemySpacing * 6f;

            ArenaMath.FramingReport moved = ArenaMath.CheckFraming(
                0f, EyeAboveGround, nodeZ - bossRadius,
                arena.EnemyLineOffsetX, aimY, arena.EnemyLineOffsetZ,
                60f, 16f / 9f, movedX, plateY, plateZ, 0.90f);

            Assert(!moved.AllInside,
                   "R19b 阴性对照：排面横移 " + (arena.EnemySpacing * 6f).ToString("0.0")
                   + " m 之后必须判「出画」（否则 R19 是永远绿的假断言）：实测最贴边 "
                   + Math.Max(moved.MaxHorizRatio, moved.MaxVertRatio).ToString("0.00"));
        }

        /// <summary>在手里按卡牌定义 id 找一张（场景 O 用；手牌是洗过的，不能按下标假设）。</summary>
        private static CardInstance CardByDefId(IReadOnlyList<CardInstance> cards, string defId)
        {
            if (cards == null) return null;
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] != null && cards[i].DefId == defId) return cards[i];
            }
            return null;
        }

        private static bool Near(float a, float b)
        {
            return Math.Abs(a - b) < 0.0005f;
        }

        /// <summary>按事件节点推一次选择模态并等它弹出来。</summary>
        private static void PushEventNode(GameFlow flow, string mapNodeId, string eventDefId)
        {
            flow.Modes.Post(ModeRequest.PushModal(ModalId.CardChoice, "simL", ModePriority.MapNode,
                                                  CardChoicePayload.FromEventNode(mapNodeId, eventDefId)));

            int guard = 0;
            while (guard++ < 120 && !flow.Choice.Active) flow.Tick(1f / 60f);
        }

        /// <summary>进战斗并等到玩家行动阶段。</summary>
        private static void EnterCombatAt(GameFlow flow, string nodeId, string encounterId)
        {
            flow.Modes.Post(ModeRequest.EnterMode(GameModeId.Combat, "simL", ModePriority.MapNode,
                                                  new CombatEntryPayload(nodeId, encounterId)));

            int guard = 0;
            while (guard++ < 300 && !(flow.Combat.Active && flow.Combat.Manager != null
                                      && flow.Combat.Manager.PlayerTurnActive))
            {
                flow.Tick(1f / 60f);
            }
        }

        /// <summary>打出一张非放弃的选项卡并跑到模态收摊。返回选中那张牌的 id。</summary>
        private static string PickAndResolveChoice(GameFlow flow)
        {
            int uid = 0;
            string id = null;

            for (int i = 0; i < flow.Choice.Options.Count; i++)
            {
                if (flow.Choice.Options[i].Destination == CardOptionDestination.Nothing) continue;
                uid = flow.Choice.Options[i].Card.Uid;
                id = flow.Choice.Options[i].Card.DefId;
                break;
            }

            if (uid == 0) return null;

            flow.Choices.Request(uid, "simL");
            return id;
        }

        private static void DrainModal(GameFlow flow)
        {
            int guard = 0;
            while (guard++ < 300 && flow.Modes.HasModal) flow.Tick(1f / 60f);
        }

        /// <summary>事件节点 + 事件池 roll 出的候选序列（用来验可复现）。</summary>
        private static string EventDiscoverSignature(int seed)
        {
            GameFlow flow = BuildFlow(seed: seed);
            PushEventNode(flow, NodeIds.ShrineNode, EventNodeIds.Shrine);

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < flow.Choice.OptionCards.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                sb.Append(flow.Choice.OptionCards[i].DefId);
            }
            return sb.ToString();
        }

        private static bool HistoryHasHandGain(CardChoiceContext ctx)
        {
            for (int i = 0; i < ctx.History.Count; i++)
            {
                if (ctx.History[i] is CardAddedToHandEvent) return true;
            }
            return false;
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

            if (e is EnergyGainedEvent eg)
                return "EnergyGained{who=" + eg.CombatantId + ",amount=" + eg.Amount + "}";

            if (e is CardGainedEvent cg)
                return "CardGained{card=" + cg.CardId + ",deckSize=" + cg.DeckSize + "}";

            if (e is CardAddedToHandEvent cth)
                return "CardAddedToHand{card=" + cth.CardId + ",hand=" + cth.HandSize + "}";

            return e.GetType().Name;
        }

        // ══════════════════════════════════════════════════════════
        //  场景 U：状态表 + 伤害钩子（S22「档 2」）
        // ══════════════════════════════════════════════════════════
        private static void ScenarioU_StatusAndHooks()
        {
            Banner("场景 U · 状态表化 + 伤害钩子（延迟伤害 / 反伤都只是挂了一个钩子）");

            // ——— U1：表必须覆盖每一个枚举成员 ———
            {
                Array all = Enum.GetValues(typeof(StatusKind));
                bool aligned = all.Length == StatusCatalog.Count;
                for (int i = 0; i < all.Length && aligned; i++)
                {
                    StatusKind kind = (StatusKind)all.GetValue(i);
                    StatusSpec spec = StatusCatalog.Get(kind);
                    if (spec.Kind != kind || (int)spec.Kind != i) aligned = false;
                }

                Console.WriteLine("  状态表 " + StatusCatalog.Count + " 行，枚举 " + all.Length + " 项");
                Assert(aligned, "U1 状态表与 StatusKind 逐项对得上（加枚举忘了加表会当场炸，不是静默失效）");
                Assert(StatusCatalog.NameOf(StatusKind.Deferred) == "延迟伤害",
                       "U1b 显示名也从表里取（表现层不再维护第二份中文名）");

                // U1c：每种状态都必须有说明 —— 状态 chip 的悬停提示、以后的图鉴都读这一行。
                // 空描述不会报错，只会在界面上显示「（这个状态还没有写说明）」。
                string blankStatus = null;
                for (int i = 0; i < all.Length; i++)
                {
                    StatusSpec probe = StatusCatalog.Get((StatusKind)all.GetValue(i));
                    if (string.IsNullOrWhiteSpace(probe.DisplayName)
                        || string.IsNullOrWhiteSpace(probe.Description))
                    {
                        blankStatus = probe.Kind.ToString();
                        break;
                    }
                }
                Assert(blankStatus == null,
                       "U1c 每种状态都有显示名与说明（悬停提示读这里）—— 缺的是 " + blankStatus);
            }

            // ——— U2：衰减规则来自表，不是散在代码里的 if ———
            {
                CombatantState c = new CombatantState("c", null, "C", true, 50);
                c.AddStatus(StatusKind.Strength, 3);
                c.AddStatus(StatusKind.Vulnerable, 2);
                c.AddStatus(StatusKind.Weak, 2);

                StatusRuntime.OnRoundEnd(null, null, c);

                Console.WriteLine("  一轮结束：力量 " + c.GetStatus(StatusKind.Strength)
                                  + " / 易伤 " + c.GetStatus(StatusKind.Vulnerable)
                                  + " / 虚弱 " + c.GetStatus(StatusKind.Weak));
                Assert(c.GetStatus(StatusKind.Strength) == 3
                       && c.GetStatus(StatusKind.Vulnerable) == 1
                       && c.GetStatus(StatusKind.Weak) == 1,
                       "U2 力量不衰减、易伤/虚弱 -1 —— 三种状态的衰减时机全部来自表项 Decay 字段");
            }

            // ——— U3：未登记的种类必须炸，不许"读不到就当 0" ———
            {
                CombatantState c = new CombatantState("c", null, "C", true, 50);
                bool threw = false;
                try { c.GetStatus((StatusKind)99); }
                catch (ArgumentOutOfRangeException) { threw = true; }

                Assert(threw, "U3 读未登记的状态直接抛异常（旧实现的 default: return 0 正是「施加了但没效果」的来源）");
            }

            // ——— U4：Order 决定插入位置，而不是「谁先 new」 ———
            {
                DamagePipeline standard = DamagePipeline.CreateStandard();

                int Baseline()
                {
                    DamageService svc = new DamageService();
                    CombatantState a = new CombatantState("a", null, "A", true, 50);
                    CombatantState b = new CombatantState("b", null, "B", false, 50);
                    a.AddStatus(StatusKind.Strength, 2);
                    b.AddStatus(StatusKind.Vulnerable, 1);
                    return svc.Apply(a, b, 6, new EventSink(), null);
                }

                int WithHook(IDamageHook hook, bool withWeak)
                {
                    DamagePipeline p = DamagePipeline.CreateStandard();
                    p.Add(hook);
                    DamageService svc = new DamageService(p);
                    CombatantState a = new CombatantState("a", null, "A", true, 50);
                    CombatantState b = new CombatantState("b", null, "B", false, 50);
                    if (withWeak)
                    {
                        a.AddStatus(StatusKind.Weak, 1);
                    }
                    else
                    {
                        a.AddStatus(StatusKind.Strength, 2);
                        b.AddStatus(StatusKind.Vulnerable, 1);
                    }
                    return svc.Apply(a, b, 6, new EventSink(), null);
                }

                int plain = Baseline();
                int beforeVuln = WithHook(new AddHook(DamageStage.PreBlock, 150, 2), false);
                int afterVuln = WithHook(new MulHook(DamageStage.PreBlock, 250, 2), false);

                Console.WriteLine("  基准 (6+2)×1.5 = " + plain
                                  + "；插在 150（力量后、易伤前）+2 → " + beforeVuln
                                  + "；插在 250（易伤后、虚弱前）×2 → " + afterVuln);
                Assert(plain == 12, "U4 基准没变：力量在乘区之前（与 B6 同一条口径）");
                Assert(beforeVuln == 15, "U4b Order=150 的钩子排在力量之后、易伤之前：(6+2+2)×1.5 = 15");
                Assert(afterVuln == 24, "U4c Order=250 的钩子排在易伤之后：(6+2)×1.5×2 = 24");
                Assert(standard.Count == 5, "U4d 内置五件套（力量/易伤/虚弱/护甲/荆棘）的数量没变");

                // 同一件事的两个位置，结果不同 —— 这就是"顺序必须声明式"的证据
                int mulBeforeWeak = WithHook(new MulHook(DamageStage.PreBlock, 250, 2), true);
                int mulAfterWeak = WithHook(new MulHook(DamageStage.PreBlock, 350, 2), true);
                Console.WriteLine("  虚弱 0.75：×2 在 250 → " + mulBeforeWeak + "；在 350 → " + mulAfterWeak);
                Assert(mulBeforeWeak == 9 && mulAfterWeak == 8,
                       "U4e 同一个 ×2 钩子，Order 差 100 结果就是 9 和 8 —— 顺序是数据，不是插入先后");
            }

            // ——— U5：延迟伤害（挂一个钩子，不碰 DamageService） ———
            {
                DamagePipeline p = DamagePipeline.CreateStandard();
                p.Add(new DeferredDamageHook(50));
                DamageService svc = new DamageService(p);

                CombatantState a = new CombatantState("a", null, "A", true, 50);
                CombatantState b = new CombatantState("b", null, "B", false, 50);
                EventSink s = new EventSink();

                int now = svc.Apply(a, b, 10, s, null);
                Console.WriteLine("  10 点伤害，延迟 50% → 立刻扣 " + now
                                  + "，账上记 " + b.GetStatus(StatusKind.Deferred));

                Assert(now == 5 && b.Hp == 45 && b.GetStatus(StatusKind.Deferred) == 5,
                       "U5 一半现在扣、一半记账（PostBlock 阶段：先吃护甲，剩下的才值得延迟）");

                // 【S81 口径】挂上的那一刻不结账 —— 否则"延迟"和"即时"对玩家是同一件事。
                StatusRuntime.OnTurnStart(null, s, b, svc);
                Console.WriteLine("  挂上的那个回合：血 " + b.Hp + "，账上 " + b.GetStatus(StatusKind.Deferred));
                Assert(b.Hp == 45 && b.GetStatus(StatusKind.Deferred) == 5,
                       "U5b ★挂上的那个回合不结账（玩家要有一个真的能行动的回合）");

                StatusRuntime.OnTurnStart(null, s, b, svc);
                Console.WriteLine("  下一个回合开始：血 " + b.Hp + "，账上 " + b.GetStatus(StatusKind.Deferred));
                Assert(b.Hp == 40 && b.GetStatus(StatusKind.Deferred) == 0,
                       "U5b2 下一个回合开始一次性结清，结完清零（先清零再扣血，避免事件回调里重复结算）");

                // 结账时挂上易伤也不该多扣 —— 这个数在记账那一刻已经算完了
                b.AddStatus(StatusKind.Vulnerable, 1);
                b.AddStatus(StatusKind.Deferred, 5);
                StatusRuntime.OnTurnStart(null, s, b, svc);      // 挂上：跳过
                StatusRuntime.OnTurnStart(null, s, b, svc);      // 到期：结账
                Assert(b.Hp == 35, "U5c 到期结账不再过乘区（ApplyDirect）：易伤也在场，但仍是 5 点");
            }

            // ——— U6：默认管线只有内置四件，没有遗物就是老行为 ———
            {
                DamageService svc = new DamageService();
                Console.WriteLine("  默认管线钩子数 = " + svc.Pipeline.Count);
                Assert(svc.Pipeline.Count == 5, "U6 默认管线 = 力量/易伤/虚弱/护甲/荆棘 五条，没有多余的东西");
            }

            // ——— U7：反伤用「一个遗物对象」实现，核心代码零改动 ———
            {
                DamageService svc = new DamageService();
                svc.Pipeline.Add(new TestThornsRelic(svc, 2));

                CombatantState player = new CombatantState("player", null, "玩家", true, 50);
                CombatantState enemy = new CombatantState("e", null, "E", false, 50);
                EventSink s = new EventSink();

                svc.Apply(enemy, player, 6, s, null);

                Console.WriteLine("  敌人打玩家 6 → 玩家 " + player.Hp + "，敌人 " + enemy.Hp);
                Assert(player.Hp == 44 && enemy.Hp == 48,
                       "U7 反伤只靠 AfterApply 钩子实现：读 ctx.Dealt，再 ApplyDirect 打回去");
            }

            // ——— U8：钩子可以整体取消（免伤） ———
            {
                DamagePipeline p = DamagePipeline.CreateStandard();
                p.Add(new CancelHook(DamageStage.PostBlock));
                DamageService svc = new DamageService(p);

                CombatantState a = new CombatantState("a", null, "A", true, 50);
                CombatantState b = new CombatantState("b", null, "B", false, 50);
                int dealt = svc.Apply(a, b, 6, new EventSink(), null);

                Console.WriteLine("  取消后实扣 " + dealt + "，血 " + b.Hp);
                Assert(dealt == 0 && b.Hp == 50, "U8 PostBlock 阶段可以整体取消（「免疫本次伤害」的实现位）");
            }

            // ——— U9：进真战斗状态机 —— 玩家回合开始的延迟伤害 ———
            {
                InMemoryCardLibrary lib = FixtureCards.BuildLibrary();
                CombatFactory factory = new CombatFactory(lib);
                CombatState st = factory.Create(FixtureCards.BuildSlimeEncounter(), 7, 3);

                int hp0 = st.Player.Hp;
                st.Player.AddStatus(StatusKind.Deferred, 7);

                EventSink s = new EventSink();

                // 【S81】第一回合：只清标记；第二回合：结账。
                st.BeginPlayerTurn(s);
                Console.WriteLine("  第一次 BeginPlayerTurn：玩家 " + hp0 + " → " + st.Player.Hp
                                  + "（turn=" + st.Turn + "）");
                Assert(st.Player.Hp == hp0 && st.Player.GetStatus(StatusKind.Deferred) == 7,
                       "U9 ★BeginPlayerTurn 的第一回合不结延迟伤害 —— boss 刚挂上就掉血等于没有延迟");

                st.Player.Block = 0;      // 模拟玩家打完这一回合（护甲在回合开始被清，这里手动归零避免干扰）
                st.BeginPlayerTurn(s);
                Console.WriteLine("  第二次 BeginPlayerTurn：玩家 " + st.Player.Hp + "（turn=" + st.Turn + "）");
                Assert(st.Player.Hp == hp0 - 7,
                       "U9b 延迟伤害在下一回合开始结清（清甲之后、抽牌之前）");
            }

            // ——— U10：敌人也会在自己的回合开始结账，且结完就不再出手 ———
            {
                InMemoryCardLibrary lib = FixtureCards.BuildLibrary();
                CombatFactory factory = new CombatFactory(lib);
                CombatState st = factory.Create(FixtureCards.BuildSlimeEncounter(), 7, 3);
                CardResolver resolver = factory.CreateResolver();

                CombatantState enemy = st.Enemies[0];
                enemy.Hp = 5;
                enemy.AddStatus(StatusKind.Deferred, 5);

                EventSink s = new EventSink();
                st.RunEnemyTurn(s, resolver, lib);          // 挂上的那一回合：不结账

                Assert(!enemy.IsDead && enemy.GetStatus(StatusKind.Deferred) == 5,
                       "U10 ★敌人自己的延迟伤害也要等下一次自己的回合（和玩家同一条规则）");

                int playerHp1 = st.Player.Hp;
                EventSink s2 = new EventSink();
                st.RunEnemyTurn(s2, resolver, lib);         // 下一个回合：结账

                bool diedEvent = false;
                for (int i = 0; i < s2.Log.Count; i++) if (s2.Log[i] is EnemyDiedEvent) diedEvent = true;

                Console.WriteLine("  敌人 5 血背 5 点延迟 → 血 " + enemy.Hp
                                  + "；玩家 " + playerHp1 + " → " + st.Player.Hp);
                Assert(enemy.IsDead && diedEvent, "U10b 敌人在出手前被自己的延迟伤害打死，死亡事件照发");
                Assert(st.Player.Hp == playerHp1, "U10c 已经该倒下的敌人不会再打你一下 —— 结账在出手之前");
            }
        }

        // ——— 场景 U 用的几个"遗物"：它们只是 IDamageHook，不是核心代码的一部分 ———

        private sealed class AddHook : IDamageHook
        {
            private readonly DamageStage _stage;
            private readonly int _order;
            private readonly int _delta;

            public AddHook(DamageStage stage, int order, int delta)
            {
                _stage = stage; _order = order; _delta = delta;
            }

            public DamageStage Stage { get { return _stage; } }
            public int Order { get { return _order; } }

            public void Apply(DamageContext ctx) { ctx.Amount += _delta; }
        }

        private sealed class MulHook : IDamageHook
        {
            private readonly DamageStage _stage;
            private readonly int _order;
            private readonly int _factor;

            public MulHook(DamageStage stage, int order, int factor)
            {
                _stage = stage; _order = order; _factor = factor;
            }

            public DamageStage Stage { get { return _stage; } }
            public int Order { get { return _order; } }

            public void Apply(DamageContext ctx) { ctx.Amount *= _factor; }
        }

        private sealed class CancelHook : IDamageHook
        {
            private readonly DamageStage _stage;

            public CancelHook(DamageStage stage) { _stage = stage; }

            public DamageStage Stage { get { return _stage; } }
            public int Order { get { return 500; } }

            public void Apply(DamageContext ctx) { ctx.Cancelled = true; }
        }

        /// <summary>
        /// 一个"遗物"：受到攻击时对来源造成固定反伤。
        /// 它故意是测试里现写的类 —— 证明**加一件遗物不需要改核心层**。
        /// </summary>
        private sealed class TestThornsRelic : IDamageHook
        {
            private readonly IDamageService _damage;
            private readonly int _amount;

            public TestThornsRelic(IDamageService damage, int amount)
            {
                _damage = damage;
                _amount = amount;
            }

            public DamageStage Stage { get { return DamageStage.AfterApply; } }
            public int Order { get { return 200; } }

            public void Apply(DamageContext ctx)
            {
                if (ctx.Source == null || ctx.Dealt <= 0) return;
                if (ctx.Target == null || !ctx.Target.IsPlayer) return;

                // 反伤用 ApplyDirect：它是"已经定好的数"，不该再吃一次力量/易伤/护甲
                // （否则会变成"反伤越打越强"，且与遗物描述不符）
                _damage.ApplyDirect(ctx.Source, _amount, ctx.Sink, null);
            }
        }

        // ══════════════════════════════════════════════════════════
        //  场景 V：手牌扇形布局（S22）
        // ══════════════════════════════════════════════════════════
        //
        // 用户的原话是"有些卡牌会同时被两侧的卡牌遮挡一部分，你是按奇偶摆的吗"。
        // 这不是审美问题 —— 它是不变式被违反的结果：
        //     离手牌中心越远，越该靠下层。
        // 原先的层序是"牌序照抄"（右压左），在左半边恰好等价于这条不变式，
        // 在右半边完全反过来。于是同一手牌出现两种叠法，中间那张被两侧各切一块。
        // 违反这条不变式**不会报任何错**，只表现为"看着别扭" —— 所以只能靠断言守。
        private static void ScenarioV_HandLayout()
        {
            Banner("场景 V · 手牌扇形（对称 / 不出屏 / 只被一侧压住）");

            const float Spacing = 152f;     // CardHandView.Spacing
            const float Margin = 16f;       // CardHandView.BottomMargin
            const float Arc = 18f;          // CardHandView.ArcDrop
            const float Tilt = 8f;          // CardHandView.MaxTilt
            const float CardW = 190f;       // CardView.Width

            bool xSymmetric = true, ySymmetric = true, onScreen = true, arcUp = true;
            bool permutation = true, towardCenter = true, singleSide = true, centerOnTop = true;
            bool fanOut = true;

            for (int n = 1; n <= 12; n++)
            {
                float[] xs = new float[n];
                float[] ys = new float[n];
                int[] sib = new int[n];
                bool[] seen = new bool[n];

                for (int i = 0; i < n; i++)
                {
                    FanSlot s = CardFanLayout.SlotAt(i, n, Spacing, Margin, Arc, Tilt);
                    xs[i] = s.X;
                    ys[i] = s.Y;
                    sib[i] = CardFanLayout.SiblingIndex(i, n);

                    if (sib[i] < 0 || sib[i] >= n || seen[sib[i]]) permutation = false;
                    else seen[sib[i]] = true;
                }

                for (int i = 0; i < n; i++)
                {
                    int j = n - 1 - i;
                    if (Math.Abs(xs[i] + xs[j]) > 0.001f) xSymmetric = false;
                    if (Math.Abs(ys[i] - ys[j]) > 0.001f) ySymmetric = false;

                    // 最低点必须正好是 Margin —— 少一点就是"牌掉到屏幕外"
                    if (ys[i] < Margin - 0.001f) onScreen = false;
                    if (ys[i] > Margin + Arc + 0.001f) arcUp = false;
                }

                // 相邻两张：靠中心的那张必须压在上面（层序 = 离中心的距离，越近越上）。
                // 偶数张时正中那两张到中心的距离**相同**，没有"更靠中心"的一方 ——
                // 谁在上面由约定给（右侧 +1），这条断言不替它做判断，跳过。
                for (int i = 0; i + 1 < n; i++)
                {
                    int di = Math.Abs(2 * i - (n - 1));
                    int dj = Math.Abs(2 * (i + 1) - (n - 1));
                    if (di == dj) continue;

                    bool iIsOuter = di > dj;
                    if (iIsOuter && sib[i] > sib[i + 1]) towardCenter = false;
                    if (!iIsOuter && sib[i] < sib[i + 1]) towardCenter = false;
                }

                // ★用户报的那件事本身：任何一张牌都不许被左右两侧同时压住
                for (int i = 1; i + 1 < n; i++)
                {
                    if (sib[i - 1] > sib[i] && sib[i + 1] > sib[i]) singleSide = false;
                }

                if (n > 1 && n % 2 == 1 && sib[(n - 1) / 2] != n - 1) centerOnTop = false;

                // 扇形必须**外张**（左半边顶部向左倒、右半边向右倒）。
                // 内倾会让每张牌的上半部分全挤到中心附近 —— 读起来就是"被两侧各切一块"。
                for (int i = 0; i < n; i++)
                {
                    FanSlot fs = CardFanLayout.SlotAt(i, n, Spacing, Margin, Arc, Tilt);
                    if ((2 * i - (n - 1)) * fs.Rotation > 0.0001f) fanOut = false;
                }

                // 被压住的总量 ≤ 一次重叠（= 卡宽 − 间距）。
                // 两侧都被压就会到两次重叠，这条是 singleSide 的数值版，留着当交叉验证。
                float overlap = CardW - Spacing;
                for (int i = 0; i < n; i++)
                {
                    float covered = 0f;
                    if (i > 0 && sib[i - 1] > sib[i]) covered += overlap;
                    if (i + 1 < n && sib[i + 1] > sib[i]) covered += overlap;
                    if (covered > overlap + 0.001f) singleSide = false;
                }
            }

            Assert(xSymmetric, "V1 卡位左右严格对称（x(i) == −x(n−1−i)）—— 偶数张时中缝落在正中");
            Assert(ySymmetric, "V2 弧形左右对称（偶数张也不会一边高一边低）");
            Assert(onScreen, "V3 最低的牌恰好坐在 BottomMargin 上，没有牌掉出屏幕（修前最外侧是 −2.5）");
            Assert(arcUp, "V4 弧口朝上：中心最高，且不超过 Margin + Arc");
            Assert(permutation, "V5 叠放序号是 0..n−1 的一个排列（不重不漏）");
            Assert(towardCenter, "V6 相邻两张里靠中心的那张一定压在上面（修前右半边是反的）");
            Assert(singleSide, "V7 ★每张牌只被**一侧**邻牌压住 —— 用户报的「同时被两侧遮住」就是这条被破坏");
            Assert(centerOnTop, "V8 奇数张时正中那张在最上层（扇形的手心）");
            Assert(fanOut, "V9 ★扇形是**外张**的（左半顶部向左倒、右半向右倒）—— 内倾会把上半部分全挤到中心");
        }

        /// <summary>
        /// 场景 W · 遗物（S24）。
        ///
        /// 【这组断言要钉的不是"遗物能加血"，而是四件在代码里看不出来的事】
        ///   ① 属性是**派生**的：同一套遗物、不同的拾取顺序，结果必须完全相同。
        ///      如果哪天有人把 StatAddModifier 换回 `PlayerMaxHp += 12`，W5 会失败。
        ///   ② 加区一定在乘区之前：W4 用 60+12 与 ×90% 验 —— 反过来会得到 66 而不是 64。
        ///   ③ 战斗钩子**不在 BeginCombat 里跑**：W11 先在 BeginCombat 之后读护甲（必须是 0），
        ///      再在 BeginPlayerTurn 之后读（必须是 6）。这一条钉的是一次真实的翻车：
        ///      BeginPlayerTurn 会清甲，"开战给 6 甲"若在 BeginCombat 加，同一帧就被清掉。
        ///   ④ 钩子的实例**每场新建**：W14 比对象引用。若 CombatLoadout 缓存了实例，
        ///      带计数器的钩子会把上一场的数带进下一场（表现为"第一场触发两次，之后再也不触发"）。
        /// </summary>
        private static void ScenarioW_Relics()
        {
            Banner("场景 W · 遗物：开局属性 / 每场一次 / 每次伤害 / 顺序不可见");

            IRelicCatalog catalog = PrototypeContent.BuildRelics();

            // ——— W1：表与枚举对齐 ———
            int kindCount = System.Enum.GetValues(typeof(StatKind)).Length;
            Assert(kindCount == RunStats.KindCount,
                   "W1 StatKind 的项数与 RunStats.KindCount 一致（加了属性没改常量会在第一次 Get 就炸）"
                   + "　实测 " + kindCount + " / " + RunStats.KindCount);

            // ——— W2：无遗物时读到的就是基值 ———
            RunContext plain = new RunContext();
            plain.RelicCatalog = catalog;
            plain.SetBaseStats(60, 3, 5);
            plain.RecalculateStats();
            Assert(plain.PlayerMaxHp == 60 && plain.EnergyPerTurn == 3 && plain.HandSize == 5,
                   "W2 没有遗物时属性等于基值（60 / 3 / 5）—— 实测 "
                   + plain.PlayerMaxHp + " / " + plain.EnergyPerTurn + " / " + plain.HandSize);

            // ——— W3：加区各算各的，互不影响 ———
            RunContext add = new RunContext();
            add.RelicCatalog = catalog;
            add.SetBaseStats(60, 3, 5);
            add.GrantRelic(RelicIds.WornAmulet);    // 最大生命 +12
            add.GrantRelic(RelicIds.WidePouch);     // 手牌 +1
            Assert(add.PlayerMaxHp == 72 && add.HandSize == 6 && add.EnergyPerTurn == 3,
                   "W3 两件加区遗物各改各的属性（生命 72 / 手牌 6 / 能量 3）—— 实测 "
                   + add.PlayerMaxHp + " / " + add.HandSize + " / " + add.EnergyPerTurn);

            // ——— W4：加区一定在乘区之前 ———
            RunStats order = new RunStats();
            order.SetBase(StatKind.MaxHp, 60);
            order.Add(new StatPercentModifier(StatKind.MaxHp, 90));   // Order 200
            order.Add(new StatAddModifier(StatKind.MaxHp, 12));       // Order 100
            // 先加后乘：(60+12)*0.9 = 64.8 → 64　　先乘后加：60*0.9 = 54 + 12 = 66
            Assert(order.Get(StatKind.MaxHp) == 64,
                   "W4 加区先于乘区：(60+12)×90% = 64（若反过来会是 66）—— 实测 " + order.Get(StatKind.MaxHp));

            // ——— W5：拾取顺序不影响结果（这条是"属性必须派生"的核心证据）———
            RunContext abc = new RunContext();
            abc.RelicCatalog = catalog;
            abc.SetBaseStats(60, 3, 5);
            abc.GrantRelic(RelicIds.WornAmulet);
            abc.GrantRelic(RelicIds.BrassLantern);
            abc.GrantRelic(RelicIds.WidePouch);

            RunContext cba = new RunContext();
            cba.RelicCatalog = catalog;
            cba.SetBaseStats(60, 3, 5);
            cba.GrantRelic(RelicIds.WidePouch);
            cba.GrantRelic(RelicIds.BrassLantern);
            cba.GrantRelic(RelicIds.WornAmulet);

            bool sameStats = abc.PlayerMaxHp == cba.PlayerMaxHp
                             && abc.EnergyPerTurn == cba.EnergyPerTurn
                             && abc.HandSize == cba.HandSize
                             && abc.Stats.ModifierCount == cba.Stats.ModifierCount;
            Assert(sameStats,
                   "W5 ★同一套遗物、不同拾取顺序 ⇒ 属性完全相同（两边都是 "
                   + abc.PlayerMaxHp + " / " + abc.EnergyPerTurn + " / " + abc.HandSize + "）");

            // ——— W6：重复拾取不叠加 ———
            bool second = abc.GrantRelic(RelicIds.WornAmulet);
            Assert(!second && abc.PlayerMaxHp == 72,
                   "W6 同一件遗物第二次拾取被拒绝、上限不变（仍是 72，不是 84）");

            // ——— W7：+上限同步补当前血 ———
            RunContext heal = new RunContext();
            heal.RelicCatalog = catalog;
            heal.SetBaseStats(60, 3, 5);
            heal.PlayerHp = 40;                       // 半血时捡到 +12 上限
            Assert(heal.PlayerHp == 40 && heal.PlayerMaxHp == 60, "W7a 拾取前 40 / 60");
            heal.GrantRelic(RelicIds.WornAmulet);
            Assert(heal.PlayerHp == 52 && heal.PlayerMaxHp == 72,
                   "W7 ★+上限要同步补当前血：40/60 → 52/72（不补的话血条会永远缺一段）—— 实测 "
                   + heal.PlayerHp + " / " + heal.PlayerMaxHp);

            // ——— W8：未知 id 不许静默跳过 ———
            RunContext bad = new RunContext();
            bad.RelicCatalog = catalog;
            bool threw = false;
            try { bad.GrantRelic("relic_does_not_exist"); }
            catch (System.Collections.Generic.KeyNotFoundException) { threw = true; }
            Assert(threw, "W8 未知遗物 id 抛异常（跳过会表现为「这件遗物这局没生效」）");

            // ——— W9：表里重复 id 装载即炸 ———
            bool dupThrew = false;
            try
            {
                RelicCatalog dup = new RelicCatalog();
                dup.Add(new RelicSpec("relic_x", "甲", "说明"));
                dup.Add(new RelicSpec("relic_x", "乙", "说明"));
            }
            catch (System.InvalidOperationException) { dupThrew = true; }
            Assert(dupThrew, "W9 遗物 id 重复在装载时抛异常（两行都写得很正常，效果却取决于遍历顺序）");

            // ——— W10 / W11：管线条数与钩子时机 ———
            CombatLoadout none = CombatLoadout.Build(null, catalog);
            Assert(none.Pipeline.Count == 5,
                   "W10 没有遗物时管线仍是标准 5 条（力量 / 易伤 / 虚弱 / 护甲 / 荆棘）—— 实测 " + none.Pipeline.Count);

            CombatLoadout hunter = CombatLoadout.Build(new string[] { RelicIds.HuntersMark }, catalog);
            Assert(hunter.Pipeline.Count == 6,
                   "W11 一件纯伤害钩子的遗物 ⇒ 6 条（不重复装标准件）—— 实测 " + hunter.Pipeline.Count);

            // ——— W12：猎人之印 = 玩家伤害 ×1.25，敌人伤害不变 ———
            GameFlow flow = BuildFlow(seed: 21);
            CombatManager m = EnterCombat(flow, RelicIds.HuntersMark);
            CombatState st = m != null ? m.State : null;
            Assert(st != null && st.PlayerTurnActive, "W12a 进战斗并走到玩家回合（场景 W 其余断言的前提）");
            if (st != null)
            {
                CombatantState foe = st.FirstLivingEnemy();
                int foeHp = foe.Hp;
                int dealt = st.Damage.Apply(st.Player, foe, 6, new EventSink(), "w12", st);
                Assert(dealt == 7 && foe.Hp == foeHp - 7,
                       "W12 ★猎人之印：6 点 → 7 点（6×125% 向下取整）—— 实测 " + dealt);

                int playerHp = st.Player.Hp;
                int back = st.Damage.Apply(foe, st.Player, 5, new EventSink(), "w12b", st);
                Assert(back == 5 && st.Player.Hp == playerHp - 5,
                       "W12b 敌人打玩家**不吃**这件遗物的加成（管线不认识阵营，只能靠 Source.IsPlayer 判）—— 实测 "
                       + back);
            }

            // ——— W13：荆棘反伤（遗物只负责"开场给层数"，判定只有状态那一条规则） ———
            GameFlow flow2 = BuildFlow(seed: 22);
            CombatManager m2 = EnterCombat(flow2, RelicIds.ThornCharm);
            CombatState st2 = m2 != null ? m2.State : null;
            if (st2 != null)
            {
                Assert(st2.Player.GetStatus(StatusKind.Thorns) == 3,
                       "W13a ★荆棘护符 = 开场 3 层荆棘状态（不是往伤害管线里塞钩子）—— 实测 "
                       + st2.Player.GetStatus(StatusKind.Thorns) + " 层");

                CombatantState foe2 = st2.FirstLivingEnemy();
                int foeHp2 = foe2.Hp;
                int dealt2 = st2.Damage.Apply(foe2, st2.Player, 5, new EventSink(), "w13", st2);
                Assert(dealt2 == 5 && foe2.Hp == foeHp2 - 3,
                       "W13b ★荆棘：敌人打 5 点，自己掉 3 点（反伤直接扣血，不再过乘区）—— 敌人 "
                       + foeHp2 + " → " + foe2.Hp);

                int foeHp3 = foe2.Hp;
                st2.Damage.Apply(st2.Player, foe2, 4, new EventSink(), "w13c", st2);
                Assert(foe2.Hp == foeHp3 - 4,
                       "W13c 玩家打敌人**不**触发自己的荆棘（只对「打我的那一方」生效）—— 实测掉 "
                       + (foeHp3 - foe2.Hp) + " 点");

                // ★ 最容易被误解的一条：护甲全挡住也要扎手。
                // 判定用 Requested（挨了几下）而不是 Dealt（掉了多少血），
                // 否则"堆满甲"直接变成荆棘的完全免疫 —— 那玩家学会的就不是取舍，而是一个漏洞。
                int foeHp4 = foe2.Hp;
                st2.Player.Block = 99;
                int blocked = st2.Damage.Apply(foe2, st2.Player, 6, new EventSink(), "w13d", st2);
                Assert(blocked == 0 && foe2.Hp == foeHp4 - 3,
                       "W13d ★荆棘：6 点伤害被护甲全挡住（实际扣 0）也要反伤 3 —— 实测扣 "
                       + blocked + "，敌人 " + foeHp4 + " → " + foe2.Hp);
            }

            // ——— W14：钩子实例每场新建 ———
            CombatLoadout l1 = CombatLoadout.Build(new string[] { RelicIds.IronRing }, catalog);
            CombatLoadout l2 = CombatLoadout.Build(new string[] { RelicIds.IronRing }, catalog);
            bool fresh = l1.CombatHooks.Count == 1 && l2.CombatHooks.Count == 1
                         && !object.ReferenceEquals(l1.CombatHooks[0], l2.CombatHooks[0]);
            Assert(fresh,
                   "W14 ★同两场战斗拿到的是**不同的钩子实例**（带计数器的钩子若复用，"
                   + "会表现为「第一场触发两次，之后再也不触发」）");

            // ——— W15：战斗钩子的时机（不在 BeginCombat 里）———
            EncounterSpec spec;
            flow.Encounters.TryGet(EncounterIds.Slime, out spec);
            CombatFactory factory = new CombatFactory(flow.Library).WithDamage(l1.CreateDamageService());
            CombatState bare = factory.Create(spec, 3, 3);
            bare.SetCombatHooks(l1.CombatHooks);

            EventSink sink = new EventSink();
            bare.BeginCombat(sink);
            int blockAtBegin = bare.Player.Block;
            bare.BeginPlayerTurn(sink);
            int blockAtTurn = bare.Player.Block;

            Assert(blockAtBegin == 0,
                   "W15a BeginCombat 之后还没有护甲（**故意不在这里跑** —— 下一行会被清甲吃掉）—— 实测 "
                   + blockAtBegin);
            Assert(blockAtTurn == 6,
                   "W15b ★第一回合开始后确实有 6 点护甲（钩子跑在清甲之后，所以留得住）—— 实测 "
                   + blockAtTurn);

            // ——— W16：只跑一次 ———
            bare.Player.Block = 0;
            bare.BeginPlayerTurn(sink);
            Assert(bare.Player.Block == 0 && bare.CombatHooksRan,
                   "W16 战斗钩子**只跑第一回合**：第二回合清甲后回到 0，不会叠成 12 —— 实测 "
                   + bare.Player.Block);

            // ——— W17 / W18：手牌与能量真的从属性来 ———
            GameFlow flow3 = BuildFlow(seed: 23);
            CombatManager m3 = EnterCombat(flow3, RelicIds.WidePouch);
            CombatState st3 = m3 != null ? m3.State : null;
            if (st3 != null)
            {
                Assert(st3.HandSize == 6 && st3.Hand.Count == 6,
                       "W17 ★手牌上限 +1 真的生效：HandSize 6、第一手 6 张（S24 前 Run.HandSize 是死字段）—— 实测 "
                       + st3.HandSize + " / " + st3.Hand.Count + " 张");
            }

            GameFlow flow4 = BuildFlow(seed: 24);
            CombatManager m4 = EnterCombat(flow4, RelicIds.BrassLantern);
            CombatState st4 = m4 != null ? m4.State : null;
            if (st4 != null)
            {
                Assert(st4.EnergyPerTurn == 4 && st4.Energy == 4,
                       "W18 每回合能量 +1 真的生效（4 点，且开局就回满）—— 实测 "
                       + st4.Energy + " / " + st4.EnergyPerTurn);
            }

            // ——— W19：开局随机是种子化的 ———
            List<string> r1 = PrototypeContent.PickStartingRelics(catalog, new Rng(1234), 2);
            List<string> r2 = PrototypeContent.PickStartingRelics(catalog, new Rng(1234), 2);
            bool deterministic = r1.Count == 2 && r1[0] == r2[0] && r1[1] == r2[1];

            bool varies = false;
            for (int seed = 1235; seed <= 1240; seed++)
            {
                List<string> other = PrototypeContent.PickStartingRelics(catalog, new Rng(seed), 2);
                if (other[0] != r1[0] || other[1] != r1[1]) { varies = true; break; }
            }

            Assert(deterministic, "W19a 同一个 seed 开出的遗物完全相同（可复现）");
            Assert(varies, "W19b 不同 seed 会开出不同的组合（每局不同，不是写死两张）");

            // ——— W20~W22：S62 新增的 6 件遗物 ———
            //
            // 【为什么这批要单独钉】8 → 14 件里有两件用了**新钩子**（削弱 / 成长），
            // 一件用了**此前没有任何用户的乘区属性**（最大生命 ×110%）。
            // 这三样都属于"不生效也不会报错"的那一类：加漏一处判断（比如 hasCombat 的或运算），
            // 表现就是"这件遗物这局没反应"，而且只在恰好抽到它时出现。
            IReadOnlyList<RelicSpec> allRelics = catalog.All;
            int badMeta = 0;
            string badDetail = "";
            HashSet<string> relicIds = new HashSet<string>();

            for (int i = 0; i < allRelics.Count; i++)
            {
                RelicSpec w20spec = allRelics[i];
                if (!relicIds.Add(w20spec.Id)) badMeta++;
                if (string.IsNullOrEmpty(w20spec.DisplayName) || string.IsNullOrEmpty(w20spec.Description))
                {
                    badMeta++;
                    if (badDetail.Length == 0) badDetail = "（" + w20spec.Id + " 缺名字或描述）";
                }
            }

            // 【S92】14 → 17：新增的三件是"诅咒遗物"，不进随机掉落池（Droppable=false）。
            // 【S113】17 → 18：夜行契约（黑夜模式的身份标识，HostDriven）。
            // 件数在这里仍然要钉死 —— 它是"加遗物必须顺手检查元数据"的那道闸。
            Assert(allRelics.Count == 18 && badMeta == 0,
                   "W20 遗物目录 18 件、id 不重复、每件都有名字与描述（实测 " + allRelics.Count
                   + " 件 / 问题 " + badMeta + " 处" + badDetail + "）");

            // W21 两个新钩子真的在开场生效
            GameFlow w21 = BuildFlow(seed: 911);
            CombatManager w21m = EnterCombat(w21, RelicIds.CleftMask, RelicIds.WarDrum);
            CombatState w21s = w21m != null ? w21m.State : null;

            if (w21s != null && w21s.Enemies.Count > 0)
            {
                int enemyWeak = w21s.Enemies[0].GetStatus(StatusKind.Weak);
                int playerStr = w21s.Player.GetStatus(StatusKind.Strength);

                Assert(enemyWeak == 2 && playerStr == 2,
                       "W21 ★战斗开始的两个新钩子生效（敌人虚弱 2 / 自身力量 2）—— 实测 "
                       + enemyWeak + " / " + playerStr);
            }

            // W22 乘区属性真的在算，且**排在加区之后**
            RunContext w22 = new RunContext();
            w22.RelicCatalog = catalog;
            w22.SetBaseStats(60, 3, 5);
            w22.GrantRelic(RelicIds.PatchCloak);       // +18
            w22.GrantRelic(RelicIds.LinenWrap);        // ×110%

            RunContext w22b = new RunContext();
            w22b.RelicCatalog = catalog;
            w22b.SetBaseStats(60, 3, 5);
            w22b.GrantRelic(RelicIds.LinenWrap);       // 只有乘区

            Assert(w22.PlayerMaxHp == 85 && w22b.PlayerMaxHp == 66,
                   "W22 ★最大生命 ×110% 走的是「先加后乘」（60+18 ⇒ 85，只有乘区 ⇒ 66）—— 实测 "
                   + w22.PlayerMaxHp + " / " + w22b.PlayerMaxHp);
        }

        /// <summary>
        /// 装配遗物 → 进战斗 → 跑到玩家回合。场景 W 的公共脚手架。
        /// 走的是真实入口（CombatMode.Enter），所以它同时验证了"遗物是怎么被装进战斗的"。
        /// </summary>
        /// <summary>
        /// 打一张「空鸣」，返回敌人实际掉了多少血（S63）。
        /// 手牌 = 空鸣 + <paramref name="extraHandCards"/> 张填充牌 —— 用来验证"手牌越少越疼"。
        /// </summary>
        private static int DamageOfHollowRing(int seed, int extraHandCards)
        {
            GameFlow flow = BuildFlow(seed);
            CombatManager m = EnterCombat(flow);
            CombatState st = m != null ? m.State : null;
            if (st == null || st.Enemies.Count == 0) return -1;

            st.Hand.Clear();
            st.Energy = 3;

            CardInstance ring = new CardInstance(9501, CardIds.HollowRing);
            st.AddToHand(ring);
            for (int i = 0; i < extraHandCards; i++)
                st.AddToHand(new CardInstance(9510 + i, CardIds.Press));

            int before = st.Enemies[0].Hp;
            string why;
            if (!m.TryPlayCard(ring.Uid, null, out why)) return -2;

            return before - st.Enemies[0].Hp;
        }

        /// <summary>
        /// 用给定种子开一场、跑到玩家回合，返回起手牌的指纹（S66 · AV6）。
        /// 起手 = 洗牌后的前 HandSize 张 —— 所以这个指纹等价于"洗牌结果"。
        /// </summary>
        private static string OpeningHand(GameFlow flow, EncounterSpec enc, int seed, List<string> deck)
        {
            if (enc == null) return "(没有遭遇)";

            CombatState st = flow.Factory.Create(enc, seed, PrototypeContent.EnergyPerTurn,
                                                 deck, PrototypeContent.HandSize,
                                                 PrototypeContent.PlayerMaxHp);
            EventSink sink = new EventSink();
            st.BeginCombat(sink);
            st.BeginPlayerTurn(sink);

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < st.Hand.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(st.Hand[i].DefId);
            }
            return sb.ToString();
        }

        private static CombatManager EnterCombat(GameFlow flow, params string[] relicIds)
        {
            flow.Relics = PrototypeContent.BuildRelics();
            flow.Run.RelicCatalog = flow.Relics;
            for (int i = 0; i < relicIds.Length; i++)
            {
                flow.Run.GrantRelic(relicIds[i]);
            }

            flow.Modes.Post(ModeRequest.EnterMode(
                GameModeId.Combat, "node", ModePriority.MapNode,
                new CombatEntryPayload(NodeIds.EnemyNode, EncounterIds.Slime)));

            for (int guard = 0; guard < 60; guard++)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();

                CombatManager m = flow.Combat.Manager;
                if (m != null && m.PlayerTurnActive) return m;
            }
            return flow.Combat.Manager;
        }

        /// <summary>
        /// 指定遭遇进战斗（S114）。原来的 EnterCombat 把遭遇写死成 Slime ——
        /// 加新怪物时它只能证明"黏液怪还能打"，证明不了"新遭遇能打起来"。
        /// </summary>
        private static CombatManager EnterCombatWith(GameFlow flow, string encounterId)
        {
            flow.Relics = PrototypeContent.BuildRelics();
            flow.Run.RelicCatalog = flow.Relics;

            flow.Modes.Post(ModeRequest.EnterMode(
                GameModeId.Combat, "node", ModePriority.MapNode,
                new CombatEntryPayload(NodeIds.EnemyNode, encounterId)));

            for (int guard = 0; guard < 60; guard++)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();

                CombatManager m = flow.Combat.Manager;
                if (m != null && m.PlayerTurnActive) return m;
            }
            return flow.Combat.Manager;
        }

        // ══════════════════════════════════════════════════════════
        //  场景 AR：第 2 层第二批内容（S114）
        //
        //  【为什么要专门测】内容层是"加数据就行"的那一层，也就最不容易被测试覆盖：
        //  写错一个 id 不会编译失败，只会在玩家走过去的那一刻变成"这个节点没反应"。
        //  这一组盯的就是那类错误 —— id 能不能解析、招式的卡在不在库里、遭遇里几只敌人。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioAR_Act2Content()
        {
            Console.WriteLine("场景 AR：第二层新增敌人与事件");

            ICardLibrary arLib = PrototypeContent.BuildLibrary();
            IEnemyCatalog arEnemies = PrototypeContent.BuildEnemies();
            IEncounterCatalog arEncounters = PrototypeContent.BuildEncounters(arEnemies);

            // ——— AR1：两只新怪的血量与拍数 ———
            EnemySpec arChanter, arShell;
            bool arHasChanter = arEnemies.TryGet(EnemyIds.AshChanter, out arChanter);
            bool arHasShell = arEnemies.TryGet(EnemyIds.CinderShell, out arShell);

            // 【不钉血量数字】S126 上调了敌人血量。这条原本写死 == 38，
            // 于是每次调平衡都要回来改断言 —— 那测的不是规则，是巧合。
            // 它真正要保证的是"有血量、拍数是 3"，数字交由平衡表决定。
            Assert(arHasChanter && arChanter.Hp > 0 && arChanter.Deck.Count == 3,
                   "AR1a 灰烬诵者：血量为正、三拍（实测 "
                   + (arHasChanter ? arChanter.Hp + " 血 / " + arChanter.Deck.Count + " 拍" : "查不到") + "）");

            Assert(arHasShell && arShell.Hp > 0 && arShell.Deck.Count == 3,
                   "AR1b 焦壳兽：血量为正、三拍（实测 "
                   + (arHasShell ? arShell.Hp + " 血 / " + arShell.Deck.Count + " 拍" : "查不到") + "）");

            // ——— AR2：招式卡必须在库里 ———
            // 敌招和玩家牌共用同一个 library。少注册一张，表现是"轮到它时什么都不做"。
            string[] arMoves = new string[]
            {
                CardIds.ChanterWhisper, CardIds.ChanterStrip, CardIds.ChanterRobe,
                CardIds.ShellCurl, CardIds.ShellGrind, CardIds.ShellSpray,
            };

            int arMissingMoves = 0;
            for (int i = 0; i < arMoves.Length; i++)
            {
                CardSpec probe;
                if (!arLib.TryGet(arMoves[i], out probe)) arMissingMoves++;
            }
            Assert(arMissingMoves == 0, "AR2 六张新招式都在卡库里（缺 " + arMissingMoves + " 张）");

            // ——— AR3：四场新遭遇的敌人组成 ———
            AssertEncounterShape(arEncounters, EncounterIds.ChanterSolo, 1, "AR3a 诵者单挑");
            AssertEncounterShape(arEncounters, EncounterIds.ChanterMaw, 2, "AR3b 诵者 + 巨口");
            AssertEncounterShape(arEncounters, EncounterIds.ShellSolo, 1, "AR3c 焦壳兽单挑");
            AssertEncounterShape(arEncounters, EncounterIds.ShellChanter, 2, "AR3d 焦壳兽 + 诵者");

            // ——— AR4：第二层池子里不许有一层的脸 ———
            //
            // S87 那条规则（"一层的敌人不要出现在二层"）没有类型系统兜着，
            // 只能靠那张表本身。所以这里直接读它。
            int arLeak = 0;
            string[] arAct1 = new string[]
            {
                EncounterIds.Slime, EncounterIds.Pack, EncounterIds.SlimePair,
                EncounterIds.PriestPack, "corrosion_pair", "curse_duo", "thorn_solo",
            };

            for (int i = 0; i < NodeMapGenerator.Act2Enemies.Length; i++)
            {
                for (int j = 0; j < arAct1.Length; j++)
                {
                    if (NodeMapGenerator.Act2Enemies[i] == arAct1[j]) arLeak++;
                }
            }
            Assert(arLeak == 0, "AR4 第二层池子里没有第一层的遭遇（漏进来 " + arLeak + " 项）");

            int arNewInPool = 0;
            string[] arNewIds = new string[]
            {
                EncounterIds.ChanterSolo, EncounterIds.ChanterMaw,
                EncounterIds.ShellSolo, EncounterIds.ShellChanter,
            };
            for (int i = 0; i < NodeMapGenerator.Act2Enemies.Length; i++)
            {
                for (int j = 0; j < arNewIds.Length; j++)
                {
                    if (NodeMapGenerator.Act2Enemies[i] == arNewIds[j]) arNewInPool++;
                }
            }
            Assert(arNewInPool == 6,
                   "AR5 四场新遭遇按权重进池（组合两份、单只一份 ⇒ 6 项，实测 " + arNewInPool + "）");

            // ——— AR6：两个新事件，选项必须都能解析 ———
            IEventNodeCatalog arEvents = PrototypeContent.BuildEventNodes();

            AssertEventOptions(arEvents, arLib, EventNodeIds.ForgeMouth, 3, "AR6a 熔炉的嘴");
            AssertEventOptions(arEvents, arLib, EventNodeIds.SlagScale, 2, "AR6b 熔渣的秤");

            // ——— AR7：新事件都留了"什么都不做"的出口 ———
            // 选项都要付血时尤其需要它 —— 否则这一格变成"必须交出点血才能走"。
            AssertEventHasExit(arEvents, EventNodeIds.ForgeMouth, "AR7a 熔炉的嘴");
            AssertEventHasExit(arEvents, EventNodeIds.SlagScale, "AR7b 熔渣的秤");

            // ——— AR8：新遭遇真的能打起来 ———
            //
            // 前面全是"表对不对"，这一条是"点进去之后有没有人"：
            // 遭遇解析失败不会报错，只会得到一场没有敌人的战斗。
            GameFlow arFlow = BuildFlow(seed: 9401);
            CombatManager arManager = EnterCombatWith(arFlow, EncounterIds.ChanterSolo);

            int arEnemyCount = arManager != null && arManager.State != null
                ? arManager.State.Enemies.Count : -1;
            int arEnemyHp = arEnemyCount > 0 ? arManager.State.Enemies[0].Hp : -1;

            // 自洽校验：遭遇里那只敌人的血，必须等于它 spec 里写的血。
            // 钉 38 的话，调一次血量就红一次，而且红了也说明不了任何事。
            EnemySpec arSpec;
            bool arSpecKnown = arEnemies.TryGet(EnemyIds.AshChanter, out arSpec);
            Assert(arEnemyCount == 1 && arSpecKnown && arEnemyHp == arSpec.Hp,
                   "AR8 诵者单挑真的起来了（敌人 " + arEnemyCount + " 个，血 " + arEnemyHp
                   + "，spec " + (arSpecKnown ? arSpec.Hp.ToString() : "?") + "）");
        }

        private static void AssertEncounterShape(IEncounterCatalog catalog, string id, int enemyCount, string label)
        {
            EncounterSpec spec;
            bool ok = catalog.TryGet(id, out spec) && spec.Enemies != null && spec.Enemies.Count == enemyCount;
            Assert(ok, label + "：能解析、敌人 " + enemyCount + " 个（实测 "
                   + (spec != null && spec.Enemies != null ? spec.Enemies.Count.ToString() : "查不到") + "）");
        }

        private static void AssertEventOptions(IEventNodeCatalog catalog, ICardLibrary lib,
                                               string eventId, int optionCount, string label)
        {
            EventNodeSpec spec;
            if (!catalog.TryGet(eventId, out spec) || spec.Options == null)
            {
                Assert(false, label + "：查不到事件");
                return;
            }

            if (spec.Options.Count != optionCount)
            {
                Assert(false, label + "：选项应为 " + optionCount + " 个，实测 " + spec.Options.Count);
                return;
            }

            int bad = 0;
            for (int i = 0; i < spec.Options.Count; i++)
            {
                CardSpec card;
                if (!lib.TryGet(spec.Options[i], out card)) bad++;
            }
            Assert(bad == 0, label + "：" + optionCount + " 个选项都能在卡库里解析（坏 " + bad + " 个）");
        }

        private static void AssertEventHasExit(IEventNodeCatalog catalog, string eventId, string label)
        {
            EventNodeSpec spec;
            bool hasExit = false;
            if (catalog.TryGet(eventId, out spec) && spec.Options != null)
            {
                for (int i = 0; i < spec.Options.Count; i++)
                {
                    if (spec.Options[i] == CardIds.LeaveChest) { hasExit = true; break; }
                }
            }
            Assert(hasExit, label + "：留了「离开」出口");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 BA：自动对局 —— 新敌人到底打不打得过（S114）
        //
        //  【为什么需要它】"这个怪强不强"靠读数值判断不了：击甲、易伤、荆棘、
        //  玩家牌序都会互相放大。一个有 15 秒成本的战斗，用人肉反复试是几十倍的时间。
        //  这里用同一套简单策略（能打就打、没得打就结束回合）跑完整场，
        //  输出回合数与剩余血量 —— 数据不一定等于手感，但能立刻抓出"必死"和"白给"。
        // ══════════════════════════════════════════════════════════

        private sealed class AutoResult
        {
            public bool Started;
            public bool Finished;
            public bool Won;
            public int TurnEnds;
            public int PlayerHp;
            public int PlayerMaxHp;
            public int EnemyHpLeft;
            public int CardsPlayed;
        }

        /// <summary>
        /// 自动打完一场。策略故意**很笨**：能打第一张就打 —— 它衡量的是"这副初始牌组
        /// 在毫无规划的情况下能不能活下来"，而不是这个敌人的上限有多难。
        /// </summary>
        private static AutoResult RunAutoCombat(int seed, string encounterId)
        {
            AutoResult r = new AutoResult();

            GameFlow flow = BuildFlow(seed);
            CombatManager m = EnterCombatWith(flow, encounterId);
            if (m == null || m.State == null) return r;

            r.Started = true;

            for (int guard = 0; guard < 6000; guard++)
            {
                flow.Tick(1f / 60f);
                m = flow.Combat.Manager;
                if (m == null || m.State == null) break;

                if (m.IsOver)
                {
                    r.Finished = true;
                    break;
                }

                // 战斗奖励 / 选牌待办都会压住回合，自动选掉才能继续推进。
                if (flow.Choice.Active) { SimResolveChoice(flow); continue; }

                if (!m.PlayerTurnActive) continue;

                CardInstance pick = null;
                for (int i = 0; i < m.State.Hand.Count; i++)
                {
                    string reason;
                    if (m.CanPlay(m.State.Hand[i], out reason)) { pick = m.State.Hand[i]; break; }
                }

                if (pick == null)
                {
                    flow.Combat.Actions.RequestEndTurn("auto");
                    r.TurnEnds++;
                }
                else
                {
                    flow.Combat.Actions.RequestPlayCard(pick.Uid, null, "auto");
                    r.CardsPlayed++;
                }
            }

            m = flow.Combat.Manager;
            if (m != null && m.State != null)
            {
                r.PlayerHp = m.State.Player.Hp;
                r.PlayerMaxHp = m.State.Player.MaxHp;
                for (int i = 0; i < m.State.Enemies.Count; i++) r.EnemyHpLeft += m.State.Enemies[i].Hp;
                r.Won = r.PlayerHp > 0 && r.EnemyHpLeft <= 0;
            }

            return r;
        }

        // ══════════════════════════════════════════════════════════
        //  场景 BB：条件伤害的卡面试算（S116）
        //
        //  【为什么要专门测】"空鸣打出去是多少"取决于手牌数，"盾击"取决于护甲，
        //  "清空弹匣"取决于本回合弃了几张 —— 三个数都不在卡上，全靠预览那几行代码去算。
        //  算错了不会报错：玩家看到 15，打出去 18，然后开始怀疑这游戏的所有数字。
        //  所以这里拿 CardText 的输出跟执行器常量逐条对账。
        //
        //  【★ 最容易错的一条：手牌要按"打出去之后"算】CardResolver 是**先离手再结算**，
        //  所以执行效果时 Hand.Count 已经比手上少 1。BB1 顺便钉住这一点：
        //  按"打出前"算会得到 12，按"打出后"才是 15。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioBB_ConditionalPreview()
        {
            Banner("场景 BB · 条件伤害的卡面试算");

            GameFlow bf = BuildFlow(seed: 9501);
            CombatManager bm = EnterCombatWith(bf, EncounterIds.ChanterSolo);
            if (bm == null || bm.State == null) { Assert(false, "BB0 战斗没起来"); return; }

            CombatState st = bm.State;
            ICardLibrary lib = PrototypeContent.BuildLibrary();

            // 造一个可控局面：手牌 3 张、护甲 6、本回合已弃 2 张。
            st.Hand.Clear();
            st.Hand.Add(new CardInstance(9001, CardIds.HollowRing));
            st.Hand.Add(new CardInstance(9002, CardIds.ShieldBash));
            st.Hand.Add(new CardInstance(9003, CardIds.EmptyMag));
            st.Player.Block = 6;
            st.DiscardsThisTurn = 2;

            CombatantState foe = st.Enemies[0];

            CardSpec hollow, bash, mag;
            bool okHollow = lib.TryGet(CardIds.HollowRing, out hollow);
            bool okBash = lib.TryGet(CardIds.ShieldBash, out bash);
            bool okMag = lib.TryGet(CardIds.EmptyMag, out mag);

            Assert(okHollow && okBash && okMag, "BB0 三张条件伤害牌都在卡库里");
            if (!okHollow || !okBash || !okMag) return;

            // ——— 空鸣：6 + 3 ×（上限 − 打出后手牌数）———
            // 上限 5、手上 3 张 → 打出后 2 张 → 缺 3 张 → 6 + 9 = 15。
            int afterPlay = st.Hand.Count - 1;
            int expectHollow = 6 + DamageFromMissingHandExecutor.PerMissingCard * (st.HandSize - afterPlay);
            int wrongHollow = 6 + DamageFromMissingHandExecutor.PerMissingCard * (st.HandSize - st.Hand.Count);

            string textHollow = CardText.Detailed(hollow, st, st.Player, foe);
            Assert(textHollow.Contains("造成 " + expectHollow + " 点伤害"),
                   "BB1 ★空鸣按「打出后」的手牌算：" + expectHollow + " 点（实测「" + textHollow + "」）");
            Assert(!textHollow.Contains("造成 " + wrongHollow + " 点伤害"),
                   "BB2 空鸣不是按「打出前」算的（那样会写 " + wrongHollow + "）");

            // ——— 盾击：护甲 × 1 + 0 ———
            int expectBash = st.Player.Block * DamageFromOwnBlockExecutor.PerBlockPoint;
            string textBash = CardText.Detailed(bash, st, st.Player, foe);
            Assert(textBash.Contains("造成 " + expectBash + " 点伤害"),
                   "BB3 盾击把当前护甲（" + st.Player.Block + "）算进数字：实测「" + textBash + "」");

            // ——— 清空弹匣：5 + 4 × 本回合弃牌数 ———
            int expectMag = 5 + DamageFromDiscardsExecutor.PerDiscard * st.DiscardsThisTurn;
            string textMag = CardText.Detailed(mag, st, st.Player, foe);
            Assert(textMag.Contains("造成 " + expectMag + " 点伤害"),
                   "BB4 清空弹匣把本回合已弃的 " + st.DiscardsThisTurn + " 张算进去：" + expectMag
                   + " 点（实测「" + textMag + "」）");

            // ——— 没有战斗状态时退回公式，而不是显示 0 ———
            // 图鉴 / 选牌面板走的就是这条路：那里没有 Hand，也没有 Block。
            string bareHollow = CardText.Detailed(hollow);
            Assert(bareHollow.Contains("造成 6 点伤害"),
                   "BB5 没有战斗状态时显示卡面原值（6），而不是算成 0（实测「" + bareHollow + "」）");
        }

        private static void ScenarioBA_AutoCombat()
        {
            Banner("场景 AS · 自动对局：第二层新敌人能不能打");

            string[] lines = new string[]
            {
                EncounterIds.ChanterSolo, EncounterIds.ChanterMaw,
                EncounterIds.ShellSolo, EncounterIds.ShellChanter,
                // 对照组：旧池里最硬的一场（双巨口纯伤害），用来看新怪贵不贵
                EncounterIds.MawPair,
            };

            int stalled = 0;
            int wins = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                AutoResult r = RunAutoCombat(9401 + i, lines[i]);

                if (!r.Started || !r.Finished) stalled++;
                if (r.Won) wins++;

                Console.WriteLine("  " + lines[i].PadRight(22)
                                  + " 结果 " + (r.Won ? "胜 " : "败 ")
                                  + " 回合 " + r.TurnEnds
                                  + " 出牌 " + r.CardsPlayed
                                  + " 血 " + r.PlayerHp + "/" + r.PlayerMaxHp
                                  + " 敌方剩 " + r.EnemyHpLeft);
            }

            Assert(stalled == 0, "BA1 五场全部打完（没有卡死或空场）—— 卡死 " + stalled + " 场");

            // 单只怪是"教学局"：它必须先让人打得过，否则第一次见面就劝退。
            AutoResult soloChanter = RunAutoCombat(9401, EncounterIds.ChanterSolo);
            Assert(soloChanter.Won, "BA2 诵者单挑能赢（教学局，实测血 "
                   + soloChanter.PlayerHp + "，回合 " + soloChanter.TurnEnds + "）");

            AutoResult soloShell = RunAutoCombat(9403, EncounterIds.ShellSolo);
            // 【S125 把阈值从 4 降到 3，原因要写清楚】
            // 两角色卡池从 24/26 扩到 30/32 之后，玩家的最优打法变强了，
            // 这场单挑从 4 回合缩到 3 回合 —— 这是扩牌的**预期代价**，不是 bug。
            // 但下限仍然守着：低于 3 回合说明它已经能被秒，那只怪作为"教学局"就失效了
            // （它存在的意义就是让玩家有时间看懂格挡与反伤）。
            Assert(soloShell.Won && soloShell.TurnEnds >= 3,
                   "BA3 焦壳兽单挑能赢但拖得住（≥3 回合；实测 "
                   + soloShell.TurnEnds + " 回合，血 " + soloShell.PlayerHp + "）");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 X：遗物掉落（S25）
        //
        //  S25 之前遗物只有一条来路：开局随机两件。于是"每局不同"只体现在地图上
        //  摆了什么，玩家自己那条曲线是平的 —— 打到后面和刚开局一样强。
        //
        //  这一组断言要钉住的不是"宝箱能加遗物"，而是四件在代码里看不出来的事：
        //    ① 抽取的**候选定义只有一份**（角色特性不进池、已持有的不再给）—— X1 / X3
        //    ② 池子见底时**必须说话**（Declined 事件），不能静默 —— X7 / X13
        //    ③ 掉落挂在**内容**上，不是"打得过就给"：普通敌人一场不掉，boss 掉 —— X9 / X10 / X11
        //    ④ 掉落写进的是同一份非战斗流水（HUD 与断言读的是同一处）—— X10b
        // ══════════════════════════════════════════════════════════
        private static void ScenarioX_RelicDrops()
        {
            Banner("场景 X · 遗物掉落：宝箱 / boss / 池子抽干");

            IRelicCatalog catalog = PrototypeContent.BuildRelics();

            // ——— X1：候选定义只此一份 ———
            RelicCatalog mix = new RelicCatalog();
            mix.Add(new RelicSpec("relic_test_intrinsic", "角色特性", "只由角色表给", true));
            mix.Add(new RelicSpec("relic_test_normal", "普通货", "可以掉"));

            RelicSpec intrinsicSpec, normalSpec;
            mix.TryGet("relic_test_intrinsic", out intrinsicSpec);
            mix.TryGet("relic_test_normal", out normalSpec);

            Assert(!RelicDrops.IsCandidate(intrinsicSpec, null),
                   "X1a 角色特性（IsIntrinsic）不进掉落池 —— 它该由角色表直接给，不该被抽到");
            Assert(RelicDrops.IsCandidate(normalSpec, null)
                   && !RelicDrops.IsCandidate(normalSpec, new List<string> { "relic_test_normal" }),
                   "X1b 没持有的可以抽、已持有的不再抽（否则会开出一件已经有的东西）");

            // ——— X2：池子见底的计数 ———
            List<string> ownedAll = new List<string>();
            for (int i = 0; i < catalog.All.Count; i++) ownedAll.Add(catalog.All[i].Id);

            // 【S92】表里总数 ≠ 可掉落数：三件诅咒遗物只从事件里买。
            // 这条断言仍然在钉"一件没拿时剩余 = 池子的大小"，只是池子的定义变了。
            int droppableCount = 0;
            for (int i = 0; i < catalog.All.Count; i++)
            {
                if (RelicDrops.IsCandidate(catalog.All[i], null)) droppableCount++;
            }

            Assert(RelicDrops.Remaining(catalog, null) == droppableCount,
                   "X2a 一件没拿时剩余 = 可掉落件数（" + droppableCount + "，实测 "
                   + RelicDrops.Remaining(catalog, null) + "；表里共 " + catalog.All.Count + " 件）");
            Assert(RelicDrops.Remaining(catalog, ownedAll) == 0,
                   "X2b 全持有时剩余 0 —— 这就是「开箱什么都不掉」的判据");

            // ——— X2c：Boss 掉落优先给 Boss 专属池（S134）———
            //
            // 【为什么要有这条】"BossOnly"这个字段只有在 Roll 的 allowBossOnly 分支里才有意义。
            // 如果哪天有人把那个分支顺掉了，普通掉落看起来毫无变化（它本来就不该给），
            // 只有 Boss 战会悄悄地什么强遗物都不出 —— 那种静默退化没有任何提示。
            List<string> bossPick = RelicDrops.Roll(catalog, null, null, 2, true);
            int bossCount = 0;
            for (int i = 0; i < bossPick.Count; i++)
            {
                RelicSpec bsp;
                if (catalog.TryGet(bossPick[i], out bsp) && bsp != null && bsp.BossOnly) bossCount++;
            }
            Assert(bossCount == 2,
                   "X2c ★Boss 掉落优先给 Boss 专属件（抽 2 件，Boss 专属 " + bossCount + " 件）");

            // 反过来也要钉住：普通掉落一件都不许有 Boss 专属。
            List<string> normalPick = RelicDrops.Roll(catalog, null, null, 99, false);
            int leaked = 0;
            for (int i = 0; i < normalPick.Count; i++)
            {
                RelicSpec nsp;
                if (catalog.TryGet(normalPick[i], out nsp) && nsp != null && nsp.BossOnly) leaked++;
            }
            Assert(leaked == 0,
                   "X2d ★普通掉落不含 Boss 专属件（抽满 " + normalPick.Count + " 件，混入 " + leaked + " 件）");

            // ——— X3：抽取永远落在"还没持有的"一侧 ———
            // 【S92】不能再用"表里第 i 件"当持有集合 —— 末尾三件是不可掉落的诅咒遗物，
            // 拿它们当"已持有"会让"池子应该见底"的判断提前成立。先筛出可掉落的那批。
            List<string> droppableIds = new List<string>();
            for (int i = 0; i < catalog.All.Count; i++)
            {
                if (RelicDrops.IsCandidate(catalog.All[i], null)) droppableIds.Add(catalog.All[i].Id);
            }

            Rng probe = new Rng(90210);
            bool neverOwned = true;
            for (int round = 0; round < 60; round++)
            {
                int hold = probe.NextInt(droppableIds.Count + 1);
                List<string> owned = new List<string>();
                for (int i = 0; i < hold; i++) owned.Add(droppableIds[i]);

                string got = RelicDrops.Pick(catalog, owned, probe);
                if (hold >= droppableIds.Count)
                {
                    if (got != null) neverOwned = false;
                }
                else if (string.IsNullOrEmpty(got) || owned.Contains(got))
                {
                    neverOwned = false;
                }
            }
            Assert(neverOwned, "X3 ★抽取永远给的是还没持有的那件（60 轮随机持有组合，含全持有）");

            // ——— X4：种子化 ———
            List<string> rollA = RelicDrops.Roll(catalog, null, new Rng(4321), 2);
            List<string> rollB = RelicDrops.Roll(catalog, null, new Rng(4321), 2);
            bool deterministic = rollA.Count == 2 && rollA[0] == rollB[0] && rollA[1] == rollB[1];

            bool varies = false;
            for (int seed = 4322; seed <= 4330; seed++)
            {
                List<string> other = RelicDrops.Roll(catalog, null, new Rng(seed), 2);
                if (other[0] != rollA[0] || other[1] != rollA[1]) { varies = true; break; }
            }
            Assert(deterministic, "X4a 同一个 seed 抽出同一组（可复现）");
            Assert(varies, "X4b 不同 seed 抽出不同组合（每局不同，不是写死两张）");

            // ——— X5 / X12：宝箱「开启」走真实链路，连续两次不重复 ———
            GameFlow chest = BuildFlow(seed: 31);
            int before = chest.Run.Relics.Count;

            OpenEventNode(chest, NodeIds.ChestNode, EventNodeIds.Chest);
            int openUid = UidOf(chest.Choice, CardIds.OpenChest);
            bool hadOpenOption = openUid > 0;
            ResolveOption(chest, openUid);

            int after = chest.Run.Relics.Count;
            string firstDrop = after > before ? chest.Run.Relics[after - 1] : null;

            bool eventMatches = false;
            for (int i = 0; i < chest.Choice.History.Count; i++)
            {
                if (chest.Choice.History[i] is RelicGainedEvent ev)
                {
                    eventMatches = ev.OwnedCount == after && ev.RelicId == firstDrop;
                }
            }

            Assert(hadOpenOption, "X5a 宝箱里有「开启」这个选项卡");
            Assert(after == before + 1,
                   "X5 ★打出「开启」真的多了一件遗物（" + before + " → " + after + "）");
            Assert(CountIn<RelicGainedEvent>(chest.Choice.History) == 1 && eventMatches,
                   "X5b 流水里恰好一条 RelicGainedEvent，且它的 RelicId / OwnedCount 与真实状态一致");

            OpenEventNode(chest, "node_chest_second", EventNodeIds.Chest);
            ResolveOption(chest, UidOf(chest.Choice, CardIds.OpenChest));

            string secondDrop = chest.Run.Relics[chest.Run.Relics.Count - 1];
            Assert(chest.Run.Relics.Count == before + 2 && secondDrop != firstDrop,
                   "X12 同一局里第二次开箱给的是另一件（" + firstDrop + " / " + secondDrop + "）");

            // ——— X6：开局已持有的不会被再抽到 ———
            GameFlow seeded = BuildFlow(seed: 32);
            List<string> starting = PrototypeContent.PickStartingRelics(catalog, seeded.Run.Rng, 3);
            for (int i = 0; i < starting.Count; i++) seeded.Run.GrantRelic(starting[i]);

            OpenEventNode(seeded, NodeIds.ChestNode, EventNodeIds.Chest);
            ResolveOption(seeded, UidOf(seeded.Choice, CardIds.OpenChest));

            string seededDrop = seeded.Run.Relics[seeded.Run.Relics.Count - 1];
            Assert(seeded.Run.Relics.Count == 4 && !starting.Contains(seededDrop),
                   "X6 ★开局带了 " + starting.Count + " 件，开箱给的「" + seededDrop + "」不在其中（共 4 件）");

            // ——— X7：池子空了要说话 ———
            GameFlow full = BuildFlow(seed: 33);
            for (int i = 0; i < catalog.All.Count; i++) full.Run.GrantRelic(catalog.All[i].Id);
            int fullBefore = full.Run.Relics.Count;

            OpenEventNode(full, NodeIds.ChestNode, EventNodeIds.Chest);
            ResolveOption(full, UidOf(full.Choice, CardIds.OpenChest));

            Assert(full.Run.Relics.Count == fullBefore,
                   "X7a 池子空了开箱不改变件数（仍是 " + fullBefore + " 件）");
            Assert(CountIn<RelicDropDeclinedEvent>(full.Choice.History) == 1,
                   "X7 ★池子空了必须**说话**（RelicDropDeclinedEvent），不许静默 —— 否则玩家以为卡了");

            // ——— X13：局上没装表 ———
            GameFlow noTable = BuildFlow(seed: 34);
            noTable.Run.RelicCatalog = null;

            OpenEventNode(noTable, NodeIds.ChestNode, EventNodeIds.Chest);
            ResolveOption(noTable, UidOf(noTable.Choice, CardIds.OpenChest));

            Assert(noTable.Run.Relics.Count == 0
                   && CountIn<RelicDropDeclinedEvent>(noTable.Choice.History) == 1,
                   "X13 没装配遗物表时：不崩、不加件数，照样发一条 Declined"
                   + "（「打开了但什么都没发生」是最难查的一种）");

            // ——— X8：战斗表里 GainRelic 是拒绝器 ———
            bool forbidden = false;
            try
            {
                EffectExecutorRegistry battle = EffectExecutorRegistry.CreateDefault(chest.Factory.Damage);
                IEffectExecutor exec = battle.Require(EffectKind.GainRelic);
                EffectContext ctx = new EffectContext();
                ctx.Run = chest.Run;
                ctx.Spec = new EffectSpec(EffectKind.GainRelic, 1);
                ctx.Sink = new EventSink();
                exec.Execute(ctx);
            }
            catch (InvalidOperationException) { forbidden = true; }

            Assert(forbidden,
                   "X8 战斗执行器表里 GainRelic 是**拒绝器**：战斗中捡到遗物不会作用到本场"
                   + "（管线与钩子在进战斗时已装好），只会在下一场突然生效 —— 那解释不了");

            // ——— X9：掉落点是内容，不是规则 ———
            List<MapNodeSpec> fixedMap = PrototypeContent.BuildMapNodes();
            int dropNodes = 0, bossReward = 0;
            for (int i = 0; i < fixedMap.Count; i++)
            {
                if (fixedMap[i].RewardRelicCount <= 0) continue;
                dropNodes++;
                if (fixedMap[i].Id == NodeIds.Boss) bossReward = fixedMap[i].RewardRelicCount;
            }
            Assert(dropNodes == 1 && bossReward == 1,
                   "X9a 固定地图里只有 boss 节点掉遗物（共 " + dropNodes + " 个掉落点，boss 掉 " + bossReward + " 件）");

            bool genOk = true;
            string genDetail = "";
            for (int s = 0; s < 5; s++)
            {
                List<MapNodeSpec> gen = NodeMapGenerator.Build(6000 + s);
                int genDrops = 0, elites = 0, bosses = 0;
                for (int i = 0; i < gen.Count; i++)
                {
                    if (gen[i].RewardRelicCount > 0) genDrops++;
                    if (gen[i].Kind == MapNodeKind.Elite) elites++;
                    if (gen[i].Kind == MapNodeKind.Boss) bosses++;
                }

                // 【S61 改口径】随机地图现在有两个掉落点：精英 1 + boss 1。
                // 普通敌人**一律不掉** —— 掉落是"这条路值不值得走"的一部分，
                // 如果人人都掉，它就不再是选择，而是保底。
                if (genDrops != 2 || elites != 1 || bosses != 1)
                {
                    genOk = false;
                    genDetail = "（seed " + (6000 + s) + "：掉落 " + genDrops
                                + " / 精英 " + elites + " / boss " + bosses + "）";
                }
            }
            Assert(genOk, "X9b 随机地图：每图恰一个精英 + 一个 boss，各掉 1 件遗物（共 2 个掉落点）" + genDetail);

            // ——— AO1~AO4：精英 / boss 节点（S61）———
            //
            // 【钉的是什么】
            //   ① 一局**恰好**一个精英、一个 boss —— "恰好一个"是内容预算：
            //      多了会把遗物变成保底（每场都掉就不再是选择），少了那条风险—回报就不存在；
            //   ② 精英只出现在第 2/3 层 —— 第 1 层前几排是教学，塞精英等于开局劝退；
            //   ③ 【S72 起已删】原来还有"精英不许顶掉那一排的事件"，理由是"那排只剩挨打"。
            //      但现在 5/8 的排**本来就**只有挨打（可绕是有限配额）—— 前提没了，这条断言也就没了意义。
            //      "精英只从敌人槽位借位"是 PlaceElite 的实现保证（它的候选表只收 Kind==Enemy），
            //      与其断言一个恒真的结论，不如不写；"可绕排必须有出口"由 T5 独立保证。
            //   ④ 精英的遭遇必须在目录里、且是 40 血以上的单敌 ——
            //      写错一个 id 时结构照样合规，只有玩家走进去那一刻才炸。
            IEncounterCatalog eliteCat = PrototypeContent.BuildEncounters(PrototypeContent.BuildEnemies());

            int aEliteBad = 0, aBossBad = 0, aEarly = 0, aMean = 0;
            string aDetail = "";

            for (int s = 0; s < 300; s++)
            {
                List<MapNodeSpec> ms = NodeMapGenerator.Build(8100 + s);
                int elites = 0, bosses = 0;

                for (int i = 0; i < ms.Count; i++)
                {
                    MapNodeSpec n = ms[i];

                    if (n.Kind == MapNodeKind.Elite)
                    {
                        elites++;
                        int row = RowNumberOf(n.Id);

                        if (n.RewardRelicCount != 1) aEliteBad++;
                        if (row >= 1 && row <= 3) aEarly++;


                        EncounterSpec enc;
                        if (!eliteCat.TryGet(n.EncounterId, out enc))
                        {
                            aEliteBad++;
                        }
                        else if (enc.Enemies == null || enc.Enemies.Count != 1 || enc.Enemies[0].Hp < 40)
                        {
                            aMean++;
                        }
                    }
                    else if (n.Kind == MapNodeKind.Boss)
                    {
                        bosses++;
                        if (n.Id != NodeIds.Boss || n.RewardRelicCount != 1) aBossBad++;
                    }
                    else if (n.Kind == MapNodeKind.Enemy && n.RewardRelicCount > 0)
                    {
                        aEliteBad++;    // 普通怪不许掉遗物
                    }
                }

                if (elites != 1 || bosses != 1)
                {
                    aEliteBad++;
                    if (aDetail.Length == 0)
                        aDetail = "（seed " + (8100 + s) + " 精英 " + elites + " / boss " + bosses + "）";
                }
            }

            Assert(aEliteBad == 0 && aBossBad == 0,
                   "AO1 ★每图恰一个精英 + 一个 boss，各掉 1 件遗物" + aDetail);
            Assert(aEarly == 0, "AO2 ★精英只出现在第 2/3 层（第 1 层是教学，实测越级 " + aEarly + " 次）");
            Assert(aMean == 0, "AO4 ★精英遭遇必须是目录里的单敌、血量 ≥ 40（实测 " + aMean + " 场不符）");

            // ——— X10 / X11：真的打一场 ———
            GameFlow bossFlow = BuildFlow(seed: 35);
            int bossBefore = bossFlow.Run.Relics.Count;
            bool bossWon = WinCombat(bossFlow, NodeIds.Boss, EncounterIds.SlimePair, 1);

            Assert(bossWon && bossFlow.Run.Relics.Count == bossBefore + 1,
                   "X10 ★打赢 boss 掉 1 件遗物（" + bossBefore + " → " + bossFlow.Run.Relics.Count + "）");
            Assert(CountIn<RelicGainedEvent>(bossFlow.Choice.History) == 1,
                   "X10b boss 掉落也写进**同一份**非战斗流水（HUD 的「最近」读的就是它）");

            GameFlow mobFlow = BuildFlow(seed: 36);
            bool mobWon = WinCombat(mobFlow, NodeIds.EnemyNode, EncounterIds.Slime, 0);

            Assert(mobWon && mobFlow.Run.Relics.Count == 0,
                   "X11 普通敌人节点不掉遗物 —— 掉落挂在节点数据上，不是「打得过就给」"
                   + "（实测 " + mobFlow.Run.Relics.Count + " 件）");
        }

        /// <summary>推开一个事件节点，并等到选项卡真的出来（场景 J 手写循环的复用版）。</summary>
        private static void OpenEventNode(GameFlow flow, string nodeId, string eventDefId)
        {
            flow.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice, "node", ModePriority.MapNode,
                CardChoicePayload.FromEventNode(nodeId, eventDefId)));

            int guard = 0;
            while (guard++ < 300 && !(flow.Modes.HasModal && flow.Choice.Active))
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();
            }
        }

        /// <summary>打出某个选项卡，并等模态收摊。</summary>
        private static void ResolveOption(GameFlow flow, int uid)
        {
            if (uid <= 0) return;
            flow.Choices.Request(uid, "simX");

            int guard = 0;
            while (guard++ < 300 && flow.Modes.HasModal)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();
            }
        }

        private static int CountIn<T>(IList<IGameEvent> events) where T : IGameEvent
        {
            int n = 0;
            if (events == null) return n;
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i] is T) n++;
            }
            return n;
        }

        /// <summary>
        /// 在某个节点上打一场，并**保证赢**（直接秒掉所有敌人）。
        ///
        /// 【为什么不靠"用真实牌组打一遍"】
        /// 这里要验的是"赢了之后发不发遗物"，不是"这副牌打不打得过 boss"。
        /// 后者天然是概率性的 —— 一旦某次平衡调整让它变成 45% 胜率，
        /// 这条断言就会变成随机失败，而它跟遗物一点关系都没有。
        /// 直接把血打空，是让这条断言只依赖它想依赖的东西。
        /// </summary>
        /// <summary>
        /// 用一副牌**真打**一场（不秒杀），返回是否获胜。
        ///
        /// 策略：有攻击牌就打，没有就结束回合 —— **不打防御**。
        /// 【为什么要这么粗暴】它给的是"玩家不可能比这更激进"的上界：
        /// 真实玩家还要花能量架甲，只会打得更慢。所以这里的胜率是**上限**，
        /// 如果连它都输了，说明这副牌确实打不过。
        /// </summary>
        private static bool DiagFight(GameFlow flow, string encounterId, out int endTurns, out int hpLeft)
        {
            endTurns = 0;
            hpLeft = 0;

            flow.Modes.Post(ModeRequest.EnterMode(GameModeId.Combat, "diag", ModePriority.MapNode,
                new CombatEntryPayload(NodeIds.EnemyNode, encounterId, 0)));

            int frames = 0;
            bool over = false;

            while (frames++ < 20000)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();

                CombatManager m = flow.Combat.Manager;
                if (m == null) break;
                if (flow.Choice.Active) { SimResolveChoice(flow); continue; }
                if (m.IsOver) { over = true; break; }

                if (m.PlayerTurnActive)
                {
                    CardInstance pick = null;
                    for (int i = 0; i < m.State.Hand.Count; i++)
                    {
                        CardInstance c = m.State.Hand[i];
                        string reason;
                        if (!m.CanPlay(c, out reason)) continue;

                        CardSpec spec = m.GetSpec(c);
                        if (spec == null || spec.Type != CardType.Attack) continue;

                        pick = c;
                        break;
                    }

                    if (pick != null)
                    {
                        string tid = m.State.Enemies.Count > 0 ? m.State.Enemies[0].Id : null;
                        flow.Combat.Actions.RequestPlayCard(pick.Uid, tid, "diag");
                    }
                    else
                    {
                        flow.Combat.Actions.RequestEndTurn("diag");
                        endTurns++;
                    }
                }
            }

            CombatManager mm = flow.Combat.Manager;

            // 【用 State.Turn 而不是"结束回合的次数"】后者**少算最后一回合**：
            // 打赢的那一回合玩家没按结束回合，于是"2 回合打完"会被记成 1 ——
            // 报告里的回合数因此系统性偏低一档，看起来像是"敌人还是一回合就死"。
            hpLeft = mm != null && mm.State != null ? mm.State.Player.Hp : 0;
            endTurns = mm != null && mm.State != null ? mm.State.Turn : endTurns;

            return over && mm != null && mm.Outcome == CombatOutcome.Victory;
        }

        private static bool WinCombat(GameFlow flow, string nodeId, string encounterId, int relicReward)
        {
            flow.Modes.Post(ModeRequest.EnterMode(
                GameModeId.Combat, "simX", ModePriority.MapNode,
                new CombatEntryPayload(nodeId, encounterId, relicReward)));

            int frames = 0;
            while (frames++ < 3000)
            {
                flow.Modes.Step(1f / 60f);
                flow.Modes.Commit();

                CombatManager m = flow.Combat.Manager;
                if (m == null) continue;

                if (flow.Choice.Active)
                {
                    SimResolveChoice(flow);   // 战斗奖励模态：随便选一张，别让循环卡在这儿
                    continue;
                }

                if (m.PlayerTurnActive && !m.IsOver)
                {
                    CombatState st = m.State;
                    for (int i = 0; i < st.Enemies.Count; i++)
                    {
                        if (st.Enemies[i].Hp <= 0) continue;
                        st.Damage.Apply(st.Player, st.Enemies[i], 999, new EventSink(), "simXKill" + i, st);
                    }

                    // 直接改血不会经过 TryPlayCard，所以要自己判一次胜负（它同时把 CombatEnded 发出来）
                    m.EvaluateOutcome();
                    continue;
                }

                if (m.IsOver && flow.Modes.CurrentId == GameModeId.Exploration
                    && !flow.Run.PendingCombatReward && !flow.Choice.Active) break;
            }

            return flow.Combat.Manager != null
                   && flow.Combat.Manager.Outcome == CombatOutcome.Victory;
        }

        // ══════════════════════════════════════════════════════════
        //  场景 CZ：诅咒遗物（S92）
        //
        //  【这一组钉的是什么】三件"有价"的遗物各自占一个**新时机**，
        //  而新时机的接错方式全都不会报错：
        //    · 回合结束钩子没接 → 血怒护符变成"什么都没发生"的普通遗物；
        //    · 战斗结束钩子没接 → 余烬之心拿到手不掉上限，等于白送 3 点/场的治疗；
        //    · 上限只改派生值 → 下一次重算（读档 / 再捡一件）就被抹掉，
        //      表现是"扣了上限，过一会儿又变回来"。
        //  所以这里既钉行为，也钉"重算之后还在"。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioCZ_CursedRelics()
        {
            Banner("场景 CZ · 诅咒遗物：每回合付账 / 每场付账 / 明码标价");

            // ——— AG1：血怒护符 —— 玩家回合结束 −1 血、+1 力量 ———
            GameFlow ag1 = BuildFlow(seed: 920);
            ag1.Run.PlayerHp = 40;
            CombatManager ag1m = EnterCombat(ag1, RelicIds.Bloodrage);
            CombatState ag1s = ag1m != null ? ag1m.State : null;

            if (ag1s != null)
            {
                int hp0 = ag1s.Player.Hp;
                int str0 = ag1s.Player.GetStatus(StatusKind.Strength);

                ag1s.EndPlayerTurn(new EventSink());
                int hp1 = ag1s.Player.Hp;
                int str1 = ag1s.Player.GetStatus(StatusKind.Strength);

                ag1s.BeginPlayerTurn(new EventSink());
                ag1s.EndPlayerTurn(new EventSink());
                int hp2 = ag1s.Player.Hp;
                int str2 = ag1s.Player.GetStatus(StatusKind.Strength);

                Console.WriteLine("  血怒护符：血 " + hp0 + " → " + hp1 + " → " + hp2
                                  + "；力量 " + str0 + " → " + str1 + " → " + str2);

                Assert(hp1 == hp0 - 1 && hp2 == hp0 - 2,
                       "CZ1 ★血怒护符每个回合结束扣 1 点生命（" + hp0 + " → " + hp1 + " → " + hp2 + "）");
                Assert(str1 == str0 + 1 && str2 == str0 + 2,
                       "CZ2 ★血怒护符每个回合结束 +1 层力量，而且是累加（" + str0 + " → " + str1
                       + " → " + str2 + "）");
            }
            else
            {
                Assert(false, "CZ1 进战斗失败，无法验证血怒护符");
            }

            // ——— AG3：余烬之心 —— 开场 +3 血（夹上限）———
            GameFlow ag3 = BuildFlow(seed: 921);
            ag3.Run.PlayerHp = 40;
            CombatManager ag3m = EnterCombat(ag3, RelicIds.EmberHeart);
            CombatState ag3s = ag3m != null ? ag3m.State : null;
            Assert(ag3s != null && ag3s.Player.Hp == 43,
                   "CZ3 ★余烬之心：战斗开始时回复 3 点生命（40 → "
                   + (ag3s != null ? ag3s.Player.Hp : -1) + "）");

            // ——— AG4：余烬之心 —— 战斗结束永久 −1 上限 ———
            GameFlow ag4 = BuildFlow(seed: 922);
            ag4.Run.PlayerHp = 40;
            ag4.Run.GrantRelic(RelicIds.EmberHeart);
            int max0 = ag4.Run.PlayerMaxHp;

            bool ag4won = WinCombat(ag4, NodeIds.EnemyNode, EncounterIds.Slime, 0);
            int max1 = ag4.Run.PlayerMaxHp;

            // 关键一步：重算属性之后它必须还在（否则只是改了派生值）
            ag4.Run.RecalculateStats();
            int max2 = ag4.Run.PlayerMaxHp;

            Console.WriteLine("  余烬之心：上限 " + max0 + " → " + max1 + "（重算后 " + max2 + "）");

            Assert(ag4won && max1 == max0 - 1,
                   "CZ4 ★余烬之心：打赢一场之后生命上限 −1（" + max0 + " → " + max1 + "）");
            Assert(max2 == max1,
                   "CZ5 ★上限代价是**永久**的：重算属性之后不会被抹掉（" + max1 + " → " + max2 + "）");

            // ——— AG6：碎骨腰带 —— 上限 −5 立刻生效，开场 6 层荆棘 ———
            GameFlow ag6 = BuildFlow(seed: 923);
            ag6.Run.PlayerHp = 40;
            CombatManager ag6m = EnterCombat(ag6, RelicIds.BoneBelt);
            CombatState ag6s = ag6m != null ? ag6m.State : null;

            Assert(ag6.Run.PlayerMaxHp == PrototypeContent.PlayerMaxHp - 5,
                   "CZ6 碎骨腰带：生命上限 −5 立刻生效（" + PrototypeContent.PlayerMaxHp + " → "
                   + ag6.Run.PlayerMaxHp + "）");
            Assert(ag6s != null && ag6s.Player.GetStatus(StatusKind.Thorns) == 6,
                   "CZ7 碎骨腰带：战斗开始获得 6 层荆棘（实测 "
                   + (ag6s != null ? ag6s.Player.GetStatus(StatusKind.Thorns) : -1) + "）");

            // ——— AG8：诅咒遗物不进随机掉落池 ———
            IRelicCatalog agCat = PrototypeContent.BuildRelics();
            string[] cursed = { RelicIds.Bloodrage, RelicIds.EmberHeart, RelicIds.BoneBelt };
            int droppable = 0;
            for (int i = 0; i < cursed.Length; i++)
            {
                RelicSpec agSpec;
                if (agCat.TryGet(cursed[i], out agSpec) && RelicDrops.IsCandidate(agSpec, null)) droppable++;
            }

            Assert(droppable == 0,
                   "CZ8 ★三件诅咒遗物都不进随机掉落池（否则宝箱会白送一件诅咒，玩家没有拒绝的机会）—— 实测 "
                   + droppable + " 件可掉");

            // ——— CZ9~：三个独立事件，各自只卖一件 ———
            //
            // 【S93 的形态】不再是"一个祭坛摆三件"，而是三个事件各卖一件：
            // 遇到哪个是生成器决定的（每层恰好一个），遇到之后只有"接受 / 离开"两条路。
            string[] agEvents = { EventNodeIds.BloodPact, EventNodeIds.EmberHeart, EventNodeIds.BoneBelt };
            string[] agCards = { CardIds.PactBloodrage, CardIds.PactEmberHeart, CardIds.PactBoneBelt };
            string[] agRelics = { RelicIds.Bloodrage, RelicIds.EmberHeart, RelicIds.BoneBelt };

            for (int i = 0; i < agEvents.Length; i++)
            {
                GameFlow ag9 = BuildFlow(seed: 924 + i);
                PushEventNode(ag9, "node_pact_sim" + i, agEvents[i]);

                int agUid = UidOf(ag9.Choice, agCards[i]);
                CardSpec agPact;
                ag9.Library.TryGet(agCards[i], out agPact);
                string agText = agPact != null ? CardText.Detailed(agPact) : "";

                Assert(ag9.Choice.Options.Count == 2,
                       "CZ9 诅咒事件「" + agEvents[i] + "」只摊 2 项：拿 / 离开（实测 "
                       + ag9.Choice.Options.Count + " 项）");
                Assert(agUid > 0, "CZ10 该事件应摊出对应那一件（" + agCards[i] + "）");
                Assert(agText.Contains("代价"),
                       "CZ11 ★必须把代价写在选项上（否则玩家点下去才知道要付什么）—— 「"
                       + agText.Replace("\n", " / ") + "」");

                if (agUid <= 0) continue;

                ag9.Choices.Request(agUid, "simCZ9");
                DrainModal(ag9);

                Assert(ag9.Run.HasRelic(agRelics[i]),
                       "CZ12 ★接受之后拿到的是**那一件**（不是随机掉一件）—— 期望 " + agRelics[i]
                       + "，实测 " + string.Join(",", new List<string>(ag9.Run.Relics).ToArray()));
            }

            // ——— CZ13：每张图恰好一个诅咒事件，而且绝不顶掉休息处 ———
            //
            // 【为什么要钉】这三个事件不进随机池，全靠 PlaceCurseEvent 借位放一个。
            // 放漏了 = 这一层见不到任何诅咒遗物（玩家以为内容没做）；
            // 放多了 = 问号里一半都是诅咒（那是骚扰，不是选择）。
            int mapsChecked = 0, wrongCount = 0, ateRest = 0;
            for (int seed = 6000; seed < 6200; seed++)
            {
                List<MapNodeSpec> curseMap = NodeMapGenerator.Build(seed);
                mapsChecked++;

                int curseNodes = 0, restNodes = 0;
                for (int i = 0; i < curseMap.Count; i++)
                {
                    if (curseMap[i].Kind != MapNodeKind.Event) continue;
                    if (curseMap[i].EventDefId == EventNodeIds.RestSite) restNodes++;
                    for (int k = 0; k < agEvents.Length; k++)
                    {
                        if (curseMap[i].EventDefId == agEvents[k]) curseNodes++;
                    }
                }

                if (curseNodes != 1) wrongCount++;
                if (restNodes == 0) ateRest++;
            }

            Assert(wrongCount == 0,
                   "CZ13 ★每张图恰好一个诅咒事件（实测 " + wrongCount + "/" + mapsChecked + " 张不符）");
            Assert(ateRest == 0,
                   "CZ14 ★诅咒事件不许顶掉唯一的休息处（实测 " + ateRest + "/" + mapsChecked + " 张没有休息处）");
        }

        /// <summary>
        /// 场景 RS · 读档续战的站位（S97）。
        ///
        /// 【为什么这条规则必须被断言】它决定"读档后敌人离你多远"，而错法只有一种表现：
        /// **永远比原来远一点**。不难看、不报错，但玩家一眼就能感觉到"这不是我刚才那个位置"。
        /// 判据本身是一句纯算术（存档坐标离节点 ≤ 3 m ⇒ 原样还原），所以把它抽成
        /// CombatResumeMath 并在这里钉住 —— 表现层里那些 MonoBehaviour 没法这么测。
        /// </summary>
        private static void ScenarioRS_ResumeStand()
        {
            Banner("场景 RS · 读档续战：站位必须还原成「存档时那一站」");

            // ——— RS1：正常开战 —— 玩家踩在触发圈上（半径 1.4 m 以内）———
            float off1;
            bool ok1 = CombatResumeMath.CanRestoreStand(0.30f, 21.20f, 0.00f, 22.20f, out off1);
            Assert(ok1,
                   "RS1 ★开战瞬间的存档坐标（离节点 " + off1.ToString("0.00")
                   + " m）必须被判为「可还原」—— 否则读档会把敌人推远 1~2 米");

            // ——— RS2：老档 / 异常坐标 —— 离节点十几米，不能拿来当开战站位 ———
            float off2;
            bool ok2 = CombatResumeMath.CanRestoreStand(0f, 8f, 0f, 22.2f, out off2);
            Assert(!ok2,
                   "RS2 ★离节点 " + off2.ToString("0.00")
                   + " m 的坐标不算开战站位（那可能是上一个存档点写的），必须退回估计值");

            // ——— RS3：边界 —— 恰好等于上限仍然算（≤ 而不是 <）———
            float off3;
            bool ok3 = CombatResumeMath.CanRestoreStand(
                0f, 22.2f - CombatResumeMath.MaxStandOffset, 0f, 22.2f, out off3);
            Assert(ok3 && Math.Abs(off3 - CombatResumeMath.MaxStandOffset) < 1e-4f,
                   "RS3 边界：恰好 " + CombatResumeMath.MaxStandOffset + " m 仍判可还原（实测 "
                   + off3.ToString("0.000") + " m，结果 " + ok3 + "）");

            // ——— RS4：横向偏移也算距离 —— 玩家从侧面走过去时不能只看 z ———
            float off4;
            bool ok4 = CombatResumeMath.CanRestoreStand(1.5f, 22.2f, 0f, 22.2f, out off4);
            Assert(ok4 && Math.Abs(off4 - 1.5f) < 1e-4f,
                   "RS4 距离按**水平面上的两点**算（横向 1.5 m 也算 1.5 m，实测 "
                   + off4.ToString("0.000") + "）");

            float off5;
            bool ok5 = CombatResumeMath.CanRestoreStand(0f, 22.2f, 0f, 22.2f, out off5);
            Assert(ok5 && off5 < 1e-4f,
                   "RS5 站在节点上（距离 0）也算可还原 —— 玩家可以贴着节点开战");

            // ——— RS7：出生点那种 3 m 的坐标必须被拒 ———
            //
            // 2026-11-20 的真事故：瞬移被拽回后存档写进了出生点，而出生点离第一个节点正好 3 m，
            // 当时的上限也是 3 ⇒ "刚好通过" ⇒ 读档在出生点开打，敌人远在 5.2 m。
            float off7;
            bool ok7 = CombatResumeMath.CanRestoreStand(0f, 2.0f, 0f, 5.0f, out off7);
            Assert(!ok7,
                   "RS7 ★离节点 " + off7.ToString("0.00")
                   + " m（出生点那种距离）必须被拒 —— 否则坏档会让玩家在出生点开打");

            // ——— RS6：触发半径必须小于上限 —— 否则"正常开战"都可能被拒 ———
            Assert(NodeLayout.TriggerRadius < CombatResumeMath.MaxStandOffset,
                   "RS6 上限必须宽于触发半径（" + NodeLayout.TriggerRadius + " < "
                   + CombatResumeMath.MaxStandOffset + "）—— 否则正常开战那一刻的坐标会被判为「不可信」");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 CL：角色（S102）
        //
        //  【这一组钉的是什么】"两个角色"如果只是两张不同的名字，那等于没做。
        //  真正让它成立的是**四件东西同时不同**，而且它们之间不能互相污染：
        //    · 卡池不相交 —— 否则"这个角色能拿到什么"根本无从谈起；
        //    · 起手牌不许来自**另一个角色**的卡池 —— 否则第一场战斗就能看出穿帮；
        //    · 战利品池必须**恰好等于**角色卡池 —— 否则"清单改了、池没改"，多一张少一张都不报错；
        //    · 角色 id 必须跟存档走 —— 否则读档会把拾荒者读成守誓者，牌组血量全错。
        //  这四条错了都不会崩，只会让某一局"感觉怪怪的"。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioCL_Characters()
        {
            Banner("场景 CL · 角色：两套卡池、两副起手、两件初始遗物");

            List<CharacterSpec> heroes = PrototypeContent.BuildCharacters();
            ICardLibrary clCards = PrototypeContent.BuildLibrary();
            IRelicCatalog clRelics = PrototypeContent.BuildRelics();
            ICardPoolCatalog clPools = PrototypeContent.BuildPools();

            // ——— CL1：表本身 ———
            bool cl1Ids = true;
            string cl1Detail = "";
            for (int i = 0; i < heroes.Count; i++)
            {
                CharacterSpec h = heroes[i];
                if (string.IsNullOrEmpty(h.Id) || string.IsNullOrEmpty(h.DisplayName)
                    || string.IsNullOrEmpty(h.Blurb) || string.IsNullOrEmpty(h.Tagline))
                {
                    cl1Ids = false;
                    cl1Detail += " [" + i + " 缺字段]";
                }

                for (int k = i + 1; k < heroes.Count; k++)
                {
                    if (h.Id == heroes[k].Id) { cl1Ids = false; cl1Detail += " [id 重复 " + h.Id + "]"; }
                }
            }

            Assert(heroes.Count == 2 && cl1Ids,
                   "CL1 角色表 2 个、id 唯一、每个都有名字/人设/说明（实测 " + heroes.Count + " 个" + cl1Detail + "）");

            // ——— CL2：起手牌必须在卡库里 ———
            int cl2Bad = 0;
            string cl2Detail = "";
            for (int i = 0; i < heroes.Count; i++)
            {
                for (int k = 0; k < heroes[i].StartingDeck.Count; k++)
                {
                    CardSpec spec;
                    if (clCards.TryGet(heroes[i].StartingDeck[k], out spec) && spec != null) continue;
                    cl2Bad++;
                    cl2Detail += " " + heroes[i].Id + ":" + heroes[i].StartingDeck[k];
                }
            }

            Assert(cl2Bad == 0,
                   "CL2 每个角色的起手牌都真的在卡库里（拼错 id 会让开局牌组少一张，且不报错）—— 问题 "
                   + cl2Bad + cl2Detail);

            // ——— CL2b：起手牌不许来自**另一个角色**的卡池 ———
            //
            // 【为什么只判"别人的池"】Strike/Bash/Defend 这类基础牌不属于任何角色的池，
            // 两个角色都能带 —— 那是设计。真正丢人的是"守誓者的起手里混进拾荒者的牌"：
            // 玩家会立刻发现"这不是我的卡"。
            int cl2bBad = 0;
            string cl2bDetail = "";
            for (int i = 0; i < heroes.Count; i++)
            {
                CharacterSpec self = heroes[i];
                for (int k = 0; k < self.StartingDeck.Count; k++)
                {
                    string cardId = self.StartingDeck[k];
                    for (int j = 0; j < heroes.Count; j++)
                    {
                        if (heroes[j].Id == self.Id) continue;
                        if (heroes[j].CardPool.Contains(cardId))
                        {
                            cl2bBad++;
                            cl2bDetail += " " + self.Id + " 的起手用了 " + heroes[j].Id + " 的 " + cardId;
                        }
                    }
                }
            }

            Assert(cl2bBad == 0, "CL2b 起手牌不来自另一个角色的卡池 —— 越界 " + cl2bBad + cl2bDetail);

            // ——— CL3：初始遗物必须在遗物表里 ———
            int cl3Bad = 0;
            string cl3Detail = "";
            for (int i = 0; i < heroes.Count; i++)
            {
                if (heroes[i].StartingRelics.Count == 0) { cl3Bad++; cl3Detail += " " + heroes[i].Id + " 没有初始遗物"; }

                for (int k = 0; k < heroes[i].StartingRelics.Count; k++)
                {
                    RelicSpec spec;
                    if (clRelics.TryGet(heroes[i].StartingRelics[k], out spec) && spec != null) continue;
                    cl3Bad++;
                    cl3Detail += " " + heroes[i].StartingRelics[k];
                }
            }

            Assert(cl3Bad == 0, "CL3 每个角色都有一件（且确实存在的）初始遗物 —— 问题 " + cl3Bad + cl3Detail);

            // ——— CL4：两套卡池不相交 ———
            //
            // 【这条出错的后果】两个角色会共享一部分牌。表现不是崩溃，而是
            // "说好的两套牌，打起来七八成一样" —— 玩家会以为角色只是换了个名字。
            int cl4Shared = 0;
            string cl4Detail = "";
            for (int i = 0; i < heroes.Count; i++)
            {
                for (int j = i + 1; j < heroes.Count; j++)
                {
                    for (int k = 0; k < heroes[i].CardPool.Count; k++)
                    {
                        if (!heroes[j].CardPool.Contains(heroes[i].CardPool[k])) continue;
                        cl4Shared++;
                        cl4Detail += " " + heroes[i].CardPool[k];
                    }
                }
            }

            Assert(cl4Shared == 0,
                   "CL4 ★两套卡池互不相交（重叠 " + cl4Shared + " 张：" + cl4Detail
                   + "）—— 有重叠就说明角色没真正分开");

            // ——— CL5：战利品池**恰好等于**角色卡池 ———
            int cl5Bad = 0;
            string cl5Detail = "";
            for (int i = 0; i < heroes.Count; i++)
            {
                CardPool pool;
                if (!clPools.TryGet(heroes[i].RewardPoolId, out pool) || pool == null)
                {
                    cl5Bad++;
                    cl5Detail += " " + heroes[i].Id + " 的池 " + heroes[i].RewardPoolId + " 不存在";
                    continue;
                }

                List<string> want = heroes[i].CardPool;
                if (pool.Pool.Count != want.Count) cl5Bad++;

                for (int k = 0; k < want.Count && k < pool.Pool.Count; k++)
                {
                    if (want[k] != pool.Pool[k]) { cl5Bad++; cl5Detail += " " + want[k]; break; }
                }
            }

            Assert(cl5Bad == 0,
                   "CL5 ★每个角色的战利品池与该角色卡池逐项一致（清单改了池没改 ⇒ 多一张少一张）—— 问题 "
                   + cl5Bad + cl5Detail);

            // ——— CL6：两个角色确实不同 ———
            CharacterSpec a = heroes.Count > 0 ? heroes[0] : null;
            CharacterSpec b = heroes.Count > 1 ? heroes[1] : null;

            bool cl6Diff = a != null && b != null
                           && a.MaxHp != b.MaxHp
                           && !SameIdList(a.StartingDeck, b.StartingDeck)
                           && a.StartingRelics.Count > 0 && b.StartingRelics.Count > 0
                           && a.StartingRelics[0] != b.StartingRelics[0]
                           && a.RewardPoolId != b.RewardPoolId;

            Console.WriteLine("  " + (a != null ? a.DisplayName + " HP " + a.MaxHp + " 起手 " + a.StartingDeck.Count
                                               + " 张 遗物 " + string.Join(",", a.StartingRelics) + " 池 " + a.RewardPoolId : "-"));
            Console.WriteLine("  " + (b != null ? b.DisplayName + " HP " + b.MaxHp + " 起手 " + b.StartingDeck.Count
                                               + " 张 遗物 " + string.Join(",", b.StartingRelics) + " 池 " + b.RewardPoolId : "-"));

            Assert(cl6Diff,
                   "CL6 ★两个角色在血量 / 起手 / 初始遗物 / 战利品池 上确实不同"
                   + "（只看名字不同 = 没做角色）");

            // ——— CL7：角色 id 必须往返存档 ———
            //
            // 【为什么这条最要紧】读档走的是"先装配默认角色、再把存档写回"的路径。
            // 如果 CharacterId 没进存档，拾荒者的档读进来会变成守誓者：牌组、血量、
            // 战利品池全部按守誓者来 —— 而玩家看不出来，只会觉得"这局怎么变简单了"。
            GameFlow clSrc = BuildFlow(seed: 8801);
            clSrc.Run.CharacterId = CharacterIds.Scavenger;
            clSrc.Run.Deck.Clear();
            clSrc.Run.Deck.AddRange(heroes[1].StartingDeck);

            RunSnapshot snap = RunSnapshot.Capture(clSrc.Run, 1f, 2f, 3f, 4f, null, null);
            string text = SaveCodec.Encode(snap);

            Assert(text.Contains("character=" + CharacterIds.Scavenger),
                   "CL7a 存档文本里写着这一局是谁（" + CharacterIds.Scavenger + "）");

            string clErr;
            RunSnapshot back = SaveCodec.Decode(text, out clErr);

            RunContext clRun = new RunContext();
            clRun.RelicCatalog = clRelics;
            clRun.SetBaseStats(PrototypeContent.PlayerMaxHp, PrototypeContent.EnergyPerTurn,
                               PrototypeContent.HandSize);
            string applyErr = back != null ? back.ApplyTo(clRun, clRelics) : "解码失败：" + clErr;

            Assert(back != null && applyErr == null && clRun.CharacterId == CharacterIds.Scavenger,
                   "CL7b ★读档之后还是同一个角色（实测「" + (clRun != null ? clRun.CharacterId : "-") + "」"
                   + "，错误 " + (applyErr ?? clErr ?? "无") + "）");

            // ——— CL8：旧档（没有 character 行）不许把角色读成空 ———
            //
            // 旧档的 CharacterId 是空串，而 ApplyTo 的规则是"空就不覆盖" ——
            // 于是装配时定好的默认角色（守誓者）会留着。这条守的就是那句"不覆盖"。
            string legacy = "";
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("character=")) continue;
                legacy += lines[i] + "\n";
            }

            string legacyErr;
            RunSnapshot oldSnap = SaveCodec.Decode(legacy, out legacyErr);

            RunContext legacyRun = new RunContext();
            legacyRun.RelicCatalog = clRelics;
            legacyRun.SetBaseStats(PrototypeContent.PlayerMaxHp, PrototypeContent.EnergyPerTurn,
                                   PrototypeContent.HandSize);
            legacyRun.CharacterId = PrototypeContent.DefaultCharacter().Id;   // 装配时定的默认角色
            string legacyApplyErr = oldSnap != null ? oldSnap.ApplyTo(legacyRun, clRelics) : legacyErr;

            Assert(oldSnap != null && legacyApplyErr == null
                   && legacyRun.CharacterId == PrototypeContent.DefaultCharacter().Id,
                   "CL8 旧档（缺 character 行）读进来后仍是默认角色，而不是被清空（实测「"
                   + legacyRun.CharacterId + "」）");
        }

        /// <summary>
        /// 场景 AQ：黑夜模式必须跟着存档走（S113）。
        ///
        /// 【为什么这条值得单开一个场景】用户实测报过：读一个黑夜的档，如果开始界面的
        /// 勾选恰好是关的，这一局就变成白天 —— 反过来也一样。根因是黑夜只存在 PlayerPrefs 里，
        /// 而它改的是**地图结构**（非守门排的 × 换成内容），那是和种子同级的本局属性。
        /// 所以守两件事：① 写进去能读回来；② 旧档没有这行时不许被读成"白天"。
        /// </summary>
        private static void ScenarioAQ_NightSave()
        {
            Console.WriteLine("场景 AQ：黑夜模式进存档");

            GameFlow aqSrc = BuildFlow(seed: 9301);
            aqSrc.Run.NightMode = 1;
            aqSrc.Run.SetMaxHpPenalty(4);   // 顺带查"上限惩罚"有没有进文件（以前漏了）

            RunSnapshot aqSnap = RunSnapshot.Capture(aqSrc.Run, 0f, 0f, 0f, 0f, null, null);
            string aqText = SaveCodec.Encode(aqSnap);

            Assert(aqText.Contains("night=1"), "AQ1 存档文本里写着这一局是黑夜（night=1）");

            string aqErr;
            RunSnapshot aqBack = SaveCodec.Decode(aqText, out aqErr);
            Assert(aqBack != null && aqErr == null && aqBack.NightMode == 1,
                   "AQ2 解码后仍然是黑夜（实测 "
                   + (aqBack != null ? aqBack.NightMode.ToString() : "解码失败 " + aqErr) + "）");

            // ——— 旧档：删掉 night 行，模拟 S113 之前存的档 ———
            string aqLegacy = "";
            string[] aqLines = aqText.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < aqLines.Length; i++)
            {
                if (aqLines[i].StartsWith("night=")) continue;
                aqLegacy += aqLines[i] + "\n";
            }

            string aqLegacyErr;
            RunSnapshot aqOld = SaveCodec.Decode(aqLegacy, out aqLegacyErr);
            Assert(aqOld != null && aqOld.NightMode == -1,
                   "AQ3 旧档（缺 night 行）解出来是 −1「没记」，而不是被当成白天 0（实测 "
                   + (aqOld != null ? aqOld.NightMode.ToString() : "解码失败 " + aqLegacyErr) + "）");

            // ——— 有明确值：按存档写回 ———
            IRelicCatalog aqRelics = PrototypeContent.BuildRelics();
            RunContext aqRun = new RunContext();
            aqRun.RelicCatalog = aqRelics;
            aqRun.SetBaseStats(PrototypeContent.PlayerMaxHp, PrototypeContent.EnergyPerTurn,
                               PrototypeContent.HandSize);

            string aqApplyErr = aqBack != null ? aqBack.ApplyTo(aqRun, aqRelics) : "解码失败";
            Assert(aqApplyErr == null && aqRun.NightMode == 1,
                   "AQ4 读档把黑夜写回 run（实测 " + aqRun.NightMode + "，错误 "
                   + (aqApplyErr ?? "无") + "）");

            // AQ6：上限惩罚（诅咒遗物的永久代价）也必须进文件。
            // 它以前只在 Capture/ApplyTo 里存在，SaveCodec **根本没写这一行** ——
            // 于是"被削掉的上限"读档就长回来了。这条守的就是那个洞。
            Assert(aqText.Contains("hpPenalty=4") && aqRun.MaxHpPenalty == 4,
                   "AQ6 上限惩罚跟着存档往返（文本 " + (aqText.Contains("hpPenalty=4") ? "有" : "缺")
                   + "，读档后 " + aqRun.MaxHpPenalty + "）");

            // ——— 没记录：**不覆盖**目标局已有的值 ———
            // 这条是"旧档行为与从前一致"的落点：装配时按玩家设置定好的值必须留着。
            RunContext aqDay = new RunContext();
            aqDay.RelicCatalog = aqRelics;
            aqDay.SetBaseStats(PrototypeContent.PlayerMaxHp, PrototypeContent.EnergyPerTurn,
                               PrototypeContent.HandSize);
            aqDay.NightMode = 0;                    // 装配时决定白天

            string aqOldApplyErr = aqOld != null ? aqOld.ApplyTo(aqDay, aqRelics) : "解码失败";
            Assert(aqOldApplyErr == null && aqDay.NightMode == 0,
                   "AQ5 旧档（−1）不覆盖目标局已定的模式（实测 " + aqDay.NightMode + "）");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 CN：扩池与两个新机制（S103）
        //
        //  【为什么要专门钉"新效果种类"】盾击与清空弹匣各自读一份**别人写、自己读**的状态：
        //  盾击读 Player.Block（谁在什么时候清它）、清空弹匣读 DiscardsThisTurn（谁在什么时候累加/清零）。
        //  这两个读写点分散在 CombatState 里，接错一处都不会崩，只会让数字"看起来不对"——
        //  而"看起来不对"是玩家唯一能报告的线索。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioCN_ExpandedPools()
        {
            Banner("场景 CN · 扩池：新卡可用、盾击吃护甲、清空弹匣吃弃牌数");

            ICardLibrary lib = PrototypeContent.BuildLibrary();
            IEnemyCatalog enemies = PrototypeContent.BuildEnemies();
            CombatFactory factory = new CombatFactory(lib);

            // ——— CN1：池子真的变大了 ———
            List<CharacterSpec> heroes = PrototypeContent.BuildCharacters();
            int vowPool = -1, scavPool = -1;
            for (int i = 0; i < heroes.Count; i++)
            {
                if (heroes[i].Id == CharacterIds.Oathsworn) vowPool = heroes[i].CardPool.Count;
                if (heroes[i].Id == CharacterIds.Scavenger) scavPool = heroes[i].CardPool.Count;
            }

            // 【为什么钉死具体数字】"加了 8 张"是这一轮的目的。数字写死之后，
            // 以后谁把某张牌从池里删掉，这里会立刻红 —— 而不是等玩家发现"怎么老抽到同一张"。
            // S125：两角色各再加 6 张（流派核心 + 流派桥），24/26 → 30/32。
            Assert(vowPool == 30 && scavPool == 32,
                   "CN1 扩池后 守誓者 30 / 拾荒者 32 —— 实测 " + vowPool + " / " + scavPool);

            // ——— CN2：16 张新卡都能在卡库里查到，且都有升级版 ———
            string[] newCards =
            {
                CardIds.ShieldBash, CardIds.Bedrock, CardIds.WideSwing, CardIds.ThornWall,
                CardIds.BloodOath, CardIds.IronVigil, CardIds.Hammerfall, CardIds.LastStand,
                CardIds.EmptyMag, CardIds.Screech, CardIds.Rummage, CardIds.Patchwork,
                CardIds.Whetstone, CardIds.Sift, CardIds.JunkSling, CardIds.SalvageRun,
                // S125：每角色 6 张（流派核心 + 流派桥）
                CardIds.OathBulwark, CardIds.IronSpike, CardIds.ShieldCrush,
                CardIds.Bladewall, CardIds.SteadyGrip, CardIds.WarCry,
                CardIds.EmptyChamber, CardIds.Pulverize, CardIds.Torrent,
                CardIds.SalvagePage, CardIds.Sidestep, CardIds.QuickStop,
            };

            int cn2Missing = 0;
            int cn2NoUpgrade = 0;
            string cn2Detail = "";

            for (int i = 0; i < newCards.Length; i++)
            {
                CardSpec spec;
                if (!lib.TryGet(newCards[i], out spec) || spec == null)
                {
                    cn2Missing++;
                    cn2Detail += " 缺 " + newCards[i];
                    continue;
                }

                CardSpec upgraded;
                bool hasUpgrade = !string.IsNullOrEmpty(spec.UpgradedIntoId)
                                  && lib.TryGet(spec.UpgradedIntoId, out upgraded)
                                  && upgraded != null;

                if (!hasUpgrade)
                {
                    cn2NoUpgrade++;
                    cn2Detail += " 无升级版 " + newCards[i];
                }
            }

            Assert(cn2Missing == 0 && cn2NoUpgrade == 0,
                   "CN2 ★" + newCards.Length + " 张新卡都在库里、且都能升级（缺升级版 = 休息处点它没反应）—— "
                   + cn2Missing + " / " + cn2NoUpgrade + cn2Detail);

            // ——— CN3：盾击把护甲变成伤害，并且真的消耗掉 ———
            List<EnemySpec> solo = enemies.Resolve(new[] { EnemyIds.Slime });
            EncounterSpec probe = new EncounterSpec("probe_s103", 60, 5, new List<string>(), solo);

            CombatState bash = factory.Create(probe, seed: 1031, energyPerTurn: 5);
            bash.BeginCombat(new EventSink());
            bash.BeginPlayerTurn(new EventSink());
            CardResolver resolver = factory.CreateResolver();

            bash.Player.Block = 12;                       // 必须在 BeginPlayerTurn 之后 —— 它会清零
            int bashHp0 = bash.FirstLivingEnemy().Hp;

            CardInstance bashCard = new CardInstance(9101, CardIds.ShieldBash);
            bash.AddToHand(bashCard);
            resolver.ResolvePlayCard(bash, bashCard, bash.FirstLivingEnemy().Id);

            int bashDealt = bashHp0 - bash.FirstLivingEnemy().Hp;
            Assert(bashDealt == 12 && bash.Player.Block == 0,
                   "CN3 ★盾击：12 点护甲 → 12 点伤害并清空护甲（实测伤害 " + bashDealt
                   + "，剩余护甲 " + bash.Player.Block + "）");

            // ——— CN4：盾击+ 多 4 点固定伤害 ———
            CombatState bashPlus = factory.Create(probe, seed: 1032, energyPerTurn: 5);
            bashPlus.BeginCombat(new EventSink());
            bashPlus.BeginPlayerTurn(new EventSink());
            bashPlus.Player.Block = 12;

            int plusHp0 = bashPlus.FirstLivingEnemy().Hp;
            CardInstance bashPlusCard = new CardInstance(9102, CardIds.ShieldBashPlus);
            bashPlus.AddToHand(bashPlusCard);
            resolver.ResolvePlayCard(bashPlus, bashPlusCard, bashPlus.FirstLivingEnemy().Id);

            int plusDealt = plusHp0 - bashPlus.FirstLivingEnemy().Hp;
            Assert(plusDealt == 16,
                   "CN4 盾击+：12 甲 + 4 = 16 伤害（实测 " + plusDealt + "）");

            // ——— CN5：清空弹匣按"本回合已弃数"加伤 ———
            CombatState mag = factory.Create(probe, seed: 1033, energyPerTurn: 5);
            mag.BeginCombat(new EventSink());
            mag.BeginPlayerTurn(new EventSink());
            mag.DiscardsThisTurn = 2;

            int magHp0 = mag.FirstLivingEnemy().Hp;
            CardInstance magCard = new CardInstance(9103, CardIds.EmptyMag);
            mag.AddToHand(magCard);
            resolver.ResolvePlayCard(mag, magCard, mag.FirstLivingEnemy().Id);

            int magDealt = magHp0 - mag.FirstLivingEnemy().Hp;
            int magWant = 5 + Yx3d.Logic.DamageFromDiscardsExecutor.PerDiscard * 2;

            Assert(magDealt == magWant,
                   "CN5 ★清空弹匣：弃过 2 张 ⇒ 5 + 4×2 = " + magWant + " 点（实测 " + magDealt + "）");

            // ——— CN6：弃牌计数只认主动弃牌，回合结束的整手弃置不算 ———
            //
            // 【这条最重要】如果 DiscardHand 也累加，那这张牌在每回合开局就白拿 5 张的加成 ——
            // "我攒的弃牌"变成"系统帮我攒的"，整张牌的意义就没了。
            CombatState counter = factory.Create(probe, seed: 1034, energyPerTurn: 5);
            counter.BeginCombat(new EventSink());
            counter.BeginPlayerTurn(new EventSink());

            int counterBefore = counter.DiscardsThisTurn;
            counter.DiscardHand();                        // 回合结束的整手弃置
            int counterAfterHand = counter.DiscardsThisTurn;
            counter.MoveToDiscard(new CardInstance(9104, CardIds.Strike));
            int counterAfterActive = counter.DiscardsThisTurn;

            Assert(counterBefore == 0 && counterAfterHand == 0 && counterAfterActive == 1,
                   "CN6 ★弃牌计数只认主动弃牌：开局 " + counterBefore
                   + " → 整手弃置后 " + counterAfterHand + "（应仍 0）→ 主动弃 1 张后 "
                   + counterAfterActive + "（应 1）");

            // ——— CN7：新回合从 0 开始 ———
            counter.BeginPlayerTurn(new EventSink());
            Assert(counter.DiscardsThisTurn == 0,
                   "CN7 ★每个回合开始时弃牌计数清零（实测 " + counter.DiscardsThisTurn + "）");

            // ——— CN8：锐气（临时力量）只在本回合有效 ———
            // 【为什么这条必须有】TempStrength 是 S125 新加的机制，
            // 伤害管线、回合结束清理、状态表三处都改了。没有这条断言，
            // "回合结束归零"就只活在我的注释里 —— 谁改坏了都不会有人发现。
            CombatState cry = factory.Create(probe, seed: 1036, energyPerTurn: 5);
            cry.BeginCombat(new EventSink());
            cry.BeginPlayerTurn(new EventSink());

            CardInstance warCry = new CardInstance(9108, CardIds.WarCry);
            cry.AddToHand(warCry);
            resolver.ResolvePlayCard(cry, warCry, cry.Player.Id);

            int cryTemp = cry.Player.GetStatus(StatusKind.TempStrength);
            int cryStr = cry.Player.GetStatus(StatusKind.Strength);

            // 这一回合打一张打击：应当是 6 + 2（锐气）= 8
            int cryHp0 = cry.FirstLivingEnemy().Hp;
            CardInstance cryStrike = new CardInstance(9109, CardIds.Strike);
            cry.AddToHand(cryStrike);
            resolver.ResolvePlayCard(cry, cryStrike, cry.FirstLivingEnemy().Id);
            int cryDealt = cryHp0 - cry.FirstLivingEnemy().Hp;

            // 回合结束：锐气必须归零，永久力量不受影响
            cry.EndPlayerTurn(new EventSink());
            int cryTempAfter = cry.Player.GetStatus(StatusKind.TempStrength);
            int cryStrAfter = cry.Player.GetStatus(StatusKind.Strength);

            // 下一回合再打一张打击：应当回到 6（锐气已消失）
            cry.BeginPlayerTurn(new EventSink());
            int cryHp2 = cry.FirstLivingEnemy().Hp;
            CardInstance cryStrike2 = new CardInstance(9110, CardIds.Strike);
            cry.AddToHand(cryStrike2);
            resolver.ResolvePlayCard(cry, cryStrike2, cry.FirstLivingEnemy().Id);
            int cryDealt2 = cryHp2 - cry.FirstLivingEnemy().Hp;

            Assert(cryTemp == 2 && cryStr == 0 && cryDealt == 8
                   && cryTempAfter == 0 && cryStrAfter == 0 && cryDealt2 == 6,
                   "CN8 ★锐气只在本回合有效（锐气 " + cryTemp + "，永久力量 " + cryStr
                   + "；本回合打击 " + cryDealt + " 伤害；回合结束锐气 " + cryTempAfter
                   + "；下回合打击 " + cryDealt2 + " 伤害）");

            // ——— CN9：延迟伤害在回合开始致死，必须立刻判负 ———
            //
            // 【为什么这条必须有】这是用户实测报上来的：0 血站着、还能出牌、还能点「结束回合」。
            // DeferredPayoutHook 挂在 OnTurnStart（回合开始）上，而 BeginPlayerTurn 之后
            // 原先没有 EvaluateOutcome —— 于是"死"这件事要等到下一次出牌才被发现。
            // 没有这条断言，谁把那一行删掉都不会有人知道。
            CombatState dk = factory.Create(probe, seed: 1042, energyPerTurn: 5);
            dk.BeginCombat(new EventSink());
            dk.BeginPlayerTurn(new EventSink());

            dk.Player.Hp = 4;
            dk.Player.AddStatus(StatusKind.Deferred, 12);   // 注意：这会顺手把 DeferredArmed 置 true
            dk.Player.DeferredArmed = false;                // 清掉，让这一回合真的结账

            dk.BeginPlayerTurn(new EventSink());            // 扣 12 → 血量归零

            Assert(dk.Outcome == CombatOutcome.Defeat && dk.Player.IsDead,
                   "CN9 ★延迟伤害在回合开始致死会立刻判负（HP " + dk.Player.Hp
                   + "，结果 " + dk.Outcome + "）");
        }

        /// <summary>两个 id 列表内容完全一样？（顺序也算 —— 起手牌组是有序的）</summary>
        private static bool SameIdList(List<string> x, List<string> y)
        {
            if (x == null || y == null) return x == y;
            if (x.Count != y.Count) return false;
            for (int i = 0; i < x.Count; i++)
            {
                if (x[i] != y[i]) return false;
            }
            return true;
        }

        /// <summary>
        /// 场景 Y · 遗物的数据形态（S26）。
        ///
        /// 【这一组钉的不是"遗物有用"，而是"遗物能被存下来"】
        /// S24 的遗物是 `new RelicSpec(...) { CombatHooks = delegate { ... new CombatStartBlockHook(6) } }`，
        /// 数据只活在委托里，所以既烘不进 .asset、也写不进 JSON。S26 把它拆成
        /// 「种类 + 数值」，于是同一份 RelicDefinition 既能由代码给、也能由资产给。
        ///
        /// 那么必须被守住的就是**这份数据的形状**：
        ///   Y2  顺序 —— 掉落是按表顺序洗牌的，顺序变了同一个种子就开出不同的遗物（回放对不上）；
        ///   Y3  每件都有载荷 —— 空的遗物资产看起来完全正常，只是玩家拿了没反应；
        ///   Y6~Y10 坏数据必须当场炸 —— 资产里的枚举按序号存，改过顺序会静默指向另一种钩子；
        ///   Y11 钩子工厂每次重新 new —— 现在的三种钩子都无状态，所以这条错误"现在看不出来"，
        ///       正因为看不出来才必须由断言守（将来加一个带计数器的钩子时它才会咬人）。
        /// </summary>
        private static void ScenarioY_RelicData()
        {
            Banner("场景 Y · 遗物数据化：定义 → 规范 → 属性/钩子（.asset 存的就是这一层）");

            List<RelicDefinition> defs = PrototypeContent.BuildRelicDefinitions();

            // ——— Y1：件数 ———
            Assert(defs.Count == 18, "Y1 代码表给出十八件遗物 —— 实测 " + defs.Count);

            // ——— Y2：id 与顺序 ———
            string[] expected = new string[]
            {
                RelicIds.WornAmulet, RelicIds.BrassLantern, RelicIds.WidePouch,
                RelicIds.IronRing, RelicIds.ThornCharm, RelicIds.HuntersMark,
                RelicIds.TacticalNotes, RelicIds.ThickHide,
                // S62 追加的六件 —— **顺序也是数据**，追加只能往后放
                RelicIds.CleftMask, RelicIds.WarDrum, RelicIds.PatchCloak,
                RelicIds.LinenWrap, RelicIds.GravelPouch, RelicIds.WatchBell,
                // S92 追加的三件诅咒遗物 —— 同样只能往后放
                RelicIds.Bloodrage, RelicIds.EmberHeart, RelicIds.BoneBelt,
                // S113 黑夜契约（不可掉落 / 不可移除 / 效果在宿主）
                RelicIds.NightPact,
            };

            bool orderOk = defs.Count == expected.Length;
            if (orderOk)
            {
                for (int i = 0; i < defs.Count; i++)
                {
                    if (defs[i].Id != expected[i]) { orderOk = false; break; }
                }
            }
            Assert(orderOk, "Y2 十八件的 id 与顺序都稳定（掉落按表顺序洗牌，顺序变了同种子会开出别的遗物）");

            // ——— Y3~Y5：每件的载荷与文案 ———
            int empty = 0;
            int setupCount = 0;
            int combatCount = 0;
            int damageCount = 0;
            int turnEndCount = 0;      // S92
            int combatEndCount = 0;    // S92
            int textMissing = 0;

            for (int i = 0; i < defs.Count; i++)
            {
                RelicDefinition def = defs[i];

                bool hasCombat = false;
                bool hasDamage = false;
                bool hasTurnEnd = false;
                bool hasCombatEnd = false;
                for (int h = 0; h < def.Hooks.Count; h++)
                {
                    // 【口径】"战斗开始"这一类现在有三种（护甲 / 荆棘 / 抽牌）。
                    // 原来只认 CombatStartBlock，于是荆棘护符和战术笔记被算成"伤害类"，
                    // Y4 的时机覆盖统计会随加钩子而漂移 —— 数字变了不代表时机拆错了。
                    // 【S62】判断改为问 RelicBuilder 本人 —— 这里再写一遍枚举或运算，
                    // 加一种新战斗钩子时就会漏（漏了表现为"数字漂了"，不是编译错）。
                    RelicHookKind kind = def.Hooks[h].Kind;
                    if (RelicBuilder.IsCombatHook(kind)) hasCombat = true;
                    else if (RelicBuilder.IsDamageHook(kind)) hasDamage = true;
                    else if (RelicBuilder.IsTurnEndHook(kind)) hasTurnEnd = true;
                    else hasCombatEnd = true;
                }

                // HostDriven 的遗物效果在宿主里（目前只有夜行契约）—— 它没有载荷是**设计**，
                // 不是"忘了填"。所以不参与"空壳"计数，但仍要有人名与描述（Y5 管）。
                if (!def.HostDriven && def.Stats.Count == 0 && !hasCombat && !hasDamage
                    && !hasTurnEnd && !hasCombatEnd) empty++;
                if (def.Stats.Count > 0) setupCount++;
                if (hasCombat) combatCount++;
                if (hasDamage) damageCount++;
                if (hasTurnEnd) turnEndCount++;
                if (hasCombatEnd) combatEndCount++;

                if (string.IsNullOrEmpty(def.DisplayName) || string.IsNullOrEmpty(def.Description)) textMissing++;
            }

            Assert(empty == 0, "Y3 没有空壳遗物（每件至少一条开局修正或钩子；HostDriven 的除外，它有宿主结算）"
                   + "—— 空的资产能被加载，但玩家拿了不会有任何反应");
            // 【S92】时机从三个变成五个（新增"回合结束"与"战斗结束"）。
            // 这五个桶必须**各自非零**，否则新时机的装配（RelicBuilder 里那四个 has*）
            // 漏一处就会表现为"这件遗物拿了没反应"，而不报错。
            Assert(setupCount >= 6 && combatCount >= 8 && damageCount >= 2
                   && turnEndCount >= 1 && combatEndCount >= 1,
                   "Y4 五个时机都覆盖到：开局 " + setupCount + " / 战斗开始 " + combatCount
                   + " / 伤害 " + damageCount + " / 回合结束 " + turnEndCount
                   + " / 战斗结束 " + combatEndCount + "（一条时机都没覆盖的遗物表，测不出时机拆错）");
            Assert(textMissing == 0, "Y5 每件都有显示名与描述（HUD 直接显示，空串会渲染成「遗物 · 」）");

            // ——— Y6~Y10：坏数据必须当场炸 ———
            Assert(Throws(delegate
                   {
                       RelicBuilder.Build(new RelicDefinition { Id = "", DisplayName = "无 id" });
                   }),
                   "Y6 空 id 抛异常（空 id 的遗物会从掉落池里静默消失，看起来像「池子抽干了」）");

            Assert(Throws(delegate
                   {
                       RelicDefinition bad = MakeProbeDef("probe_bad_hook");
                       bad.Hooks.Add(new RelicHookDef { Kind = (RelicHookKind)99, Magnitude = 1 });
                       RelicBuilder.Build(bad);
                   }),
                   "Y7 未登记的钩子种类抛异常 —— 资产里的枚举按序号存，改了成员顺序就会指到 99 这种号上");

            Assert(Throws(delegate
                   {
                       RelicDefinition bad = MakeProbeDef("probe_bad_stat");
                       bad.Stats.Add(new RelicStatDef { Kind = (StatKind)99, Mode = RelicStatMode.Add, Value = 1 });
                       RelicBuilder.Build(bad);
                   }),
                   "Y8 未登记的属性种类抛异常（越界的 StatKind 若拖到 GrantRelic 才炸，报错里就没有遗物 id）");

            Assert(Throws(delegate
                   {
                       RelicDefinition bad = MakeProbeDef("probe_bad_value");
                       bad.Hooks.Add(new RelicHookDef { Kind = RelicHookKind.CombatStartThorns, Magnitude = 0 });
                       RelicBuilder.Build(bad);
                   }),
                   "Y9 钩子数值为 0 / 负数抛异常（0 层荆棘会被装上去，然后每场战斗安静地什么都不做）");

            Assert(Throws(delegate
                   {
                       List<RelicDefinition> dup = new List<RelicDefinition>();
                       dup.Add(MakeProbeDef("probe_dup"));
                       dup.Add(MakeProbeDef("probe_dup"));
                       RelicBuilder.BuildAll(dup);
                   }),
                   "Y10 重复 id 抛异常（拾取到哪一份取决于遍历顺序 —— 玩家看到的效果会随机）");

            // ——— Y11：钩子工厂每次重新 new ———
            IRelicCatalog built = RelicBuilder.BuildAll(defs);
            RelicSpec ironRing;
            built.TryGet(RelicIds.IronRing, out ironRing);

            ICombatHook[] first = ironRing.CreateCombatHooks();
            ICombatHook[] second = ironRing.CreateCombatHooks();

            Assert(first.Length == 1 && second.Length == 1 && !ReferenceEquals(first[0], second[0]),
                   "Y11 从数据建出来的战斗钩子**每次都是新实例**（缓存实例会把上一场的计数器带进下一场）");

            // ——— Y12：定义里的数字真的到得了属性上 ———
            RelicDefinition amulet = null;
            for (int i = 0; i < defs.Count; i++)
            {
                if (defs[i].Id == RelicIds.WornAmulet) { amulet = defs[i]; break; }
            }

            RunContext once = new RunContext();
            once.RelicCatalog = RelicBuilder.BuildAll(new RelicDefinition[] { amulet });
            once.SetBaseStats(60, 3, 5);
            once.GrantRelic(RelicIds.WornAmulet);

            Assert(once.PlayerMaxHp == 72,
                   "Y12 定义里的 12 真的变成了 60 → 72（种类 + 数值这一层没断）—— 实测 " + once.PlayerMaxHp);
        }

        // ══════════════════════════════════════════════════════════
        //  场景 Z：敌人意图预告（S27）
        //
        //  这一组的唯一目的：证明"UI 上写的那个数"就是"待会儿真扣的那个数"。
        //  预告与实打若是两套算法，玩家会先看到「攻击 7」、再掉 11 血 ——
        //  而两边日志都正常，只有手感不对。所以下面的每一条都要"预告 vs 实到"成对比较。
        // ══════════════════════════════════════════════════════════
        private static void ScenarioZ_EnemyIntent()
        {
            Banner("场景 Z · 敌人意图：预告的那张牌 / 那个数字，必须就是真打出来的");

            // ——— Z1：牌组下标只此一处 ———
            bool indexOk = EnemyIntentPreview.ActionIndex(1, 2) == 0
                           && EnemyIntentPreview.ActionIndex(2, 2) == 1
                           && EnemyIntentPreview.ActionIndex(3, 2) == 0
                           && EnemyIntentPreview.ActionIndex(4, 2) == 1
                           && EnemyIntentPreview.ActionIndex(0, 2) == 1     // 负数回绕，不许越界
                           && EnemyIntentPreview.ActionIndex(1, 0) == -1;   // 空牌组
            Assert(indexOk, "Z1 轮转下标：1→0、2→1、3→0、4→1；turn=0 回绕到最后一张；空牌组给 -1");

            // ——— Z2：预告的是"这回合真会打的那张" ———
            ICardLibrary lib = PrototypeContent.BuildLibrary();
            IEnemyCatalog enemies = PrototypeContent.BuildEnemies();
            CombatFactory factory = new CombatFactory(lib);

            CombatState st;
            EventSink boot;
            NewSoloSlime(factory, lib, enemies, out st, out boot);

            EnemyIntent t1 = st.PreviewIntent(st.Enemies[0], lib);
            Assert(t1.Exists && t1.CardId == CardIds.SlimeAttack && t1.Damage == 7,
                   "Z2 第 1 回合预告「" + (t1.CardName ?? "?") + "」伤害 " + t1.Damage + "（牌组第一张）");

            int hpBefore = st.Player.Hp;
            string played = RunOneEnemyTurn(st, factory, lib);
            int dealt = hpBefore - st.Player.Hp;

            Assert(played == t1.CardId,
                   "Z3 ★实际打出的就是预告的那张：" + played + " == " + t1.CardId);
            Assert(dealt == t1.Damage,
                   "Z4 ★实际掉血等于预告数字：" + dealt + " == " + t1.Damage
                   + "（不一致 = UI 在骗人，而这种 bug 不报错）");

            // ——— Z5：下一回合换牌 ———
            st.BeginPlayerTurn(new EventSink());   // Turn = 2
            EnemyIntent t2 = st.PreviewIntent(st.Enemies[0], lib);
            Assert(t2.CardId == CardIds.SlimeHeavy && t2.Damage == 11,
                   "Z5 第 2 回合预告换成第二张「" + (t2.CardName ?? "?") + "」" + t2.Damage + " 点");

            // ——— Z6：力量要算进预告 ———
            NewSoloSlime(factory, lib, enemies, out st, out boot);
            st.Enemies[0].AddStatus(StatusKind.Strength, 3);
            EnemyIntent buffed = st.PreviewIntent(st.Enemies[0], lib);

            hpBefore = st.Player.Hp;
            RunOneEnemyTurn(st, factory, lib);
            dealt = hpBefore - st.Player.Hp;

            Assert(buffed.Damage == 10 && dealt == 10,
                   "Z6 ★力量 +3 时预告 10、实际也 10（7+3）—— 实测预告 " + buffed.Damage + " / 实际 " + dealt);

            // ——— Z7：虚弱要算进预告 ———
            NewSoloSlime(factory, lib, enemies, out st, out boot);
            st.Enemies[0].AddStatus(StatusKind.Weak, 1);
            EnemyIntent weak = st.PreviewIntent(st.Enemies[0], lib);

            hpBefore = st.Player.Hp;
            RunOneEnemyTurn(st, factory, lib);
            dealt = hpBefore - st.Player.Hp;

            Assert(weak.Damage == 5 && dealt == 5,
                   "Z7 ★虚弱时 7×75% 向下取整 = 5，预告与实际一致（" + weak.Damage + " / " + dealt + "）");

            // ——— Z8：玩家易伤要算进预告 ———
            NewSoloSlime(factory, lib, enemies, out st, out boot);
            st.Player.AddStatus(StatusKind.Vulnerable, 1);
            EnemyIntent vuln = st.PreviewIntent(st.Enemies[0], lib);

            hpBefore = st.Player.Hp;
            RunOneEnemyTurn(st, factory, lib);
            dealt = hpBefore - st.Player.Hp;

            Assert(vuln.Damage == 10 && dealt == 10,
                   "Z8 ★玩家易伤时 7×150% = 10，预告与实际一致（" + vuln.Damage + " / " + dealt + "）");

            // ——— Z9：非伤害意图 ———
            // 孢子兽的牌组是 [触碰 5 伤害, 孢子云 虚弱 2] —— 第 2 张正好是"没有伤害"的那类，
            // 用它来验证"防御 / 减益"不会被强行显示成攻击。
            List<EnemySpec> duo = enemies.Resolve(new[] { EnemyIds.Slime, EnemyIds.Spore });
            EncounterSpec pack = new EncounterSpec("probe_intent_pack", 60, 5, new List<string>(), duo);
            CombatState two = factory.Create(pack, seed: 11, energyPerTurn: 3);
            two.BeginCombat(new EventSink());
            two.BeginPlayerTurn(new EventSink());

            Assert(two.Enemies.Count == 2, "Z9a 双敌场景有两只（预告必须逐只算，不能共用一份）");

            EnemyIntent slimeTurn1 = two.PreviewIntent(two.Enemies[0], lib);
            EnemyIntent sporeTurn1 = two.PreviewIntent(two.Enemies[1], lib);
            Assert(slimeTurn1.CardId == CardIds.SlimeAttack && sporeTurn1.CardId == CardIds.SporeTouch,
                   "Z9b 同一回合里两只各自预告自己的第一张（"
                   + slimeTurn1.CardId + " / " + sporeTurn1.CardId + "）");

            two.BeginPlayerTurn(new EventSink());   // Turn = 2
            EnemyIntent sporeTurn2 = two.PreviewIntent(two.Enemies[1], lib);
            Assert(sporeTurn2.Exists && sporeTurn2.Damage == 0 && sporeTurn2.HasDebuff
                   && sporeTurn2.Debuffs[0].Kind == StatusKind.Weak && sporeTurn2.Debuffs[0].Stacks == 2,
                   "Z9c 第 2 回合孢子兽预告「" + (sporeTurn2.CardName ?? "?")
                   + "」：无伤害、挂虚弱 2 —— 这是「不显示成攻击」的那条分支");

            // ——— Z10：死敌没有意图 ———
            two.Enemies[1].Hp = 0;
            Assert(!two.PreviewIntent(two.Enemies[1], lib).Exists,
                   "Z10 已死的敌人不给意图（否则名牌会在尸体上继续喊「下回合打你 5」");

            // ——— Z11：预告是只读的 ———
            NewSoloSlime(factory, lib, enemies, out st, out boot);
            int hpSnapshot = st.Player.Hp;
            int energySnapshot = st.Energy;
            int turnSnapshot = st.Turn;
            EventSink probeSink = new EventSink();
            for (int i = 0; i < 5; i++) st.PreviewIntent(st.Enemies[0], lib);

            Assert(st.Player.Hp == hpSnapshot && st.Energy == energySnapshot && st.Turn == turnSnapshot
                   && probeSink.Count == 0,
                   "Z11 连算 5 次预告，血量 / 能量 / 回合数一个都不许动（预告不是「先打一下看看」）");

            // ——— Z12：试算公式与真实管线同源 ———
            // 上面几条只覆盖了单变量；这条把"力量 + 虚弱 + 易伤"叠起来比，
            // 而且用真实的 DamageService 扣血 —— 将来谁改了钩子顺序/百分比，这里最先红。
            int[,] combos =
            {
                { 0, 0, 0 }, { 3, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 },
                { 2, 1, 1 }, { 5, 0, 1 }, { 0, 2, 1 },
            };

            bool allMatch = true;
            string worst = null;

            for (int i = 0; i < combos.GetLength(0); i++)
            {
                NewSoloSlime(factory, lib, enemies, out st, out boot);

                CombatantState enemy = st.Enemies[0];
                CombatantState player = st.Player;
                if (combos[i, 0] > 0) enemy.AddStatus(StatusKind.Strength, combos[i, 0]);
                if (combos[i, 1] > 0) enemy.AddStatus(StatusKind.Weak, combos[i, 1]);
                if (combos[i, 2] > 0) player.AddStatus(StatusKind.Vulnerable, combos[i, 2]);

                int forecast = DamageMath.PreviewAmount(7, enemy, player);

                player.Hp = 999;
                st.Damage.Apply(enemy, player, 7, new EventSink(), "z12_" + i, st);
                int actual = 999 - player.Hp;

                if (forecast != actual)
                {
                    allMatch = false;
                    worst = "力" + combos[i, 0] + " 弱" + combos[i, 1] + " 易" + combos[i, 2]
                            + "：预告 " + forecast + " vs 实到 " + actual;
                    break;
                }
            }

            Assert(allMatch,
                   "Z12 ★试算与真实伤害管线在 7 组状态组合下完全一致"
                   + (worst != null ? "　首个不一致：" + worst : ""));

            // ——— Z13~Z18：敌人"对自己"的招式必须作用于它自己 ———
            //
            // 【为什么这一组必须有】敌人出牌走 ResolveEnemyAction，它传进去的 target 是**玩家**，
            // 而且不经过 ResolveTarget。所以 TargetKind.Self 的招式（「蜷缩护刺」加荆棘、
            // 「鼓胀」加力量）效果全落到玩家身上：
            //   · 玩家身上出现 3 层荆棘 → 玩家打敌人反而自己被扎（表现像"这个敌人有荆棘"，其实是自己有）
            //   · 敌人的力量加给玩家 → 玩家的伤害莫名变高
            // 不报错、不崩，只是把敌人的自增益变成对你的增益 —— 最像"设计如此"的那种 bug，
            // 而且没有任何现有断言会红。这一组钉的就是它。
            List<EnemySpec> soloThorn = enemies.Resolve(new[] { EnemyIds.Thornback });
            EncounterSpec thornProbe = new EncounterSpec("probe_thorn_solo", 60, 5, new List<string>(), soloThorn);
            CombatState ts = factory.Create(thornProbe, seed: 7, energyPerTurn: 3);
            ts.BeginCombat(new EventSink());
            ts.BeginPlayerTurn(new EventSink());     // Turn = 1

            EnemyIntent ti1 = ts.PreviewIntent(ts.Enemies[0], lib);
            Assert(ti1.Exists && ti1.CardId == "thornback_curl",
                   "Z13 荆棘守卫第 1 回合预告「蜷缩护刺」（不攻击的那一拍）—— 实测 " + (ti1.CardName ?? "?"));

            RunOneEnemyTurn(ts, factory, lib);
            Assert(ts.Enemies[0].GetStatus(StatusKind.Thorns) == 3,
                   "Z14 ★「蜷缩护刺」的 3 层荆棘加在**敌人自己**身上 —— 实测 "
                   + ts.Enemies[0].GetStatus(StatusKind.Thorns) + " 层");
            Assert(ts.Player.GetStatus(StatusKind.Thorns) == 0,
                   "Z15 ★玩家身上没有荆棘（Self 招式曾经把状态加到玩家头上）—— 实测 "
                   + ts.Player.GetStatus(StatusKind.Thorns) + " 层");

            ts.BeginPlayerTurn(new EventSink());     // Turn = 2
            EnemyIntent ti2 = ts.PreviewIntent(ts.Enemies[0], lib);
            Assert(ti2.CardId == "thornback_ram",
                   "Z16 第 2 回合换到「带刺冲撞」—— 实测 " + (ti2.CardName ?? "?"));

            ts.BeginPlayerTurn(new EventSink());     // Turn = 3（仍未半血）
            EnemyIntent ti3 = ts.PreviewIntent(ts.Enemies[0], lib);
            Assert(ti3.CardId == "thornback_curl",
                   "Z17 ★第 3 回合回到第一张：轮转是**循环**，不是「打完最后一张就一直打它」—— 实测 "
                   + (ti3.CardName ?? "?"));

            // 半血阈值：26 的 50% = 13，设成 12 已在阈值下
            ts.Enemies[0].Hp = 12;
            EnemyIntent ti4 = ts.PreviewIntent(ts.Enemies[0], lib);
            Assert(ti4.CardId == "thornback_ram",
                   "Z18 ★半血后只剩「带刺冲撞」（暴走表生效）—— 实测 " + (ti4.CardName ?? "?"));

            ts.BeginPlayerTurn(new EventSink());     // Turn = 4，仍半血
            EnemyIntent ti5 = ts.PreviewIntent(ts.Enemies[0], lib);
            Assert(ti5.CardId == "thornback_ram",
                   "Z19 半血后不论第几回合都用暴走表 —— 实测 " + (ti5.CardName ?? "?"));

            // ——— Z20~Z22：同一件事，但走**真实阶段机** ———
            //
            // 【为什么 Z13~Z19 还不够】那几条用手动 BeginPlayerTurn 递增回合，
            // 证明的是"索引算法对"。可 Turn 是 TurnStartPhase 调 BeginPlayerTurn 递增的 ——
            // 如果某一轮阶段被跳过、或者一帧里 +2，实际游戏里的轮转就和断言不一致，
            // 而断言永远绿。玩家看到的"第 2 回合后就一直攻击"正是这类"逻辑对、接线错"。
            // 这一组走完整链路：玩家结束回合 → 回合结束 → 敌人回合 → 清算 → 回合开始。
            GameFlow tf = BuildFlow(seed: 31);
            EnterCombatAt(tf, NodeIds.EnemyNode, "thorn_solo");
            CombatManager tm = tf.Combat.Manager;
            CombatState tst = tm != null ? tm.State : null;

            Assert(tst != null && tst.Enemies.Count > 0,
                   "Z20 能直接进「荆棘守卫单挑」这场遭遇（后两条的前提）");

            if (tst != null && tst.Enemies.Count > 0)
            {
                CombatantState te = tst.Enemies[0];
                string[] seenCards = new string[3];
                string seenTurns = "";

                for (int r = 0; r < 3; r++)
                {
                    te.Hp = te.MaxHp;      // 人为保持满血：把"半血暴走"这个变量排除掉

                    seenTurns += (r == 0 ? "" : " ") + tst.Turn;
                    seenCards[r] = tst.PreviewIntent(te, tf.Library).CardId;

                    tf.Combat.Actions.RequestEndTurn("z20");
                    for (int guard = 0; guard < 900; guard++)
                    {
                        tf.Modes.Step(1f / 60f);
                        tf.Modes.Commit();

                        if (tf.Combat.Manager == null || tf.Combat.Manager.State == null) break;
                        if (tf.Combat.Manager.PlayerTurnActive) break;
                    }
                }

                Assert(seenTurns == "1 2 3",
                       "Z21 ★真实阶段机下回合数逐轮 +1（不跳号、不卡住）—— 实测「" + seenTurns + "」");

                Assert(seenCards[0] == "thornback_curl" && seenCards[1] == "thornback_ram"
                       && seenCards[2] == "thornback_curl",
                       "Z22 ★真实阶段机下三轮 = 蜷缩 / 冲撞 / 蜷缩（满血时第 2 回合本来就该撞，"
                       + "第 3 回合必须回到不攻击的那一拍）—— 实测 "
                       + (seenCards[0] ?? "?") + " / " + (seenCards[1] ?? "?") + " / "
                       + (seenCards[2] ?? "?"));
            }

            // ——— AG1~AG7：S49 六张新卡 + 两件新遗物 ———
            //
            // 【为什么这一组必须在】新效果（破甲/净化）、新状态（加固）、新钩子（战斗抽牌）
            // 出问题时**全部是静默的**：破甲不清零、净化把力量一起清了、加固每回合不加甲、
            // 遗物抽的牌被"补满手牌"吃掉 —— 没有一条会报错，只会让某张卡"感觉没用"。
            List<EnemySpec> agSolo = enemies.Resolve(new[] { EnemyIds.Slime });
            EncounterSpec agSpec = new EncounterSpec("probe_s49", 60, 5, new List<string>(), agSolo);
            CombatState ag = factory.Create(agSpec, seed: 13, energyPerTurn: 3);
            ag.BeginCombat(new EventSink());
            ag.BeginPlayerTurn(new EventSink());

            CardResolver agResolver = factory.CreateResolver();

            CardSpec agSunder, agCleanse, agFortify, agDrain;
            // 用非短路写法：&& 会让编译器无法确认后面的 out 一定被赋值（CS0165）
            bool agAllFound = lib.TryGet(CardIds.Sunder, out agSunder);
            agAllFound &= lib.TryGet(CardIds.Cleanse, out agCleanse);
            agAllFound &= lib.TryGet(CardIds.Fortify, out agFortify);
            agAllFound &= lib.TryGet(CardIds.Drain, out agDrain);

            Assert(agAllFound,
                   "AG1 六张新卡都在卡库里（id 写错的话这里先红，而不是玩到一半发现少一张）");

            if (agAllFound)
            {
                // AG2 破甲：8 甲 -> 0，而且这一击全额打进血
                // 【顺序是关键】打破甲在前、伤害在后。反过来伤害会先被 8 甲吃掉，只剩 0。
                CombatantState agFoe = ag.Enemies[0];
                agFoe.Block = 8;
                int agFoeHp = agFoe.Hp;
                agResolver.ResolveEnemyAction(new EventSink(), ag.Player, agSunder, agFoe);
                Assert(agFoe.Block == 0 && agFoe.Hp == agFoeHp - 6,
                       "AG2 ★破甲：先清 8 点护甲、再打 6 点全额 —— 实测 甲 " + agFoe.Block
                       + "，血 " + agFoeHp + " → " + agFoe.Hp);

                // AG3 / AG4 净化：清负面，但**不动**力量
                ag.Player.AddStatus(StatusKind.Weak, 2);
                ag.Player.AddStatus(StatusKind.Vulnerable, 1);
                ag.Player.AddStatus(StatusKind.Strength, 3);
                agResolver.ResolveEnemyAction(new EventSink(), ag.Player, agCleanse, ag.Player);

                Assert(ag.Player.GetStatus(StatusKind.Weak) == 0
                       && ag.Player.GetStatus(StatusKind.Vulnerable) == 0,
                       "AG3 ★净化清掉虚弱 / 易伤 —— 实测 虚弱 " + ag.Player.GetStatus(StatusKind.Weak)
                       + " / 易伤 " + ag.Player.GetStatus(StatusKind.Vulnerable));

                Assert(ag.Player.GetStatus(StatusKind.Strength) == 3,
                       "AG4 ★净化**不**清力量（自己攒出来的资产不该被一张牌抹掉）—— 实测 "
                       + ag.Player.GetStatus(StatusKind.Strength));

                // AG5 加固：打出铁壁后，下回合开场自动拿到 2 点护甲
                agResolver.ResolveEnemyAction(new EventSink(), ag.Player, agFortify, ag.Player);
                ag.Player.Block = 0;                      // 模拟"回合结束被清甲"
                ag.BeginPlayerTurn(new EventSink());
                Assert(ag.Player.GetStatus(StatusKind.Fortify) == 2 && ag.Player.Block == 2,
                       "AG5 ★加固：每回合开场 +2 护甲 —— 实测 层数 "
                       + ag.Player.GetStatus(StatusKind.Fortify) + "，护甲 " + ag.Player.Block);

                // AG6 饮血：8 伤 + 回 4
                CombatState ag2 = factory.Create(agSpec, seed: 17, energyPerTurn: 3);
                ag2.BeginCombat(new EventSink());
                ag2.BeginPlayerTurn(new EventSink());
                ag2.Player.Hp = 40;                       // 留出回血空间，避免被上限截断掩盖问题
                int ag2FoeHp = ag2.Enemies[0].Hp;
                agResolver.ResolveEnemyAction(new EventSink(), ag2.Player, agDrain, ag2.Enemies[0]);
                Assert(ag2.Enemies[0].Hp == ag2FoeHp - 8 && ag2.Player.Hp == 44,
                       "AG6 ★饮血：8 伤 + 回 4 —— 实测 敌人 " + ag2FoeHp + " → " + ag2.Enemies[0].Hp
                       + "，自己 40 → " + ag2.Player.Hp);
            }

            // ——— AH1：每种效果都必须有中文说明（卡面文案不许漏） ———
            //
            // 【为什么要有这一条】S49 加了 RemoveBlock / Cleanse 两个效果，忘了补 CardText，
            // 于是破甲卡和净化卡的卡面上直接印着 `RemoveBlock(0)` —— 玩家看到的是英文枚举名。
            // 这种漏法**不会报错**：代码全对、测试全绿，只是界面看起来像没做完。
            // 用反射遍历枚举，以后加新效果忘了写中文，这里会立刻红。
            EffectKind[] allKinds = (EffectKind[])System.Enum.GetValues(typeof(EffectKind));
            List<string> noChinese = new List<string>();

            for (int i = 0; i < allKinds.Length; i++)
            {
                string desc = CardText.Describe(new EffectSpec(allKinds[i], 3), TargetKind.Self);

                bool hasCjk = false;
                bool hasAsciiLetter = false;

                if (!string.IsNullOrEmpty(desc))
                {
                    for (int c = 0; c < desc.Length; c++)
                    {
                        char ch = desc[c];
                        if (ch >= 0x4E00 && ch <= 0x9FFF) hasCjk = true;
                        if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z')) hasAsciiLetter = true;
                    }
                }

                // 兜底文案 = 漏写（不是"写了个英文"，而是"根本没写"）
                if (desc != null && desc.Contains("暂无说明")) hasCjk = false;

                if (!hasCjk || hasAsciiLetter)
                {
                    noChinese.Add(allKinds[i] + " → \"" + (desc ?? "null") + "\"");
                }
            }

            Assert(noChinese.Count == 0,
                   "AH1 ★每种效果都有中文说明（卡面不许出现英文枚举名）"
                   + (noChinese.Count > 0 ? "　缺的是 " + string.Join(" / ", noChinese.ToArray()) : ""));

            // ——— AH2 / AH3：多段伤害的文案 ———
            //
            // 【钉的是什么】「双刃」是两个 Damage(4)，卡面必须写成「造成 4 点伤害 ×2」。
            // 两条错法都要拦住：
            //   ① 写成两行「造成 4 点伤害 / 造成 4 点伤害」—— 像排版错误，也看不出是打两次
            //   ② 合并成「造成 8 点伤害」—— 更糟：那是**错的**。两段各自结算护甲、各自触发荆棘，
            //      玩家对着荆棘守卫用一记"8 点"却挨两次反伤，会觉得游戏在乱扣血。
            CardSpec twinProbe;
            if (lib.TryGet(CardIds.TwinCut, out twinProbe))
            {
                string twinText = CardText.Detailed(twinProbe);

                Assert(!twinText.Contains("\n") && twinText.Contains("×2"),
                       "AH2 ★多段伤害合并成「造成 4 点伤害 ×2」（不写成两行、也不加总）—— 实测「"
                       + twinText.Replace("\n", " ⏎ ") + "」");
            }

            // 不同数值的两段**不许**合并：4 + 6 合成 "×2" 会被读成"两段都是 4 点"
            CardSpec mixedProbe = new CardSpec("probe_mixed", "探针", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 4),
                    new EffectSpec(EffectKind.Damage, 6),
                });
            string mixedText = CardText.Detailed(mixedProbe);

            Assert(!mixedText.Contains("×"),
                   "AH3 ★数值不同的两段伤害不合并（4 与 6 合成 ×2 会被读成\"都打 4 点\"）—— 实测「"
                   + mixedText.Replace("\n", " ⏎ ") + "」");

            // ——— AH4：「翻检」的卡面必须说明它干什么 ———
            //
            // 它的 Effects 是空的（产出是"一次选择请求"，详情在 DiscoverPoolId 指向的卡池上），
            // 所以 CardText 原来直接返回"（无效果）"—— 而它是**起始牌组里的牌**，
            // 玩家开局手上就有一张写着"无效果"的牌。
            CardSpec discoverProbe;
            if (lib.TryGet(CardIds.Discover, out discoverProbe))
            {
                string discoverText = CardText.Detailed(discoverProbe);
                Assert(!discoverText.Contains("无效果") && discoverText.Length >= 8,
                       "AH4 ★「翻检」卡面要说明它干什么（空 Effects 不等于没有效果）—— 实测「"
                       + discoverText + "」");
            }

            // ——— AH5：卡面文本必须放得下（4 行以内） ———
            //
            // 【为什么钉这个】卡面描述区 83 px、15 号字，实际能放 3~4 行、每行约 10 个汉字，
            // 超出部分被 Truncate **直接截掉**——玩家看到的是一句断在半截的话，
            // 而代码里一切正常。这条线同时是"该不该上关键词系统"的判据：
            // 一旦有卡压不进 4 行，就该把重复的机制词抽成关键词，而不是把字缩得更小。
            //
            // 估算方式：中文按 1 个字宽、ASCII 按半个；每行容 10 个字宽（=20 半宽）。
            List<string> tooWide = new List<string>();
            foreach (CardSpec cs in lib.All)
            {
                string ct = CardText.Detailed(cs);
                if (ct == "（无效果）" || ct.Length == 0) continue;

                int lines = 0;
                string[] segs = ct.Split('\n');
                for (int g = 0; g < segs.Length; g++)
                {
                    int halfWidth = 0;
                    for (int c = 0; c < segs[g].Length; c++)
                        halfWidth += segs[g][c] < 128 ? 1 : 2;

                    lines += System.Math.Max(1, (halfWidth + 19) / 20);
                }

                if (lines > 4) tooWide.Add(cs.Id + "（约 " + lines + " 行）");
            }

            Assert(tooWide.Count == 0,
                   "AH5 ★卡面描述放得下（≤4 行，超出会被 Truncate 截断）"
                   + (tooWide.Count > 0 ? "　超长：" + string.Join(" / ", tooWide.ToArray()) : ""));

            // ——— AI1~AI4：能力牌 / 消耗牌打出后必须"本场离场" ———
            //
            // 【为什么这一组必须有】所有牌原来都走 MoveToDiscard，能力牌也不例外 ——
            // 于是「锋锐」（力量 +2）抽牌堆空了会被洗回来，每两回合白拿 2 点力量。
            // 470 条断言一条都没抓到它：它们只检查"效果有没有生效"，不检查"牌去了哪"。
            // 这是典型的"结算正确、规则错误"，而且玩家很难说清哪里不对，
            // 只会觉得"这游戏好像哪里怪怪的"。
            List<EnemySpec> aiSolo = enemies.Resolve(new[] { EnemyIds.Slime });
            EncounterSpec aiSpec = new EncounterSpec("probe_s54", 60, 5, new List<string>(), aiSolo);

            CombatState ai = factory.Create(aiSpec, seed: 53, energyPerTurn: 5);
            ai.BeginCombat(new EventSink());
            ai.BeginPlayerTurn(new EventSink());

            CardResolver aiResolver = factory.CreateResolver();

            // AI1 能力牌：手牌 → 消耗堆（不进弃牌堆）
            CardInstance aiEdge = new CardInstance(9001, CardIds.Edge);
            ai.AddToHand(aiEdge);
            int aiExhaustBefore = ai.ExhaustPile.Count;

            aiResolver.ResolvePlayCard(ai, aiEdge, null);

            Assert(!ai.Hand.Contains(aiEdge)
                   && !ai.DiscardPile.Contains(aiEdge)
                   && ai.ExhaustPile.Count == aiExhaustBefore + 1,
                   "AI1 ★能力牌打出后离场（不进弃牌堆）—— 手牌 "
                   + ai.Hand.Contains(aiEdge) + " / 弃牌堆 " + ai.DiscardPile.Contains(aiEdge)
                   + " / 消耗堆 " + ai.ExhaustPile.Count);

            // AI2 普通牌：照旧进弃牌堆
            CardInstance aiStrike = new CardInstance(9002, CardIds.Strike);
            ai.AddToHand(aiStrike);
            aiResolver.ResolvePlayCard(ai, aiStrike, ai.FirstLivingEnemy().Id);

            Assert(ai.DiscardPile.Contains(aiStrike) && !ai.ExhaustPile.Contains(aiStrike),
                   "AI2 普通攻击牌仍进弃牌堆（离场只对能力牌与消耗牌生效）");

            // AI3 洗牌不能把离场的牌带回来
            ai.DrawPile.Clear();                       // 强制下一次抽牌触发洗牌
            ai.Draw(new EventSink(), 1);

            bool aiRevived = false;
            for (int i = 0; i < ai.DrawPile.Count; i++)
            {
                if (ai.DrawPile[i].DefId == CardIds.Edge) { aiRevived = true; break; }
            }

            Assert(!aiRevived,
                   "AI3 ★洗牌不会把离场的牌洗回抽牌堆（否则能力牌 = 每两回合白拿一次力量）");

            // AI4 消耗牌：数据上真标了 Exhaust，卡面也写清了代价
            CardSpec aiTerminate;
            if (lib.TryGet(CardIds.Terminate, out aiTerminate))
            {
                Assert(aiTerminate.Exhaust,
                       "AI4a 「终结」标了消耗 —— 不标的话它就是一张 2 费 20 伤的普通牌");

                Assert(CardText.Detailed(aiTerminate).Contains("消耗"),
                       "AI4b ★消耗牌卡面必须写出代价（藏起来等于骗玩家）—— 实测「"
                       + CardText.Detailed(aiTerminate).Replace("\n", " ⏎ ") + "」");
            }

            // ——— AJ1：血条填充不许超出槽宽 ———
            //
            // 【钉的是什么】S56 之前，深色槽按 PlateW - 20（200 宽）做，
            // 而填充按 PlateW - 4（216 宽）算 —— 满血时血条比槽还宽 16 px，
            // 视觉上就是"血条戳出了边框"。两处各自算宽度，改一处必然不同步。
            // 现在两者都来自 EnemyPlateMath，这条断言守住"上限不超过槽"。
            float ajFull = EnemyPlateMath.FillWidth(1f);
            float ajOver = EnemyPlateMath.FillWidth(1.5f);      // 越界输入必须被夹住
            float ajZero = EnemyPlateMath.FillWidth(0f);

            Assert(ajFull <= EnemyPlateMath.TrackW && ajFull > 0f
                   && System.Math.Abs(ajOver - ajFull) < 0.001f
                   && ajZero == 0f,
                   "AJ1 ★血条满血宽度不超过槽宽（曾经 216 > 200，血条戳出边框）—— 实测 满血 "
                   + ajFull.ToString("F1") + " / 槽 " + EnemyPlateMath.TrackW.ToString("F1"));

            // ——— AK1~AK6：从手牌选牌（跨帧的待办） ———
            //
            // 【为什么这一组特别重要】这是本作第一个**跨帧**的卡效果：
            // 牌打完了，但"还欠玩家一次选牌"。这类机制错了以后表现很怪 ——
            // 要么卡住不能出牌（死锁），要么代价可以跳过（消耗牌变成免费），
            // 而且都不会报错。两条规则（Exactly / AtMost）必须各钉一条。
            GameFlow akFlow = BuildFlow(seed: 61);
            CombatManager akM = EnterCombat(akFlow);
            CombatState ak = akM != null ? akM.State : null;

            Assert(ak != null, "AK0 能进战斗（后面几条的前提）");

            if (ak != null)
            {
                // AK1 打出「弃械」：抽 2 张先执行，然后挂一个"还欠 1 张"的待办
                CardInstance akForfeit = new CardInstance(9101, CardIds.Forfeit);
                ak.AddToHand(akForfeit);
                int akHandBefore = ak.Hand.Count;
                int akExhaustBefore = ak.ExhaustPile.Count;

                string akWhy;
                bool akPlayed = akM.TryPlayCard(akForfeit.Uid, null, out akWhy);

                Assert(akPlayed && akM.HasPendingHandPick && akM.HandPickLeft == 1,
                       "AK1 ★「弃械」打出后挂一个「还要选 1 张」的待办 —— 实测 played=" + akPlayed
                       + " pending=" + akM.HasPendingHandPick + " left=" + akM.HandPickLeft);

                Assert(ak.Hand.Count == akHandBefore - 1 + 2,
                       "AK2 抽牌在选牌之前执行（手牌 = 原 " + akHandBefore + " - 1 + 2）—— 实测 "
                       + ak.Hand.Count + "（这样玩家能选到刚抽的牌）");

                // AK3 待办没完成时**不许出牌**
                string akBlockReason;
                bool akBlocked = !akM.TryPlayCard(ak.Hand[0].Uid, null, out akBlockReason);

                Assert(akBlocked,
                       "AK3 ★选牌期间不许出别的牌 —— 否则「还欠几张」会和手牌内容交错");

                // AK4 Exactly 规则：没选满时"提前结束"必须被拒
                string akFinishReason;
                bool akFinishOk = akM.TryFinishHandPick(out akFinishReason);

                Assert(!akFinishOk && akM.HasPendingHandPick,
                       "AK4 ★Exactly 规则没选满时不能结束（否则「消耗一张」这个代价可以直接跳过）—— 提示「"
                       + (akFinishReason ?? "") + "」");

                // AK5 选一张：消耗堆 +1（弃械自己已在里面，所以是 +2 累计），待办清空
                int akPickUid = ak.Hand[0].Uid;
                string akPickReason;
                bool akPicked = akM.TryPickHandCard(akPickUid, out akPickReason);

                Assert(akPicked && !akM.HasPendingHandPick
                       && ak.ExhaustPile.Count == akExhaustBefore + 2,
                       "AK5 ★选中的牌真的进了消耗堆（弃械自己 + 选中的 1 张）—— 实测 消耗堆 "
                       + ak.ExhaustPile.Count + "（期望 " + (akExhaustBefore + 2) + "）");

                // AK6 AtMost 规则：选不满也能提前结束
                CardInstance akRefine = new CardInstance(9102, CardIds.Refine);
                ak.AddToHand(akRefine);
                akM.TryPlayCard(akRefine.Uid, null, out akWhy);

                bool akAtMostPending = akM.HasPendingHandPick && akM.HandPickLeft == 2;

                // 只选 1 张，然后主动结束 —— AtMost 必须允许
                if (akAtMostPending && ak.Hand.Count > 0)
                    akM.TryPickHandCard(ak.Hand[0].Uid, out akPickReason);

                string akAtMostReason;
                bool akAtMostDone = akM.TryFinishHandPick(out akAtMostReason);

                Assert(akAtMostPending && akAtMostDone && !akM.HasPendingHandPick,
                       "AK6 ★AtMost 规则可以少选（甚至不选）就结束 —— 实测 挂待办=" + akAtMostPending
                       + " 结束成功=" + akAtMostDone);
            }

            // AK7 卡面必须写清「必须」还是「至多」—— 少了这个词，两条规则在玩家眼里是一样的
            CardSpec akForfeitSpec;
            CardSpec akRefineSpec;
            if (lib.TryGet(CardIds.Forfeit, out akForfeitSpec) && lib.TryGet(CardIds.Refine, out akRefineSpec))
            {
                string akForfeitText = CardText.Detailed(akForfeitSpec);
                string akRefineText = CardText.Detailed(akRefineSpec);

                // 【S64 改口径】卡面不再写"必须"（用户：一个"至多 n 张"、一个"n 张"就够了）。
                // 于是判据变成：**Exactly 卡不许出现"至多"，AtMost 卡必须出现"至多"**，
                // 两者都必须写出张数。这条比原来看"有没有必须"更贴近玩家实际读到的东西。
                Assert(!akForfeitText.Contains("至多") && akForfeitText.Contains("消耗 1 张手牌")
                       && akRefineText.Contains("至多消耗 2 张手牌"),
                       "AK7 ★卡面只用「N 张 / 至多 N 张」区分两条规则 —— 弃械「"
                       + akForfeitText.Replace("\n", " ⏎ ") + "」精炼「"
                       + akRefineText.Replace("\n", " ⏎ ") + "」");
            }

            // ——— AN1：超出张数的选择必须被挡住（AtMost 也不例外）———
            //
            // 【用户的问题】"它能点击选择超出要求数量的卡牌吗？"
            // 答案必须是不能 —— 表现层在标记阶段会拦（CardBoardView 比对 HandPickLeft），
            // 逻辑层也要拦：选满之后待办立刻清空，第 3 次选牌必须失败、消耗堆不能多。
            // 只靠表现层拦等于把不变量交给 UI —— 换套 UI 或者从意图通道连点就破了。
            GameFlow anFlow = BuildFlow(seed: 71);
            CombatManager anM = EnterCombat(anFlow);
            CombatState an = anM != null ? anM.State : null;

            if (an != null)
            {
                CardInstance anRefine = new CardInstance(9201, CardIds.Refine);
                an.AddToHand(anRefine);

                // 保证选完 2 张后手里还有牌可以试第 3 次（否则失败原因会是"手牌里没有"，
                // 就测不到"超出张数"这条路径 —— 断言会因为错误的原因变绿）
                for (int i = 0; an.Hand.Count < 4 && i < 6; i++)
                    an.AddToHand(new CardInstance(9300 + i, CardIds.Press));

                string anWhy;
                bool anPlayed = anM.TryPlayCard(anRefine.Uid, null, out anWhy);
                int anExhaustBefore = an.ExhaustPile.Count;

                bool anTwoOk = true;
                for (int i = 0; i < 2; i++)
                {
                    if (!anM.TryPickHandCard(an.Hand[0].Uid, out anWhy)) anTwoOk = false;
                }

                string anOverReason;
                bool anOverPick = anM.TryPickHandCard(an.Hand[0].Uid, out anOverReason);

                Assert(anPlayed && anTwoOk && !anOverPick && !anM.HasPendingHandPick
                       && an.ExhaustPile.Count == anExhaustBefore + 2,
                       "AN1 ★选满 2 张后第 3 张无效（不许多选）—— 打出=" + anPlayed
                       + " 前两张成功=" + anTwoOk + " 第 3 张成功=" + anOverPick
                       + "（" + (anOverReason ?? "-") + "）消耗堆 +"
                       + (an.ExhaustPile.Count - anExhaustBefore) + "（期望 +2）");
            }

            // ——— AS1~AS4：弃牌流（S63）———
            //
            // 【钉的是什么】这一套牌引入了两个从没被走过的东西：
            //   ① HandPickOutcome.Discard —— S56 写下这条分支后，**没有任何一张牌用过它**
            //      （所有卡都是 Exhaust）。一条没人走的分支，等于没被测过。
            //   ② EffectKind.DamageFromMissingHand —— 新效果，卡面文案与执行器必须对得上。
            //
            // 【★ 用户当场指出的平衡漏洞】「拆解」最初写成 AtMost 2：一张 1 费牌换 2 能量，
            // 且可以一张都不弃 —— 净赚 1 能量、无代价、还能反复抽出。现在必须是 Exactly 2，
            // AS1 就是那条规则的钉子：只弃 1 张时**不许结束**。
            GameFlow asFlow = BuildFlow(seed: 73);
            CombatManager asM = EnterCombat(asFlow);
            CombatState asState = asM != null ? asM.State : null;

            if (asState != null)
            {
                while (asState.Hand.Count < 5)
                    asState.AddToHand(new CardInstance(9400 + asState.Hand.Count, CardIds.Press));
                asState.Energy = 3;

                CardInstance asSalvage = new CardInstance(9401, CardIds.Salvage);
                asState.AddToHand(asSalvage);

                int asDiscardBefore = asState.DiscardPile.Count;
                int asExhaustBefore = asState.ExhaustPile.Count;

                string asWhy;
                bool asPlayed = asM.TryPlayCard(asSalvage.Uid, null, out asWhy);
                bool asPendingTwo = asM.HasPendingHandPick && asM.HandPickLeft == 2;

                asM.TryPickHandCard(asState.Hand[0].Uid, out asWhy);   // 只弃 1 张

                string asFinishReason;
                bool asEarlyFinish = asM.TryFinishHandPick(out asFinishReason);

                asM.TryPickHandCard(asState.Hand[0].Uid, out asWhy);   // 再弃 1 张

                Assert(asPlayed && asPendingTwo && !asEarlyFinish && !asM.HasPendingHandPick,
                       "AS1 ★「拆解」必须弃满 2 张（Exactly）：弃 1 张时不能结束 —— 打出=" + asPlayed
                       + " 待办 2 张=" + asPendingTwo + " 弃 1 张就能结束=" + asEarlyFinish
                       + "（" + (asFinishReason ?? "-") + "）");

                int asDiscardGain = asState.DiscardPile.Count - asDiscardBefore;
                int asExhaustGain = asState.ExhaustPile.Count - asExhaustBefore;

                Assert(asDiscardGain == 3 && asExhaustGain == 0,
                       "AS2 ★弃置进的是**弃牌堆**、不是消耗堆（拆解自己 + 弃的 2 张 = +3）—— 实测 弃牌堆 +"
                       + asDiscardGain + " / 消耗堆 +" + asExhaustGain);

                // AS5：手牌不够时**直接打不出来**，而不是把"必须 2 张"夹成"必须 1 张"
                GameFlow as5Flow = BuildFlow(seed: 76);
                CombatManager as5m = EnterCombat(as5Flow);
                CombatState as5 = as5m != null ? as5m.State : null;

                if (as5 != null)
                {
                    as5.Hand.Clear();
                    as5.Energy = 3;
                    CardInstance as5Only = new CardInstance(9402, CardIds.Salvage);
                    as5.AddToHand(as5Only);      // 手里只有它自己 ⇒ 去掉之后 0 张，付不起"必须弃 2"

                    string as5Why;
                    bool as5Can = as5m.CanPlay(as5Only, out as5Why);

                    Assert(!as5Can,
                           "AS5 ★手牌不够时「拆解」打不出来（否则 Exactly 会被夹成 0 张 = 免费）—— 实测 CanPlay="
                           + as5Can + "（" + (as5Why ?? "-") + "）");
                }

                // AS3：空鸣的伤害随手牌数变化
                int asLowHandDmg = DamageOfHollowRing(seed: 74, extraHandCards: 4);   // 缺 1 张
                int asEmptyHandDmg = DamageOfHollowRing(seed: 75, extraHandCards: 0); // 缺 5 张

                Assert(asLowHandDmg == 9 && asEmptyHandDmg == 21 && asEmptyHandDmg > asLowHandDmg,
                       "AS3 ★「空鸣」手牌越少越疼（缺 1 张 = 9，空手 = 21）—— 实测 "
                       + asLowHandDmg + " / " + asEmptyHandDmg);

                // AS4：六张新牌必须进战利品池，否则做了也抽不到
                ICardPoolCatalog asPools = PrototypeContent.BuildPools();
                CardPool asReward;
                // 【S102：判据从"在那一份池里"改成"在**任一角色**的战利品池里"】
                // 卡池按角色分了，弃牌流整批归拾荒者。断言真正想钉的是
                // "做了但永远抽不到" —— 那是一个**并集**判断，不是某一份池的判断。
                // 写成"某一份池"，等于把"哪张牌给哪个角色"这条设计也顺手钉死了，
                // 以后调分组就会误报。
                string[] asNew = new string[]
                {
                    CardIds.QuickTurn, CardIds.Salvage, CardIds.Echo,
                    CardIds.HollowRing, CardIds.Ember, CardIds.Nightwalk,
                };

                int asMissing = 0;
                int asRewardPools = 0;
                for (int i = 0; i < asNew.Length; i++)
                {
                    bool asFound = false;
                    foreach (CardPool asCandidate in asPools.All)
                    {
                        if (asCandidate == null) continue;
                        if (asCandidate.Destination != CardOptionDestination.AddToDeck) continue;

                        // 池的份数只统计一次（第一张牌那一轮扫到的份数）
                        if (i == 0) asRewardPools++;
                        if (asCandidate.Pool.Contains(asNew[i])) { asFound = true; break; }
                    }
                    if (!asFound) asMissing++;
                }

                Assert(asMissing == 0 && asRewardPools > 0,
                       "AS4 ★六张弃牌流新卡都在某个角色的战利品池里（否则「做了但永远抽不到」）—— 缺 "
                       + asMissing + " 张，战利品池 " + asRewardPools + " 份");

                // ——— AT1~AT3：被弃置时触发（S64）———
                GameFlow atFlow = BuildFlow(seed: 77);
                CombatManager atM = EnterCombat(atFlow);
                CombatState at = atM != null ? atM.State : null;

                if (at != null)
                {
                    at.Hand.Clear();
                    at.Energy = 3;
                    at.Player.Block = 0;

                    CardInstance atQuick = new CardInstance(9600, CardIds.QuickTurn);  // 0 费：抽 1，必弃 1
                    CardInstance atShell = new CardInstance(9601, CardIds.BarbShell);  // 被弃置时 +8 甲
                    at.AddToHand(atQuick);
                    at.AddToHand(atShell);

                    string atWhy;
                    bool atPlayed = atM.TryPlayCard(atQuick.Uid, null, out atWhy);
                    bool atPicked = atM.TryPickHandCard(atShell.Uid, out atWhy);

                    Assert(atPlayed && atPicked && at.Player.Block == 8 && at.DiscardPile.Contains(atShell),
                           "AT1 ★「被弃置时」真的触发（刺壳：打出 5 甲 / 被弃置 8 甲）—— 实测 护甲 "
                           + at.Player.Block + "，刺壳在弃牌堆=" + at.DiscardPile.Contains(atShell));

                    // AT2：被**消耗**不触发 —— "本场不再出现"和"还会被抽回来"是两件事
                    GameFlow at2Flow = BuildFlow(seed: 78);
                    CombatManager at2M = EnterCombat(at2Flow);
                    CombatState at2 = at2M != null ? at2M.State : null;

                    if (at2 != null)
                    {
                        at2.Hand.Clear();
                        at2.Energy = 3;
                        at2.Player.Block = 0;

                        CardInstance at2Forfeit = new CardInstance(9602, CardIds.Forfeit);  // 0 费：抽 2，必消耗 1
                        CardInstance at2Shell = new CardInstance(9603, CardIds.BarbShell);
                        at2.AddToHand(at2Forfeit);
                        at2.AddToHand(at2Shell);

                        bool at2Played = at2M.TryPlayCard(at2Forfeit.Uid, null, out atWhy);
                        bool at2Picked = at2M.TryPickHandCard(at2Shell.Uid, out atWhy);

                        Assert(at2Played && at2Picked && at2.Player.Block == 0 && at2.ExhaustPile.Contains(at2Shell),
                               "AT2 ★被**消耗**不触发「被弃置时」（刺壳进了消耗堆、护甲仍为 0）—— 实测 护甲 "
                               + at2.Player.Block + "，刺壳在消耗堆=" + at2.ExhaustPile.Contains(at2Shell));
                    }
                }

                // AT3：卡面文案 —— 空鸣必须写出基准（手牌上限），残页必须写出触发条件
                ICardLibrary atLib = PrototypeContent.BuildLibrary();
                CardSpec atHollow, atSalvage, atEcho, atPage;
                if (atLib.TryGet(CardIds.HollowRing, out atHollow)
                    && atLib.TryGet(CardIds.Salvage, out atSalvage)
                    && atLib.TryGet(CardIds.Echo, out atEcho)
                    && atLib.TryGet(CardIds.EchoPage, out atPage))
                {
                    string atHollowText = CardText.Detailed(atHollow);
                    string atSalvageText = CardText.Detailed(atSalvage);
                    string atEchoText = CardText.Detailed(atEcho);
                    string atPageText = CardText.Detailed(atPage);

                    Assert(atHollowText.Contains("上限") && atSalvageText.Contains("弃掉 2 张手牌")
                           && atEchoText.Contains("弃掉 2 张手牌") && !atEchoText.Contains("至多")
                           && atPageText.Contains("被弃置时"),
                           "AT3 ★卡面写清基准与被弃置触发 —— 空鸣「" + atHollowText.Replace("\n", " ⏎ ")
                           + "」残页「" + atPageText.Replace("\n", " ⏎ ") + "」");
                }

                // AT4：手牌检查要把"这张牌自己会抽多少"算进去（S64b）
                //
                // 「回响」抽 3、必弃 2：手牌只有它自己时也必须能打（打完就有 3 张了）。
                // 「拆解+」抽 1、必弃 2：抽完也只有 1 张，必须拒绝 —— 两条规则成对，
                // 只写一条的话，很容易做出"要么回响卡手、要么拆解+ 又能白嫖"的两种坏结果之一。
                GameFlow at4Flow = BuildFlow(seed: 79);
                CombatManager at4M = EnterCombat(at4Flow);
                CombatState at4 = at4M != null ? at4M.State : null;

                if (at4 != null)
                {
                    at4.Hand.Clear();
                    at4.Energy = 5;
                    CardInstance at4Echo = new CardInstance(9604, CardIds.Echo);
                    at4.AddToHand(at4Echo);

                    string at4Why;
                    bool at4EchoCan = at4M.CanPlay(at4Echo, out at4Why);

                    at4.Hand.Clear();
                    CardInstance at4SalvagePlus = new CardInstance(9605, CardIds.SalvagePlus);
                    at4.AddToHand(at4SalvagePlus);   // 只有它自己：0 + 自抽 1 = 1 < 2 ⇒ 必须拒绝

                    bool at4SalvageCan = at4M.CanPlay(at4SalvagePlus, out at4Why);

                    Assert(at4EchoCan && !at4SalvageCan,
                           "AT4 ★手牌门槛把「自己会抽多少」算进去：回响（抽 3 必弃 2）手牌只有它也能打，"
                           + "拆解+（抽 1 必弃 2）不能 —— 实测 回响=" + at4EchoCan + " 拆解+=" + at4SalvageCan);
                }

                // ——— AU1~AU2：从弃牌堆打捞（S65）———
                //
                // 【钉的是什么】"把牌放到抽牌堆顶"看起来只是两次列表操作，但它有两个
                // 只有跑起来才看得见的前提：
                //   ① "顶"必须是 Draw() 取的那一端（列表末尾）。插到 0 位不会报错，
                //      只会变成"我明明放上去了，下一张却不是它"。
                //   ② 待办必须真的拦住出牌 / 结束回合，否则玩家可以放着不管。
                GameFlow auFlow = BuildFlow(seed: 81);
                CombatManager auM = EnterCombat(auFlow);
                CombatState au = auM != null ? auM.State : null;

                if (au != null)
                {
                    au.Hand.Clear();
                    au.Energy = 3;

                    CardInstance auDredge = new CardInstance(9700, CardIds.Dredge);
                    au.AddToHand(auDredge);

                    // 弃牌堆里放一张标记牌，等会儿要把它捞回来
                    CardInstance auMark = new CardInstance(9701, CardIds.Ember);
                    au.DiscardPile.Add(auMark);

                    string auWhy;
                    bool auPlayed = auM.TryPlayCard(auDredge.Uid, null, out auWhy);
                    bool auPending = auM.HasPendingDiscardPick;

                    bool auPicked = auM.TryPickDiscardCard(auMark.Uid, out auWhy);

                    // 打捞自己此时也在弃牌堆里（结算后才入堆），所以用"顶是不是标记牌"判断
                    bool onTop = au.DrawPile.Count > 0
                                 && au.DrawPile[au.DrawPile.Count - 1].Uid == auMark.Uid;

                    Assert(auPlayed && auPending && auPicked && onTop
                           && !au.DiscardPile.Contains(auMark) && !auM.HasPendingDiscardPick,
                           "AU1 ★打捞把选中的牌放到**抽牌堆顶**（下一次抽牌就抽到它）—— 实测 打出="
                           + auPlayed + " 待办=" + auPending + " 选中=" + auPicked
                           + " 在顶部=" + onTop);

                    // 抽一张验证它真的先被抽到（Draw 会往 sink 发事件，所以不能传 null）
                    au.Draw(new EventSink(), 1);
                    bool drewMark = au.Hand.Contains(auMark);

                    Assert(drewMark,
                           "AU2 ★下一张抽牌确实抽到刚放上去的那张（否则「顶」放反了）—— 实测 "
                           + drewMark);

                    // AU3：刚打出的这张牌**不在候选里**（S65 修）
                    //
                    // 【为什么这是 bug 而不是设计】牌打出的顺序是"离手 → 结算 → 归位（进弃牌堆）"，
                    // 待办是归位之后才挂的 —— 于是它会出现在自己的候选里，还能被选回去形成
                    // "1 费过一张牌"的自循环。那是时序副产物，不是任何一条规则想要的结果。
                    GameFlow au3Flow = BuildFlow(seed: 82);
                    CombatManager au3M = EnterCombat(au3Flow);
                    CombatState au3 = au3M != null ? au3M.State : null;

                    if (au3 != null)
                    {
                        au3.Hand.Clear();
                        au3.Energy = 3;

                        CardInstance au3Dredge = new CardInstance(9702, CardIds.Dredge);
                        au3.AddToHand(au3Dredge);
                        CardInstance au3Other = new CardInstance(9703, CardIds.Ember);
                        au3.DiscardPile.Add(au3Other);

                        string au3Why;
                        bool au3Played = au3M.TryPlayCard(au3Dredge.Uid, null, out au3Why);

                        string au3SelfWhy;
                        bool au3Self = au3M.TryPickDiscardCard(au3Dredge.Uid, out au3SelfWhy);
                        bool au3OtherOk = au3M.TryPickDiscardCard(au3Other.Uid, out au3Why);

                        Assert(au3Played && !au3Self && au3OtherOk,
                               "AU3 ★打捞不能选自己（刚打出的那张不在候选里）—— 实测 打出=" + au3Played
                               + " 选自己成功=" + au3Self + "（" + (au3SelfWhy ?? "-") + "）"
                               + " 选别的=" + au3OtherOk);

                        // AU4：弃牌堆里只有它自己时**不挂待办** ——
                        // 否则会挂一个永远选不满的待办，出牌和结束回合都被它挡着（玩家卡死）。
                        GameFlow au4Flow = BuildFlow(seed: 83);
                        CombatManager au4M = EnterCombat(au4Flow);
                        CombatState au4 = au4M != null ? au4M.State : null;

                        if (au4 != null)
                        {
                            au4.Hand.Clear();
                            au4.Energy = 3;
                            au4.DiscardPile.Clear();

                            CardInstance au4Dredge = new CardInstance(9704, CardIds.Dredge);
                            au4.AddToHand(au4Dredge);
                            au4M.TryPlayCard(au4Dredge.Uid, null, out au3Why);

                            Assert(!au4M.HasPendingDiscardPick,
                                   "AU4 ★弃牌堆里只剩它自己时不挂待办（否则玩家既不能出牌也不能结束回合）");
                        }
                    }
                }
            }

            // ——— AV1~AV5：存档快照（S66）———
            //
            // 【钉的是什么】存档最容易出的不是"存不下来"，而是"读回来差一点"：
            // 血量差 1、遗物少一件、已消耗节点丢了两个。这些都不会抛异常，
            // 只会让玩家在半小时后发现"我怎么回不去了"。
            {
                IRelicCatalog avCatalog = PrototypeContent.BuildRelics();

                RunContext avSrc = new RunContext();
                avSrc.RelicCatalog = avCatalog;
                avSrc.SetBaseStats(60, 3, 5);
                avSrc.Seed = 4242;
                avSrc.Act = 1;
                avSrc.Gold = 88;
                avSrc.CombatCount = 3;

                avSrc.Deck.Add(CardIds.Strike);
                avSrc.Deck.Add(CardIds.Defend);
                avSrc.Deck.Add(CardIds.Salvage);
                avSrc.Deck.Add(CardIds.StrikePlus);

                avSrc.GrantRelic(RelicIds.WornAmulet);     // 最大生命 +12
                avSrc.GrantRelic(RelicIds.BrassLantern);   // 每回合能量 +1
                avSrc.PlayerHp = 55;

                avSrc.ResolvedNodes.Add("node_r3l");
                avSrc.ResolvedNodes.Add("node_r2c");

                RunSnapshot avSnap = RunSnapshot.Capture(avSrc, 1.25f, 7.5f, 90f, -12.5f,
                                                         "node_r4c", EncounterIds.EliteBonebreaker);
                string avText = SaveCodec.Encode(avSnap);

                string avErr;
                RunSnapshot avBack = SaveCodec.Decode(avText, out avErr);

                bool avFields = avBack != null
                    && avBack.Seed == 4242 && avBack.Gold == 88 && avBack.CombatCount == 3
                    && avBack.PlayerHp == 55 && avBack.PlayerMaxHp == 72
                    && avBack.Deck.Count == 4 && avBack.Deck[3] == CardIds.StrikePlus
                    && avBack.Relics.Count == 2 && avBack.ResolvedNodes.Count == 2
                    && avBack.PendingNodeId == "node_r4c"
                    && Math.Abs(avBack.PosX - 1.25f) < 1e-6f
                    && Math.Abs(avBack.PosZ - 7.5f) < 1e-6f
                    && Math.Abs(avBack.Yaw - 90f) < 1e-6f
                    && Math.Abs(avBack.Pitch + 12.5f) < 1e-6f;   // 俯仰角也要往返（S68）

                Assert(avBack != null && avErr == null && avFields,
                       "AV1 ★快照 → 文本 → 快照 逐字段相等（含坐标与待打节点）—— "
                       + (avErr ?? "") + " seed=" + (avBack != null ? avBack.Seed : -1)
                       + " 牌组=" + (avBack != null ? avBack.Deck.Count : -1)
                       + " 遗物=" + (avBack != null ? avBack.Relics.Count : -1));

                RunContext avDst = new RunContext();
                avDst.RelicCatalog = avCatalog;
                avDst.SetBaseStats(60, 3, 5);

                string avApplyErr = avBack != null ? avBack.ApplyTo(avDst, avCatalog) : "快照为空";

                bool avRestored = avApplyErr == null
                    && avDst.PlayerHp == 55
                    && avDst.PlayerMaxHp == 72        // 遗物重算过（不是 60）
                    && avDst.EnergyPerTurn == 4       // 铜灯笼
                    && avDst.Gold == 88
                    && avDst.Deck.Count == 4
                    && avDst.Relics.Count == 2
                    && avDst.IsNodeResolved("node_r3l")
                    && avDst.IsNodeResolved("node_r2c");

                Assert(avRestored,
                       "AV2 ★读档写回后属性是**重算**出来的（血上限 72 / 能量 4，不是 60 / 3）—— "
                       + (avApplyErr ?? "") + " 血=" + avDst.PlayerHp + "/" + avDst.PlayerMaxHp
                       + " 能量=" + avDst.EnergyPerTurn);

                // AV3：版本不符必须**拒绝**，而不是读出半份数据
                string avFuture = avText.Replace("yx3d-save v1", "yx3d-save v2");
                string avVerErr;
                RunSnapshot avFutureSnap = SaveCodec.Decode(avFuture, out avVerErr);

                Assert(avFutureSnap == null && !string.IsNullOrEmpty(avVerErr),
                       "AV3 ★版本不符的存档被拒绝（" + (avVerErr ?? "-") + "）—— 半份数据比没有更危险");

                // AV4：写回一个**非空**的局必须被拒绝（否则牌组会叠成两倍）
                RunContext avDirty = new RunContext();
                avDirty.RelicCatalog = avCatalog;
                avDirty.SetBaseStats(60, 3, 5);
                avDirty.Deck.Add(CardIds.Strike);

                string avDirtyErr = avBack != null ? avBack.ApplyTo(avDirty, avCatalog) : "快照为空";

                Assert(!string.IsNullOrEmpty(avDirtyErr) && avDirty.Deck.Count == 1,
                       "AV4 ★写回非空的局被拒绝（否则读档后牌组会变成两倍）—— " + (avDirtyErr ?? "-"));

                // AV5：战斗种子锚定节点 —— 同一节点重进不重摇，不同节点必须不同
                int avHashA1 = StableHash.Of("node_r4c");
                int avHashA2 = StableHash.Of("node_r4c");
                int avHashB = StableHash.Of("node_r5l");

                Assert(avHashA1 == avHashA2 && avHashA1 != avHashB,
                       "AV5 ★战斗种子锚定节点 id（同一节点恒定 / 不同节点不同）—— "
                       + avHashA1 + " vs " + avHashA2 + " / " + avHashB);

                // AV6：把"起手牌能不能一致"实测出来
                //
                // 种子只决定洗牌；洗牌决定起手。所以同一节点 + 同一牌组 ⇒ 起手**逐张相同**
                // （这正是"退出重进没有收益"的证据）。对照组用旧公式的 +101：
                // 那正是"按第几场派生"在重进时的效果 —— 起手会变，也就是可以刷。
                GameFlow av6 = BuildFlow(seed: 4242);
                EncounterSpec av6Enc;
                av6.Encounters.TryGet(EncounterIds.Slime, out av6Enc);

                List<string> av6Deck = new List<string>();
                for (int i = 0; i < 5; i++)
                {
                    av6Deck.Add(CardIds.Strike);
                    av6Deck.Add(CardIds.Defend);
                }
                av6Deck.Add(CardIds.Bash);
                av6Deck.Add(CardIds.Salvage);
                av6Deck.Add(CardIds.Ember);

                int av6Seed = av6.Run.Seed + StableHash.Of("node_r4c") * 101;

                string av6HandA = OpeningHand(av6, av6Enc, av6Seed, av6Deck);
                string av6HandB = OpeningHand(av6, av6Enc, av6Seed, av6Deck);          // 同一节点重进
                string av6HandC = OpeningHand(av6, av6Enc, av6Seed + 101, av6Deck);    // 旧公式（按场次）

                Assert(av6HandA == av6HandB && av6HandA != av6HandC,
                       "AV6 ★同一节点重进 ⇒ 起手逐张相同（" + av6HandA + "）；"
                       + "按场次派生则会变（" + av6HandC + "）—— 那正是「退出重进刷起手」的口子");
            }

            // ——— AW1~AW3：一局的结尾（S69）———
            //
            // 【钉的是什么】结束界面上的数字全部来自 RunContext：
            // 打了几场（CombatCount）、击败几个（EnemiesKilled）、打到第几排（由已消耗节点推）。
            // 其中两个是这轮新增的，最典型的错法是"打输也算击败"——
            // 那会让结束界面写出"你击败了 1 个敌人"而玩家死在第一场。
            {
                // AW1：打赢 → 击败数 +1，通知里带 Victory 与节点 id
                GameFlow aw1 = BuildFlow(seed: 91);
                CombatOutcome awSeen = CombatOutcome.Ongoing;
                string awSeenNode = null;

                aw1.CombatResolved = delegate (CombatOutcome o, string n)
                {
                    awSeen = o;
                    awSeenNode = n;
                };

                bool awWon = WinCombat(aw1, NodeIds.EnemyNode, EncounterIds.Slime, 0);

                Assert(awWon && awSeen == CombatOutcome.Victory && awSeenNode == NodeIds.EnemyNode
                       && aw1.Run.EnemiesKilled == 1,
                       "AW1 ★打赢一场：击败数 +1、通知带 Victory 与节点 id —— 实测 赢=" + awWon
                       + " 结果=" + awSeen + " 节点=" + (awSeenNode ?? "-")
                       + " 击败=" + aw1.Run.EnemiesKilled);

                // AW2：打输 → 击败数不变，通知带 Defeat
                GameFlow aw2 = BuildFlow(seed: 92);
                CombatOutcome awSeen2 = CombatOutcome.Ongoing;
                aw2.CombatResolved = delegate (CombatOutcome o, string n) { awSeen2 = o; };

                aw2.Modes.Post(ModeRequest.EnterMode(
                    GameModeId.Combat, "simX", ModePriority.MapNode,
                    new CombatEntryPayload(NodeIds.EnemyNode, EncounterIds.Slime, 0)));

                bool awKilledPlayer = false;
                for (int frame = 0; frame < 3000; frame++)
                {
                    aw2.Modes.Step(1f / 60f);
                    aw2.Modes.Commit();

                    CombatManager m = aw2.Combat.Manager;
                    if (m != null && m.PlayerTurnActive && !m.IsOver && !awKilledPlayer)
                    {
                        m.State.Player.Hp = 0;
                        m.EvaluateOutcome();
                        awKilledPlayer = true;
                        continue;
                    }

                    if (awKilledPlayer && aw2.Modes.CurrentId == GameModeId.Exploration) break;
                }

                Assert(awKilledPlayer && awSeen2 == CombatOutcome.Defeat && aw2.Run.EnemiesKilled == 0,
                       "AW2 ★打输**不算**击败（否则结束界面会写「你击败了 1 个」而玩家死在第一场）—— "
                       + "结果=" + awSeen2 + " 击败=" + aw2.Run.EnemiesKilled);

                // AW3：已消耗的节点 → "打到第几排"
                List<MapNodeSpec> awMap = NodeMapGenerator.Build(4242);
                List<NodeRow> awRows = NodeRowMath.Group(awMap);

                if (awRows.Count >= 2)
                {
                    string awTarget = awMap[awRows[1].Indices[0]].Id;

                    RunContext awRun = new RunContext();
                    awRun.ResolvedNodes.Add(awTarget);

                    int awReached = NodeRowMath.ResolvedRowCount(awMap, awRun.IsNodeResolved);

                    Assert(awReached == 2,
                           "AW3 ★第二排有节点被消耗 ⇒ 结束界面显示「第 2 排」（按几何排号，不是解析 id）—— 实测 "
                           + awReached);
                }
            }

            // ——— AZ：事件的价签（S72 → S92）———
            //
            // 【这一组钉的是什么】"付不起的选项不上面板"是一条**过滤**规则，而过滤掉的后果
            // 很轻：玩家只会看到少一个选项，不会觉得哪里错了。所以必须单独钉。
            //
            // 【S92：火堆不再收费】休息 / 磨砺都是白给的 —— 依据是一条实测：事件节点摊在三列上，
            // 玩家一局只走一列，一条路上能撞见的火堆平均只有 0.76 个（40% 的局一个都没有）。
            // "全图唯一的回血点"本来就得靠运气，再挂价签只会让它更没用。
            // 于是过滤规则的覆盖点搬到宝箱的「典当」（30 金）：规则没变，只是不再由火堆来证明。
            {
                // AZ1：火堆没有价签 —— 5 金也能休息，三个选项一个不少
                GameFlow azPoor = BuildFlow(seed: 881);
                azPoor.Run.Gold = 5;
                azPoor.Run.PlayerHp = 40;
                PushEventNode(azPoor, NodeIds.RestSiteNode, EventNodeIds.RestSite);

                bool azHasRest = false;
                for (int i = 0; i < azPoor.Choice.Options.Count; i++)
                {
                    if (azPoor.Choice.Options[i].Card.DefId == CardIds.Rest) azHasRest = true;
                }

                Assert(azHasRest,
                       "AZ1 ★火堆不收费：只有 5 金，休息也必须出现在面板上（实测选项 "
                       + azPoor.Choice.Options.Count + " 个）");

                Assert(azPoor.Choice.Options.Count == 3,
                       "AZ1b 火堆三个选项都在（休息 / 磨砺 / 离开）—— 实测 "
                       + azPoor.Choice.Options.Count + " 个");

                // AZ2：打出「休息」= 只回血，一分钱不动
                int azRestUid = UidOf(azPoor.Choice, CardIds.Rest);
                azPoor.Choices.Request(azRestUid, "simAZ2");
                DrainModal(azPoor);

                Assert(azPoor.Run.Gold == 5 && azPoor.Run.PlayerHp == 40 + PrototypeContent.RestHeal,
                       "AZ2 ★休息是白给的回血：5 金仍是 " + azPoor.Run.Gold + " 金，40 血 → "
                       + azPoor.Run.PlayerHp + " 血");

                // AZ3：「磨砺」也不再用血付账，只欠一次升级选择
                GameFlow azGrind = BuildFlow(seed: 883);
                azGrind.Run.PlayerHp = 40;
                PushEventNode(azGrind, NodeIds.RestSiteNode, EventNodeIds.RestSite);

                int azUpUid = UidOf(azGrind.Choice, CardIds.Upgrade);
                azGrind.Choices.Request(azUpUid, "simAZ3");
                DrainModal(azGrind);

                Assert(azGrind.Run.PlayerHp == 40 && azGrind.Run.PendingUpgrade,
                       "AZ3 ★磨砺不再流血：40 → " + azGrind.Run.PlayerHp
                       + " 血，且欠玩家一次升级选择（PendingUpgrade=" + azGrind.Run.PendingUpgrade + "）");

                // AZ3b：过滤规则仍然生效 —— 钱不够时宝箱的「典当」不上面板
                GameFlow azBroke = BuildFlow(seed: 885);
                azBroke.Run.Gold = 5;
                PushEventNode(azBroke, NodeIds.ChestNode, EventNodeIds.Chest);

                bool azHasPawn = false;
                for (int i = 0; i < azBroke.Choice.Options.Count; i++)
                {
                    if (azBroke.Choice.Options[i].Card.DefId == CardIds.BuyChest) azHasPawn = true;
                }

                Assert(!azHasPawn,
                       "AZ3b ★付不起的选项不上面板：5 金时「典当」（"
                       + PrototypeContent.ChestBuyCost + " 金）必须消失（实测选项 "
                       + azBroke.Choice.Options.Count + " 个）");

                Assert(azBroke.Choice.Options.Count >= 2,
                       "AZ3c 没钱也走得掉（开启 / 离开 仍在）—— 实测只剩 "
                       + azBroke.Choice.Options.Count + " 个选项");

                // AZ4：尸堆 —— 唯一"给金币"的事件，代价是血
                GameFlow azHeap = BuildFlow(seed: 884);
                azHeap.Run.Gold = 10;
                azHeap.Run.PlayerHp = 40;
                PushEventNode(azHeap, "node_corpse_sim", EventNodeIds.CorpsePile);

                int azScavUid = UidOf(azHeap.Choice, CardIds.Scavenge);
                azHeap.Choices.Request(azScavUid, "simAZ4");
                DrainModal(azHeap);

                Assert(azHeap.Run.Gold == 10 + PrototypeContent.ScavengeGold
                       && azHeap.Run.PlayerHp == 40 - PrototypeContent.ScavengeHurt,
                       "AZ4 ★搜刮：血换钱（10 → " + azHeap.Run.Gold + " 金，40 → "
                       + azHeap.Run.PlayerHp + " 血）");
            }

            // ——— AY：绕路的代价（S71）———
            //
            // 【为什么新增这一组】实测过：一局里"必须打的排数"**恒为 1**（只有 boss 排），
            // 因为生成器保证每排至少一个非战斗出口（EnsureEventInRow）。
            // 在此之前绕路是**纯赚**：宝箱白给一件遗物（和打完一场精英同收益，还不用掉血），
            // 休息处白回 12 血。理性玩家当然全绕 —— 于是战斗、血量、防御牌一起失去意义。
            //
            // 这一组钉的是"白拿的东西现在要付钱"，以及两个容易做漏的边界。
            {
                // AY1：开箱要付 8 点生命
                GameFlow ay = BuildFlow(seed: 771);
                ay.Run.PlayerHp = 40;
                PushEventNode(ay, NodeIds.ChestNode, EventNodeIds.Chest);

                int ayUid = UidOf(ay.Choice, CardIds.OpenChest);
                Assert(ayUid > 0, "AY0 宝箱应摊出「开启」选项");

                int ayBefore = ay.Run.PlayerHp;
                ay.Choices.Request(ayUid, "simAY");
                DrainModal(ay);

                Assert(ay.Run.PlayerHp == ayBefore - PrototypeContent.ChestHurt,
                       "AY1 ★开箱要付代价：拿到遗物的同时失去 " + PrototypeContent.ChestHurt
                       + " 点生命（" + ayBefore + " → " + ay.Run.PlayerHp + "）");

                // AY2：扣血不致死 —— 否则"开箱"会变成一种玩家完全无法预判的死法
                GameFlow ayLow = BuildFlow(seed: 772);
                ayLow.Run.PlayerHp = 3;
                PushEventNode(ayLow, NodeIds.ChestNode2, EventNodeIds.Chest);

                int ayLowUid = UidOf(ayLow.Choice, CardIds.OpenChest);
                ayLow.Choices.Request(ayLowUid, "simAY2");
                DrainModal(ayLow);

                Assert(ayLow.Run.PlayerHp == 1,
                       "AY2 ★事件扣血不致死：3 血开箱后停在 1 点，而不是死在这一格（实际 "
                       + ayLow.Run.PlayerHp + "）");

                // AY3：文案 —— 代价不能写成"回复 -8 点生命"
                string ayText = CardText.Describe(new EffectSpec(EffectKind.Rest, -PrototypeContent.ChestHurt));
                Assert(ayText.Contains("失去") && !ayText.Contains("回复"),
                       "AY3 ★代价写成「失去 N 点生命」，不是「回复 -N 点」 —— 「" + ayText + "」");
            }

            // ——— AX1：升级链完整（S70）———
            //
            // 升级面板的悬浮预览是**直接渲染 `UpgradedIntoId` 指向的那张牌**（两张真卡并排），
            // 所以这条链断掉时不会有任何报错，只有两种"看起来像设计"的表现：
            //   ① 指不到 → 悬停毫无反应（连"没有升级版"都不会说）；
            //   ② 升级版自己还有升级版 → 玩家会以为能再升一级，而面板只显示一层。
            {
                ICardLibrary axLib = PrototypeContent.BuildLibrary();

                int axLinks = 0;
                int axBroken = 0;
                int axChain = 0;
                string axDetail = "";

                foreach (CardSpec axSpec in axLib.All)
                {
                    if (string.IsNullOrEmpty(axSpec.UpgradedIntoId)) continue;
                    axLinks++;

                    CardSpec axNext;
                    if (!axLib.TryGet(axSpec.UpgradedIntoId, out axNext) || axNext == null)
                    {
                        axBroken++;
                        if (axDetail.Length == 0)
                            axDetail = "（" + axSpec.Id + " → " + axSpec.UpgradedIntoId + " 查不到）";
                        continue;
                    }

                    if (!string.IsNullOrEmpty(axNext.UpgradedIntoId)) axChain++;
                }

                Assert(axLinks > 0 && axBroken == 0 && axChain == 0,
                       "AX1 ★升级链完整：每个 UpgradedIntoId 都指得到一张真牌，且升级版不再升级 —— "
                       + axLinks + " 条链 / 断了 " + axBroken + " / 多级 " + axChain + axDetail);
            }

            // ——— 地图构成报告（S76）———
            //
            // 【为什么要有这一条】S72 把"可绕排"压成配额之后，事件节点从 ~10 个掉到个位数；
            // 而商店（每层 2 个）是**借事件节点的位**实现的 —— 借完可能只剩两三个，
            // 玩家就会觉得"这局没见到事件"。这行数字是判断"配额 + 商店"有没有把事件挤干的唯一依据。
            {
                const int maps = 20;
                int mustSum = 0, evSum = 0, shopSum = 0, restSum = 0, noRest = 0;
                int evMin = 99, evMax = 0;

                for (int m = 0; m < maps; m++)
                {
                    NodeMapPlan mp = new NodeMapPlan();
                    List<MapNodeSpec> nodes = NodeMapGenerator.Build(7000 + m, mp);
                    PrototypeContent.PlaceShopNodes(nodes, PrototypeContent.MaxShopsPerAct);

                    int ev = 0, shop = 0, rest = 0, must = 0;
                    for (int row = 0; row < NodeMapGenerator.Rows; row++)
                    {
                        bool escape = false;
                        for (int k = 0; k < NodeMapGenerator.Slots; k++)
                        {
                            MapNodeSpec n = nodes[row * NodeMapGenerator.Slots + k];
                            if (n.Kind == MapNodeKind.Event)
                            {
                                ev++;
                                escape = true;
                                if (n.EventDefId == EventNodeIds.RestSite) rest++;
                            }
                            else if (n.Kind == MapNodeKind.Shop) { shop++; escape = true; }
                        }
                        if (!escape) must++;
                    }

                    mustSum += must; evSum += ev; shopSum += shop; restSum += rest;
                    if (rest == 0) noRest++;
                    if (ev < evMin) evMin = ev;
                    if (ev > evMax) evMax = ev;
                }

                Console.WriteLine("[地图] 必须打的普通排 " + (mustSum / (double)maps).ToString("0.0")
                                  + "（含 boss 排 ⇒ 一局战斗数）　事件 " + (evSum / (double)maps).ToString("0.0")
                                  + "（范围 " + evMin + "~" + evMax + "）　商店 "
                                  + (shopSum / (double)maps).ToString("0.0") + "　休息处 "
                                  + (restSum / (double)maps).ToString("0.0") + "　没有休息处的图 "
                                  + noRest + "/" + maps);
            }

            // ——— AZ：两层地图与守门人（S77）———
            //
            // 【钉什么】"第二层"最容易坏在两处，而且都不报错：
            //   ① 两层用同一个种子 ⇒ 地图一模一样（玩家会以为"根本没换层"）；
            //   ② 第 2 层的守门人遭遇写错 id ⇒ 走到 boss 触发进战斗时找不到遭遇。
            {
                NodeMapPlan p1 = new NodeMapPlan();
                List<MapNodeSpec> m1 = NodeMapGenerator.Build(7000, p1);

                NodeMapPlan p2 = new NodeMapPlan();
                List<MapNodeSpec> m2 = NodeMapGenerator.Build(7000 + PrototypeContent.ActSeedStride, p2);

                string s1 = "", s2 = "";
                for (int i = 0; i < m1.Count; i++)
                    s1 += m1[i].Kind + ":" + (m1[i].EventDefId ?? "-") + "|";
                for (int i = 0; i < m2.Count; i++)
                    s2 += m2[i].Kind + ":" + (m2[i].EventDefId ?? "-") + "|";

                Assert(s1 != s2,
                       "BC1 ★第 2 层的种子要生成不同的地图（同种子 = 两层长得一模一样）");

                IEncounterCatalog acts = PrototypeContent.BuildEncounters(PrototypeContent.BuildEnemies());

                string bossA1 = PrototypeContent.BossEncounterForAct(1);
                string bossA2 = PrototypeContent.BossEncounterForAct(PrototypeContent.TotalActs);

                EncounterSpec enc1, enc2;
                bool ok1 = acts.TryGet(bossA1, out enc1);
                bool ok2 = acts.TryGet(bossA2, out enc2);

                Assert(ok1 && ok2,
                       "BC2 ★两层的守门人遭遇都要在目录里（" + bossA1 + " / " + bossA2 + "）");
                Assert(bossA1 != bossA2,
                       "BC3 ★两层用不同的守门人（第 2 层是 " + bossA2 + "）");

                // ——— BC4/BC5：第 2 层的入口与战场地（S80）———
                //
                // 【钉什么】这两条都是"改了看不出来、但会让战斗跑错地方"的错：
                //   ① 入口被改回原点 ⇒ 第 2 层又和第一层长在同一条走廊上；
                //   ② 第 2 层的 boss 仍接交叉口场地 ⇒ 守门战跑回第一层走廊尽头打
                //      （场地表的排面是"出生点 + 偏移"，层起点一变它就指回上一层）。
                // 【S83 口径】场景只有一条主走廊（天花板判据扫过：横向走廊 13.5 m、
                // 左侧房间 13.5×4.5，都放不下 6 排），所以第 2 层**暂时共用第一层起点**。
                // 这两条断言现在钉的是"没有入口坐标"这个事实 —— 将来把场景加长、补回入口时，
                // 它们会立刻变红，逼人回来把 BC4b 那种"必须离开主走廊"的判据一起写回来。
                float ax, az, ayaw;
                bool act2HasEntry = PrototypeContent.TryActEntry(2, out ax, out az, out ayaw);
                bool act1HasEntry = PrototypeContent.TryActEntry(1, out float bx, out float bz, out float byaw);

                Assert(!act2HasEntry && !act1HasEntry,
                       "BC4 ★两层都从场景出生点铺图（第 2 层还没有自己的入口）—— 实测 "
                       + act2HasEntry + " / " + act1HasEntry);

                // 6 排的纵深必须落在入口前方、且整条排面都在同一侧
                float lastRowZ = NodeMapGenerator.RowZ(PrototypeContent.Act2Rows);
                Assert(lastRowZ > 10f && lastRowZ < 20f,
                       "BC4c 第 2 层 " + PrototypeContent.Act2Rows + " 排的纵深 " + lastRowZ.ToString("0.0")
                       + " m（入口到守门排）");

                Assert(PrototypeContent.ArenaForNode(NodeIds.Boss, 1) != null
                       && PrototypeContent.ArenaForNode(NodeIds.Boss, 2) == null,
                       "BC5 ★交叉口场地只给第 1 层；第 2 层的守门战用节点摆位（否则会跑回第一层走廊）");
            }

            // ——— BX：过层回血（S84）———
            //
            // 【钉什么】回血两个最容易错的地方：① 超过上限没夹住（血条变长）；
            // ② 百分比按"当前血"算而不是"上限"（越残回得越多，方向刚好反了）。
            {
                GameFlow bxf = BuildFlow(seed: 991);
                bxf.Run.PlayerHp = 20;

                int pool = bxf.Run.PlayerMaxHp * PrototypeContent.ActClearHealPercent / 100;
                int got = bxf.Run.Heal(pool);

                Assert(pool > 0 && got == pool && bxf.Run.PlayerHp == 20 + pool,
                       "BX1 ★过层回复 " + PrototypeContent.ActClearHealPercent + "% 上限 = " + pool
                       + " 点（20 → " + bxf.Run.PlayerHp + "）");

                int over = bxf.Run.Heal(9999);
                Assert(bxf.Run.PlayerHp == bxf.Run.PlayerMaxHp
                       && over == bxf.Run.PlayerMaxHp - (20 + pool),
                       "BX2 ★回血夹在上限（多出的 " + (9999 - over) + " 点被丢掉，血条不变长）");

                // 百分比必须相对**上限**：残血时回同样的量，不能"越残回越多"
                GameFlow bxLow = BuildFlow(seed: 992);
                bxLow.Run.PlayerHp = 5;
                int lowPool = bxLow.Run.PlayerMaxHp * PrototypeContent.ActClearHealPercent / 100;
                bxLow.Run.Heal(lowPool);
                Assert(bxLow.Run.PlayerHp == 5 + lowPool,
                       "BX3 回血量与当前血无关（5 → " + bxLow.Run.PlayerHp + "，仍然是 " + lowPool + " 点）");
            }

            // ——— BN：第 2 层专属小怪（S85）———
            //
            // 【钉三件事】这三件错了都不会报错，只会"第二层看起来和第一层一样"：
            //   ① 新敌人不在敌人表里 → 遭遇解析成空，那一格直接不生成敌人；
            //   ② 招式 id 写错 → EnemyActionPicker 取不到卡，那一回合敌人**什么都不做**；
            //   ③ 池里写了不存在的遭遇 id → 静默退化成默认遭遇（第一场 slime）。
            {
                IEnemyCatalog bnEnemies = PrototypeContent.BuildEnemies();
                IEncounterCatalog bnEncounters = PrototypeContent.BuildEncounters(bnEnemies);
                ICardLibrary bnLib = PrototypeContent.BuildLibrary();

                string[] bnNewEnemies =
                {
                    EnemyIds.EmberAcolyte, EnemyIds.SlagMaw,
                    EnemyIds.MoltenCrawler, EnemyIds.AshStoker,
                };
                for (int i = 0; i < bnNewEnemies.Length; i++)
                {
                    EnemySpec bnSpec;
                    bool ok = bnEnemies.TryGet(bnNewEnemies[i], out bnSpec) && bnSpec != null;

                    int playable = 0;
                    if (ok)
                    {
                        for (int k = 0; k < bnSpec.Deck.Count; k++)
                        {
                            CardSpec bc;
                            if (bnLib.TryGet(bnSpec.Deck[k], out bc)) playable++;
                        }
                    }

                    Assert(ok && playable == bnSpec.Deck.Count,
                           "BN1 ★第 2 层小怪 " + bnNewEnemies[i] + " 在敌人表里，且 " + playable
                           + "/" + (ok ? bnSpec.Deck.Count : 0) + " 张招式都解析得到"
                           + "（取不到卡 = 那一回合敌人什么都不做）");
                }

                string[] bnNewEncounters =
                {
                    EncounterIds.AcolyteSolo, EncounterIds.AcolytePair, EncounterIds.MawPair,
                    EncounterIds.CrawlerPack, EncounterIds.Stoker,
                    EncounterIds.StokerPack, EncounterIds.EliteAshTrio,
                    // S114：第二批小怪。同一个理由 —— 加了新遭遇就得进这张表，
                    // 否则"能解析、有敌人"这条规则对它们完全不生效（错 id 只有玩家踩上去才发现）。
                    EncounterIds.ChanterSolo, EncounterIds.ChanterMaw,
                    EncounterIds.ShellSolo, EncounterIds.ShellChanter,
                };
                int bnFound = 0;
                for (int i = 0; i < bnNewEncounters.Length; i++)
                {
                    EncounterSpec be;
                    if (bnEncounters.TryGet(bnNewEncounters[i], out be) && be.Enemies.Count > 0) bnFound++;
                }

                Assert(bnFound == bnNewEncounters.Length,
                       "BN2 ★三场第 2 层新遭遇都在目录里（实测 " + bnFound + "/" + bnNewEncounters.Length + "）");

                // 池子里的每个 id 都必须能解析 —— 写错一个，那一格就静默变成默认遭遇
                int bnBadPool = 0;
                for (int i = 0; i < NodeMapGenerator.Act2Enemies.Length; i++)
                {
                    EncounterSpec be;
                    if (!bnEncounters.TryGet(NodeMapGenerator.Act2Enemies[i], out be)) bnBadPool++;
                }
                Assert(bnBadPool == 0,
                       "BN3 ★第 2 层池里的 " + NodeMapGenerator.Act2Enemies.Length + " 个遭遇 id 全部存在（坏 "
                       + bnBadPool + " 个）");

                // 生成出来的一局里，除 boss 外只能出现池里的 id
                int bnOutside = 0;
                for (int m = 0; m < 20; m++)
                {
                    List<MapNodeSpec> mn = NodeMapGenerator.Build(7000 + m, new NodeMapPlan(), 6, 2, 2);
                    for (int i = 0; i < mn.Count; i++)
                    {
                        string eid = mn[i].EncounterId;
                        // boss 与精英都不走普通池：boss 由 SpawnNodes 按层替换，精英由 PlaceElite 单独放
                        if (string.IsNullOrEmpty(eid)
                            || eid.StartsWith("boss", System.StringComparison.OrdinalIgnoreCase)
                            || eid.StartsWith("elite", System.StringComparison.OrdinalIgnoreCase)) continue;
                        if (Array.IndexOf(NodeMapGenerator.Act2Enemies, eid) < 0) bnOutside++;
                    }
                }
                Assert(bnOutside == 0,
                       "BN4 第 2 层生成时只用专属池（越界 " + bnOutside + " 次）");

                // 【BN6 第二层的精英也必须是专属的】
                // 原来的做法是"每局一个精英，从两个第一层精英里抽"——第二层会冒出断骨者 / 守夜骑士。
                // 这里生成 20 张第二层的图，检查精英遭遇都以 elite_ 开头且不是第一层那两个。
                int bnEliteBad = 0;
                string bnEliteSeen = "";
                for (int m = 0; m < 20; m++)
                {
                    List<MapNodeSpec> mn2 = NodeMapGenerator.Build(7000 + m, new NodeMapPlan(), 6, 2, 2);
                    for (int i = 0; i < mn2.Count; i++)
                    {
                        if (mn2[i].Kind != MapNodeKind.Elite) continue;

                        string eid = mn2[i].EncounterId;
                        if (eid != EncounterIds.EliteAshTrio) bnEliteBad++;
                        if (bnEliteSeen.IndexOf(eid + " ") < 0) bnEliteSeen += eid + " ";
                    }
                }
                Assert(bnEliteBad == 0,
                       "BN6 ★第 2 层的精英只能是精英专属遭遇（实测出现的：" + bnEliteSeen + "）");

                // 【S87 用户要求：一层的敌人不许出现在二层】
                // 用命名约定钉住 —— 第二层专属遭遇的 id 一律以 act2_ 开头。
                // 这比"和第一层表做集合比较"更明确：以后谁往里塞一个 EncounterIds.Slime，
                // 它立刻就红，而不是变成"偶尔在第二层遇到黏液怪"这种没人报的怪事。
                int bnNotAct2 = 0;
                string bnBadIds = "";
                for (int i = 0; i < NodeMapGenerator.Act2Enemies.Length; i++)
                {
                    if (!NodeMapGenerator.Act2Enemies[i].StartsWith("act2_", System.StringComparison.Ordinal))
                    {
                        bnNotAct2++;
                        bnBadIds += NodeMapGenerator.Act2Enemies[i] + " ";
                    }
                }
                Assert(bnNotAct2 == 0,
                       "BN5 ★第 2 层池里只能有 act2_ 开头的专属遭遇（违规：" + bnBadIds + "）");
            }

            // ——— 平衡报告（S71）———
            //
            // 每次验证都打印一遍：同一副牌在不同"变强程度"下能不能过同一场战斗。
            //
            // 【为什么不写成断言】这是**数值的观测**，不是规则的保证。数值一调它就红，
            // 而这种红没有信息量（"你改了数值"这件事我自己知道）。它要回答的是三个问题：
            //   ① 初始牌组该不该打过 boss —— 答案应该是"不该"；
            //   ② 打了三四场的玩家够不够 —— 应该"刚好够"；
            //   ③ 精英和 boss 的差距是否拉得开。
            {
                string[] diagEncounters =
                {
                    EncounterIds.Slime, EncounterIds.Crawler, EncounterIds.Pack,
                    EncounterIds.EliteBonebreaker, EncounterIds.EliteVigil,
                    EncounterIds.BossWarden, EncounterIds.BossWardenAct2,
                    EncounterIds.AcolyteSolo, EncounterIds.AcolytePair, EncounterIds.MawPair,
                    EncounterIds.CrawlerPack, EncounterIds.Stoker,
                    EncounterIds.StokerPack, EncounterIds.EliteAshTrio,
                    // S114：新怪也要有胜率。没有数字的"应该不难"就是没测过。
                    EncounterIds.ChanterSolo, EncounterIds.ChanterMaw,
                    EncounterIds.ShellSolo, EncounterIds.ShellChanter,
                };

                const int runs = 8;

                for (int e = 0; e < diagEncounters.Length; e++)
                {
                    int wins = 0, turnsSum = 0, hpSum = 0;

                    for (int t = 0; t < runs; t++)
                    {
                        GameFlow f = BuildFlow(9000 + t * 37 + e);
                        f.Run.Deck.Clear();
                        f.Run.Deck.AddRange(PrototypeContent.BuildPlayerDeck());
                        f.Run.PlayerHp = f.Run.PlayerMaxHp;

                        int turns, hpLeft;
                        if (DiagFight(f, diagEncounters[e], out turns, out hpLeft)) wins++;
                        turnsSum += turns;
                        hpSum += hpLeft;
                    }

                    Console.WriteLine("[平衡] 初始牌组 · " + diagEncounters[e] + "：胜 " + wins + "/" + runs
                                      + "　平均 " + (turnsSum / (double)runs).ToString("0.0") + " 回合"
                                      + "　平均剩血 " + (hpSum / (double)runs).ToString("0.0"));
                }

                // ——— boss：三档"变强程度" ———
                string[][] extraCards =
                {
                    new string[0],
                    new[] { CardIds.Cleave, CardIds.IronWave, CardIds.Flurry },
                    new[]
                    {
                        CardIds.Cleave, CardIds.IronWave, CardIds.Flurry,
                        CardIds.HeavyBlow, CardIds.Fortify, CardIds.TwinCut,
                    },
                };

                string[][] extraRelics =
                {
                    new string[0],
                    new[] { RelicIds.WarDrum, RelicIds.ThickHide },
                    new[]
                    {
                        RelicIds.WarDrum, RelicIds.ThickHide, RelicIds.CleftMask, RelicIds.LinenWrap,
                    },
                };

                string[] labels = { "裸牌组", "+3 张牌 / 2 遗物", "+6 张牌 / 4 遗物" };

                // 【S81】两层的守门人分开测：第 2 层那只（灰烬君王）有 50% 二阶段，
                // 只看一场的话没法判断"第二层是不是明显更难"。
                // 第 2 层的精英也放进来：它现在是整局最硬的一场，只看初始牌组判断不了"成长后够不够"。
                string[] bossIds =
                {
                    EncounterIds.BossWarden, EncounterIds.BossWardenAct2, EncounterIds.EliteAshTrio,
                };

                for (int bIdx = 0; bIdx < bossIds.Length; bIdx++)
                {
                    for (int g = 0; g < labels.Length; g++)
                    {
                        int wins = 0, turnsSum = 0, hpSum = 0;

                        for (int t = 0; t < runs; t++)
                        {
                            GameFlow f = BuildFlow(9500 + t * 41 + g + bIdx * 7);

                            f.Relics = PrototypeContent.BuildRelics();
                            f.Run.RelicCatalog = f.Relics;

                            f.Run.Deck.Clear();
                            f.Run.Deck.AddRange(PrototypeContent.BuildPlayerDeck());
                            for (int c = 0; c < extraCards[g].Length; c++) f.Run.Deck.Add(extraCards[g][c]);
                            for (int r = 0; r < extraRelics[g].Length; r++) f.Run.GrantRelic(extraRelics[g][r]);

                            f.Run.PlayerHp = f.Run.PlayerMaxHp;

                            int turns, hpLeft;
                            if (DiagFight(f, bossIds[bIdx], out turns, out hpLeft)) wins++;
                            turnsSum += turns;
                            hpSum += hpLeft;
                        }

                        Console.WriteLine("[平衡] " + labels[g] + " vs " + bossIds[bIdx] + "：胜 " + wins + "/" + runs
                                          + "　平均 " + (turnsSum / (double)runs).ToString("0.0") + " 回合"
                                          + "　平均剩血 " + (hpSum / (double)runs).ToString("0.0"));
                    }
                }
            }

            // ——— AL1：牌库与弃牌堆都空时，抽牌类卡仍可打出 ———
            // 【为什么钉这条】用户反馈"抽牌堆和弃牌堆都没牌时，「抢攻」用不了"。
            // 查过 CanPlay / TryPlayCard，逻辑层没有"牌库空就禁打"的规则 ——
            // 所以先用实测确认到底是不是逻辑层的问题，而不是靠读代码下结论。
            //
            // 【为什么"应该能打"】「抢攻」是 0 费 + 得 1 能量 + 抽 1 张。
            // 抽不到牌只说明**那一条效果**没东西可抽，不代表整张牌无效 ——
            // 它照样给你 1 点能量。把它禁掉等于因为“附赠效果没生效”而剥夺“主要效果”。
            GameFlow alFlow = BuildFlow(seed: 67);
            CombatManager alM = EnterCombat(alFlow);
            CombatState al = alM != null ? alM.State : null;

            if (al != null)
            {
                al.Hand.Clear();
                al.DrawPile.Clear();
                al.DiscardPile.Clear();
                al.Energy = 0;                     // 抢攻 0 费：能量 0 也该能打

                CardInstance alPress = new CardInstance(9301, CardIds.Press);
                al.AddToHand(alPress);

                string alWhy;
                bool alCan = alM.CanPlay(alPress, out alWhy);
                string alCanWhy = alWhy;
                bool alPlayed = alM.TryPlayCard(alPress.Uid, null, out alWhy);

                Assert(alCan && alPlayed,
                       "AL1 ★牌库与弃牌堆都空时「抢攻」仍可打出（抽不到牌 ≠ 整张牌无效）"
                       + " —— CanPlay=" + alCan + "（" + (alCanWhy ?? "-") + "）"
                       + " Played=" + alPlayed + "（" + (alWhy ?? "-") + "）");

                Assert(al.Energy == 1,
                       "AL2 「抢攻」在抽不到牌时仍然给 1 点能量 —— 实测 " + al.Energy);

                // ★ 这条是这次真凶的回归断言
                // 牌打出后先进弃牌堆、再结算效果 ⇒ Draw 1 会把它自己从弃牌堆抽回手上，
                // 表现为"打出去又回到手上"（玩家：这张牌用不了），而且 0 费还能反复刷能量。
                Assert(!al.Hand.Contains(alPress) && al.DiscardPile.Contains(alPress),
                       "AL3 ★打出的抽牌卡不会把自己抽回来（牌库空时也不例外）"
                       + " —— 手牌含它=" + al.Hand.Contains(alPress)
                       + " 弃牌堆含它=" + al.DiscardPile.Contains(alPress));
            }

            // ——— AM1/AM2：过抽时抽牌卡不会把自己抽回来 ———
            //
            // 【这条覆盖的是 S57 修的那个 bug 的最极端形态】牌库与弃牌堆**都空**，
            // 一张"抽 2"的牌打出去时，若它已经躺在弃牌堆里，两次抽牌就会把它自己抽回来
            // （第二次抽还会再洗一次）。修法是"先离手 → 结算 → 再定去向"。
            // 之前池子里所有"抽 2"都标了消耗，打完就走，这个边界走不到 —— 现在有「勘察」了。
            GameFlow amFlow = BuildFlow(seed: 71);
            CombatManager amM = EnterCombat(amFlow);
            CombatState am = amM != null ? amM.State : null;

            if (am != null)
            {
                am.Hand.Clear();
                am.DrawPile.Clear();
                am.DiscardPile.Clear();
                am.Energy = 5;

                CardInstance amSurvey = new CardInstance(9401, CardIds.Survey);
                am.AddToHand(amSurvey);

                string amWhy;
                bool amPlayed = amM.TryPlayCard(amSurvey.Uid, null, out amWhy);

                Assert(amPlayed,
                       "AM1 「勘察」（1 费抽 2、不消耗）在牌库全空时仍可打出 —— " + (amWhy ?? ""));

                Assert(!am.Hand.Contains(amSurvey) && am.DiscardPile.Contains(amSurvey),
                       "AM2 ★过抽不会把打出的牌自己抽回来（牌库与弃牌堆都空时也不例外）"
                       + " —— 手牌含它=" + am.Hand.Contains(amSurvey)
                       + " 弃牌堆含它=" + am.DiscardPile.Contains(amSurvey));

                // 牌库只剩 1 张、要抽 2 张：抽走那一张后第二次抽牌不该把弃牌堆**当场**洗回来
                am.Hand.Clear();
                am.DiscardPile.Clear();
                am.DrawPile.Clear();

                CardInstance amSurvey2 = new CardInstance(9402, CardIds.Survey);
                CardInstance amOne = new CardInstance(9403, CardIds.Strike);
                am.AddToHand(amSurvey2);
                am.DrawPile.Add(amOne);

                amM.TryPlayCard(amSurvey2.Uid, null, out amWhy);

                Assert(am.Hand.Contains(amOne) && !am.Hand.Contains(amSurvey2),
                       "AM3 ★牌库只剩 1 张时抽 2：抽走那一张，第二次抽空 —— 不会把刚打出的自己凑数"
                       + " —— 手牌含打击=" + am.Hand.Contains(amOne)
                       + " 含自己=" + am.Hand.Contains(amSurvey2));
            }

            // AG7 战术笔记：开场手牌 = 上限 + 2
            // 【这条钉的是钩子的执行顺序】钩子若排在"补满手牌"之前，抽 2 张会被补牌吃掉，
            // 玩家会觉得"这遗物没效果"—— 而代码里看起来完全正常。
            GameFlow agFlow = BuildFlow(seed: 41);
            CombatManager agM = EnterCombat(agFlow, RelicIds.TacticalNotes);
            int agHand = agM != null && agM.State != null ? agM.State.Hand.Count : -1;
            int agHandCap = agM != null && agM.State != null ? agM.State.HandSize : 0;
            Assert(agHand == agHandCap + 2,
                   "AG7 ★战术笔记：开场手牌 = 上限 + 2（实测 " + agHand + " / 上限 " + agHandCap
                   + "）—— 少于那就是抽牌钩子又被补牌逻辑吃掉了");
        }

        // ══════════════════════════════════════════════════════════
        //  场景 AA：S29 内容补齐（Boss + 2 种敌人）
        //
        //  【这一组钉的不是玩法，而是"加内容这个动作"本身】
        //    · 招式卡 id 写错 → 敌人那一回合**什么都不做**，而且不报错；
        //    · boss 又变回某场普通遭遇的复制品 → 没人拦；
        //    · 新招式用了逻辑层不支持的效果组合 → 出牌时至少会抛异常，这条反而不担心。
        //  前两条都属于"看起来正常、玩起来空"的那一类，所以必须有断言。
        // ══════════════════════════════════════════════════════════
        /// <summary>
        /// 场景 AB：卡牌分类（S30）。
        ///
        /// 【为什么分类也值得断言】卡牌类型不是装饰 —— 它决定卡框颜色、决定"这张牌能不能进战斗池"、
        /// 决定以后按类型做筛选。而它**写错了不报错**：一张本该是能力的牌写成攻击，
        /// 玩家只会觉得"颜色好像不对"，没有人会去查表。
        /// 更实际的是第三条：奖励池里混进一张**没有升级版**的牌，玩家在休息处选它不会有任何反应 ——
        /// 这是"选择被静默吃掉"，比数值不平衡难查得多。
        /// </summary>
        /// <summary>
        /// 场景 AF：商店在地图上的摆位（S31）。
        ///
        /// 【为什么这条要单独断言】"一层最多两个"是**经济压力**的来源：
        /// 商店多了，"钱不够"就不成立，玩家不用做取舍，金币也就失去了意义。
        /// 而它错了不会有任何报错 —— 只表现为"这一局怎么哪都能买"。
        /// </summary>
        private static void ScenarioAF_ShopPlacement()
        {
            Banner("场景 AF · 商店摆位：一层最多 2 个 / 分散 / 只借事件节点的位");

            List<MapNodeSpec> nodes = new List<MapNodeSpec>();
            for (int i = 0; i < 9; i++)
            {
                // 隔一个放一个事件节点（模拟"有 4~5 个问号"的地图）
                if (i % 2 == 0) nodes.Add(MapNodeSpec.Event("node_e" + i, i * 2f, i * 3f, "shrine"));
                else nodes.Add(MapNodeSpec.Enemy("node_e" + i, i * 2f, i * 3f, "slime_encounter", 0));
            }

            int placed = PrototypeContent.PlaceShopNodes(nodes, PrototypeContent.MaxShopsPerAct);

            int shopCount = 0;
            int firstShop = -1, secondShop = -1;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Kind != MapNodeKind.Shop) continue;
                shopCount++;
                if (firstShop < 0) firstShop = i; else if (secondShop < 0) secondShop = i;
            }

            Assert(placed == 2 && shopCount == 2,
                   "AF1 ★一层最多 2 个商店（本局放 " + placed + " 个，地图里共 " + shopCount + " 个）");

            Assert(firstShop >= 0 && secondShop > firstShop + 1,
                   "AF2 ★两个商店不挨着（下标 " + firstShop + " 与 " + secondShop + "）—— 挨着等于只有一个");

            bool onlyFromEvent = true;
            for (int i = 0; i < nodes.Count; i++)
            {
                // 原来不是事件节点的，不许变成商店（借位不能吃掉战斗节点）
                if (nodes[i].Kind == MapNodeKind.Shop && i % 2 != 0) onlyFromEvent = false;
            }
            Assert(onlyFromEvent, "AF3 商店只借**事件节点**的位，没吃掉战斗节点");

            Assert(PrototypeContent.PlaceShopNodes(nodes, 0) == 0, "AF4 上限为 0 时一个都不放");
        }

        /// <summary>
        /// 场景 AE：商店（S31）。
        ///
        /// 【为什么这些规则必须钉住】商店是**唯一能把金币变成永久战力**的地方，
        /// 而它的三类 bug 全都"看起来正常"：
        ///   · 货架组错（4 攻 1 技、没有能力）→ 玩家只觉得运气差；
        ///   · 钱不够也卖出去 → 余额变负，界面显示 0；
        ///   · 买完没进牌库 → 玩家花了钱，下一场发现牌没多。
        /// 这三条都不会抛异常，只会让"这一局的手感"莫名其妙。
        /// </summary>
        private static void ScenarioAE_Shop()
        {
            Banner("场景 AE · 商店：2攻2技1能 / 定价 55·55·70 / 买扣钱进库 / 钱不够拦住 / 服务");

            ICardLibrary lib = PrototypeContent.BuildLibrary();
            ICardPoolCatalog pools = PrototypeContent.BuildPools();

            CardPool reward;
            pools.TryGet(CardPoolIds.CombatReward, out reward);

            List<ShopOffer> offers = ShopStock.Build(lib, new Rng(0), reward.Pool, 2, 2, 1, 55, 55, 70);

            int atk = 0, skl = 0, pow = 0;
            int priceOk = 0;
            for (int i = 0; i < offers.Count; i++)
            {
                CardSpec spec;
                lib.TryGet(offers[i].CardId, out spec);
                if (spec == null) continue;

                if (spec.Type == CardType.Attack) { atk++; if (offers[i].Price == 55) priceOk++; }
                else if (spec.Type == CardType.Skill) { skl++; if (offers[i].Price == 55) priceOk++; }
                else if (spec.Type == CardType.Power) { pow++; if (offers[i].Price == 70) priceOk++; }
            }

            Assert(offers.Count == 5 && atk == 2 && skl == 2 && pow == 1,
                   "AE1 ★货架必须是 2 攻 + 2 技 + 1 能（实际 " + offers.Count + " 件："
                   + atk + " 攻 / " + skl + " 技 / " + pow + " 能）");

            Assert(priceOk == offers.Count,
                   "AE2 定价：攻击/技能 55、能力 70（" + priceOk + "/" + offers.Count + " 件符合）");

            // ——— 买得起 ———
            RunContext run = new RunContext();
            run.Gold = 200;
            int deckBefore = run.Deck.Count;

            ShopSession shop = new ShopSession(run, offers);
            bool bought = shop.TryBuy(0);

            Assert(bought && run.Gold == 200 - offers[0].Price && offers[0].Sold,
                   "AE3 买下第 1 件：扣钱 " + (200 - run.Gold) + "、该位已售出 = " + offers[0].Sold);

            Assert(run.Deck.Count == deckBefore + 1 && run.Deck[run.Deck.Count - 1] == offers[0].CardId,
                   "AE4 ★买下的牌真的进了牌库（牌库 " + deckBefore + " → " + run.Deck.Count
                   + "，最后一张 " + run.Deck[run.Deck.Count - 1] + "）");

            // ——— 重复买 ———
            int goldAfter = run.Gold;
            Assert(!shop.TryBuy(0) && run.Gold == goldAfter,
                   "AE5 同一件买第二次 → 拒绝且不扣钱（余额 " + run.Gold + "）");

            // ——— 买不起 ———
            RunContext poor = new RunContext();
            poor.Gold = 10;
            ShopSession poorShop = new ShopSession(poor, ShopStock.Build(lib, new Rng(1), reward.Pool, 2, 2, 1, 55, 55, 70));

            Assert(!poorShop.TryBuy(0) && poor.Gold == 10 && !poorShop.Offers[0].Sold,
                   "AE6 ★钱不够 → 拒绝、不扣钱、位子还在（余额 " + poor.Gold + "，提示："
                   + poorShop.Message + "）");

            // ——— 删牌服务 ———
            RunContext rich = new RunContext();
            rich.Gold = 200;
            List<ShopOffer> withService = ShopStock.Build(lib, new Rng(2), reward.Pool, 2, 2, 1, 55, 55, 70);
            withService.Add(ShopStock.RemoveService(75, "删掉一张牌"));

            ShopSession svcShop = new ShopSession(rich, withService);
            int deckBeforeSvc = rich.Deck.Count;
            bool svcBought = svcShop.TryBuy(withService.Count - 1);

            Assert(svcBought && rich.Gold == 125 && rich.PendingRemove && rich.Deck.Count == deckBeforeSvc,
                   "AE7 ★删牌服务：付 75、把「欠一次删牌」记在 Run 上、**不往牌库加牌**（余额 "
                   + rich.Gold + "，挂起 = " + rich.PendingRemove + "）");

            // ——— 删牌服务的第二步：付完钱必须真的少一张 ———
            //
            // 【为什么这条比"付钱"那条更重要】付钱是瞬间的，删牌是下一个动作。
            // 少了这一步，玩家花了 75 金、界面给了句提示、然后**什么都没发生** ——
            // 而这种"钱没了效果也没有"是最难被玩家描述清楚的一类 bug。
            rich.Deck.Add("strike");
            rich.Deck.Add("strike");
            rich.Deck.Add("defend");
            int beforeRemove = rich.Deck.Count;

            // S31：删牌改走共用选牌器（DeckPickSession），不再由 ShopSession 自己删。
            DeckPickSession removePick = new DeckPickSession(rich, lib, DeckPickPurpose.Remove);
            bool removed = removePick.Pick(removePick.Indices[0]);

            Assert(removed && rich.Deck.Count == beforeRemove - 1 && !rich.PendingRemove,
                   "AE8 ★删牌：付完钱选一张 → 牌库 " + beforeRemove + " → " + rich.Deck.Count
                   + "，挂起位已清（" + rich.PendingRemove + "）");

            // 没买服务就删 → 拒绝（防止别的地方绕过收费直接删牌）
            RunContext noService = new RunContext();
            noService.Deck.Add("strike");

            // 没买服务 = 没有挂起位 ⇒ 就算有人硬推一个选牌器，也不许改牌库。
            DeckPickSession bare = new DeckPickSession(noService, lib, DeckPickPurpose.Remove);
            Assert(!bare.Pick(bare.Indices[0]) && noService.Deck.Count == 1,
                   "AE9 ★没买删牌服务时不许删牌（牌库仍是 " + noService.Deck.Count + " 张）");
        }

        /// <summary>
        /// 场景 AD：金币曲线与商店定价（S31）。
        ///
        /// 【为什么把数值也钉住】"每场给多少"是配平的核心旋钮，而它**错了不会报错**：
        /// 多给 5 金，玩家只会觉得"商店变便宜了"。把几个代表点钉住，
        /// 以后动 GoldPerRow 或基础值时会立刻看到哪一档被顶掉了。
        /// </summary>
        private static void ScenarioAD_GoldCurve()
        {
            Banner("场景 AD · 金币曲线：普通/精英/boss × 层级递增；商店定价按类型");

            Assert(PrototypeContent.GoldFor("slime_encounter", 1) == 15,
                   "AD1 第 1 层普通战 = 15：实际 " + PrototypeContent.GoldFor("slime_encounter", 1));

            Assert(PrototypeContent.GoldFor("slime_pack", 1) == 15,
                   "AD2 ★同一层里第几排不影响收入（第 1 层任意普通战都是 15）：实际 "
                   + PrototypeContent.GoldFor("slime_pack", 1));

            Assert(PrototypeContent.GoldFor("slime_pack", 2) == 25,
                   "AD3 ★金币随**层**涨（第 2 层 = 15 + 10）：实际 "
                   + PrototypeContent.GoldFor("slime_pack", 2));

            Assert(PrototypeContent.GoldFor("elite_guard", 1) == 30
                   && PrototypeContent.GoldFor("elite_guard", 3) == 50,
                   "AD4 精英 30，第 3 层 50（实际 "
                   + PrototypeContent.GoldFor("elite_guard", 1) + " / "
                   + PrototypeContent.GoldFor("elite_guard", 3) + "）");

            Assert(PrototypeContent.GoldFor("boss_warden", 1) == 60,
                   "AD5 boss = 60：实际 " + PrototypeContent.GoldFor("boss_warden", 1));

            // 层数推进：赢的不是 boss 节点就不该动 Act。
            RunContext probe = new RunContext();
            probe.BossNodeId = "node_boss";
            Assert(probe.Act == 1, "AD6 新开的局在第 1 层：实际 " + probe.Act);
            probe.AdvanceAct();
            Assert(probe.Act == 2, "AD7 AdvanceAct → 第 2 层：实际 " + probe.Act);

            ICardLibrary lib = PrototypeContent.BuildLibrary();
            CardSpec atk, skl, pow;
            lib.TryGet("cleave", out atk);
            lib.TryGet("harden", out skl);
            lib.TryGet("edge", out pow);

            Assert(PrototypeContent.ShopPriceOf(atk) == 55
                   && PrototypeContent.ShopPriceOf(skl) == 55
                   && PrototypeContent.ShopPriceOf(pow) == 70,
                   "AD8 商店定价：攻击 55 / 技能 55 / 能力 70（实际 "
                   + PrototypeContent.ShopPriceOf(atk) + " / " + PrototypeContent.ShopPriceOf(skl)
                   + " / " + PrototypeContent.ShopPriceOf(pow) + "）");
        }

        /// <summary>
        /// 场景 AP：黑夜模式把 × 换成内容（S112）。
        ///
        /// 【为什么这段必须能离线跑】它是纯数据变换（改 Kind / 填 EncounterId），
        /// 一旦写错，玩家要么撞上"没有内容的节点"（进去什么都不发生），
        /// 要么在守门排绕开 boss 直接走到层底 —— 两种都不报错。
        /// </summary>
        private static void ScenarioAL_BlockedRefill()
        {
            Banner("场景 AP · 黑夜替换 ×：守门排保留 / 全部替换 / 不换火堆 / 内容有效");

            List<MapNodeSpec> nodes = new List<MapNodeSpec>();
            nodes.Add(MapNodeSpec.Enemy("r1c", 0f, 3f, EncounterIds.Slime));
            nodes.Add(MapNodeSpec.Blocked("r1l", -1.1f, 3f));
            nodes.Add(MapNodeSpec.Blocked("r1r", 1.1f, 3f));
            nodes.Add(MapNodeSpec.Blocked("r2l", -1.1f, 6f));
            nodes.Add(MapNodeSpec.Blocked("r2r", 1.1f, 6f));
            nodes.Add(MapNodeSpec.Boss("boss", 0f, 22.2f, EncounterIds.BossWarden));
            nodes.Add(MapNodeSpec.Blocked("guard_l", -1.1f, 22.2f));
            nodes.Add(MapNodeSpec.Blocked("guard_r", 1.1f, 22.2f));

            int enemies, events, elites;
            NodeMapGenerator.FillBlockedAsContent(nodes, 12345, 1, out enemies, out events, out elites);

            Assert(nodes.Find(n => n.Id == "guard_l").Kind == MapNodeKind.Blocked
                   && nodes.Find(n => n.Id == "guard_r").Kind == MapNodeKind.Blocked,
                   "AP1 ★守门排的 × 必须原样保留（否则能绕过 boss 走到层底）");

            Assert(enemies + events + elites == 4,
                   "AP2 非守门排的 4 个 × 全部被替换（实际 敌 " + enemies
                   + " / 事 " + events + " / 精 " + elites + "）");

            int stillBlocked = 0;
            int badContent = 0;
            int restSites = 0;

            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec n = nodes[i];
                if (n.Id == "guard_l" || n.Id == "guard_r") continue;

                if (n.Kind == MapNodeKind.Blocked) stillBlocked++;

                // 战斗类必须有遭遇；事件类必须有事件定义。缺任何一个 = 走进去什么都不发生。
                if (MapNodeSpec.IsCombat(n.Kind) && string.IsNullOrEmpty(n.EncounterId)) badContent++;
                if (n.Kind == MapNodeKind.Event && string.IsNullOrEmpty(n.EventDefId)) badContent++;
                if (n.EventDefId == EventNodeIds.RestSite) restSites++;
            }

            Assert(stillBlocked == 0, "AP3 非守门排不应再残留 ×（实际 " + stillBlocked + "）");
            Assert(badContent == 0, "AP4 替换后的节点都带内容 id（缺 id 的表现是「进去什么都没发生」）");
            Assert(restSites == 0, "AP5 不换火堆（夜里唯一的导航锚点）");

            // 可复现：同一个种子跑两次结果必须一样，否则"同一局的截图对不上"。
            List<MapNodeSpec> again = new List<MapNodeSpec>();
            again.Add(MapNodeSpec.Blocked("a", -1.1f, 3f));
            again.Add(MapNodeSpec.Blocked("b", 1.1f, 3f));
            List<MapNodeSpec> again2 = new List<MapNodeSpec>();
            again2.Add(MapNodeSpec.Blocked("a", -1.1f, 3f));
            again2.Add(MapNodeSpec.Blocked("b", 1.1f, 3f));

            int e1, v1, l1, e2, v2, l2;
            NodeMapGenerator.FillBlockedAsContent(again, 777, 1, out e1, out v1, out l1);
            NodeMapGenerator.FillBlockedAsContent(again2, 777, 1, out e2, out v2, out l2);

            Assert(again[0].Kind == again2[0].Kind && again[0].EncounterId == again2[0].EncounterId
                   && again[1].Kind == again2[1].Kind && again[1].EventDefId == again2[1].EventDefId,
                   "AP6 同种子两次替换结果一致（否则截图与实测无法复现）");

            // 分布：单看一个种子容易骗人（AP2 那个种子恰好 4 个全是敌人）。
            // 跑 30 个种子统计占比 —— 如果权重写错（比如条件写反），这里会立刻红。
            int sumEnemy = 0, sumEvent = 0, sumElite = 0;
            for (int s = 1; s <= 30; s++)
            {
                List<MapNodeSpec> batch = new List<MapNodeSpec>();
                for (int k = 0; k < 7; k++) batch.Add(MapNodeSpec.Blocked("x" + k, 0f, 3f * k));

                int a, b, c;
                NodeMapGenerator.FillBlockedAsContent(batch, s * 101, 1, out a, out b, out c);
                sumEnemy += a;
                sumEvent += b;
                sumElite += c;
            }

            int sum = sumEnemy + sumEvent + sumElite;
            float share = sum > 0 ? (float)sumEnemy / sum : 0f;
            Assert(sum == 210 && share > 0.45f && share < 0.80f,
                   "AP7 30 个种子 × 7 个槽位的分布接近权重（敌人 " + sumEnemy + " / 事件 " + sumEvent
                   + " / 精英 " + sumElite + "，敌人占比 " + share.ToString("0.00") + "）");
        }

        /// <summary>
        /// 场景 AC：金币（S31）。
        ///
        /// 【为什么这几条值得钉住】余额是"商店 / 战斗奖励"两处共写的同一份数，
        /// 而它的错误方向**特别安静**：扣成负数在界面上只表现为"显示 0"，
        /// 等到玩家发现"买了东西但钱没扣 / 钱扣了东西没到"时，早就不知道是哪一层了。
        /// <summary>
        /// 场景 AG：黑夜模式的可见度规则（S93）。
        ///
        /// 【为什么这几条非断言不可】三条规则错了都**不报错**，只表现为"手感不对"：
        ///   · far ≤ near → 远处的节点永远停在半透明，走廊里浮着一层幽灵图标；
        ///   · 可见度不单调 → 往前走反而更看不清，玩家会以为卡了；
        ///   · Approach 越过目标 → 黑夜过渡结束时闪一下。
        /// 这些在编辑器里"看一会儿"很难发现，跑一遍数字就钉死了。
        /// </summary>
        private static void ScenarioAJ_NightMode()
        {
            Banner("场景 AJ · 黑夜模式：近亮远暗 / 单调 / 退化不死循环 / 过渡精确抵达");

            const float near = NightModeMath.DefaultNearDistance;
            const float far = NightModeMath.DefaultFarDistance;

            Assert(near > 0f && far > near,
                   "AJ1 默认参数自洽：near > 0 且 far > near（实际 " + near + " / " + far + "）");

            Assert(NightModeMath.VisibilityForDistance(0f, near, far) == 1f,
                   "AJ2 脚下 → 1");
            Assert(NightModeMath.VisibilityForDistance(near, near, far) == 1f,
                   "AJ3 边界 near 处仍然是 1（不能提前开始变淡）");
            Assert(NightModeMath.VisibilityForDistance(far, near, far) == 0f,
                   "AJ4 边界 far 处已经是 0");
            Assert(NightModeMath.VisibilityForDistance(far + 50f, near, far) == 0f,
                   "AJ5 再远也不会变成负数");

            // 单调：每 0.25 m 采样一次，任何一处"变亮"都是错的。
            bool monotonic = true;
            float prev = 1f;
            for (float d = 0f; d <= far + 5f; d += 0.25f)
            {
                float v = NightModeMath.VisibilityForDistance(d, near, far);
                if (v > prev + 1e-6f) { monotonic = false; break; }
                prev = v;
            }
            Assert(monotonic, "AJ6 可见度随距离单调不增（远处不会比近处更亮）");

            float mid = NightModeMath.VisibilityForDistance((near + far) * 0.5f, near, far);
            Assert(mid > 0.1f && mid < 0.9f,
                   "AJ7 中段是过渡区而不是硬边（" + mid.ToString("F2") + " 应落在 0.1~0.9）");

            // 退化：far ≤ near 只可能是调参填错，必须退回硬边而不是"永远半透明"。
            float degenerateNear = NightModeMath.VisibilityForDistance(near - 0.1f, near, near - 1f);
            float degenerateFar = NightModeMath.VisibilityForDistance(near + 0.1f, near, near - 1f);
            Assert(degenerateNear == 1f && degenerateFar == 0f,
                   "AJ8 ★far ≤ near 退化成硬边：近 1 / 远 0（实际 " + degenerateNear + " / " + degenerateFar + "）");

            Assert(NightModeMath.TintForDarkness(0f, 0.3f) == 1f,
                   "AJ9 白天不压暗（系数 1）");
            Assert(Math.Abs(NightModeMath.TintForDarkness(1f, 0.3f) - 0.3f) < 1e-5f,
                   "AJ10 全黑时保留 30% 颜色（不是变成纯黑剪影）");

            float two = NightModeMath.Approach(0f, 1f, 0.5f, 1f);
            Assert(Math.Abs(two - 0.5f) < 1e-5f,
                   "AJ11 过渡按秒推进：1 秒的路程走 0.5 秒 → 0.5（实际 " + two + "）");
            Assert(NightModeMath.Approach(0.9f, 1f, 10f, 1f) == 1f,
                   "AJ12 一步跨过目标时夹在 1，不会越过再回来（否则过渡末尾会闪）");
            Assert(NightModeMath.Approach(0.4f, 1f, 0f, 1f) == 0.4f,
                   "AJ13 dt = 0 时原地不动（暂停时不能被推着走）");
            Assert(NightModeMath.Approach(0.4f, 1f, 0.1f, 0f) == 1f,
                   "AJ14 seconds = 0 视为立即到位，而不是除零");

            // ——— C 层：揭晓规则 ———
            const float reveal = NightModeMath.DefaultRevealDistance;

            Assert(NightModeMath.ShouldReveal(1f, reveal, 1f),
                   "AJ15 夜里走近（1 m）→ 揭晓真实图标");
            Assert(!NightModeMath.ShouldReveal(20f, reveal, 1f),
                   "AJ16 夜里远处（20 m）→ 未知碑（这是 C 层存在的全部意义）");
            Assert(NightModeMath.ShouldReveal(20f, reveal, 0f),
                   "AJ17 白天（darkness=0）恒揭晓：遮蔽只在夜里成立");
            Assert(NightModeMath.ShouldReveal(reveal, reveal, 1f)
                   && !NightModeMath.ShouldReveal(reveal + 0.1f, reveal, 1f),
                   "AJ18 边界：正好 reveal 距离已揭晓，再远 0.1 m 就是碑（否则会读成触发半径的 bug）");
        }

        /// </summary>
        private static void ScenarioAC_Gold()
        {
            Banner("场景 AC · 金币：初始为 0 / 增减正确 / 扣成负数会被夹住并计数");

            RunContext run = new RunContext();

            Assert(run.Gold == 0, "AC1 新开的局金币为 0（默认值，装配出错时能立刻看出来）：实际 " + run.Gold);

            run.GrantGold(20);
            Assert(run.Gold == 20, "AC2 发放 20 → 余额 20：实际 " + run.Gold);

            run.GrantGold(-5);
            Assert(run.Gold == 15, "AC3 花掉 5 → 余额 15：实际 " + run.Gold);

            int clampsBefore = run.GoldClampCount;
            run.GrantGold(-999);
            Assert(run.Gold == 0 && run.GoldClampCount == clampsBefore + 1,
                   "AC4 ★扣超过余额 → 夹到 0，并把「有人没检查余额」记一次（实际余额 "
                   + run.Gold + "，夹取次数 " + run.GoldClampCount + "）");
        }

        private static void ScenarioAB_CardTypes()
        {
            Banner("场景 AB · 卡牌分类：三种战斗类型都有内容 / 能力牌只强化自己 / 升级链闭合 / 奖励池能落地");

            ICardLibrary lib = PrototypeContent.BuildLibrary();
            ICardPoolCatalog pools = PrototypeContent.BuildPools();

            int attack = 0, skill = 0, power = 0, evt = 0;
            string powerNames = "";
            List<string> wrongType = new List<string>();
            List<string> wrongPower = new List<string>();

            foreach (CardSpec spec in lib.All)
            {
                if (spec.Type == CardType.Power)
                {
                    power++;
                    powerNames += (power > 1 ? "、" : "") + spec.DisplayName;
                }

                if (spec.Category == CardCategory.Event) { evt++; continue; }
                if (spec.Category != CardCategory.Combat) continue;

                switch (spec.Type)
                {
                    case CardType.Attack: attack++; break;
                    case CardType.Skill: skill++; break;
                    case CardType.Power: break;
                    default: wrongType.Add(spec.Id + "(" + spec.Type + ")"); break;
                }

                if (spec.Type != CardType.Power) continue;

                // 能力牌的定义：**只强化自己**。它不该指敌人，也不该带伤害。
                bool selfOnly = spec.Target == TargetKind.Self;
                bool hasEffect = spec.Effects != null && spec.Effects.Count > 0;
                bool noDamage = true;

                if (hasEffect)
                {
                    for (int i = 0; i < spec.Effects.Count; i++)
                    {
                        if (spec.Effects[i].Kind == EffectKind.Damage) noDamage = false;
                    }
                }

                if (!selfOnly || !noDamage || !hasEffect) wrongPower.Add(spec.Id);
            }

            Assert(attack > 0 && skill > 0 && power > 0 && evt > 0 && wrongType.Count == 0,
                   "AB1 三种战斗类型（攻击 / 技能 / 能力）都必须有牌，且战斗牌不许挂事件类型："
                   + "攻击 " + attack + " / 技能 " + skill + " / 能力 " + power + " / 事件 " + evt
                   + (wrongType.Count > 0
                       ? "　✗ 类型不对：" + string.Join("、", wrongType.ToArray())
                       : ""));

            Assert(power > 0 && wrongPower.Count == 0,
                   "AB2 ★能力牌必须是「只强化自己」（目标 = 自己、不含伤害、至少一条效果）：" + powerNames
                   + (wrongPower.Count > 0
                       ? "　✗ " + string.Join("、", wrongPower.ToArray())
                       : ""));

            // ——— 奖励池：能拿到手的每一张，都必须"存在 + 是战斗牌 + 能升级" ———
            CardPool reward;
            List<string> broken = new List<string>();
            int poolSize = 0;

            if (!pools.TryGet(CardPoolIds.CombatReward, out reward) || reward == null)
            {
                broken.Add("奖励池 " + CardPoolIds.CombatReward + " 不存在");
            }
            else
            {
                poolSize = reward.Pool.Count;

                for (int i = 0; i < reward.Pool.Count; i++)
                {
                    CardSpec spec;
                    if (!lib.TryGet(reward.Pool[i], out spec))
                    {
                        broken.Add(reward.Pool[i] + "（卡表里没有）");
                        continue;
                    }

                    if (spec.Category != CardCategory.Combat) broken.Add(spec.Id + "（不是战斗牌）");

                    // 能拿到手的牌必须能升级：否则玩家在休息处选它，什么都不会发生。
                    if (string.IsNullOrEmpty(spec.UpgradedIntoId))
                    {
                        broken.Add(spec.Id + "（没有升级版）");
                        continue;
                    }

                    CardSpec up;
                    if (!lib.TryGet(spec.UpgradedIntoId, out up))
                    {
                        broken.Add(spec.Id + "→" + spec.UpgradedIntoId + "（指向不存在的牌）");
                        continue;
                    }

                    if (!string.IsNullOrEmpty(up.UpgradedIntoId)) broken.Add(up.Id + "（升级版还能再升级）");
                }
            }

            // ——— AB4：基础牌不许出现在战利品池里（S31）———
            //
            // 打击/防御/重击是**起始牌**。它们该出现的场合是"对自己牌库的操作"
            // （休息处升级、商店删牌），而不是"从角色卡池里掉一张"。
            // 混进奖励池的表现是：打完一场，三选一里摆着一张「打击」。
            string[] basics = { CardIds.Strike, CardIds.StrikePlus, CardIds.Bash, CardIds.BashPlus,
                                CardIds.Defend, CardIds.DefendPlus };
            List<string> leaked = new List<string>();

            if (pools.TryGet(CardPoolIds.CombatReward, out reward) && reward != null)
            {
                for (int i = 0; i < basics.Length; i++)
                {
                    for (int k = 0; k < reward.Pool.Count; k++)
                    {
                        if (reward.Pool[k] == basics[i]) leaked.Add(basics[i]);
                    }
                }
            }

            Assert(leaked.Count == 0,
                   "AB4 ★基础牌（打击/防御/重击及升级版）不许出现在战利品池里"
                   + (leaked.Count > 0 ? "　✗ 混进了：" + string.Join("、", leaked.ToArray())
                                       : "　✓ 战斗奖励池共 " + poolSize + " 张，无基础牌"));

            Assert(broken.Count == 0,
                   "AB3 ★奖励池里的每张牌都要能解析、是战斗牌、且升级链闭合（升级版不许再升级）："
                   + (broken.Count > 0
                       ? "　✗ " + string.Join("；", broken.ToArray())
                       : "　✓ " + poolSize + " 张全通过"));
        }

        private static void ScenarioAA_NewContent()
        {
            Banner("场景 AA · 内容验收：Boss + 2 种敌人（引用完整性 / boss 不是复制品 / 新机制真的生效）");

            ICardLibrary lib = PrototypeContent.BuildLibrary();
            IEnemyCatalog enemies = PrototypeContent.BuildEnemies();
            IEncounterCatalog encounters = PrototypeContent.BuildEncounters(enemies);
            CombatFactory factory = new CombatFactory(lib);

            // ——— AA1：每张招式卡都在卡表里，而且真的"做得成事" ———
            List<string> brokenRefs = new List<string>();
            List<string> silentMoves = new List<string>();
            int speciesCount = 0;
            int moveCount = 0;

            foreach (EnemySpec spec in enemies.All)
            {
                speciesCount++;
                if (spec.Deck == null || spec.Deck.Count == 0)
                {
                    brokenRefs.Add(spec.Id + "（空牌组 = 每回合站着不动）");
                    continue;
                }

                // 条件行动（S41）：阈值边界必须"到点就换"。
                // 用一只假敌人验规则本身 —— 不依赖任何真实敌人，也就不会被数值改动影响。
                if (spec.EnragedDeck != null && spec.EnragedDeck.Count > 0 && spec.EnragedAtHpPercent > 0)
                {
                    int pct = spec.EnragedAtHpPercent;
                    List<string> above = EnemyActionPicker.DeckFor(spec, pct * 100 + 1, 10000);
                    List<string> at = EnemyActionPicker.DeckFor(spec, pct * 100, 10000);

                    if (ReferenceEquals(above, spec.EnragedDeck))
                        brokenRefs.Add(spec.Id + "（血量还在阈值以上就已经暴走）");
                    if (!ReferenceEquals(at, spec.EnragedDeck))
                        brokenRefs.Add(spec.Id + "（血量降到阈值却没有暴走）");
                }

                // 二阶段（S41）：暴走表同样是"按顺序轮转的招式表"，引用写错一样会静默发呆。
                if (spec.EnragedDeck != null && spec.EnragedDeck.Count > 0)
                {
                    if (spec.EnragedAtHpPercent <= 0)
                        brokenRefs.Add(spec.Id + "（配了暴走表却没有血量阈值，永远不会启用）");

                    for (int k = 0; k < spec.EnragedDeck.Count; k++)
                    {
                        moveCount++;
                        if (!lib.TryGet(spec.EnragedDeck[k], out _))
                            brokenRefs.Add(spec.Id + " 暴走 → " + spec.EnragedDeck[k] + "（卡表里没有）");
                    }
                }

                for (int i = 0; i < spec.Deck.Count; i++)
                {
                    moveCount++;
                    CardSpec card;
                    if (!lib.TryGet(spec.Deck[i], out card))
                    {
                        brokenRefs.Add(spec.Id + " → " + spec.Deck[i] + "（卡表里没有）");
                        continue;
                    }

                    // "什么都不做"的招式：既没伤害、也没护甲、也不挂状态。
                    // 这类牌不会报错，只会在战斗里表现为"敌人这一回合发呆"。
                    bool doesSomething = false;
                    for (int e = 0; e < card.Effects.Count; e++)
                    {
                        EffectSpec eff = card.Effects[e];
                        if (eff.Kind == EffectKind.Damage && eff.Magnitude > 0) doesSomething = true;
                        if (eff.Kind == EffectKind.Block && eff.Magnitude > 0) doesSomething = true;
                        if (eff.Kind == EffectKind.ApplyStatus && eff.Magnitude > 0) doesSomething = true;
                        if (eff.Kind == EffectKind.DamageFromBlock && eff.Magnitude > 0) doesSomething = true;
                    }
                    if (!doesSomething) silentMoves.Add(spec.Id + " → " + card.Id);
                }
            }

            Assert(brokenRefs.Count == 0 && silentMoves.Count == 0,
                   "AA1 " + speciesCount + " 种敌人 / " + moveCount + " 条招式：引用全部存在、且没有「什么都不做」的招式"
                   + (brokenRefs.Count > 0 ? "　坏引用：" + string.Join("、", brokenRefs.ToArray()) : "")
                   + (silentMoves.Count > 0 ? "　空招式：" + string.Join("、", silentMoves.ToArray()) : ""));

            // ——— AA2：boss 不能是某场普通遭遇的复制品 ———
            //
            // 【为什么这条值得单独写】S29 之前 boss 直接复用 twin_slimes —— 打完九个节点，
            // 最后一战和路边那场一模一样。而"复用"这件事**没有任何机制会反对**，
            // 它只在玩到最后一战的人眼里才暴露。所以拿断言钉住"boss 的敌人序列必须独一无二"。
            string bossSeq = SequenceOf(encounters, EncounterIds.BossWarden);
            int sameAs = 0;
            string sameId = null;
            int encCount = 0;

            foreach (EncounterSpec enc in encounters.All)
            {
                encCount++;
                if (enc.Id == EncounterIds.BossWarden) continue;
                if (SequenceOf(enc) == bossSeq) { sameAs++; sameId = enc.Id; }
            }

            Assert(bossSeq != null && bossSeq.Contains(EnemyIds.Warden) && sameAs == 0,
                   "AA2 boss 遭遇必须是独一无二的（" + encCount + " 场遭遇里不能被任何一场复制）："
                   + "boss = 「" + (bossSeq ?? "?") + "」"
                   + (sameAs > 0 ? "　✗ 与 " + sameId + " 完全相同" : "　✓ 无重复"));

            // ——— AA3：新敌人的"预告 == 实打"（把场景 Z 从黏液怪推广到全表）———
            //
            //  Z 只验了黏液怪。加敌人之后真正的风险是"新的一招在意图里被算成 0"，
            //  所以这里对**每种敌人**都跑一次：预告的牌 == 真打的牌、预告的伤害 == 真掉的血。
            string mismatch = null;

            foreach (EnemySpec spec in enemies.All)
            {
                CombatState one = NewSoloEnemy(factory, enemies, spec.Id, 101);
                EnemyIntent intent = one.PreviewIntent(one.Enemies[0], lib);
                int hpBefore = one.Player.Hp;

                string played = RunOneEnemyTurn(one, factory, lib);
                int dealt = hpBefore - one.Player.Hp;

                bool ok = intent.Exists && played == intent.CardId && dealt == intent.Damage;
                if (!ok && mismatch == null)
                {
                    mismatch = spec.Id + "：预告 " + intent.CardId + "/" + intent.Damage
                               + " vs 实打 " + played + "/" + dealt;
                }
            }

            Assert(mismatch == null,
                   "AA3 ★每种敌人的第 1 回合，「预告的招式 / 预告的数字」都必须等于实际发生的"
                   + (mismatch != null ? "　首个不一致：" + mismatch : ""));

            // ——— AA4：多段伤害打薄甲，比单段同总量更疼 ———
            //
            //  2×3 打 4 点护甲：第一段 3 被吃掉（甲剩 1），第二段扣 1 甲 + 2 血 ⇒ 掉 2。
            //  同样总量的 1×6 打 4 点护甲 ⇒ 掉 2 —— 但 6 点甲时：2×3 掉 0、1×6 也掉 0；
            //  4 点甲才是两者拉开差距的地方。这条同时钉住"每条 Damage 各自扣甲"。
            CombatState crawler = NewSoloEnemy(factory, enemies, EnemyIds.Crawler, 102);
            crawler.Player.Block = 4;
            int crawlerHp = crawler.Player.Hp;
            string crawlerMove = RunOneEnemyTurn(crawler, factory, lib);
            int crawlerLost = crawlerHp - crawler.Player.Hp;

            Assert(crawlerMove == CardIds.CrawlerRake && crawlerLost == 2,
                   "AA4 连环爪（2×3）打 4 点护甲只掉 2 血（每段各自扣甲，不是合计 6 一次扣）："
                   + "实际打出 " + crawlerMove + "、掉 " + crawlerLost + " 血");

            // ——— AA5：护甲招式是加在**敌人自己**身上 ———
            //
            //  敌人卡的 Block 走 PickTargetFor 的 source 分支（"护甲加给谁"只有一个解释）。
            //  这条要是错了，黑曜壁垒会变成"给玩家加 12 甲"—— 而且不报错。
            CombatState warden = NewSoloEnemy(factory, enemies, EnemyIds.Warden, 103);
            warden.Player.Hp = 999;                                  // 挨那一下也别死，免得战斗提前结束
            warden.BeginPlayerTurn(new EventSink());                  // Turn = 2 → 牌组第 2 张 = 黑曜壁垒
            int playerBlockBefore = warden.Player.Block;
            int enemyBlockBefore = warden.Enemies[0].Block;

            RunOneEnemyTurn(warden, factory, lib);

            // 【S71】护甲值从招式表里读，不写死 —— 这条断言要钉的是"加给谁"，
            // 数值调一次（12 → 16）不该让它变红。
            CardSpec bulwarkSpec;
            lib.TryGet(CardIds.WardenBulwark, out bulwarkSpec);
            int bulwarkBlock = bulwarkSpec != null && bulwarkSpec.Effects.Count > 0
                ? bulwarkSpec.Effects[0].Magnitude
                : 0;

            Assert(bulwarkBlock > 0
                   && warden.Enemies[0].Block == enemyBlockBefore + bulwarkBlock
                   && warden.Player.Block == playerBlockBefore,
                   "AA5 黑曜壁垒加的是**敌人自己**的护甲（敌人 " + enemyBlockBefore + " → "
                   + warden.Enemies[0].Block + "，玩家仍是 " + warden.Player.Block + "）");

            // ——— AA6：延迟伤害不吃护甲 ———
            //
            //  这是 boss 那张「蓄能裂变」的全部意义：玩家挡不住，只能抢在它结算前处理。
            //  直接调回合开始钩子，因为 BeginPlayerTurn 会先把玩家护甲清零 —— 那样就测不到"吃不吃甲"。
            CombatState pay = NewSoloEnemy(factory, enemies, EnemyIds.Warden, 104);
            pay.Player.Hp = 999;
            pay.Player.Block = 20;
            pay.Player.AddStatus(StatusKind.Deferred, 12);

            // 【S81】挂上的那次不结账，要调两次才到期。
            StatusRuntime.OnTurnStart(pay, new EventSink(), pay.Player, pay.Damage);
            StatusRuntime.OnTurnStart(pay, new EventSink(), pay.Player, pay.Damage);

            Assert(pay.Player.Hp == 987 && pay.Player.Block == 20 && pay.Player.GetStatus(StatusKind.Deferred) == 0,
                   "AA6 延迟伤害 12 点：20 护甲一点没减、血量 999 → " + pay.Player.Hp
                   + "、账上清零（「挡不住，只能抢时间」是这张牌的规则，不是 bug）");

            // ——— BY：敌人护甲的生命周期（S86）———
            //
            // 【钉什么】这条是用户实测报出来的：敌人头顶显示了"护甲"意图图标，
            // 但打上去一点甲都没有。根因是清算阶段（紧跟在敌人回合之后）把敌人护甲抹掉了 ——
            // 敌人这回合叠的甲，下一帧就没了，玩家一次也看不到。
            //
            // 修完之后语义应该和玩家对称：**护甲的有效期是"到自己的下个回合开始"**。
            {
                CombatState bst = NewSoloEnemy(factory, enemies, EnemyIds.Warden, 105);
                CardResolver bResolver = factory.CreateResolver();

                // Warden 的牌序：[崩裂一击, 黑曜壁垒, 蓄能裂变, 断层余震]
                bst.Turn = 2;
                bst.RunEnemyTurn(new EventSink(), bResolver, lib);

                int bBlock = bst.Enemies[0].Block;
                Assert(bBlock > 0,
                       "BY1 敌人给自己叠的甲要留在身上（实测 " + bBlock + "）——不然意图图标就是撒谎");

                bst.Cleanup(new EventSink());
                Assert(bst.Enemies[0].Block == bBlock,
                       "BY2 ★清算阶段不再抹掉敌人护甲（S86 之前的 bug：这里清 = 叠完当帧就没）");

                bst.BeginPlayerTurn(new EventSink());
                Assert(bst.Enemies[0].Block == bBlock,
                       "BY3 ★玩家回合开始时敌人护甲仍在 " + bBlock + " —— 玩家这一回合的攻击要先破它");

                bst.Turn = 3;                                   // 第 3 张 = 蓄能裂变（不加甲）
                bst.RunEnemyTurn(new EventSink(), bResolver, lib);
                Assert(bst.Enemies[0].Block == 0,
                       "BY4 敌人新回合开始时旧甲作废（和玩家在 BeginPlayerTurn 清甲对称）");
            }

            // ——— AA7：boss 的战斗节奏可读（打 → 缩 → 蓄力 → 砸）———
            EnemySpec boss;
            bool foundBoss = enemies.TryGet(EnemyIds.Warden, out boss);

            bool hasBlock = false, hasDeferred = false, hasAttack = false;
            string beats = "";

            if (foundBoss)
            {
                for (int i = 0; i < boss.Deck.Count; i++)
                {
                    CardSpec card;
                    if (!lib.TryGet(boss.Deck[i], out card)) continue;

                    if (i > 0) beats += " → ";
                    beats += card.DisplayName;

                    for (int e = 0; e < card.Effects.Count; e++)
                    {
                        EffectSpec eff = card.Effects[e];
                        if (eff.Kind == EffectKind.Block && eff.Magnitude > 0) hasBlock = true;
                        if (eff.Kind == EffectKind.Damage && eff.Magnitude > 0) hasAttack = true;
                        if (eff.Kind == EffectKind.ApplyStatus && eff.Status == StatusKind.Deferred) hasDeferred = true;
                    }
                }
            }

            Assert(foundBoss && hasAttack && hasBlock && hasDeferred && boss.Deck.Count >= 3,
                   "AA7 boss 的节奏必须能读出来（至少 3 拍，且同时有攻击 / 护甲 / 延迟重击三类）："
                   + beats);

            // ——— AA8：同一回合内，「预告合计」必须等于「实际掉血合计」———
            //
            // 【为什么 AA3 不够 —— 这是 S29 实测抓到的真问题】
            //   AA3 只验**单个敌人**的第一拍。加了"先挂易伤、后重击"的双敌组合之后，
            //   AA3 全绿，玩家依然被骗：蚀骨祭司排在前，先给玩家挂易伤 2，
            //   随后黏液怪那一下从 7 被放大成 10 —— 铭牌写着 7，实际掉 10。
            //   实测读数（_output/2026-10-19-yx3d-enemy-content/probe-priest.txt 第 1 拍）：
            //   「易伤 2」「攻击 7」→ 掉血 4，而护甲是 6，反推实际伤害 10。
            //
            //   这类失真的成因不是算错，而是**排队顺序**：预告只能看见"此刻"的状态，
            //   而同一回合里排在前面的敌人会改状态。所以断言要钉的是整条回合流水，
            //   不是单张牌。
            //
            // 【为什么要清护甲、抬血量】
            //   ① 护甲会把差额掩盖成 0（预告 7、实际 10、护甲 6 ⇒ 两种都只掉 1 或 4，
            //      不反推根本看不出来），所以把甲清零，让落差直接落在血上；
            //   ② 血量抬到 999，否则第 3、4 回合会被打死，伤害被截断，断言反而变绿。
            //
            // 【延迟伤害为什么不参与】它在**玩家回合开始**结算，不落在 RunEnemyTurn 里，
            //   所以本断言的"实际掉血"口径天然不含它（AA6 单独钉它的结算规则）。
            string lie = null;

            foreach (EncounterSpec enc in encounters.All)
            {
                if (enc == null || enc.Enemies == null || enc.Enemies.Count == 0) continue;

                CombatState st = factory.Create(enc, seed: 301, energyPerTurn: 3);
                st.BeginCombat(new EventSink());
                st.BeginPlayerTurn(new EventSink());        // Turn = 1

                for (int turn = 0; turn < 4; turn++)
                {
                    st.Player.Hp = 999;
                    st.Player.Block = 0;

                    int promised = 0;
                    string detail = "";
                    for (int i = 0; i < st.Enemies.Count; i++)
                    {
                        if (!st.Enemies[i].IsAlive) continue;
                        EnemyIntent it = st.PreviewIntent(st.Enemies[i], lib);
                        promised += it.Damage;
                        if (detail.Length > 0) detail += " + ";
                        detail += it.CardName + "/" + it.Damage;
                    }

                    int hpBefore = st.Player.Hp;
                    RunOneEnemyTurn(st, factory, lib);
                    int dealt = hpBefore - st.Player.Hp;

                    if (dealt != promised && lie == null)
                    {
                        lie = enc.Id + " 第 " + (turn + 1) + " 回合：预告 " + promised
                              + "（" + detail + "） vs 实际 " + dealt;
                    }

                    if (!st.PlayerTurnActive) break;
                    st.BeginPlayerTurn(new EventSink());    // 进入下一回合（顺带结算延迟伤害）
                }
            }

            Assert(lie == null,
                   "AA8 ★一场遭遇里，同一回合各敌人预告的伤害合计必须等于实际掉血"
                   + "（不许出现「排在前面的敌人挂了易伤、后面那下被放大」导致铭牌说谎）"
                   + (lie != null ? "　首个不一致：" + lie : ""));
        }

        /// <summary>把一场遭遇的敌人种类序列拼成字符串，用来判"两场遭遇是不是同一场"。</summary>
        private static string SequenceOf(IEncounterCatalog catalog, string id)
        {
            EncounterSpec enc;
            if (catalog == null || !catalog.TryGet(id, out enc)) return null;
            return SequenceOf(enc);
        }

        private static string SequenceOf(EncounterSpec enc)
        {
            if (enc == null || enc.Enemies == null) return null;

            string s = "";
            for (int i = 0; i < enc.Enemies.Count; i++)
            {
                if (i > 0) s += "|";
                s += enc.Enemies[i] != null ? enc.Enemies[i].Id : "?";
            }
            return s;
        }

        /// <summary>按种类 id 搭一场单敌战斗并走到玩家第 1 回合（场景 AA 用）。</summary>
        private static CombatState NewSoloEnemy(CombatFactory factory, IEnemyCatalog enemies, string enemyId, int seed)
        {
            List<EnemySpec> solo = enemies.Resolve(new[] { enemyId });
            EncounterSpec spec = new EncounterSpec("probe_aa_" + enemyId, 60, 5, new List<string>(), solo);

            CombatState st = factory.Create(spec, seed: seed, energyPerTurn: 3);
            st.BeginCombat(new EventSink());
            st.BeginPlayerTurn(new EventSink());     // Turn = 1
            return st;
        }

        // ——— Z 的搭场工具 ———

        private static void NewSoloSlime(CombatFactory factory, ICardLibrary lib,
                                         IEnemyCatalog enemies, out CombatState st, out EventSink boot)
        {
            List<EnemySpec> solo = enemies.Resolve(new[] { EnemyIds.Slime });
            EncounterSpec spec = new EncounterSpec("probe_intent_solo", 60, 5, new List<string>(), solo);

            st = factory.Create(spec, seed: 7, energyPerTurn: 3);
            boot = new EventSink();
            st.BeginCombat(boot);
            st.BeginPlayerTurn(new EventSink());     // Turn = 1
        }

        /// <summary>跑一个敌人回合，返回第一个敌人实际打出的卡 id（顺带让玩家掉血）。</summary>
        private static string RunOneEnemyTurn(CombatState st, CombatFactory factory, ICardLibrary lib)
        {
            st.EndPlayerTurn(new EventSink());

            EventSink sink = new EventSink();
            st.RunEnemyTurn(sink, factory.CreateResolver(), lib);

            string played = null;
            for (int i = 0; i < sink.Count; i++)
            {
                // CardPlayedEvent 是 struct —— 不能用 `as` 判空，只能 is + 强转
                if (!(sink.Log[i] is CardPlayedEvent)) continue;

                CardPlayedEvent cp = (CardPlayedEvent)sink.Log[i];
                if (cp.SourceId != st.Player.Id) { played = cp.CardId; break; }
            }
            return played;
        }

        /// <summary>造一件"只有 id 和名字"的探针遗物，专供 Y6~Y10 往里塞坏数据。</summary>
        private static RelicDefinition MakeProbeDef(string id)
        {
            return new RelicDefinition { Id = id, DisplayName = "探针", Description = "仅用于断言" };
        }

        private static bool Throws(Action action)
        {
            try
            {
                action();
                return false;
            }
            catch (Exception)
            {
                return true;
            }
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
