// L3 编排层 · 战斗模式
//
// 这是"GameMode 只管编排"的示范：它自己不懂卡牌规则、不懂伤害公式，
// 只负责 ① 建一场战斗 ② 把回合阶段机装好并驱动 ③ 打完了发请求回探索。
//
// 注意它**不认识 Player**（那是 L4）。"让角色进入战斗状态"由 GameFlowHost 观测模式切换后去做 ——
// 依赖方向单向向下这条铁律就是靠这种分工守住的。

using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    /// <summary>进战斗时随 ModeRequest 一起传的负载。</summary>
    public sealed class CombatEntryPayload
    {
        public string NodeId;
        public string EncounterId;

        /// <summary>
        /// 打赢这一场之后掉几件遗物。0 = 不掉（绝大多数敌人节点）。
        ///
        /// 【为什么挂在负载上，而不是让 CombatMode 自己查"这是不是 boss"】
        /// 因为"哪个节点值得给遗物"是**内容**，不是规则。让 CombatMode 认识 NodeIds.Boss
        /// 就等于把地图表塞进了模式机 —— 下一张地图换个 boss 名字就得改这里。
        /// 负载是内容层已经拿着的那份数据（MapNodeSpec）的顺延。
        /// </summary>
        public int RewardRelicCount;

        /// <summary>
        /// 这场是不是"Boss 级"的掉落（S134）：是的话遗物优先从 Boss 池里抽。
        ///
        /// 【为什么也放在负载上】和 RewardRelicCount 同一个理由 ——
        /// "哪一场算 Boss"是内容的事实（MapNodeKind），不是模式的规则。
        /// 让 CombatMode 自己判断会把地图表塞进模式机。
        /// </summary>
        public bool BossRelic;

        public CombatEntryPayload(string nodeId, string encounterId, int rewardRelicCount = 0,
                                  bool bossRelic = false)
        {
            NodeId = nodeId;
            EncounterId = encounterId;
            RewardRelicCount = rewardRelicCount;
            BossRelic = bossRelic;
        }
    }

    public sealed class CombatMode : IGameMode
    {
        private readonly GameFlow _flow;

        private bool _exitPosted;

        /// <summary>本场赢了该掉几件遗物（进战斗时从负载抄下来）。</summary>
        private int _rewardRelicCount;

        /// <summary>这场掉落要不要优先给 Boss 池（S134）。</summary>
        private bool _rewardBossRelic;

        /// <summary>
        /// 这一场装配出来的钩子（S92）。只在退出时用一次 —— "战斗结束"型遗物
        /// （余烬之心：上限 −1）必须在这一场真的结束时才结算，不能进战斗时就扣。
        /// </summary>
        private CombatLoadout _loadout;

        public CombatMode(GameFlow flow) { _flow = flow; }

        public GameModeId Id { get { return GameModeId.Combat; } }

        public bool CanEnter(GameModeId from) { return true; }

        public void Enter(object payload)
        {
            _exitPosted = false;

            CombatEntryPayload entry = payload as CombatEntryPayload;
            _rewardRelicCount = entry != null ? entry.RewardRelicCount : 0;
            _rewardBossRelic = entry != null && entry.BossRelic;

            EncounterSpec spec = ResolveEncounter(entry);
            if (spec == null)
            {
                // 兜底不静默：遭遇配错必须看得见，否则会变成"点了没反应"
                _flow.Combat.End();
                return;
            }

            _flow.Run.CombatCount++;

            // ——— 战斗种子（S66 改成锚定节点）———
            //
            // 【原来是 Run.Seed + CombatCount × 101，问题是退出重进等于重摇】
            // 存档做成"节点级"之后（进入节点 ↔ 从头打这一场），CombatCount 每进一次就 +1，
            // 于是"起手不好 → 退出 → 重进"就能换一副新洗牌 —— 那是最典型的 scum。
            // 现在种子挂在**节点 id** 上：同一个节点、同一个种子，重进多少次洗牌都一样。
            //
            // 【为什么用自己写的 StableHash，而不是 string.GetHashCode】
            // 后者在 .NET Core 里每个进程随机化种子，跨进程结果不同 ——
            // 那正好会让"退出重进"重新变成重摇，而且没有任何编译期提示。
            //
            // 【注意用的是 entry.NodeId，不是 _flow.Combat.PendingNodeId】
            // 后者在下面几十行才赋值 —— 此刻读到的还是**上一场**的节点 id
            // （第一场甚至是 null）。这种"字段还没写就拿来用"的错不会报错，
            // 只会表现为"这一场的洗牌和上一场一模一样"。
            string seedNodeId = entry != null ? entry.NodeId : null;
            int nodeHash = StableHash.Of(seedNodeId);

            int seed = nodeHash != 0
                ? _flow.Run.Seed + nodeHash * 101
                : _flow.Run.Seed + _flow.Run.CombatCount * 101;   // 没挂节点时退回按场次派生

            // ——— 装配这一场（S24）———
            // 每场按当前遗物重建：新管线、新钩子实例。钩子带计数器，复用会把上一场的数带过来。
            CombatLoadout loadout = CombatLoadout.Build(_flow.Run.Relics, _flow.Relics);
            CombatFactory factory = _flow.Factory.WithDamage(loadout.CreateDamageService());

            // 传局内牌组（RunContext.Deck）而不是遭遇自带的牌组 ——
            // 否则休息处「升级」改的牌在战斗里看不见。见 CombatState 构造函数的说明。
            // 手牌上限与血量上限同理：局内值（派生自遗物）优先于遭遇默认。
            CombatState state = factory.Create(spec, seed, _flow.Run.EnergyPerTurn,
                                               _flow.Run.Deck, _flow.Run.HandSize,
                                               _flow.Run.PlayerMaxHp);
            state.Player.Hp = _flow.Run.PlayerHp > 0 ? _flow.Run.PlayerHp : _flow.Run.PlayerMaxHp;
            state.SetCombatHooks(loadout.CombatHooks);

            // S92：回合结束钩子（血怒护符那类"每回合都要发生"的遗物）。
            // 和 CombatHooks 分开装 —— 它们是两个时机，不是同一张表的两半。
            state.SetTurnEndHooks(loadout.TurnEndHooks);

            // 【为什么留一份到字段上】"战斗结束"钩子要在退出时跑，而那时 loadout 是局部的。
            // 它必须在这一场**结束时**才知道该扣什么（上限 −1），不能在 Enter 里跑。
            _loadout = loadout;

            CombatManager manager = new CombatManager(_flow.Library, factory.CreateResolver());
            manager.Attach(state);

            // 阶段对象全部新建：绝不复用，避免上一场战斗的阶段状态残留
            TurnPhaseMachine phases = new TurnPhaseMachine();
            phases.Add(new CombatStartPhase(manager));
            phases.Add(new TurnStartPhase(manager));
            phases.Add(new PlayerActionPhase(manager, _flow.Combat.Actions));
            phases.Add(new TurnEndPhase(manager));
            phases.Add(new EnemyTurnPhase(manager));
            phases.Add(new CleanupPhase(manager, phases));
            phases.SetLoopTarget(1);   // 循环回到"回合开始"
            phases.ShouldTerminate = delegate () { return manager.IsOver; };

            _flow.Combat.Begin(spec.Id, manager, phases);
            _flow.Combat.PendingNodeId = entry != null ? entry.NodeId : null;

            phases.Start();
        }

        public void Tick(float deltaTime)
        {
            if (!_flow.Combat.Active || _flow.Combat.Phases == null) return;

            _flow.Combat.Phases.Tick(deltaTime);

            TryPostPendingDiscover();

            if (_flow.Combat.Phases.Finished && !_exitPosted)
            {
                _exitPosted = true;

                _flow.Run.AbsorbCombatResult(_flow.Combat.Manager.State);

                // S92：战斗结束型遗物（余烬之心：上限 −1）在这里结算。
                // 顺序上必须在血量回写之后 —— 它改的是"局"的上限，而血量回写读的是这一场的终值。
                RunCombatEndHooks(_flow.Combat.Manager.State);

                // 金币（S31）：打赢就给。放在血量回写之后 —— 顺序不敏感，但和上面那条挨着读更清楚。
                // 数量来自 Run.CombatGoldReward（由内容层装配），这里不写死数字。
                if (_flow.Combat.Manager.Outcome == CombatOutcome.Victory)
                {
                    _flow.Run.GrantGold(_flow.Run.CombatGoldReward);

                    // 打赢的是"收尾这一层的那个节点" ⇒ 进下一层。
                    // 判定用的是装配进来的 BossNodeId，不是在核心层写死 "node_boss"。
                    if (!string.IsNullOrEmpty(_flow.Run.BossNodeId)
                        && _flow.Combat.PendingNodeId == _flow.Run.BossNodeId)
                    {
                        _flow.Run.AdvanceAct();
                    }
                }

                // 节点奖励（遗物）必须在回写血量**之后**发 —— 见 TryGrantNodeReward 的说明。
                TryGrantNodeReward();

                // 消耗是**整排**的：打赢了这一排的一个，另外两个不该继续拦你。
                // 排规则在 RunContext.ResolveNode 里（见那里的注释）。
                _flow.Run.ResolveNode(_flow.Combat.PendingNodeId);

                // 打赢了、而且这一局配了奖励规则 → 记一笔"还欠玩家一次选牌"。
                // 不在这里直接推模态：Commit 每次只认一个请求，而"回探索"这条优先级更高，
                // 奖励请求会被挤掉。真正的推送在 GameFlow.Tick 的安全点之后。
                _flow.Run.PendingCombatReward =
                    _flow.HasRewardPool && _flow.Combat.Manager.Outcome == CombatOutcome.Victory;

                // ——— 统计与结束通知（S69）———
                //
                // 【为什么计数放在"打赢"这一支】打输时敌人没倒，把它算进"击败数"会让
                // 结束界面写出"你击败了 1 个敌人"而玩家明明死在第一场。
                CombatOutcome outcome = _flow.Combat.Manager.Outcome;
                if (outcome == CombatOutcome.Victory)
                {
                    CombatState finished = _flow.Combat.Manager.State;
                    for (int i = 0; i < finished.Enemies.Count; i++)
                    {
                        if (!finished.Enemies[i].IsAlive) _flow.Run.EnemiesKilled++;
                    }
                }

                // 通知要在"回探索"请求之前发：表现层据此决定要不要弹结束界面，
                // 而弹界面这件事不该等模式机切换完再做（那时节点 id 已经没了）。
                if (_flow.CombatResolved != null)
                {
                    _flow.CombatResolved(outcome, _flow.Combat.PendingNodeId);
                }

                // 战斗结束不是"自己切模式"，而是发一个高优先级请求 —— 由安全点统一处理。
                // 优先级 100 保证它能压过同一帧里刚踩到的其他节点请求。
                _flow.Modes.Post(ModeRequest.EnterMode(
                    GameModeId.Exploration, "combat", ModePriority.CombatResolution, null));
            }
        }

        /// <summary>
        /// 战斗中打出了「发现」牌 → 该给它弹一次选择。
        ///
        /// 【为什么战斗中也能 PushModal】GameModeMachine.Commit 处理 PushModal 时
        /// **不检查当前模式** —— 模态是"压在稳态之上"的独立一层，战斗里当然也能压。
        ///
        /// 【为什么不需要"挂起 / 恢复"那套重入机制】
        /// 打出这张牌在 L3 里是**同步结束**的：扣费、进弃牌堆都当场做完，
        /// 它留下的只是一次待办请求；而选中的牌进手牌，**不回这张牌的效果链**。
        /// 所以不存在"结算到一半的状态"——阶段机与事件流水都不必支持重入。
        /// 这条界线值得记：**能同步收尾的选择，就不必做成挂起。**
        /// </summary>
        /// <summary>
        /// 节点奖励：打赢了、而且这个节点配了"掉遗物"→ 现在就发（S25）。
        ///
        /// 【为什么必须在 AbsorbCombatResult 之后】
        /// GrantRelic 会按"上限涨了多少"同步补当前血。先回写战斗结果，当前血才是这一场的真实值；
        /// 顺序反了，"打完只剩 40 血 + 捡到 +12 上限"就会补在旧的当前血上 —— 多回或少回一次，
        /// 而且偏的那几点会一路带到后面每一场，没有人会怀疑是这里。
        ///
        /// 【为什么事件流水写进 Choice.History，而不是自己留一份】
        /// 表现层已经在读那份流水（跨节点保留），HUD 的"最近发生了什么"就靠它。
        /// 这里再开一份，就会变成两处都能显示、两处都可能不同步。
        ///
        /// 【为什么也允许"没发出来"】
        /// 池子空了（六件全持有）是正常状态，不是错误。但**必须发一条 Declined 事件**：
        /// "打完了 boss 却什么都没掉"如果不解释，玩家只会以为是 bug。
        /// </summary>
        private void TryGrantNodeReward()
        {
            if (_rewardRelicCount <= 0) return;

            CombatManager manager = _flow.Combat.Manager;
            if (manager == null || manager.Outcome != CombatOutcome.Victory) return;

            EventSink sink = new EventSink();
            RelicDrops.Grant(_flow.Run, _rewardRelicCount, sink, _rewardBossRelic);
            _flow.Choice.Absorb(sink);
        }

        /// <summary>
        /// 战斗结束型遗物的结算（S92）。
        ///
        /// 【为什么放在这里，而不是 CombatState】它能改的是**一整局**的数据（生命上限），
        /// 而 CombatState 只认识这一场的参战者。绑定"战斗真的结束了"这个时刻，是 L3 的职责。
        /// </summary>
        private void RunCombatEndHooks(CombatState state)
        {
            if (_loadout == null) return;

            for (int i = 0; i < _loadout.CombatEndHooks.Count; i++)
            {
                _loadout.CombatEndHooks[i].OnCombatEnd(state, _flow.Run);
            }

            // 【立刻清掉】退出只有一次（_exitPosted 挡着），但"下一场复用上一场的钩子"
            // 是这类代码最经典的泄漏 —— 清空让它在结构上不可能发生。
            _loadout = null;
        }

        private void TryPostPendingDiscover()
        {
            CombatManager manager = _flow.Combat.Manager;
            if (manager == null) return;

            string poolId = manager.PendingDiscoverPoolId;
            if (string.IsNullOrEmpty(poolId)) return;

            // 已经有别的模态压着 → 再等一帧。别盖掉玩家正在进行的选择。
            if (_flow.Modes.HasModal) return;

            // 先清标志再发请求：请求本身只入队，真正弹栈发生在 Commit。
            manager.PendingDiscoverPoolId = null;

            _flow.Modes.Post(ModeRequest.PushModal(
                ModalId.CardChoice, "discover", ModePriority.Ui,
                CardChoicePayload.FromPool(poolId, CardPool.SourceCombatDiscover)));
        }

        public void Exit()
        {
            // 先停阶段机，再收摊：否则它会在战斗之外继续 Tick，
            // 反复把 PhaseLabel 写成"玩家行动"，让结束回合按钮反复可点（见 Stop 的说明）。
            if (_flow.Combat.Phases != null) _flow.Combat.Phases.Stop();

            _flow.Combat.End();
        }

        private EncounterSpec ResolveEncounter(CombatEntryPayload entry)
        {
            if (_flow.Encounters == null) return null;

            if (entry != null && !string.IsNullOrEmpty(entry.EncounterId))
            {
                EncounterSpec spec;
                if (_flow.Encounters.TryGet(entry.EncounterId, out spec)) return spec;
            }

            EncounterSpec fallback;
            return _flow.Encounters.TryGet(_flow.Encounters.DefaultId, out fallback) ? fallback : null;
        }
    }
}
