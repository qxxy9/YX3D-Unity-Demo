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

            // 【★ S63：付不起代价就不能打】
            //
            // 「必须弃 N 张」如果只靠 BeginHandPick 的"夹到实际张数"兜底，会退化成：
            // 手牌只有 1 张时选 1 张、空手时**什么都不用弃** —— 而「拆解」正好是
            // "1 费换 2 能量"，空手时那就是净赚 1 点能量、零代价，比所有引擎牌都强。
            // 所以这里把代价变成真正的门槛：**手牌（去掉这张牌本身）不够就拒绝**。
            //
            // 注意用的是 Hand.Count - 1：CanPlay 发生在打出之前，这张牌还在手上，
            // 而结算时它已经被移出手牌（见 ResolvePlayCard 的 S57 顺序）。
            //
            // 【S64b：把"这张牌自己会抽多少"算进去】否则「回响」（抽 3、必弃 2）
            // 会在手牌只有 2 张时打不出来 —— 而它打出后抽 3 张，明明付得起。
            // 判据变成"打完之后手上的牌够不够"：`现有 - 1 + 自己抽的`。
            // 「拆解+」（抽 1、必弃 2）仍然会被正确拒绝（1 < 2）。
            if (spec.PickFromHand != null
                && spec.PickFromHand.Rule == HandPickRule.Exactly)
            {
                int drawBySelf = 0;
                if (spec.Effects != null)
                {
                    for (int i = 0; i < spec.Effects.Count; i++)
                    {
                        if (spec.Effects[i].Kind == EffectKind.Draw)
                            drawBySelf += spec.Effects[i].Magnitude;
                    }
                }

                if (st.Hand.Count - 1 + drawBySelf < spec.PickFromHand.Count)
                {
                    reason = "手牌不够：这张牌要求弃掉 " + spec.PickFromHand.Count + " 张";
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

            // 【★ S57 修：先离手，再结算，最后才定去向】
            //
            // 原来是"离手 + 进弃牌堆"一步做完，再结算效果。于是抽牌类卡会**把自己抽回来**：
            //   打出「抢攻」→ 它先进弃牌堆 → Draw 1 → 从弃牌堆把它自己抽回手上。
            //   牌库空时表现为"打出去又回到手上"（玩家：这张牌用不了），
            //   而它同时给了 1 点能量 —— 0 费还能反复刷，等于无限能量。
            //
            // 现在卡片在结算期间**不在任何牌堆里**，抽牌就抽不到它；结算完才归位。
            // 这也更贴近实体牌的手感：牌离手的那一刻就不在牌堆里了。
            st.Hand.Remove(card);

            ExecuteEffects(st, spec, st.Player, target, card, sink);

            // 【去向：弃牌堆 还是 本场离场】
            // 能力牌与"消耗"牌打出后必须离场，否则会被洗回来重复打出：
            //   · 锋锐（力量 +2）洗回来 = 每两回合白拿 2 点力量，能力牌变成永动机
            //   · 一张标了消耗的强牌能反复用，那"消耗"这个代价等于不存在
            if (spec.Type == CardType.Power || spec.Exhaust)
                st.ExhaustCard(card, sink);
            else
                st.MoveToDiscard(card);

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

        /// <summary>
        /// 「这张牌被弃置时」触发的效果（S64）。
        ///
        /// 【调用方必须先把它移出手牌】否则"被弃置时抽 1 张"会把**它自己**抽回来 ——
        /// 这与 S57 修掉的"打出的抽牌卡把自己抽回来"是同一个形状。
        /// 所以约定是：离手 → 触发 → 再进弃牌堆。
        ///
        /// 【为什么这里不判"是不是玩家"】弃置只发生在玩家手牌上（敌人没有手牌），
        /// 加一个永远不会分支的判断只会让读者以为敌人也可能触发。
        /// </summary>
        public void ResolveDiscardTriggers(CombatState st, CardInstance card, EventSink sink)
        {
            if (st == null || card == null || sink == null) return;

            CardSpec spec;
            if (!_library.TryGet(card.DefId, out spec)) return;
            if (spec.DiscardEffects == null || spec.DiscardEffects.Length == 0) return;

            CombatantState source = st.Player;
            CombatantState target = spec.Target == TargetKind.Self ? st.Player : st.FirstLivingEnemy();

            ExecuteEffectList(sink, st, spec, spec.DiscardEffects, source, target, card);

            st.CheckDeaths(sink);   // 触发效果可能打死人，结算完统一认死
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
            ExecuteEffectList(sink, st, spec, spec.Effects, source, target, card);
        }

        /// <summary>
        /// 按一张牌的目标规则跑一串效果。
        /// 【为什么单独抽出来】"被弃置时触发"（<see cref="ResolveDiscardTriggers"/>）要用
        /// **同一套**目标规则，但效果列表是另一张（DiscardEffects）。抽成参数之后只有一份循环体，
        /// 两个入口不可能在"全体 / 自己"这些分支上分叉。
        /// </summary>
        private void ExecuteEffectList(EventSink sink, CombatState st, CardSpec spec,
                                       IReadOnlyList<EffectSpec> effects,
                                       CombatantState source, CombatantState target, CardInstance card)
        {
            // 【★ "对自己"的招式必须作用于**施法者**，不是调用方传进来的 target】
            //
            // 玩家的 Self 牌没问题：ResolveTarget(Self) 返回 st.Player，而 source 也是玩家。
            // 但敌人出牌走 ResolveEnemyAction，传进来的 target 是**玩家**，且不经过 ResolveTarget。
            // 于是敌人写着 TargetKind.Self 的招式，效果全落到玩家头上：
            //   「蜷缩护刺」的 3 层荆棘 → 加给玩家（玩家打它反而自己被扎）
            //   「鼓胀」的自身力量 +2     → 加给玩家（玩家的伤害莫名变高）
            // 这类错不报错、也不崩，只是把敌人的自增益变成对你的增益 —— 最像"设计如此"的那种 bug。
            //
            // Self 的语义只可能是"施法者本人"，所以在这里统一收口，两条路径都不再依赖调用方的传参。
            if (spec.Target == TargetKind.Self && source != null) target = source;

            if (effects == null) return;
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
