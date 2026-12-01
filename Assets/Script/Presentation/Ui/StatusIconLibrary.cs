// L4 表现层 · 状态 / 意图图标库
//
// 【为什么要图标】状态一多，纯文字会变成"一排词"：
//   力量 3  易伤 2  虚弱 1  荆棘 3  加固 2  →  五个词挤在一起，读起来像句子
// 图标 + 数字则是"一眼扫形状"，层数只看数字 —— 这是杀戮尖塔那套做法能成立的原因。
//
// 【资源约定】Resources/Icons/Status/<key>.png、Resources/Icons/Intent/<key>.png。
// 全部 128×128、透明底、粗深描边 + 亮色填充（这样贴在深色 chip 上也清楚）。
//
// 【必须有回退】图标文件缺失（没导入、被删、或者以后加了新状态还没画）时返回 null，
// 调用方退回纯文字。**不能让 chip 变成空白** —— 那比"文字难看"糟糕得多，
// 而且这种缺失不会报错，只会让某个状态凭空消失。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Logic;

public static class StatusIconLibrary
{
    private const string StatusDir = "Icons/Status/";
    private const string IntentDir = "Icons/Intent/";

    private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
    private static readonly HashSet<string> Missing = new HashSet<string>();

    /// <summary>状态图标。没有对应资源时返回 null（调用方回退文字）。</summary>
    public static Sprite ForStatus(StatusKind kind)
    {
        string key = StatusKey(kind);
        return key == null ? null : Load(StatusDir + key);
    }

    /// <summary>意图图标。key 用 "attack" / "defend" / "debuff"。</summary>
    public static Sprite ForIntent(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        return Load(IntentDir + key);
    }

    private static string StatusKey(StatusKind kind)
    {
        switch (kind)
        {
            case StatusKind.Strength: return "strength";
            case StatusKind.Vulnerable: return "vulnerable";
            case StatusKind.Weak: return "weak";
            case StatusKind.Deferred: return "deferred";
            case StatusKind.Thorns: return "thorns";
            case StatusKind.Fortify: return "fortify";

            // 【S127 补：加状态时漏了这一行】TempStrength 是 S125 新增的，
            // 但 StatusKey 的 switch 没跟着加 —— 于是锐气永远拿不到图标，
            // 即使资源做好了也会静默回退成文字。加状态时最容易被忘的就是这种"映射表"。
            case StatusKind.TempStrength: return "temp_strength";

            default: return null;
        }
    }

    private static Sprite Load(string path)
    {
        Sprite cached;
        if (Cache.TryGetValue(path, out cached)) return cached;
        if (Missing.Contains(path)) return null;

        // 先按 Sprite 取（Unity 2022 新建图片默认就是 Sprite 类型），
        // 再退回 Texture2D（本工程既有的立绘是 Texture 类型）—— 两种导入设置都能用。
        Sprite direct = Resources.Load<Sprite>(path);
        if (direct != null)
        {
            Cache[path] = direct;
            return direct;
        }

        Texture2D tex = Resources.Load<Texture2D>(path);
        if (tex == null)
        {
            // 记下"试过了但没有" —— 否则每次刷新状态行都会重新 Load 一次。
            Missing.Add(path);
            return null;
        }

        Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                                      new Vector2(0.5f, 0.5f), 100f);
        Cache[path] = sprite;
        return sprite;
    }
}
