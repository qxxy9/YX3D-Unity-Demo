// 表现层 · 脚步声（S120）
//
// 【为什么按"走过的距离"触发，而不是用定时器】
// 定时器做出来的脚步是"按秒"的：停下来还在响，慢走时步频不变，跑起来又显得太稀。
// 按累计距离触发，步频自然跟着速度走 —— 走得快步子就密，停住就是真的不响。
// 这也是真实世界的样子：脚步是"每走一步一下"，不是"每 0.3 秒一下"。
//
// 【为什么需要 5 个变体 + 音高抖动】
// 同一个脚步连续放十几次，耳朵三秒就能听出"这是循环"。变体解决"同质"，
// 音高抖动解决"同一个变体反复用" —— 两层加起来才撑得住一条长走廊。
//
// 【为什么挂载由外部决定】
// Player 是角色层，不该认识"表现层要给它挂音效"。由 GameFlowHost 在拿到玩家之后
// 调用 Attach()，依赖方向仍然是表现层 → 角色层，没有反过来。

using System.Collections.Generic;
using UnityEngine;

public sealed class FootstepPlayer : MonoBehaviour
{
    // 【踩过的坑】这里原本写的是 "footstep_concrete_" —— 漏了 "Audio/" 目录前缀。
    // Resources.Load 是按 Resources 下的相对路径找的，少一层目录就静默返回 null，
    // 表现是"自检全绿但一点声音没有"。而自检之所以绿，是因为它把路径又写了一遍
    // （写了带 Audio/ 的正确版本）—— 两份路径一漂移，自检就失去意义了。
    // 现在自检改用 ResourcePathOf()，和运行时走同一个函数，不会再对不上。
    private const string ClipPrefix = "Audio/footstep_concrete_";
    private const int VariantCount = 5;

    /// <summary>第 index 个变体的 Resources 路径。自检与运行时共用这一个函数。</summary>
    public static string ResourcePathOf(int index)
    {
        return ClipPrefix + index.ToString("000");
    }

    /// <summary>
    /// 一步跨多远（米）。玩家移动速度是 5 m/s，1.7m 一步约 2.9 步/秒。
    /// 【v2 调过】原先 1.15m 对应 4.3 步/秒，比真人跑步（约 3 步/秒）还密，听着像小跑。
    /// </summary>
    [SerializeField] private float strideLength = 1.7f;

    /// <summary>低于这个速度不算在走（避免贴墙微调时一直响）。</summary>
    [SerializeField] private float minSpeed = 0.7f;

    /// <summary>
    /// 基准音量。
    /// 【为什么从 0.34 提到 0.80】实测 0.34 时有效输出只有 -37 dBFS，
    /// 比命中音的 -22 dBFS 低 15 dB —— 那不是"轻"，是"听不见"。
    /// 0.80 对应约 -30 dBFS，比打击轻 8 dB：能听见，但不会盖过战斗音。
    /// </summary>
    [SerializeField] private float baseVolume = 0.80f;

    private CharacterController _controller;
    private AudioClip[] _clips;
    private float _accum;

    /// <summary>步长抖动系数，每步摇一次（不是每帧）。</summary>
    private float _strideJitter = 1f;

    private bool _wasGrounded = true;

    /// <summary>0 / 1 交替：模拟左右脚。</summary>
    private int _footSide;

    /// <summary>上一帧是否在走。用来做"起步第一声提前"。</summary>
    private bool _moving;

    // ——— 诊断（S122）———
    // 【为什么留着】"自检通过但 Play 里没声音"说明静态检查能覆盖的都排除了，
    // 问题只可能在运行时：读到的速度是 0、isGrounded 是 false、或者 LateUpdate 根本没跑。
    // 这三者在代码里长得一样（都是"没触发"），只能靠运行时数据区分。
    // 每条日志都只在必要时打，不会刷屏：移动中每 2 秒一条、最多 6 条。
    private float _diagNextAt;
    private int _diagCount;
    private int _stepCount;

    /// <summary>挂到玩家身上（幂等）。返回 null 表示玩家为空。</summary>
    public static FootstepPlayer Attach(Player player)
    {
        if (player == null) return null;

        FootstepPlayer existing = player.GetComponent<FootstepPlayer>();
        if (existing != null) return existing;

        return player.gameObject.AddComponent<FootstepPlayer>();
    }

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        LoadClips();

        Debug.Log(string.Format(
            "[脚步] 就绪：变体 {0} 个，baseVolume {1:F2}，总音量 {2:F2}，"
            + "stride {3:F2}m，CharacterController {4}",
            _clips != null ? _clips.Length : 0,
            baseVolume,
            SfxPlayer.Volume,
            strideLength,
            _controller != null ? "有" : "【无】"));
    }

    private void LoadClips()
    {
        List<AudioClip> found = new List<AudioClip>();
        for (int i = 0; i < VariantCount; i++)
        {
            AudioClip clip = Resources.Load<AudioClip>(ResourcePathOf(i));
            if (clip != null) found.Add(clip);
        }

        _clips = found.ToArray();

        if (_clips.Length == 0)
        {
            Debug.LogWarning("[脚步] 找不到 Resources/Audio/" + ClipPrefix + "00x，脚步不会响。"
                             + "跑 Tools/audio-gen/import_sfx.py 生成。");
        }
    }

    private void LateUpdate()
    {
        if (_controller == null || _clips == null || _clips.Length == 0) return;

        // 【为什么在 LateUpdate】Player.Update 里 Motor.Apply() 才真正提交位移，
        // 在 Update 里读 velocity 拿到的可能是上一帧的值，步频会微微滞后。
        Vector3 velocity = _controller.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;

        bool grounded = _controller.isGrounded;

        // 诊断：移动中每 2 秒打一条，最多 6 条。
        // 如果这里有日志但步数没增加 ⇒ accum/stride 的算术问题；
        // 如果这里一条都没有 ⇒ 读到的速度是 0 或 LateUpdate 没跑。
        if (_diagCount < 6 && speed > 0.1f && Time.unscaledTime >= _diagNextAt)
        {
            _diagNextAt = Time.unscaledTime + 2f;
            _diagCount++;
            Debug.Log(string.Format(
                "[脚步诊断] speed={0:F2} grounded={1} accum={2:F2} stride={3:F2} 已响{4}步",
                speed, grounded, _accum, strideLength, _stepCount));
        }

        // 落地：从空中回到地面，比走路重一记。
        if (!_wasGrounded && grounded)
        {
            Step(1.2f);
            _accum = 0f;
        }
        _wasGrounded = grounded;

        if (!grounded || speed < minSpeed)
        {
            // 【为什么不清零】清零会让"走两步停一下再走"每次都要重新攒满一整步，
            // 起步明显延迟。留住 60% 让下一次起步几乎立刻有反馈，又不会站着一直响。
            _accum = Mathf.Min(_accum, strideLength * 0.6f);
            _moving = false;
            return;
        }

        // 走得快步长略长（真人就是这样），否则高速时步频会密到像雨点。
        float t = Mathf.InverseLerp(1f, 5f, speed);
        float stride = strideLength * Mathf.Lerp(0.85f, 1.12f, t);

        // 【起步第一声提前】玩家移动是"瞬间 5 m/s"（PlayerMoveState 直接赋速度，
        // 没有加速度）。如果严格按步长累积，起步后要 0.34 秒才响第一声，
        // 听感就是"脚已经迈出去了，声音才来"。这里把起步时的累积预置到 45%，
        // 大约 0.19 秒就落地 —— 和真人迈第一步的时差不多。
        if (!_moving)
        {
            _accum = Mathf.Max(_accum, stride * 0.45f);
            _moving = true;
        }

        // 【步长抖动】真人的步长不是常数（差 ±5% 左右）。固定步长 + 固定速度
        // 会变成节拍器 —— 每一项都恒定时，耳朵听到的就是"打点"。
        // 抖动系数**每步只摇一次**（_strideJitter），不能每帧摇：
        // 每帧都变的话，阈值会一直在动，触发点反而变得不可预测。
        _accum += speed * Time.deltaTime;
        float thisStride = stride * _strideJitter;

        if (_accum < thisStride) return;

        _accum -= thisStride;
        _strideJitter = Random.Range(0.93f, 1.07f);
        Step(Mathf.Lerp(0.75f, 1f, t));
    }

    /// <summary>
    /// 走一步。intensity 0.75~1.2：速度与落地都通过它影响音量。
    ///
    /// 【为什么是左右交替，不是纯随机】5 个变体随机取，必然会出现"同一个变体
    /// 连着响两次"，听感是走路一瘸一拐。真人左右脚交替，音色一定有规律地变。
    /// 这里把索引分成偶/奇两组，每步换组，组内随机 —— 既有规律，又不会重复。
    /// </summary>
    private void Step(float intensity)
    {
        int side = _footSide;
        _footSide = 1 - _footSide;

        int index = PickVariant(side);

        // 左右脚音高略差（约 3%）：真人两只脚落地本来就不完全一样，
        // 这一点差异是"两个脚"和"一个脚在反复踩"的区别。
        float sideBias = side == 0 ? 0.985f : 1.015f;
        float pitch = sideBias * (1f + Random.Range(-0.05f, 0.05f));

        SfxPlayer.PlayClip(_clips[index], baseVolume * intensity, pitch);

        _stepCount++;
        if (_stepCount <= 5)
        {
            Debug.Log(string.Format("[脚步] 第 {0} 步：{1}，{2}脚，音量 {3:F2}，音高 {4:F3}",
                _stepCount, _clips[index].name, side == 0 ? "左" : "右", baseVolume * intensity, pitch));
        }
    }

    private int PickVariant(int side)
    {
        int n = _clips.Length;
        if (n <= 1) return 0;

        // side 0 → 索引 0,2,4…；side 1 → 索引 1,3,5…
        int count = (n - side + 1) / 2;
        if (count <= 0) return 0;

        return side + Random.Range(0, count) * 2;
    }
}
