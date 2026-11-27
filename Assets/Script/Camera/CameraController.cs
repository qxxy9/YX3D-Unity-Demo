using UnityEngine;

/// <summary>
/// 第一人称相机装置（L4 表现层）。
///
/// 2026-10-12 重写：原来是第三人称硬跟随（Update 里 transform.position = player.position + offset，
/// 无插值、受帧率影响、offset 是 (0,0,-4)）。本游戏是第一人称，定位逻辑整体作废。
///
/// 两条约定：
///   ① 只读 PlayerData，不写 —— 表现层反向写逻辑状态会制造两个事实来源。
///      视角角度的"所有权"平时在输入层（PlayerInputReader 写 PlayerData.CameraYaw/Pitch）。
///   ② 放 LateUpdate：所有 Update（含角色位移、输入）跑完再对齐，避免相机看到上一帧的位置。
///
/// 刻意不做位置插值：第一人称相机一旦滞后就会晕。
/// （1 - exp(-k*dt) 那套插值适合第三人称跟随相机，本工程不适用的原因在此。）
///
/// 【战斗锁定（2026-10-12 增）】
/// 进入战斗后镜头交给 SetLookTarget 指定的目标，平滑转过去并盯住它。
/// 为什么需要：手牌在屏幕下方，玩家把鼠标移下去点牌时若视角仍受鼠标控制，
/// 画面会跟着往下翻 —— 一边打牌一边还要把镜头抬回来找敌人，操作和视线互相打架。
///
/// 【关于"战斗时为什么不是完全平视"（2026-10-13）】
/// 玩家原点在方块中心、眼高 0.8，换算下来眼睛离地约 1.3 米，而敌人（1.4 米高）
/// 3 米外站在地上 —— 它整个人比视线低半米多。**完全平视的话，敌人的中心正好落在
/// 手牌顶沿**（按 FOV 60 估算约 y=353，手牌顶约 y=350），也就是下半身全被牌挡住。
/// 所以这里默认把注视点压低一点（aimHeightOffset = -0.2），换来敌人整体上移、完整露在牌上方。
/// 想要完全平视就把它设为 0，但要把敌人挪远（MarkerStyle.rowForwardOffset 2.2 → 4 米左右）
/// 否则敌人会藏进手牌后面 —— 这两个参数是一件事的两半，别只改一个。
///
/// 锁定期间本脚本**仍然不写 PlayerData**：朝向由 transform 自己承载（插值起点就是
/// 上一帧的 transform.rotation）。解锁时由组合根 GameFlowHost 把**水平朝向**交还给数据层，
/// 俯仰角则在这里平滑过渡回玩家自己的值（见 BeginRecenter 的说明）。
/// </summary>
public class CameraController : MonoBehaviour
{
    /// <summary>跟随目标。字段名不可改 —— 场景里已经连好 {fileID: 374607909}。</summary>
    public Transform player;

    [Header("第一人称")]
    [Tooltip("眼睛相对角色原点的高度。角色是 1 单位高的方块，0.8 刚好在顶面之上。")]
    [SerializeField] private float eyeHeight = 0.8f;

    /// <summary>撞墙时的一次性镜头偏移，LateUpdate 里每帧衰减回零。</summary>
    private Vector3 _nudge;

    [Header("战斗锁定")]
    [Tooltip("注视点相对目标原点的垂直偏移。取负值 = 镜头略向下压，" +
             "敌人因此显示在屏幕偏上，给下方手牌让位。" +
             "改成 0 就是完全平视 —— 但敌人 3 米外会被手牌挡住下半身，要同时调远 MarkerStyle.rowForwardOffset。")]
    [SerializeField] private float aimHeightOffset = -0.2f;

    [Tooltip("转向锁定目标的速度（1/s）。太小像抽搐，太大跟不上战斗节奏。")]
    [SerializeField] private float aimSharpness = 6f;

    [Tooltip("解锁后把俯仰角交还给玩家自己的过渡时长（秒）。0 = 立刻切回（会看到一次跳变）。")]
    [SerializeField] private float recenterTime = 0.3f;

    private Player _player;
    private Transform _lookTarget;

    private float _recenterFrom;    // 解锁那一刻镜头自己的俯仰角
    private float _recenterT = 1f;  // 1 = 过渡已结束

    public bool IsLocked { get { return _lookTarget != null; } }

    private void Awake()
    {
        _player = player != null ? player.GetComponent<Player>() : null;
        if (_player == null)
            Debug.LogWarning("[CameraController] player 未赋值或上面没有 Player 组件，相机不会跟随。", this);
    }

    /// <summary>
    /// 把镜头交给某个目标（战斗时锁向敌人）。传 null 解除锁定。
    /// 目标被销毁时这里会自然变成 null（Unity 重载了 ==），不需要额外清理。
    /// </summary>
    /// <summary>
    /// 撞墙时把镜头往外顶一下（世界空间的位移，通常传 -hit.normal * 0.06）。
    ///
    /// 【为什么不做成"屏幕震动"】震动是战斗里"掉血"的语汇。这里要表达的只是
    /// "你撞到了东西"，幅度必须小到不会被误读成受伤，所以是位移不是抖屏。
    /// </summary>
    public void Nudge(Vector3 worldOffset)
    {
        _nudge += worldOffset;
    }

    public void SetLookTarget(Transform target)
    {
        bool wasLocked = _lookTarget != null;
        _lookTarget = target;

        if (wasLocked && target == null) BeginRecenter();
    }

    /// <summary>
    /// 锁定状态下镜头**最终会看向**的那个世界点（含 aimHeightOffset 的压低）。
    ///
    /// 【为什么需要单独一个查询接口】S28 的"取景体检"要在**生成敌人那一刻**判断
    /// "每只敌人的名牌会不会跑出画面"。这时候镜头还没转过来（它靠 Slerp 慢慢转），
    /// 拿当前 rotation 去算会得到一堆假失败。收敛后的姿态只取决于
    /// "相机位置（= 玩家眼位，锁定期间不变）+ 焦点"，所以这里只交出焦点。
    ///
    /// 返回 false = 当前没有锁定目标。
    /// </summary>
    public bool TryGetAimPoint(out Vector3 lookAt)
    {
        lookAt = Vector3.zero;
        if (_lookTarget == null) return false;

        lookAt = _lookTarget.position + Vector3.up * aimHeightOffset;
        return true;
    }

    /// <summary>
    /// 解锁后把俯仰角平滑还给玩家。
    ///
    /// 为什么不是"下一帧直接读 PlayerData"：战斗取景是下压的，而玩家自己的俯仰角
    /// 可能还是平的 —— 直接切过去就是一帧跳 15°，比歪着还难看。
    ///
    /// 为什么不用缓存的角度当插值起点：起点取**当前 transform**，
    /// 这样"解锁 → 立刻再进战斗 → 再解锁"不会从旧值跳一下，本脚本也不必持有角度状态。
    ///
    /// 过渡期间如果玩家动了鼠标，目标值（PlayerData.CameraPitch）会实时变，
    /// 镜头跟着收敛 —— 所以不会和玩家抢方向盘。
    /// </summary>
    private void BeginRecenter()
    {
        _recenterFrom = Mathf.DeltaAngle(0f, transform.eulerAngles.x);   // 取到 [-180,180] 的带符号俯仰
        _recenterT = recenterTime <= 0f ? 1f : 0f;
    }

    private void LateUpdate()
    {
        if (_player == null || player == null) return;

        // 撞墙的轻推：一次性偏移，0.12 秒回落到 0。
        // 只推相机不推玩家 —— 玩家被挡住是物理事实，这一下只是"手感确认"。
        transform.position = player.position + Vector3.up * eyeHeight + _nudge;
        if (_nudge.sqrMagnitude > 0.000001f)
        {
            _nudge = Vector3.MoveTowards(_nudge, Vector3.zero, Time.deltaTime * 0.9f);
        }

        if (_lookTarget != null)
        {
            AimAtLockedTarget();
            return;   // 锁定期间不读 PlayerData 的角度：那是玩家鼠标的遗留值
        }

        PlayerData data = _player.Data;
        transform.rotation = Quaternion.Euler(ResolvePitch(data), data.CameraYaw, 0f);
    }

    /// <summary>平时就是玩家自己的俯仰角；刚解锁的一小段里从战斗取景角平滑过渡过来。</summary>
    private float ResolvePitch(PlayerData data)
    {
        if (_recenterT >= 1f) return data.CameraPitch;

        _recenterT = Mathf.Min(1f, _recenterT + Time.deltaTime / Mathf.Max(recenterTime, 0.0001f));
        float s = _recenterT * _recenterT * (3f - 2f * _recenterT);   // smoothstep：两端速度 0，收尾不顿
        return Mathf.LerpAngle(_recenterFrom, data.CameraPitch, s);
    }

    /// <summary>
    /// 平滑转向锁定目标。用 transform.rotation 当插值起点，而不是缓存一个角度变量 ——
    /// 这样"解除锁定再重新锁定"不会从旧值跳一下，也不需要本脚本持有任何角度状态。
    /// </summary>
    private void AimAtLockedTarget()
    {
        Vector3 focus = _lookTarget.position + Vector3.up * aimHeightOffset;
        Vector3 dir = focus - transform.position;
        if (dir.sqrMagnitude < 0.0001f) return;

        Quaternion want = Quaternion.LookRotation(dir);
        float k = 1f - Mathf.Exp(-aimSharpness * Time.deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation, want, k);
    }
}
