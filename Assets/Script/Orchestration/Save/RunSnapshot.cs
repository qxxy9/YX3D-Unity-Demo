// L3 编排层 · 存档快照（纯 C#，S66）
//
// ————————————————————————————————————————————————
// 【粒度：节点级，不是回合级】
// ————————————————————————————————————————————————
// 这是用户定的规则，而且它比"回合级"更好：**把回合阶段机整个排除了**。
//
//   ① 在走廊里（没进节点）退出 → 存的是探索态：位置 + 已消耗节点 + 血量/牌组/遗物/金币。
//   ② 进了节点（战斗中）退出 → 只记"我压在这个节点上"，重进时**这场比赛从头开始**。
//
// 于是快照里没有任何"回合阶段、动画进度、事件流读指针"—— 那些东西只活在运行中的
// CombatState 里，永远不需要被序列化。代价是战斗中退出会丢掉这一场的进度，
// 而这正好也是玩家理解的方式（"我重打这一场"）。
//
// ————————————————————————————————————————————————
// 【为什么战斗种子必须锚定节点 id】
// ————————————————————————————————————————————————
// 规则 ② 意味着"打同一场"可以被重复进入。如果种子还按"第几场"派生（原来的写法），
// 那么"起手不好 → 退出 → 重进"就能换一副洗牌 —— 那是最廉价的 scum。
// 种子挂在节点上之后，同一个节点重进多少次都一样（见 CombatMode 与 StableHash）。
//
// ————————————————————————————————————————————————
// 【这里**不存**什么，以及为什么】
// ————————————————————————————————————————————————
//   · 敌人意图：由 Turn % 牌组长度推出，存了反而会分叉。
//   · 状态衰减规则 / 伤害管线：表驱动，属于代码不属于存档。
//   · 地图：由 seed 确定，重进时重新生成（同一 seed 必然同一张图，这是 NodeMapGenerator 的承诺）。
//   · 手牌/抽牌堆顺序：战斗中退出时整场重打，所以不需要。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    /// <summary>一局的存档快照。字段全是值类型/字符串，可直接序列化。</summary>
    public sealed class RunSnapshot
    {
        /// <summary>格式版本。改了字段语义就 +1，旧档据此拒绝加载（而不是读出半份垃圾）。</summary>
        public const int CurrentVersion = 1;

        public int Version = CurrentVersion;

        public int Seed;
        public int Act = 1;

        /// <summary>
        /// 这一局是不是黑夜（S113）。-1 = 旧档没记，回落全局勾选（见 RunContext.NightMode）。
        ///
        /// 【为什么加字段不升 Version】和 CharacterId / MaxHpPenalty 同一个理由：
        /// 缺这一行的旧档反序列化后保留字段初始化器（-1），而"-1 = 按玩家设置来"
        /// 正好就是旧档的行为。升 Version 会把玩家手上的档全部作废。
        /// </summary>
        public int NightMode = -1;

        /// <summary>
        /// 这一局是谁（S102，CharacterIds）。空 = 旧档（没有角色概念的那批），按默认角色读。
        ///
        /// 【为什么加字段而不是原地升 Version】加一个**可选**字段不会让旧档变得不可读：
        /// 缺这一行的旧档反序列化成空串，而"空串 = 默认角色"正好就是旧档唯一可能的答案。
        /// 升 Version 反而会把玩家手上的旧档全部作废，代价远大于收益。
        /// </summary>
        public string CharacterId = string.Empty;

        public int PlayerHp;
        public int PlayerMaxHp;
        public int Gold;

        /// <summary>
        /// 已经被诅咒遗物永久削掉的生命上限（S92）。
        ///
        /// 【为什么必须单独存】读档时上限是"基值 60 + 遗物修正"重算出来的，
        /// 只存 PlayerMaxHp 而不存这个数，会让"打过三场、上限只剩 57"在重进游戏后变回 60 ——
        /// 而那正是诅咒遗物唯一的代价。旧档没有这个字段 ⇒ 反序列化成 0，行为与从前一致。
        /// </summary>
        public int MaxHpPenalty;

        /// <summary>本局已经打过几场（只用于统计/日志；种子不再依赖它）。</summary>
        public int CombatCount;

        /// <summary>牌组（defId，含升级后的 *_plus）。**顺序不重要**，但保持稳定便于 diff。</summary>
        public List<string> Deck = new List<string>();

        /// <summary>遗物 id，按获取顺序。</summary>
        public List<string> Relics = new List<string>();

        /// <summary>已消耗的地图节点（整排消耗会一次写进多个）。</summary>
        public List<string> ResolvedNodes = new List<string>();

        /// <summary>玩家在场景里的位置（x / z / 朝向）。只在探索态有意义。</summary>
        public float PosX;
        public float PosZ;
        public float Yaw;

        /// <summary>
        /// 俯仰角（S68 补）。
        ///
        /// 【为什么必须单独存】视角朝向在 `PlayerData.CameraYaw/CameraPitch` 里，
        /// 而相机的 LateUpdate 只读这两个值 —— 给 Transform 写 rotation 一点用都没有。
        /// 少了它，读档后玩家会从"自己习惯的角度"变成"平视"（pitch 0），
        /// 表现为"我明明在往上看/往下看，读档后视角变了"。
        /// </summary>
        public float Pitch;

        /// <summary>
        /// 压在哪个节点上（null/空 = 在走廊里）。
        /// 非空时读档会**直接重新开这一场**，位置不参与。
        /// </summary>
        public string PendingNodeId;

        /// <summary>那一场打的是谁（冗余字段：地图由种子确定，但存下来便于排查）。</summary>
        public string PendingEncounterId;

        /// <summary>从运行中的局里取一份快照。位置由表现层提供（逻辑层不认识 Transform）。</summary>
        public static RunSnapshot Capture(RunContext run, float posX, float posZ, float yaw, float pitch,
                                          string pendingNodeId, string pendingEncounterId)
        {
            RunSnapshot s = new RunSnapshot();
            if (run == null) return s;

            s.Seed = run.Seed;
            s.Act = run.Act;
            s.NightMode = run.NightMode;
            s.CharacterId = run.CharacterId ?? string.Empty;
            s.PlayerHp = run.PlayerHp;
            s.PlayerMaxHp = run.PlayerMaxHp;
            s.MaxHpPenalty = run.MaxHpPenalty;
            s.Gold = run.Gold;
            s.CombatCount = run.CombatCount;

            s.Deck.AddRange(run.Deck);
            s.Relics.AddRange(run.Relics);

            // HashSet 的遍历顺序不稳定 —— 排序后再存，这样同一个局两次存盘得到同一份文本
            // （可 diff、可断言；也避免"同样的局两份存档不一样"这种吓人的现象）。
            s.ResolvedNodes.AddRange(run.ResolvedNodes);
            s.ResolvedNodes.Sort(System.StringComparer.Ordinal);

            s.PosX = posX;
            s.PosZ = posZ;
            s.Yaw = yaw;
            s.Pitch = pitch;
            s.PendingNodeId = pendingNodeId;
            s.PendingEncounterId = pendingEncounterId;

            return s;
        }

        /// <summary>
        /// 把快照写回一个**空**的局。返回 null = 成功，否则是拒绝原因。
        ///
        /// 【为什么要求"空局"】写回是"覆盖式"的：牌组/遗物/已消耗全是 Add。
        /// 在一个已经有内容的局上调用会让两局的数据叠在一起 —— 那不会报错，只会变成
        /// "读档之后牌组多了一倍"。所以这里先检查，再写。
        /// </summary>
        public string ApplyTo(RunContext run, IRelicCatalog relics)
        {
            if (run == null) return "目标为空";
            if (Version != CurrentVersion) return "存档版本 " + Version + " 与当前 " + CurrentVersion + " 不符";
            if (run.Deck.Count > 0 || run.Relics.Count > 0 || run.ResolvedNodes.Count > 0)
                return "目标局不是空的（读档必须在开新局之后立刻做）";

            run.Seed = Seed;
            run.Act = Act;

            // 黑夜：旧档是 -1，**不覆盖** —— 让宿主回落到玩家的全局勾选（与从前一致）。
            // 新档有明确值时一律按存档走：这一局的地图就是按它生成的。
            if (NightMode >= 0) run.NightMode = NightMode;

            // 角色：空串（旧档）时**不覆盖** —— run 上已经是开局装配好的默认角色，
            // 覆盖成空串只会让后面查角色表失败。
            if (!string.IsNullOrEmpty(CharacterId)) run.CharacterId = CharacterId;
            run.Gold = Gold;
            run.CombatCount = CombatCount;

            run.Deck.AddRange(Deck);

            if (relics == null) return "缺少遗物表";
            run.RelicCatalog = relics;

            // 逐件授予：它会重算 Stats（最大生命 / 能量 / 手牌上限）。
            // 直接把 id 塞进 Relics 会跳过重算 —— 表现就是"读档后血上限回到 60"。
            for (int i = 0; i < Relics.Count; i++) run.GrantRelic(Relics[i]);

            for (int i = 0; i < ResolvedNodes.Count; i++) run.ResolvedNodes.Add(ResolvedNodes[i]);

            // 永久上限代价必须在**授予遗物之后、写血量之前**落地：
            // 它参与 RecalculateStats，而血量要被新的上限夹一次。
            if (MaxHpPenalty > 0) run.SetMaxHpPenalty(MaxHpPenalty);

            // 血量最后写：它依赖上面重算出来的上限。高于上限时夹住（内容改过数值的旧档会这样）。
            int hp = PlayerHp;
            if (hp > run.PlayerMaxHp) hp = run.PlayerMaxHp;
            if (hp < 0) hp = 0;
            run.PlayerHp = hp;

            return null;
        }
    }
}
