// L3 编排层 · 敌人种类表（纯 C#）
//
// 【它为什么存在】
// 在这之前，"敌人"是**内联写在遭遇里**的：EncounterSpec.Enemies 直接持有 EnemySpec，
// 于是同一个敌人要出现在两场遭遇里，就得把它的血量 / 牌表抄两遍 —— 而两份必然各自漂移。
// 这与卡牌在 S8 之前的状态是**同一个病**：内容被内联，于是不可复用。
//
// 有了这张表之后：**加一种敌人 = 加一条；遭遇只写一串敌人 id**。
// 于是"黏液怪 + 孢子兽"这种多敌遭遇在数据上就是一行 id 序列，不需要新的遭遇类。
//
// 【为什么版式刻意与 ICardLibrary / IEncounterCatalog 一模一样】
// 三张"表"长得一样，换 SO 数据源时一起换，读代码的人不必记三套写法。
//
// 【为什么放在编排层，而不是 L1（Logic）】
// L1 只认 EncounterSpec.Enemies 这个**已经解析好的列表** —— 它根本不需要知道
// "敌人是查表来的"。查表是内容装配的事，所以与 IEncounterCatalog 同级放在这里。
// 好处很实在：本文件加进来，**Logic 层一行没动**（指纹能证明）。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public interface IEnemyCatalog
    {
        bool TryGet(string id, out EnemySpec spec);

        /// <summary>全部敌人种类。供编辑器生成器与调试面板遍历。</summary>
        IEnumerable<EnemySpec> All { get; }
    }

    public sealed class DictionaryEnemyCatalog : IEnemyCatalog
    {
        private readonly Dictionary<string, EnemySpec> _map = new Dictionary<string, EnemySpec>();

        public void Add(EnemySpec spec)
        {
            if (spec == null || string.IsNullOrEmpty(spec.Id)) return;
            _map[spec.Id] = spec;
        }

        public bool TryGet(string id, out EnemySpec spec)
        {
            if (string.IsNullOrEmpty(id))
            {
                spec = null;
                return false;
            }
            return _map.TryGetValue(id, out spec);
        }

        public int Count { get { return _map.Count; } }

        public IEnumerable<EnemySpec> All { get { return _map.Values; } }
    }

    public static class EnemyCatalogExtensions
    {
        /// <summary>
        /// 把一串敌人 id 解析成"遭遇能直接用的列表"。
        /// 查不到的 id 会被**跳过**（不是塞一个空敌人）—— 调用方负责把缺 id 报出来，
        /// 静默丢一个敌人会让玩家面对一场"少了个人"的战斗，极难自查。
        ///
        /// 顺序保持 ids 的顺序 —— 它决定敌人在场上的排列，也决定敌人行动的先后。
        /// </summary>
        public static List<EnemySpec> Resolve(this IEnemyCatalog catalog, IList<string> ids)
        {
            List<EnemySpec> list = new List<EnemySpec>();
            if (ids == null || catalog == null) return list;

            for (int i = 0; i < ids.Count; i++)
            {
                EnemySpec spec;
                if (catalog.TryGet(ids[i], out spec)) list.Add(spec);
            }
            return list;
        }
    }
}
