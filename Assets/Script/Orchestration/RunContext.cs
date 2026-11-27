// L3 编排层 · 一整局的持久上下文（纯 C#）
//
// 为什么单独一个类而不是塞进一个大 Context：生命周期不同。
//   RunContext    —— 一整局（跨多次战斗、跨多个节点）
//   CombatContext —— 一场战斗（进战斗创建，退出丢弃）
// 混在一起就会出现"战斗结束了但战斗数据还活着"这类幽灵 bug。
//
// 【S4 变更】实现 L1 的 IRunState —— 事件类效果（休息/升级）通过这个接口改局内数据。
// 接口定义在低层、实现在高层，依赖箭头仍然只有"高层 → 低层"一条。

using System;
using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public sealed class RunContext : IRunState
    {
        /// <summary>玩家当前血量（跨战斗保留）。战斗内由 CombatantState 写回。</summary>
        public int PlayerHp { get; set; }

        /// <summary>局内金币（S31）。见 IRunState.Gold 的说明。</summary>
        public int Gold { get; set; }

        /// <summary>
        /// 当前是第几层（act，S31）。**和"排（row）"不是一回事** ——
        /// 一层是个大段，含很多节点，以 boss 收尾；打完 boss 才进下一层。
        /// 目前地图只有一层，所以它恒为 1；金币的层级加成就是挂在这个数上。
        /// </summary>
        public int Act = 1;

        /// <summary>
        /// 这一局是不是黑夜模式（S113）。三态，因为"没记录"和"记录了白天"是两回事：
        ///   -1 = 这份存档没有这个概念（旧档）→ 回落到玩家的全局勾选，行为与从前一致
        ///    0 = 白天
        ///    1 = 黑夜
        ///
        /// 【为什么必须进存档，而不是继续只读 PlayerPrefs】
        /// 黑夜改的不只是画面 —— 它会把非守门排的 × 换成真实内容，**地图结构因此不同**。
        /// 那是"这一局怎么生成"的属性，和种子的地位一样，属于 run。
        /// 只存在全局设置里的后果，用户实测报过：读一个黑夜的档时，如果全局开关恰好是关的，
        /// 这一局就变成白天；反过来也一样 —— 档的模式被"最新一次勾选"顶掉了。
        /// </summary>
        public int NightMode = -1;

        /// <summary>
        /// 收尾这一层的那个节点 id（由内容层装配）。
        ///
        /// 【为什么要装配而不是在核心层写 "node_boss"】层推进的判定必须知道"哪个节点是 boss"，
        /// 但那是个**内容事实**（地图换了、boss 节点改名了，核心层不该跟着改）。
        /// 空字符串 = 还没配，那么永远不会推进层数（比静默乱推进安全）。
        /// </summary>
        public string BossNodeId = string.Empty;

        /// <summary>欠玩家一次"升级哪张牌"的选择（S31）。见 IRunState.PendingUpgrade。</summary>
        public bool PendingUpgrade { get; set; }

        /// <summary>欠玩家一次"删哪张牌"的选择（S31）。</summary>
        public bool PendingRemove { get; set; }

        /// <summary>打赢 boss → 进入下一层。</summary>
        public void AdvanceAct()
        {
            Act++;
        }

        /// <summary>
        /// 每打赢一场给多少金币。**数值属于内容层**，由 GameFlowHost 在开局时从
        /// PrototypeContent 写进来；这里只留一个默认值当兜底（0 = 不发，能立刻看出没装配）。
        /// </summary>
        public int CombatGoldReward = 0;

        /// <summary>
        /// 增减金币。**唯一允许改余额的入口** —— 把"不许为负"这条约束关在一个地方。
        ///
        /// 【为什么负数直接夹住而不是报错】扣钱的地方（商店）本来就会先检查够不够；
        /// 走到这里还是负数，说明某个调用方漏了检查。夹住 + 打一条日志，
        /// 比抛异常炸掉一局要好 —— 但这确实是个"该修调用方"的信号，所以不能静默。
        /// </summary>
        public void GrantGold(int amount)
        {
            Gold += amount;

            if (Gold < 0)
            {
                Gold = 0;
                GoldClampCount++;
            }
        }

        /// <summary>
        /// 金币被夹到 0 的次数（= 有调用方扣钱前没检查够不够）。
        ///
        /// 【为什么是计数而不是打日志】本层**不许碰 UnityEngine** —— HeadlessSim 编译
        /// Orchestration 时根本没有引擎程序集（这条是 `check-static.py` 与 CompileCheck 一起守的）。
        /// 所以这里只把"发生过夹取"变成一个可读的数：无头断言拿它验行为，
        /// 表现层以后想在面板上报红也可以用。
        /// </summary>
        public int GoldClampCount { get; private set; }

        /// <summary>
        /// 玩家血量上限。**派生值** —— 由 <see cref="RecalculateStats"/> 从 Stats 写回，
        /// 不是独立的一份数据。不要在别处给它赋值：两个"上限"一旦不一致，
        /// 表现就是"血条显示 72 但背包说 60"，而两边都觉得自己对。
        /// </summary>
        public int PlayerMaxHp { get; private set; }

        // ——— 遗物与属性（S24）———

        /// <summary>本局持有的遗物 id，**有序 = 获取顺序**（只作稳定排序的输入，不参与规则）。</summary>
        public readonly List<string> Relics = new List<string>();

        /// <summary>
        /// 本局的属性视图（基值 + 开局修正）。读的时候现算，不存结果 —— 见 RunStats 文件头。
        /// </summary>
        public readonly RunStats Stats = new RunStats();

        /// <summary>
        /// 遗物表。**开局设一次**，之后整局只读。
        ///
        /// 【S25 为什么从"每次调用传参"改成"局上存一份"】
        /// S24 时它是 GrantRelic(id, catalog) / RecalculateStats(catalog) 的入参，
        /// 理由是"少一份状态就少一个能不一致的东西"。但宝箱掉落落地之后，
        /// 抽遗物的那一段代码（RelicDrops.Grant）手上只有 IRunState ——
        /// 它拿不到"调用方手边的那张表"，于是只能由局自己持有。
        ///
        /// 顺带的好处是那句"有遗物 id 但没装表"的检查从两处收敛成一处（RecalculateStats）。
        /// </summary>
        public IRelicCatalog RelicCatalog { get; set; }

        /// <summary>每回合能量。**派生自 Stats**，不再是可写的字段。</summary>
        public int EnergyPerTurn { get { return Stats.Get(StatKind.EnergyPerTurn); } }

        /// <summary>
        /// 已经付出的"永久生命上限代价"（S92：诅咒遗物「余烬之心」每打一场 −1）。
        ///
        /// 【为什么是一个数，而不是直接改基值】基值只该由"角色设计值"决定 ——
        /// 读档时 SetBaseStats(60) 会把它重新写回 60，任何对基值的改动都会在这一刻蒸发
        /// （"我明明打到只剩 40 上限了，读档变回 60"）。
        /// 存成一条独立的修正量之后，RecalculateStats 每次都把它叠上去，
        /// 而且它能跟着存档走（RunSnapshot.MaxHpPenalty）。
        /// </summary>
        public int MaxHpPenalty { get; private set; }
        /// <summary>手牌上限。**派生自 Stats**，不再是可写的字段（S24 前它是死字段）。</summary>
        public int HandSize { get { return Stats.Get(StatKind.HandSize); } }

        /// <summary>喂基值（内容层给的设计值）。只该在开局调一次。</summary>
        public void SetBaseStats(int maxHp, int energyPerTurn, int handSize)
        {
            Stats.SetBase(StatKind.MaxHp, maxHp);
            Stats.SetBase(StatKind.EnergyPerTurn, energyPerTurn);
            Stats.SetBase(StatKind.HandSize, handSize);
            PlayerMaxHp = maxHp;
        }

        public bool HasRelic(string relicId)
        {
            if (string.IsNullOrEmpty(relicId)) return false;
            return Relics.Contains(relicId);
        }

        /// <summary>
        /// 重算全部属性：清空修正器 → 把所有**已持有**遗物的开局修正装回去 → 写回上限。
        ///
        /// 【为什么每次都重算，而不是"拾取时直接加上去"】
        /// 因为"移除 / 失效 / 重叠"迟早会出现。直接加上去的写法在这三件事上都要求
        /// "记得减回去"，而漏减不会报错，只会表现为数值慢慢漂。重算则是幂等的：
        /// 同一套遗物算几次都是同一个值。
        /// </summary>
        public void RecalculateStats()
        {
            Stats.ClearModifiers();

            for (int i = 0; i < Relics.Count; i++)
            {
                if (RelicCatalog == null)
                {
                    throw new InvalidOperationException(
                        "局内有遗物 id（" + Relics[i] + "）但没装配遗物表（Run.RelicCatalog）—— 属性只会算成基值");
                }

                RelicSpec spec;
                if (!RelicCatalog.TryGet(Relics[i], out spec))
                {
                    throw new KeyNotFoundException("遗物 id 不在表里：" + Relics[i]);
                }

                IRunSetupModifier[] setup = spec.SetupOrEmpty;
                for (int k = 0; k < setup.Length; k++)
                {
                    if (setup[k] != null) Stats.Add(setup[k]);
                }
            }

            // 【S92】永久代价排在所有遗物修正之后 —— 它就是"最后再减掉的这一块"。
            // 顺序在这里其实唯一：它是加区，和遗物的加区可交换；
            // 但排在乘区之后会让"−1"被某个百分比遗物放大，那不是玩家理解的"少 1 点上限"。
            if (MaxHpPenalty != 0)
            {
                Stats.Add(new StatAddModifier(StatKind.MaxHp, -MaxHpPenalty));
            }

            int maxHp = Stats.Get(StatKind.MaxHp);
            if (maxHp < 1) maxHp = 1;     // 上限不许被削到 0 —— 那等于"一进场就死"
            PlayerMaxHp = maxHp;
        }

        /// <summary>
        /// 永久削掉 <paramref name="amount"/> 点生命上限（S92）。
        ///
        /// 【为什么夹在 1】上限 0 会让"进战斗时把血量设成上限"直接变成死亡。
        /// 诅咒可以很疼，但不能变成一种没有预警的结算死法。
        /// 【为什么同时夹当前血量】上限掉到当前血量以下时，血条会出现一段"高于最大值"的红色，
        /// 下一场战斗开始时又会被夹回去 —— 玩家会看到数字自己变。这里当场夹掉，不留这个窗口。
        /// </summary>
        public void ReduceMaxHp(int amount)
        {
            if (amount <= 0) return;

            int take = amount;
            if (PlayerMaxHp - take < 1) take = PlayerMaxHp - 1;   // 下限 = 1
            if (take <= 0) return;                               // 已经只剩 1 点上限：不再扣

            MaxHpPenalty += take;
            RecalculateStats();
            if (PlayerHp > PlayerMaxHp) PlayerHp = PlayerMaxHp;
        }

        /// <summary>
        /// 读档时**恢复**永久上限代价（S92）。和 ReduceMaxHp 的区别只有一个：
        /// 这里不夹当前血量 —— 血量由快照自己按顺序写，夹两次会让"读档后少 1 点血"。
        /// </summary>
        public void SetMaxHpPenalty(int penalty)
        {
            if (penalty < 0) penalty = 0;
            MaxHpPenalty = penalty;
            RecalculateStats();
        }

        /// <summary>
        /// 获得一件遗物。返回是否真的收下了（重复 id = 不收，返回 false）。
        ///
        /// 【最大生命上限涨了，当前血量也一起涨】否则"捡到 +12 生命上限"唯一的即时效果是
        /// 血条出现一段永远填不满的空白 —— 玩家会读成"这遗物是负面效果"。
        /// 这条规则写在这里而不是各个遗物里，是为了让所有 +上限的遗物行为一致。
        /// </summary>
        public bool GrantRelic(string relicId)
        {
            if (string.IsNullOrEmpty(relicId)) return false;
            if (HasRelic(relicId)) return false;

            int hpBefore = PlayerMaxHp;
            Relics.Add(relicId);
            RecalculateStats();

            int delta = PlayerMaxHp - hpBefore;
            if (delta > 0) PlayerHp += delta;
            if (PlayerHp > PlayerMaxHp) PlayerHp = PlayerMaxHp;
            return true;
        }

        /// <summary>
        /// 回血，**夹到上限**，返回实际回复量（0 = 已经满血）。
        ///
        /// 【为什么单独一个方法】改 PlayerHp 的地方越来越多（遗物、事件、层间恢复），
        /// 每处各写一次 `if (hp > max) hp = max` 就等于有 N 个地方可能忘记夹。
        /// 这里把"不许超过上限"关在一个入口里。
        /// </summary>
        public int Heal(int amount)
        {
            if (amount <= 0) return 0;

            int before = PlayerHp;
            int after = before + amount;
            PlayerHp = after > PlayerMaxHp ? PlayerMaxHp : after;
            return PlayerHp - before;
        }

        /// <summary>玩家牌组（CardSpec.Id 列表）。本轮是固定牌组，不做牌组构建。</summary>
        public readonly List<string> Deck = new List<string>();

        /// <summary>
        /// 已经消耗掉的节点 id（踩过一次就不再触发）。
        ///
        /// 【★ 2026-10-17 起它记的是"排"而不是"一个"】
        /// 玩家在一排里选了一个，另外两个也不该继续拦他 —— 所以消耗一个节点会
        /// **连带把同排的三个都记进来**（见 ResolveNode）。集合里因此会出现
        /// "没被踩过但已消耗"的 id，这是对的：对玩家而言那一排已经用掉了。
        /// </summary>
        public readonly HashSet<string> ResolvedNodes = new HashSet<string>();

        /// <summary>
        /// 节点 id → 同排所有节点 id（含它自己）的映射。由内容层注入，**可以为 null**。
        ///
        /// 【为什么是 Func 而不是让 RunContext 自己去查地图表】
        /// 依赖方向是 Content → Orchestration（NodeRowMath 引用了 NodeLayout），
        /// 反过来引就成了环。所以编排层只声明"我需要一个能查同排的东西"，
        /// 由知道地图的那一头（GameFlowHost.SpawnNodes）在开局时塞进来。
        ///
        /// 【为 null 意味着什么 —— 这是刻意保留的退化】
        /// 没有地图信息（纯逻辑测试、单节点场景）。那时 ResolveNode 只消耗它自己，
        /// 与 S19 之前完全一致。HeadlessSim 里的场景 F / H / J / L 都是直接驱动
        /// CardChoiceModal 与 CombatMode、不走地图触发器，它们**不该**因为加了排规则而改变 ——
        /// 让它们走"没有 RowResolver"这条路，是最省事也最诚实的隔离方式。
        /// </summary>
        public Func<string, IList<string>> RowResolver;

        /// <summary>本局做过多少次卡牌化选择（休息处 / 宝箱 / 问号）。</summary>
        public int ChoicesMade;

        public int Seed;

        /// <summary>
        /// 这一局是谁在走（S102，CharacterIds）。
        ///
        /// 【为什么是本局的状态，而不是全局配置】同一台机器上可以"这局用守誓者、下局用拾荒者"，
        /// 而存档必须记住是哪一局 —— 否则读档会把拾荒者读成守誓者（牌组/血量/池全错）。
        /// 空字符串 = 旧档（那时没有角色概念），按默认角色处理。
        /// </summary>
        public string CharacterId = string.Empty;

        private Rng _rng;

        /// <summary>
        /// 局内随机源（种子化）。
        /// 战斗奖励的候选、将来的地图生成与问号事件都走它 —— 业务代码一律不许直接调 Random。
        ///
        /// 【惰性创建】宿主是"先 new RunContext、后写 Seed"的，所以在构造函数里固化种子会拿到 0，
        /// 于是每次启动都抽到同一组牌。这里等到第一次真正要用时才建。
        /// 【为什么构造要写全限定名】属性名与类型同名（Rng Rng），
        /// 全限定一次就不必纠结这个名字在表达式里指的是谁。
        /// </summary>
        public Rng Rng
        {
            get
            {
                if (_rng == null) _rng = new Yx3d.Logic.Rng(Seed);
                return _rng;
            }
        }

        /// <summary>
        /// 刚打赢一场、奖励还没发出去。
        ///
        /// 【为什么需要这个标志，而不是"战斗结束时立刻推模态"】
        /// 战斗结束那一帧已经在 Commit 里切回探索态，而 **Commit 只认一个请求** ——
        /// 奖励请求必然要等下一帧。这个标志就是那份等待。
        /// 顺带它让 ShouldLockMovement 在那一帧也保持锁住，不会出现"解锁一帧又被锁上"的抖动。
        /// </summary>
        public bool PendingCombatReward;

        /// <summary>本局真正收进牌组的奖励张数（选「略过」不计）。</summary>
        public int RewardsTaken;

        /// <summary>已打了多少场（用来给每场战斗派生不同的洗牌种子，保证可复现）。</summary>
        public int CombatCount;

        /// <summary>
        /// 本局一共**打倒**了多少个敌人（S69，只用于结束界面的统计）。
        ///
        /// 【为什么不从 ResolvedNodes 反推】排里消耗的节点不等于打过的仗：
        /// 事件节点、商店、以及"同排另外两个被连带消耗"都会污染那个数。
        /// 这一条是**事实计数**，只在敌人真的倒下时 +1。
        /// </summary>
        public int EnemiesKilled;

        public bool IsNodeResolved(string nodeId)
        {
            return !string.IsNullOrEmpty(nodeId) && ResolvedNodes.Contains(nodeId);
        }

        /// <summary>
        /// 消耗一个节点 —— **连同它所在的那一整排**。
        ///
        /// 【为什么这是"消耗一个节点"的唯一入口】
        /// 消耗发生在三个地方：踩敌人节点（CombatMode）、点事件节点（CardChoiceModal）、
        /// 触发器确认生效（MapNodeTrigger）。三处各写一遍"顺便把同排标记掉"，
        /// 迟早漏一处 —— 而漏的那处不会报错，只会表现为"那排还剩两个还能踩"。
        /// 所以排规则收在这里，三处都只调这一个方法。
        ///
        /// 【没有 RowResolver 时】退化成只消耗它自己（见 RowResolver 的注释）。
        /// 也就是说：地图不知道，就没有排规则 —— 而不是"排规则乱猜"。
        /// </summary>
        public void ResolveNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return;

            ResolvedNodes.Add(nodeId);

            if (RowResolver == null) return;

            IList<string> row = RowResolver(nodeId);
            if (row == null) return;

            for (int i = 0; i < row.Count; i++)
            {
                if (!string.IsNullOrEmpty(row[i])) ResolvedNodes.Add(row[i]);
            }
        }

        /// <summary>
        /// 战斗结束后把血写回来（这是 L4→L3 唯一需要回写的一块数据）。
        ///
        /// 【只写 Hp，不写 MaxHp】S24 起上限是**派生值**（遗物算出来的）。
        /// 若这里也写，就会在"战斗中途换了遗物"这类情况下出现两个真相 ——
        /// 而它不会报错，只会在下一次重算时被覆盖回来，让人以为是"偶尔不生效"。
        /// </summary>
        public void AbsorbCombatResult(CombatState state)
        {
            if (state == null) return;
            PlayerHp = state.Player.Hp;
        }

        // ——— IRunState ———
        // 显式实现：对外仍暴露 List<string>（调用方要 Add/RemoveAt），
        // 对 L1 只暴露 IList<string>（效果执行器只该替换某一项，不该整表换掉）。

        IList<string> IRunState.Deck { get { return Deck; } }

        // Relics 同理：对外是 List<string>（内容层要按顺序读），
        // 对 L1 只暴露 IList<string>（效果执行器只该看"我有哪些"，不该整表换掉）。
        //
        // Rng / RelicCatalog / GrantRelic 是隐式实现 —— 它们的名字与类型本来就对得上，
        // 再写一遍 == 多一处可能写错的地方。
        IList<string> IRunState.Relics { get { return Relics; } }
    }
}
