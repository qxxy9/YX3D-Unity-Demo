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

        public CardResolver CreateResolver()
        {
            return new CardResolver(_library, _damage, _executors);
        }

        public CombatState Create(EncounterSpec spec, int seed, int energyPerTurn)
        {
            CombatState st = new CombatState(spec, _library, new Rng(seed), energyPerTurn);
            st.SetEnemySpecs(spec.Enemies);
            return st;
        }
    }
}
