// L1 逻辑层 · 局内属性（纯 C#）
//
// 【为什么属性不是字段，而是"基值 + 有序修正器"】
// 见 yx3d/11-遗物与多角色架构.md §1.1。一句话：
//   直接写 player.Strength += 1 会丢掉"这个 +1 是谁给的"，
//   于是将来做"移除遗物 / 诅咒 / 临时失效"时没人知道该减多少。
// 这里保留来源：每个修正器是一个对象，读的时候按顺序算出来。
//
// 【顺序是常量，不是拾取顺序】
// 三条铁律：
//   ① 同类之间**可交换**（加法互换、乘法互换），所以同类同 Order 不会打架。
//   ② **加区一定在乘区之前**（Flat=100 < Percent=200）。
//      否则"护身符 +12 生命"和"诅咒 ×0.9 生命"的结果会取决于玩家先捡到哪件 ——
//      而玩家看得见拾取顺序、算不出结果。这正是 11 号文档开头那个 12 / 11 的例子。
//   ③ 顺序只由「有哪些遗物」决定，绝不由「先捡到哪件」决定。
//
// 【为什么修正器是"对每个 StatKind 各调一次"而不是"一次改一整张表"】
// 一次改整张表的修正器要自己判"我这个改的是哪个属性"，于是每个修正器里都有一份
// 属性清单 —— 加一个新属性就要回去改所有修正器。按 kind 逐个调用则相反：
// 修正器只回答"给我一个数，我返回一个数"，不认识属性清单。

using System;
using System.Collections.Generic;

namespace Yx3d.Logic
{
    public enum StatKind
    {
        /// <summary>最大生命。整局有效。</summary>
        MaxHp = 0,

        /// <summary>每回合能量。</summary>
        EnergyPerTurn = 1,

        /// <summary>手牌上限（每回合抽到几张）。</summary>
        HandSize = 2,
    }

    /// <summary>
    /// 开局一次的属性修正。**整局只应用一次**（见 11 号文档 §1.4 的翻车案例：
    /// "最大生命 +10"若写成战斗钩子，会变成"每打一场血条长一截"）。
    /// </summary>
    public interface IRunSetupModifier
    {
        /// <summary>同属性内的先后。小的先跑。加区 Flat=100，乘区 Percent=200。</summary>
        int Order { get; }

        /// <summary>这个修正器作用在哪种属性上。</summary>
        StatKind Kind { get; }

        /// <summary>给定当前值，返回新值。不读外部状态 —— 纯函数，可单测。</summary>
        int Apply(int value);
    }

    /// <summary>加区：+12 生命 / +1 能量。</summary>
    public sealed class StatAddModifier : IRunSetupModifier
    {
        public const int FlatOrder = 100;

        private readonly StatKind _kind;
        private readonly int _amount;

        public StatAddModifier(StatKind kind, int amount)
        {
            _kind = kind;
            _amount = amount;
        }

        public int Order { get { return FlatOrder; } }
        public StatKind Kind { get { return _kind; } }
        public int Apply(int value) { return value + _amount; }
    }

    /// <summary>乘区：×1.25。百分比整数，向下取整（与 DamageMath 同一口径）。</summary>
    public sealed class StatPercentModifier : IRunSetupModifier
    {
        public const int MulOrder = 200;

        private readonly StatKind _kind;
        private readonly int _percent;

        public StatPercentModifier(StatKind kind, int percent)
        {
            if (percent < 0) throw new ArgumentOutOfRangeException("percent", "百分比不能为负：" + percent);
            _kind = kind;
            _percent = percent;
        }

        public int Order { get { return MulOrder; } }
        public StatKind Kind { get { return _kind; } }

        public int Apply(int value)
        {
            if (value <= 0) return value;
            return (int)((long)value * _percent / 100L);
        }
    }

    /// <summary>
    /// 一局的属性视图。**不存结果，每次 Get 现算** —— 所以拿到它的人不可能读到"算到一半"的值。
    ///
    /// 【基值从哪来】`SetBase`，由 L3 的 RunContext 在开局喂一次（内容层给的设计值）。
    /// 【修正器从哪来】`Add`，由遗物表在开局/拾取时装配。
    /// </summary>
    public sealed class RunStats
    {
        /// <summary>
        /// StatKind 的项数。**表与枚举必须对齐**（同 StatusCatalog 的做法）：
        /// 枚举加了成员却没改这个常量，第一次 Get 就炸，而不是静默读到 0。
        /// </summary>
        public const int KindCount = 3;

        private readonly int[] _base = new int[KindCount];
        private readonly List<IRunSetupModifier> _modifiers = new List<IRunSetupModifier>();

        static RunStats()
        {
            // 枚举项数必须等于 KindCount，且每一项的序号连续
            Array values = Enum.GetValues(typeof(StatKind));
            if (values.Length != KindCount)
            {
                throw new InvalidOperationException(
                    "StatKind 有 " + values.Length + " 项，但 RunStats.KindCount = " + KindCount + " —— 加了属性没改常量");
            }
            for (int i = 0; i < values.Length; i++)
            {
                if ((StatKind)values.GetValue(i) != (StatKind)i)
                {
                    throw new InvalidOperationException("StatKind 的序号必须从 0 连续排列");
                }
            }
        }

        public int ModifierCount { get { return _modifiers.Count; } }

        public void SetBase(StatKind kind, int value)
        {
            CheckKind(kind);
            _base[(int)kind] = value;
        }

        public int GetBase(StatKind kind)
        {
            CheckKind(kind);
            return _base[(int)kind];
        }

        /// <summary>
        /// 加一个修正器。**线性插入**而不是"先 Add 后 Sort"：List.Sort 不是稳定排序，
        /// 同 Order 的两个修正器先后会变成实现细节（与 DamagePipeline.Add 同一理由）。
        /// </summary>
        public void Add(IRunSetupModifier modifier)
        {
            if (modifier == null) throw new ArgumentNullException("modifier");
            CheckKind(modifier.Kind);

            int at = _modifiers.Count;
            for (int i = 0; i < _modifiers.Count; i++)
            {
                if (_modifiers[i].Order > modifier.Order) { at = i; break; }
            }
            _modifiers.Insert(at, modifier);
        }

        /// <summary>清空修正器（保留基值）。重算属性前调它 —— 见 RunContext.RecalculateStats。</summary>
        public void ClearModifiers()
        {
            _modifiers.Clear();
        }

        /// <summary>当前值 = 基值跑完整条修正器链。</summary>
        public int Get(StatKind kind)
        {
            CheckKind(kind);

            int value = _base[(int)kind];
            for (int i = 0; i < _modifiers.Count; i++)
            {
                IRunSetupModifier m = _modifiers[i];
                if (m.Kind != kind) continue;
                value = m.Apply(value);
            }
            return value;
        }

        /// <summary>
        /// 越界种类**抛异常**，不返回 0。
        /// "读不到就当 0"会让"枚举加了、表没改"表现为"这个属性永远是 0"，
        /// 而不是一次当场可见的错误（同 StatusCatalog 的口径）。
        /// </summary>
        private static void CheckKind(StatKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= KindCount)
            {
                throw new ArgumentOutOfRangeException("kind", "未登记的属性种类：" + kind);
            }
        }
    }
}
