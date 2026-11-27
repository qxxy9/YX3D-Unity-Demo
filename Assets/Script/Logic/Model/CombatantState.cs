// L1 逻辑层 · 参战者状态（纯 C#）
//
// 不继承 MonoBehaviour —— 这是"无头跑战斗"的前提
// （依据：状态机改造方案评审.md —— 判据是"依赖的对象里没有引擎类型，所以可以 new 出来跑单测"）。

namespace Yx3d.Logic
{
    public sealed class CombatantState
    {
        /// <summary>实例 id 的分隔符：`&lt;种类id&gt;#&lt;序号&gt;`。</summary>
        public const char InstanceIdSeparator = '#';

        /// <summary>
        /// 参战者的**唯一** id。玩家是 "player"；敌人是 `&lt;种类id&gt;#&lt;该种类第几只&gt;`。
        /// 事件、目标选择、血量对齐全部靠它 —— 撞号会造成**静默**的错误（见 SpecId 的说明）。
        /// </summary>
        public readonly string Id;

        /// <summary>
        /// 种类 id（= EnemySpec.Id / EnemyDef.Id）。**只有敌人有**，玩家为 null。
        ///
        /// 【为什么必须与 Id 分开（2026-10-14 修）】
        /// 原先两者是同一个值 —— 于是"两只同种敌人"必然撞号，而且是**静默**地撞：
        ///   · 死亡事件按 id 去重 → 第二只死了不发事件（界面上它不算死）
        ///   · 单体牌按 id 找目标 → 取首个匹配，**点第二只实际打的是第一只**
        ///     （看起来完全成功：掉了血、有事件，只是掉血的是别人）
        ///   · 伤害事件的去重键里带 id → AOE 打两只同种时**第二条事件被吃掉**
        ///     （伤害照扣、事件丢了 ⇒ 逻辑与表现变成两个事实来源）
        /// 而"弱怪池"最典型的配置恰恰就是两只一样的小怪 —— 所以这一刀必须切。
        ///
        /// 敌人牌组靠它反查（CombatState.FindEnemySpec）——
        /// 那也是原先"实例 id == 种类 id"的唯一理由，现在由这个字段名正言顺地承担。
        /// </summary>
        public readonly string SpecId;

        public string DisplayName;
        public readonly bool IsPlayer;

        public int Hp;
        public int MaxHp;

        /// <summary>护甲：受伤时先扣护甲。回合结束清零（由 CombatState 负责）。</summary>
        public int Block;

        // ——— 状态层数 ———
        //
        // 【2026-10-18 起是表驱动，不再是三个字段】
        // 原先这里有 int Strength / Vulnerable / Weak 三个字段，读写各一处 switch，
        // 衰减规则又是 CombatState 里的第四处 if —— 加一种状态要改四个地方，
        // 漏任何一处都不报错（读不到恒为 0 / 施加了没反应 / 永不衰减）。
        // 现在层数存在按 StatusKind 索引的数组里，"这种状态是什么、怎么衰减、
        // 回合开始做什么"全在 StatusCatalog 表里。
        //
        // 【为什么仍用 int[] 而不是 Dictionary】状态读写发生在伤害管线最热的一行上。
        // 下标访问零哈希、零分配；而状态种类是编译期枚举，数组长度固定。
        private readonly int[] _status = new int[StatusCatalog.Count];

        /// <summary>
        /// 延迟伤害的"还没到期"标记（S81）。
        ///
        /// 【为什么需要它】原来的实现是"挂上 → 下一次自己的回合开始就结账"，
        /// 而敌人挂 Deferred 的时机恰好是**敌人回合**，紧跟着就是玩家回合开始 ——
        /// 于是玩家看到的顺序是：boss 说「蓄能」→ 我还没出牌 → 血已经掉了。
        /// 那不是延迟，是即时伤害加了一段说明文字（注释一直写着"玩家有整整一个回合"，
        /// 但代码里从来没有那个回合）。
        ///
        /// 【现在的节奏】挂上时置 true；本人下一次回合开始只把标记清掉、**不扣血**；
        /// 再下一次回合开始才结账。玩家因此真的有一整个可行动回合。
        /// </summary>
        public bool DeferredArmed;

        public CombatantState(string id, string specId, string displayName, bool isPlayer, int maxHp)
        {
            Id = id;
            SpecId = specId;
            DisplayName = displayName;
            IsPlayer = isPlayer;
            MaxHp = maxHp;
            Hp = maxHp;
            Block = 0;
        }

        /// <summary>
        /// 按"种类 id + 该种类在本次遭遇里的第几只"造实例 id。
        /// **格式只定义在这里** —— 谁要拼实例 id 都走这个函数，别各自拼字符串。
        /// </summary>
        public static string MakeInstanceId(string specId, int ordinal)
        {
            return specId + InstanceIdSeparator + ordinal;
        }

        public bool IsDead { get { return Hp <= 0; } }

        public bool IsAlive { get { return Hp > 0; } }

        public void Heal(int amount)
        {
            if (amount <= 0) return;
            Hp += amount;
            if (Hp > MaxHp) Hp = MaxHp;
        }

        /// <summary>
        /// 取层数。**未登记的种类直接抛异常**，不返回 0。
        ///
        /// 【为什么不留"读不到就当 0"的兜底】那正是旧实现的问题形状：
        /// 新状态忘了接进 switch，读出来恒为 0 —— 卡写了、提示弹了、数值不动，
        /// 而日志里一句错都没有。宁可在这里炸。
        /// </summary>
        public int GetStatus(StatusKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= _status.Length)
            {
                throw new System.ArgumentOutOfRangeException(
                    "kind", "未登记的状态种类：" + i + "（表里只有 " + _status.Length + " 种）");
            }
            return _status[i];
        }

        /// <summary>加/减层数。允许负数传入（"力量 -1"这种），但结果钳在 0 —— 负层数会让"有没有这个状态"的判断失真。</summary>
        public void AddStatus(StatusKind kind, int stacks)
        {
            int i = (int)kind;
            if (i < 0 || i >= _status.Length)
            {
                throw new System.ArgumentOutOfRangeException(
                    "kind", "未登记的状态种类：" + i + "（表里只有 " + _status.Length + " 种）");
            }
            if (stacks == 0) return;

            int v = _status[i] + stacks;
            _status[i] = v > 0 ? v : 0;

            // 新挂上（或加码）的延迟伤害要重新走一遍"下回合才到期"。
            if (kind == StatusKind.Deferred && stacks > 0) DeferredArmed = true;
        }

        /// <summary>直接设成某个值（衰减、清零用）。同样钳在 0。</summary>
        public void SetStatus(StatusKind kind, int value)
        {
            int i = (int)kind;
            if (i < 0 || i >= _status.Length)
            {
                throw new System.ArgumentOutOfRangeException(
                    "kind", "未登记的状态种类：" + i + "（表里只有 " + _status.Length + " 种）");
            }
            _status[i] = value > 0 ? value : 0;
        }

        /// <summary>是否有这个状态（层数 > 0）。语义上比"GetStatus(x) > 0"更不容易写反。</summary>
        public bool HasStatus(StatusKind kind)
        {
            return GetStatus(kind) > 0;
        }

        public override string ToString()
        {
            return DisplayName + "(" + Id + ") " + Hp + "/" + MaxHp
                   + (Block > 0 ? " block=" + Block : "");
        }
    }
}
