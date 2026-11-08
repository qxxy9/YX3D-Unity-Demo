// L·内容层 · 战斗场地（纯 C#）
//
// ————————————————————————————————————————————————————————————
// 【这张表要解决什么】走廊里打架太挤
// ————————————————————————————————————————————————————————————
// 导入的关卡（exit-8）是一条 **全程净宽 3.5 米** 的折线走廊。
// 实测（2026-10-16，撒 0.5 米格点 + 玩家体积 CheckBox）：整层能放下的
// **最大正方形空地只有 3×3 米** —— 没有房间，只有走廊。
//
// 于是"敌人并排站开"这件事被走廊宽度死锁：两个立牌各约 1.3 米宽，
// 间距只能收到 0.85 米才不插墙（`NodeLayout.EnemyBillboardWidthBudget`）。
// 画面上就是"两只敌人挤在玩家脸上"。
//
// ————————————————————————————————————————————————————————————
// 【唯一解法的几何条件（这不是偏好，是推导）】
// ————————————————————————————————————————————————————————————
// 走廊尽头（z≈26~28.5）有一个 **T 形交叉口**：沿 X 方向铺开 **15 米** 地面。
// 但关键在于**它只有从主走廊看过去时才是宽的**：
//
//   玩家在主走廊里（朝 +Z）看 → 横向 = X 轴 → 敌人排面落在交叉口 ⇒ 15 米可用
//   玩家走进交叉口后（朝 ±X）→ 横向变成 Z 轴 → 又只剩 3.5 米
//
// 所以"战斗搬到宽处"**不能**靠把玩家瞬移过去：瞬移会跳过沿途的节点，
// 而且一旦玩家站在交叉口里、朝向任意，那块宽地面就不在他侧面了。
// 正确做法是：**玩家留在走廊口，敌人站到交叉口那块宽地面上**。
//
// ————————————————————————————————————————————————————————————
// 【和 NodeLayout 的关系】
// ————————————————————————————————————————————————————————————
// NodeLayout 管的是"节点别互相重叠"（一条会因为**破坏而永久哑掉**的规则）；
// 本文件管的是"敌人排面放不放得下"。两者都是"破了不报错、只在画面上难看"的那种，
// 所以都由纯函数表达、由无头断言钉住（场景 R）。
//
// 与 NodeBillboardMath.CorridorOverflow 同一个符号约定：
// **Overflow > 0 = 插进墙里**（正值就是超出量，负值就是余量）。

using System;

namespace Yx3d.Content
{
    /// <summary>
    /// 一处"战斗场地"：敌人排面的位置、间距，以及那块地面的实测可用尺寸。
    ///
    /// 坐标全部是**相对玩家出生点**的水平偏移（与 MapNodeSpec 同一约定），
    /// 这样改出生点或挪关卡时不用逐个改数。
    /// </summary>
    public sealed class CombatArena
    {
        public string Id;

        /// <summary>给人看的名字（进日志用）。</summary>
        public string DisplayName;

        /// <summary>
        /// 敌人排面的横向中心（相对出生点，米）。
        ///
        /// 【★ 它不能随便放在"地最宽的地方"（S17 出图踩到的坑）】
        /// 更靠左确实地板更多，但**看得见**的地板没那么多 —— 视线会被**走廊自己的墙角**挡住。
        /// 玩家还没走出走廊口时，能看到的范围是一个以墙角为界的锥形；
        /// 太靠外的敌人会有一半藏在墙后面（第一版出图就是这样，左边的黏液怪只剩半只）。
        /// 所以这个数必须满足 ArenaMath.VisibleSpan 的约束，见场景 R12/R13。
        /// </summary>
        public float EnemyLineOffsetX;

        /// <summary>敌人排面的纵向位置（相对出生点，米）。**必须是绝对的** —— 见头注释。</summary>
        public float EnemyLineOffsetZ;

        /// <summary>
        /// 走廊口在哪儿（相对出生点，米）：走到这里之后两侧墙面就没了。
        /// 【为什么要这个数】它就是"视线锥"的顶点所在 —— 可视范围全靠它算。
        /// </summary>
        public float MouthOffsetZ;

        /// <summary>走廊在口处的左墙 / 右墙（相对出生点，米）。视线锥的两条边。实测 ±1.95。</summary>
        public float MouthLeftOffsetX = -1.95f;
        public float MouthRightOffsetX = 1.95f;

        /// <summary>战场地本身在排面处的左右墙（相对出生点，米）。实测：−13.65 / +1.95。</summary>
        public float EdgeLeftOffsetX = -13.65f;
        public float EdgeRightOffsetX = 1.95f;

        /// <summary>
        /// 相邻两个敌人的中心距（米）。**"宽"就来自这一个数**：
        /// 走廊里只能 0.85，这里可以 2.4。
        /// </summary>
        public float EnemySpacing;

        /// <summary>
        /// 敌人排面处地面的**实测可用半宽**（米）。不是设计值，是探针量出来的数
        /// —— 因为它是"排面能铺多开"的唯一上限。
        /// </summary>
        public float FloorHalfWidth;

        /// <summary>敌人排面处的净高（米，实测）。立牌高 1.45，低于它就会被顶棚切掉。</summary>
        public float ClearHeight;

        public bool IsValid { get { return !string.IsNullOrEmpty(Id) && EnemySpacing > 0f; } }
    }

    /// <summary>
    /// 敌人排面的纯几何。**全部是纯标量** —— 所以能被无头断言直接钉住（场景 R）。
    ///
    /// 【为什么不散在 GameFlowHost 里】表现层那个类是 MonoBehaviour，
    /// 无头工程编译不了。而"排面会不会插墙"这件事恰恰是**不会报错的**那一类，
    /// 只靠眼睛看不出来（S16 的教训：写死的 1.7 米间距没人验过，直到用户撞见）。
    /// </summary>
    public static class ArenaMath
    {
        /// <summary>
        /// 一排敌人的横向偏移（居中对齐）。
        /// 1 个 → [0]；2 个 → [−s/2, +s/2]；3 个 → [−s, 0, +s]。
        /// </summary>
        public static float[] LateralOffsets(int count, float spacing)
        {
            if (count <= 0) return new float[0];

            float[] r = new float[count];
            for (int i = 0; i < count; i++)
            {
                r[i] = (i - (count - 1) * 0.5f) * spacing;
            }
            return r;
        }

        /// <summary>
        /// 两个立牌**刚好边挨边**的中心距。小于它，两块贴图就会互相压掉一块。
        ///
        /// 【为什么按宽度和的一半，而不是各自宽度】立牌是**各自的中心**对齐到偏移点的，
        /// 所以 A 的右边缘在 +wA/2、B 的左边缘在 −wB/2，两者相距中心 s。
        /// 不重叠的条件就是 s ≥ wA/2 + wB/2 —— 宽度不同时必须各取一半。
        /// </summary>
        public static float MinSpacingWithoutOverlap(float widthA, float widthB)
        {
            return ((widthA < 0f ? 0f : widthA) + (widthB < 0f ? 0f : widthB)) * 0.5f;
        }

        /// <summary>
        /// 在给定地面上，**最多能站几只互不重叠**的敌人。
        ///
        /// 取"间距 = 立牌宽"（刚够不重叠）代入 ①：count·宽/2 ≤ 地面半宽 ⇒ count ≤ 2·半宽/宽。
        /// 这个数是"这块地到底能摆多大一场仗"的直接答案，比单报一个米数直观得多。
        /// 实测：走廊（半宽 1.95、立牌 1.37）⇒ **2 只**；交叉口（半宽 3.90）⇒ **5 只**。
        /// </summary>
        public static int MaxEnemiesWithoutOverlap(float billboardWidth, float floorHalfWidth)
        {
            if (billboardWidth <= 0f || floorHalfWidth <= 0f) return 0;
            return (int)Math.Floor(floorHalfWidth * 2f / billboardWidth);
        }

        /// <summary>
        /// 站在 (playerX, playerZ) 望向 z = lineZ 那条排面时，**视线被走廊口的墙角挡住之后
        /// 还看得见**的横向范围。
        ///
        /// 【为什么"地板在那儿"不等于"看得见"——S17 出图的血泪】
        /// 交叉口沿 X 铺开 15 米，但玩家站在走廊里时，视野是一个以**走廊口墙角**为界的锥形：
        /// 越往两侧，视线越早被自己这条走廊的墙吃掉。第一版把排面中心放在 −2.0，
        /// 出图一看：最左边那只黏液怪有一半藏在左墙后面。
        ///
        /// 几何很简单：从玩家穿过墙角 (mouthLeftX, mouthZ) 的那条射线，
        /// 延长到 lineZ 上就是可见边界。t = (lineZ − playerZ) / (mouthZ − playerZ)。
        ///
        /// 【为什么用"最早停下的位置"来算】战斗一触发就锁移动，所以玩家通常停在
        /// **刚进触发半径**那一点，而不是节点中心。那是最坏情况，也是常见情况。
        /// </summary>
        public static void VisibleSpan(float playerX, float playerZ, float lineZ, float mouthZ,
                                       float mouthLeftX, float mouthRightX,
                                       float edgeLeftX, float edgeRightX,
                                       out float left, out float right)
        {
            left = edgeLeftX;
            right = edgeRightX;

            float denom = mouthZ - playerZ;
            if (denom <= 0.001f) return;              // 已经站到口上或口外：整块场地都看得见

            float t = (lineZ - playerZ) / denom;
            if (t <= 0f) return;

            float l = playerX + (mouthLeftX - playerX) * t;
            float r = playerX + (mouthRightX - playerX) * t;

            if (l > left) left = l;
            if (r < right) right = r;
        }

        /// <summary>
        /// **触发圆上取最坏**之后仍然看得见的横向范围（对所有 θ 取交集）。
        ///
        /// 【为什么不能只算一个位置】战斗一触发就锁移动，所以玩家的停机位是**触发圆上的任意一点**，
        /// 不是节点中心 —— 玩家贴着左墙走、在圆的侧面触发，看到的范围比站在中间小。
        /// 只在"节点正前方"算一次，等于赌玩家一定走中线。
        ///
        /// 【为什么是交集而不是并集】要保证的是"**不管**从哪儿触发都看得见"，
        /// 所以取所有可达位置里最紧的那条边界：
        ///   左边界 = max(l)，右边界 = min(r)。
        /// </summary>
        public static void VisibleSpanWorstCase(float nodeZ, float triggerRadius, CombatArena arena,
                                                out float left, out float right)
        {
            left = float.MinValue;
            right = float.MaxValue;

            if (arena == null || triggerRadius <= 0f) { left = 0f; right = 0f; return; }

            const int Samples = 360;                       // 每 1°
            for (int i = 0; i < Samples; i++)
            {
                double th = i * (System.Math.PI * 2.0 / Samples);
                float px = triggerRadius * (float)System.Math.Sin(th);
                float pz = nodeZ - triggerRadius * (float)System.Math.Cos(th);

                float l, r;
                VisibleSpan(px, pz, arena.EnemyLineOffsetZ, arena.MouthOffsetZ,
                            arena.MouthLeftOffsetX, arena.MouthRightOffsetX,
                            arena.EdgeLeftOffsetX, arena.EdgeRightOffsetX, out l, out r);

                if (l > left) left = l;
                if (r < right) right = r;
            }
        }

        /// <summary>
        /// 这一排敌人**离可见范围的边界还剩多少余量**（米，带符号）。
        /// 正 = 两侧都还空着；0 = 刚好卡住；负 = 有一段伸出去了（绝对值就是伸出多少）。
        ///
        /// 【为什么要单独有它，而不是拿 VisibleOverflow 取负】VisibleOverflow 在「两侧都够」
        /// 时返回 0（它是"出界量"，不是"余量"）。拿它取负当余量打印，会把 0.90 m 的空档
        /// 显示成「余量 0.00 m」，读起来正好是反的 —— "刚好卡住" vs "还很宽松"。
        /// 所以这里显式区分：要判"有没有出事"用 VisibleOverflow，要报"还剩多少"用本函数。
        /// </summary>
        public static float VisibleMargin(int count, float spacing, float billboardWidth,
                                          float lineCenterX, float visLeft, float visRight)
        {
            if (count <= 0) return visRight - visLeft;

            float half = (count - 1) * 0.5f * spacing
                         + (billboardWidth < 0f ? 0f : billboardWidth) * 0.5f;
            float lo = lineCenterX - half;
            float hi = lineCenterX + half;

            float mLo = lo - visLeft;      // 左侧空档（负 = 出界）
            float mHi = visRight - hi;     // 右侧空档（负 = 出界）
            return mLo < mHi ? mLo : mHi;
        }

        /// <summary>
        /// 这一排敌人有多少**伸出可见范围之外**（米）。> 0 就是有部分藏在墙后。
        /// 与 Overflow 同约定：正值 = 出界。
        /// </summary>
        public static float VisibleOverflow(int count, float spacing, float billboardWidth,
                                            float lineCenterX, float visLeft, float visRight)
        {
            float margin = VisibleMargin(count, spacing, billboardWidth,
                                         lineCenterX, visLeft, visRight);
            return margin < 0f ? -margin : 0f;
        }

        /// <summary>
        /// 这一排敌人需要的**最小半宽** = 最外侧的偏移 + 立牌半宽。
        /// 它必须 ≤ 地面可用半宽，否则最外侧那只有一半插进墙里。
        /// </summary>
        public static float RequiredHalfWidth(int count, float spacing, float billboardWidth)
        {
            if (count <= 0) return 0f;

            float maxOffset = (count - 1) * 0.5f * spacing;
            float half = (billboardWidth < 0f ? 0f : billboardWidth) * 0.5f;
            return maxOffset + half;
        }

        /// <summary>
        /// 超出量。**正值 = 插进墙里**（与 NodeBillboardMath.CorridorOverflow 同约定）。
        /// </summary>
        public static float Overflow(int count, float spacing, float billboardWidth, float floorHalfWidth)
        {
            if (count <= 0 || floorHalfWidth <= 0f) return 0f;
            return RequiredHalfWidth(count, spacing, billboardWidth) - floorHalfWidth;
        }

        /// <summary>放不放得下。</summary>
        public static bool Fits(int count, float spacing, float billboardWidth, float floorHalfWidth)
        {
            return Overflow(count, spacing, billboardWidth, floorHalfWidth) <= 0f;
        }

        /// <summary>
        /// 在给定地面上，最多能排开几个（间距不变）。用于日志：
        /// "这块地够站 5 个，这场 2 个" —— 一眼看出还有多少空间没用上。
        /// </summary>
        public static int MaxCount(float spacing, float billboardWidth, float floorHalfWidth)
        {
            if (spacing <= 0f || floorHalfWidth <= 0f) return 0;

            float half = (billboardWidth < 0f ? 0f : billboardWidth) * 0.5f;
            float room = floorHalfWidth - half;
            if (room < 0f) return 0;

            return (int)Math.Floor(room * 2f / spacing) + 1;
        }

        /// <summary>
        /// 在给定地面上，间距最多能拉到多少（只排 count 个）。
        /// 这个数用来回答"这块地到底有多宽" —— 比单独报一个米数直观。
        /// </summary>
        public static float MaxSpacing(int count, float billboardWidth, float floorHalfWidth)
        {
            if (count <= 1) return floorHalfWidth * 2f;

            float half = (billboardWidth < 0f ? 0f : billboardWidth) * 0.5f;
            float room = floorHalfWidth - half;
            if (room < 0f) return 0f;

            return room * 2f / (count - 1);
        }

        // ————————————————————————————————————————————————
        //  S28：居中 / 统一落地平面 / 取景
        //
        //  这三件事原来分别散在三个地方：
        //    · "排面中心"是 Content 里手填的常数（−1.26），对不对靠场景 R13 盯着；
        //    · "落在地面"是每个敌人各自射线吸附（谁脚下有什么就站什么高度）；
        //    · "看不看得见"只有一张出图，以及"角张在 15°~45°"这种半手工的断言。
        //  它们的共同点是**破了不报错**，所以全部收成纯函数，由无头断言直接钉住。
        // ————————————————————————————————————————————————

        /// <summary>可见范围的中点 = **场地中央**。排面就摆这里，两侧留白才相等。</summary>
        public static float CenterOfSpan(float left, float right)
        {
            return (left + right) * 0.5f;
        }

        /// <summary>
        /// 名牌锚点的高度比例（相对立牌高度）。1.02 = 刚好在头顶上一点。
        ///
        /// 【为什么放在 Content，而不是 EnemyView 里】名牌锚点同时被两处用到：
        ///   · 表现层 `EnemyView.PlateAnchorWorld` —— 真正决定名牌挂在哪儿；
        ///   · 取景体检 `GameFlowHost.CheckEnemyFraming` + 场景 R19 —— 判断"会不会跑出画面"。
        /// 两处各写一个 1.02 就会悄悄漂移，而漂移的表现只是"体检说在画面内、实际跑出去了"，
        /// 属于查起来最费劲的那种。所以定义放在最底层（Content），两边都引它。
        /// </summary>
        public const float PlateAnchorHeightRatio = 1.02f;

        /// <summary>
        /// 一排敌人允许的最大落地高度差（米）。
        /// 【为什么是 0.20】立牌高 1.45，脚底差 0.2 米在 4 米外看在画面里约 30 像素 ——
        /// 已经能看出"一个站在台阶上"，但还不至于让名牌上下错位到互相压住。
        /// 超过这个数就不是"地不平"可以糊过去的事了：要么把排面挪到平地上，
        /// 要么承认这是一处高低台并让镜头去适配。
        /// </summary>
        public const float MaxHeightSpread = 0.20f;

        /// <summary>
        /// 本场的**统一落地高度**：各槽支撑高度取**中位数**，并给出离这个平面最远的那个槽差多少。
        ///
        /// 【为什么是中位数，不是最大 / 最小 / 平均】
        ///   · 取最大：只要有一槽压在台阶上，其余敌人全体悬空（最刺眼的错法）；
        ///   · 取最小：台阶上那只陷进地里（而且半截腿会被地板切掉）；
        ///   · 取平均：**一个坏样本就能拖偏全场** —— 射线打到一只箱子、或者打在敌人自己的
        ///     碰撞体上，平均高度立刻歪，而且不报错；
        ///   · 取中位数：单个坏样本不改变结果，多数敌人贴地，偏差由 maxDeviation 报出来。
        ///
        /// 【为什么不是"每个敌人各自贴地"】各自贴地看起来最正确，实际会得到一排参差不齐的
        /// 立牌：名牌跟着各自的高度走，镜头还要去迁就一条斜线。本项目的战斗排面是**一条线**，
        /// 所以落地面也必须是**一个平面**。
        /// </summary>
        public static float FormationPlane(float[] supports, out float maxDeviation)
        {
            maxDeviation = 0f;
            if (supports == null || supports.Length == 0) return 0f;

            float[] sorted = new float[supports.Length];
            Array.Copy(supports, sorted, supports.Length);
            Array.Sort(sorted);

            int n = sorted.Length;
            float plane = (n % 2 == 1)
                ? sorted[n / 2]
                : (sorted[n / 2 - 1] + sorted[n / 2]) * 0.5f;

            for (int i = 0; i < n; i++)
            {
                float d = supports[i] - plane;
                if (d < 0f) d = -d;
                if (d > maxDeviation) maxDeviation = d;
            }

            return plane;
        }

        /// <summary>高低差要不要告警（> 0 = 超了，数值就是超了多少米）。</summary>
        public static float HeightSpreadExcess(float maxDeviation)
        {
            return maxDeviation - MaxHeightSpread;
        }

        /// <summary>取景体检的结果。字段全是标量，方便直接打印成一行日志。</summary>
        public struct FramingReport
        {
            /// <summary>有点落在相机背后 —— 那种点根本没法投影到屏幕上。</summary>
            public bool AnyBehind;

            /// <summary>所有点都在安全区里（= 名牌不会被推出屏幕）。</summary>
            public bool AllInside;

            /// <summary>水平方向最"贴边"的比例：|x| / 半宽。1.0 = 刚好在边缘。</summary>
            public float MaxHorizRatio;

            /// <summary>竖直方向最"贴边"的比例：|y| / 半高。1.0 = 刚好在边缘。</summary>
            public float MaxVertRatio;

            /// <summary>最紧的那个点的下标（出问题时就是它，日志里直接报）。</summary>
            public int TightestIndex;

            /// <summary>判定用的安全比例（0.9 = 只允许用到 90% 的画面）。</summary>
            public float SafeRatio;
        }

        /// <summary>
        /// 相机站在 (camX,camY,camZ)、看向 (lookX,lookY,lookZ) 时，给定的一组世界点
        /// **是不是全都落在画面里**（并且留有 safeRatio 的余量）。
        ///
        /// 【为什么要自己算，而不是等出图看】"敌人有一只没在画面里"最容易发生在
        /// 改了间距 / 改了立牌高 / 改了触发半径之后 —— 这些都**不会报错**，
        /// 只会让某只敌人的名牌跑到屏幕外，而玩家会以为"那敌人没意图"。
        ///
        /// 【★ Unity 的 fieldOfView 是**竖直**方向的】
        /// 这一点在本项目里已经被误用过一次：场景 R11 里写「60° 视场 ⇒ 排面占屏幕宽 51%」，
        /// 那是把 60° 当水平算的。16:9 下竖直 60° 对应的水平视场是
        /// 2·atan(tan30° × 16/9) ≈ **91.4°**，真实占比只有 33%。
        /// 结论（"装得下"）没错，但**比例报错了**，于是"余量还有多少"的直觉是错的。
        /// 这里把竖直/水平分开：tanV = tan(fov/2)，tanH = tanV × aspect。
        /// </summary>
        public static FramingReport CheckFraming(
            float camX, float camY, float camZ,
            float lookX, float lookY, float lookZ,
            float verticalFovDeg, float aspect,
            float[] xs, float[] ys, float[] zs,
            float safeRatio)
        {
            FramingReport r;
            r.AnyBehind = false;
            r.AllInside = true;
            r.MaxHorizRatio = 0f;
            r.MaxVertRatio = 0f;
            r.TightestIndex = -1;
            r.SafeRatio = safeRatio;

            if (xs == null || ys == null || zs == null) { r.AllInside = false; return r; }

            int n = xs.Length;
            if (n == 0 || n > ys.Length || n > zs.Length) { r.AllInside = false; return r; }

            // 视线基（右手系，与 Unity 一致：forward / right / up）
            float fx = lookX - camX, fy = lookY - camY, fz = lookZ - camZ;
            float flen = (float)Math.Sqrt(fx * fx + fy * fy + fz * fz);
            if (flen < 0.0001f) { r.AllInside = false; return r; }
            fx /= flen; fy /= flen; fz /= flen;

            // right = normalize(cross(worldUp, forward))：up=(0,1,0) ⇒ (fz, 0, −fx)
            float rx = fz;
            float ry = 0f;
            float rz = -fx;
            float rlen = (float)Math.Sqrt(rx * rx + rz * rz);
            if (rlen < 0.0001f)                   // 正上/正下看：right 退化，随便取一个
            {
                rx = 1f; ry = 0f; rz = 0f; rlen = 1f;
            }
            rx /= rlen; rz /= rlen;

            // up' = cross(forward, right)
            float ux = fy * rz - fz * ry;
            float uy = fz * rx - fx * rz;
            float uz = fx * ry - fy * rx;

            double tanV = Math.Tan(verticalFovDeg * Math.PI / 180.0 * 0.5);
            double tanH = tanV * aspect;
            if (tanV < 0.0001 || tanH < 0.0001) { r.AllInside = false; return r; }

            float worst = -1f;

            for (int i = 0; i < n; i++)
            {
                float dx = xs[i] - camX, dy = ys[i] - camY, dz = zs[i] - camZ;

                float depth = dx * fx + dy * fy + dz * fz;
                if (depth <= 0.01f) { r.AnyBehind = true; r.AllInside = false; }

                float px = dx * rx + dy * ry + dz * rz;
                float py = dx * ux + dy * uy + dz * uz;

                // 贴在相机平面上除以 0 会得到 Infinity —— 这正是"看不见"的极端情况，让它爆到比例里
                float hr = depth > 0.01f ? (float)(Math.Abs(px) / (depth * tanH)) : float.MaxValue;
                float vr = depth > 0.01f ? (float)(Math.Abs(py) / (depth * tanV)) : float.MaxValue;

                if (hr > r.MaxHorizRatio) r.MaxHorizRatio = hr;
                if (vr > r.MaxVertRatio) r.MaxVertRatio = vr;

                float tight = hr > vr ? hr : vr;
                if (tight > worst) { worst = tight; r.TightestIndex = i; }
                if (tight > safeRatio) r.AllInside = false;
            }

            return r;
        }
    }
}
