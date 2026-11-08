// L3 编排层 · 一场战斗的临时上下文（纯 C#）
//
// 生命周期 = 一场战斗。进战斗创建，退出丢弃。
// 不持有任何 MonoBehaviour —— 所以这一整套编排逻辑本身是可 headless 测试的。

namespace Yx3d.Orchestration
{
    public sealed class CombatContext
    {
        public bool Active;

        /// <summary>
        /// 本场战斗的门面 + 数据所有者。
        /// 注意生命周期：战斗结束后**不会**被置空（见 End 的说明），
        /// 它是"上一场战斗的事件流水"的持有者。要判断在不在战斗中，看 Active。
        /// </summary>
        public CombatManager Manager;

        /// <summary>回合阶段机。每次进战斗新建一套，避免残留阶段状态。</summary>
        public TurnPhaseMachine Phases;


        public string EncounterId;

        /// <summary>触发本场战斗的节点 id（战斗结束时标记它已消耗）。</summary>
        public string PendingNodeId;

        /// <summary>
        /// L5 意图通道：表现层（按钮）只往这里投意图，编排层（PlayerActionPhase）来消费。
        /// 这是"表现层只读、不能直接改 CombatState"的落地方式。
        /// </summary>
        public readonly PlayerActionQueue Actions = new PlayerActionQueue();

        public void Begin(string encounterId, CombatManager manager, TurnPhaseMachine phases)
        {
            Active = true;
            EncounterId = encounterId;
            Manager = manager;
            Phases = phases;
            Actions.Clear();
        }

        public void End()
        {
            Active = false;
            Phases = null;
            Actions.Clear();

            // 【刻意不清 Manager】
            // Manager 是"这一场战斗事件流水"的持有者。战斗结束那一帧，
            // CombatEnded 往往才刚刚写进流水，表现层还要把它播完。
            // 一退出就把 Manager 置空 = 最后一条事件永远读不到 —— 无头测试正是靠这条抓出来的。
            //
            // 所以约定改成：判断"此刻是否在战斗中"请用 Active（或模式机），
            // **不要**用 Manager != null。
        }
    }
}
