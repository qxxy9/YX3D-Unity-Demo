// L3 编排层 · 卡牌选择的意图队列（纯 C#）
//
// 与 PlayerActionQueue 完全同一个模式：**表现层只入队，逻辑层在安全点消费**。
//
// 这条约定是"表现层不许直接改逻辑状态"的落点。UI 的回调里只写一行 Request 就返回，
// 真正的结算发生在下一个 Tick —— 于是"点得快"永远不会把状态搞乱。

using System.Collections.Generic;

namespace Yx3d.Orchestration
{
    public readonly struct CardChoiceIntent
    {
        public readonly int CardUid;
        public readonly string Source;

        public CardChoiceIntent(int cardUid, string source)
        {
            CardUid = cardUid;
            Source = source;
        }
    }

    public sealed class CardChoiceQueue
    {
        private readonly List<CardChoiceIntent> _pending = new List<CardChoiceIntent>();

        public int Count { get { return _pending.Count; } }

        public void Request(int cardUid, string source)
        {
            _pending.Add(new CardChoiceIntent(cardUid, source));
        }

        public bool TryDequeue(out CardChoiceIntent intent)
        {
            if (_pending.Count == 0)
            {
                intent = default(CardChoiceIntent);
                return false;
            }

            intent = _pending[0];
            _pending.RemoveAt(0);
            return true;
        }

        public void Clear()
        {
            _pending.Clear();
        }
    }
}
