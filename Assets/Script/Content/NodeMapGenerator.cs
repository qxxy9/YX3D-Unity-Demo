// 内容层 · 每局随机地图生成器（纯 C#）
//
// ————————————————————————————————————————————————————————————————
// 【它随机的是"内容"，不是"位置" —— 这是这次最要紧的一句话】
// ————————————————————————————————————————————————————————————————
// 位置一格都动不了。三并排的间距 1.30、触发半径 0.585、最外偏移 ±1.30 全被
// 走廊净宽 3.90 锁死（见 NodeRowMath 的三条不等式，可行域收成一个点），
// 排距 2.40 又被 boss 的停车位反推（见 PrototypeContent.BuildMapNodes 的注释）。
// 所以"随机地图"在这里的含义是：**每个槽位里装什么**随机 ——
// 敌人 / 事件 / × 三者怎么摆，而"第几排、第几个、在哪儿"是恒定的。
//
// 这不是妥协，而是这套关卡几何的必然结果：位置一旦随机，整排的触发圆就可能重叠，
// 而重叠的后果不是"两个都触发"，是**其中一个永久哑掉**（同帧只认一个请求）。
// 与其让生成器去证明"随机坐标也安全"，不如把坐标固定、只随机内容 ——
// 那时几何是**常量**，可以一次性验完，永远不用再验。
//
// ————————————————————————————————————————————————————————————————
// 【和既有手写表的关系】
// ————————————————————————————————————————————————————————————————
//   PrototypeContent.BuildMapNodes()  —— 手写的教学关：固定、可读、每排都有设计意图。
//   NodeMapGenerator.Build(seed)       —— 每局随机：位置同上，内容按层加权抽。
// 两者必须**过同一套校验**（NodeLayout.Check / NodeRowMath.Measure）。
// 无头断言（场景 S）盯手写表，场景 T 盯生成器（跑 500 个种子，每次都必须过）。
//
// ————————————————————————————————————————————————————————————————
// 【为什么失败了要重抽，而不是"修一修"】
// ————————————————————————————————————————————————————————————————
// 生成失败只有一种可能：内容违反了一条规则（比如某排被抽成三个敌人，
// 没有"今天可以不打"的出口）。此时**重抽**是诚实的做法；
// "就地补一个事件进去"看起来更省事，但它会让"生成器输出"和"生成器声称的规则"
// 悄悄分叉 —— 而那正是本工程反复踩的那类坑（校验过了，跑起来不是那么回事）。
// 所以：生成 → 校验 → 不过就换种子重来，重抽 64 次还不过就直接抛异常。
// ————————————————————————————————————————————————————————————————

using System.Collections.Generic;
using Yx3d.Logic;
using Yx3d.Orchestration;

namespace Yx3d.Content
{
    /// <summary>
    /// 一次生成的记录（给日志与断言用）。**不参与玩法**，只回答"这一局是怎么来的"。
    /// 出了怪事第一件事就是看它：种子、重抽了几次、几张 ×、几个敌人节点。
    /// </summary>
    public sealed class NodeMapPlan
    {
        /// <summary>实际使用的种子（重抽时 != 输入种子）。</summary>
        public int Seed;

        /// <summary>重抽了几次才通过校验（1 = 一次就过）。</summary>
        public int Attempts;

        /// <summary>带 × 的普通排数。</summary>
        public int BlockedRows;

        /// <summary>事件节点数 / 敌人节点数（不含守门排的 boss）。</summary>
        public int EventNodes;
        public int EnemyNodes;

        /// <summary>精英节点数（S61）。设计上是 0 或 1 —— 一局只放一个。</summary>
        public int EliteNodes;

        /// <summary>休息处（唯一能回血的节点类型）在图上的数量。</summary>
        public int RestSites;

        public override string ToString()
        {
            return "seed=" + Seed + " 重抽 " + Attempts + " 次 · 事件 " + EventNodes
                   + " / 敌人 " + EnemyNodes + " / 精英 " + EliteNodes + " / × 排 " + BlockedRows
                   + " / 休息处 " + RestSites;
        }
    }

    /// <summary>
    /// 每局随机地图。**位置恒定、内容随机**（理由见文件头）。
    ///
    /// 加一种"层"或改一次排数，只需动这里的三个常量；但**改完必须重跑 verify.sh** ——
    /// 排距与 z 是全工程共用的（场地视线锥、boss 停车位都按它算过）。
    /// </summary>
    public static class NodeMapGenerator
    {
        // ————————————————————————————————————————————————
        //  几何（唯一真源。手写教学关也引这几个数）
        // ————————————————————————————————————————————————

        /// <summary>排数：8 轮 + 1 轮守门。</summary>
        public const int Rows = 9;

        /// <summary>每排槽位数（三并排）。</summary>
        public const int Slots = 3;

        /// <summary>排距（米）。2.40 不是审美，见 PrototypeContent.BuildMapNodes 的四条约束。</summary>
        public const double RowPitch = 2.40;

        /// <summary>第一排的 z（相对出生点）。</summary>
        public const double FirstRowZ = 3.00;

        /// <summary>守门排（boss 排）的行号，从 1 数。</summary>
        public const int GateRow = Rows;

        /// <summary>
        /// 三个槽位的 x。写死成常量而不是"由间距算出来"：
        /// 三并排的可行域在 1.30 处收成一个点（NodeRowMath.SpacingFor），
        /// 算一遍只会得到同一个数，却多一处可能漂移的地方。
        /// </summary>
        public static readonly float[] SlotX = { -1.30f, 0f, 1.30f };

        /// <summary>第 <paramref name="row"/> 排的 z（从 1 数）。用 double 算再转 float，避免 19.800001 这类尾巴。</summary>
        public static float RowZ(int row)
        {
            return (float)(FirstRowZ + RowPitch * (row - 1));
        }

        /// <summary>槽位序号 → 节点 id 后缀字母（l / c / r）。</summary>
        public static char SlotLetter(int slot)
        {
            return slot == 0 ? 'l' : (slot == 1 ? 'c' : 'r');
        }

        // ————————————————————————————————————————————————
        //  内容权重
        // ————————————————————————————————————————————————
        //
        // 【为什么用"同一个 id 在数组里出现几次"表达权重】
        // 因为这样只有**一处真源**：数组本身就是权重表，加一份权重字典就有两张表，
        // 改了一张忘了另一张，抽出来的分布和文档写的对不上 —— 而且不会报错。
        //
        // 【越往下越硬】第 1 层多数是单敌（教玩家怎么打），第 2 层开始双敌，
        // 第 3 层出现同种双敌（当作小 boss）。这是**难度曲线**，不是随机性本身。

        private static readonly string[][] EnemiesByFloor =
        {
            // 第 1 层：多数是单挑（含新敌人裂爪的单只教学局）
            new[] { EncounterIds.Slime, EncounterIds.Slime, EncounterIds.Crawler, EncounterIds.Slime, EncounterIds.Pack, "spore_solo" },
            // 第 2 层：开始出双敌，祭司组合第一次登场
            new[] { EncounterIds.Slime, EncounterIds.Crawler, EncounterIds.Pack, EncounterIds.Pack, EncounterIds.PriestPack, "corrosion_pair", "curse_duo", "thorn_solo" },
            // 第 3 层：双敌为主，三种"硬"组合轮换
            new[] { EncounterIds.Pack, EncounterIds.CrawlerPair, EncounterIds.PriestPack, EncounterIds.SlimePair, "bloater_pair", "thorn_pair", "bulwark_hold" },
        };

        /// <summary>
        /// 第 2 层的普通敌人池（S85）。
        ///
        /// 【为什么不再复用 EnemiesByFloor】那张表是按**排段**分的（1~3 / 4~6 / 7~9），
        /// 而第 2 层只有 6 排 —— 无论怎么偏移，玩家遇到的都是"第一层后段的脸"。
        /// 层与层之间最直观的差别是**这张脸换没换**，不是数值高了几点。
        ///
        /// 【S87：这里只放第二层专属的敌人】用户明确要求"一层的敌人不要出现在二层"。
        /// 所以这张表里**没有任何 EnemiesByFloor 里的遭遇** —— 全部由 S85/S87 的六只新怪
        /// （侍从 / 巨口 / 爬行者 / 司炉）组合而成。要加新怪，只往这里加。
        ///
        /// 重复项 = 权重：组合遭遇各两份，单只各一份（单只是教学，不该和组合一样常见）。
        /// </summary>
        public static readonly string[] Act2Enemies =
        {
            EncounterIds.AcolyteSolo,
            EncounterIds.AcolytePair, EncounterIds.AcolytePair,
            EncounterIds.MawPair, EncounterIds.MawPair,
            EncounterIds.CrawlerPack, EncounterIds.CrawlerPack,
            EncounterIds.Stoker,
            EncounterIds.StokerPack, EncounterIds.StokerPack,

            // ——— S114：第二批（诵者 / 焦壳兽）———
            //
            // 【为什么现在必须加】第 2 层只有 6 排，原来池里 9 项 —— 每局抽 6 次，
            // 重复几乎必然（实测常出现"两场同样的巨口双杀"）。加到 15 项之后，
            // 6 次抽取里出现重复的概率降到大概一半，而"每层只有 4 种脸"的观感也换掉了。
            //
            // 权重沿用同一条规则：组合两份、单只一份（单只是教学局，不该和组合一样常见）。
            EncounterIds.ChanterSolo,
            EncounterIds.ChanterMaw, EncounterIds.ChanterMaw,
            EncounterIds.ShellSolo,
            EncounterIds.ShellChanter, EncounterIds.ShellChanter,
        };

        /// <summary>
        /// 精英战的池子（S61）。**每局只放一个**，从这里面抽。
        ///
        /// 【为什么只有一层表，不像普通敌人那样按层分】
        /// 精英的"难"不靠数量和层数堆 —— 一局就一场，它要的是**记得住**：
        /// 一场血厚、招式有名字的仗，比三场换皮仗更有存在感。
        /// 以后池子变大，直接往这个数组里加 id 即可（抽取规则不用改）。
        /// </summary>
        private static readonly string[] EliteEncounters =
        {
            EncounterIds.EliteBonebreaker,
            EncounterIds.EliteVigil,
        };

        /// <summary>
        /// 第 2 层的精英池（S88）。
        ///
        /// 【为什么必须分开】原来的做法是"每局一个精英，从两个第一层精英里抽"，
        /// 于是第二层也会出现断骨者 / 守夜骑士 —— 和"一层的敌人不许进二层"直接冲突。
        /// 现在第二层只有这一场：三敌同场（侍从 + 巨口 + 爬行者，104 血）。
        ///
        /// 它比第一层精英硬得多（初始牌组实测 0/8 vs 8/8），所以不需要再叠数值。
        /// </summary>
        private static readonly string[] EliteEncountersAct2 =
        {
            EncounterIds.EliteAshTrio,
        };

        private static readonly string[][] EventsByFloor =
        {
            // 第 1 层多一个休息处：开局那几百米最容易掉血
            new[]
            {
                EventNodeIds.RestSite, EventNodeIds.Chest, EventNodeIds.Shrine,
                EventNodeIds.CorpsePile, EventNodeIds.RestSite,
            },
            // 第 2 层（S114）：加两个专属事件之后，用**两个**休息处把"回血点的密度"拉回原来那档。
            // 池子从 4 项变 7 项，如果休息处还是 1 个，它就从 1/4 掉到 1/7 ——
            // 玩家的体感会是"第二层明显更缺恢复"，而那不是我想要的"加内容"。
            new[]
            {
                EventNodeIds.RestSite, EventNodeIds.RestSite, EventNodeIds.Chest,
                EventNodeIds.Shrine, EventNodeIds.CorpsePile,
                EventNodeIds.ForgeMouth, EventNodeIds.SlagScale,
            },
            new[]
            {
                EventNodeIds.RestSite, EventNodeIds.Chest, EventNodeIds.Shrine,
                EventNodeIds.Shrine, EventNodeIds.CorpsePile,
            },
        };

        /// <summary>普通排出现一个 × 的概率（百分数）。8 排 × 55% ≈ 4.4 个 ×，与手写关的 5 个相当。</summary>
        private const int BlockedRowPercent = 55;

        /// <summary>一个空槽位抽成事件（而不是敌人）的概率。要配合"每排至少一个事件"的兜底看。</summary>
        private const int EventSlotPercent = 40;

        /// <summary>
        /// 8 个普通排里，有几排"可以不打"（S72）。
        ///
        /// 【为什么要这个配额】在此之前**每一排**都保证至少一个非战斗出口，
        /// 而玩家是在走廊里走的：于是"一局一场仗都不打"是可行的，而且更划算
        /// （实测一局拿到 5 件遗物、战斗 1 场）。可绕成了**无限资源**。
        ///
        /// 现在可绕是**有限配额**：8 排里只有 5 排有出口，其余 3 排三个槽全是敌人
        /// （最多一个 ×），必须打一场才能过。加上守门排的 boss，一局 **4 场**战斗起。
        ///
        /// 【为什么从 4 调回 5（S76）】商店（每层 2 个）也是"借事件节点的位"实现的，
        /// 4 个出口被借走 2 个之后**只剩 2 个事件**（用户反馈"这轮没看到事件节点"）。
        /// 5 个出口扣掉 2 个商店还剩 3 个真事件（其中一个是休息处）。
        /// 代价是必打的排从 4 降到 3 —— 一局 4 场，仍在"4~5 场"这个区间里。
        ///
        /// 【为什么不设成 0】完全不给出口就退回"每排都是必答题"（那条规则当初是用户定的）。
        /// 留 3 排是保留"这一排我今天不想打"的自由，同时把它变成稀缺资源。
        /// </summary>
        public const int SkippableRows = 5;

        /// <summary>重抽上限。到了就抛 —— 静默返回一张不合规的表比崩掉危险得多。</summary>
        public const int MaxAttempts = 64;

        // ————————————————————————————————————————————————
        //  入口
        // ————————————————————————————————————————————————

        /// <summary>按种子生成一张地图。同一 seed 必然得到同一张（可复现）。</summary>
        public static List<MapNodeSpec> Build(int seed)
        {
            return Build(seed, null);
        }

        /// <summary>
        /// 按种子生成一张地图，并把过程写进 <paramref name="plan"/>（可为 null）。
        ///
        /// 【校验是"生成的一部分"，不是"调用方的事"】
        /// 生成器自己跑 NodeLayout.Check：过了才交出去。
        /// 让调用方去验，就等于允许"有人忘了验" —— 而忘了的后果是玩家卡在关里。
        /// </summary>
        public static List<MapNodeSpec> Build(int seed, NodeMapPlan plan)
        {
            return Build(seed, plan, Rows, SkippableRows, 1);
        }

        /// <summary>
        /// 按指定排数与可绕配额生成（S79）。
        ///
        /// 【为什么需要这个重载】第二层要放进交叉口后面那条直道 —— 那条只有十几米，
        /// 装不下第一层的 9 排（9 × 2.40 = 21.6 m），所以第二层用 6 排。
        /// 排数一变，"守门排 = 第几排""可绕配额分几排"都必须跟着变，
        /// 不能继续读常量 —— 否则第二层会出现"3 排里 5 排可绕"这种自相矛盾的配额。
        /// </summary>
        /// <param name="act">
        /// 第几层（1 起）。**只影响敌人池的档位** —— 见 PickEnemy 的说明。
        /// </param>
        public static List<MapNodeSpec> Build(int seed, NodeMapPlan plan, int rows, int skippable, int act = 1)
        {
            NodeLayoutCheck last = null;
            List<MapNodeSpec> lastNodes = null;

            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                // 第一次就用原种子（"输入 seed ⇒ 这张图"是直接可查的）；
                // 之后每次挪一个与 2 的幂无关的步长，避免周期性子序列。
                int s = attempt == 1 ? seed : seed + (attempt - 1) * 7919;

                List<MapNodeSpec> nodes = BuildOnce(s, rows, skippable, act);
                NodeLayoutCheck check = NodeLayout.Check(nodes);

                if (check.Ok)
                {
                    if (plan != null) FillPlan(plan, s, attempt, nodes);
                    return nodes;
                }

                last = check;
                lastNodes = nodes;
            }

            // 走到这里说明"这套规则在这套几何下抽不出来" —— 那是设计问题，不是运气问题。
            // 直接抛，别返回一张坏表。
            throw new System.InvalidOperationException(
                "地图生成失败：重抽 " + MaxAttempts + " 次仍不合规。最后一次的问题：\n"
                + (lastNodes != null ? NodeLayout.Report(lastNodes) : "（无）")
                + "\n最后一次体检：MinPairMargin=" + (last != null ? last.MinPairMargin.ToString("0.000") : "?")
                + " RowProblems=" + (last != null ? last.RowProblems : -1)
                + " GateRows=" + (last != null ? last.GateRows : -1));
        }

        // ————————————————————————————————————————————————
        //  生成一张（不校验）
        // ————————————————————————————————————————————————

        private static List<MapNodeSpec> BuildOnce(int seed, int rows, int skippable, int act)
        {
            Rng rng = new Rng(seed);
            List<MapNodeSpec> nodes = new List<MapNodeSpec>();

            // 【本局已经安排过几场遭遇】只为敌人去重 / 摊匀服务
            // （事件那边是"一排内不重复"，见 PickEvent）。
            // 跨整局累积；池子用尽后不是随便重复，而是挑出现次数最少的（见 PickEnemy）。
            Dictionary<string, int> usedEncounters = new Dictionary<string, int>();

            // 先决定"哪几排可以不打"。整局一次，之后每排只看自己被分到哪一类。
            bool[] canSkip = ChooseSkippableRows(rng, rows, skippable);

            for (int row = 1; row <= rows; row++)
            {
                float z = RowZ(row);

                // ——— 守门排：固定「× / boss / ×」，不参与随机 ———
                // 它本来就不是"一个槽位"，而是**一扇门**：两块挡板把左右封死，
                // 中间只剩 0.95 m 让玩家走进去（见 PrototypeContent.BuildMapNodes）。
                // 随机化它等于随机化"boss 打不打得到"，那是玩法不是内容。
                if (row == rows)     // 最后一排 = 守门排
                {
                    nodes.Add(MapNodeSpec.Blocked(NodeIds.At(row, 'l'), SlotX[0], z));
                    // 掉落与固定地图同一个口径：守门战给一件遗物（S25）。两处地图都写死同一个值，
                    // 是因为"boss 掉遗物"是设计决定，不该跟着每局随机。
                    // S61：种类是 Boss（不是 Enemy）—— 它有自己的立牌与体型。
                    nodes.Add(MapNodeSpec.Boss(NodeIds.Boss, SlotX[1], z, EncounterIds.BossWarden, 1));
                    nodes.Add(MapNodeSpec.Blocked(NodeIds.At(row, 'r'), SlotX[2], z));
                    continue;
                }

                // 【S84 → S85】S84 靠"排段偏移"让第 2 层用到更硬的池，但那仍然是第一层的脸。
                // S85 起第 2 层有专属池（Act2Enemies），排段只对第 1 层有意义了。
                int floor = FloorOf(row);

                // 这一排要不要放一个 ×？放的话掰在哪一格。
                // 【最多一个】这是用户定的规则，也是"一排不能被堵死"的底线。
                int blockedSlot = rng.NextInt(100) < BlockedRowPercent ? rng.NextInt(Slots) : -1;

                MapNodeSpec[] rowSpecs = new MapNodeSpec[Slots];
                List<string> usedEvents = new List<string>();

                for (int slot = 0; slot < Slots; slot++)
                {
                    string id = NodeIds.At(row, SlotLetter(slot));
                    float x = SlotX[slot];

                    if (slot == blockedSlot)
                    {
                        rowSpecs[slot] = MapNodeSpec.Blocked(id, x, z);
                        continue;
                    }

                    // 不在可绕名单里的排：一个事件都不放 —— 这一排必须打过去。
                    bool isEvent = canSkip[row] && rng.NextInt(100) < EventSlotPercent;
                    if (isEvent)
                    {
                        string def = PickEvent(rng, floor, usedEvents);
                        usedEvents.Add(def);
                        rowSpecs[slot] = MapNodeSpec.Event(id, x, z, def);
                    }
                    else
                    {
                        rowSpecs[slot] = MapNodeSpec.Enemy(id, x, z, PickEnemy(rng, floor, act, usedEncounters));
                    }
                }

                // 【只有"可绕排"才需要那个出口】不可绕的排本来就该全是敌人，
                // 再补一个事件进去，这一排就又白送了。
                if (canSkip[row]) EnsureEventInRow(rowSpecs, rng, floor, usedEvents);

                for (int slot = 0; slot < Slots; slot++) nodes.Add(rowSpecs[slot]);
            }

            PlaceElite(nodes, rng, act);
            EnsureRestSite(nodes, rng);
            PlaceCurseEvent(nodes, rng, seed, act);
            return nodes;
        }

        /// <summary>
        /// 每排必须留一个"今天可以不打"的出口（手写关的同一规则）。
        ///
        /// 【为什么是硬规则而不是加权】整条走廊的每一排都是"必答题"（中间那条缝 0.13 m，
        /// 走不过去）。如果某一排三个都是敌人，玩家就**只能挨一场打**才能往下走 ——
        /// 那不是难度，是没收选项。休息处/宝箱/问号至少给一条绕开战斗的路。
        /// </summary>
        /// <summary>
        /// 挑出本局"可以不打"的那几排（S72）。**用同一条 rng 洗牌**，所以同一个种子结果相同 ——
        /// 存档恢复、无头测试、玩家重开都能复现同一张地图。
        /// </summary>
        /// <summary>
        /// 黑夜模式：把非守门排的 × 换成真实内容（S112）。
        ///
        /// 【为什么要做这件事】夜里节点外观统一，玩家看不出"这格是死的"。
        /// 于是那块挡路的碑只剩一个作用：撞上去把人挡回来 —— 体验上像走到了 bug 里。
        /// 换成一个真节点之后，那一排变成"三选一"：玩家仍然不能空手穿过去（同排消耗），
        /// 但走过去会得到内容，而不是一堵沉默的墙。
        ///
        /// 【为什么不动生成器】生成器输出的 × 是**结构**（每排最多几个可走）。
        /// 它算完就交给表现层，这里只是把"没有内容"的格子填上内容，
        /// 排数、间距、可绕配额一个都不变 —— 所以 NodeMapGenerator 的断言、
        /// NodeLayout 的校验、核心层指纹全部不受影响。
        ///
        /// 【为什么守门排例外】那一排固定「× / boss / ×」。填了内容就能绕过 boss
        /// 直接走到层底，整层的终点形同虚设。
        ///
        /// 【为什么不给火堆】用户明确"除火堆外"。火堆是夜里唯一的导航锚点，
        /// 随机撒会把"跟着光走"这条线索冲淡。
        /// </summary>
        public static void FillBlockedAsContent(List<MapNodeSpec> nodes, int seed, int act,
                                                out int enemies, out int events, out int elites)
        {
            enemies = 0;
            events = 0;
            elites = 0;
            if (nodes == null) return;

            float guardZ = float.NaN;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Kind == MapNodeKind.Boss) { guardZ = nodes[i].OffsetZ; break; }
            }

            Rng rng = new Rng(seed);

            // 第 2 层用专属敌人表（S85/S87：一层敌人不许进二层）；
            // 第 1 层用 EnemiesByFloor[0]（单敌为主），第 3 层用最后一张（双敌为主）。
            int enemyFloor = act >= 2 ? -1 : 0;

            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec spec = nodes[i];
                if (spec.Kind != MapNodeKind.Blocked) continue;
                if (!float.IsNaN(guardZ) && System.Math.Abs(spec.OffsetZ - guardZ) < 0.01f) continue;

                int roll = rng.NextInt(100);

                if (roll < 62)
                {
                    string[] table = enemyFloor < 0 ? Act2Enemies : EnemiesByFloor[enemyFloor];
                    spec.Kind = MapNodeKind.Enemy;
                    spec.EncounterId = table[rng.NextInt(table.Length)];
                    spec.EventDefId = null;
                    enemies++;
                }
                else if (roll < 94)
                {
                    string[] table = EventsByFloor[System.Math.Min(act - 1, EventsByFloor.Length - 1)];

                    List<string> pool = new List<string>();
                    for (int k = 0; k < table.Length; k++)
                    {
                        if (table[k] == EventNodeIds.RestSite) continue;   // 除火堆外
                        pool.Add(table[k]);
                    }
                    if (pool.Count == 0) pool.Add(EventNodeIds.Chest);

                    spec.Kind = MapNodeKind.Event;
                    spec.EventDefId = pool[rng.NextInt(pool.Count)];
                    spec.EncounterId = null;
                    events++;
                }
                else
                {
                    string[] table = act >= 2 ? EliteEncountersAct2 : EliteEncounters;
                    spec.Kind = MapNodeKind.Elite;
                    spec.EncounterId = table[rng.NextInt(table.Length)];
                    spec.EventDefId = null;
                    spec.RewardRelicCount = 1;
                    elites++;
                }
            }
        }

        private static bool[] ChooseSkippableRows(Rng rng, int rows, int skippable)
        {
            bool[] can = new bool[rows + 1];

            List<int> pool = new List<int>();
            for (int r = 1; r < rows; r++) pool.Add(r);      // 守门排不参与

            rng.Shuffle(pool);

            // 配额不能超过普通排总数（否则第二层 2 个普通排会"全可绕"）
            int want = skippable < pool.Count ? skippable : pool.Count;
            for (int i = 0; i < want; i++) can[pool[i]] = true;

            return can;
        }

        private static void EnsureEventInRow(MapNodeSpec[] rowSpecs, Rng rng, int floor, List<string> usedEvents)
        {
            for (int i = 0; i < rowSpecs.Length; i++)
            {
                if (rowSpecs[i] != null && rowSpecs[i].Kind == MapNodeKind.Event) return;
            }

            // 三个都是敌人 ⇒ 随便挑一个活着的槽改成事件。
            int pick = rng.NextInt(rowSpecs.Length);
            for (int shift = 0; shift < rowSpecs.Length; shift++)
            {
                int idx = (pick + shift) % rowSpecs.Length;
                if (rowSpecs[idx].Kind == MapNodeKind.Blocked) continue;

                string def = PickEvent(rng, floor, usedEvents);
                usedEvents.Add(def);
                MakeEvent(rowSpecs[idx], def);
                return;
            }
        }

        /// <summary>
        /// 全图至少一个休息处。
        ///
        /// 【为什么单独钉这一条】事件池有三个（休息 / 宝箱 / 问号），16 个事件节点里
        /// 一个休息处都没有的概率很低，但**不是零**。而"整局没有回血点"会让 boss 战
        /// 直接不可完成 —— 这种低概率的致命局，玩家只会记得"这游戏有时候没法打"。
        /// 与其事后归因，不如现在就把这条写死。
        /// </summary>
        private static void EnsureRestSite(List<MapNodeSpec> nodes, Rng rng)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Kind == MapNodeKind.Event && nodes[i].EventDefId == EventNodeIds.RestSite) return;
            }

            List<int> eventIdx = new List<int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Kind == MapNodeKind.Event) eventIdx.Add(i);
            }

            if (eventIdx.Count == 0) return;   // 理论上不可能（每排都保证有事件），保底不抛
            MakeEvent(nodes[eventIdx[rng.NextInt(eventIdx.Count)]], EventNodeIds.RestSite);
        }

        /// <summary>
        /// 三件诅咒遗物各自的遭遇（S93）。**不进事件池**，由 PlaceCurseEvent 单独安排。
        /// </summary>
        private static readonly string[] CurseEvents =
        {
            EventNodeIds.BloodPact, EventNodeIds.EmberHeart, EventNodeIds.BoneBelt,
        };

        /// <summary>
        /// 每层放**恰好一个**诅咒遗物事件（S93）。
        ///
        /// 【为什么不丢进事件池】三个事件各占一份权重的话，问号节点会被它们占掉近一半 ——
        /// 而它们卖的是"长期账"，一局遇到一次刚刚好，遇到三次就成了骚扰。
        /// 更关键的是**随机性放在"遇到哪一个"上**：每层必有其一，但病人不知道是哪一个，
        /// 于是三个事件的文案都有机会被读到，而不是每个都稀到没人见过。
        ///
        /// 【借位而不是新插】同 PlaceElite：位置/间距/可达性/排内出口全是算好的。
        /// 【不许动休息处】那是全图唯一的回血点，见 PlaceShopNodes 的注释。
        /// 【中后段优先】前几排是教学，代价这么重的东西放在开局只是劝退。
        /// </summary>
        private static void PlaceCurseEvent(List<MapNodeSpec> nodes, Rng rng, int seed, int act)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] == null || nodes[i].Kind != MapNodeKind.Event) continue;
                for (int k = 0; k < CurseEvents.Length; k++)
                {
                    if (nodes[i].EventDefId == CurseEvents[k]) return;   // 已经有了（手写关 / 重抽）
                }
            }

            List<int> late = new List<int>();
            List<int> any = new List<int>();

            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec n = nodes[i];
                if (n == null || n.Kind != MapNodeKind.Event) continue;
                if (n.EventDefId == EventNodeIds.RestSite) continue;      // 不许顶掉唯一回血点

                any.Add(i);
                if (i / Slots >= 3) late.Add(i);                          // 第 4 排起算"中后段"
            }

            List<int> pool = late.Count > 0 ? late : any;
            if (pool.Count == 0) return;    // 理论上不可能（每排至少一个事件），保底不抛

            // 【S133 修：种类不能再用 rng 选】
            // 原先两层各自 rng.NextInt(3)，互不知道对方选了哪件 ——
            // 实测 200 局里 62 局（31%）两层撞同一件，第二层那个事件就成了
            // "点什么都拿不了"（GrantRelic 拒绝）。
            //
            // 改法：种类由 (seed, act) 确定性映射，act 每加 1 就轮转一位 ——
            //   第 1 层 idx = seed % 3
            //   第 2 层 idx = (seed % 3 + 1) % 3   ← 必然不同
            // 位置仍然用 rng 挑（那是每层独立的，不需要跨层协调）。
            //
            // 【为什么不用"记住上一层选了哪件"】Build 必须是 (seed, act) 的纯函数 ——
            // 存档恢复、无头测试都靠"同一个种子给同一张图"。引入跨层运行状态会破坏这一点，
            // 而且单独重建第 2 层就复现不出原图了。
            int baseIdx = seed % CurseEvents.Length;
            if (baseIdx < 0) baseIdx += CurseEvents.Length;
            int pick = (baseIdx + (act - 1)) % CurseEvents.Length;

            MakeEvent(nodes[pool[rng.NextInt(pool.Count)]], CurseEvents[pick]);
        }

        /// <summary>
        /// 全图放**恰好一个**精英节点（S61）。
        ///
        /// 【为什么从敌人节点里借位，而不是新插一个】
        /// 同 PlaceShopNodes：位置、间距、可达性、排内"至少一个事件"全部是生成器算好的，
        /// 凭空插一个要走完整套校验。借位只改 Kind + EncounterId，几何一个像素都不动 ——
        /// 而且"这一排你已经可以不打了"这条出口规则也自动保住（精英不会顶掉事件）。
        ///
        /// 【为什么优先第 2/3 层】第 1 层的前几排是教学（单只、看得清招式），
        /// 精英塞进那里等于开局劝退。只有第 2/3 层**一个敌人节点都没有**时
        /// （概率约 1/4 万）才退回第 1 层 —— 那种图本来也没什么仗可打。
        /// </summary>
        private static void PlaceElite(List<MapNodeSpec> nodes, Rng rng, int act)
        {
            List<int> late = new List<int>();
            List<int> any = new List<int>();

            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec n = nodes[i];
                if (n.Kind != MapNodeKind.Enemy) continue;

                int row = RowOfId(n.Id);
                if (row < 1 || row > nodes.Count / Slots) continue;

                any.Add(i);
                if (FloorOf(row) >= 1) late.Add(i);
            }

            List<int> pool = late.Count > 0 ? late : any;
            if (pool.Count == 0) return;

            MapNodeSpec spec = nodes[pool[rng.NextInt(pool.Count)]];
            spec.Kind = MapNodeKind.Elite;
            string[] eliteTable = act >= 2 ? EliteEncountersAct2 : EliteEncounters;
            spec.EncounterId = eliteTable[rng.NextInt(eliteTable.Length)];
            spec.RewardRelicCount = 1;   // 精英的回报：一件遗物（金币档位由 GoldFor 按 id 取）
        }

        // ————————————————————————————————————————————————
        //  抽取与改写
        // ————————————————————————————————————————————————

        private static int FloorOf(int row)
        {
            // 1~3 第 1 层，4~6 第 2 层，7~8 第 3 层（第 3 层只有两轮 + 一 Gate）
            if (row <= 3) return 0;
            if (row <= 6) return 1;
            return 2;
        }

        /// <summary>
        /// 调试开关（S44）：非空时**所有敌人节点都用这一场遭遇**。
        ///
        /// 【为什么需要】遭遇是从池子里按权重随机抽的，新加的敌人经常一局都抽不到
        /// （第 2 层 8 条里占 1 条，一局就 2~3 个敌人节点）。想验一个敌人，
        /// 靠重开碰运气要试很多次 —— 这个开关让"验某个敌人"变成一次确定的重开。
        /// 设为 null/空 = 正常随机。表现层启动时从 MarkerStyle 覆盖它。
        /// </summary>
        public static string ForceEncounterId;

        /// <summary>
        /// 抽一场遭遇。
        ///
        /// 【权重 = 数组里出现几次】第 1 层 Slime 写 3 次 ⇒ 60% 概率先抽到它。
        /// 这是有意的（前几排以简单敌人为主），但也正是"怎么老是你"的来源 ——
        /// 不是出错率高，是这张表就是这么写的。
        ///
        /// 【本局不重复】以前每次都是独立随机、没有记忆，同一场可以连着出现三四次。
        /// 现在先把本局用过的排除掉再抽：
        ///   · 权重仍然决定"谁更可能先出现"（fresh 里保留了重复项）
        ///   · 同一个不会反复出现
        ///   · 池子用尽时退回全表 —— 第 1 层只有 3 种却有 4 个敌人节点，不退就死循环
        ///
        /// 【为什么范围是"整局"而不是"一排"】敌人的重复感是跨排的：
        /// 第 1 排遇到黏液、第 3 排又是黏液，读起来就是"这游戏只有一个敌人"。
        /// 事件相反（一排三个都宝箱才像 bug），所以那边只比一排，两个范围不同是对的。
        /// </summary>
        /// <summary>
        /// 某一层的遭遇池里有几种**不同**的遭遇。
        /// 只读视图，给"这一局是否已经把种类用尽"的校验用 —— 不是给游戏逻辑用的。
        /// </summary>
        public static List<string> EncounterKindsOnFloor(int floor)
        {
            List<string> kinds = new List<string>();
            if (floor < 0 || floor >= EnemiesByFloor.Length) return kinds;

            string[] table = EnemiesByFloor[floor];
            for (int i = 0; i < table.Length; i++)
            {
                if (!kinds.Contains(table[i])) kinds.Add(table[i]);
            }
            return kinds;
        }

        private static string PickEnemy(Rng rng, int floor, int act, Dictionary<string, int> counts)
        {
            // 调试开关优先，且**故意不去重** —— 它的用途就是"每场都打同一个"。
            if (!string.IsNullOrEmpty(ForceEncounterId)) return ForceEncounterId;

            string[] table = act >= 2 ? Act2Enemies : EnemiesByFloor[floor];

            // 先挑本局还没出现过的；保持原数组顺序（重复项 = 权重这件事没被破坏）
            List<string> fresh = new List<string>(table.Length);
            for (int i = 0; i < table.Length; i++)
            {
                if (!counts.ContainsKey(table[i])) fresh.Add(table[i]);
            }

            string picked;
            if (fresh.Count > 0)
            {
                picked = fresh[rng.NextInt(fresh.Count)];
            }
            else
            {
                // 【本层池子用尽】不是"随便重复"，而是挑**本局出现次数最少**的那几场里随机。
                //
                // 原来的写法是直接 `table[NextInt(len)]` —— 纯随机退回，于是同一场能被抽到 4 次，
                // 而另一场一次都不出现（实测 seed 7210：slime 4 次、crawler 1 次）。
                // 玩家感知到的不是"随机"，是"怎么老是它"。
                //
                // 摊匀之后：第 1 层 5 个槽 ÷ 3 种 = 2/2/1，而不是 4/1/0。
                int min = int.MaxValue;
                for (int i = 0; i < table.Length; i++)
                {
                    int c = counts.ContainsKey(table[i]) ? counts[table[i]] : 0;
                    if (c < min) min = c;
                }

                List<string> cand = new List<string>(table.Length);
                for (int i = 0; i < table.Length; i++)
                {
                    int c = counts.ContainsKey(table[i]) ? counts[table[i]] : 0;
                    if (c == min) cand.Add(table[i]);
                }

                picked = cand[rng.NextInt(cand.Count)];
            }

            counts[picked] = (counts.ContainsKey(picked) ? counts[picked] : 0) + 1;
            return picked;
        }

        /// <summary>
        /// 抽一个事件定义，尽量避开这一排已经用过的 —— 一排三个都是"宝箱"读起来像 bug。
        /// 只试四次，因为池子只有三个：真避不开就让它重复，不值得为此死循环。
        /// </summary>
        private static string PickEvent(Rng rng, int floor, List<string> usedInRow)
        {
            string[] table = EventsByFloor[floor];

            for (int tries = 0; tries < 4; tries++)
            {
                string candidate = table[rng.NextInt(table.Length)];
                if (!usedInRow.Contains(candidate)) return candidate;
            }

            return table[rng.NextInt(table.Length)];
        }

        /// <summary>
        /// 把一个节点原地改成事件节点。
        /// 【必须同时清掉 EncounterId】不然它变成一个"Kind=Event 但挂着遭遇 id"的混合体 ——
        /// 表现层按 Kind 走，逻辑层按字段走，两边看到的是两件事。
        /// </summary>
        private static void MakeEvent(MapNodeSpec spec, string eventDefId)
        {
            spec.Kind = MapNodeKind.Event;
            spec.EventDefId = eventDefId;
            spec.EncounterId = null;
        }

        private static void FillPlan(NodeMapPlan plan, int seed, int attempts, List<MapNodeSpec> nodes)
        {
            plan.Seed = seed;
            plan.Attempts = attempts;
            plan.BlockedRows = 0;
            plan.EventNodes = 0;
            plan.EnemyNodes = 0;
            plan.EliteNodes = 0;
            plan.RestSites = 0;

            // 按排统计"这一排有没有 ×"：同一个 × 只该记一次，所以不能逐节点累加。
            int rows = nodes.Count / Slots;
            bool[] rowHasBlocked = new bool[rows + 1];
            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec n = nodes[i];
                if (n.Kind == MapNodeKind.Blocked)
                {
                    int row = RowOfId(n.Id);
                    if (row >= 1 && row <= rows && !rowHasBlocked[row])
                    {
                        rowHasBlocked[row] = true;
                        if (row != rows) plan.BlockedRows++;
                    }
                }
                else if (n.Kind == MapNodeKind.Event)
                {
                    plan.EventNodes++;
                    if (n.EventDefId == EventNodeIds.RestSite) plan.RestSites++;
                }
                else if (n.Kind == MapNodeKind.Enemy && n.Id != NodeIds.Boss)
                {
                    plan.EnemyNodes++;
                }
                else if (n.Kind == MapNodeKind.Elite)
                {
                    plan.EliteNodes++;
                }
            }
        }

        /// <summary>从 "node_r7c" 里取出行号；不是这个格式就返回 -1（boss 的 id 就不是）。</summary>
        private static int RowOfId(string id)
        {
            if (string.IsNullOrEmpty(id) || !id.StartsWith("node_r")) return -1;
            int row = 0;
            for (int i = 6; i < id.Length; i++)
            {
                char c = id[i];
                if (c < '0' || c > '9') break;
                row = row * 10 + (c - '0');
            }
            return row;
        }
    }
}
