// L4 表现层 · 屏幕级指针接收器
//
// 存在的理由：uGUI 里"点了空白处"这件事必须由一个覆盖全屏的 Image 来接收，
// 而它得挂 IPointerClickHandler 才能把事件抛出来。
//
// 【S6.1 起它多担一件事：报指针位置】
// 敌人拾取不能走 uGUI 的 pointer 事件（这块挡板永远排在物理射线前面，见 UiRoot 的说明），
// 得由 CardBoardView 自己打射线。打射线要知道指针在哪 —— 而这块挡板是全屏的，
// 指针只要不在卡片上就一定会经过它，所以由它把位置转出来最省事，
// 也避免有人为了坐标去读 UnityEngine.Input（那是 yx3d 的铁律：只允许一个文件读输入）。
//
// 不用 EventTrigger 组件：那需要在 Inspector 里配事件类型，属于"手工步骤"；
// 这里要保持"点 Play 就能跑"。

using UnityEngine;
using UnityEngine.EventSystems;

public class PointerCatcher : MonoBehaviour,
    IPointerClickHandler, IPointerMoveHandler, IPointerEnterHandler, IPointerExitHandler
{
    public System.Action<PointerEventData> Clicked;

    /// <summary>最近一次的指针位置（屏幕像素）。</summary>
    public Vector2 Position { get; private set; }

    /// <summary>指针此刻是否在本接收器上。指针移到卡片上会变 false。</summary>
    public bool HasPointer { get; private set; }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (Clicked != null) Clicked(eventData);
    }

    public void OnPointerMove(PointerEventData eventData)
    {
        Position = eventData.position;
        HasPointer = true;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        Position = eventData.position;
        HasPointer = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        HasPointer = false;
    }
}
