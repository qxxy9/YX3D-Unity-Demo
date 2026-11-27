// L3 编排层 · 地图节点定义（纯 C#）
//
// 描述"场景里有哪几个节点、各自由什么触发、摆在哪儿"。
//
// 【为什么要有这张表】
// S4 之前 GameFlowHost 是"一个节点写一个 SpawnXxxNode 方法"——
// 加一个宝箱节点就得再写一个方法、再改一次 Start。那是"加内容要改表现层代码"。
// 有了这张表之后：**加一个地图节点 = 往表里加一条**，
// GameFlowHost 只负责把表实例化成方块，它不需要知道有哪些节点。
//
// 【位置为什么用裸 float 而不是 Vector2】
// 本文件属于纯 C# 层（headless 会编译它），而 Vector2 来自 UnityEngine。
// 位置本来就是关卡数据、不是表现逻辑，用两个 float 没有任何损失。

namespace Yx3d.Orchestration
{
    /// <summary>
    /// 场景节点的种类。
    /// 注意它和"事件定义"是两回事：同一份"休息处"定义可以摆在场景里的多个位置，
    /// 各自消耗、各自独立 —— 所以节点 id 与事件定义 id 必须分开传。
    /// </summary>
    public enum MapNodeKind
    {
        Enemy = 0,
        Event = 1,

        /// <summary>
        /// 禁止通行（2026-10-17 加，用户要求）：**不是**一个"踩上去会触发什么"的节点，
        /// 而是一块**真的挡路**的牌子 —— 它所在的那一段横向空间走不过去。
        ///
        /// 【为什么它必须进这个枚举，而不是在表现层偷偷画个红叉】
        /// "走不过去"是一条会影响**可达性**的语义：它决定了玩家能不能继续往下走。
        /// 那属于编排层该知道的事（和 Enemy / Event 一样是"这条路是什么"），
        /// 不像颜色、贴图那样只属于表现层。放进枚举之后，两条硬约束才能写成断言：
        ///   ① 一排最多一个 —— 否则一排可能被堵死（关卡锁死，玩家无路可走）
        ///   ② 它没有触发半径 —— 校验"间距 > 2×半径"时不能把它算进去
        /// </summary>
        Blocked = 2,

        /// <summary>
        /// 商店（S31）。和 Event 的区别不是"长什么样"，而是**进去之后是什么**：
        /// 事件是"给几个选项，选一个就走"；商店是一个可以反复操作、直到主动离开的场景。
        /// 所以它是独立的一种节点，不是 Event 的一个特例。
        /// </summary>
        Shop = 3,

        /// <summary>
        /// 精英战（S61）。和 Enemy 的差别**不是"打得更疼"**，而是它在地图上是一条
        /// **风险—回报**：同样的位置，你可以绕开（那一排通常还有事件），
        /// 走进去就得打一个血更厚、招式更狠的敌人，换一件遗物 + 双倍金币。
        ///
        /// 【为什么是独立种类，而不是 Enemy + 一个 rewardRelicCount=1】
        /// ① 立牌要不一样 —— "这是精英"必须在**走进去之前**就看得出来，
        ///    否则风险—回报根本不存在（玩家只有踩上去才知道）。
        /// ② 经济档位（GoldFor 的 elite 档）与掉落（遗物）要按种类取，
        ///    挂在"遭遇 id 里带 elite 字样"上只是**权宜**，它让命名成了规则的一部分。
        /// ③ 一局里"恰好几个精英"是一条可断言的地图规则（见 NodeMapGenerator.PlaceElite）。
        /// </summary>
        Elite = 4,

        /// <summary>
        /// Boss 节点（S61）。原先它就是一条 <see cref="Enemy"/>，靠 id == NodeIds.Boss 认出来 ——
        /// 于是"给它一张完全不同的立牌"这种纯表现层的事，被迫写成了"id 等于某个常量吗"。
        /// 种类分离之后：立牌、体型、日志、结算语气都能按种类分叉，而不用再猜 id。
        /// </summary>
        Boss = 5,
    }

    public sealed class MapNodeSpec
    {
        /// <summary>场景节点实例 id。"踩过一次就不再触发"按它记。</summary>
        public string Id;

        public MapNodeKind Kind;

        /// <summary>相对玩家出生点的水平偏移（米，x = 右侧，z = 前方）。y 由表现层射线吸附地面。</summary>
        public float OffsetX;
        public float OffsetZ;

        /// <summary>Kind = Enemy 时用：打哪场遭遇。否则为 null。</summary>
        public string EncounterId;

        /// <summary>Kind = Event 时用：用哪份事件定义（决定标题/描述/选项卡）。否则为 null。</summary>
        public string EventDefId;

        /// <summary>
        /// 打赢这个节点之后掉几件遗物（S25）。0 = 不掉。
        ///
        /// 【为什么是节点上的数据，而不是"打得过就打得出遗物"】
        /// 掉不掉是**这条路值不值得走**的一部分，和"这里打的是哪一场"同级别。
        /// 现在只有 boss 排的中间那个是 1 —— 于是"必须打 boss"这个几何结论
        /// 也顺带有了回报，而不是纯粹的过关税。
        /// 将来要做精英怪，就是这一格填 1、然后把遭遇换强一点，不用改任何代码。
        /// </summary>
        public int RewardRelicCount;

        public MapNodeSpec(string id, MapNodeKind kind, float offsetX, float offsetZ,
                           string encounterId, string eventDefId, int rewardRelicCount = 0)
        {
            Id = id;
            Kind = kind;
            OffsetX = offsetX;
            OffsetZ = offsetZ;
            EncounterId = encounterId;
            EventDefId = eventDefId;
            RewardRelicCount = rewardRelicCount;
        }

        public static MapNodeSpec Enemy(string id, float offsetX, float offsetZ, string encounterId,
                                        int rewardRelicCount = 0)
        {
            return new MapNodeSpec(id, MapNodeKind.Enemy, offsetX, offsetZ, encounterId, null, rewardRelicCount);
        }

        /// <summary>精英节点（S61）。和敌人节点同形，只是种类不同 —— 表现层据此换立牌、换体型。</summary>
        public static MapNodeSpec Elite(string id, float offsetX, float offsetZ, string encounterId,
                                        int rewardRelicCount = 1)
        {
            return new MapNodeSpec(id, MapNodeKind.Elite, offsetX, offsetZ, encounterId, null, rewardRelicCount);
        }

        /// <summary>Boss 节点（S61）。</summary>
        public static MapNodeSpec Boss(string id, float offsetX, float offsetZ, string encounterId,
                                       int rewardRelicCount = 1)
        {
            return new MapNodeSpec(id, MapNodeKind.Boss, offsetX, offsetZ, encounterId, null, rewardRelicCount);
        }

        /// <summary>
        /// 这个节点是不是"会进战斗"的那种。**所有按种类分叉的地方都该先问它** ——
        /// 加了 Elite / Boss 之后，`kind == Enemy` 不再等于"要打架"：
        /// 逐处去改那种判断，迟早会漏掉一处（漏掉的后果是玩家走进精英节点什么都不发生）。
        /// </summary>
        public static bool IsCombat(MapNodeKind kind)
        {
            return kind == MapNodeKind.Enemy || kind == MapNodeKind.Elite || kind == MapNodeKind.Boss;
        }

        public static MapNodeSpec Event(string id, float offsetX, float offsetZ, string eventDefId)
        {
            return new MapNodeSpec(id, MapNodeKind.Event, offsetX, offsetZ, null, eventDefId);
        }

        /// <summary>
        /// 禁止通行的节点：不触发任何东西，只挡路。
        /// EncounterId / EventDefId 都是 null —— 它没有"内容"，只有"位置"。
        /// </summary>
        /// <summary>商店节点。它没有"遭遇 id"也没有"事件定义 id" —— 货是进店时现组的。</summary>
        public static MapNodeSpec Shop(string id, float offsetX, float offsetZ)
        {
            return new MapNodeSpec(id, MapNodeKind.Shop, offsetX, offsetZ, null, null);
        }

        public static MapNodeSpec Blocked(string id, float offsetX, float offsetZ)
        {
            return new MapNodeSpec(id, MapNodeKind.Blocked, offsetX, offsetZ, null, null);
        }
    }
}
