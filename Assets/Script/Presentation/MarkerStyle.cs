// 表现层 · 立牌调参表（S37）
//
// 【为什么是"资产"而不是"场景里的字段"】本作整局是**运行时用代码搭出来的**：
// 场景里没有 GameFlowHost 这个对象（只有灯、相机、玩家、关卡），
// 所以挂在它身上的 [SerializeField] 在 Inspector 里根本看不到、也改不了。
//
// 想让数值可调，只有一条路：**从资产读**。`Resources/MarkerStyle.asset` 是一个真实存在的
// 资源文件，双击就能在 Inspector 里改，改完运行时立刻生效（不用改代码、不用重新编译）。
//
// 【和预制体的关系】调数值用这张表最快；预制体的价值在**换美术**（每种节点一套外观、
// 敌人立牌换成真实模型）。那是下一步，两者不冲突：表管数值，预制体管外观。

using UnityEngine;

[CreateAssetMenu(fileName = "MarkerStyle", menuName = "yx3d/立牌调参表")]
public class MarkerStyle : ScriptableObject
{
    [Header("敌人立牌")]
    [Tooltip("立牌高度（米）。名字牌、血条、阴影都按它等比换算。")]
    public float enemyHeight = 1.45f;

    [Tooltip("同一排敌人的间距（米）。")]
    public float enemySpacing = 1.70f;

    [Header("排面位置")]
    [Tooltip("排面从\"这一排节点的中点\"再往前推多远（米）。改这个就能整体调远近。")]
    public float rowForwardOffset = 2.2f;

    [Tooltip("走廊半宽（米）。排面宽度超过它就会被判为\"塞不下\"。")]
    public float corridorHalfWidth = 1.60f;

    [Header("节点立牌")]
    [Tooltip("节点立牌的高度（米）。")]
    public float nodeArtHeight = 1.05f;

    [Header("调试")]
    [Tooltip("非空时所有敌人节点都打这一场（填遭遇 id，例如 thorn_solo / bulwark_hold）。留空=正常随机。")]
    public string forceEncounterId = "";

    // ————————————————————————————————————————————————
    //  黑夜模式（S93，F1 开关）
    //
    //  【为什么这些数值又放在资产里】
    //  和上面几条同一个理由：GameFlowHost 是运行时 new 出来的，Inspector 里没有它。
    //  "多远开始看不见"这种东西一定要能边玩边调 —— 代码里定死就只能改一次编一次。
    //
    //  【为什么每个字段都写了初始化器】
    //  旧资产（Resources/MarkerStyle.asset）里没有这些键。Unity 反序列化时
    //  缺键的字段会保留**字段初始化器**的值；如果只写 `public float x;`，
    //  旧资产读出来就是 0 —— 表现为"黑夜模式一开，近处也全黑"，
    //  而且日志里一句提示都没有。初始化器 + 调用侧的 0 值兜底，两道都要。
    // ————————————————————————————————————————————————

    [Header("黑夜模式（F1 开关）")]
    [Tooltip("关掉就等于白天。")]
    public bool nightMode = true;

    [Tooltip("夜里的方向光强度比例。0.16 = 只剩 16%。")]
    public float nightLightFactor = 0.16f;

    [Tooltip("场景里的灯管 / 台灯在夜里保留的亮度比例。0.25 = 只剩四分之一。")]
    public float nightLampFactor = 0.25f;

    [Tooltip("这个距离以内节点完全清楚（米）。")]
    public float nightNearDistance = NightModeMath.DefaultNearDistance;

    [Tooltip("这个距离以外节点完全看不见（米）。必须大于 near，否则会退化成硬边。")]
    public float nightFarDistance = NightModeMath.DefaultFarDistance;

    [Tooltip("走到这个距离以内才揭晓「这一格是什么」（米）。远处一律显示中性石碑。")]
    public float nightRevealDistance = NightModeMath.DefaultRevealDistance;

    [Tooltip("黑夜下所有节点外观统一：走到跟前也不揭晓，只能走进去才知道。关掉=回到「走近揭晓」。")]
    public bool nightUnifiedLook = true;

    [Tooltip("节点被夜色压暗后保留的颜色比例（0.30 = 暗到三成，仍能看出轮廓）。")]
    public float nightTintFloor = NightModeMath.DefaultTintFloor;

    [Tooltip("暗角强度 0~1。越大，屏幕四周越黑。")]
    public float nightVignette = 0.55f;

    [Tooltip("曝光补偿（EV）。负数压暗，-1.2 大约暗一档。")]
    public float nightExposure = -2.6f;

    [Tooltip("开/关黑夜的过渡时长（秒）。")]
    public float nightTransitionSeconds = NightModeMath.DefaultTransitionSeconds;

    [Header("黑夜契约（每节点代价）")]
    [Tooltip("每踏进一个节点失去多少生命。0 = 不扣。改这里要同步遗物 relic_night_pact 的描述文字。")]
    public int nightNodeHpCost = NightModeMath.DefaultNodeHpCost;

    [Tooltip("走进篝火（休息处）回复多少生命。0 = 不回。")]
    public int nightRestHpGain = NightModeMath.DefaultRestHpGain;


    [Header("节奏（秒）")]
    [Tooltip("回合结束阶段的时长。0 表示不等待。")]
    public float turnEndSeconds = 0.35f;

    [Tooltip("敌人回合的最短时长。")]
    public float enemyTurnSeconds = 0.55f;

    // ————————————————————————————————————————————————
    //  读取入口
    // ————————————————————————————————————————————————

    private static MarkerStyle _cached;
    private static bool _loaded;

    /// <summary>
    /// 当前生效的调参表。**找不到资产就返回 null**（调用方沿用代码里的默认值）。
    ///
    /// 【为什么不在这里 new 一个默认实例】那样"缺资产"会表现成"一切正常"，
    /// 而用户会以为自己改的数值没生效。宁可返回 null，让调用方明确走默认分支。
    /// </summary>
    public static MarkerStyle Current
    {
        get
        {
            if (!_loaded)
            {
                _loaded = true;
                _cached = Resources.Load<MarkerStyle>("MarkerStyle");
            }
            return _cached;
        }
    }

    /// <summary>改了资产之后（比如编辑器里热改）重新读一次。</summary>
    public static void Invalidate()
    {
        _loaded = false;
        _cached = null;
    }
}
