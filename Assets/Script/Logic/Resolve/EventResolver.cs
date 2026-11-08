// L1 逻辑层 · 事件类卡牌结算器（纯 C#）
//
// 与 CardResolver 的分工 —— 分开的理由是"规则没有一处相同"：
//   CardResolver  —— 战斗内出牌：要判能量、判活敌、判死亡，作用对象是 CombatState / CombatantState。
//   EventResolver —— 事件类节点出牌：没有能量、没有目标、没有死亡，作用对象是 IRunState。
// 硬合成一个类，每个方法开头都要 if (在战斗中) ... else ...，正是文档里
// "enum 只当 key、不写 switch"要避免的东西。
//
// 【时序铁律】与战斗一致：同步结算完，产出 EventSink 交给表现层回放。逻辑层绝不 await 动画。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public sealed class EventResolver
    {
        private readonly ICardLibrary _library;
        private readonly EffectExecutorRegistry _executors;

        public EventResolver(ICardLibrary library, EffectExecutorRegistry executors)
        {
            _library = library;
            _executors = executors;
        }

        public ICardLibrary Library { get { return _library; } }

        /// <summary>
        /// 能不能打出。事件卡的合法性只有一条：它得是一张事件类卡。
        /// 注意这里**不判**类别权限（"此刻允不允许打事件牌"）—— 那是 L3 的 CardPermissionPolicy 的事，
        /// 分工与战斗侧一致：CanPlay 只管卡牌自身，权限表管场合。
        /// </summary>
        public bool CanPlayEvent(CardInstance card, out CardSpec spec, out string reason)
        {
            reason = null;
            spec = null;

            if (card == null) { reason = "参数为空"; return false; }

            if (!_library.TryGet(card.DefId, out spec))
            {
                reason = "卡库中找不到卡牌 id：" + card.DefId;
                return false;
            }

            if ((spec.Category & CardCategory.Event) == 0)
            {
                reason = "「" + spec.DisplayName + "」不是事件类卡牌";
                return false;
            }

            return true;
        }

        /// <summary>
        /// 打出一张事件卡。同步结算，返回这一手产生的事件序列。
        /// 非法出牌不产生任何事件（Count == 0），调用方可先用 CanPlayEvent 问。
        /// </summary>
        public EventSink ResolveEventCard(IRunState run, CardInstance card)
        {
            EventSink sink = new EventSink();

            CardSpec spec;
            string reason;
            if (!CanPlayEvent(card, out spec, out reason)) return sink;

            sink.Emit(new CardPlayedEvent(RestExecutor.PlayerId, spec.Id, card.Uid, 0, null));

            for (int i = 0; i < spec.Effects.Count; i++)
            {
                EffectSpec eff = spec.Effects[i];

                IEffectExecutor exec;
                if (!_executors.TryGet(eff.Kind, out exec))
                {
                    // 取不到就抛。事件执行器表漏注册属于开发期配错，
                    // 静默跳过会变成玩家眼里"点了没反应"，比报错难查得多。
                    throw new KeyNotFoundException(
                        "事件卡 " + spec.Id + " 的效果 " + eff.Kind + " 没有在事件执行器表里注册");
                }

                EffectContext ctx = new EffectContext();
                ctx.Run = run;
                ctx.Library = _library;
                ctx.Spec = eff;
                ctx.Card = card;
                ctx.Sink = sink;
                ctx.EffectIndex = i;

                // 与战斗侧同构：走 EventSink 的限深保护，不为事件层另造一套
                if (!sink.TryEnter()) break;
                try
                {
                    exec.Execute(ctx);
                }
                finally
                {
                    sink.Exit();
                }
            }

            return sink;
        }
    }
}
