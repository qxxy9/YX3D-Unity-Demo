// 表现层 · 商店卡面的 hover 反馈（S31）
//
// 【为什么单独一个文件】Unity 里嵌套的 MonoBehaviour 用 AddComponent 加不稳，
// 所以这种"每个卡面挂一个"的小组件必须单独成文件。
//
// 【它做什么】鼠标进 → 卡面抬起 14px、放大 6%、并提到同级最前（不然放大后会被右边的卡压住）。
// 出去 → 复位。
// 这纯粹是**视觉反馈**：购买仍然只靠点击。商店里 hover 不该有副作用，
// 否则玩家扫一眼货架就买走了一件东西。

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ShopTileHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    /// <summary>要抬起的那一格（含卡面 + 下面的价格）。</summary>
    public RectTransform Target;

    private Vector2 _restPos;
    private int _restSibling;
    private Vector3 _restScale;
    private bool _raised;

    private bool _captured;

    /// <summary>
    /// 记下基准位置/层级/缩放。
    /// 【为什么要显式调用而不是在 Awake 里做】AddComponent 会**立刻**执行 Awake，
    /// 那时 PanelView 还没来得及把 Target 指到真正的格子（刚 new 出来的组件拿不到赋值）。
    /// 所以由创建方在设好 Target 之后调一次。
    /// </summary>
    public void CaptureRest()
    {
        if (Target == null) Target = (RectTransform)transform;
        _restPos = Target.anchoredPosition;
        _restSibling = Target.GetSiblingIndex();
        _restScale = Target.localScale;
        _captured = true;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (Target == null || _raised) return;
        if (!_captured) CaptureRest();
        _raised = true;

        _restSibling = Target.GetSiblingIndex();
        Target.SetAsLastSibling();                       // 先提到最前，再抬 —— 否则右侧邻卡会盖住它
        Target.anchoredPosition = _restPos + new Vector2(0f, 14f);
        Target.localScale = _restScale * 1.06f;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (Target == null || !_raised) return;
        _raised = false;

        Target.anchoredPosition = _restPos;
        Target.localScale = _restScale;
        Target.SetSiblingIndex(_restSibling);
    }

    /// <summary>重建卡面时要复位（对象是被销毁重建的，所以这里只做保险）。</summary>
    private void OnDisable()
    {
        if (Target != null && _raised)
        {
            Target.anchoredPosition = _restPos;
            Target.localScale = _restScale;
            _raised = false;
        }
    }
}
