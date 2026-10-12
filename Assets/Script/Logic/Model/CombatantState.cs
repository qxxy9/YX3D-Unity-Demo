// L1 逻辑层 · 参战者状态（纯 C#）
//
// 不继承 MonoBehaviour —— 这是"无头跑战斗"的前提
// （依据：状态机改造方案评审.md —— 判据是"依赖的对象里没有引擎类型，所以可以 new 出来跑单测"）。

namespace Yx3d.Logic
{
    public sealed class CombatantState
    {
        public readonly string Id;
        public string DisplayName;
        public readonly bool IsPlayer;

        public int Hp;
        public int MaxHp;

        /// <summary>护甲：受伤时先扣护甲。回合结束清零（由 CombatState 负责）。</summary>
        public int Block;

        // ——— 状态层数。简化为 int 计数，不做"层数 + 持续回合"双轴 ———
        public int Strength;     // 造成伤害 +N
        public int Vulnerable;   // 受到伤害 ×1.5
        public int Weak;         // 造成伤害 ×0.75

        public CombatantState(string id, string displayName, bool isPlayer, int maxHp)
        {
            Id = id;
            DisplayName = displayName;
            IsPlayer = isPlayer;
            MaxHp = maxHp;
            Hp = maxHp;
            Block = 0;
            Strength = 0;
            Vulnerable = 0;
            Weak = 0;
        }

        public bool IsDead { get { return Hp <= 0; } }

        public bool IsAlive { get { return Hp > 0; } }

        public void Heal(int amount)
        {
            if (amount <= 0) return;
            Hp += amount;
            if (Hp > MaxHp) Hp = MaxHp;
        }

        public int GetStatus(StatusKind kind)
        {
            switch (kind)
            {
                case StatusKind.Strength: return Strength;
                case StatusKind.Vulnerable: return Vulnerable;
                case StatusKind.Weak: return Weak;
                default: return 0;
            }
        }

        public void AddStatus(StatusKind kind, int stacks)
        {
            switch (kind)
            {
                case StatusKind.Strength: Strength += stacks; break;
                case StatusKind.Vulnerable: Vulnerable += stacks; break;
                case StatusKind.Weak: Weak += stacks; break;
            }
        }

        public override string ToString()
        {
            return DisplayName + "(" + Id + ") " + Hp + "/" + MaxHp
                   + (Block > 0 ? " block=" + Block : "");
        }
    }
}
