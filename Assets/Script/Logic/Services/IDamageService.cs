// L1 逻辑层 · 伤害结算（纯 C#）
//
// 【修饰器管线 · 顺序写死，不允许随意调整】
//   基础值 → 来源加成(力量) → 目标易伤(×1.5) → 来源虚弱(×0.75)
//          → 目标护甲吸收 → 钳制(最低 0) → 写入 Hp → 发 DamageDealtEvent
//
// 依据：架构设计.md L2 —— "修饰器管线数值结算顺序写死"。
// 顺序一旦不定，就会出现"先扣甲还是先乘区"的口径分歧，改一张牌要全场回归。
//
// 注：文档里的中文标签写作「来源乘区(易伤)」「目标减免(虚弱)」，
//     但易伤挂在目标身上、虚弱挂在来源身上才是通用口径（杀戮尖塔口径）。
//     这里采用【文档的顺序位置 + 通用语义】，并在此显式记录，避免后人误改。
//
// 【2026-10-18 · 从"七行直写"改成"分阶段钩子"】
// 上面那条顺序**没有变**，变的是它现在由 DamagePipeline 里的四个内置钩子表达：
//   StrengthHook(PreBlock 100) / VulnerabilityHook(PreBlock 200) / WeaknessHook(PreBlock 300)
//   / BlockAbsorbHook(Block 100)
// 于是"某个遗物要在力量之后、易伤之前改数"可以写成 Order=150，而不是"插到第几行"。
// 本类剩下的职责只有：按阶段跑链 → 写血 → 发事件。

using System;

namespace Yx3d.Logic
{
    public interface IDamageService
    {
        /// <summary>结算一次伤害。返回真正扣到血上的数值。</summary>
        int Apply(CombatantState source, CombatantState target, int baseAmount,
                  EventSink sink, string dedupeKey, CombatState state = null);

        /// <summary>
        /// 把一个**已经算完**的数直接扣到血上：不过乘区、不吃护甲、不跑钩子。
        ///
        /// 【什么时候该用它】延迟伤害到期、以及将来的持续伤害（中毒/灼烧）。
        /// 这些数在"记账那一刻"已经算过一次了；再进管线会被力量/易伤/护甲二次加工，
        /// 表现为"说好 10 点，实际打 15 点"或者"记账 10 点，到期被护甲免了"。
        /// 换句话说：**管线只处理"这一下有多重"，不处理"已经定了的数怎么付"。**
        /// </summary>
        int ApplyDirect(CombatantState target, int amount, EventSink sink, string dedupeKey);
    }

    public sealed class DamageService : IDamageService
    {
        private readonly DamagePipeline _pipeline;

        /// <summary>标准管线（只有三状态 + 护甲）。没挂遗物时就是它。</summary>
        public DamageService() : this(DamagePipeline.CreateStandard())
        {
        }

        public DamageService(DamagePipeline pipeline)
        {
            if (pipeline == null)
            {
                // 不用"空管线兜底"：那会让"忘了传 pipeline"表现为"所有加成都不生效"，
                // 一个不报错的静默降级。宁可当场炸。
                throw new ArgumentNullException("pipeline");
            }
            _pipeline = pipeline;
        }

        /// <summary>
        /// 这一局的钩子链。局内可以继续 Add（遗物在开局装配），战斗开始后**不该再改** ——
        /// 中途加钩子会让"这一下伤害吃不吃得到"取决于它落在哪一帧。
        /// </summary>
        public DamagePipeline Pipeline { get { return _pipeline; } }

        public int Apply(CombatantState source, CombatantState target, int baseAmount,
                         EventSink sink, string dedupeKey, CombatState state = null)
        {
            if (target == null) return 0;

            DamageContext ctx = new DamageContext();
            ctx.Source = source;
            ctx.Target = target;
            ctx.State = state;
            ctx.Sink = sink;
            ctx.DedupeKey = dedupeKey;
            ctx.Requested = baseAmount;
            ctx.Amount = baseAmount;

            _pipeline.RunStage(ctx, DamageStage.PreBlock);
            _pipeline.RunStage(ctx, DamageStage.Block);
            _pipeline.RunStage(ctx, DamageStage.PostBlock);

            if (ctx.Cancelled) return 0;

            int value = ctx.Amount;
            if (value < 0) value = 0;

            target.Hp -= value;
            ctx.Dealt = value;
            ctx.Lethal = target.Hp <= 0;

            // 反伤/吸血这类触发要能读到 Dealt，所以必须在写血之后
            _pipeline.RunStage(ctx, DamageStage.AfterApply);

            if (sink != null)
            {
                sink.EmitOnce(new DamageDealtEvent(
                    source != null ? source.Id : null,
                    target.Id, value, ctx.Absorbed, ctx.Lethal), dedupeKey);
            }

            return value;
        }

        public int ApplyDirect(CombatantState target, int amount, EventSink sink, string dedupeKey)
        {
            if (target == null || amount <= 0) return 0;

            target.Hp -= amount;

            if (sink != null)
            {
                sink.EmitOnce(new DamageDealtEvent(null, target.Id, amount, 0,
                                                   target.Hp <= 0), dedupeKey);
            }

            return amount;
        }
    }
}
