// L1 逻辑层 · 战斗装配（纯 C#）
//
// 这是 11 号文档 §3.3 那条铁律的落地形状：
//
//     RunContext ──(遗物 id 列表)──▶ CombatLoadout.Build() ──▶ 新 pipeline / 新 hooks
//                                          ↑
//                                  每场战斗进入时调一次
//
// 【为什么每场重建而不是"一局装配一次"]】
// 文档里写的是"管线可以一局一条（钩子无状态），带状态的钩子必须每场 new"。
// 这里干脆**每场都重建**：管线本身确实无状态，但它的成员（钩子）可能有计数器，
// 而"这一条管线里的钩子恰好都没有计数器"是一个无法在类型上表达的约定 ——
// 靠人记得就等于将来会忘。重建的代价是每场几个对象，换来的是"不可能泄漏"。
//
// 【为什么装配要在这里，而不是在 CombatMode 里现写】
// 因为"遗物 → 管线顺序"的知识只该有一份。CombatMode 属于 L3 编排层，
// 它应该只问"这场战斗的装配好了吗"，不应该知道"力量 100 / 遗物 150 / 易伤 200"。
// 将来加"诅咒遗物"时，改的是本文件与遗物表，编排层一个字不动。

using System;
using System.Collections.Generic;

namespace Yx3d.Logic
{
    /// <summary>
    /// 每场战斗一次的钩子。
    ///
    /// 【时机精确到哪一刻 —— 不是"BeginCombat 里"】
    /// 它跑在 **第一回合开始、护甲清零之后、抽牌之前**。三个边界各有理由：
    ///   · 不在 BeginCombat：`BeginPlayerTurn` 会把玩家护甲清零（护甲是"本回合的保护"），
    ///     于是"战斗开始获得 6 护甲"会在同一帧被清掉 —— 写了、跑了、什么都不剩。
    ///   · 在清甲之后：所以"战斗开始给护甲"才真的留得住。
    ///   · 在抽牌之前：所以"这场战斗多抽一张"能影响第一手牌，而不是抽完再补。
    /// 一句话概括：**"战斗开始"对玩家来说就是"第一回合开始时"**，不是"进入战斗模式时"。
    /// </summary>
    public interface ICombatHook
    {
        void OnCombatBegin(CombatState state, EventSink sink);
    }

    public sealed class CombatLoadout
    {
        /// <summary>这一场的伤害链：标准三件套 + 护甲 + 遗物钩子。</summary>
        public readonly DamagePipeline Pipeline;

        /// <summary>这一场的战斗钩子实例（每场新建）。</summary>
        public readonly List<ICombatHook> CombatHooks = new List<ICombatHook>();

        /// <summary>这一场的"玩家回合结束"钩子实例（每场新建，S92）。</summary>
        public readonly List<ITurnEndHook> TurnEndHooks = new List<ITurnEndHook>();

        /// <summary>这一场的"战斗结束"钩子实例（每场新建，S92）。</summary>
        public readonly List<ICombatEndHook> CombatEndHooks = new List<ICombatEndHook>();

        /// <summary>按什么顺序装配的（调试 / 日志用，不参与规则）。</summary>
        public readonly List<string> RelicIds = new List<string>();

        private CombatLoadout(DamagePipeline pipeline)
        {
            Pipeline = pipeline;
        }

        /// <summary>
        /// 按遗物 id 列表装配一场战斗。
        ///
        /// 【未知 id 抛异常，不跳过】跳过会让"表里改了 id、局内还写着旧 id"表现为
        /// "这件遗物这局没生效"—— 一个玩家看得见、开发者看不见的静默降级。
        /// 与 CombatState 构造函数对未知卡牌 id 的处理口径一致。
        /// </summary>
        public static CombatLoadout Build(IEnumerable<string> relicIds, IRelicCatalog catalog)
        {
            DamagePipeline pipeline = DamagePipeline.CreateStandard();
            CombatLoadout loadout = new CombatLoadout(pipeline);

            if (relicIds == null) return loadout;

            foreach (string id in relicIds)
            {
                if (string.IsNullOrEmpty(id)) continue;

                if (catalog == null)
                {
                    throw new InvalidOperationException(
                        "局内有遗物 id（" + id + "）但没装配遗物表 —— 这一局会一件遗物都不生效");
                }

                RelicSpec spec;
                if (!catalog.TryGet(id, out spec))
                {
                    throw new KeyNotFoundException("遗物 id 不在表里：" + id);
                }

                loadout.RelicIds.Add(spec.Id);
                pipeline.AddRange(spec.CreateDamageHooks());

                ICombatHook[] hooks = spec.CreateCombatHooks();
                for (int i = 0; i < hooks.Length; i++)
                {
                    if (hooks[i] != null) loadout.CombatHooks.Add(hooks[i]);
                }

                // S92：两个新时机的钩子同样按遗物累加。空数组是常态（绝大多数遗物没有这几类）。
                ITurnEndHook[] turnEnd = spec.CreateTurnEndHooks();
                for (int i = 0; i < turnEnd.Length; i++)
                {
                    if (turnEnd[i] != null) loadout.TurnEndHooks.Add(turnEnd[i]);
                }

                ICombatEndHook[] combatEnd = spec.CreateCombatEndHooks();
                for (int i = 0; i < combatEnd.Length; i++)
                {
                    if (combatEnd[i] != null) loadout.CombatEndHooks.Add(combatEnd[i]);
                }
            }

            return loadout;
        }

        /// <summary>
        /// 造这一场要用的伤害结算器。
        ///
        /// 【为什么必须和 pipeline 一起造】DamageService 只认它构造时拿到的那条管线。
        /// 若这里另 new 一个 DamageService()，卡牌结算会走**没有遗物的标准管线**，
        /// 而战斗钩子照旧生效 —— 表现是"遗物一半有效"，最难查的那一类。
        /// </summary>
        public IDamageService CreateDamageService()
        {
            return new DamageService(Pipeline);
        }
    }
}
