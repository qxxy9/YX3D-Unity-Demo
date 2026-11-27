// L·内容层 · 地图节点的「横排」几何（纯 C#）
//
// 【这个文件回答的是一个具体问题：走廊里能不能横向并排放三个节点？】
//
//   用户 2026-10-17 问的原话是"你觉得这条路上能横向放三个节点吗"，并补了一句
//   "横向最多只有一个 × 节点"。所以这里不是拍脑袋给个"能/不能"，而是把三条绑在一起
//   的不等式写成代码，让"能"有数字、"不能"也有数字。
//
// ————————————————————————————————————————————————————————
//  三条约束（缺一条，横排就会以某种方式坏掉）
// ————————————————————————————————————————————————————————
//
//   ① 不插墙：最外侧偏移 + 立牌半宽 ≤ 走廊半宽
//        最外侧偏移 = (count − 1) × 间距 ÷ 2      ← 又是那个"差 2 倍"的老坑
//        ⇒ 间距 ≤ 2 × (H − W/2) ÷ (count − 1)
//
//   ② 图标之间要留缝：间距 − 立牌宽 ≥ MinIconGap
//        没有缝的话三个图标连成一条彩带，读起来是"一堵花墙"而不是"三个选项"
//
//   ③ 触发圆不能重叠：间距 > 2 × 半径（否则同帧踩到两个，输的那个永久哑掉 ——
//        这条的完整成因写在 NodeLayout.cs 的文件头）
//        ⇒ 半径 < 间距 ÷ 2
//
//  ★ ③ 是"横向三个"真正的代价所在：这条走廊净宽 3.9 m，三个并排时相邻间距最多
//    **1.30 m**（①+② 同时取满），于是触发半径必须从单排的 1.4 收到 **0.585 m**。
//    换句话说：并排的三个节点，你必须**走到图标脚下**才算选它 —— 站在走廊中线
//    从旁边路过是选不到的。这不是妥协，这是"三选一"能成立的前提：
//    半径还是 1.4 的话，你从中间走过去必然先把中间那个踩了，根本轮不到"选"。//
// ————————————————————————————————————————————————————————
//  【为什么"× 节点"必须进这个文件】
// ————————————————————————————————————————————————————————
//  用户的要求是"× 表示无法通过，且**也确实无法**从此处通过"，外加"横向最多一个"。
//  这两句话合起来是一条几何约束，不是一条美术约束：
//    · "确实过不去" = 它占掉的那一段横向空间 ≥ 玩家宽度，绕不过去
//    · "最多一个" = 一排里剩下至少一条**真的走得过去**的缝
//  两条都能算，所以两条都写成断言（见 NodeLayout.Check 的 RowProblems）。
//  如果只画个红叉、不挡路，那它就是个装饰；如果挡满一排，那就是关卡死锁。

using System;
using System.Collections.Generic;
using System.Text;
using Yx3d.Orchestration;

namespace Yx3d.Content
{
    /// <summary>一排横向摆放的节点（同一 z 上的一组）。</summary>
    public sealed class NodeRow
    {
        /// <summary>这一排的 z（取排内第一个节点的 z，排内 z 差 ≤ RowToleranceZ）。</summary>
        public float Z;

        /// <summary>排内节点在整张表里的下标（按 x 从小到大）。</summary>
        public readonly List<int> Indices = new List<int>();

        /// <summary>排内会触发东西的节点数（敌人 / 事件）。</summary>
        public int LiveCount;

        /// <summary>排内 × 节点数。</summary>
        public int BlockedCount;

        /// <summary>
        /// 这一排是不是**守门排**：左右各一个 ×、中间是唯一活口。
        ///
        /// 【为什么单独一个字段，而不是"× 数 == 2"就完了】
        /// "两个 ×"和"两个 × 分别在两头"是两件事：
        /// 前者包括（×，×，活）这种把玩家赶到边上的排法，那种排的"唯一入口"贴着墙，
        /// 而且会被算成"这排只剩一条缝"。守门排的语义是**必须正对着门走进去**，
        /// 所以它要求两端对称、中间活、而且整张图里只能有一排（见 NodeLayout.Check）。
        /// </summary>
        public bool IsGate;

        /// <summary>相邻中心距（米）。单节点排为 0。</summary>
        public float Spacing;

        /// <summary>最外侧节点的 |x|（米）。</summary>
        public float ExtremeOffset;

        /// <summary>这一排每个（会触发的）节点该用的触发半径（米）。</summary>
        public float Radius;

        /// <summary>这一排有没有问题。Problem 非空就说明为什么。</summary>
        public bool Ok { get { return Problem.Length == 0; } }

        public string Problem = "";

        public int Count { get { return Indices.Count; } }
    }

    public static class NodeRowMath
    {
        // ————————————————————————————————————————————————
        //  常量（改任何一个都要重跑 verify.sh —— 断言全是拿它们算的）
        // ————————————————————————————————————————————————

        /// <summary>
        /// 两个节点的 z 相差多少以内算"同一排"。
        ///
        /// 为什么不是 0（严格相等）：手写坐标时 6 和 6.0001 是常有的事，而它们
        /// 在语义上是同一排。给 0.30 m 的容差 —— 小于玩家一步的 1/10，
        /// 大到能吃掉任何"手抖"。
        /// </summary>
        public const float RowToleranceZ = 0.30f;

        /// <summary>
        /// 横排里相邻两个图标的**最小可见缝**（米）。
        ///
        /// 0.20 是"一眼能数出是三个"的下限：走廊里玩家离排面大约 3 m，
        /// 0.20 m 在那个距离上占约 3.8°，屏幕上约 30 px（1080p / 60° 视场）——
        /// 刚好能看出是分开的两块。
        /// </summary>
        public const float MinIconGap = 0.20f;

        /// <summary>
        /// **横排**节点的立牌宽度预算（米）。比单排的 1.30 更窄，而且是逼出来的：
        ///
        ///   三个并排 ⇒ 间距 ≤ 2(H − W/2)/(3−1) = H − W/2
        ///   又要 间距 ≥ W + MinIconGap
        ///   ⇒ W + 0.20 ≤ 1.95 − W/2  ⇒  1.5W ≤ 1.75  ⇒  W ≤ 1.167
        ///
        /// 取 1.10（留 0.067 的余地）。当前五张图标的**实测**宽度都是 1.05 m
        /// （512×512 方图 × 立牌高 1.05），落在预算内但只差 0.05 ——
        /// 所以换一张更宽的图标时，Q/S 断言会先红，而不是等玩家在走廊里看见三个图标粘成一坨。
        /// </summary>
        public const float RowBillboardWidthBudget = 1.10f;

        /// <summary>
        /// 安全系数：半径 = 间距 ÷ 2 × 本系数。
        ///
        /// 取 0.90 而不是 1.0，是因为"间距 ÷ 2"是**相切**（两个圆正好碰一下），
        /// 而相切点上站着的玩家仍然同时踩进两个半径。必须严格小于，留 10%。
        /// </summary>
        public const float RadiusSafety = 0.90f;

        /// <summary>
        /// 横排节点的触发半径上限 = 立牌半宽 + 本余量。
        ///
        /// 【为什么还要这一条，光有"间距 ÷ 2 × 0.9"不够】
        /// 两个并排时间距能拉到 2.60，按间距算出的半径是 1.17 —— 听起来没毛病，
        /// 两个圆也没重叠（2.60 > 2.34）。可是**中间那条能走的缝只剩 ±0.13 m**：
        /// 玩家得沿中线走得一笔不差才不会被逼着选。宽 0.5 m 的人做不到这件事。
        ///
        /// 所以半径真正的上限不是"别和旁边那个重叠"，而是"**我必须走到图标脚下才算选中**"。
        /// 立牌半宽 0.55 + 0.06 的贴边余量 = 0.61：站在图标边缘或更近才触发。
        /// 这样两并排的中间空当是 ±0.69 m，一个成年人走得过去。
        ///
        /// 【为什么三并排不受这条影响】三并排的半径被间距（1.30）夹到 0.585，
        /// 已经比 0.61 更小 —— 取紧的那个，正好保持了"必须选一边"的性质。
        /// </summary>
        public const float RowApproachMargin = 0.06f;

        /// <summary>横排半径的绝对上限（立牌半宽 + 贴边余量）。</summary>
        public static float RowRadiusCap
        {
            get { return RowBillboardWidthBudget * 0.5f + RowApproachMargin; }
        }

        /// <summary>一排最多摆几个。三是有意义的窗口（玩家左右各一个 + 中间被 × 占住）。</summary>
        public const int MaxAcross = 3;

        /// <summary>
        /// 最外侧立牌离墙面留多少余量（米）。
        ///
        /// 不贴满两侧墙有两个理由：① 立牌边缘正好压在墙面网格上会闪 z-fighting；
        /// ② 换一张略宽的图就会插墙，而"刚好放得下"这种状态没有任何余量可以出错。
        /// </summary>
        public const float WallClearance = 0.10f;

        /// <summary>
        /// 玩家碰撞体的宽度（米）= CharacterController 的 2 × radius。
        ///
        /// 【★ S19：这个数必须和场景里那台 CharacterController 一致】
        /// 这里原本写的是 0.50（凭印象取的"一个人肩宽 0.5 米"），
        /// 而场景里实际是 **radius 0.5 ⇒ 直径 1.00 米** —— 也就是说玩家和一张
        /// 节点立牌一样宽，在 3.9 米的走廊里"挤过去"等于用身体去量缝。
        /// 两个数各写一处、谁也不知道另一处，正是这个工程反复踩的坑。
        ///
        /// 现在的约定：**本常量是唯一的"设计值"**，场景按它来配；
        /// GameFlowHost 启动时会拿真实控制器读一次并比对，不一致就告警（见 CheckPlayerWidth）。
        /// </summary>
        public const float PlayerWidth = 0.56f;

        // ————————————————————————————————————————————————
        //  核心几个式子
        // ————————————————————————————————————————————————

        /// <summary>count 个节点居中并排时，最外侧那个的 |x|。</summary>
        public static float ExtremeOffset(int count, float spacing)
        {
            if (count <= 1) return 0f;
            return (count - 1) * 0.5f * spacing;
        }

        /// <summary>
        /// 这一排该用多大触发半径。单节点沿用 NodeLayout.TriggerRadius；
        /// 多节点取三者之中最小的：
        ///   ① 单排半径 1.4（横排永远不该比单排更灵敏）
        ///   ② 间距 ÷ 2 × 安全系数（别和旁边那个重叠）
        ///   ③ 立牌半宽 + 贴边余量（必须走到图标脚下 —— 见 RowApproachMargin 的注释）
        /// </summary>
        public static float RadiusForRow(int count, float spacing)
        {
            if (count <= 1) return NodeLayout.TriggerRadius;

            float r = spacing * 0.5f * RadiusSafety;
            if (r > RowRadiusCap) r = RowRadiusCap;
            return r < NodeLayout.TriggerRadius ? r : NodeLayout.TriggerRadius;
        }

        /// <summary>
        /// 在给定立牌宽度下，这条走廊最多能并排几个（保证图标之间留出 minGap）。
        /// 返回 0 表示**一个都放不下**（走廊比一个立牌还窄）。
        /// </summary>
        public static int MaxCountAcross(float halfWidth, float billboardWidth, float minGap)
        {
            if (billboardWidth <= 0f) return 0;
            if (billboardWidth + 2f * WallClearance > 2f * halfWidth) return 0;

            int best = 1;
            for (int n = 2; n <= MaxAcross; n++)
            {
                if (SpacingFor(n, halfWidth, billboardWidth, minGap) > 0f) best = n;
            }
            return best;
        }

        /// <summary>
        /// n 个并排时该取多大间距。放不下返回 0。
        ///
        /// 【为什么取**上限**而不是下限】直觉上"能分开多少就分开多少"是废话，
        /// 这里它是有意义的：并排的半径是"间距 ÷ 2 × 安全系数"，
        /// 间距越大 ⇒ 半径越大 ⇒ 中间那条缝**越窄**。
        /// 取上限是在"图标别粘在一起"和"中间留得出路"之间取最优 ——
        /// 两个并排时取到 2.60，玩家可以从中线直着走过去（1.30 > 半径 1.17），
        /// 于是这一排是"可选、可跳"的；取下限 1.30 的话中线会同时踩进两个半径。
        /// </summary>
        public static float SpacingFor(int count, float halfWidth, float billboardWidth, float minGap)
        {
            if (count <= 1) return 0f;

            float usable = halfWidth - billboardWidth * 0.5f - WallClearance;
            if (usable <= 0f) return 0f;

            float allow = 2f * usable / (count - 1);   // 不插墙的上限
            float need = billboardWidth + minGap;      // 图标不粘连的下限
            if (allow < need) return 0f;

            return allow;
        }

        /// <summary>
        /// 把 [−halfWidth, halfWidth] 挖掉所有 × 挡板之后，最长的一段空当有多宽。
        ///
        /// 【为什么是"最长的一段"而不是"总长"】总长会把被挡板切成两半的走廊加起来算，
        /// 于是"左右各一条 0.4 m 的缝"会被算成 0.8 m —— 听着够宽，其实玩家哪边都钻不过去。
        /// </summary>
        public static float LongestFreeSpan(float halfWidth, IList<float> blockedCenters, float blockedWidth)
        {
            if (blockedCenters == null || blockedCenters.Count == 0) return halfWidth * 2f;

            List<float> cuts = new List<float>();
            for (int i = 0; i < blockedCenters.Count; i++)
            {
                cuts.Add(blockedCenters[i] - blockedWidth * 0.5f);
                cuts.Add(blockedCenters[i] + blockedWidth * 0.5f);
            }
            cuts.Sort();

            float best = 0f;
            float cursor = -halfWidth;

            for (int i = 0; i + 1 < cuts.Count; i += 2)
            {
                float gap = cuts[i] - cursor;
                if (gap > best) best = gap;
                if (cuts[i + 1] > cursor) cursor = cuts[i + 1];
            }

            float tail = halfWidth - cursor;
            if (tail > best) best = tail;

            return best < 0f ? 0f : best;
        }

        // ————————————————————————————————————————————————
        //  分组 + 体检
        // ————————————————————————————————————————————————

        /// <summary>
        /// 按 z 把节点分排。返回的每一排内按 x 升序，排与排按 z 升序。
        ///
        /// 用的是"先按 z 排序、再贪心切段"：只要和当前排的**第一个** z 差超过容差就另起一排。
        /// 不用"两两比较"是因为那会把三排串成一排（A~B 近、B~C 近、A~C 远）。
        /// </summary>
        /// <summary>
        /// 这一局**已经打到第几排**（按 Z 排序的排号，1 起）。0 = 一排都还没过。
        ///
        /// 【为什么不用 id 里的数字】节点 id（node_r7c）确实带排号，但那是**命名约定**，
        /// 而排本身是几何事实（同 Z 的一组）。用 Group 的排序结果来数，
        /// 换一种命名（或手写地图）也照样成立。
        ///
        /// 【为什么在这里而不是在结束界面里算】这条数会被断言盯（AW3）：
        /// "打赢了第 3 排的节点 ⇒ 结束界面说第 3 排"，而表现层测不了。
        /// </summary>
        public static int ResolvedRowCount(List<MapNodeSpec> nodes, System.Func<string, bool> isResolved)
        {
            if (nodes == null || isResolved == null) return 0;

            List<NodeRow> rows = Group(nodes);
            int reached = 0;

            for (int r = 0; r < rows.Count; r++)
            {
                List<int> idx = rows[r].Indices;
                for (int i = 0; i < idx.Count; i++)
                {
                    if (isResolved(nodes[idx[i]].Id))
                    {
                        reached = r + 1;   // 排号从 1 起
                        break;
                    }
                }
            }

            return reached;
        }

        public static List<NodeRow> Group(List<MapNodeSpec> nodes)
        {
            List<NodeRow> rows = new List<NodeRow>();
            if (nodes == null) return rows;

            List<int> order = new List<int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] != null) order.Add(i);
            }
            order.Sort(delegate (int a, int b) { return nodes[a].OffsetZ.CompareTo(nodes[b].OffsetZ); });

            for (int k = 0; k < order.Count; k++)
            {
                int idx = order[k];
                if (rows.Count == 0 || nodes[idx].OffsetZ - rows[rows.Count - 1].Z > RowToleranceZ)
                {
                    NodeRow fresh = new NodeRow();
                    fresh.Z = nodes[idx].OffsetZ;
                    rows.Add(fresh);
                }
                rows[rows.Count - 1].Indices.Add(idx);
            }

            for (int r = 0; r < rows.Count; r++)
            {
                rows[r].Indices.Sort(delegate (int a, int b) { return nodes[a].OffsetX.CompareTo(nodes[b].OffsetX); });
                Measure(rows[r], nodes);
            }

            return rows;
        }

        /// <summary>
        /// 与 <paramref name="nodeId"/> **同一排**的所有节点 id（**含它自己**）。
        ///
        /// 【为什么"同排"这件事要由内容层回答】
        /// "踩了这一排的一个节点，这一排剩下的就不该再拦你"是一条**关卡规则**，
        /// 不是渲染细节：它决定玩家还能不能走那条路，和"× 挡不挡路"是同一类事。
        /// 所以"谁和谁同排"由这里算，真正的记账在 RunContext.ResolveNode 里做。
        /// 宿主只负责把两头接起来（GameFlowHost.SpawnNodes 注入 RowResolver）。
        ///
        /// 【为什么返回值**包含它自己**】调用方拿它去整排标记。
        /// 要是漏掉自己，就会出现"被踩的那个反而没被消耗"——比不做还坏。
        ///
        /// 【查不到时返回只含它自己的表，而不是空表】
        /// 空表会让调用方以为"这个节点没有同排兄弟"于是什么都不标记，
        /// 结果是节点永久复活。宁可让排规则退化成"只消耗自己"，也不能静默失效。
        /// </summary>
        public static List<string> RowIdsOf(List<MapNodeSpec> nodes, string nodeId)
        {
            List<string> only = new List<string>();
            if (!string.IsNullOrEmpty(nodeId)) only.Add(nodeId);
            if (nodes == null || string.IsNullOrEmpty(nodeId)) return only;

            int self = -1;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] != null && nodes[i].Id == nodeId) { self = i; break; }
            }
            if (self < 0) return only;

            List<NodeRow> rows = Group(nodes);
            for (int r = 0; r < rows.Count; r++)
            {
                if (!rows[r].Indices.Contains(self)) continue;

                List<string> ids = new List<string>(rows[r].Indices.Count);
                for (int k = 0; k < rows[r].Indices.Count; k++)
                {
                    ids.Add(nodes[rows[r].Indices[k]].Id);
                }
                return ids;
            }

            return only;
        }

        /// <summary>算一排的间距 / 最外偏移 / 半径 / 计数，并做那三条不等式。</summary>
        private static void Measure(NodeRow row, List<MapNodeSpec> nodes)
        {
            int n = row.Indices.Count;
            row.LiveCount = 0;
            row.BlockedCount = 0;

            for (int i = 0; i < n; i++)
            {
                if (nodes[row.Indices[i]].Kind == MapNodeKind.Blocked) row.BlockedCount++;
                else row.LiveCount++;
            }

            // ——— 守门排（boss 排）：两个 × **必须**在两头、中间只能是活的 ———
            //
            // 【为什么"两个 ×"不能自动算守门排】× 在（左，中）两个位置也是一种排法，
            // 但那种排的唯一入口贴着右墙 —— 玩家得先蹭到墙边才进得去，读起来是
            // "这条路被挡了一半"，不是"这扇门只能走中间"。所以守门排要求**两端对称**。
            row.IsGate = false;
            if (row.BlockedCount >= 2)
            {
                bool endsBlocked = nodes[row.Indices[0]].Kind == MapNodeKind.Blocked
                                   && nodes[row.Indices[n - 1]].Kind == MapNodeKind.Blocked;

                bool middleAllLive = true;
                for (int i = 1; i < n - 1; i++)
                {
                    if (nodes[row.Indices[i]].Kind == MapNodeKind.Blocked) middleAllLive = false;
                }

                if (n < 3 || !endsBlocked || !middleAllLive)
                {
                    row.Problem = "两个 × 不在两端（守门排要求「× / 活 / ×」）：入口会贴着墙，"
                                  + "读起来是「挡了一半」而不是「只能走中间」";
                    return;
                }

                row.IsGate = true;
            }

            float minX = nodes[row.Indices[0]].OffsetX;
            float maxX = nodes[row.Indices[n - 1]].OffsetX;
            row.ExtremeOffset = Math.Max(Math.Abs(minX), Math.Abs(maxX));

            // 间距取排内**相邻**中心距的最小值（不假设等距 —— 表里可以写不等距的一排）
            row.Spacing = 0f;
            for (int i = 1; i < n; i++)
            {
                float d = nodes[row.Indices[i]].OffsetX - nodes[row.Indices[i - 1]].OffsetX;
                if (i == 1 || d < row.Spacing) row.Spacing = d;
            }

            row.Radius = RadiusForRow(n, row.Spacing);

            // ——— 三条不等式 ———
            float width = RowBillboardWidthBudget;
            float half = NodeLayout.CorridorHalfWidth;

            if (n == 1) return;

            // ① 不插墙
            float outerEdge = row.ExtremeOffset + width * 0.5f;
            if (outerEdge > half + 0.0005f)
            {
                row.Problem = "最外侧立牌插进墙里：" + outerEdge.ToString("0.000") + " > " + half.ToString("0.000");
                return;
            }

            // ② 图标之间留缝
            if (row.Spacing - width < MinIconGap - 0.0005f)
            {
                row.Problem = "相邻图标粘连：缝只有 " + (row.Spacing - width).ToString("0.000")
                              + " m < " + MinIconGap.ToString("0.00") + " m";
                return;
            }

            // ③ 触发圆不重叠：只对"会触发"的节点算 —— × 没有触发圆
            if (row.LiveCount >= 2)
            {
                float need = row.Radius * 2f;
                if (row.Spacing <= need + 0.0005f)
                {
                    row.Problem = "同一排的触发圆重叠：" + row.Spacing.ToString("0.000")
                                  + " ≤ 2 × " + row.Radius.ToString("0.000");
                    return;
                }
            }

            // ④ × 不能把这一排堵死
            if (row.BlockedCount > 0)
            {
                List<float> centers = new List<float>();
                for (int i = 0; i < n; i++)
                {
                    MapNodeSpec s = nodes[row.Indices[i]];
                    if (s.Kind == MapNodeKind.Blocked) centers.Add(s.OffsetX);
                }

                float free = LongestFreeSpan(half, centers, width);
                if (free < PlayerWidth)
                {
                    row.Problem = "× 把这一排堵死了：最宽的空当只剩 " + free.ToString("0.000")
                                  + " m < 玩家宽 " + PlayerWidth.ToString("0.00") + " m（会卡关）";
                    return;
                }
            }
        }

        /// <summary>
        /// 每个节点该用的触发半径（下标与传入的 nodes 一一对应）。
        ///
        /// 【为什么单独开一个函数】NodeLayout.Check 和 GameFlowHost 都要这份半径：
        /// 前者拿它算"两圆会不会重叠"，后者拿它配 MapNodeTrigger。
        /// 各算一遍就变成两处真源 —— 改了排、忘了其中一处，就会出现
        /// "校验按 0.585 算、游戏里按 1.4 触发"这种最难查的错。
        /// </summary>
        public static float[] RadiusPerNode(List<MapNodeSpec> nodes)
        {
            int n = nodes != null ? nodes.Count : 0;
            float[] result = new float[n];
            for (int i = 0; i < n; i++) result[i] = NodeLayout.TriggerRadius;

            List<NodeRow> rows = Group(nodes);
            for (int r = 0; r < rows.Count; r++)
            {
                for (int i = 0; i < rows[r].Indices.Count; i++)
                {
                    result[rows[r].Indices[i]] = rows[r].Radius;
                }
            }
            return result;
        }

        /// <summary>整张表的分排摘要（启动日志用）。</summary>
        public static string Report(List<MapNodeSpec> nodes)
        {
            List<NodeRow> rows = Group(nodes);
            StringBuilder sb = new StringBuilder();

            sb.Append("· 共 ").Append(rows.Count).Append(" 排；一排最多 ").Append(MaxAcross).Append(" 个\n");

            for (int i = 0; i < rows.Count; i++)
            {
                NodeRow r = rows[i];
                sb.Append("    z=").Append(r.Z.ToString("0.0")).Append("  ")
                  .Append(r.Count).Append(" 个（触发 ").Append(r.LiveCount)
                  .Append(" / × ").Append(r.BlockedCount).Append("）");

                if (r.Count > 1)
                {
                    sb.Append("  间距 ").Append(r.Spacing.ToString("0.00"))
                      .Append("  最外偏移 ").Append(r.ExtremeOffset.ToString("0.00"))
                      .Append("  半径 ").Append(r.Radius.ToString("0.000"));
                }

                sb.Append(r.Ok ? "  ✓" : "  ✗ " + r.Problem).Append('\n');
            }

            return sb.ToString();
        }
    }
}
