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

        // ——— 手牌选牌待办（S56）———
        //
        // 和「发现」同一类东西：牌的结算已经一次跑完，只留下"还欠玩家一次选牌"。
        // 区别是结果**要作用在状态上**（把选中的牌消耗掉），所以这里多存了剩余张数。
        private HandPickSpec _pendingHandPick;
        private int _handPickLeft;

        public HandPickSpec PendingHandPick { get { return _pendingHandPick; } }
        public int HandPickLeft { get { return _handPickLeft; } }
        public bool HasPendingHandPick { get { return _pendingHandPick != null; } }

        /// <summary>挂一次选牌待办。手牌不够时**夹到实际张数** —— 否则 Exactly 规则永远选不满、死锁。</summary>
        private void BeginHandPick(HandPickSpec spec)
        {
            int available = State != null ? State.Hand.Count : 0;
            int count = spec.Count < available ? spec.Count : available;

            if (count <= 0)
            {
                _pendingHandPick = null;
                _handPickLeft = 0;
                return;
            }

            _pendingHandPick = spec;
            _handPickLeft = count;
        }

        private void ClearHandPick()
        {
            _pendingHandPick = null;
            _handPickLeft = 0;
        }

        /// <summary>选中一张手牌交给待办。ui 从意图通道来，测试可直接调。</summary>
        public bool TryPickHandCard(int uid, out string reason)
        {
            reason = null;

            if (!HasPendingHandPick) { reason = "现在不需要选牌"; return false; }
            if (State == null) { reason = "没有战斗状态"; return false; }

            CardInstance card = State.FindInHand(uid);
            if (card == null) { reason = "手牌里没有 uid=" + uid; return false; }

            EventSink sink = new EventSink();

            if (_pendingHandPick.Outcome == HandPickOutcome.Exhaust)
            {
                State.ExhaustCard(card, sink);
            }
            else
            {
                // 【S64：弃置的顺序是"离手 → 触发 → 进弃牌堆"】
                // 先离手，是因为"被弃置时抽 1 张"若在入堆后结算，会把这张牌自己抽回来
                // （与 S57 那个"打出的抽牌卡抽到自己"完全同一个形状）。
                // 进堆放在触发之后，于是触发期间它**不在任何牌堆里**，抽牌不会碰到它。
                State.Hand.Remove(card);
                _resolver.ResolveDiscardTriggers(State, card, sink);
                State.DiscardPile.Add(card);
            }

            Absorb(sink);

            _handPickLeft--;
            if (_handPickLeft <= 0) ClearHandPick();

            return true;
        }

        /// <summary>提前结束选牌。Exactly 规则在没选满时会被拒（那正是"代价"的意思）。</summary>
        public bool TryFinishHandPick(out string reason)
        {
            reason = null;

            if (!HasPendingHandPick) return false;

            if (_pendingHandPick.Rule == HandPickRule.Exactly && _handPickLeft > 0)
            {
                reason = "还要选 " + _handPickLeft + " 张";
                return false;
            }

            ClearHandPick();
            return true;
        }

        public bool HasPendingDiscover { get { return !string.IsNullOrEmpty(PendingDiscoverPoolId); } }

        // ——— 从弃牌堆选牌（S65）———
        //
        // 【为什么和"从手牌选牌"分成两套状态】来源和去向都不同：
        // 手牌选取是"付代价"（消耗/弃置），弃牌堆选取是"用资源"（放回牌堆顶）。
        // 合成一个"Picking"状态的话，UI 每次都要问"现在这一摊是哪一种"，
        // 而那正是最容易漏判的地方（手牌遮罩、按钮、结束回合各自都要判一次）。
        private int _discardPickLeft;

        /// <summary>
        /// 这次打捞**不能选**的那张牌（S65 修）：刚打出的「打捞」自己。
        /// -1 = 没有排除项。
        /// </summary>
        private int _discardPickExcludeUid = -1;

        public bool HasPendingDiscardPick { get { return _discardPickLeft > 0; } }
        public int DiscardPickLeft { get { return _discardPickLeft; } }

        /// <summary>待办期间不可选的那张牌的 uid（表现层要用它过滤候选）。-1 = 无。</summary>
        public int DiscardPickExcludeUid
        {
            get { return _discardPickLeft > 0 ? _discardPickExcludeUid : -1; }
        }

        /// <summary>
        /// 挂一次"从弃牌堆选 N 张"的待办。
        ///
        /// 【excludeUid 存在的理由 —— 这是一个真的时序问题】
        /// 牌打出的顺序是"离手 → 结算效果 → 归位（进弃牌堆）"，而待办是在归位之后才挂的。
        /// 于是「打捞」自己**此刻已经在弃牌堆里**，会出现在候选列表里：
        ///   · 观感上像时间旅行（"这张牌怎么已经在那儿了"）；
        ///   · 规则上给了它一条自循环：选自己 → 下次抽到 → 再打 → 再选自己，
        ///     1 费换一次"过一张牌"，虽然不强，但那是**时序副产物**而不是设计。
        /// 所以把它排除掉，并且**可用张数也要减掉它** —— 否则弃牌堆里只有它时会挂一个
        /// 永远选不满的待办（出牌和结束回合都被它挡着，玩家卡死）。
        /// </summary>
        private void BeginDiscardPick(int count, int excludeUid)
        {
            _discardPickExcludeUid = excludeUid;

            int available = State != null ? State.DiscardPile.Count : 0;
            if (excludeUid >= 0 && HasInDiscard(excludeUid)) available--;

            int n = count < available ? count : available;
            _discardPickLeft = n > 0 ? n : 0;

            if (_discardPickLeft == 0) _discardPickExcludeUid = -1;
        }

        private bool HasInDiscard(int uid)
        {
            if (State == null) return false;
            for (int i = 0; i < State.DiscardPile.Count; i++)
            {
                if (State.DiscardPile[i].Uid == uid) return true;
            }
            return false;
        }

        private void ClearDiscardPick()
        {
            _discardPickLeft = 0;
            _discardPickExcludeUid = -1;
        }

        /// <summary>选一张弃牌堆里的牌，放到抽牌堆顶。</summary>
        public bool TryPickDiscardCard(int uid, out string reason)
        {
            reason = null;

            if (!HasPendingDiscardPick) { reason = "现在不需要从弃牌堆选牌"; return false; }
            if (State == null) { reason = "没有战斗状态"; return false; }

            CardInstance card = null;
            for (int i = 0; i < State.DiscardPile.Count; i++)
            {
                if (State.DiscardPile[i].Uid == uid) { card = State.DiscardPile[i]; break; }
            }

            if (card == null) { reason = "弃牌堆里没有 uid=" + uid; return false; }

            // 刚打出的那张牌不在候选里（见 BeginDiscardPick 的说明）。
            if (uid == _discardPickExcludeUid)
            {
                reason = "刚打出的这张牌不在候选里";
                return false;
            }

            State.PutOnTopOfDrawPile(card);

            _discardPickLeft--;
            if (_discardPickLeft <= 0) ClearDiscardPick();

            return true;
        }

        // ——— 最近一次"操作被拒"（S57）———
        //
        // 【为什么需要】卡牌变灰、或点了没反应时，界面上原来没有任何解释 ——
        // 玩家只能说"用不了"，我们（和用户自己）都无从判断是哪条规则拦下的。
        // 这里只记原因和一个自增序号：表现层看到序号变了就显示 2 秒。
        //
        // 【为什么不用时间戳】这一层是纯 C#（零 UnityEngine），拿不到 Time.time。
        // 用序号让表现层自己决定显示多久，逻辑层不必知道"秒"是什么。
        public string LastReject { get; private set; }
        public int RejectSeq { get; private set; }

        public void NoteReject(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return;
            LastReject = reason;
            RejectSeq++;
        }

        public void Attach(CombatState state)
        {
            State = state;
            _events.Clear();
            _readIndex = 0;
            PendingDiscoverPoolId = null;
            ClearHandPick();
            ClearDiscardPick();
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

            // 【S132 补：这才是延迟伤害真正致死的那条路径】
            // Deferred 的结算是 DeferredPayoutHook（IStatusTurnHook），挂在**回合开始**上，
            // 不是 Cleanup。玩家被上回合挂的延迟伤害打死就发生在这里 ——
            // 少了这条判定，画面就是"0 血站着、还能出牌、还能点结束回合"。
            // 补完之后，回合一开始就被打死的话，立刻走结算，不会再让人对着尸体操作。
            EvaluateOutcome();
        }

        public void EndPlayerTurn()
        {
            Absorb(Run(delegate (EventSink s) { State.EndPlayerTurn(s); }));

            // 【S132 补】回合结束会跑遗物钩子、清锐气，这些都可能致死（例如回合结束扣血的遗物）。
            // 不在这里判一次，玩家会带着 0 血进敌人回合 —— 敌人还在打一个已经死了的人。
            EvaluateOutcome();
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

            // 【S132 补：这里原来没有判定】Cleanup 是延迟伤害（Deferred）结算的地方，
            // 玩家完全可能被这一下打死。少了这条，就是"0 血站着、战斗还在继续"。
            EvaluateOutcome();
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

            // 选牌待办没完成时同样不许出牌：那会让"还欠几张"与手牌内容交错，
            // 玩家容易选到刚打出的牌的替代品，规则也变得说不清。
            if (HasPendingHandPick)
            {
                reason = "还要选 " + _handPickLeft + " 张手牌";
                return false;
            }

            if (HasPendingDiscardPick)
            {
                reason = "还要从弃牌堆选 " + _discardPickLeft + " 张";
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

            // 「从手牌选 N 张」：牌的结算（含抽牌）已经跑完，这里只挂一个待办。
            // 顺序很重要 —— 抽牌写在 Effects 里，所以手牌已经变多了，选牌时能选到新抽的牌。
            if (spec.PickFromHand != null)
            {
                BeginHandPick(spec.PickFromHand);
            }

            // 「从弃牌堆选 N 张放回牌堆顶」（S65）：同样在结算之后挂待办 ——
            // 这张牌此刻**已经进弃牌堆**了（ResolvePlayCard 的最后一步），
            // 所以必须显式把它排除掉，否则它会出现在候选里（见 BeginDiscardPick）。
            if (spec.PickFromDiscardCount > 0)
            {
                BeginDiscardPick(spec.PickFromDiscardCount, cardUid);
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
