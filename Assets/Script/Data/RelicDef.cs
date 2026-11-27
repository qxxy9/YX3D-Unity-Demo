// L0 数据层 · 遗物资产（S26）
//
// 【它和 RelicDefinition 的分工】
// RelicDefinition 是**可移植的那一半**（纯 C#，能被 SO / JSON / 配置表任意一种装下）。
// RelicDef 是**Unity 的那一半**：它多两个只有引擎才有的东西 ——
//   · 一个资产身份（可以拖进 Inspector、被别的资产引用、有 .meta 和 guid）；
//   · 一个 Sprite Icon 挂点（美术资源是 UnityEngine.Object，永远进不了逻辑层）。
// 数据字段与 Icon 分开放，就是为了让"拷走数据"这件事不需要动美术引用。
//
// 【为什么字段是平铺的，而不是嵌一个 RelicDefinition】
// 与 CardDef / EnemyDef / EncounterDef 保持一致：Inspector 里不需要展开一层 foldout。
// 代价是 ToDefinition() 要逐字段抄一遍 —— 但这六行抄写换来的是"资产里看到什么就是什么"。
//
// 【Icon 在重新生成时不会被清掉】
// 生成器只写数据字段。理由很实际：重新生成是为了同步代码里的数值，
// 若顺手把 Icon 清空，每点一次菜单就要重新拖一次美术 —— 没人会愿意用资产了。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Content;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/遗物", fileName = "Relic")]
    public sealed class RelicDef : ScriptableObject
    {
        public string Id;
        public string DisplayName;

        [TextArea(2, 4)]
        public string Description;

        /// <summary>不可移除（角色特性）。现在没有"失去遗物"的机制，它只影响掉落候选。</summary>
        public bool IsIntrinsic;

        /// <summary>会不会进随机掉落池（S92）。诅咒遗物为 false —— 只从事件里买。</summary>
        public bool Droppable = true;

        /// <summary>
        /// 效果由宿主结算、本件只负责展示（S113）。目前只有夜行契约。
        /// 它让 Y3 那条"每件遗物都得有载荷"放过这一件 —— 理由见 RelicDefinition.HostDriven。
        /// </summary>
        public bool HostDriven;

        /// <summary>开局修正（整局一次）。加区 / 乘区由 Mode 决定。</summary>
        public List<RelicStatDef> Stats = new List<RelicStatDef>();

        /// <summary>战斗 / 伤害钩子。每种只有"种类 + 一个数"，这是它能被序列化的原因。</summary>
        public List<RelicHookDef> Hooks = new List<RelicHookDef>();

        /// <summary>
        /// 图标。**目前没有任何 UI 读它** —— 遗物栏还没做。
        /// 留着是因为它是"数据化之后才拿得到的东西"：逻辑层的 CardSpec/RelicSpec 禁 UnityEngine，
        /// 带不了 Sprite，只有资产层能挂。等做遗物栏时直接读这里，不用再改数据模型。
        /// </summary>
        public Sprite Icon;

        public RelicDefinition ToDefinition()
        {
            RelicDefinition def = new RelicDefinition
            {
                Id = Id,
                DisplayName = DisplayName,
                Description = Description,
                IsIntrinsic = IsIntrinsic,
                Droppable = Droppable,
                HostDriven = HostDriven,
            };

            // 资产里的列表可能因为"手工新建资产"而为 null，这里统一成空表，
            // 免得 RelicBuilder 里到处判空。
            if (Stats != null) def.Stats.AddRange(Stats);
            if (Hooks != null) def.Hooks.AddRange(Hooks);

            return def;
        }
    }
}
