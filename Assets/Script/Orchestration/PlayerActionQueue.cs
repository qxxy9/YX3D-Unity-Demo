// L5 意图层 · 出牌/结束回合的意图队列（纯 C#）
//
// 这是"表现层不能直接改逻辑状态"的落地：
//   UI 按钮 → RequestPlayCard / RequestEndTurn（只入队）
//   PlayerActionPhase → TryDequeue 并交给 CombatManager（唯一改状态的地方）
//
// 不用 C# event / 回调：事件是同步的、调用栈不可控，容易在别人 Tick 中途炸进去。
// 队列是"我什么时候取、就什么时候生效"，顺序完全可控。

using System.Collections.Generic;

namespace Yx3d.Orchestration
{
    public enum PlayerActionKind
    {
        None = 0,
        PlayCard = 1,
        EndTurn = 2,

        /// <summary>选中一张手牌交给"选牌待办"（消耗 / 弃掉）。</summary>
        PickHandCard = 3,

        /// <summary>提前结束选牌（只有 AtMost 规则允许；Exactly 会被拒）。</summary>
        FinishHandPick = 4,

        /// <summary>从弃牌堆选一张，放到抽牌堆顶（S65）。</summary>
        PickDiscardCard = 5,
    }

    public readonly struct PlayerActionIntent
    {
        public readonly PlayerActionKind Kind;
        public readonly int CardUid;
        public readonly string TargetId;
        public readonly string Source;

        public PlayerActionIntent(PlayerActionKind kind, int cardUid, string targetId, string source)
        {
            Kind = kind;
            CardUid = cardUid;
            TargetId = targetId;
            Source = source;
        }
    }

    public sealed class PlayerActionQueue
    {
        private readonly Queue<PlayerActionIntent> _queue = new Queue<PlayerActionIntent>();

        public int Count { get { return _queue.Count; } }

        public void RequestPlayCard(int cardUid, string targetId, string source)
        {
            _queue.Enqueue(new PlayerActionIntent(PlayerActionKind.PlayCard, cardUid, targetId, source));
        }

        public void RequestPickHandCard(int cardUid, string source)
        {
            _queue.Enqueue(new PlayerActionIntent(PlayerActionKind.PickHandCard, cardUid, null, source));
        }

        public void RequestFinishHandPick(string source)
        {
            _queue.Enqueue(new PlayerActionIntent(PlayerActionKind.FinishHandPick, -1, null, source));
        }

        /// <summary>从弃牌堆选一张放到抽牌堆顶（S65）。</summary>
        public void RequestPickDiscardCard(int cardUid, string source)
        {
            _queue.Enqueue(new PlayerActionIntent(PlayerActionKind.PickDiscardCard, cardUid, null, source));
        }

        /// <summary>
        /// 请求结束回合。
        ///
        /// 【★ 2026-10-27：同一次行动里只收一次】
        /// 原先是无条件入队，于是"一直点结束回合"会排出 N 个意图，被连续 N 帧各消费一次
        /// ⇒ **一瞬间连跳 N 个回合**，玩家看到的是血量突然掉一大截（实际是好几回合的伤害
        /// 一起结算，而表现层还在播第一回合的动画）。
        ///
        /// 现在：队列里已经排着任何意图时，这次点击**直接丢弃**。
        /// 理由：点得再快，一次行动也只该对应一次结算；多出来的点击不是"排队等执行"，
        /// 而是**没被消化的输入**，留着只会变成"跳回合"。
        /// </summary>
        public void RequestEndTurn(string source)
        {
            if (_queue.Count > 0) return;
            _queue.Enqueue(new PlayerActionIntent(PlayerActionKind.EndTurn, -1, null, source));
        }

        /// <summary>
        /// 队首是不是某类意图。**给表现层判断"这一拍该不该播"用**：
        /// 结束回合要有停顿，出牌不该被拖（出牌的手感靠卡牌动画，不是靠等）。
        /// </summary>
        public bool HeadIs(PlayerActionKind kind)
        {
            return _queue.Count > 0 && _queue.Peek().Kind == kind;
        }

        /// <summary>
        /// 队首是不是某类意图。**给表现层判断"这一拍该不该播"用**：
        /// 结束回合要有停顿，出牌不该被拖（出牌的手感靠卡牌动画，不是靠等）。
        /// </summary>

        public bool TryDequeue(out PlayerActionIntent intent)
        {
            if (_queue.Count == 0)
            {
                intent = new PlayerActionIntent(PlayerActionKind.None, -1, null, null);
                return false;
            }
            intent = _queue.Dequeue();
            return true;
        }

        public void Clear()
        {
            _queue.Clear();
        }
    }
}
