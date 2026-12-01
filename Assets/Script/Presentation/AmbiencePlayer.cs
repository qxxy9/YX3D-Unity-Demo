// 表现层 · 环境底噪（S121）
//
// 【它的作用不是"加氛围"，是给音效一个参考电平】
// 绝对安静的环境里，任何突然出现的声音都是惊吓；有稳定底噪时，
// 同一记打击音的听感是"融入"。所以底噪压得很低（RMS 0.022，约 -33 dBFS），
// 低到你不注意它 —— 但它一走，所有音效会立刻显得"扎"。
//
// 【为什么不走 SfxPlayer 的池】
// SfxPlayer 的 source 是"用完即弃"的：一次 AoE 打三只会连抢三个 source，
// 常驻循环音放在那个池里会被一次次打断。所以它有自己的、唯一的 AudioSource。
//
// 【为什么要 duck】
// 战斗时有大量短音效（命中/格挡/受击），底噪如果保持原音量，
// 会和它们的中低频糊在一起，打击感变钝。进战斗降 70%，退出再升回来。
// 用 MoveTowards 平滑过渡而不是瞬间切换 —— 音量突变本身就是一种"一惊一乍"。

using UnityEngine;

public sealed class AmbiencePlayer : MonoBehaviour
{
    private const string ClipPath = "Audio/ambience_corridor";

    /// <summary>基准音量。素材本身已经归一化到 RMS 0.022，这里不再额外压。</summary>
    private const float BaseVolume = 1.0f;

    /// <summary>战斗时降到基准的 30%。</summary>
    private const float CombatScale = 0.30f;

    /// <summary>有 BGM 时底噪只留 25%。</summary>
    private const float MusicUnderScale = 0.25f;

    /// <summary>音量过渡速度（每秒变化量）。1.6 ≈ 半秒内完成切换。</summary>
    private const float BlendSpeed = 1.6f;

    private static AmbiencePlayer _instance;

    private AudioSource _source;

    // 【为什么要两组缩放而不是一个】
    // 战斗和 BGM 是两件独立的事：战斗时要让位给短音效（0.30），
    // 有 BGM 时又要让位给音乐（0.25）。两者可能同时成立，
    // 用单个 _targetScale 会互相覆盖 —— 战斗结束把 BGM 的压低也一起恢复了。
    private float _combatScale = 1f;
    private float _combatTarget = 1f;
    private float _musicScale = 1f;
    private float _musicTarget = 1f;

    /// <summary>主菜单场景里不放底噪（S129）。名字和 MusicPlayer 保持一致 —— 两处规则必须是同一条。</summary>
    private const string MenuSceneName = "StartScene";
    private bool _menuMode;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (_instance != null) return;

        GameObject go = new GameObject("[AmbiencePlayer]");
        DontDestroyOnLoad(go);
        go.AddComponent<AmbiencePlayer>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;

        AudioClip clip = Resources.Load<AudioClip>(ClipPath);
        if (clip == null)
        {
            Debug.LogWarning("[环境音] 找不到 Resources/" + ClipPath
                             + "，跑 Tools/audio-gen/make_ambience.py 生成。");
            enabled = false;
            return;
        }

        _source = gameObject.AddComponent<AudioSource>();
        _source.clip = clip;
        _source.loop = true;
        _source.playOnAwake = false;
        _source.spatialBlend = 0f;
        _source.bypassReverbZones = true;
        _source.volume = 0f;          // 从 0 淡入，避免一进游戏就"嗡"一下

        // 【S129】这里原本无条件 Play() —— 于是开始界面一直有一层 55Hz 嗡鸣，
        // 玩家听到的"开始界面的噪声"就是它。底噪是"地牢里的空气"，主菜单不该有。
        ApplyScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }

    private void OnEnable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded; }
    private void OnDisable() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded; }

    private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene,
                                      UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (_instance != null) _instance.ApplyScene(scene.name);
    }

    /// <summary>按场景决定要不要底噪。</summary>
    private void ApplyScene(string sceneName)
    {
        _menuMode = sceneName == MenuSceneName;

        if (_source == null) return;

        if (_menuMode)
        {
            if (_source.isPlaying) _source.Stop();
            Debug.Log("[环境音] " + sceneName + "：静音（主菜单不放底噪）");
        }
        else if (!_source.isPlaying)
        {
            _source.Play();
            Debug.Log("[环境音] " + sceneName + "：开始播放底噪");
        }
    }

    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    private void Update()
    {
        if (_source == null) return;

        // 主菜单：不加底噪。这里再拦一次是因为 Stop() 只停一次，
        // 而 Update 每帧都在写 volume —— 万一别处把 source 又拉起来，这里立刻按住。
        if (_menuMode)
        {
            if (_source.isPlaying) _source.Stop();
            return;
        }

        float step = BlendSpeed * Time.unscaledDeltaTime;
        _combatScale = Mathf.MoveTowards(_combatScale, _combatTarget, step);
        _musicScale = Mathf.MoveTowards(_musicScale, _musicTarget, step);

        _source.volume = BaseVolume * _combatScale * _musicScale * MusicPlayer.Volume;
    }

    /// <summary>进/出战斗时调用。战斗里让位给短音效。</summary>
    public static void SetCombat(bool inCombat)
    {
        if (_instance == null) return;
        _instance._combatTarget = inCombat ? CombatScale : 1f;
    }

    /// <summary>
    /// 有 BGM 在放时把底噪压下去。
    /// 【为什么必须做】两者都靠低频铺底：底噪是 55/82.5/110Hz 的嗡鸣，
    /// BGM 自己也有一层低频。同时开满会互相糊住，听感是"闷"而不是"厚"。
    /// 音乐在的时候底噪只留 25%，像"背景里的空气"，不抢。
    /// </summary>
    public static void SetMusicPlaying(bool playing)
    {
        if (_instance == null) return;
        _instance._musicTarget = playing ? MusicUnderScale : 1f;
    }

    /// <summary>整局结束/清档时静音。</summary>
    public static void SetSilent(bool silent)
    {
        if (_instance == null) return;
        _instance._combatTarget = silent ? 0f : 1f;
    }
}
