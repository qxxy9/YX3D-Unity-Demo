// L3 编排层 · 探索模式
//
// 探索态是"角色 FSM 当驱动者"的场合：WASD → Intent → 转移表 → 状态登记速度 → Motor 执行。
// 所以本模式几乎什么都不做 —— 这正是设计目标：
// 模式层不该接管"怎么走"，只负责"此刻允许不允许走"。

namespace Yx3d.Orchestration
{
    public sealed class ExplorationMode : IGameMode
    {
        private readonly GameFlow _flow;

        public ExplorationMode(GameFlow flow) { _flow = flow; }

        public GameModeId Id { get { return GameModeId.Exploration; } }

        public bool CanEnter(GameModeId from) { return true; }

        public void Enter(object payload)
        {
            _flow.Combat.End();
        }

        public void Tick(float deltaTime)
        {
            // 移动由 PlayerInputReader + PlayerStateMachine 每帧自行驱动。
            // 这里刻意留空：模式层不该插手角色的逐帧动作。
        }

        public void Exit()
        {
        }
    }
}
