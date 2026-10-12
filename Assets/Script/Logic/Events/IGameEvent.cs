// L1 逻辑层 · 事件标记接口（纯 C#）
//
// 逻辑层算完只做两件事：「改数据 + 发事件」。表现层自己订阅去播动画。
// 这是"逻辑瞬时结算、表现异步播放"能成立的前提（架构设计.md 铁律②）。

namespace Yx3d.Logic
{
    /// <summary>
    /// 事件标记接口。所有具体事件都是 readonly struct，零分配、不可变、可安全进 List。
    /// 刻意不带任何成员 —— Unity 的 struct 实现接口成员会带来装箱，这里保持空标记。
    /// </summary>
    public interface IGameEvent
    {
    }
}
