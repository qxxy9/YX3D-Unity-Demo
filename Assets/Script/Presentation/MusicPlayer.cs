// 表现层 · 背景音乐（S124：双轨）
//
// 【三条规则，来自用户的实际需求】
//   1. 主菜单（StartScene）不放 BGM —— 那里需要的是"安静地做选择"。
//   2. 黑夜模式用 bgm_night（地牢氛围，3:26）。
//   3. 普通模式用 bgm_day（森林主题，1:29）。
//
// 【为什么由 GameFlowHost 决定放哪条，而不是播放器自己判断】
// 黑夜模式是否生效要综合三处：存档 RunSnapshot.NightMode、开发者开关 MarkerStyle.nightMode、
// 玩家设置 NightModeSetting。这套解析只存在于 GameFlowHost.ResolveNightMode()，
// 播放器再去推一遍必然出现"画面是黑夜、音乐是白天"的错位。
//
// 【为什么切歌要先淡出再换 clip】
// 单 source 直接换 clip 会有"啪"的一声（波形不连续）。
// 淡出到 0 → 换 → 淡入，中间约 0.6 秒静音，听感是"换曲"的自然停顿。
//
// 【战斗时只是压低，不是停】
// 音乐突然消失比一直小声更突兀；回升时也不会有"重新开头"的断裂感。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>BGM 轨。None 表示"不放音乐"。</summary>
public enum BgmTrack
{
    None = 0,

    /// <summary>普通模式：森林主题。</summary>
    Day = 1,

    /// <summary>黑夜模式：地牢氛围。</summary>
    Night = 2,
}

public sealed class MusicPlayer : MonoBehaviour
{
    /// <summary>
    /// 基准音量。
    /// 【可以大于 1】还会乘总音量 SfxPlayer.Volume（默认 0.8），
    /// 1.10 × 0.8 = 0.88，离削波还有余量。
    /// </summary>
    private const float BaseVolume = 1.10f;

    private const float CombatScale = 0.45f;
    private const float FadeInSeconds = 3.0f;
    private const float FadeOutSeconds = 0.6f;
    private const float BlendSpeed = 0.8f;

    /// <summary>主菜单场景名。这里不放音乐。</summary>
    private const string MenuSceneName = "StartScene";

    private const string VolumeKey = "yx3d.music.volume";
    private const float DefaultVolume = 0.8f;

    private static MusicPlayer _instance;
    private static float _volume = -1f;

    /// <summary>
    /// 音乐/氛围音量 0~1，独立于音效（S130）。
    /// 【为什么要分开】玩家最常做的一件事就是"关掉 BGM 但保留音效" ——
    /// 之前两者共用 SfxPlayer.Volume，只能一起关。
    /// 底噪（AmbiencePlayer）也读这个值：它和 BGM 同属"氛围"，不是"反馈"。
    /// </summary>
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
    private static readonly Dictionary<BgmTrack, AudioClip> Cache = new Dictionary<BgmTrack, AudioClip>();
    private static readonly HashSet<BgmTrack> Warned = new HashSet<BgmTrack>();

    private AudioSource _source;
    private BgmTrack _current = BgmTrack.None;
    private BgmTrack _pending = BgmTrack.None;

    private float _fade;
    private float _fadeTarget;
    private float _fadeSpeed = 1f / FadeInSeconds;

    private float _combatScale = 1f;
    private float _combatTarget = 1f;

    public static bool Playing
    {
        get { return _instance != null && _instance._source != null && _instance._source.isPlaying; }
    }

    // ————————————————————————————————————————————————
    // 安装
    // ————————————————————————————————————————————————

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (_instance != null) return;

        GameObject go = new GameObject("[MusicPlayer]");
        DontDestroyOnLoad(go);
        go.AddComponent<MusicPlayer>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;

        _source = gameObject.AddComponent<AudioSource>();
        _source.loop = true;
        _source.playOnAwake = false;
        _source.spatialBlend = 0f;
        _source.bypassReverbZones = true;
        _source.volume = 0f;

        // 订阅放在 OnEnable/OnDisable 里（Unity 自己管配平），
        // 这里不要再加一次 —— 重复订阅会让回调跑两遍。
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
        AmbiencePlayer.SetMusicPlaying(false);
    }

    private void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }
    private void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }

    /// <summary>
    /// 回到主菜单时停掉音乐。
    /// 【为什么按场景名判断】主菜单（StartScene）里没有 GameFlowHost，
    /// 也就没人会调 SetTrack —— 如果不在这里主动停，从游戏里退回主菜单时
    /// 地牢氛围会一直响着，和"安静做选择"的界面完全不搭。
    /// </summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == MenuSceneName)
        {
            SetTrack(BgmTrack.None);
        }
    }

    // ————————————————————————————————————————————————
    // 对外
    // ————————————————————————————————————————————————

    /// <summary>切换曲目（带淡出/淡入）。重复调用同一轨是空操作。</summary>
    public static void SetTrack(BgmTrack track)
    {
        if (_instance == null) return;

        MusicPlayer inst = _instance;
        if (track == inst._current && inst._pending == BgmTrack.None) return;

        inst._pending = track;
        inst._fadeTarget = 0f;
        inst._fadeSpeed = 1f / FadeOutSeconds;
    }

    /// <summary>进/出战斗时调用。</summary>
    public static void SetCombat(bool inCombat)
    {
        if (_instance == null) return;
        _instance._combatTarget = inCombat ? CombatScale : 1f;
    }

    // ————————————————————————————————————————————————
    // 内部
    // ————————————————————————————————————————————————

    private void Update()
    {
        if (_source == null) return;

        float dt = Time.unscaledDeltaTime;

        _fade = Mathf.MoveTowards(_fade, _fadeTarget, _fadeSpeed * dt);

        // 淡出到位了才换 clip —— 换的过程中波形不连续，音量必须是 0
        if (_pending != BgmTrack.None && _fade <= 0.001f)
        {
            ApplyTrack(_pending);
            _pending = BgmTrack.None;
        }

        // 【自愈（S128）】音源可能是在"没有有效 AudioListener"的那一瞬间被 Play 的，
        // 那一次不会真正开始播放：clip 有、volume 有、isPlaying 却是 false。
        // 之后即使 listener 恢复，已经卡住的音源也不会自己重播 —— 玩家只会觉得"又没声音"。
        // loop=true 的曲子正常情况下不会停，所以这里发现停了就是上面那种情况，直接重来。
        if (_current != BgmTrack.None && _pending == BgmTrack.None
            && _source.clip != null && !_source.isPlaying)
        {
            _source.Play();
        }

        _combatScale = Mathf.MoveTowards(_combatScale, _combatTarget, BlendSpeed * dt);

        // AudioSource.volume 会被 Unity 夹到 [0,1]，这里显式夹一次，
        // 免得将来把 BaseVolume 调得更大时出现"看不出为什么不再变大"的困惑。
        _source.volume = Mathf.Clamp01(BaseVolume * _fade * _combatScale * Volume);
    }

    private void ApplyTrack(BgmTrack track)
    {
        if (track == BgmTrack.None)
        {
            if (_source != null && _source.isPlaying) _source.Stop();
            _current = BgmTrack.None;
            _fadeTarget = 0f;
            AmbiencePlayer.SetMusicPlaying(false);
            return;
        }

        AudioClip clip = Load(track);
        if (clip == null)
        {
            _current = BgmTrack.None;
            _fadeTarget = 0f;
            return;
        }

        _source.clip = clip;
        _source.Play();

        _current = track;
        _fade = 0f;
        _fadeTarget = 1f;
        _fadeSpeed = 1f / FadeInSeconds;

        AmbiencePlayer.SetMusicPlaying(true);

        Debug.Log(string.Format("[BGM] 切换到 {0}，{1:F0} 秒循环", track, clip.length));
    }

    private static AudioClip Load(BgmTrack track)
    {
        AudioClip clip;
        if (Cache.TryGetValue(track, out clip) && clip != null) return clip;

        string name = track == BgmTrack.Night ? "bgm_night" : "bgm_day";
        string path = "Audio/" + name;

        clip = Resources.Load<AudioClip>(path);
        if (clip == null)
        {
            if (Warned.Add(track))
            {
                Debug.LogWarning("[BGM] 缺资源：Resources/" + path
                                 + "（跑 Tools/audio-gen/make_bgm.py 生成）");
            }
            return null;
        }

        Cache[track] = clip;
        return clip;
    }
}
