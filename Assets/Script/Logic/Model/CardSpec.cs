// L1 逻辑层 · 卡牌静态定义（纯 C#）
//
// 【铁律】本文件属于纯逻辑层：禁止 using UnityEngine，禁止出现任何引擎类型。
//         对应的 SO 定义在 L0（Assets/Script/Data/CardDef.cs），由 CardDef.ToSpec() 搬运到这边。
//         依据：_output/2026-09-24-roguelike-card-arch/架构设计.md Q2
//         —— 卡牌 = CardDef(SO 纯数据) + EffectDef(SO 效果配方) + IEffectExecutor(C# 行为)
//
// 【为什么不用 SO 直接当模型】SO 不能持运行时引用、不能序列化运行时状态、无法被遗物/状态动态改；
//         而且 SO 必须 using UnityEngine，L1 就没法 headless 跑了。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    /// <summary>
    /// 卡牌类别。用于权限表 CardPermissionPolicy：决定"当前模态下能打哪类卡"。
    /// 用 [Flags] 而不是"每个场景一个枚举值"，是为了避免状态爆炸
    /// （依据：上层模式状态机设计.md —— 权限用表，不用状态）。
    /// </summary>
    [System.Flags]
    public enum CardCategory
    {
        None = 0,
        Combat = 1,     // 战斗内使用的牌（攻击 / 技能 / 能力）
        MapItem = 2,    // 地图道具卡（本轮留位未使用）
        Shop = 4,       // 商店卡（本轮留位未使用）
        Event = 8,      // 事件类卡：休息 / 升级 / 开启宝箱 …（本作核心差异）
    }

    public enum CardType
    {
        Attack = 0,
        Skill = 1,
        Power = 2,
        Event = 3,      // 事件类卡牌（休息/升级/开启宝箱…）
    }

    public enum TargetKind
    {
        None = 0,
        Self = 1,
        EnemySingle = 2,
        EnemyAll = 3,
    }

    /// <summary>效果配方的种类。只描述"做什么"，行为在 IEffectExecutor 里。</summary>
    public enum EffectKind
    {
        Damage = 0,
        Block = 1,
        Draw = 2,
        Heal = 3,
        ApplyStatus = 4,

        // ——— 以下为事件类效果，S4/S5 落地。现在先定义好，
        //     目的是让后续加事件节点不需要回来改 Logic（验证"不改核心代码"）。
        Rest = 5,           // 休息：回血
        Upgrade = 6,        // 升级：强化一张牌
        OpenChest = 7,      // 开启宝箱：获得资源
    }

    public enum StatusKind
    {
        Strength = 0,       // 攻击加成（每层 +1 伤害）
        Vulnerable = 1,     // 易伤：受到伤害 ×1.5
        Weak = 2,           // 虚弱：造成伤害 ×0.75
    }

    /// <summary>
    /// 效果配方 —— 一个 Kind + 若干参数。纯值类型，可安全拷贝。
    /// 注意：这里刻意"扁平化"（Magnitude + 一个可选 Status），
    /// 而不是搞成多态对象树 —— 值类型才能在 headless 里零分配地传。
    /// </summary>
    public readonly struct EffectSpec
    {
        public readonly EffectKind Kind;
        public readonly int Magnitude;
        public readonly StatusKind Status;
        public readonly bool HasStatus;

        /// <summary>数值型效果：Damage 6 / Block 5 / Draw 1 / Heal 8 / Rest 12 / Upgrade 1</summary>
        public EffectSpec(EffectKind kind, int magnitude)
        {
            Kind = kind;
            Magnitude = magnitude;
            Status = StatusKind.Strength;
            HasStatus = false;
        }

        /// <summary>状态型效果：ApplyStatus(Vulnerable, 2)</summary>
        public EffectSpec(EffectKind kind, StatusKind status, int stacks)
        {
            Kind = kind;
            Magnitude = stacks;
            Status = status;
            HasStatus = true;
        }

        public override string ToString()
        {
            return HasStatus
                ? Kind + "(" + Status + " " + Magnitude + ")"
                : Kind + "(" + Magnitude + ")";
        }
    }

    /// <summary>
    /// 一张卡的静态定义（运行时不可变；临时改费请记在 CardInstance.CostModifier）。
    /// 跨资产引用一律用 string Id —— 这样存档只存字符串，将来换 Addressables 也不用改模型。
    /// </summary>
    public sealed class CardSpec
    {
        public string Id;
        public string DisplayName;
        public int Cost;
        public CardCategory Category;
        public CardType Type;
        public TargetKind Target;
        public IReadOnlyList<EffectSpec> Effects;

        public CardSpec(string id, string displayName, int cost,
                        CardCategory category, CardType type, TargetKind target,
                        IReadOnlyList<EffectSpec> effects)
        {
            Id = id;
            DisplayName = displayName;
            Cost = cost;
            Category = category;
            Type = type;
            Target = target;
            Effects = effects ?? EmptyEffects;
        }

        private static readonly EffectSpec[] EmptyEffects = new EffectSpec[0];

        public override string ToString()
        {
            return DisplayName + "[" + Id + "] cost=" + Cost + " " + Type;
        }
    }
}
