// L·内容层 · 地图节点的布局约束（纯 C#）
//
// 【为什么布局约束要写成代码，而不是只写在注释里】
// 它是一条**会被破坏、而且破坏了不会报错**的规则：
//
//   两个节点的触发半径一旦重叠，玩家站在重叠区里就会**同帧**踩到两个节点。
//   两个节点各自 Post 一个 ModeRequest，而 GameModeMachine.Commit 同帧**只认一个**
//   （同优先级取先到的），另一个被**静默丢弃** —— 但它自己的状态已经改了，
//   于是那个节点永久哑掉：看得见、走上去没反应、也不会消失。
//
//   这个失败模式全在"数据摆放"这一层，代码怎么读都读不出来。所以把它变成断言。
//
// 【为什么"最近的那个先触发"还不够】
// 表现层确实还加了一道"同帧只允许一个节点发火"的护栏（见 MapNodeTrigger），
// 但那道护栏的效果是"两个节点**先后**依次触发"——玩家在一小段走廊里被迫连打两场。
// 几何间距才是真正让"同时进两个半径"这件事不成立的解法。
//
// 【半径为什么是 1.4 而不是原来的 2.0】
// 走廊净宽只有 3.9 米，横向可用 ±1.95。半径 2.0 意味着横向并排的两个节点
// （哪怕只隔 2.4 米）圆一定重叠，而 3.9 米的走廊里**放不下**间距 4.0 米的并排节点。
// 收到 1.4 之后，3.0 米的纵向间距就足够（2×1.4 = 2.8 < 3.197）。
// 设计语义没变：不走进半径就等于没去；贴着另一侧墙走仍然绕得开。

using System.Collections.Generic;
using System.Text;
using Yx3d.Orchestration;

namespace Yx3d.Content
{
    /// <summary>地图节点布局的体检结果。</summary>
    public sealed class NodeLayoutCheck
    {
        /// <summary>最近的一对节点相距多少米。</summary>
        public float MinPairDistance;

        /// <summary>两对节点之间**必须**超过的距离 = 2 × 触发半径。</summary>
        public float RequiredPairDistance;

        /// <summary>最近的一对是谁（"id × id"，用于日志）。</summary>
        public string WorstPair = "";

        /// <summary>间距不足的节点对数量。</summary>
        public int PairsTooClose;

        /// <summary>离玩家出生点最近的节点有多远。</summary>
        public float MinSpawnDistance;

        /// <summary>离出生点最近的是谁。</summary>
        public string NearestToSpawn = "";

        /// <summary>横向偏移超出走廊可用宽度的节点数（放太靠外会插进墙里）。</summary>
        public int OutOfCorridor;

        /// <summary>
        /// 最近的一对**扣掉各自触发半径之后**还剩多少米（负数 = 圆重叠了）。
        ///
        /// 【为什么不能只用"间距 > 2 × 半径"】
        /// 2026-10-17 起一行里可能有多个节点，而横排的半径比单排小（见 NodeRowMath）。
        /// 两个半径不同的节点之间，正确条件是 d > R_a + R_b，不是 d > 2 × 最大的那个。
        /// 所以这里直接报"余量"，它是对每对分别算完再取最小的。
        /// </summary>
        public float MinPairMargin = float.MaxValue;

        /// <summary>余量最小的那一对是谁。</summary>
        public string TightestPair = "";

        /// <summary>这一对里两个节点各自的半径（日志用）。</summary>
        public float TightestRadiusA, TightestRadiusB;

        /// <summary>有几何问题的排数（插墙 / 图标粘连 / 触发圆重叠 / × 堵死）。</summary>
        public int RowProblems;

        /// <summary>
        /// 某排里 × 节点的最大个数。
        ///
        /// 【S19 起规则变了】用户定的是「除了 boss 排，每排最多一个 ×」——
        /// 而 boss 排刻意摆成「× / boss / ×」，用两块挡板把玩家逼进正中间那扇门。
        /// 所以单看这个数会看到 2，合法的前提见 <see cref="GateRows"/>。
        /// </summary>
        public int MaxBlockedInRow;

        /// <summary>守门排（两端各一个 ×、中间唯一活口）的排数。合法值只有 0 或 1。</summary>
        public int GateRows;

        /// <summary>守门排是不是**最后**一排。不在最后一排 = 后面还有路却被"门"挡住，读不通。</summary>
        public bool GateIsLast;

        /// <summary>守门排的 z（日志用）。</summary>
        public float GateZ;

        /// <summary>× 节点总数。</summary>
        public int BlockedTotal;

        /// <summary>全部通过。</summary>
        public bool Ok
        {
            get
            {
                return PairsTooClose == 0
                       && OutOfCorridor == 0
                       && RowProblems == 0
                       && BlockedRuleOk
                       && MinSpawnDistance > NodeLayout.TriggerRadius;
            }
        }

        /// <summary>
        /// × 的两条硬规则（用户明确要求的）：
        ///   ① 普通排最多 1 个 ×；
        ///   ② boss 排（守门排）两端各 1 个 —— 全图只许有**一排**，且必须是最后一排。
        ///
        /// 【为什么把 ② 和 ① 写在一起】它们是一条规则的两面：
        /// "每排最多一个 ×"的目的从来不是数量本身，而是"别让一排变成走不通的死路"。
        /// 守门排是这条目的唯一的合法例外：它不是堵死，而是**收窄成一扇门**。
        /// 所以它必须更严：只许一排、必须在最后、必须对称、中间必须是活的。
        /// </summary>
        public bool BlockedRuleOk
        {
            get
            {
                if (GateRows > 1) return false;             // 到处设门 = 关卡变成走廊税
                if (GateRows == 1) return GateIsLast;       // 门后面不该还有路
                return MaxBlockedInRow <= 1;                // 没有门时，每排最多一个 ×
            }
        }
    }

    public static class NodeLayout
    {
        /// <summary>
        /// 节点触发半径（米）。**布局间距直接由它决定**，所以它是这张表的唯一真源。
        ///
        /// 它原本是 GameFlowHost 上一个 serialized 字段（2.0）。
        /// 搬到这里的原因：布局校验必须能看见它，而无头断言跑不到 MonoBehaviour 的字段。
        /// 表现层把它当默认值用（Inspector 里仍然可以覆盖，但改了就要重新跑校验）。
        /// </summary>
        public const float TriggerRadius = 1.4f;

        /// <summary>走廊净半宽（米）。实测 exit-8 的通道净宽 3.9，两侧墙在 x = ±1.95。</summary>
        public const float CorridorHalfWidth = 1.95f;

        /// <summary>
        /// 节点横向偏移的绝对上限（米）。
        ///
        /// 【2026-10-17 从 1.10 改到 1.30】加了横排之后，三并排的间距由
        /// NodeRowMath.SpacingFor 定成 1.30（最外侧就在 ±1.30），旧上限 1.10 会误报。
        ///
        /// 这个数现在只是**一个粗筛**（"绝对不许超过这里"）：
        /// 立牌到底有没有插墙、有没有和旁边那个粘在一起、触发圆有没有重叠，
        /// 都由 NodeRowMath.Measure 按**排**逐条算 —— 那才是真正的判定处。
        /// 保留它是因为"整张表里有没有人写出离谱坐标"这件事，粗筛比精算更快看出来。
        /// </summary>
        public const float MaxLateralOffset = 1.30f;

        /// <summary>
        /// 节点立牌的宽度预算（米）。**这是一条设计约束，不是当前美术的实测值。**
        ///
        /// 它来自那条不等式：偏移 + 立牌半宽 + 贴墙余量 ≤ 走廊半宽。
        ///   (1.95 − 0.10) × 2 = 3.70 是可用的横向空间，竖排（单节点）时全给它。
        /// 当前五张图标**实测**都是 1.05 m 宽（512×512 方图 × 立牌高 1.05），
        /// 比预算窄 0.25 —— 留这段余量是为了"换一张更宽的图不至于立刻插墙"。
        ///
        /// 【为什么横排另有一个更窄的预算】见 NodeRowMath.RowBillboardWidthBudget：
        /// 三个并排时可行域被两侧不等式夹到 W ≤ 1.167，所以横排只能按 1.10 算。
        ///
        /// 【为什么要有"预算"这个中间量】美术随时会换。断言如果钉死"当前这张图正好放得下"，
        /// 换一张更宽的图它会继续通过、然后在游戏里插墙。钉预算则相反：
        /// 换图之后由**运行时**那条实测告警（GameFlowHost 里）把它抓出来。
        /// </summary>
        public const float NodeBillboardWidthBudget = 1.30f;

        /// <summary>
        /// 敌人立牌的宽度预算（米）。**这是一条设计约束，不是当前美术的实测值。**
        ///
        /// 走廊里放一排敌人有两条同时成立的不等式：
        ///   ① 不插墙：(count−1)·间距/2 + 立牌宽/2 ≤ 走廊净半宽 1.95
        ///   ② 不重叠：间距 ≥ 立牌宽（两个等宽立牌，中心距等于宽度时刚好边挨边）
        /// 代入走廊能给的间距 1.70（见 CorridorEnemySpacing）：
        ///   ① 给的是 W ≤ 2×1.95 − (count−1)·间距 = 3.90 − 1.70 = 2.20（count=2）
        ///   ② 给的是 W ≤ 1.70
        /// ② 更紧，所以预算 = 1.70。
        ///
        /// 【★ 2026-10-16（S17）改正：这里原来是 1.35，推错了】
        /// 旧推导写的是"(1.95 − 0.85) × 2 = 2.20 是理论上限，取 1.35 留余量" ——
        /// 它把**间距**当成了**最外侧偏移**。两回事：
        /// 两只敌人间距 1.70 时，最外侧偏移是 0.85，不是 1.70。
        /// 这个差 2 倍的错在 S16 一共有三处（本常数、Q12 断言、启动日志文案），
        /// 后果是把"1.70 间距"误判成插墙，于是把间距收紧到 0.85 ——
        /// 而 0.85 < 立牌宽 1.37，**两只敌人反而重叠在了一起**。
        /// 教训记在这里：这类"量纲差一倍"的错不会报错、只会让画面变难看，
        /// 所以要靠断言把两条不等式分别写出来（场景 Q12~Q18）。
        /// </summary>
        public const float EnemyBillboardWidthBudget = 1.70f;

        /// <summary>
        /// 走廊里相邻两个敌人的中心距（米）。
        ///
        /// 【为什么是 1.70 而不是更小】它被两条不等式从两侧夹住：
        ///   下限：≥ 立牌宽（当前最宽的是孢子兽 1.370）—— 否则两只立牌**叠在一起**看不出来是两只
        ///   上限：≤ 2×(1.95 − 立牌宽/2) = 2×(1.95 − 0.685) = 2.53 —— 否则最外侧那只插墙
        /// 取 1.70 落在中间，两侧都有余量。
        /// 【为什么不是 0.85（S16 的值）】0.85 < 1.370，两只敌人的立牌互相压掉一大块。
        /// S16 把它收紧成 0.85 是因为上面那条差 2 倍的推导，见 EnemyBillboardWidthBudget。
        /// </summary>
        public const float CorridorEnemySpacing = 1.70f;

        /// <summary>配对"必须"超过的距离 = 2 × 半径。等于它就刚好相切，取严格大于。</summary>
        public static float RequiredPairDistance { get { return TriggerRadius * 2f; } }

        /// <summary>
        /// 体检整张节点表。返回的每一项都能直接打进启动日志。
        ///
        /// 【2026-10-17 起多了一层：分排】
        /// 横排节点的触发半径**不是** TriggerRadius，而是由排内间距反推出来的
        /// （见 NodeRowMath.RadiusForRow）。所以这里先分排、拿到每个节点自己的半径，
        /// 再拿"这一对两个半径之和"去比间距 —— 不能再用一个全局半径套全表。
        /// </summary>
        public static NodeLayoutCheck Check(List<MapNodeSpec> nodes)
        {
            NodeLayoutCheck r = new NodeLayoutCheck();
            r.RequiredPairDistance = RequiredPairDistance;
            r.MinPairDistance = float.MaxValue;
            r.MinSpawnDistance = float.MaxValue;

            if (nodes == null || nodes.Count == 0) return r;

            // ——— 先分排，拿到每个节点的触发半径 ———
            List<NodeRow> rows = NodeRowMath.Group(nodes);

            float[] radius = NodeRowMath.RadiusPerNode(nodes);

            for (int k = 0; k < rows.Count; k++)
            {
                NodeRow row = rows[k];
                if (!row.Ok) r.RowProblems++;
                if (row.BlockedCount > r.MaxBlockedInRow) r.MaxBlockedInRow = row.BlockedCount;
                if (row.IsGate)
                {
                    r.GateRows++;
                    r.GateIsLast = k == rows.Count - 1;   // 守门排必须是最后一批
                    r.GateZ = row.Z;
                }
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                MapNodeSpec a = nodes[i];
                if (a == null) continue;

                if (a.Kind == MapNodeKind.Blocked) r.BlockedTotal++;

                if (System.Math.Abs(a.OffsetX) > MaxLateralOffset) r.OutOfCorridor++;

                float spawn = Sqr(a.OffsetX, a.OffsetZ);
                if (spawn < r.MinSpawnDistance)
                {
                    r.MinSpawnDistance = spawn;
                    r.NearestToSpawn = a.Id;
                }

                for (int j = i + 1; j < nodes.Count; j++)
                {
                    MapNodeSpec b = nodes[j];
                    if (b == null) continue;

                    // × 节点没有触发圆，不参与"两个圆会不会重叠"
                    if (a.Kind == MapNodeKind.Blocked || b.Kind == MapNodeKind.Blocked) continue;

                    float d = (float)System.Math.Sqrt(Sqr(a.OffsetX - b.OffsetX, a.OffsetZ - b.OffsetZ));
                    if (d < r.MinPairDistance)
                    {
                        r.MinPairDistance = d;
                        r.WorstPair = a.Id + " × " + b.Id;
                    }

                    float margin = d - (radius[i] + radius[j]);
                    if (margin < r.MinPairMargin)
                    {
                        r.MinPairMargin = margin;
                        r.TightestPair = a.Id + " × " + b.Id;
                        r.TightestRadiusA = radius[i];
                        r.TightestRadiusB = radius[j];
                    }

                    if (margin <= 0f) r.PairsTooClose++;
                }
            }

            if (r.MinPairDistance == float.MaxValue) r.MinPairDistance = 0f;
            if (r.MinPairMargin == float.MaxValue) r.MinPairMargin = 0f;

            r.MinSpawnDistance = (float)System.Math.Sqrt(r.MinSpawnDistance);
            return r;
        }

        /// <summary>体检结果转成一段可直接进日志的多行文本。</summary>
        public static string Report(List<MapNodeSpec> nodes)
        {
            NodeLayoutCheck c = Check(nodes);
            StringBuilder sb = new StringBuilder();

            sb.Append("· 单排触发半径 ").Append(TriggerRadius.ToString("0.00"))
              .Append(" 米；横排的半径按排内间距反推（三并排时只有 ")
              .Append(NodeRowMath.RadiusForRow(3, NodeRowMath.RowBillboardWidthBudget + NodeRowMath.MinIconGap)
                      .ToString("0.000")).Append(" 米）\n");

            sb.Append(NodeRowMath.Report(nodes));

            sb.Append("· 余量最小的一对：").Append(c.TightestPair)
              .Append("  相距 ").Append(c.MinPairDistance.ToString("0.000")).Append(" 米")
              .Append("，两边半径 ").Append(c.TightestRadiusA.ToString("0.000"))
              .Append(" + ").Append(c.TightestRadiusB.ToString("0.000"));

            if (c.PairsTooClose > 0)
            {
                sb.Append("  ← ✗ 有 ").Append(c.PairsTooClose)
                  .Append(" 对半径重叠：玩家站在重叠区会**同帧**踩到两个，其中一个会被安全点静默丢弃而永久哑掉");
            }
            else
            {
                sb.Append("  ✓ 余量 ").Append(c.MinPairMargin.ToString("0.000")).Append(" 米");
            }
            sb.Append('\n');

            sb.Append("· × 节点 ").Append(c.BlockedTotal).Append(" 个；同一排最多 ")
              .Append(c.MaxBlockedInRow).Append(" 个");

            if (c.GateRows > 1)
            {
                sb.Append("  ← ✗ 有 ").Append(c.GateRows)
                  .Append(" 排守门排（全图只许一排，否则关卡变成一道走廊税）");
            }
            else if (c.GateRows == 1 && !c.GateIsLast)
            {
                sb.Append("  ← ✗ 守门排在 z=").Append(c.GateZ.ToString("0.0"))
                  .Append("，但后面还有路 —— 门应该开在最后");
            }
            else if (c.GateRows == 1)
            {
                sb.Append("  ✓（普通排 ≤ 1；守门排 z=").Append(c.GateZ.ToString("0.0"))
                  .Append(" 为「× / 活 / ×」）");
            }
            else if (c.BlockedTotal > 0)
            {
                sb.Append("  ✓（≤ 1）");
            }
            sb.Append('\n');

            sb.Append("· 离出生点最近：").Append(c.NearestToSpawn)
              .Append("  ").Append(c.MinSpawnDistance.ToString("0.000")).Append(" 米");

            if (c.MinSpawnDistance <= TriggerRadius)
            {
                sb.Append("  ← ✗ 开局就站在触发区里（一按 Play 立刻弹模态）");
            }
            sb.Append('\n');

            sb.Append("· 横向偏移超限（> ").Append(MaxLateralOffset.ToString("0.00"))
              .Append(" 米会插进 ").Append(CorridorHalfWidth.ToString("0.00")).Append(" 米半宽的墙里）：")
              .Append(c.OutOfCorridor).Append(" 个");

            return sb.ToString();
        }

        private static float Sqr(float x, float z) { return x * x + z * z; }
    }
}
