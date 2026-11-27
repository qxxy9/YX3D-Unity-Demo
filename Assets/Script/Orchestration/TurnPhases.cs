// L3 编排层 · 回合阶段对象（纯 C#）
//
// 依据：架构设计.md Q1 —— "每个阶段是独立 ITurnPhase 对象，不是 switch(phase) 的 case"。
// 阶段序列：CombatStart → TurnStart → PlayerAction → EnemyTurn → Cleanup →（回 TurnStart 或 结束）
//
// 驱动方式是 **poll**（每帧 Tick + IsComplete），不是 async/await。
// 理由：本工程没装 UniTask，而 async 的取消/异常传播在这个规模下是纯负担。
// 将来真需要"等动画播完才进下一阶段"，把 IsComplete 的来源从"标志位"换成"表现层回调"即可，
// 阶段对象本身不用改。

using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public interface ITurnPhase
    {
        string Name { get; }
        void Enter();
        void Tick(float deltaTime);

        /// <summary>本阶段是否已完成。完成后阶段机会调 Exit 并走到下一个。</summary>
        bool IsComplete { get; }

        void Exit();
    }

    /// <summary>开战：只做"洗牌 + 发 CombatStarted"这类轻量准备，重逻辑在逻辑层服务里。</summary>
    public sealed class CombatStartPhase : ITurnPhase
    {
        private readonly CombatManager _combat;

        public CombatStartPhase(CombatManager combat) { _combat = combat; }

        public string Name { get { return "开战"; } }

        public bool IsComplete { get; private set; }

        public void Enter()
        {
            _combat.PhaseLabel = Name;
            _combat.NotePhase(Name);

            // 【★ 每个阶段进入时都要重置完成标志】
            // IsComplete 是 private set 的自动属性，一旦为 true 就永远是 true。
            // 少了这一行，该阶段只有**第一次**会真的执行，之后每次进入都被当成已完成、
            // 被阶段机瞬间跳过（"只有第一回合有敌人回合"就是这么来的）。
            IsComplete = false;
            _combat.BeginCombat();
            IsComplete = true;
        }

        public void Tick(float deltaTime) { }

        public void Exit() { }
    }

    /// <summary>回合开始：回合数 +1、能量回满、护甲清零、抽牌。</summary>
    public sealed class TurnStartPhase : ITurnPhase
    {
        private readonly CombatManager _combat;

        public TurnStartPhase(CombatManager combat) { _combat = combat; }

        public string Name { get { return "回合开始"; } }

        public bool IsComplete { get; private set; }

        public void Enter()
        {
            _combat.PhaseLabel = Name;
            _combat.NotePhase(Name);

            // 【★ 每个阶段进入时都要重置完成标志】
            // IsComplete 是 private set 的自动属性，一旦为 true 就永远是 true。
            // 少了这一行，该阶段只有**第一次**会真的执行，之后每次进入都被当成已完成、
            // 被阶段机瞬间跳过（"只有第一回合有敌人回合"就是这么来的）。
            IsComplete = false;
            _combat.BeginPlayerTurn();
            IsComplete = true;
        }

        public void Tick(float deltaTime) { }

        public void Exit() { }
    }

    /// <summary>
    /// 玩家行动：本阶段自己就是"等请求"的状态 —— 消费 PlayerActionQueue，直到有人喊结束回合。
    /// 出牌与结束回合都由表现层投意图进来，本类不碰 UI。
    /// </summary>
    public sealed class PlayerActionPhase : ITurnPhase
    {
        private readonly CombatManager _combat;
        private readonly PlayerActionQueue _actions;

        public PlayerActionPhase(CombatManager combat, PlayerActionQueue actions)
        {
            _combat = combat;
            _actions = actions;
        }

        public string Name { get { return "玩家行动"; } }

        public bool IsComplete { get; private set; }

        public void Enter()
        {
            _combat.PhaseLabel = Name;
            _combat.NotePhase(Name);

            // 【★ 每个阶段进入时都要重置完成标志】
            // IsComplete 是 private set 的自动属性，一旦为 true 就永远是 true。
            // 少了这一行，该阶段只有**第一次**会真的执行，之后每次进入都被当成已完成、
            // 被阶段机瞬间跳过（"只有第一回合有敌人回合"就是这么来的）。
            IsComplete = false;
            IsComplete = false;

            // 【★ 每回合开始清一次残留意图，2026-10-27】
            // 玩家在敌人回合/动画期间狂点"结束回合"，那些点击会堆在队列里，
            // 一等回到玩家回合就被立即消费 ⇒ **刚开局就结束回合**，看起来像"跳回合"。
            // 一次行动只该由一个意图推动，所以进玩家阶段时把队列清空。
            _actions.Clear();
        }

        public void Tick(float deltaTime)
        {
            // 表现层还在播上一拍（结束回合扫牌 / 敌人扑击）→ 本帧不消费任何意图。
            // 这样"点得再快"也只会积压成一次（入队侧还有一道丢弃），不会跳回合。
            if (_combat.PresentationBusy != null && _combat.PresentationBusy()) return;

            if (_combat.IsOver)
            {
                IsComplete = true;
                return;
            }

            // 一帧最多消化 8 个意图，防 UI 连点把一帧塞满
            int guard = 0;
            while (guard++ < 8)
            {
                PlayerActionIntent intent;
                if (!_actions.TryDequeue(out intent)) return;

                switch (intent.Kind)
                {
                    case PlayerActionKind.PlayCard:
                        {
                            string reason;
                            if (!_combat.TryPlayCard(intent.CardUid, intent.TargetId, out reason))
                            {
                                _combat.PhaseLabel = "出牌被拒：" + reason;
                                _combat.NoteReject(reason);
                            }

                            // 打出了「发现」牌：本帧不要再消费后续意图。
                            // 同帧要是还排着「结束回合」，就会把回合推给敌人 —— 而模态还没弹出来。
                            if (_combat.HasPendingDiscover) return;

                            break;
                        }

                    case PlayerActionKind.PickHandCard:
                        {
                            string pickReason;
                            if (!_combat.TryPickHandCard(intent.CardUid, out pickReason))
                            {
                                _combat.PhaseLabel = "选牌被拒：" + pickReason;
                                _combat.NoteReject(pickReason);
                            }
                            break;
                        }

                    case PlayerActionKind.FinishHandPick:
                        {
                            string finishReason;
                            if (!_combat.TryFinishHandPick(out finishReason))
                            {
                                // 没选满（Exactly）—— 提示但不结束，玩家必须继续选
                                if (!string.IsNullOrEmpty(finishReason))
                                {
                                    _combat.PhaseLabel = "选牌被拒：" + finishReason;
                                    _combat.NoteReject(finishReason);
                                }
                            }
                            break;
                        }

                    case PlayerActionKind.PickDiscardCard:
                        {
                            string discardReason;
                            if (!_combat.TryPickDiscardCard(intent.CardUid, out discardReason))
                            {
                                _combat.PhaseLabel = "打捞被拒：" + discardReason;
                                _combat.NoteReject(discardReason);
                            }
                            break;
                        }

                    case PlayerActionKind.EndTurn:
                        // 选牌没完成时不许结束回合：否则 Exactly 的"代价"可以被跳过。
                        if (_combat.HasPendingHandPick)
                        {
                            _combat.PhaseLabel = "还有选牌没有完成";
                            return;
                        }

                        // 弃牌堆选取同理：没选完就结束回合，等于玩家白白浪费一次打捞机会，
                        // 而待办会跨回合留着 —— 那种状态谁也说不清该怎么收场。
                        if (_combat.HasPendingDiscardPick)
                        {
                            _combat.PhaseLabel = "还要从弃牌堆选一张";
                            return;
                        }

                        IsComplete = true;
                        return;
                }

                if (_combat.IsOver)
                {
                    IsComplete = true;
                    return;
                }
            }
        }

        public void Exit() { }
    }

    /// <summary>
    /// 回合结束（S34）：一个**真实存在**的阶段，夹在玩家行动与敌人回合之间。
    ///
    /// 【为什么必须是阶段，而不是"从外部观察回合数变化再补一拍"】
    /// 上一版就是这么干的：宿主每帧比对 `State.Turn` 有没有变，变了就补一拍停顿。
    /// 那是**观察式**的 —— 观察到就停、观察不到就不停，且依赖帧序。
    /// 实测表现就是"前两三回合有停顿，后面没有"：一次没观察到，这一拍就永久丢了。
    ///
    /// 现在是**结构性**的：只要玩家结束回合，这个阶段一定会进入，停顿一定发生。
    /// 动画挂它的 `PhaseLabel`（或 `CombatBeatPlayer`）即可，不依赖任何比对。
    /// </summary>
    public sealed class TurnEndPhase : ITurnPhase
    {
        private readonly CombatManager _combat;

        private float _elapsed;
        private float _minSeconds;
        private int _frames;

        /// <summary>
        /// 至少经过多少帧。
        ///
        /// 【为什么光有秒不够】2026-11-05 日志证据：`回合结束 #8 @18.33` 与
        /// `阶段 → 敌人回合 @18.33` **时间相同** —— 两个阶段在同一帧里走完了。
        /// 原因是按秒累积：帧率低时 dt 接近 0.5 s，一帧就超过 0.35 s 的下限，
        /// 于是"停顿"在高帧率下存在、低帧率下直接消失（用户看到的正是这种时有时无）。
        /// 帧数是"看得见"的度量：再快也得过 3 帧，玩家才有机会看到这一拍。
        /// </summary>
        private const int MinFrames = 3;

        public TurnEndPhase(CombatManager combat) { _combat = combat; }

        public string Name { get { return "回合结束"; } }

        public bool IsComplete { get; private set; }

        public void Enter()
        {
            _combat.PhaseLabel = Name;
            _combat.NotePhase(Name);

            // 【★ 每个阶段进入时都要重置完成标志】
            // IsComplete 是 private set 的自动属性，一旦为 true 就永远是 true。
            // 少了这一行，该阶段只有**第一次**会真的执行，之后每次进入都被当成已完成、
            // 被阶段机瞬间跳过（"只有第一回合有敌人回合"就是这么来的）。
            IsComplete = false;
            _elapsed = 0f;

            // 【★ 写死 0.35 s，不再从 CombatManager 读】
            // 读外部传值的那一版在真机上**完全没有停顿**，而日志显示闸门是挂上的 ——
            // 说明"传值"这条链上有一环没生效（谁传、什么时候传，我没法在编辑器外面验）。
            // 停顿是这一阶段的**固有属性**：它存在的理由就是"让玩家看清这一拍结束"。
            // 所以不再可配。无头测试照常跑（下面 verify 会说它有没有拖慢断言）。
            _minSeconds = TurnTempo.TurnEndSeconds;
            _frames = 0;

            // 【★ 必须重置】IsComplete 是 private set 的自动属性，一旦为 true 就永远是 true。
            // 上一版我在替换 Enter 里的逻辑时把这个重置弄丢了 —— 于是**只有第一回合**这个阶段
            // 真的跑（初始 false），之后每次进入都是"已完成"，被阶段机瞬间跳过：
            // 没有停顿、敌人回合零时长。用户反馈的"只有第一回合有敌人回合"就是它。
            IsComplete = false;

            _combat.TurnEndsSeen++;

            // 【★ 2026-11-05：把"结束玩家回合"提到这里】
            // 原先它在 EnemyTurnPhase.Enter() 里 —— 于是整个"回合结束"阶段期间
            // `State.PlayerTurnActive` 仍是 true，UI 那边判定"你还能行动"⇒ 按钮可点。
            // 玩家点下来的意图排进队列，等新回合开始被消费 ⇒ **那个回合等于没打**，
            // 表现就是"连续点会跳回合"。用户反馈了四轮，根子在这里。
            //
            // 语义上也该如此：回合结束 = 玩家不能再行动，而不是"敌人开始动之后才不能"。
            _combat.EndPlayerTurn();

            if (_minSeconds <= 0f) IsComplete = true;
        }

        public void Tick(float deltaTime)
        {
            if (IsComplete) return;

            _elapsed += deltaTime;
            _frames++;

            // 表现层还在播（扫牌动画）就不算这一拍结束。
            if (_combat.PresentationBusy != null && _combat.PresentationBusy()) return;
            if (_frames < MinFrames) return;
            if (_elapsed < _minSeconds) return;

            IsComplete = true;
        }

        public void Exit() { }
    }

    /// <summary>
    /// 敌人回合：所有存活敌人依次行动。
    ///
    /// 【S34：从"瞬间完成"改成"有下限的一拍"】
    /// 原先 `Enter()` 里跑完 `RunEnemyTurn()` 就立刻 `IsComplete = true`，
    /// 于是"结束回合"到"下一回合开始"发生在**同一帧**：
    /// 连点几次就把好几轮的伤害一起结算，而表现在播第一轮 —— 玩家看到的是"血量突然掉一大截"。
    ///
    /// 现在这一阶段至少持续 `EnemyTurnMinSeconds`（由表现层给值），并且等
    /// `PresentationBusy` 落下来才结束。**动画本身还没做**，但阶段和时长是真实的。
    /// </summary>
    public sealed class EnemyTurnPhase : ITurnPhase
    {
        private readonly CombatManager _combat;

        private float _elapsed;
        private float _minSeconds;
        private int _frames;

        /// <summary>至少经过多少帧（理由同 TurnEndPhase：低帧率下秒数会被一帧吃掉）。</summary>
        private const int MinFrames = 4;

        public EnemyTurnPhase(CombatManager combat) { _combat = combat; }

        public string Name { get { return "敌人回合"; } }

        public bool IsComplete { get; private set; }

        public void Enter()
        {
            _combat.PhaseLabel = Name;
            _combat.NotePhase(Name);

            // 【★ 每个阶段进入时都要重置完成标志】
            // IsComplete 是 private set 的自动属性，一旦为 true 就永远是 true。
            // 少了这一行，该阶段只有**第一次**会真的执行，之后每次进入都被当成已完成、
            // 被阶段机瞬间跳过（"只有第一回合有敌人回合"就是这么来的）。
            IsComplete = false;

            // EndPlayerTurn 已移到 TurnEndPhase（回合结束时立刻交出行动权）。
            // 这里再调一次会重复弃牌/重复触发回合结束效果。
            _combat.RunEnemyTurn();

            _elapsed = 0f;
            _frames = 0;

            // 【★ 写死 0.55 s，不再从 CombatManager 读】
            // 和 TurnEndPhase 同样的理由：读外部传值的那条链在真机上没生效
            // （11-05 录像证据：6 秒内过了 11 个回合，说明敌人回合仍是瞬时的）。
            // 敌人出手必须有可见的长度，否则结束回合就是一路绿灯。
            _minSeconds = TurnTempo.EnemyTurnSeconds;

            // 同上：不重置的话，第二回合起这个阶段会被当成"已完成"直接跳过。
            IsComplete = false;
        }

        public void Tick(float deltaTime)
        {
            if (IsComplete) return;

            _elapsed += deltaTime;
            _frames++;

            if (_combat.PresentationBusy != null && _combat.PresentationBusy()) return;
            if (_frames < MinFrames) return;
            if (_elapsed < _minSeconds) return;

            IsComplete = true;
        }

        public void Exit() { }
    }

    /// <summary>
    /// 清算：护甲清零、状态衰减、判胜负，并告诉阶段机"循环回回合开始"还是"收工"。
    /// 循环与终止的决定权在阶段机，本类只提要求。
    /// </summary>
    public sealed class CleanupPhase : ITurnPhase
    {
        private readonly CombatManager _combat;
        private readonly TurnPhaseMachine _machine;

        public CleanupPhase(CombatManager combat, TurnPhaseMachine machine)
        {
            _combat = combat;
            _machine = machine;
        }

        public string Name { get { return "清算"; } }

        public bool IsComplete { get; private set; }

        public void Enter()
        {
            _combat.PhaseLabel = Name;
            _combat.NotePhase(Name);

            // 【★ 每个阶段进入时都要重置完成标志】
            // IsComplete 是 private set 的自动属性，一旦为 true 就永远是 true。
            // 少了这一行，该阶段只有**第一次**会真的执行，之后每次进入都被当成已完成、
            // 被阶段机瞬间跳过（"只有第一回合有敌人回合"就是这么来的）。
            IsComplete = false;
            _combat.Cleanup();

            if (_combat.EvaluateOutcome())
            {
                _combat.PhaseLabel = _combat.Outcome == CombatOutcome.Victory ? "胜利" : "败北";
                _machine.RequestStop();
            }
            else
            {
                _machine.RequestLoop();
            }

            IsComplete = true;
        }

        public void Tick(float deltaTime) { }

        public void Exit() { }
    }
}
