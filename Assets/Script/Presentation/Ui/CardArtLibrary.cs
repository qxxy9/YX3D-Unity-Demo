// L4 表现层 · 卡面插画索引（"每卡一张图"的唯一入口）
//
// 【为什么插画不进 CardSpec】
// CardSpec 属 L1（禁 UnityEngine），既带不了 Sprite，也不该知道"画什么"。
// 插画是纯表现层的事，所以在这里单独做一次「卡 id → Sprite」的解析。
//
// 【两条入口，按优先级解析】
//   ① 显式入口（Inspector）：CardDef.Art 拖一张 Sprite（或填 ArtResourcePath）。
//      只有走"资产路径"（Resources/GameData/CardLibrary）时才存在。
//   ② 约定入口（零配置）：把图片丢进 Assets/Resources/Cards/<卡id>.png 即可。
//      这条对"代码内置内容"（点 Play 就能跑的那条路）同样有效 —— 不需要生成任何 SO。
//   ③ 都没有 → 默认图（CardArtLibrary.Fallback）；连默认图也没有 → null（纯色占位，不影响功能）。
//
// 约定入口的文件名就用**卡牌 id**（strike / bash / cleave_plus …），
// 于是"加一张图的成本 = 放一个同名文件"，不用改代码、不用配 Inspector、不用重新生成资产。
//
// 【结果必须缓存】Resources.Load 每帧调会拖垮帧率。这里正负结果都缓存，每张卡只查一次。
// 【找不到不报错】缺一张插画不该让游戏跑不起来 —— 退回默认图，不算错误。
// 【为什么 Sprite 与 Texture2D 都试】PNG 的导入设置可能是 Default(Texture2D) 也可能
//   是 Sprite；两种都认，用户就不必先去改导入设置（少一个"为什么我放了图却是空的"的坑）。

using System.Collections.Generic;
using UnityEngine;

public sealed class CardArtLibrary
{
    /// <summary>约定入口的目录（Resources 下，不带 "Assets/Resources/" 前缀）。</summary>
    public const string ConventionDir = "Cards";

    /// <summary>
    /// 升级版 id 的后缀（打击 → 打击+ 就是 strike → strike_plus，见 PrototypeContent.CardIds）。
    /// 约定入口找不到图时，会去掉这个后缀再找一次 —— 美术按"牌"画，不按"等级"。
    /// </summary>
    public const string PlusSuffix = "_plus";

    private readonly Sprite _fallback;
    private readonly Dictionary<string, Sprite> _overrides = new Dictionary<string, Sprite>();
    private readonly Dictionary<string, Sprite> _resolved = new Dictionary<string, Sprite>();
    private readonly HashSet<string> _ownArt = new HashSet<string>();

    public CardArtLibrary(Sprite fallback)
    {
        _fallback = fallback;
    }

    /// <summary>缺图时用的那张（可能为 null = 纯色占位）。</summary>
    public Sprite Fallback { get { return _fallback; } }

    /// <summary>显式配过图的卡数（启动时打印用）。</summary>
    public int OverrideCount { get { return _overrides.Count; } }

    /// <summary>解析后确认"有自己的图"（非默认图）的卡数。</summary>
    public int OwnArtCount { get { return _ownArt.Count; } }

    public IEnumerable<string> OwnArtIds { get { return _ownArt; } }

    /// <summary>显式入口：给某张卡登记一张图。后登记的覆盖先前的；传 null 视为不登记。</summary>
    public void RegisterOverride(string cardId, Sprite art)
    {
        if (string.IsNullOrEmpty(cardId) || art == null) return;

        _overrides[cardId] = art;
        _resolved.Remove(cardId);   // 让下次 Resolve 重新走一遍（覆盖可能改变结果）
        _ownArt.Add(cardId);
    }

    /// <summary>
    /// 解析某张卡用哪张图。**永不返回"缺图"这个状态** —— 最差返回默认图（默认图也没有才是 null）。
    /// </summary>
    public Sprite Resolve(string cardId)
    {
        if (string.IsNullOrEmpty(cardId)) return _fallback;

        Sprite cached;
        if (_resolved.TryGetValue(cardId, out cached))
        {
            return cached != null ? cached : _fallback;
        }

        Sprite art = null;
        if (!_overrides.TryGetValue(cardId, out art) || art == null)
        {
            art = LoadConvention(cardId);
        }

        _resolved[cardId] = art;                    // null 也缓存（负缓存）：避免每帧重复查 Resources
        if (art != null) _ownArt.Add(cardId);

        return art != null ? art : _fallback;
    }

    /// <summary>
    /// 约定入口：Resources/Cards/&lt;卡id&gt;。先按 Sprite 取，取不到再按 Texture2D 取后现造 Sprite。
    /// 两条都试是为了兼容两种导入设置，省掉"我先去把 Texture Type 改成 Sprite"这一步。
    /// </summary>
    private static Sprite LoadConvention(string cardId)
    {
        string path = ConventionDir + "/" + cardId;

        Sprite asSprite = Resources.Load<Sprite>(path);
        if (asSprite != null) return asSprite;

        Texture2D tex = Resources.Load<Texture2D>(path);

        if (tex == null)
        {
            // 【升级版继承基础卡的图】S73。
            //
            // `strike_plus` 没有自己的美术文件（美术是按"牌"画的，不是按"等级"）。
            // 如果这里直接返回 null，它就会落到默认图 —— 于是手牌里
            // "打击"（三道斜线）和"打击+"（一张通用占位）长得完全不像同一张牌，
            // 玩家会以为那是两张不同的牌。
            //
            // 美术的语义是"这是哪一张牌"，不是"这是第几级"，所以升级版就该用同一张图。
            if (cardId != null && cardId.EndsWith(PlusSuffix))
            {
                return LoadConvention(cardId.Substring(0, cardId.Length - PlusSuffix.Length));
            }

            return null;
        }

        return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                             new Vector2(0.5f, 0.5f), 100f);
    }
}
