using UnityEngine;

/// <summary>
/// 输入后端（L5）：全项目唯一允许出现 UnityEngine.Input 的地方。
/// 只负责"把原始输入加工成意图"，不判断该不该切状态。
/// </summary>
public class PlayerInputReader : MonoBehaviour
{
    private Player _player;

    private void Awake()
    {
        _player = GetComponent<Player>();
    }

    private void Update()
    {
        if (_player == null) return;

        Vector3 axis = new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));

        // 每帧都写，包括松手时的零值 —— 状态机会自己切回 Idle
        _player.SetMoveIntent(axis);

        // 发意图，不直接指定目标状态。合不合法由转移表回答，
        // 冲突谁赢由目标状态的 Priority 决定 —— 这里都不用管
        _player.StateMachine.RequestIntent(
            _player.Data.HasMoveInput ? IntentId.Move : IntentId.Idle,"input");
    }
}
