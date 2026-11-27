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
    // UI 点击音：扫描式绑定
    //
    // 【为什么不在每个按钮创建处写一行】全项目 21 处 onClick.AddListener 散在 9 个 View 里，
    // 逐个加既容易漏，以后新增的按钮也会忘。这里每 0.35 秒扫一次场景里所有 Button，
    // 没绑过的补上 —— 新增按钮自动生效，不需要动任何 View。
    //
    // 【为什么不会重复】_bound 记录已绑过的实例；每轮顺手剔除已销毁的（Unity 的"假 null"）。
    //
    // 【为什么不会和出牌音打架】手牌是 CardView 自己实现的 IPointerClickHandler，不是 Button，
    // 所以扫描不会给它挂点击音 —— 出牌只响 sfx_card_play，不会多一声"嗒"。
    // ————————————————————————————————————————————————

    private const float ScanInterval = 0.35f;
    private float _scanTimer;
    private readonly List<Button> _bound = new List<Button>();

    private void Update()
    {
        _scanTimer -= Time.unscaledDeltaTime;
        if (_scanTimer > 0f) return;
        _scanTimer = ScanInterval;
        BindNewButtons();
    }

    private void BindNewButtons()
    {
        // 剔除已销毁的按钮（面板被重建/销毁时会发生）
        for (int i = _bound.Count - 1; i >= 0; i--)
        {
            if (_bound[i] == null) _bound.RemoveAt(i);
        }

        Button[] all = FindObjectsOfType<Button>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Button b = all[i];
            if (b == null) continue;
            if (_bound.Contains(b)) continue;   // 按钮数量是几十，线性查找比维护哈希表更省事

            b.onClick.AddListener(PlayClick);
            _bound.Add(b);
        }
    }

    // ————————————————————————————————————————————————
    // 自动安装：任何场景进入游戏后都保证有一个播放器
    // ————————————————————————————————————————————————

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (_instance != null) return;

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

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    /// <summary>
    /// 场景里一个 AudioListener 都没有时补一个。
    /// 有声源没有听者 = 完全静音，而且 Unity 不会报任何错 —— 这是一类很难查的"为什么没声音"。
    /// </summary>
    private static void EnsureListener()
    {
        if (FindObjectOfType<AudioListener>() != null) return;

        GameObject go = new GameObject("[AudioListener]");
        DontDestroyOnLoad(go);
        go.AddComponent<AudioListener>();
        Debug.Log("[音效] 场景里没有 AudioListener，已自动补一个（否则全部静音且不报错）");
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
