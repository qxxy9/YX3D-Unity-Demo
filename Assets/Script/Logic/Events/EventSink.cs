// L1 逻辑层 · 事件收集器 / 防炸栈（纯 C#）
//
// 逻辑每次结算产出一个 EventSink，里面是这一回合/这一次出牌产生的完整事件序列。
// 表现层拿到 sink.Log 后异步播放，逻辑层不等动画。
//
// 三道防炸闸（架构设计.md L2「防炸栈」）：
//   ① 限数：单次结算最多 MaxEvents 个事件，超了置 Truncated 并丢弃后续
//   ② 限深：嵌套结算最多 MaxDepth 层，超了置 DepthExceeded 并拒绝进入
//   ③ 去重：同一结算内，相同 dedupeKey 的效果只生效一次（防 A→B→A 回声）
//
// 【诚实说明】本轮还没有"触发器链"（没有遗物/持续效果），所以 ③ 只在
// DamageDealt 上被用到。等 S3+ 引入触发器时，去重表会真正承担防护职责。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public sealed class EventSink
    {
        public const int MaxEvents = 256;
        public const int MaxDepth = 16;

        private readonly List<IGameEvent> _log = new List<IGameEvent>();
        private readonly HashSet<string> _seenKeys = new HashSet<string>();
        private int _depth;

        /// <summary>事件数触顶，后续事件被丢弃。</summary>
        public bool Truncated { get; private set; }

        /// <summary>嵌套结算深度触顶，后续结算被拒绝。</summary>
        public bool DepthExceeded { get; private set; }

        public IReadOnlyList<IGameEvent> Log { get { return _log; } }

        public int Count { get { return _log.Count; } }

        /// <summary>进入一层嵌套结算。返回 false = 已到限深，调用方必须放弃这次结算。</summary>
        public bool TryEnter()
        {
            if (_depth >= MaxDepth)
            {
                DepthExceeded = true;
                return false;
            }
            _depth++;
            return true;
        }

        public void Exit()
        {
            if (_depth > 0) _depth--;
        }

        /// <summary>发一个事件（无去重）。</summary>
        public void Emit(IGameEvent evt)
        {
            if (_log.Count >= MaxEvents)
            {
                Truncated = true;
                return;
            }
            _log.Add(evt);
        }

        /// <summary>发一个事件，带去重键。同一次结算里同一个 key 只会发出一次。</summary>
        public void EmitOnce(IGameEvent evt, string dedupeKey)
        {
            if (dedupeKey == null)
            {
                Emit(evt);
                return;
            }
            if (!_seenKeys.Add(dedupeKey)) return;
            Emit(evt);
        }

        /// <summary>某个去重键是否已经用掉（供调用方提前短路）。</summary>
        public bool IsKeyTaken(string dedupeKey)
        {
            return dedupeKey != null && _seenKeys.Contains(dedupeKey);
        }

        public void Clear()
        {
            _log.Clear();
            _seenKeys.Clear();
            Truncated = false;
            DepthExceeded = false;
            _depth = 0;
        }
    }
}
