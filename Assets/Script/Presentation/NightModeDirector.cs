// L4 表现层 · 黑夜模式的总闸（灯光 + 后处理）
//
// 【它负责什么，不负责什么】
// 只管"整幅画面有多黑"这一件事：
//   · 方向光的强度与色温
//   · 一档后处理（曝光 / 对比 / 饱和度 / 暗角）
// 立牌自己的压暗与距离淡出在 NodeView（那里才知道自己离玩家多远）——
// 两类东西的驱动源不同，硬塞进一个类会长出 `if (isBillboard)`。
//
// 【为什么节点立牌必须单独压暗】
// 节点和敌人用的是自绘 shader（yx3d/EnemyBillboard），**unlit**：不吃灯光。
// 所以"关灯"对它们完全无效 —— 这一点很容易忽略：把光调到 0.1，
// 墙黑了、地板黑了，一走廊的节点图标却还亮得像贴在黑纸上的贴纸，夜就假了。
//
// 【为什么后处理要自己 new 一份 VolumeProfile】
// 场景里已经有一个 Global Volume（SampleSceneProfile.asset），那是**资产**。
// 运行时往它的 profile 里加/改组件，会写进磁盘（编辑器里）或至少污染同一次运行里
// 其他用到它的相机 —— 更糟的是改完不恢复，下次进 Play 就是黑的，还查不出是谁改的。
// 所以这里 CreateInstance 一份**运行时私有**的 profile，挂在自己的 Volume 上，
// priority 压过场景那份，Destroy 时一起销毁。
//
// 【为什么过渡要"秒"而不是"系数"】
// F1 硬切会让人以为闪了一下。过渡时长写在调参表里，
// 用 NightModeMath.Approach 按秒推进 —— 改数值就是改秒数，不用猜。
// （战斗不再参与开关：S93 第二版起，战斗内外都是黑夜，见 GameFlowHost.OnEnterCombat。）

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class NightModeDirector : MonoBehaviour
{
    /// <summary>黑夜进度：0 = 白天，1 = 全黑。立牌压暗用它。</summary>
    public float Darkness { get { return _current; } }

    /// <summary>目标是不是"夜里"（F1 与战斗状态都改它）。</summary>
    public bool IsNight { get { return _target > 0.5f; } }

    private Light _sun;
    private float _sunIntensity = 2f;
    private Color _sunColor = Color.white;
    private float _ambientIntensity = 1f;

    /// <summary>
    /// ambientMode = Flat 时的环境光颜色。**这是这条走廊真正的主光源** ——
    /// 只改 ambientIntensity 时画面几乎不动（URP 用的是烘进 SH 的那份），
    /// 直接把颜色乘下去才真的变黑。
    /// </summary>
    private Color _ambientColor = Color.white;

    /// <summary>场景里除方向光以外的灯（灯管、台灯…）。夜里一起压。</summary>
    private Light[] _lamps;

    /// <summary>带火堆光的节点（只有休息处）。缓存，在切换黑夜时重建。</summary>
    private NodeView[] _glowNodes;
    private float[] _lampIntensity;
    private float _lampFactor = 0.25f;

    private Volume _volume;
    private Vignette _vignette;
    private ColorAdjustments _adjust;

    private float _current;
    private float _target;
    private float _seconds = NightModeMath.DefaultTransitionSeconds;

    private float _lightFactor = 0.16f;
    private float _vignetteIntensity = 0.55f;
    private float _exposure = -2.6f;

    /// <summary>
    /// 建一个挂在 <paramref name="parent"/> 下的导演。参数从 MarkerStyle 读，
    /// 读不到就吃 NightModeMath 的默认值（资产缺失不该让黑夜模式整个失效）。
    /// </summary>
    public static NightModeDirector Create(Transform parent)
    {
        GameObject go = new GameObject("[NightMode]");
        if (parent != null) go.transform.SetParent(parent, false);

        NightModeDirector director = go.AddComponent<NightModeDirector>();
        director.Configure(MarkerStyle.Current);
        return director;
    }

    /// <summary>从调参表取数值。0 / 负数一律视为"没配"，回退默认 —— 理由见 MarkerStyle 那段注释。</summary>
    public void Configure(MarkerStyle style)
    {
        if (style == null) return;

        if (style.nightLightFactor > 0f) _lightFactor = style.nightLightFactor;
        if (style.nightVignette > 0f) _vignetteIntensity = style.nightVignette;
        if (style.nightExposure < 0f) _exposure = style.nightExposure;   // 0 也算"没配"：这里只接受负值
        if (style.nightTransitionSeconds > 0f) _seconds = style.nightTransitionSeconds;
        if (style.nightLampFactor > 0f) _lampFactor = style.nightLampFactor;
    }

    private void Awake()
    {
        CaptureSun();
        BuildVolume();
        Apply();
    }

    /// <summary>
    /// 抓场景的方向光并存下原值。找不到就只靠后处理压暗 —— 会比有灯弱，
    /// 但**不能因此报错停下**：开始界面那个场景就没有方向光。
    /// </summary>
    private void CaptureSun()
    {
        _sun = RenderSettings.sun;
        if (_sun == null)
        {
            Light[] lights = FindObjectsOfType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                {
                    _sun = lights[i];
                    break;
                }
            }
        }

        if (_sun != null)
        {
            _sunIntensity = _sun.intensity;
            _sunColor = _sun.color;
        }

        _ambientIntensity = RenderSettings.ambientIntensity;
        _ambientColor = RenderSettings.ambientLight;

        // ——— 场景里的其它灯（S93 第四版）———
        // 【为什么必须一起压】走廊顶上有一排灯管，是**独立的 Light 组件**，
        // 不是方向光。第一版只压了方向光 + 环境光，结果走到灯管底下那条走廊
        // 依然亮得像白天 —— 出图一眼就看出来了（夜只对没灯的那一段成立）。
        //
        // 【★ 第四版的 bug：不能把"其它方向光"一起排除】
        // 这里原本写的是"跳过所有 Directional"，于是场景里那盏叫「[Level] 补光」的
        // 第二盏方向光（intensity 0.55）从来没被压过 —— 画面怎么调都是"傍晚"，
        // 因为总有一盏 0.55 的白光在照着整条走廊。现在只排除**我认定的那盏太阳**。
        // 火堆自己那盏光也必须排除，否则"黑暗里的一堆火"会被自己压灭。
        Light[] all = FindObjectsOfType<Light>();
        int count = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            if (all[i] == _sun) continue;
            if (all[i].gameObject.name == NodeView.GlowObjectName) continue;
            count++;
        }

        _lamps = new Light[count];
        _lampIntensity = new float[count];

        int at = 0;
        for (int i = 0; i < all.Length; i++)
        {
            Light l = all[i];
            if (l == null || l == _sun) continue;
            if (l.gameObject.name == NodeView.GlowObjectName) continue;

            _lamps[at] = l;
            _lampIntensity[at] = l.intensity;
            at++;
        }

        // 一行日志：夜里"调不动"的时候，先看这里 —— 抓到 0 盏就说明过滤条件把它排掉了
        // （第四版就是这样：多出来的那盏方向光被"跳过所有 Directional"整个漏掉）。
        Debug.Log("[黑夜] 抓到灯光：太阳 " + (_sun != null ? _sun.name + "(" + _sunIntensity + ")" : "无")
                  + "，其它 " + _lamps.Length + " 盏"
                  + (_lamps.Length > 0 ? "（" + _lamps[0].name + "…）" : ""));
    }

    private void BuildVolume()
    {
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();

        _vignette = profile.Add<Vignette>(true);
        if (_vignette != null)
        {
            _vignette.intensity.Override(_vignetteIntensity);
            _vignette.smoothness.Override(0.45f);
            _vignette.color.Override(Color.black);
        }

        _adjust = profile.Add<ColorAdjustments>(true);
        if (_adjust != null)
        {
            _adjust.postExposure.Override(_exposure);
            _adjust.contrast.Override(12f);
            _adjust.saturation.Override(-22f);
            // 冷色调：夜里的月光偏蓝，这一步比单纯压暗更能读成"晚上"而不是"屏幕坏了"
            _adjust.colorFilter.Override(new Color(0.86f, 0.91f, 1.0f));
        }

        _volume = gameObject.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 100f;      // 压过场景里那份 Global Volume
        _volume.weight = 0f;          // 权重由 _current 驱动
        _volume.profile = profile;
    }

    /// <summary>关/开黑夜。F1 与开局装配调它；战斗不调（战斗中保持当前状态）。</summary>
    public void SetNight(bool on)
    {
        _glowNodes = null;   // 节点可能刚建出来，重新扫
        _target = on ? 1f : 0f;
    }

    /// <summary>跳过过渡直接到位（读档、开局）。</summary>
    public void SnapTo(bool on)
    {
        _glowNodes = null;
        _target = on ? 1f : 0f;
        _current = _target;
        Apply();
    }

    private void Update()
    {
        if (Mathf.Approximately(_current, _target)) return;

        _current = NightModeMath.Approach(_current, _target, Time.deltaTime, _seconds);
        Apply();
    }

    /// <summary>把当前进度写到灯光与后处理上。只在进度变化时调，不用每帧算。</summary>
    private void Apply()
    {
        float t = NightModeMath.Clamp01(_current);

        if (_sun != null)
        {
            _sun.intensity = _sunIntensity * Mathf.Lerp(1f, _lightFactor, t);
            // 白 → 冷蓝。只改强度会让夜色发灰，像"灯坏了"。
            _sun.color = Color.Lerp(_sunColor, new Color(0.55f, 0.66f, 0.95f), t * 0.85f);
        }

        // 环境光也一起压：URP 里它决定"没被灯直接照到的地方有多亮"，
        // 只压方向光的话，背光的墙仍然是白天亮度，夜就散架了。
        RenderSettings.ambientIntensity = Mathf.Lerp(_ambientIntensity, _ambientIntensity * 0.15f, t);
        // ★ 真正起作用的是这一行：Flat 模式下环境光就是 ambientLight × ambientIntensity，
        // 而 URP 读的是烘进 SH probe 的版本。两者一起压 + 下面重建 probe，才看得到变化。
        RenderSettings.ambientLight = Color.Lerp(_ambientColor, _ambientColor * 0.12f, t);

        // ——— 火堆：白天熄灭、夜里点满 ———
        //
        // 【为什么它需要单独处理，而不是像灯管一样"压暗"】
        // 火堆光在_lamps 扫描时就被按名字排除了 —— 那是为了"夜里别把它自己压灭"。
        // 但排除之后就没有任何代码管它的强度了，于是一直保持 6.5，白天也照出一圈暖光。
        // "夜里不压" 和 "白天该亮" 是两件事。
        if (_glowNodes == null)
        {
            NodeView[] all = FindObjectsOfType<NodeView>();
            int n = 0;
            for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].HasGlow) n++;
            _glowNodes = new NodeView[n];
            int at = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || !all[i].HasGlow) continue;
                _glowNodes[at++] = all[i];
            }
        }
        for (int i = 0; i < _glowNodes.Length; i++)
        {
            if (_glowNodes[i] != null) _glowNodes[i].ApplyGlowNight(t);
        }

        // 灯管：走廊里最亮的光源往往是它们，不压就等于什么都没做。
        if (_lamps != null)
        {
            for (int i = 0; i < _lamps.Length; i++)
            {
                if (_lamps[i] == null) continue;
                _lamps[i].intensity = _lampIntensity[i] * Mathf.Lerp(1f, _lampFactor, t);
            }
        }

        // 【必须重建环境探针】ambientMode = Flat 时，URP 用的是烘进 SH probe 的那份
        // 环境光；只改 RenderSettings.ambientIntensity 不会让 probe 重算 ——
        // 表现是"参数改了、灯也压了，画面一点没变"。这一步是第四版之前
        // 怎么调都停在"傍晚"的真正原因（灯只占一小部分，环境光才是主光源）。
        DynamicGI.UpdateEnvironment();

        if (_volume != null) _volume.weight = t;

    }

    private void OnDestroy()
    {
        // 恢复现场：场景里的灯光与 ambient 是**共享状态**，不还原会让下一次 Play 直接是黑的。
        if (_sun != null)
        {
            _sun.intensity = _sunIntensity;
            _sun.color = _sunColor;
        }
        RenderSettings.ambientIntensity = _ambientIntensity;
        RenderSettings.ambientLight = _ambientColor;

        if (_lamps != null)
        {
            for (int i = 0; i < _lamps.Length; i++)
            {
                if (_lamps[i] != null) _lamps[i].intensity = _lampIntensity[i];
            }
        }

        if (_volume != null && _volume.profile != null)
        {
            Destroy(_volume.profile);
            _volume.profile = null;
        }
    }
}
