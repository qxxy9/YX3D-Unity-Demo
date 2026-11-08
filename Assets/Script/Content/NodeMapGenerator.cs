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

        /// <summary>休息处（唯一能回血的节点类型）在图上的数量。</summary>
        public int RestSites;

        public override string ToString()
        {
            return "seed=" + Seed + " 重抽 " + Attempts + " 次 · 事件 " + EventNodes
                   + " / 敌人 " + EnemyNodes + " / × 排 " + BlockedRows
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
            new[] { EncounterIds.Slime, EncounterIds.Slime, EncounterIds.Crawler, EncounterIds.Slime, EncounterIds.Pack },
            // 第 2 层：开始出双敌，祭司组合第一次登场
            new[] { EncounterIds.Slime, EncounterIds.Crawler, EncounterIds.Pack, EncounterIds.Pack, EncounterIds.PriestPack, "corrosion_pair", "curse_duo" },
            // 第 3 层：双敌为主，三种"硬"组合轮换
            new[] { EncounterIds.Pack, EncounterIds.CrawlerPair, EncounterIds.PriestPack, EncounterIds.SlimePair, "bloater_pair", "thorn_pair", "bulwark_hold" },
        };

        private static readonly string[][] EventsByFloor =
        {
            // 第 1 层多一个休息处：开局那几百米最容易掉血
            new[] { EventNodeIds.RestSite, EventNodeIds.Chest, EventNodeIds.Shrine, EventNodeIds.RestSite },
            new[] { EventNodeIds.RestSite, EventNodeIds.Chest, EventNodeIds.Shrine },
            new[] { EventNodeIds.RestSite, EventNodeIds.Chest, EventNodeIds.Shrine, EventNodeIds.Shrine },
        };

        /// <summary>普通排出现一个 × 的概率（百分数）。8 排 × 55% ≈ 4.4 个 ×，与手写关的 5 个相当。</summary>
        private const int BlockedRowPercent = 55;

        /// <summary>一个空槽位抽成事件（而不是敌人）的概率。要配合"每排至少一个事件"的兜底看。</summary>
        private const int EventSlotPercent = 40;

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
            NodeLayoutCheck last = null;
            List<MapNodeSpec> lastNodes = null;

            for (int attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                // 第一次就用原种子（"输入 seed ⇒ 这张图"是直接可查的）；
                // 之后每次挪一个与 2 的幂无关的步长，避免周期性子序列。
                int s = attempt == 1 ? seed : seed + (attempt - 1) * 7919;

                List<MapNodeSpec> nodes = BuildOnce(s);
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

        private static List<MapNodeSpec> BuildOnce(int seed)
        {
            Rng rng = new Rng(seed);
            List<MapNodeSpec> nodes = new List<MapNodeSpec>();

            for (int row = 1; row <= Rows; row++)
            {
                float z = RowZ(row);

                // ——— 守门排：固定「× / boss / ×」，不参与随机 ———
                // 它本来就不是"一个槽位"，而是**一扇门**：两块挡板把左右封死，
                // 中间只剩 0.95 m 让玩家走进去（见 PrototypeContent.BuildMapNodes）。
                // 随机化它等于随机化"boss 打不打得到"，那是玩法不是内容。
                if (row == GateRow)
                {
                    nodes.Add(MapNodeSpec.Blocked(NodeIds.At(row, 'l'), SlotX[0], z));
                    // 掉落与固定地图同一个口径：守门战给一件遗物（S25）。两处地图都写死同一个值，
                    // 是因为"boss 掉遗物"是设计决定，不该跟着每局随机。
                    nodes.Add(MapNodeSpec.Enemy(NodeIds.Boss, SlotX[1], z, EncounterIds.BossWarden, 1));
                    nodes.Add(MapNodeSpec.Blocked(NodeIds.At(row, 'r'), SlotX[2], z));
                    continue;
                }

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

                    bool isEvent = rng.NextInt(100) < EventSlotPercent;
                    if (isEvent)
                    {
                        string def = PickEvent(rng, floor, usedEvents);
                        usedEvents.Add(def);
                        rowSpecs[slot] = MapNodeSpec.Event(id, x, z, def);
                    }
                    else
                    {
                        rowSpecs[slot] = MapNodeSpec.Enemy(id, x, z, PickEnemy(rng, floor));
                    }
                }

                EnsureEventInRow(rowSpecs, rng, floor, usedEvents);
                for (int slot = 0; slot < Slots; slot++) nodes.Add(rowSpecs[slot]);
            }

            EnsureRestSite(nodes, rng);
            return nodes;
        }

        /// <summary>
        /// 每排必须留一个"今天可以不打"的出口（手写关的同一规则）。
        ///
        /// 【为什么是硬规则而不是加权】整条走廊的每一排都是"必答题"（中间那条缝 0.13 m，
        /// 走不过去）。如果某一排三个都是敌人，玩家就**只能挨一场打**才能往下走 ——
        /// 那不是难度，是没收选项。休息处/宝箱/问号至少给一条绕开战斗的路。
        /// </summary>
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

        private static string PickEnemy(Rng rng, int floor)
        {
            string[] table = EnemiesByFloor[floor];
            return table[rng.NextInt(table.Length)];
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
            plan.RestSites = 0;

            // 按排统计"这一排有没有 ×"：同一个 × 只该记一次，所以不能逐节点累加。
            bool[] rowHasBlocked = new bool[Rows + 1];
            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec n = nodes[i];
                if (n.Kind == MapNodeKind.Blocked)
                {
                    int row = RowOfId(n.Id);
                    if (row >= 1 && row <= Rows && !rowHasBlocked[row])
                    {
                        rowHasBlocked[row] = true;
                        if (row != GateRow) plan.BlockedRows++;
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
