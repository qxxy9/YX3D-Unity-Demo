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

        // 【S4 变更】原先这里有个 ResolveEventCard(CardSpec, EffectContext) —— S1 时预留的。
        // 它从未被调用过，且方向是错的：事件结算的作用对象是 IRunState，
        // 与战斗侧的 CombatState 没有一处规则相同，塞在这里只会让两边都长出 if-else。
        // 已独立为同目录下的 EventResolver + EffectExecutorRegistry.CreateEventDefault()。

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

                // ——— 全体牌：逐个活敌各执行一次 ———
                // 【S7 修掉的真缺陷】改之前 TargetKind.EnemyAll 与 EnemySingle 走的是同一条路
                // （ResolveTarget 只挑出**一个**活敌），所以"对全体造成伤害"实际只打到第一个。
                // 而最小遭遇里只有一个敌人 —— 这个缺陷永远不会自己暴露出来。
                if (st != null && spec.Target == TargetKind.EnemyAll && EffectHitsCardTarget(eff.Kind))
                {
                    // 每次重新取活敌：前一下可能已经把某一个打死了
                    List<CombatantState> alive = st.LivingEnemies();
                    for (int k = 0; k < alive.Count; k++)
                    {
                        if (alive[k].IsDead) continue;
                        if (!ExecuteOn(sink, st, spec, eff, source, alive[k], card, i)) return;   // 限深触顶
                    }
                    continue;
                }

                if (!ExecuteOn(sink, st, spec, eff, source,
                               PickTargetFor(eff, spec, source, target), card, i)) return;

                if (target != null && target.IsDead) break;   // 目标死了，后续效果不再打尸体
            }
        }

        /// <summary>
        /// 跑一个效果。返回 false = 事件流水限深触顶，调用方必须把整张牌停下。
        /// 【为什么抽成方法】全体牌要按敌人循环，而"循环体"与"单目标"必须走**同一段**执行逻辑 ——
        /// 抄一份出来就迟早会分叉（改了一处忘了另一处，正是这个工程反复踩的那类坑）。
        /// </summary>
        private bool ExecuteOn(EventSink sink, CombatState st, CardSpec spec, EffectSpec eff,
                               CombatantState source, CombatantState target,
                               CardInstance card, int effectIndex)
        {
            IEffectExecutor exec;
            if (!_executors.TryGet(eff.Kind, out exec))
            {
                throw new KeyNotFoundException("卡牌 " + spec.Id + " 的效果 " + eff.Kind + " 没有注册执行器");
            }

            EffectContext ctx = new EffectContext();
            ctx.State = st;
            ctx.Spec = eff;
            ctx.Source = source;
            ctx.Target = target;
            ctx.Card = card;
            ctx.Sink = sink;
            ctx.EffectIndex = effectIndex;

            if (!sink.TryEnter()) return false;   // 限深触顶
            try
            {
                exec.Execute(ctx);
            }
            finally
            {
                sink.Exit();
            }
            return true;
        }

        /// <summary>
        /// 该效果是不是"打在牌的目标身上"。
        /// **必须与 PickTargetFor 的分区分毫不差** —— 全体牌靠它决定要不要按敌人循环。
        /// 两边一旦不一致，就会出现"防御牌也按敌人数加了好几层护甲"这类极难查的错。
        /// </summary>
        private static bool EffectHitsCardTarget(EffectKind kind)
        {
            switch (kind)
            {
                case EffectKind.Block:
                case EffectKind.Draw:
                case EffectKind.Heal:
                case EffectKind.GainEnergy:
                    return false;     // 作用于自己 / 本回合资源
                default:
                    return true;      // Damage / ApplyStatus
            }
        }

        /// <summary>
        /// 效果各自去找自己的目标。
        /// 【关键】默认分支只返回这张牌的目标，不往 source 回退 ——
        /// 攻击牌没有合法目标时必须"什么都不做"，绝不能变成打自己。
        /// 【与 EffectHitsCardTarget 是镜像关系，改一处必须改另一处。】
        /// </summary>
        private static CombatantState PickTargetFor(EffectSpec eff, CardSpec spec,
                                                    CombatantState source, CombatantState target)
        {
            switch (eff.Kind)
            {
                case EffectKind.Block:
                case EffectKind.Draw:
                case EffectKind.Heal:
                case EffectKind.GainEnergy:
                    // 这几类默认作用于自己（"抽牌抽给谁""能量给谁"都没有别的解释）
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

                case TargetKind.EnemyAll:
                    // 全体牌**没有单一目标** —— 每个效果自己在 ExecuteEffectsCore 里遍历活敌。
                    // 这里刻意回 null，而不是"第一个活敌"：返回值会写进 CardPlayedEvent.TargetId，
                    // 报一个假的单体目标，日志和表现层都会以为这是一张单体牌。
                    //
                    // 【与 ExecuteEffectsCore 的全体分支是一对，两个都必须在场】
                    //   只留那里（改回"第一个活敌"）→ 假目标 + "目标已死就 break"会误伤 AOE 牌的后半段效果；
                    //   只留这里（去掉那个循环）→ 全体牌变成**什么都不做**（target 为 null，伤害执行器直接返回）。
                    // 后者正是反证测试验证过的形态：撤掉循环后 K37~K39 三条断言当场失败，而不是静默打单体。
                    return null;

                case TargetKind.EnemySingle:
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
