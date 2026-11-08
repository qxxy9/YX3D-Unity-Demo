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

        public CombatEntryPayload(string nodeId, string encounterId, int rewardRelicCount = 0)
        {
            NodeId = nodeId;
            EncounterId = encounterId;
            RewardRelicCount = rewardRelicCount;
        }
    }

    public sealed class CombatMode : IGameMode
    {
        private readonly GameFlow _flow;

        private bool _exitPosted;

        /// <summary>本场赢了该掉几件遗物（进战斗时从负载抄下来）。</summary>
        private int _rewardRelicCount;

        public CombatMode(GameFlow flow) { _flow = flow; }

        public GameModeId Id { get { return GameModeId.Combat; } }

        public bool CanEnter(GameModeId from) { return true; }

        public void Enter(object payload)
        {
            _exitPosted = false;

            CombatEntryPayload entry = payload as CombatEntryPayload;
            _rewardRelicCount = entry != null ? entry.RewardRelicCount : 0;

            EncounterSpec spec = ResolveEncounter(entry);
            if (spec == null)
            {
                // 兜底不静默：遭遇配错必须看得见，否则会变成"点了没反应"
                _flow.Combat.End();
                return;
            }

            _flow.Run.CombatCount++;

            int seed = _flow.Run.Seed + _flow.Run.CombatCount * 101;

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
            RelicDrops.Grant(_flow.Run, _rewardRelicCount, sink);
            _flow.Choice.Absorb(sink);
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
