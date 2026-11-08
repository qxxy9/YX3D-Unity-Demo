// L1 逻辑层 · 战斗工厂（纯 C#）
//
// 把"一场遭遇的静态定义(EncounterSpec)"变成"一场可打的战斗(CombatState + 结算器)"。
// 依赖全部由构造器注入 —— 方便单测替换 IDamageService / ICardLibrary。

namespace Yx3d.Logic
{
    public sealed class CombatFactory
    {
        private readonly ICardLibrary _library;
        private readonly IDamageService _damage;
        private readonly EffectExecutorRegistry _executors;

        public CombatFactory(ICardLibrary library)
            : this(library, new DamageService())
        {
        }

        public CombatFactory(ICardLibrary library, IDamageService damage)
        {
            _library = library;
            _damage = damage != null ? damage : new DamageService();
            _executors = EffectExecutorRegistry.CreateDefault(_damage);
        }

        public IDamageService Damage { get { return _damage; } }

        public EffectExecutorRegistry Executors { get { return _executors; } }

        /// <summary>
        /// 换一条伤害链重新造一个工厂（**不动本对象**）。
        ///
        /// 【为什么是"造新的"而不是"换掉 _damage 字段"】执行器表在构造时就绑定了同一个
        /// IDamageService（`CreateDefault(_damage)`）。只换字段而不换执行器表，
        /// 卡牌伤害会继续走**旧的**那条链 —— 表现是"遗物只对反伤生效、对出牌不生效"，
        /// 而且不报错。这里用一个新对象把"两者必须同源"变成结构上的必然。
        ///
        /// 【谁在用它】CombatMode.Enter：每场战斗按当前遗物装配一条新链。
        /// </summary>
        public CombatFactory WithDamage(IDamageService damage)
        {
            return new CombatFactory(_library, damage);
        }

        public CardResolver CreateResolver()
        {
            return new CardResolver(_library, _damage, _executors);
        }

        /// <summary>
        /// 造一场战斗。
        /// <paramref name="deckOverride"/> 不为 null 时当玩家牌组 —— 这是"跨战斗的局内牌组"
        /// （RunContext.Deck，休息处「升级」改的就是它）生效的唯一入口。
        /// 不传则退回遭遇自带的牌组（无头测试、临时试一场用）。
        /// <paramref name="handSizeOverride"/> 同理，0 = 用遭遇默认。
        /// <paramref name="maxHpOverride"/> 同理，0 = 用遭遇默认。
        /// </summary>
        public CombatState Create(EncounterSpec spec, int seed, int energyPerTurn,
                                  System.Collections.Generic.IList<string> deckOverride = null,
                                  int handSizeOverride = 0,
                                  int maxHpOverride = 0)
        {
            CombatState st = new CombatState(spec, _library, new Rng(seed), energyPerTurn, _damage,
                                             deckOverride, handSizeOverride, maxHpOverride);
            st.SetEnemySpecs(spec.Enemies);
            return st;
        }
    }
}
