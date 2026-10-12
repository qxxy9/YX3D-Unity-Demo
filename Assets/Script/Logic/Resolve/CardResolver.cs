// L1 逻辑层 · 出牌结算器（纯 C#）
//
// 【时序铁律】ResolvePlayCard 同步跑完，产出 List<IGameEvent>；表现层再异步播放。
//             逻辑层绝不 await 动画（架构设计.md L5/L4 时序铁律）。
//             所以这里的每一个方法都是"调用即完成"，返回的 EventSink 就是给表现层的播放清单。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public sealed class CardResolver
    {
        private readonly ICardLibrary _library;
        private readonly IDamageService _damage;
        private readonly EffectExecutorRegistry _executors;

        public CardResolver(ICardLibrary library, IDamageService damage, EffectExecutorRegistry executors)
        {
            _library = library;
            _damage = damage;
            _executors = executors;
        }

        public ICardLibrary Library { get { return _library; } }

        public IDamageService Damage { get { return _damage; } }

        /// <summary>能不能打出（只看费用；类别权限由 L5 的 CardPermissionPolicy 判断）。</summary>
        public bool CanPlay(CombatState st, CardInstance card, out CardSpec spec, out string reason)
        {
            reason = null;
            spec = null;

            if (st == null || card == null) { reason = "参数为空"; return false; }
            if (st.Outcome != CombatOutcome.Ongoing) { reason = "战斗已结束"; return false; }
            if (!st.PlayerTurnActive) { reason = "当前不是玩家行动阶段"; return false; }
            if (!_library.TryGet(card.DefId, out spec)) { reason = "卡库中找不到卡牌 id：" + card.DefId; return false; }

            int cost = card.EffectiveCost(spec);
            if (st.Energy < cost) { reason = "能量不足（需要 " + cost + "，剩余 " + st.Energy + "）"; return false; }

            // 需要敌人的牌必须有活着的目标（CanPlay 无 targetId，所以这里只做"场上还有没有敌人"的粗判；
            // 具体目标是否合法在 ResolvePlayCard → ResolveTarget 里定）。
            // 少了这一条，无目标时会静默回退成"打自己"——headless 第一版就是靠这条抓出来的。
            if (spec.Target == TargetKind.EnemySingle || spec.Target == TargetKind.EnemyAll)
            {
                if (st.FirstLivingEnemy() == null)
                {
                    reason = "没有可用的敌方目标";
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 玩家打出一张牌。同步结算，返回这一手产生的完整事件序列。
        /// 非法出牌不会产生任何事件（EventSink.Count == 0），调用方可用 CanPlay 先问。
        /// </summary>
        public EventSink ResolvePlayCard(CombatState st, CardInstance card, string targetId)
        {
            EventSink sink = new EventSink();

            CardSpec spec;
            string reason;
            if (!CanPlay(st, card, out spec, out reason)) return sink;

            int cost = card.EffectiveCost(spec);
            st.Energy -= cost;

            CombatantState target = ResolveTarget(st, spec, targetId);

            sink.Emit(new CardPlayedEvent(st.Player.Id, spec.Id, card.Uid, cost,
                target != null ? target.Id : null));

            st.MoveToDiscard(card);

            ExecuteEffects(st, spec, st.Player, target, card, sink);

            st.CheckDeaths(sink);   // 结算完统一认死人，避免"血条掉了但不报死亡"

            return sink;
        }

        /// <summary>敌人行动（最小闭环：敌人牌的所有效果都指向玩家）。</summary>
        public void ResolveEnemyAction(EventSink sink, CombatantState enemy, CardSpec card, CombatantState player)
        {
            if (sink == null || enemy == null || card == null || player == null) return;
            if (enemy.IsDead || player.IsDead) return;

            sink.Emit(new CardPlayedEvent(enemy.Id, card.Id, 0, 0, player.Id));

            ExecuteEffectsToSink(sink, enemy, player, card, null);
        }

        /// <summary>事件类节点用：把一组事件卡的效果结算到跑图状态上（S4/S5 使用）。</summary>
        public EventSink ResolveEventCard(CardSpec card, EffectContext template)
        {
            EventSink sink = new EventSink();
            if (card == null) return sink;

            for (int i = 0; i < card.Effects.Count; i++)
            {
                EffectSpec eff = card.Effects[i];
                IEffectExecutor exec;
                if (!_executors.TryGet(eff.Kind, out exec)) continue;

                EffectContext ctx = new EffectContext();
                ctx.State = template != null ? template.State : null;
                ctx.Spec = eff;
                ctx.Source = template != null ? template.Source : null;
                ctx.Target = template != null ? template.Target : null;
                ctx.Card = template != null ? template.Card : null;
                ctx.Sink = sink;
                ctx.EffectIndex = i;

                if (!sink.TryEnter())
                {
                    // 限深触顶：放弃这次结算，但保留已有事件
                    break;
                }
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

        // ————————————————————————————————————————————————

        private void ExecuteEffects(CombatState st, CardSpec spec, CombatantState source,
                                    CombatantState target, CardInstance card, EventSink sink)
        {
            ExecuteEffectsCore(sink, st, spec, source, target, card);
        }

        private void ExecuteEffectsToSink(EventSink sink, CombatantState source,
                                          CombatantState target, CardSpec spec, CardInstance card)
        {
            ExecuteEffectsCore(sink, null, spec, source, target, card);
        }

        private void ExecuteEffectsCore(EventSink sink, CombatState st, CardSpec spec,
                                        CombatantState source, CombatantState target, CardInstance card)
        {
            IReadOnlyList<EffectSpec> effects = spec.Effects;
            for (int i = 0; i < effects.Count; i++)
            {
                EffectSpec eff = effects[i];

                IEffectExecutor exec;
                if (!_executors.TryGet(eff.Kind, out exec))
                {
                    throw new KeyNotFoundException("卡牌 " + spec.Id + " 的效果 " + eff.Kind + " 没有注册执行器");
                }

                EffectContext ctx = new EffectContext();
                ctx.State = st;
                ctx.Spec = eff;
                ctx.Source = source;
                ctx.Target = PickTargetFor(eff, spec, source, target);
                ctx.Card = card;
                ctx.Sink = sink;
                ctx.EffectIndex = i;

                if (!sink.TryEnter()) break;   // 限深触顶
                try
                {
                    exec.Execute(ctx);
                }
                finally
                {
                    sink.Exit();
                }

                if (target != null && target.IsDead) break;   // 目标死了，后续效果不再打尸体
            }
        }

        /// <summary>
        /// 效果各自去找自己的目标。
        /// 【关键】默认分支只返回这张牌的目标，不往 source 回退 ——
        /// 攻击牌没有合法目标时必须"什么都不做"，绝不能变成打自己。
        /// </summary>
        private static CombatantState PickTargetFor(EffectSpec eff, CardSpec spec,
                                                    CombatantState source, CombatantState target)
        {
            switch (eff.Kind)
            {
                case EffectKind.Block:
                case EffectKind.Draw:
                case EffectKind.Heal:
                    // 这三类默认作用于自己（"抽牌抽给谁"没有别的解释）
                    return source != null ? source : target;
                default:
                    return target;
            }
        }

        private static CombatantState ResolveTarget(CombatState st, CardSpec spec, string targetId)
        {
            switch (spec.Target)
            {
                case TargetKind.Self:
                    return st.Player;
                case TargetKind.EnemySingle:
                case TargetKind.EnemyAll:
                case TargetKind.None:
                default:
                    if (!string.IsNullOrEmpty(targetId))
                    {
                        for (int i = 0; i < st.Enemies.Count; i++)
                        {
                            if (st.Enemies[i].Id == targetId && st.Enemies[i].IsAlive) return st.Enemies[i];
                        }
                    }
                    return st.FirstLivingEnemy();
            }
        }
    }
}
