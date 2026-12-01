// L1 逻辑层 · 伤害管线（纯 C#）
//
// 【为什么要把写死的七步改成"分阶段 + 有序钩子"】
// 原先 DamageService.Apply 里是七行直写的代码。它对"只有三种状态"的世界是够用的，
// 但它有一个致命的扩展形状：**任何新修正都只能插进那七行中间**，
// 而插入位置一旦靠"读代码时的感觉"，两个修正的先后就会变成不可见的隐式约定。
//
// 典型的翻车现场（本工程已经踩过一次同类）：
//   遗物 A「伤害 +2」、遗物 B「伤害 ×1.5」。
//   先加后乘 = 12，先乘后加 = 11 —— 同一套遗物，拾取顺序不同，结果不同，而玩家看得见。
// 所以顺序必须是**声明式的常量**，不是"谁先被 new 出来"。
//
// 【四个阶段，边界是物理事实，不是偏好】
//   PreBlock   加区/乘区。这里改的是"这一下有多重"。
//   Block      护甲吸收。它必须独占一个阶段：吸收量和最终扣血是两个数。
//   PostBlock  甲已经吃完、血还没扣。延迟伤害 / 免伤 / 转移在这里。
//              ——放 PreBlock 会被护甲二次抵扣，放 AfterApply 已经来不及。
//   AfterApply 血扣完了。反伤 / 吸血 / "受伤时"这类触发在这里，能读到 ctx.Dealt。
//
// 【Order 怎么用】
// 内置三件套占 100 / 200 / 300，遗物和状态一律用**间隙**（50 / 150 / 250 / 350）。
// 这样"我想在力量之后、易伤之前改数"是一个能写下来的需求，而不是靠插入先后碰运气。

using System;
using System.Collections.Generic;

namespace Yx3d.Logic
{
    public enum DamageStage
    {
        PreBlock = 0,
        Block = 1,
        PostBlock = 2,
        AfterApply = 3,
    }

    /// <summary>
    /// 一次伤害结算的可变上下文。钩子读它、改它。
    ///
    /// 【为什么是 class 不是 struct】钩子要就地改 Amount —— struct 得处处 ref，
    /// 而这条链上只有十几个钩子、每次伤害一个对象，这点分配不值得拿可读性换。
    /// </summary>
    public sealed class DamageContext
    {
        public CombatantState Source;
        public CombatantState Target;

        /// <summary>战斗状态。单测里可能为 null —— 需要它的钩子必须自己判空。</summary>
        public CombatState State;

        public EventSink Sink;

        /// <summary>去重键。由发起方给（卡 uid + 效果序号），管线不碰它。</summary>
        public string DedupeKey;

        /// <summary>发起方要的原始数值。只读，用来做日志/调试。</summary>
        public int Requested;

        /// <summary>当前数值。钩子改这个。</summary>
        public int Amount;

        /// <summary>被护甲吃掉的量。由 Block 阶段写入。</summary>
        public int Absorbed;

        /// <summary>真正扣到血上的量。AfterApply 阶段才有效。</summary>
        public int Dealt;

        /// <summary>这一下是否致命。AfterApply 阶段才有效。</summary>
        public bool Lethal;

        /// <summary>钩子可以整体取消这次伤害（"免疫本次伤害"）。取消后不再扣血、不发事件。</summary>
        public bool Cancelled;
    }

    public interface IDamageHook
    {
        DamageStage Stage { get; }

        /// <summary>同阶段内的先后。小的先跑；相等则按**注册顺序**（稳定，不依赖容器实现）。</summary>
        int Order { get; }

        void Apply(DamageContext ctx);
    }

    /// <summary>
    /// 一条有序的伤害钩子链。**每局一条**（不是每场战斗一条，也不该是全局单例）：
    /// 遗物是跨战斗的，而钩子实例若带计数器，绝不能把上一场的数带进下一场 ——
    /// 那条规矩写在文档里，这里的形状是"一局一条，战斗内状态一律存进 CombatState"。
    /// </summary>
    public sealed class DamagePipeline
    {
        private readonly List<IDamageHook> _hooks = new List<IDamageHook>();

        public int Count { get { return _hooks.Count; } }

        /// <summary>
        /// 加入一个钩子。**线性插入**而不是"先 Add 后 Sort"：
        /// List.Sort 不是稳定排序，同 Order 的两个钩子先后会变成实现细节。
        /// 钩子数量是个位数，线性插入的代价可以忽略。
        /// </summary>
        public void Add(IDamageHook hook)
        {
            if (hook == null) throw new ArgumentNullException("hook");

            int at = _hooks.Count;
            for (int i = 0; i < _hooks.Count; i++)
            {
                IDamageHook h = _hooks[i];
                bool after = h.Stage < hook.Stage
                             || (h.Stage == hook.Stage && h.Order <= hook.Order);
                if (!after) { at = i; break; }
            }
            _hooks.Insert(at, hook);
        }

        public void AddRange(IEnumerable<IDamageHook> hooks)
        {
            if (hooks == null) return;
            foreach (IDamageHook h in hooks) Add(h);
        }

        public void RunStage(DamageContext ctx, DamageStage stage)
        {
            if (ctx == null) return;
            if (ctx.Cancelled) return;

            for (int i = 0; i < _hooks.Count; i++)
            {
                IDamageHook h = _hooks[i];
                if (h.Stage != stage) continue;
                h.Apply(ctx);
                if (ctx.Cancelled) return;
            }
        }

        /// <summary>
        /// 标准三件套：力量 → 易伤 → 虚弱，外加护甲吸收。
        /// 顺序与 S19 之前**逐字一致**（B1~B6 那六条断言就是钉这个的）。
        /// </summary>
        public static DamagePipeline CreateStandard()
        {
            DamagePipeline p = new DamagePipeline();
            p.Add(new StrengthHook());
            p.Add(new VulnerabilityHook());
            p.Add(new WeaknessHook());
            p.Add(new BlockAbsorbHook());
            p.Add(new ThornsHook());
            return p;
        }
    }

    /// <summary>
    /// 荆棘（S33）：被攻击后反伤攻击者。
    ///
    /// 【为什么挂在 AfterApply】管线里这一阶段就是为它预留的（见 DamageService.Apply 的注释：
    /// "反伤/吸血这类触发要能读到 Dealt，所以必须在写血之后"）。
    ///
    /// 【为什么用 Requested 判定"被攻击了"，不用 Dealt】
    /// 和尖塔一致：护甲全挡住也算"被攻击"，照样扎手。用 Dealt 判会出现
    /// "堆满护甲之后荆棘失效" —— 那恰好让这个敌人最好打的解法变成"无脑防御"，本末倒置。
    ///
    /// 【为什么直接扣血而不再走一遍管线】走管线会触发对方身上的荆棘，形成递归；
    /// 而且反伤不该再吃一次力量/易伤（它是"固定的层数"）。
    /// </summary>
    public sealed class ThornsHook : IDamageHook
    {
        public DamageStage Stage { get { return DamageStage.AfterApply; } }
        public int Order { get { return 100; } }

        public void Apply(DamageContext ctx)
        {
            if (ctx.Source == null || ctx.Target == null) return;
            if (ReferenceEquals(ctx.Source, ctx.Target)) return;
            if (ctx.Requested <= 0) return;

            int thorns = ctx.Target.GetStatus(StatusKind.Thorns);
            if (thorns <= 0) return;

            ctx.Source.Hp -= thorns;

            if (ctx.Sink != null)
            {
                string key = (ctx.DedupeKey ?? "dmg") + ":thorns";
                ctx.Sink.EmitOnce(new DamageDealtEvent(ctx.Target.Id, ctx.Source.Id, thorns, 0,
                                                       ctx.Source.Hp <= 0), key);
            }
        }
    }

    /// <summary>百分比乘法的唯一实现。向下取整，避免浮点误差跨运行时不一致。</summary>
    public static class DamageMath
    {
        public static int MulPercent(int value, int percent)
        {
            if (value <= 0) return value;
            return (int)((long)value * percent / 100L);
        }

        /// <summary>向上取整的百分比乘法（延迟 X% 时用：宁可多记 1 点，也不要静默吞掉零头）。</summary>
        public static int CeilPercent(int value, int percent)
        {
            if (value <= 0) return 0;
            return (int)(((long)value * percent + 99L) / 100L);
        }

        /// <summary>
        /// **不算账、只试算**：这一下打出去会是多少（含力量 / 易伤 / 虚弱，不扣护甲）。
        ///
        /// 【为什么放在这里，而不是让 UI 自己 +1 ×1.5】
        /// 意图预告上的数字必须与真实结算一致。若各写一份，某天改了钩子顺序或百分比，
        /// 玩家会先看到"攻击 7"、然后挨 11 —— 两边日志都正常，只有手感不对。
        ///
        /// 【它为什么不直接跑管线】管线会扣护甲、记账、发事件 —— 那是**真的打了一下**。
        /// 预告必须是只读的，所以这里复制的是三个内置源修正的**公式**，
        /// 而 HeadlessSim 场景 Z 用真实管线做对照，公式一漂就会被抓住。
        /// </summary>
        public static int PreviewAmount(int baseAmount, CombatantState source, CombatantState target)
        {
            int amount = baseAmount;

            if (source != null) amount += source.GetStatus(StatusKind.Strength)
                                          + source.GetStatus(StatusKind.TempStrength);   // StrengthHook 100
            if (target != null && target.GetStatus(StatusKind.Vulnerable) > 0)      // VulnerabilityHook 200
            {
                amount = MulPercent(amount, 150);
            }
            if (source != null && source.GetStatus(StatusKind.Weak) > 0)            // WeakHook 300
            {
                amount = MulPercent(amount, 75);
            }

            return amount > 0 ? amount : 0;
        }
    }

    // ————————————————————————————————————————————————
    //  内置钩子（顺序即口径，改之前先看 B6 断言）
    // ————————————————————————————————————————————————

    public sealed class StrengthHook : IDamageHook
    {
        public DamageStage Stage { get { return DamageStage.PreBlock; } }
        public int Order { get { return 100; } }

        public void Apply(DamageContext ctx)
        {
            if (ctx.Source == null) return;
            // 锐气（S125）和力量同权：都是"攻方伤害加成"，只是它在回合结束时清零。
            // 放在同一个 hook 里而不是新开一个 —— 顺序无关的加法，分开只会多一条注册。
            ctx.Amount += ctx.Source.GetStatus(StatusKind.Strength)
                          + ctx.Source.GetStatus(StatusKind.TempStrength);
        }
    }

    public sealed class VulnerabilityHook : IDamageHook
    {
        public DamageStage Stage { get { return DamageStage.PreBlock; } }
        public int Order { get { return 200; } }

        public void Apply(DamageContext ctx)
        {
            if (ctx.Target.GetStatus(StatusKind.Vulnerable) > 0)
            {
                ctx.Amount = DamageMath.MulPercent(ctx.Amount, 150);
            }
        }
    }

    public sealed class WeaknessHook : IDamageHook
    {
        public DamageStage Stage { get { return DamageStage.PreBlock; } }
        public int Order { get { return 300; } }

        public void Apply(DamageContext ctx)
        {
            if (ctx.Source == null) return;
            if (ctx.Source.GetStatus(StatusKind.Weak) > 0)
            {
                ctx.Amount = DamageMath.MulPercent(ctx.Amount, 75);
            }
        }
    }

    public sealed class BlockAbsorbHook : IDamageHook
    {
        public DamageStage Stage { get { return DamageStage.Block; } }
        public int Order { get { return 100; } }

        public void Apply(DamageContext ctx)
        {
            CombatantState t = ctx.Target;
            if (t.Block <= 0 || ctx.Amount <= 0) return;

            int absorbed = t.Block < ctx.Amount ? t.Block : ctx.Amount;
            t.Block -= absorbed;
            ctx.Amount -= absorbed;
            ctx.Absorbed = absorbed;
        }
    }

    /// <summary>
    /// 「受伤延迟」—— 受击后把 X% 的伤害记成 <see cref="StatusKind.Deferred"/>，
    /// 在**自己下个回合开始**一次性承受。
    ///
    /// 【为什么挂在 PostBlock】护甲先挡，剩下的才值得延迟。
    /// 若挂 PreBlock，"延迟"会连护甲本该挡掉的那部分一起记账 —— 等于白送一条命。
    ///
    /// 【它是钩子，不是特例代码】以后"某个角色天生延迟 30%"只是
    /// `pipeline.Add(new DeferredDamageHook(30))`，不需要动 DamageService 一个字。
    /// </summary>
    public sealed class DeferredDamageHook : IDamageHook
    {
        private readonly int _percent;

        public DeferredDamageHook(int percent)
        {
            if (percent <= 0 || percent > 100)
            {
                throw new ArgumentOutOfRangeException("percent", "延迟比例必须在 1~100 之间，收到 " + percent);
            }
            _percent = percent;
        }

        public DamageStage Stage { get { return DamageStage.PostBlock; } }
        public int Order { get { return 100; } }

        public void Apply(DamageContext ctx)
        {
            if (ctx.Amount <= 0) return;

            int deferred = DamageMath.CeilPercent(ctx.Amount, _percent);
            if (deferred <= 0) return;

            ctx.Amount -= deferred;
            ctx.Target.AddStatus(StatusKind.Deferred, deferred);

            if (ctx.Sink != null)
            {
                ctx.Sink.Emit(new StatusAppliedEvent(ctx.Target.Id, StatusKind.Deferred, deferred));
            }
        }
    }
}
