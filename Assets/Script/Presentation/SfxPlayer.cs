// 表现层 · 音效播放器（S114）
//
// 【为什么是 AudioSource 池，而不是一个 source 不停 PlayOneShot】
// PlayOneShot 会叠在同一个 source 上，音量是累加的：一次结算连打三个敌人，
// 三声"命中"叠在一起会直接破音。池化之后每一声各占一个 source，
// 不会因为同帧多声而爆掉；池满时抢最早开始的那个，保证"新声音永远听得见"。
//
// 【为什么要"同音冷却"】
// 一次 AoE 打五只敌人 = 五条 DamageDealtEvent，逻辑上没错，但听感上就是"嗡"一坨。
// 45ms 内同一个音只放一次，既保住"打到了"的信息，又不糊。
// 注意：不同音效之间不互相压制 —— 出牌(唰) + 命中(砰) 本来就是两个层次。
//
// 【为什么挂 DontDestroyOnLoad】
// StartScene → SampleScene 是切场景。音频对象跟着场景一起销毁的话，
// 开始界面点"开始"的那一声点击会被切场景吃掉最后一截。
//
// 【为什么用 unscaledTime】
// 战斗里有 0.1s 的事件节拍、暂停时 timeScale=0，
// 冷却计时若跟着 timeScale 走，暂停恢复后会有一瞬间"所有音效都不响"。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class SfxPlayer : MonoBehaviour
{
    private const int PoolSize = 10;
    // v2：45ms → 70ms。45ms 在"一次 AoE 打三只"时还是会连成一片，
    // 70ms 刚好让人听出"这是一个动作"，而不是"卡了一下"。
    private const float SameSoundCooldown = 0.07f;
    private const string VolumeKey = "yx3d.sfx.volume";
    private const float DefaultVolume = 0.80f;

    private static SfxPlayer _instance;
    private static float _volume = -1f;

    /// <summary>我们自己补的那个听者（场景自带的不算）。切场景时靠它判断该不该让位。</summary>
    private static AudioListener _fallback;

    public static SfxPlayer Instance { get { return _instance; } }

    /// <summary>总音量 0~1，存 PlayerPrefs。</summary>
    public static float Volume
    {
        get
        {
            if (_volume < 0f) _volume = PlayerPrefs.GetFloat(VolumeKey, DefaultVolume);
            return _volume;
        }
        set
        {
            _volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(VolumeKey, _volume);
        }
    }

    private readonly List<AudioSource> _sources = new List<AudioSource>();
    private readonly List<float> _startedAt = new List<float>();
    private readonly Dictionary<SfxId, float> _lastPlay = new Dictionary<SfxId, float>();

    // ————————————————————————————————————————————————
    // 【S129 已删除：扫描式 UI 点击音绑定】
    //
    // 这里原本有一个每 0.35 秒扫描场景里所有 Button、给它们 `AddListener(PlayClick)` 的机制。
    // 它和后来新增的 `UiClickSfx` 是**同一件事的两套实现**，而我没有先查重就写了第二套。
    // 两套并存的实际后果是：一次点击响两声 ——
    //     按下（GetMouseButtonDown）→ UiClickSfx 播一次
    //     抬起（onClick）        → PlayClick 再播一次
    // 实测间隔 60–130ms，音轨上就是"嗒……嗒"。
    //
    // 保留的是 UiClickSfx：按下即响（反馈更即时），且带 200ms 时间锁。
    // `PlayClick()` 方法本身留着 —— 它是"手动播一次点击音"的入口，只是不再自动挂到按钮上。
    //
    // 【教训】加"全局 UI 音效"之前，先确认播放器里没有已经做过这件事。
    // 当时 grep `PlayClick()` 是找不到 `AddListener(PlayClick)` 的 —— 方法组写法绕过了搜索。
    // ————————————————————————————————————————————————


    // ————————————————————————————————————————————————
    // 自动安装：任何场景进入游戏后都保证有一个播放器
    // ————————————————————————————————————————————————

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (_instance != null) return;

#if UNITY_EDITOR
        // 【S128 必须开这个】Unity 编辑器默认 runInBackground = false：
        // 只要焦点离开编辑器窗口，整个游戏循环连同音频一起暂停。
        // 表现极具误导性 —— clip 在、volume 在、isPlaying 是 true，但 time 永远停在 0，
        // 于是"我在播啊，怎么没声音"。
        // 调试音频、或者边看代码边试听时必须开。打包后的版本不受这行影响。
        Application.runInBackground = true;
#endif

        GameObject go = new GameObject("[SfxPlayer]");
        DontDestroyOnLoad(go);
        go.AddComponent<SfxPlayer>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        EnsureListener();
        BuildPool();
    }

    private void OnEnable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded; }
    private void OnDisable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded; }

    /// <summary>新场景加载完再收敛一次听者数量 —— 补的那个是 DDOL，会跟着跨场景。</summary>
    private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene,
                                      UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        EnsureListener();
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    /// <summary>
    /// 保证场景里**恰好一个** AudioListener。
    ///
    /// 【S127 修的真 bug】原实现只在"一个都没有"时补一个，且补出来的那个是
    /// DontDestroyOnLoad —— 于是它跨场景存活。进 SampleScene 后场景自带的相机
    /// 又有一个，场上就变成两个，Unity 只丢一句警告：
    ///     "There are 2 audio listeners in the scene."
    /// 两个听者的行为是未定义的，实测表现就是声音变小甚至完全没有 ——
    /// 这解释了"之前有声音、后来又没了"。
    ///
    /// 现在的规则：
    ///   · 场景有听者 → 销毁我们补的那个；再多就把多余的禁用（永远留第一个）
    ///   · 场景没有 → 补一个并记住它
    /// 场景加载后会再跑一次（见 OnSceneLoaded），所以跨场景也能收敛回一个。
    /// </summary>
    private static AudioListener EnsureListener()
    {
        // 【S128 重写】上一版按"数量"判断，结果把真正生效的那个禁掉、留了个挂在
        // 未激活物体上的（它 enabled=true 但 activeInHierarchy=false，等于没用）。
        // 现在按"**是否真正生效**"判断：activeInHierarchy && enabled，两个条件缺一不可。
        AudioListener[] all = FindObjectsOfType<AudioListener>(true);

        // ① 找已经生效的（不是我们自己补的）
        AudioListener best = null;
        for (int i = 0; i < all.Length; i++)
        {
            AudioListener l = all[i];
            if (l == null || l == _fallback) continue;
            if (!l.gameObject.activeInHierarchy || !l.enabled) continue;
            best = l;
            break;
        }

        if (best != null)
        {
            // 生效的有且只留一个：其余 active 物体上的全部禁用
            for (int i = 0; i < all.Length; i++)
            {
                AudioListener l = all[i];
                if (l == null || l == best || l == _fallback) continue;
                if (l.gameObject.activeInHierarchy && l.enabled)
                {
                    l.enabled = false;
                    Debug.LogWarning("[音效] 禁用多余的 AudioListener：" + l.gameObject.name);
                }
            }

            // 自己补的那个让位
            if (_fallback != null)
            {
                Destroy(_fallback.gameObject);
                _fallback = null;
            }
            return best;
        }

        // ② 没有生效的，但场景里存在"物体激活、组件被禁用"的 → 直接启用它。
        // 【为什么要这一步】listener 被禁用时 AudioSource.Play() 不会真正开始播放，
        // 之后即使恢复 listener，已经"卡住"的音源也不会自己重播 —— 这就是 S128 那次
        // "有 clip、有音量、isPlaying 却是 false" 的原因。
        for (int i = 0; i < all.Length; i++)
        {
            AudioListener l = all[i];
            if (l == null || l == _fallback) continue;
            if (l.gameObject.activeInHierarchy && !l.enabled)
            {
                l.enabled = true;
                Debug.Log("[音效] 场景里的 AudioListener 被禁用，已重新启用：" + l.gameObject.name);
                return l;
            }
        }

        // ③ 一个能用的都没有 → 补一个
        if (_fallback != null) return _fallback;

        GameObject go = new GameObject("[AudioListener]");
        DontDestroyOnLoad(go);
        _fallback = go.AddComponent<AudioListener>();
        Debug.Log("[音效] 场景里没有 AudioListener，已自动补一个（否则全部静音且不报错）");
        return _fallback;
    }

    private void BuildPool()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;       // 2D：音量不随相机距离衰减
            src.bypassReverbZones = true;
            src.volume = 0f;
            _sources.Add(src);
            _startedAt.Add(-1f);
        }
    }

    // ————————————————————————————————————————————————
    // 对外接口（静态，调用方不需要拿引用）
    // ————————————————————————————————————————————————

    public static void Play(SfxId id)
    {
        Play(id, 1f);
    }

    /// <summary>volumeScale 是相对总音量的权重：同一时刻次要音（抽牌）可以给 0.6，主音（命中）给 1。</summary>
    public static void Play(SfxId id, float volumeScale)
    {
        if (_instance == null || id == SfxId.None) return;
        _instance.PlayInternal(id, volumeScale, 0.05f);
    }

    /// <summary>播放并指定音高抖动幅度（0 = 完全不走音）。给需要"重复很多次但不机械"的音用。</summary>
    public static void PlayPitched(SfxId id, float volumeScale, float pitchJitter)
    {
        if (_instance == null || id == SfxId.None) return;
        _instance.PlayInternal(id, volumeScale, pitchJitter);
    }

    /// <summary>UI 点击。没装播放器时静默跳过，不影响任何逻辑。</summary>
    public static void PlayClick()
    {
        // 0.55 → 0.42：它是全套里出现最频繁的一个（每次点按钮都响），
        // 音量必须明显低于"发生了事情"的那些音，否则界面会一直在"嗒嗒嗒"。
        Play(SfxId.Click, 0.42f);
    }

    /// <summary>
    /// 直接播一个 clip。给"同一类声音有多个变体"的场景用（例如脚步声有 5 个）。
    ///
    /// 【为什么不走 Play(SfxId)】SfxId 是"一个逻辑音效对应一条资源"，
    /// 而脚步需要 5 条随机取一条；也正因为变体本身就是随机的，
    /// 这里**不做同音冷却** —— 节奏由调用方（步频）决定。
    /// </summary>
    public static void PlayClip(AudioClip clip, float volumeScale, float pitch)
    {
        if (_instance == null || clip == null) return;
        _instance.PlayClipInternal(clip, volumeScale, pitch);
    }

    // ————————————————————————————————————————————————
    // 内部
    // ————————————————————————————————————————————————

    private void PlayInternal(SfxId id, float volumeScale, float pitchJitter)
    {
        if (!enabled) return;
        if (Volume <= 0.001f) return;

        AudioClip clip = SfxCatalog.Load(id);
        if (clip == null) return;

        float now = Time.unscaledTime;

        // 同音冷却：连打时不糊
        float last;
        if (_lastPlay.TryGetValue(id, out last) && now - last < SameSoundCooldown) return;
        _lastPlay[id] = now;

        int index = IndexOfFreeSource();
        AudioSource src = _sources[index];

        // 抢占时必须先停：正在播放时改 pitch 会让那一声的音调当场突变（很脏）。
        if (src.isPlaying) src.Stop();

        src.clip = clip;
        src.volume = Mathf.Clamp01(Volume * Mathf.Clamp01(volumeScale));
        src.pitch = pitchJitter > 0f
            ? 1f + Random.Range(-pitchJitter, pitchJitter)
            : 1f;
        src.Play();

        _startedAt[index] = now;
    }

    /// <summary>不查冷却、不随机音高（音高由调用方给定）的直放。</summary>
    private void PlayClipInternal(AudioClip clip, float volumeScale, float pitch)
    {
        if (!enabled || clip == null) return;
        if (Volume <= 0.001f) return;

        int index = IndexOfFreeSource();
        AudioSource src = _sources[index];

        if (src.isPlaying) src.Stop();

        src.clip = clip;
        src.volume = Mathf.Clamp01(Volume * Mathf.Clamp01(volumeScale));
        src.pitch = pitch > 0f ? pitch : 1f;
        src.Play();

        _startedAt[index] = Time.unscaledTime;
    }

    /// <summary>优先空闲 source；全忙则抢最早开始的那个（它剩下的尾巴最短）。</summary>
    private int IndexOfFreeSource()
    {
        int oldest = 0;
        float oldestAt = float.MaxValue;

        for (int i = 0; i < _sources.Count; i++)
        {
            if (!_sources[i].isPlaying) return i;

            float at = _startedAt[i];
            if (at < oldestAt)
            {
                oldestAt = at;
                oldest = i;
            }
        }

        return oldest;
    }

    /// <summary>切场景后清掉同一音效的冷却记录，避免新场景第一声被上一场压掉。</summary>
    public static void ResetCooldown()
    {
        if (_instance == null) return;
        _instance._lastPlay.Clear();
    }
}
