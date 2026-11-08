// L0.5 数据层 · 遗物的**可移植形态**（纯 C#，不引用 UnityEngine）
//
// 【这个文件为什么存在 —— 它解决的不是"能不能存成资产"，而是"存什么"】
//
// S24 的遗物表长这样：
//     new RelicSpec(IronRing, "铁环", ...) { CombatHooks = delegate { return new[]{ new CombatStartBlockHook(6) }; } }
// 它能跑，但**没法序列化**：一个 C# 委托烘不进 .asset、也写不进 JSON。
// 于是"在 Inspector 里改遗物"这件事在 S24 是做不到的 —— 不是缺一个 SO 类，
// 是数据模型里根本没有"6"这个数，只有一段"运行时会 new 出 6"的代码。
//
// 所以顺序必须是：先把行为拆成**种类 + 数值**（本文件的 RelicHookKind / RelicHookDef），
// 再让 SO、JSON、配置表随便哪种格式去存它。反过来做（先建 SO 再把委托塞进去）会卡死。
//
// 【为什么放在 Content 而不是 Logic】
// 它是"内容长什么样"，不是"逻辑怎么算"。Logic 只认识 RelicSpec / ICombatHook / IDamageHook。
// 放在 Content 的附带好处：核心层指纹（Logic + Orchestration）不因此变化 ——
// 这一轮改的全是"内容怎么存"，不该动核心层的任何一个字节。
//
// 【为什么枚举按序号存会有坑】
// Unity 把 enum 序列化成整数。所以 asset 里写的是 `Kind: 3` 而不是 `Kind: Thorn`。
// 一旦有人调整 RelicHookKind 的成员顺序，**所有已有的 .asset 会静默指向另一种钩子** ——
// 表现是"铁环变成反伤 6 点"，不报错、不崩。因此：
//   · 成员显式赋值（= 1 / = 2 / = 3），不靠位置；
//   · RelicBuilder 对未知序号当场抛异常，并说明"改过枚举顺序就会这样"。

using System;
using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Content
{
    /// <summary>遗物在战斗侧能做的事。<b>新增一种 = 加一个成员 + 在 RelicBuilder 里加一个 case</b>。</summary>
    public enum RelicHookKind
    {
        /// <summary>战斗开始（第一回合清甲之后）获得护甲。参数 = 护甲量。</summary>
        CombatStartBlock = 1,

        /// <summary>你造成的伤害 +N%。参数 = 百分比（25 表示 ×1.25）。</summary>
        PlayerDamageBonus = 2,

        /// <summary>受到攻击后反伤。参数 = 反伤量。</summary>
        Thorn = 3,
    }

    /// <summary>开局属性的修正方式。加区在乘区之前，顺序由种类决定而不是拾取顺序。</summary>
    public enum RelicStatMode
    {
        /// <summary>+12 / +1。</summary>
        Add = 0,

        /// <summary>×90%（整数百分比）。</summary>
        Percent = 1,
    }

    /// <summary>遗物的一条开局修正。两个字段就能表达现有全部开局型遗物。</summary>
    [Serializable]
    public sealed class RelicStatDef : IRelicPart
    {
        public StatKind Kind;
        public RelicStatMode Mode;
        public int Value;

        public void ApplyTo(RelicDefinition def) { def.Stats.Add(this); }
    }

    /// <summary>遗物的一条战斗钩子。参数只有一个数值 —— 现有的三种钩子都只需要一个。</summary>
    [Serializable]
    public sealed class RelicHookDef : IRelicPart
    {
        public RelicHookKind Kind;
        public int Magnitude;

        public void ApplyTo(RelicDefinition def) { def.Hooks.Add(this); }
    }

    /// <summary>
    /// 写内容时用的"一段" —— 让遗物表能写成一句话：
    /// <code>Relic(IronRing, "铁环", "...", Hook(RelicHookKind.CombatStartBlock, 6))</code>
    /// 而不是先 new 一个 def、再 manual Add 两次。它不参与序列化。
    /// </summary>
    public interface IRelicPart
    {
        void ApplyTo(RelicDefinition def);
    }

    /// <summary>
    /// 一件遗物的完整数据。**这是唯一能被存下来的形状**：
    /// 字段全是基本类型与列表，没有委托、没有引擎类型。
    /// .asset 里存的就是它（见 Data/RelicDef.cs），headless 用的也是它。
    /// </summary>
    [Serializable]
    public sealed class RelicDefinition
    {
        public string Id;
        public string DisplayName;
        public string Description;
        public bool IsIntrinsic;

        public List<RelicStatDef> Stats = new List<RelicStatDef>();
        public List<RelicHookDef> Hooks = new List<RelicHookDef>();
    }

    /// <summary>
    /// 数据 → 运行时（RelicSpec）。**这是整条链路上唯一一个把"种类 + 数值"变成代码的地方**，
    /// 所以加一种遗物效果只需要动这里一处；而 SO / 配置表 / 代码表三种来源都经过它，
    /// 于是"资产里的遗物"和"代码里的遗物"不可能长得不一样。
    /// </summary>
    public static class RelicBuilder
    {
        public static IRelicCatalog BuildAll(IEnumerable<RelicDefinition> definitions)
        {
            if (definitions == null) throw new ArgumentNullException("definitions");

            RelicCatalog catalog = new RelicCatalog();
            foreach (RelicDefinition def in definitions)
            {
                catalog.Add(Build(def));   // 重复 id 由 RelicCatalog 抛
            }
            return catalog;
        }

        public static RelicSpec Build(RelicDefinition def)
        {
            if (def == null) throw new ArgumentNullException("def");
            if (string.IsNullOrEmpty(def.Id))
            {
                throw new ArgumentException("遗物定义必须有 id（空 id 会静默消失，所以这里直接拦）", "def");
            }

            RelicSpec spec = new RelicSpec(def.Id, def.DisplayName, def.Description, def.IsIntrinsic);

            BuildSetup(def, spec);
            BuildHooks(def, spec);

            return spec;
        }

        // ——— 开局修正 ———
        private static void BuildSetup(RelicDefinition def, RelicSpec spec)
        {
            if (def.Stats == null || def.Stats.Count == 0) return;

            List<IRunSetupModifier> modifiers = new List<IRunSetupModifier>(def.Stats.Count);

            for (int i = 0; i < def.Stats.Count; i++)
            {
                RelicStatDef stat = def.Stats[i];
                if (stat == null) continue;

                // 越界属性种类在这里就炸。等到 GrantRelic 时才炸的话，报错里没有遗物 id，
                // 而且只有"这一局恰好抽到它"才会暴露 —— 六件里有一件永远抽不到就永远查不出来。
                int kind = (int)stat.Kind;
                if (kind < 0 || kind >= RunStats.KindCount)
                {
                    throw new InvalidOperationException(
                        "遗物 " + def.Id + " 的属性种类 " + kind + " 未登记（StatKind 只有 "
                        + RunStats.KindCount + " 项）。资产里的枚举按序号存，改过枚举成员顺序就会这样。");
                }

                switch (stat.Mode)
                {
                    case RelicStatMode.Add:
                        modifiers.Add(new StatAddModifier(stat.Kind, stat.Value));
                        break;

                    case RelicStatMode.Percent:
                        if (stat.Value < 0)
                        {
                            throw new InvalidOperationException(
                                "遗物 " + def.Id + " 的百分比不能为负：" + stat.Value);
                        }
                        modifiers.Add(new StatPercentModifier(stat.Kind, stat.Value));
                        break;

                    default:
                        throw new InvalidOperationException(
                            "遗物 " + def.Id + " 的修正方式 " + (int)stat.Mode + " 未登记");
                }
            }

            if (modifiers.Count > 0) spec.Setup = modifiers.ToArray();
        }

        // ——— 战斗 / 伤害钩子 ———
        private static void BuildHooks(RelicDefinition def, RelicSpec spec)
        {
            if (def.Hooks == null || def.Hooks.Count == 0) return;

            // 先整体校验一遍再装工厂：宁可整件遗物装不上，也不要"装上了但少一条钩子"。
            bool hasCombat = false;
            bool hasDamage = false;

            for (int i = 0; i < def.Hooks.Count; i++)
            {
                RelicHookDef hook = def.Hooks[i];
                if (hook == null) continue;

                if (hook.Magnitude <= 0)
                {
                    throw new InvalidOperationException(
                        "遗物 " + def.Id + " 的钩子 " + hook.Kind + " 数值必须为正：" + hook.Magnitude);
                }

                if (!IsKnown(hook.Kind))
                {
                    throw new InvalidOperationException(
                        "遗物 " + def.Id + " 的钩子种类 " + (int)hook.Kind + " 未登记。"
                        + "资产里的枚举按序号存，改过 RelicHookKind 的成员顺序就会指向别的钩子。");
                }

                if (hook.Kind == RelicHookKind.CombatStartBlock) hasCombat = true;
                else hasDamage = true;
            }

            // 拷一份快照：工厂被调用时不再读 def（资产在运行期理论上可变，
            // 而"同一局里两场战斗的钩子参数不一样"会是个极难复现的 bug）。
            RelicHookDef[] snapshot = new RelicHookDef[def.Hooks.Count];
            for (int i = 0; i < def.Hooks.Count; i++) snapshot[i] = def.Hooks[i];

            // ★ 工厂里**每次重新 new**。这不是多余：钩子几乎一定带计数器，
            //   把现成实例缓存起来会让上一场的数带进下一场（见 RelicSpec 文件头的铁律）。
            //   现在的三种钩子恰好都无状态，所以看不出问题 —— 正因为看不出，才更要按规矩写。
            if (hasCombat) spec.CombatHooks = delegate { return CreateCombatHooks(snapshot); };
            if (hasDamage) spec.DamageHooks = delegate { return CreateDamageHooks(snapshot); };
        }

        private static ICombatHook[] CreateCombatHooks(RelicHookDef[] hooks)
        {
            List<ICombatHook> result = new List<ICombatHook>(hooks.Length);

            for (int i = 0; i < hooks.Length; i++)
            {
                RelicHookDef hook = hooks[i];
                if (hook == null || hook.Kind != RelicHookKind.CombatStartBlock) continue;
                result.Add(new CombatStartBlockHook(hook.Magnitude));
            }

            return result.ToArray();
        }

        private static IDamageHook[] CreateDamageHooks(RelicHookDef[] hooks)
        {
            List<IDamageHook> result = new List<IDamageHook>(hooks.Length);

            for (int i = 0; i < hooks.Length; i++)
            {
                RelicHookDef hook = hooks[i];
                if (hook == null) continue;

                switch (hook.Kind)
                {
                    case RelicHookKind.PlayerDamageBonus:
                        result.Add(new PlayerDamageBonusHook(hook.Magnitude));
                        break;

                    case RelicHookKind.Thorn:
                        result.Add(new ThornHook(hook.Magnitude));
                        break;
                }
            }

            return result.ToArray();
        }

        private static bool IsKnown(RelicHookKind kind)
        {
            return kind == RelicHookKind.CombatStartBlock
                || kind == RelicHookKind.PlayerDamageBonus
                || kind == RelicHookKind.Thorn;
        }
    }
}
