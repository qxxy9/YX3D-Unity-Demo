// L1 逻辑层 · 遗物定义（纯 C#）
//
// 【三个字段对应三个时机，一个不多】
// 见 yx3d/11-遗物与多角色架构.md §1.4。把三个时机混成一个接口，最典型的翻车是
// "最大生命 +10"写成战斗钩子 —— 第一场 +10、第二场再 +10，玩家看到血条每打一场长一截，
// 而代码里读不出任何问题。所以这里的形状是"三个槽"，填哪个槽就等于声明"我在哪个时机跑"：
//
//   时机     | 槽位          | 跑几次           | 典型遗物
//   ---------|---------------|------------------|---------------------------
//   开局装配 | Setup         | 整局一次          | 最大生命 +12 / 每回合能量 +1
//   每场战斗 | CombatHooks   | 每场一次（第一回合清甲之后、抽牌之前）| 战斗开始获得 6 护甲
//   一次伤害 | DamageHooks   | 每次伤害          | 你造成的伤害 +25% / 受击反伤
//
// 【为什么后两个是 Func<...[]> 而不是现成的数组】
// 这是 11 号文档 §3.3 那条铁律的**类型级落点**：
//   "遗物是数据（Run 层），钩子是实例（Combat 层）。钩子里几乎一定有计数器。"
// 如果这里存的是 `ICombatHook[]` 现成实例，那它就是**整个 RunContext 生命周期内唯一的那一份**，
// 计数器会带进下一场战斗 —— 表现是"第一场触发两次，之后再也不触发"，而且不报错。
// 存成工厂之后，"每场新实例"不再依赖谁记得去 new，而是**没有别的拿法**。
//
// 【Setup 为什么是实例数组就行】
// 它整局只跑一次（在 RunContext.RecalculateStats 里），且必须是纯函数（拿到值返回新值），
// 带计数器的开局修正本身就没有意义。

using System;
using System.Collections.Generic;

namespace Yx3d.Logic
{
    public sealed class RelicSpec
    {
        public const string IdPrefix = "relic_";

        public readonly string Id;
        public readonly string DisplayName;

        /// <summary>一句话说明，给 HUD / 将来的遗物栏用。不要写"效果见代码"。</summary>
        public readonly string Description;

        /// <summary>
        /// 不可移除（角色特性就是这一类：`IsIntrinsic = true` 的遗物）。
        /// 现在没有"失去遗物"的机制，所以它只影响 UI 与将来的移除校验。
        /// </summary>
        public readonly bool IsIntrinsic;

        /// <summary>
        /// 会不会出现在**随机掉落池**里（S92）。
        ///
        /// 【为什么不能借用 IsIntrinsic】那个字段的语义是"角色特性、不可移除"，
        /// 而诅咒遗物是可移除、只是**只能从某个事件买**。两者在掉落逻辑上恰好都要被排除，
        /// 但把它们并成一个字段的代价是：以后想"允许移除某件诅咒"时，会连带影响掉落规则。
        /// 一个理由一个字段。
        /// </summary>
        public readonly bool Droppable;

        /// <summary>
        /// 只在 **Boss 掉落的池子**里出现（S134）。
        ///
        /// 【和 Droppable 的区别】Droppable=false 是"任何随机掉落都不给，只能从某个事件买"；
        /// BossOnly 是"普通随机掉落不给，但打完 Boss 会优先给"。
        /// 前者是**获取方式被绑死在事件上**，后者是**节奏上的门槛**。
        ///
        /// 【为什么需要它】像"每回合能量 +1"这种整局放大器，如果第 1 层的宝箱就能开出来，
        /// 那这一局基本就没有难度曲线了。让它只能在 Boss 之后出现，强度才对得起位置。
        /// </summary>
        public readonly bool BossOnly;

        /// <summary>开局修正。整局应用一次，纯函数。</summary>
        public IRunSetupModifier[] Setup;

        /// <summary>
        /// 效果由宿主结算，本件只负责展示（S113）。见 RelicDefinition.HostDriven。
        /// 目前唯一的成员是夜行契约：它的时机（"踏进一个地图节点"）不在遗物槽里。
        /// </summary>
        public readonly bool HostDriven;

        /// <summary>每场战斗一次的钩子工厂。**必须是工厂** —— 理由见文件头。</summary>
        public Func<ICombatHook[]> CombatHooks;

        /// <summary>每次伤害的钩子工厂。**必须是工厂**，同上。</summary>
        public Func<IDamageHook[]> DamageHooks;

        /// <summary>
        /// 玩家回合结束的钩子工厂（S92）。**必须是工厂** —— 理由同 CombatHooks：
        /// "每回合结束失去 1 点生命"如果复用同一份实例，计数器/状态会带进下一场。
        /// </summary>
        public Func<ITurnEndHook[]> TurnEndHooks;

        /// <summary>
        /// 战斗结束的钩子工厂（S92）。整场只跑一次，但它能改一整局的数据
        /// （最大生命上限），所以和上面三个时机分开放 —— 见 ICombatEndHook 的注释。
        /// </summary>
        public Func<ICombatEndHook[]> CombatEndHooks;

        public RelicSpec(string id, string displayName, string description,
                         bool isIntrinsic = false, bool droppable = true, bool hostDriven = false,
                         bool bossOnly = false)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("遗物必须有 id", "id");
            if (id.Trim().Length != id.Length)
            {
                throw new ArgumentException("遗物 id 首尾不许有空白：'" + id + "'", "id");
            }
            if (string.IsNullOrEmpty(displayName))
            {
                throw new ArgumentException("遗物必须有显示名：" + id, "displayName");
            }

            Id = id;
            DisplayName = displayName;
            Description = description ?? string.Empty;
            IsIntrinsic = isIntrinsic;
            Droppable = droppable;
            HostDriven = hostDriven;
            BossOnly = bossOnly;
        }

        /// <summary>这件遗物在战斗侧有没有活干（没有就是纯开局型）。</summary>
        public bool HasCombatSide
        {
            get
            {
                return CombatHooks != null || DamageHooks != null
                       || TurnEndHooks != null || CombatEndHooks != null;
            }
        }

        // ——— 工厂的三个安全取用口 ———
        // 返回空数组而不是 null：调用方（CombatLoadout）不必判空，
        // 而"没填"与"填了空"在行为上本来就该一样。

        public ICombatHook[] CreateCombatHooks()
        {
            return CombatHooks != null ? CombatHooks() : EmptyCombatHooks;
        }

        public IDamageHook[] CreateDamageHooks()
        {
            return DamageHooks != null ? DamageHooks() : EmptyDamageHooks;
        }

        public ITurnEndHook[] CreateTurnEndHooks()
        {
            return TurnEndHooks != null ? TurnEndHooks() : EmptyTurnEndHooks;
        }

        public ICombatEndHook[] CreateCombatEndHooks()
        {
            return CombatEndHooks != null ? CombatEndHooks() : EmptyCombatEndHooks;
        }

        public IRunSetupModifier[] SetupOrEmpty
        {
            get { return Setup ?? EmptySetup; }
        }

        private static readonly ICombatHook[] EmptyCombatHooks = new ICombatHook[0];
        private static readonly IDamageHook[] EmptyDamageHooks = new IDamageHook[0];
        private static readonly ITurnEndHook[] EmptyTurnEndHooks = new ITurnEndHook[0];
        private static readonly ICombatEndHook[] EmptyCombatEndHooks = new ICombatEndHook[0];
        private static readonly IRunSetupModifier[] EmptySetup = new IRunSetupModifier[0];
    }

    public interface IRelicCatalog
    {
        bool TryGet(string id, out RelicSpec spec);

        IReadOnlyList<RelicSpec> All { get; }
    }

    /// <summary>
    /// 遗物表。生产环境可以换成 SO/配置表烘出来的实现，本类只是代码内置的那一份。
    ///
    /// 【Add 里做校验，而不是"用的时候再说"】重复 id 是最容易犯又最难查的错：
    /// 两个定义同 id 时，拾取哪一份取决于遍历顺序 —— 玩家看到的效果随机，
    /// 而表里两行都写得很正常。所以在装载时就炸。
    /// </summary>
    public sealed class RelicCatalog : IRelicCatalog
    {
        private readonly Dictionary<string, RelicSpec> _byId = new Dictionary<string, RelicSpec>();
        private readonly List<RelicSpec> _all = new List<RelicSpec>();

        public IReadOnlyList<RelicSpec> All { get { return _all; } }

        public int Count { get { return _all.Count; } }

        public void Add(RelicSpec spec)
        {
            if (spec == null) throw new ArgumentNullException("spec");

            RelicSpec existing;
            if (_byId.TryGetValue(spec.Id, out existing))
            {
                throw new InvalidOperationException(
                    "遗物 id 重复：" + spec.Id + "（已有的显示名 " + existing.DisplayName
                    + "，新的是 " + spec.DisplayName + "）");
            }

            _byId.Add(spec.Id, spec);
            _all.Add(spec);
        }

        public bool TryGet(string id, out RelicSpec spec)
        {
            spec = null;
            if (string.IsNullOrEmpty(id)) return false;
            return _byId.TryGetValue(id, out spec);
        }
    }
}
