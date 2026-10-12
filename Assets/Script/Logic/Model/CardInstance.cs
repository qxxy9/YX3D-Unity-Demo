// L1 逻辑层 · 手牌实例（纯 C#）
//
// 每次进战斗，把 CardSpec（静态定义）实例化成 CardInstance（运行时对象）。
// 同名卡必须能区分（升级版 / 被遗物改了费），所以每张实例有一个唯一 Uid。
// 依据：架构设计.md L0 关键约定 —— Def 运行时不可变，临时改费记在 CardInstance，绝不回写 SO。

namespace Yx3d.Logic
{
    public sealed class CardInstance
    {
        /// <summary>本场战斗内唯一。不跨战斗持久化（存档将来用 DefId + Upgraded）。</summary>
        public readonly int Uid;

        /// <summary>指向 CardSpec.Id。运行时只认这个字符串，不认任何 UnityEngine.Object。</summary>
        public readonly string DefId;

        /// <summary>临时改费（遗物 / 状态）。最终费用 = Spec.Cost + CostModifier，钳制到 &gt;= 0。</summary>
        public int CostModifier;

        /// <summary>是否已升级（休息处「升级」卡改这个）。</summary>
        public bool Upgraded;

        public CardInstance(int uid, string defId)
        {
            Uid = uid;
            DefId = defId;
            CostModifier = 0;
            Upgraded = false;
        }

        /// <summary>实际费用（钳制到 0 以上）。</summary>
        public int EffectiveCost(CardSpec spec)
        {
            int c = spec.Cost + CostModifier;
            return c < 0 ? 0 : c;
        }

        public override string ToString()
        {
            return DefId + "#" + Uid + (Upgraded ? "+" : "");
        }
    }
}
