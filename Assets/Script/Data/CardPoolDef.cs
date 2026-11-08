// L0 数据层 · 卡池资产
//
// 和别的 SO 一样，它承载的是**一条数据**：池子里有哪些牌、抽几张、不想拿时用哪张卡、
// 以及**选中之后去哪**。BuildPool() 是 L0 → L3 唯一的门 —— 烘完之后 L3 只认 CardPool。
//
// 【为什么三份池共用一个类】
// 战斗奖励 / 问号事件 / 局内发现只是 Destination 不同 —— 给它们各建一个 SO 类，
// 就会长成三份几乎一样的文件，而差异只有一个枚举字段。
//
// 【为什么做成资产】"打怪给什么牌"和"问号事件抽几张"是调平衡时改得最勤的两处。
// 做成资产后可以在 Inspector 里直接调，不必重编译（与卡牌库同一个口径）。
// 没有资产时运行时退回 PrototypeContent.BuildPools() —— 点 Play 仍然零手工步骤。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Orchestration;

namespace Yx3d.Data
{
    [CreateAssetMenu(menuName = "yx3d/卡池", fileName = "Pool_")]
    public sealed class CardPoolDef : ScriptableObject
    {
        [Tooltip("全局唯一。文件名也用它 —— 运行时按 GameData/Pools/<id> 找资产。")]
        public string Id;

        public string Title = "";

        [TextArea]
        public string Description = "";

        [Tooltip("抽几张候选。不含放弃项 —— 选项总数 = 它 + 1。")]
        public int PickCount = 3;

        [Tooltip("不想拿时的选项卡 id，应当指向一张 Event 类的空效果牌。留空 = 不给放弃的选项。")]
        public string SkipCardId = "skip_reward";

        [Tooltip("候选牌池（CardDef.Id）。应互不重复。只有去向允许的类别会被收进面板。")]
        public List<string> Pool = new List<string>();

        [Tooltip("选中之后去哪。AddToDeck=整局牌库 / ResolveEffects=结算那张牌的效果 / AddToHand=只进本场手牌")]
        public CardOptionDestination Destination = CardOptionDestination.AddToDeck;

        [Tooltip("放弃项的去向，默认 Nothing（什么都不做）。")]
        public CardOptionDestination SkipDestination = CardOptionDestination.Nothing;

        public CardPool BuildPool()
        {
            // 池子**拷一份**再交给 L3：否则运行期还在引用 SO 的列表，
            // 在 Inspector 里一改就会当场改到正在进行的这一局。
            return new CardPool(Id, Title, Description, PickCount, SkipCardId,
                                new List<string>(Pool), Destination, SkipDestination);
        }

        private void OnValidate()
        {
            if (string.IsNullOrEmpty(Id)) Id = name;
        }
    }
}
