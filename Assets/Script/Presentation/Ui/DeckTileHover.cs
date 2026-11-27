// L4 表现层 · 卡砖悬浮探针（S70）
//
// 【为什么要单独一个组件】选牌面板的卡砖是 Image + Button，不是战斗手牌那个 CardView。
// CardView 自带 IPointerEnter/Exit（手牌悬停抬起就靠它），卡砖没有 ——
// 所以这里补一个最小的探针，只做一件事：把"指针进来了/出去了"报给面板。
//
// 【为什么状态不自己留着】和 CardView 一样（见 CardHandView.HoverIndex）：
// 组件负责"知道"，面板负责"决定"。悬浮要显示什么、显示在哪儿、什么时候收起来，
// 都是面板的事 —— 组件里再存一份"我是不是被悬浮着"，只会多出一个可能不同步的状态。

using System;
using UnityEngine;
using UnityEngine.EventSystems;

public class DeckTileHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    /// <summary>这块砖对应牌库里的哪一个下标（同名三张靠它区分，不是"第几个砖"）。</summary>
    public int DeckIndex;

    /// <summary>指针进入。参数是牌库下标。</summary>
    public Action<int> Entered;

    /// <summary>指针离开。</summary>
    public Action Exited;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (Entered != null) Entered(DeckIndex);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (Exited != null) Exited();
    }
}
