// L3 编排层 · 战斗门面（纯 C#）
//
// 定位（架构设计.md Q1 定死的分工）：
//   CombatManager = 门面 + 数据所有者。对外 PlayCard / EndTurn，内部只"改数据 + 发事件"，
//                   **不做流程调度** —— 什么时候该轮到谁，是 TurnPhaseMachine 的事。
//   TurnPhaseMachine = 编排者。只管阶段顺序，不懂卡牌规则。
//
// 两者合起来替代"一个巨型 Manager + switch(phase)"那种会长成 800 行禁区的东西。
//
// 另一个关键：逻辑瞬时结算产出事件流水，表现层异步播。
// 这里的 Transcript 就是那条流水；表现层读完就走，逻辑层不等动画。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public sealed class CombatManager
    {

        /// <summary>
        /// 表现层是不是还在播（S34）。**为真时逻辑不许推进到下一阶段**。
        ///
        /// 【为什么闸门挂在这里而不是 CombatContext】阶段机（TurnPhases）手里拿的就是
        /// CombatManager —— 闸门必须放在"谁需要它谁就够得着"的地方，否则得改一整套构造签名。
        /// 无头测试不设它（null），行为与之前完全一致。
        /// </summary>
        public System.Func<bool> PresentationBusy;

        /// <summary>
        /// 敌人回合最短时长（秒）。0 = 立即完成（无头测试默认）。
        ///
        /// 原先敌人回合在 Enter 里一次跑完并当场完成 ⇒ "结束回合"与"下一回合开始"同帧，
        /// 连点就把好几轮伤害瞬间结算，而界面还在播第一轮。给它一个下限，回合之间才有一拍呼吸。
        /// </summary>
        public float EnemyTurnMinSeconds;

        /// <summary>
        /// 「回合结束」这一阶段的最短时长（秒）。0 = 立即完成（无头测试默认）。
        ///
        /// 【为什么要有一个独立的阶段，而不是"在敌人回合前面等一会儿"】
        /// 结束回合是一次**独立的动作**：手牌要扫走、状态要收尾、敌人才动。
        /// 把它塞进"敌人回合"的开头，会让"敌人回合"这个名字同时表示两件事，
        /// 以后想给扫牌加动画就得去敌人回合里找插点。
        /// </summary>
        public float TurnEndMinSeconds;

        /// <summary>
        /// 「回合结束」阶段进入过几次（S34）。**给表现层做证据用**：
        /// 上一次"停顿没有发生"的排查里，唯一能确定的事实是"日志没出现"，
        /// 但分不清是"阶段没进"还是"进了没停"。有了这个计数就能分开。
        /// </summary>
        public int TurnEndsSeen;

        /// <summary>
        /// 阶段进入轨迹（S36）。每次 phase.Enter 追加一条。
        ///
        /// 【为什么不是"每帧读 PhaseLabel"】那样会漏：一帧内可以走完
        /// 玩家行动 → 回合结束 → 敌人回合 → 清算 → 回合开始 → 玩家行动，
        /// 采样只看到首尾同一个 label，中间全没了 —— 上次就是被这个骗过，
        /// 误判成"没有敌人回合"。轨迹是**按进入顺序累积**的，一帧内多少次都留得下。
        /// </summary>
        public readonly List<string> PhaseTrail = new List<string>();

        public void NotePhase(string name)
        {
            PhaseTrail.Add(name);
        }
        private readonly ICardLibrary _library;
        private readonly CardResolver _resolver;

        /// <summary>事件流水（给表现层播）。按顺序只增不改，表现层自己维护读指针。</summary>
        private readonly List<IGameEvent> _events = new List<IGameEvent>();

        private int _readIndex;

        public CombatState State { get; private set; }

        /// <summary>当前阶段名，仅用于 HUD 显示。</summary>
        public string PhaseLabel { get; set; }

        public CombatManager(ICardLibrary library, CardResolver resolver)
        {
            _library = library;
            _resolver = resolver;
        }

        public ICardLibrary Library { get { return _library; } }

        /// <summary>
        /// 打出了「发现」牌之后挂在这里的池 id。
        ///
        /// 【为什么是"挂起一个字段"而不是"在出牌里直接推模态"】
        /// 本类是门面 + 数据所有者，只改数据、不做流程调度（见文件头）——
        /// "把一次待办变成 ModeRequest" 是 CombatMode 在安全点做的事。
        ///
        /// 【为什么不在这里同时存"选择结果"】选择结果**不回**这张牌的效果链
        /// （它只是"往手牌里加一张"），所以这里不需要任何"等结果"的机制。
        /// 这是本设计与"卡牌效果触发嵌套选择"那种贵做法的分界线。
        /// </summary>
        public string PendingDiscoverPoolId { get; set; }

        public bool HasPendingDiscover { get { return !string.IsNullOrEmpty(PendingDiscoverPoolId); } }

        public void Attach(CombatState state)
        {
            State = state;
            _events.Clear();
            _readIndex = 0;
            PendingDiscoverPoolId = null;
        }

        // ————————————————————————————————————————————————
        //  事件流水的读取口（表现层用）
        // ————————————————————————————————————————————————

        public int EventCount { get { return _events.Count; } }

        public int UnreadCount { get { return _events.Count - _readIndex; } }

        public bool TryReadNext(out IGameEvent evt)
        {
            if (_readIndex >= _events.Count)
            {
                evt = null;
                return false;
            }
            evt = _events[_readIndex];
            _readIndex++;
            return true;
        }

        public void MarkAllRead()
        {
            _readIndex = _events.Count;
        }

        // ————————————————————————————————————————————————
        //  状态查询
        // ————————————————————————————————————————————————

        public CombatOutcome Outcome { get { return State != null ? State.Outcome : CombatOutcome.Ongoing; } }

        public bool IsOver { get { return State != null && State.Outcome != CombatOutcome.Ongoing; } }

        public bool PlayerTurnActive { get { return State != null && State.PlayerTurnActive; } }

        public CardSpec GetSpec(CardInstance card)
        {
            if (card == null) return null;
            CardSpec spec;
            return _library.TryGet(card.DefId, out spec) ? spec : null;
        }

        public CardSpec GetSpec(string defId)
        {
            CardSpec spec;
            return _library.TryGet(defId, out spec) ? spec : null;
        }

        public bool CanPlay(CardInstance card, out string reason)
        {
            CardSpec spec;
            return _resolver.CanPlay(State, card, out spec, out reason);
        }

        // ————————————————————————————————————————————————
        //  原子操作 —— 由阶段对象按顺序调用
        // ————————————————————————————————————————————————

        public void BeginCombat()
        {
            Absorb(Run(delegate (EventSink s) { State.BeginCombat(s); }));
        }

        public void BeginPlayerTurn()
        {
            Absorb(Run(delegate (EventSink s) { State.BeginPlayerTurn(s); }));
        }

        public void EndPlayerTurn()
        {
            Absorb(Run(delegate (EventSink s) { State.EndPlayerTurn(s); }));
        }

        public void RunEnemyTurn()
        {
            Absorb(Run(delegate (EventSink s) { State.RunEnemyTurn(s, _resolver, _library); }));

            // 与出牌对称：玩家可能被这一轮打死，也该立刻结束，不必拖到 Cleanup。
            EvaluateOutcome();
        }

        public void Cleanup()
        {
            Absorb(Run(delegate (EventSink s) { State.Cleanup(s); }));
        }

        public bool EvaluateOutcome()
        {
            EventSink sink = new EventSink();
            bool over = State.EvaluateOutcome(sink);
            Absorb(sink);
            return over;
        }

        /// <summary>玩家出牌。非法出牌不产生事件，reason 说明原因（HUD 可显示）。</summary>
        public bool TryPlayCard(int cardUid, string targetId, out string reason)
        {
            reason = null;

            // 上一次「发现」还没选完 → 不许再出牌。
            // 不拦的话同一个阶段能连出好几张，而每次都会挂上一个待办的选择，
            // 后一个会盖掉前一个（Commit 每次只认一个请求）—— 表现为"少了两次选择"。
            if (HasPendingDiscover)
            {
                reason = "还有一次选择没有完成";
                return false;
            }

            CardInstance card = State != null ? State.FindInHand(cardUid) : null;
            if (card == null)
            {
                reason = "手牌里没有 uid=" + cardUid;
                return false;
            }

            CardSpec spec;
            if (!_resolver.CanPlay(State, card, out spec, out reason)) return false;

            EventSink sink = _resolver.ResolvePlayCard(State, card, targetId);
            Absorb(sink);

            // 这张牌要是「发现」牌，它自己的结算已经在这里结束了（扣费、进弃牌堆都做完了），
            // 剩下的只是一句"还欠玩家一次选牌"。谁来把它变成请求，是 CombatMode 的事。
            if (!string.IsNullOrEmpty(spec.DiscoverPoolId))
            {
                PendingDiscoverPoolId = spec.DiscoverPoolId;
            }

            // 出牌是玩家唯一能造成伤害的入口 —— 打完立刻重算胜负。
            // 少了这一条，"打死最后一个敌人"要一直等到 Cleanup 阶段才判胜，
            // 玩家必须再点一次「结束回合」才能脱离战斗（且当回合手牌会被白弃）。
            EvaluateOutcome();
            return true;
        }

        // ————————————————————————————————————————————————

        private delegate void SinkAction(EventSink sink);

        private static EventSink Run(SinkAction action)
        {
            EventSink sink = new EventSink();
            action(sink);
            return sink;
        }

        private void Absorb(EventSink sink)
        {
            if (sink == null) return;
            for (int i = 0; i < sink.Count; i++)
            {
                _events.Add(sink.Log[i]);
            }
        }
    }
}
