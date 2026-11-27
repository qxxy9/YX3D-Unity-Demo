// 编辑器工具 · 音效自检
//
// 【为什么需要它】音效是一类"错了也不报错"的资源：
// 路径写错、wav 没被导入、Resources 目录拼错 —— 游戏照常跑，只是没声音。
// 而且 Unity 只在第一次加载失败时警告一次，很容易被别的日志冲掉。
//
// 这个菜单把 12 个音效逐个 Resources.Load 一遍，把"能不能拿到 clip"变成
// 一条能当场看见的结论，不需要进 Play、不需要真的听到声音。
//
// 【为什么放在 Presentation/Editor】和 EnemyArtImporter 同一层：都只属于编辑器，
// 不进运行时程序集。

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class SfxCheckMenu
{
    [MenuItem("yx3d/音效自检（12 个资源是否能加载）")]
    public static void CheckAll()
    {
        SfxCatalog.ClearCache();

        List<SfxId> ids = new List<SfxId>();
        foreach (SfxId id in System.Enum.GetValues(typeof(SfxId)))
        {
            if (id != SfxId.None) ids.Add(id);
        }

        int ok = 0;
        int bad = 0;

        foreach (SfxId id in ids)
        {
            string path = SfxCatalog.ResourcePathOf(id);
            AudioClip clip = SfxCatalog.Load(id);

            if (clip == null)
            {
                bad++;
                Debug.LogError("[音效自检] 缺失：" + id + " → Resources/" + path);
                continue;
            }

            ok++;
            // 顺便把"时长/声道/采样率"打出来：值不对说明文件本身有问题（而不是路径问题）
            Debug.Log(string.Format("[音效自检] OK  {0,-10} {1,5:F2}s  {2}Hz  {3}ch  ← Resources/{4}",
                                    id, clip.length, clip.frequency, clip.channels, path));
        }

        string summary = "音效自检：" + ok + " 个可用， " + bad + " 个缺失。";
        if (bad == 0) Debug.Log(summary + "（若 Play 时仍无声，检查 AudioListener 与 SfxPlayer.Volume）");
        else Debug.LogError(summary + " 跑 Tools/audio-gen/make_sfx.py 重新生成，并确认 Assets/Resources/Audio 已被 Unity 导入。");
    }

    // ————————————————————————————————————————————————
    // 依次试听
    //
    // 【为什么需要这个】音色是主观的，光靠一串指标判断不了"像不像打中"。
    // 而进 Play 只为听音效太重（要走流程、还受后台静音影响）。
    // 这里借编辑器自己的预览通道（AudioUtil.PlayPreviewClip）—— 就是你在
    // Project 窗口点一个 clip、在 Inspector 里按播放键时走的同一条路。
    // 不需要 Play 模式，也不依赖 SfxPlayer。
    // ————————————————————————————————————————————————

    private static List<SfxId> _previewQueue;
    private static int _previewIndex;
    private static double _previewNextAt;
    private static System.Reflection.MethodInfo _previewMethod;

    [MenuItem("yx3d/依次试听全部音效（12 个）")]
    public static void PreviewAll()
    {
        _previewQueue = new List<SfxId>();
        foreach (SfxId id in System.Enum.GetValues(typeof(SfxId)))
        {
            if (id != SfxId.None) _previewQueue.Add(id);
        }

        if (_previewMethod == null)
        {
            System.Type audioUtil = System.Type.GetType("UnityEditor.AudioUtil, UnityEditor");
            if (audioUtil == null)
            {
                Debug.LogError("[音效试听] 找不到 UnityEditor.AudioUtil，无法预览。");
                return;
            }
            _previewMethod = audioUtil.GetMethod("PlayPreviewClip",
                new System.Type[] { typeof(AudioClip), typeof(int), typeof(bool) });
        }

        _previewIndex = 0;
        _previewNextAt = 0;
        UnityEditor.EditorApplication.update -= PreviewTick;
        UnityEditor.EditorApplication.update += PreviewTick;
        Debug.Log("[音效试听] 开始，顺序：" + string.Join(" → ", _previewQueue.ConvertAll(x => x.ToString()).ToArray()));
    }

    private static void PreviewTick()
    {
        if (_previewQueue == null || _previewIndex >= _previewQueue.Count)
        {
            StopPreview();
            return;
        }

        if (UnityEditor.EditorApplication.timeSinceStartup < _previewNextAt) return;

        SfxId id = _previewQueue[_previewIndex++];
        AudioClip clip = SfxCatalog.Load(id);

        if (clip == null)
        {
            Debug.LogWarning("[音效试听] 跳过 " + id + "（资源缺失）");
            _previewNextAt = UnityEditor.EditorApplication.timeSinceStartup;
            return;
        }

        if (_previewMethod != null)
        {
            _previewMethod.Invoke(null, new object[] { clip, 0, false });
        }

        Debug.Log("[音效试听] " + _previewIndex + "/" + _previewQueue.Count + "  " + id);
        _previewNextAt = UnityEditor.EditorApplication.timeSinceStartup + clip.length + 0.32;
    }

    private static void StopPreview()
    {
        UnityEditor.EditorApplication.update -= PreviewTick;
        _previewQueue = null;
        Debug.Log("[音效试听] 结束。");
    }

    [MenuItem("yx3d/停止试听")]
    public static void StopPreviewMenu()
    {
        StopPreview();
    }

    // ————————————————————————————————————————————————
    // 脚步自检
    //
    // 脚步"没声音"有三层可能，这个菜单把三层一次性问清楚：
    //   ① 资源在不在（Resources/Audio/footstep_concrete_00x）
    //   ② Player 上有没有 FootstepPlayer（由 GameFlowHost 在初始化时挂）
    //   ③ 音量够不够（直接把有效电平算出来打日志）
    // 不能只测"能不能播"—— 播得出来但只到 -37 dBFS，听起来也是"没声音"。
    // ————————————————————————————————————————————————

    [MenuItem("yx3d/脚步自检（资源 + 挂载 + 音量）")]
    public static void CheckFootsteps()
    {
        const int variants = 5;
        int found = 0;

        for (int i = 0; i < variants; i++)
        {
            // 【关键】用运行时那个函数拿路径，不要在这里再写一遍字符串。
            // 曾经的 bug 就是：自检写 "Audio/footstep_concrete_000"（对的），
            // 运行时写 "footstep_concrete_000"（漏了 Audio/），
            // 于是自检全绿、游戏里一点声音没有。共用同一个函数从根上堵住这件事。
            string path = FootstepPlayer.ResourcePathOf(i);
            AudioClip clip = Resources.Load<AudioClip>(path);
            if (clip == null)
            {
                Debug.LogError("[脚步自检] ① 缺资源：Resources/" + path);
                continue;
            }
            found++;
            Debug.Log(string.Format("[脚步自检] ① OK  {0}  {1:F2}s  {2}Hz", path, clip.length, clip.frequency));
        }

        if (found == 0)
        {
            Debug.LogError("[脚步自检] 结论：资源一个都没有。跑 Tools/audio-gen/import_sfx.py，再让 Unity 刷新。");
            return;
        }

        Player player = UnityEngine.Object.FindObjectOfType<Player>();
        if (player == null)
        {
            Debug.LogWarning("[脚步自检] ② 当前场景里没有 Player。"
                             + "StartScene 里属正常；要测脚步声请打开 SampleScene 并进入 Play。");
        }
        else
        {
            FootstepPlayer footstep = player.GetComponent<FootstepPlayer>();
            if (footstep == null)
            {
                Debug.LogWarning("[脚步自检] ② Player 上还没有 FootstepPlayer。"
                                 + "它由 GameFlowHost 初始化时挂上 —— 非 Play 状态下本来就没有，属正常。");
            }
            else
            {
                Debug.Log("[脚步自检] ② OK  Player 已挂 FootstepPlayer。");
            }
        }

        // ③ 音量：把实际输出电平算出来。这是"播了但听不见"最容易被忽略的一环。
        float baseVolume = 0.80f;      // 与 FootstepPlayer 的默认值保持一致
        float master = 0.80f;          // SfxPlayer.Volume 默认值
        Debug.Log("[脚步自检] ③ 估算：素材 RMS≈0.052 × baseVolume " + baseVolume
                  + " × 总音量 " + master + " ≈ " + (0.052f * baseVolume * master).ToString("F4")
                  + "（约 " + (20f * Mathf.Log10(0.052f * baseVolume * master)).ToString("F0") + " dBFS）"
                  + "。低于 -40 dBFS 基本听不见。");

        AudioClip first = Resources.Load<AudioClip>(FootstepPlayer.ResourcePathOf(0));
        if (first != null)
        {
            if (_previewMethod == null)
            {
                System.Type audioUtil = System.Type.GetType("UnityEditor.AudioUtil, UnityEditor");
                if (audioUtil != null)
                {
                    _previewMethod = audioUtil.GetMethod("PlayPreviewClip",
                        new System.Type[] { typeof(AudioClip), typeof(int), typeof(bool) });
                }
            }
            if (_previewMethod != null)
            {
                _previewMethod.Invoke(null, new object[] { first, 0, false });
                Debug.Log("[脚步自检] 已试听 footstep_concrete_000（这是素材原始电平，不是游戏内电平）。");
            }
        }
    }
}

/// <summary>
/// 编辑器静音守卫（S117 事故复盘）。
///
/// 【这个类为什么存在】2026-11-26 第一次上线音效，自检 12 个资源全部 OK，
/// 运行时 `isPlaying = true`、`AudioListener.volume = 1`、AudioSource 音量 0.8 —— 但一点声音都没有。
/// 根因是 `EditorUtility.audioMasterMute == true`：Game 视图右上角的喇叭被按过，
/// 这个开关会**静音整个编辑器内的音频**，但它不影响任何音频对象的状态，
/// 所以所有能查的指标都显示"正常"。这类问题靠代码永远查不出来，只能靠提示。
///
/// 现在每次进 Play 都会检查一次，中招就当场说出来，并给一个一键恢复的菜单。
/// </summary>
[UnityEditor.InitializeOnLoad]
public static class AudioMuteGuard
{
    static AudioMuteGuard()
    {
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void OnPlayModeChanged(UnityEditor.PlayModeStateChange state)
    {
        if (state != UnityEditor.PlayModeStateChange.EnteredPlayMode) return;
        if (!UnityEditor.EditorUtility.audioMasterMute) return;

        Debug.LogWarning("[音效] 编辑器整体静音中（audioMasterMute = true）：Game 视图右上角的喇叭按钮，"
                         + "或 Edit > Audio > Mute Audio。此时资源、AudioSource、音量全部正常，只是听不见。"
                         + "菜单 yx3d/解除编辑器静音 可一键恢复。");
    }

    [UnityEditor.MenuItem("yx3d/解除编辑器静音（audioMasterMute）")]
    public static void Unmute()
    {
        UnityEditor.EditorUtility.audioMasterMute = false;
        Debug.Log("[音效] 已解除编辑器静音（audioMasterMute = false）。若仍无声，检查系统音量与 Project Settings > Audio。");
    }
}
