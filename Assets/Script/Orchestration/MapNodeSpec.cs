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
