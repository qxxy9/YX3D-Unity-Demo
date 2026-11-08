// L3 编排层 · 卡牌权限表（纯 C#）
//
// 解决的是"什么场合能打哪类卡"。关键是**不要**给每种场合建一个状态，
// 也不要写 switch(mode) —— 用一张表。
//
// 依据：上层模式状态机设计.md「权限用表，不用状态」
//       —— 加新组合只改这张表，模式枚举一个字不动。
//
// 本作的核心差异（所有选项都用打出卡牌表达）在这里落地：
// 事件类节点弹出的是 CardCategory.Event 的卡，战斗里能打的是 CardCategory.Combat 的卡。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public sealed class CardPermissionPolicy
    {
        private readonly Dictionary<GameModeId, CardCategory> _byMode =
            new Dictionary<GameModeId, CardCategory>();

        private readonly Dictionary<ModalId, CardCategory> _byModal =
            new Dictionary<ModalId, CardCategory>();

        public CardPermissionPolicy()
        {
            // ——— 稳态：战斗里打战斗牌；探索态不打牌 ———
            _byMode[GameModeId.Exploration] = CardCategory.None;
            _byMode[GameModeId.Combat] = CardCategory.Combat;

            // ——— 模态层：事件类卡牌选择（休息处/宝箱/问号）———
            _byModal[ModalId.None] = CardCategory.None;
            _byModal[ModalId.CardChoice] = CardCategory.Event;

            // 商店（S31）：开着的时候一张牌都不许打。
            // 【为什么显式写 None】表里没有的模态本来就会返回 false，行为一样；
            // 但读代码的人会以为"忘了配"，以后排查也会把它当疑点。写出来是给人看的。
            _byModal[ModalId.Shop] = CardCategory.None;
        }

        /// <summary>
        /// 当前场合能不能打这张牌。
        /// 判据同时看"稳态"与"模态"，两者任一允许即可 —— 因为模态是叠加在稳态之上的权限集合。
        /// </summary>
        public bool CanPlay(GameModeId mode, ModalId modal, CardCategory card)
        {
            if (card == CardCategory.None) return false;

            CardCategory allowed;
            if (_byMode.TryGetValue(mode, out allowed) && (allowed & card) != 0) return true;
            if (_byModal.TryGetValue(modal, out allowed) && (allowed & card) != 0) return true;

            return false;
        }

        /// <summary>某个场合允许的类别（供 UI 灰掉不该显示的牌）。</summary>
        public CardCategory AllowedFor(GameModeId mode, ModalId modal)
        {
            CardCategory result = CardCategory.None;
            CardCategory allowed;
            if (_byMode.TryGetValue(mode, out allowed)) result |= allowed;
            if (_byModal.TryGetValue(modal, out allowed)) result |= allowed;
            return result;
        }
    }
}
