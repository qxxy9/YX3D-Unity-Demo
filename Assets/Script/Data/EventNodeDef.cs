// L0 数据层 · 事件类节点资产
//
// 一份 EventNodeDef 描述的是"触发后向玩家抛出哪几张卡"。
// 加一种新节点（宝箱 / 问号 / 神龛）= 在 Unity 里 New 一个这个资产 + 填几个 Id，
// 不需要碰任何 C# —— 这就是验收标准 5「加一种新节点 ≈ 加一个资产，不改核心代码」的硬证据。
//
// 【它与"摆在场景哪个位置"无关】
// 同一份定义可以挂在多个方块上，各自独立消耗。
// 所以场景节点 id（MapNodeId）与事件定义 id（EventDefId）是两个字段，不能合并。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Orchestration;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/事件节点", fileName = "Event_")]
    public sealed class EventNodeDef : ScriptableObject
    {
        [Tooltip("全局唯一。CardChoicePayload.EventDefId 用它。")]
        public string Id;

        [Tooltip("卡牌面板的抬头，例如「废弃的营地」。留空时自动取资产名。")]
        public string Title;

        [TextArea(2, 4)]
        public string Description;

        [Tooltip("选项卡：填 CardDef 的 Id，顺序即显示顺序。与 PoolId 二选一。")]
        public List<string> Options = new List<string>();

        [Tooltip("随机池节点（问号事件）：填 CardPoolDef 的 Id，选项现场 roll。" +
                 "与 Options 二选一 —— 两者都填会在运行时报可见错误。")]
        public string PoolId;

        public EventNodeSpec ToSpec()
        {
            // PoolId 非空 = 随机池节点。这条约定与 L3 的 EventNodeSpec 完全一致
            // （那边也是"两者都填 = 配错"），所以资产路径和代码路径烘出来的东西同构。
            if (!string.IsNullOrEmpty(PoolId))
            {
                return new EventNodeSpec(Id, Title, Description, PoolId);
            }

            return new EventNodeSpec(Id, Title, Description,
                Options != null ? Options.ToArray() : null);
        }

        private void OnValidate()
        {
            if (string.IsNullOrEmpty(Title)) Title = name;
        }
    }
}
