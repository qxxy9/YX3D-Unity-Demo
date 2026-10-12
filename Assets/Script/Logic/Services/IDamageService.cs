// L1 逻辑层 · 伤害结算（纯 C#）
//
// 【修饰器管线 · 顺序写死，不允许随意调整】
//   基础值 → 来源加成(力量 Strength) → 目标易伤(×1.5) → 来源虚弱(×0.75)
//          → 目标护甲吸收 → 钳制(最低 0) → 写入 Hp → 发 DamageDealtEvent
//
// 依据：架构设计.md L2 —— "修饰器管线数值结算顺序写死"。
// 顺序一旦不定，就会出现"先扣甲还是先乘区"的口径分歧，改一张牌要全场回归。
//
// 注：文档里的中文标签写作「来源乘区(易伤)」「目标减免(虚弱)」，
//     但易伤挂在目标身上、虚弱挂在来源身上才是通用口径（杀戮尖塔口径）。
//     这里采用【文档的顺序位置 + 通用语义】，并在此显式记录，避免后人误改。

namespace Yx3d.Logic
{
    public interface IDamageService
    {
        /// <summary>结算一次伤害。返回真正扣到血上的数值。</summary>
        int Apply(CombatantState source, CombatantState target, int baseAmount,
                  EventSink sink, string dedupeKey);
    }

    public sealed class DamageService : IDamageService
    {
        public int Apply(CombatantState source, CombatantState target, int baseAmount,
                         EventSink sink, string dedupeKey)
        {
            if (target == null) return 0;

            int value = baseAmount;

            // ① 来源加成（力量）
            if (source != null) value += source.Strength;

            // ② 目标易伤 ×1.5
            if (target.Vulnerable > 0) value = MulPercent(value, 150);

            // ③ 来源虚弱 ×0.75
            if (source != null && source.Weak > 0) value = MulPercent(value, 75);

            // ④ 目标护甲吸收
            int absorbed = 0;
            if (target.Block > 0 && value > 0)
            {
                absorbed = target.Block < value ? target.Block : value;
                target.Block -= absorbed;
                value -= absorbed;
            }

            // ⑤ 钳制（最低 0）→ ⑥ 写入
            if (value < 0) value = 0;
            target.Hp -= value;

            bool lethal = target.Hp <= 0;

            // ⑦ 发事件
            if (sink != null)
            {
                sink.EmitOnce(new DamageDealtEvent(
                    source != null ? source.Id : null,
                    target.Id, value, absorbed, lethal), dedupeKey);
            }

            return value;
        }

        /// <summary>向下取整的百分比乘法，避免浮点误差跨运行时不一致。</summary>
        private static int MulPercent(int value, int percent)
        {
            if (value <= 0) return value;
            return (int)((long)value * percent / 100L);
        }
    }
}
