// 表现层 · 音效目录
//
// 【为什么单独一层而不是到处 Resources.Load】
// 1. 资源路径只在这一处出现。改名/挪目录只改这一个 switch，调用方不受影响。
// 2. Resources.Load 每次调用都会走一遍资源查找（不是"查一次就缓存"），
//    战斗里一次结算就有十几条事件，逐个 Load 是白花的开销 —— 这里缓存住。
// 3. 找不到 clip 时只 warning 一次。否则一旦漏了资源，每帧刷屏把 Console 淹掉，
//    真正要看的报错就被埋了。
//
// 【命名约定】Assets/Resources/Audio/sfx_<动作>.wav
// 波形由 Tools/audio-gen/make_sfx.py 合成，改参数重跑即可，本类不关心内容。

using System.Collections.Generic;
using UnityEngine;

/// <summary>音效标识。新增音效时三处同步：本枚举、FileNameOf、合成脚本的 TRACKS。</summary>
public enum SfxId
{
    None = 0,

    /// <summary>打出一张牌（挥扫）。</summary>
    CardPlay,

    /// <summary>伤害命中敌人（打击）。</summary>
    Hit,

    /// <summary>获得护甲（金属）。</summary>
    Block,

    /// <summary>玩家自己挨打（比 Hit 更闷更疼）。</summary>
    Hurt,

    /// <summary>抽牌（纸面轻擦）。</summary>
    Draw,

    /// <summary>敌人倒下。</summary>
    EnemyDie,

    /// <summary>回复生命。</summary>
    Heal,

    /// <summary>战斗胜利。</summary>
    Victory,

    /// <summary>战斗失败。</summary>
    Defeat,

    /// <summary>UI 点击。</summary>
    Click,

    /// <summary>获得金币。</summary>
    Gold,

    /// <summary>获得遗物 / 拾取。</summary>
    Relic,
}

public static class SfxCatalog
{
    private const string Folder = "Audio/";

    private static readonly Dictionary<SfxId, AudioClip> Cache = new Dictionary<SfxId, AudioClip>();
    private static readonly HashSet<SfxId> Warned = new HashSet<SfxId>();

    /// <summary>枚举 → 文件名（不含目录与扩展名）。返回 null 表示没有对应资源。</summary>
    public static string FileNameOf(SfxId id)
    {
        switch (id)
        {
            case SfxId.CardPlay: return "sfx_card_play";
            case SfxId.Hit: return "sfx_hit";
            case SfxId.Block: return "sfx_block";
            case SfxId.Hurt: return "sfx_hurt";
            case SfxId.Draw: return "sfx_draw";
            case SfxId.EnemyDie: return "sfx_enemy_die";
            case SfxId.Heal: return "sfx_heal";
            case SfxId.Victory: return "sfx_victory";
            case SfxId.Defeat: return "sfx_defeat";
            case SfxId.Click: return "sfx_click";
            case SfxId.Gold: return "sfx_gold";
            case SfxId.Relic: return "sfx_relic";
            default: return null;
        }
    }

    /// <summary>Resources 相对路径，例如 "Audio/sfx_hit"。</summary>
    public static string ResourcePathOf(SfxId id)
    {
        string file = FileNameOf(id);
        return string.IsNullOrEmpty(file) ? null : Folder + file;
    }

    /// <summary>取 clip（带缓存）。资源缺失时返回 null 并只警告一次。</summary>
    public static AudioClip Load(SfxId id)
    {
        if (id == SfxId.None) return null;

        AudioClip clip;
        // 注意用 Unity 的 != ：资源被卸载后缓存里留下的是一个"假 null"对象，
        // 直接返回它会让调用方以为拿到了 clip。
        if (Cache.TryGetValue(id, out clip) && clip != null) return clip;

        string path = ResourcePathOf(id);
        if (string.IsNullOrEmpty(path)) return null;

        clip = Resources.Load<AudioClip>(path);
        if (clip == null)
        {
            if (Warned.Add(id))
            {
                Debug.LogWarning("[音效] 缺资源：Resources/" + path
                                 + "（跑 Tools/audio-gen/make_sfx.py 可重新生成）");
            }
            return null;
        }

        Cache[id] = clip;
        return clip;
    }

    /// <summary>切场景/卸载资源后清缓存。缓存里存的是引擎对象，被卸载后会变成"假 null"。</summary>
    public static void ClearCache()
    {
        Cache.Clear();
        Warned.Clear();
    }
}
