// L0 数据层 · 卡牌资产（ScriptableObject）
//
// 这里是 L0 / L1 的**边界本身**：SO 只能在 Unity 里存在，所以这一层必须 using UnityEngine。
// 搬运方式是单向的 —— CardDef.ToSpec() → CardSpec（纯 C#），搬完之后 L1 全程不认识 CardDef。
//
// 【依赖方向】Data(L0, 可用 UnityEngine) ──▶ Logic(L1, 禁 UnityEngine)。单向，不回头。
//
// 【为什么跨资产引用一律用 string Id 而不是直接引用 SO 对象】
//   ① 存档只存字符串；② 将来换 Addressables 不用改模型；③ 循环引用不会把导入管线炸掉。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Logic;

namespace Yx3d.Data
{
    /// <summary>
    /// 一条效果配方。
    /// 刻意做成可序列化的**普通类**而不是 SO：它从不被单独引用，
    /// 做成资产只会让每个效果都多出一个文件要管 —— "效果库"这个需求还没出现。
    /// </summary>
    [System.Serializable]
    public sealed class EffectDef
    {
        public EffectKind Kind = EffectKind.Damage;
        public int Magnitude;

        [Tooltip("仅 Kind = ApplyStatus 时有效。")]
        public StatusKind Status = StatusKind.Strength;

        public bool HasStatus;

        /// <summary>
        /// 字符串参数（S92）。目前只有 Kind = GainRelicById 用：要发的那件遗物 id。
        /// 资产里空串 = 没有字符串参数。
        /// </summary>
        public string Payload = string.Empty;

        public EffectSpec ToSpec()
        {
            if (!string.IsNullOrEmpty(Payload)) return new EffectSpec(Kind, Payload);
            return HasStatus
                ? new EffectSpec(Kind, Status, Magnitude)
                : new EffectSpec(Kind, Magnitude);
        }
    }

    [CreateAssetMenu(menuName = "yx3d/卡牌", fileName = "Card_")]
    public sealed class CardDef : ScriptableObject
    {
        [Header("标识")]
        [Tooltip("全局唯一。跨资产引用一律用它，不要用资产名。")]
        public string Id;

        [Tooltip("显示名。留空时自动取资产名。")]
        public string DisplayName;

        [Header("规则")]
        public int Cost;

        public CardCategory Category = CardCategory.Combat;
        public CardType Type = CardType.Attack;
        public TargetKind Target = TargetKind.EnemySingle;

        [Header("效果")]
        public List<EffectDef> Effects = new List<EffectDef>();

        [Header("升级")]
        [Tooltip("升级后变成哪张卡的 Id。留空 = 不可升级（保证「升级」效果天然幂等）。")]
        public string UpgradedIntoId;

        [Header("发现")]
        [Tooltip("打出这张牌 = 从哪个卡池现场抽几张让玩家选（选中的牌进本场手牌）。" +
                 "填 CardPoolDef 的 Id。留空 = 这张牌不是发现牌。")]
        public string DiscoverPoolId;

        /// <summary>卡面额外说明（S92：诅咒遗物的代价）。空串 = 没有。</summary>
        public string Note = string.Empty;

        [Header("插画")]
        [Tooltip("这张卡的卡面插画。留空时按约定找 Resources/Cards/<卡id>，最后才退回默认图。")]
        public Sprite Art;

        [Tooltip("插画在 Resources 下的路径（不带扩展名）。仅 Art 留空时使用；仍留空则按约定找 " +
                 "Resources/Cards/<卡id>。两者都留空就是用默认图。")]
        public string ArtResourcePath;

        /// <summary>
        /// 只有"显式配了图"才返回 Sprite，否则返回 null（表示"交给约定入口去找"）。
        /// 为什么不在这里兜底找 Resources/Cards/&lt;id&gt;：那是表现层的约定，
        /// 而本类属 L0 数据层 —— 让数据层知道"表现层把图放哪"是把两层绑死。
        /// </summary>
        public Sprite ResolveArt()
        {
            if (Art != null) return Art;
            if (!string.IsNullOrEmpty(ArtResourcePath)) return Resources.Load<Sprite>(ArtResourcePath);
            return null;
        }

        /// <summary>烘成纯 C# 的 CardSpec。之后逻辑层再也看不到 CardDef 这东西。</summary>
        public CardSpec ToSpec()
        {
            int n = Effects != null ? Effects.Count : 0;
            EffectSpec[] effects = new EffectSpec[n];
            for (int i = 0; i < n; i++) effects[i] = Effects[i].ToSpec();

            CardSpec spec = new CardSpec(Id, DisplayName, Cost, Category, Type, Target, effects);
            spec.UpgradedIntoId = UpgradedIntoId;
            spec.DiscoverPoolId = DiscoverPoolId;
            spec.Note = Note;
            return spec;
        }

        private void OnValidate()
        {
            // 资产名当默认显示名，省得每建一张卡都要手打一遍
            if (string.IsNullOrEmpty(DisplayName)) DisplayName = name;
        }
    }
}
