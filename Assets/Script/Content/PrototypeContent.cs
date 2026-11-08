// 原型内容（代码内置）
//
// 【为什么现在是代码而不是 SO 资产】
// S3 的目标是"把闭环跑通"。SO 资产文件必须由 Unity 生成（需要先知道 CardDef.cs 的 script guid），
// 那会引入一个"你点一下、可能第一次就报错"的环节，反而拖慢验证。
// 而 L0/L1 的边界已经由 ICardLibrary 接口证明到位了 —— 这里手写 CardSpec 与
// CardDef(SO).ToSpec() 产出的东西完全同构。
//
// S4 已加：升级版卡牌、事件类节点表（休息处）、以及并行的 SO 数据层（Assets/Script/Data）。
// 本文件仍然是**默认路径** —— 点 Play 就能跑，不需要任何"先生成资产"的手工步骤。
// SO 资产是第二条路（用于在 Inspector 里改数值），两者产出同构的 CardSpec / EventNodeSpec。

using System.Collections.Generic;
using Yx3d.Logic;
using Yx3d.Orchestration;

namespace Yx3d.Content
{
    public static class CardIds
    {
        public const string Strike = "strike";
        public const string Bash = "bash";
        public const string Defend = "defend";

        // 升级版。命名约定"基础 id + _plus"，显示名带 '+'。
        // 约定本身不构成约束 —— 升级关系由 CardSpec.UpgradedIntoId 显式声明，命名只是方便人眼扫。
        public const string StrikePlus = "strike_plus";
        public const string BashPlus = "bash_plus";
        public const string DefendPlus = "defend_plus";

        public const string SlimeAttack = "slime_attack";
        public const string SlimeHeavy = "slime_heavy";

        // ——— 第二种敌人的行动卡（S10）———
        // 敌人行动卡也是普通 CardSpec，走的还是同一套效果种类（Damage / ApplyStatus）。
        // "加一种敌人"因此不需要任何新效果种类 —— 换数值组合就是新内容。
        public const string SporeTouch = "spore_touch";
        public const string SporeCloud = "spore_cloud";

        // ——— S29 三种新敌人的行动卡 ———
        //
        // 【为什么这里一个 EffectKind 都没新增】三种敌人的差异全部由
        // "Damage / Block / ApplyStatus 的组合与数值"表达：
        //   裂爪  → 一张牌里两条 Damage（= 两段，惩罚薄甲）
        //   祭司  → ApplyStatus（易伤 / 虚弱），自己也有一下低伤
        //   守卫  → Block（目标解析到 source，也就是它自己）+ ApplyStatus(Deferred)
        // 这条就是"加敌人 = 加数据"的现场证据：Logic 层一个字没改。
        public const string CrawlerRake = "crawler_rake";
        public const string CrawlerBite = "crawler_bite";

        public const string PriestCurse = "priest_curse";
        public const string PriestDrain = "priest_drain";
        public const string PriestWail = "priest_wail";

        public const string WardenSlam = "warden_slam";
        public const string WardenBulwark = "warden_bulwark";
        public const string WardenCharge = "warden_charge";
        public const string WardenQuake = "warden_quake";

        // ——— 战斗牌扩充（S7：给「战斗奖励三选一」提供够厚的牌池）———
        public const string Cleave = "cleave";
        public const string IronWave = "iron_wave";
        public const string Charge = "charge";
        public const string Flurry = "flurry";
        public const string Harden = "harden";
        public const string Corrode = "corrode";
        public const string Bandage = "bandage";

        public const string CleavePlus = "cleave_plus";
        public const string IronWavePlus = "iron_wave_plus";
        public const string ChargePlus = "charge_plus";
        public const string FlurryPlus = "flurry_plus";
        public const string HardenPlus = "harden_plus";
        public const string CorrodePlus = "corrode_plus";
        public const string BandagePlus = "bandage_plus";

        // ——— S30：能力牌（CardType.Power）———
        //
        // 【为什么能力牌能"只加数据"】能力 = 整场有效的自我强化。本项目里
        // `StatusKind.Strength` 的衰减是 `StatusDecay.None`（整场有效），
        // 于是"能力牌"就是一张「目标 = 自己 + 挂力量」的普通牌 ——
        // 不需要新效果种类，也不需要新的"持续效果"容器。
        //
        // 【和遗物的分工】遗物是"捡到的、没得选"；能力牌是"选的、还要花一回合打出去"。
        // 两条路改的是同一个 Strength，所以数值必须错开：遗物走 +1 的小步，能力牌走 +2 / +5。
        public const string Edge = "edge";
        public const string EdgePlus = "edge_plus";
        public const string Frenzy = "frenzy";
        public const string FrenzyPlus = "frenzy_plus";

        // ——— S30：把"多段"和"易伤"这两条已有机制交给玩家 ———
        public const string TwinCut = "twin_cut";
        public const string TwinCutPlus = "twin_cut_plus";
        public const string Gaze = "gaze";
        public const string GazePlus = "gaze_plus";
        public const string Breathe = "breathe";
        public const string BreathePlus = "breathe_plus";

        // 事件类卡牌（S4 起使用）
        public const string Rest = "rest";
        public const string Upgrade = "upgrade";
        public const string OpenChest = "open_chest";
        public const string LeaveChest = "leave_chest";

        /// <summary>
        /// "不想要"的那个选项（事件类空效果卡）。
        /// 战斗奖励和局内发现共用它 —— 语义都是"放弃这次选择"，措辞「略过」两边都读得通。
        /// </summary>
        public const string SkipReward = "skip_reward";

        /// <summary>
        /// 「发现」牌（S8）：打出它 = 从池里现场抽几张，选一张进**本场战斗的手牌**。
        /// 它本身不带任何效果，只声明用哪个池（见 PrototypeContent.BuildLibrary）。
        /// </summary>
        public const string Discover = "discover";
    }

    public static class EncounterIds
    {
        public const string Slime = "slime_encounter";

        /// <summary>双敌遭遇（S10）。它和上面那场**没有类型上的差别** —— 只是一串更长的敌人 id。</summary>
        public const string Pack = "slime_pack";

        /// <summary>
        /// **同种**双敌（S13）。和上面那场唯一的差别是：两串敌人 id 是**同一个种类**。
        /// 此前这会让两只共用同一个参战者 id（死亡事件少发、单体牌点到第二只打第一只、
        /// AOE 的第二条伤害事件被去重吃掉）—— 弱怪池最典型的配置恰恰就是这个，
        /// 所以单独留一场专门盯它。
        /// </summary>
        public const string SlimePair = "twin_slimes";

        // ——— S29 ———
        /// <summary>裂爪爬虫单挑。新敌人第一次出现用它（一只、看得清动作）。</summary>
        public const string Crawler = "crawler_single";

        /// <summary>两只裂爪：每回合 2×3 打两遍，专门考"护甲够不够厚"。</summary>
        public const string CrawlerPair = "crawler_pair";

        /// <summary>祭司 + 黏液怪："先杀谁"的经典组合（不杀祭司，黏液怪那下会被易伤放大）。</summary>
        public const string PriestPack = "priest_pack";

        /// <summary>
        /// **boss 遭遇**（S29）。在此之前 boss 直接复用 `twin_slimes` —— 打完九个节点，
        /// 最后一战和路边的双黏液一模一样，是这个原型最扎眼的空洞。
        /// </summary>
        public const string BossWarden = "boss_warden";

    }

    /// <summary>
    /// 敌人种类 id（对应 IEnemyCatalog 里的 EnemySpec.Id）。
    /// 遭遇只引用它，不内联敌人定义 —— 这与卡牌"只认 string Id"是同一条原则。
    /// </summary>
    public static class EnemyIds
    {
        public const string Slime = "slime";
        public const string Spore = "spore";

        // S29：三种新敌人。id 用**英文描述**而不是编号 —— 它同时是立绘文件名
        // （Resources/Enemies/<id>.png），编号名会让"这张图是谁"要靠记忆。
        public const string Crawler = "crawler";
        public const string Priest = "priest";
        public const string Warden = "warden";

        // ——— S32：两种"有节奏"的敌人 ———
        //
        // 【加它们要解决什么】现有 5 种的每回合伤害都是 5~9，而你 60 血能站 7 回合、
        // 却能 3 回合清场 ⇒ 压力峰值永远到不了。这两个各提出一个新问题：
        /// <summary>腐蚀蛛：先削你的输出，再压重的一下。逼你"先处理它还是先挡"。</summary>
        public const string Corroder = "corroder";

        /// <summary>鼓胀囊：三拍循环，第三拍 16 点爆发。逼你"在爆发前解决"。</summary>
        public const string Bloater = "bloater";

        // ——— S33 ———
        /// <summary>荆棘守卫：立起荆棘（3 层）后撞人。多段牌在这里吃亏。</summary>
        public const string Thornback = "thornback";

        /// <summary>壁垒：奇数拍叠甲、偶数拍用 max(甲/2, 9) 砸人。越拖越疼。</summary>
        public const string Bulwark = "bulwark";

        /// <summary>低语者：上虚弱（让你打不疼）。</summary>
        public const string Whisperer = "whisperer";

        /// <summary>刻咒者：上易伤（让你挨得重）。</summary>
        public const string Hexer = "hexer";
    }

    /// <summary>
    /// 场景节点的 id。
    ///
    /// 【S19：从"一个个起名字"改成"按位置自动命名"】
    /// 节点从 8 个变成 27 个（三层 × 三轮 × 三个）。继续手写 node_chest_04 这种名字，
    /// 既记不住、也没法一眼看出它在哪一排；而 <c>node_r3r</c> 就是"第三排右边"。
    ///
    /// 【唯一的例外是 boss】它必须有一个稳定的名字：它是唯一一场打到交叉口宽地面的
    /// 战斗（见 ArenaForNode），名字跟着内容走比跟着坐标走安全。
    /// </summary>
    public static class NodeIds
    {
        /// <summary>守门排中间那个：boss。摆在最后一排，左右各一个 ×。</summary>
        public const string Boss = "node_boss";

        /// <summary>
        /// 第 <paramref name="row"/> 排（从 1 数）、<paramref name="slot"/> 位（l / c / r）。
        /// 例：<c>At(3, 'r') == "node_r3r"</c>。
        /// </summary>
        public static string At(int row, char slot)
        {
            return "node_r" + row + slot;
        }

        // ————————————————————————————————————————————————
        //  测试入口（不是"这批节点的名字"，而是"表里第一个某类节点"）
        // ————————————————————————————————————————————————
        //
        // 【为什么还留着这些旧名字】无头断言（HeadlessSim）那几十处要的是
        // "随便给我一个休息节点"，而不是"第 7 排左边那个"。按旧名字硬编码下标，
        // 每次重排节点表都要改十几处测试 —— 而那些测试真正关心的东西没变。
        //
        // 【代价要说清】它们是**指针**，重排之后指向的坐标会变。所以凡是断言里
        // 依赖具体 z 的地方，都改成从表里现查（NodeOffsetZ），不要假设这些常量在哪儿。
        public static readonly string EnemyNode = At(1, 'r');     // 第一个单敌
        public static readonly string RestSiteNode = At(1, 'l');  // 第一个休息处
        public static readonly string ChestNode = At(2, 'l');     // 第一个宝箱
        public static readonly string ChestNode2 = At(4, 'r');    // 第二个宝箱
        public static readonly string ShrineNode = At(2, 'r');    // 第一个问号
        public static readonly string EnemyNode2 = At(2, 'c');    // 异种双敌
        public static readonly string EnemyNode3 = Boss;          // 历史名字：现在就是 boss
        public static readonly string BlockedNode = At(1, 'c');   // 第一个 ×
    }

    /// <summary>事件类节点定义的 id（对应 EventNodeSpec.Id，与"场景里的哪个方块"无关）。</summary>
    public static class EventNodeIds
    {
        public const string RestSite = "event_rest_site";
        public const string Chest = "event_chest";

        /// <summary>问号事件。它的选项不写在这里，而是引用一份卡池。</summary>
        public const string Shrine = "event_shrine";
    }

    /// <summary>战斗场地的 id（对应 CombatArena.Id）。</summary>
    public static class ArenaIds
    {
        /// <summary>走廊尽头的 T 形交叉口 —— 实测唯一能横向铺开 15 米地面的一处。</summary>
        public const string Crossroads = "arena_crossroads";
    }

    /// <summary>遗物 id（S24）。命名统一带 relic_ 前缀，便于在日志里一眼分开"牌"与"遗物"。</summary>
    public static class RelicIds
    {
        public const string WornAmulet = "relic_worn_amulet";
        public const string BrassLantern = "relic_brass_lantern";
        public const string WidePouch = "relic_wide_pouch";
        public const string IronRing = "relic_iron_ring";
        public const string ThornCharm = "relic_thorn_charm";
        public const string HuntersMark = "relic_hunters_mark";
    }

    public static class PrototypeContent
    {
        public const int PlayerMaxHp = 60;
        public const int EnergyPerTurn = 3;
        public const int HandSize = 5;

        /// <summary>开局随机给几件遗物。0 = 这一局没有遗物（等价于 S24 之前）。</summary>
        public const int StartingRelicCount = 2;

        public static InMemoryCardLibrary BuildLibrary()
        {
            List<CardSpec> cards = new List<CardSpec>();

            // ——— 玩家战斗牌 ———
            // 每张基础牌显式声明"升级后变成谁"。加一张可升级的牌 = 上面加一个 id 常量、
            // 这里加两个 CardSpec（本体 + 升级版），不需要动任何逻辑。
            CardSpec strike = new CardSpec(CardIds.Strike, "打击", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 6) });
            strike.UpgradedIntoId = CardIds.StrikePlus;
            cards.Add(strike);

            CardSpec bash = new CardSpec(CardIds.Bash, "重击", 2, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 8),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 2),
                });
            bash.UpgradedIntoId = CardIds.BashPlus;
            cards.Add(bash);

            CardSpec defend = new CardSpec(CardIds.Defend, "防御", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 5) });
            defend.UpgradedIntoId = CardIds.DefendPlus;
            cards.Add(defend);

            // ——— 升级版：UpgradedIntoId 留空 = 不可再升级（保证"升级"效果天然幂等）———
            cards.Add(new CardSpec(CardIds.StrikePlus, "打击+", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 9) }));

            cards.Add(new CardSpec(CardIds.BashPlus, "重击+", 2, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 10),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 3),
                }));

            cards.Add(new CardSpec(CardIds.DefendPlus, "防御+", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 8) }));

            // ——— 战斗牌扩充（S7）———
            //
            // 【一个刻意的发现】"多段伤害"**不需要新的效果种类** ——
            // 效果本来就是一张列表，三条 Damage 就是打三下，各自产出独立的 DamageDealtEvent。
            // 真正需要新效果种类的只有「蓄势」那种作用于**本回合资源**的（GainEnergy）。
            // 这条线因此更清楚了：换数值组合 = 加内容；换作用对象 = 加效果种类。

            CardSpec cleave = new CardSpec(CardIds.Cleave, "顺劈斩", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemyAll, new[] { new EffectSpec(EffectKind.Damage, 5) });
            cleave.UpgradedIntoId = CardIds.CleavePlus;
            cards.Add(cleave);

            // 护甲在前、伤害在后：先活下来再算账。顺序会体现在事件流里（BlockGained 在前）。
            CardSpec ironWave = new CardSpec(CardIds.IronWave, "铁流", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Block, 5),
                    new EffectSpec(EffectKind.Damage, 5),
                });
            ironWave.UpgradedIntoId = CardIds.IronWavePlus;
            cards.Add(ironWave);

            CardSpec charge = new CardSpec(CardIds.Charge, "蓄势", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.GainEnergy, 1),
                    new EffectSpec(EffectKind.Draw, 1),
                });
            charge.UpgradedIntoId = CardIds.ChargePlus;
            cards.Add(charge);

            CardSpec flurry = new CardSpec(CardIds.Flurry, "猛刺", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 3),
                    new EffectSpec(EffectKind.Damage, 3),
                    new EffectSpec(EffectKind.Damage, 3),
                });
            flurry.UpgradedIntoId = CardIds.FlurryPlus;
            cards.Add(flurry);

            CardSpec harden = new CardSpec(CardIds.Harden, "强韧", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 2) });
            harden.UpgradedIntoId = CardIds.HardenPlus;
            cards.Add(harden);

            CardSpec corrode = new CardSpec(CardIds.Corrode, "腐蚀", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 4),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Weak, 2),
                });
            corrode.UpgradedIntoId = CardIds.CorrodePlus;
            cards.Add(corrode);

            CardSpec bandage = new CardSpec(CardIds.Bandage, "包扎", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Heal, 6) });
            bandage.UpgradedIntoId = CardIds.BandagePlus;
            cards.Add(bandage);

            // ——— 扩充牌的升级版 ———
            cards.Add(new CardSpec(CardIds.CleavePlus, "顺劈斩+", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemyAll, new[] { new EffectSpec(EffectKind.Damage, 7) }));

            cards.Add(new CardSpec(CardIds.IronWavePlus, "铁流+", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Block, 6),
                    new EffectSpec(EffectKind.Damage, 6),
                }));

            cards.Add(new CardSpec(CardIds.ChargePlus, "蓄势+", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.GainEnergy, 1),
                    new EffectSpec(EffectKind.Draw, 2),
                }));

            cards.Add(new CardSpec(CardIds.FlurryPlus, "猛刺+", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 3),
                    new EffectSpec(EffectKind.Damage, 3),
                    new EffectSpec(EffectKind.Damage, 3),
                    new EffectSpec(EffectKind.Damage, 3),
                }));

            cards.Add(new CardSpec(CardIds.HardenPlus, "强韧+", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 3) }));

            cards.Add(new CardSpec(CardIds.CorrodePlus, "腐蚀+", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 5),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Weak, 3),
                }));

            cards.Add(new CardSpec(CardIds.BandagePlus, "包扎+", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Heal, 9) }));

            // ——— 敌人行动卡 ———
            cards.Add(new CardSpec(CardIds.SlimeAttack, "黏液撞击", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 7) }));

            cards.Add(new CardSpec(CardIds.SlimeHeavy, "黏液重压", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 11) }));

            // ——— 孢子兽的行动卡（S10）———
            // 第二只敌人的价值在于"打法不一样"：血少打得轻，但会往下挂虚弱。
            // 于是双敌遭遇逼玩家做取舍 —— 先清谁？（这也让 EnemyAll 那类牌第一次真正有意义。）
            cards.Add(new CardSpec(CardIds.SporeTouch, "孢子触碰", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 5) }));

            cards.Add(new CardSpec(CardIds.SporeCloud, "孢子云", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Weak, 2) }));

            // ——— 裂爪爬虫（S29）：多段低伤 ———
            //
            // 【一条牌里放两条 Damage 就是"两段"】不需要 Hits 字段 —— 每条 Damage 各自走一次
            // 伤害管线（各自吃护甲）。意图那边会把 Damage 合计、Hits 记 2，显示成「2 × 3」。
            // 玩法意义：它专门惩罚"护甲不够厚"——6 点护甲能挡掉 1×6，却挡不掉 2×3（每段各自扣甲）。
            cards.Add(new CardSpec(CardIds.CrawlerRake, "连环爪", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 3),
                    new EffectSpec(EffectKind.Damage, 3),
                }));

            cards.Add(new CardSpec(CardIds.CrawlerBite, "撕咬", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 8) }));

            // ——— 蚀骨祭司（S29）：双减益 ———
            //
            // 【为什么它自己几乎不打人】它的价值是"把玩家的防御/输出调低"，逼玩家先处理它。
            // 易伤让队友那一下变重、虚弱让玩家的反击变轻 —— 两只组合起来才有压力，
            // 所以它天然适合当"必须先杀的那个"，这是双敌遭遇的战术纵深。
            cards.Add(new CardSpec(CardIds.PriestCurse, "蚀骨咒", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 2) }));

            cards.Add(new CardSpec(CardIds.PriestDrain, "汲取", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 6) }));

            cards.Add(new CardSpec(CardIds.PriestWail, "哀嚎", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Weak, 2) }));

            // ——— S32：腐蚀蛛 — 先挂虚弱再重击 ———
            //
            // 【为什么"虚弱 + 重击"要放在同一只身上】虚弱降的是**玩家的输出**，
            // 而重击要求玩家把护甲留到那一下。两件事叠加才有取舍：
            // 你要么顶着虚弱硬拼（输出不够、回合数变长），要么先挡（挡完还是被削）。
            // 单看任何一招都只是"数字大一点"。
            cards.Add(new CardSpec("corroder_spit", "腐蚀喷吐", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 8),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Weak, 3),
                }));

            cards.Add(new CardSpec("corroder_slam", "凝酸重砸", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 12) }));

            // ——— S32：鼓胀囊 — 蓄力 → 咬 → 爆 ———
            //
            // 【三拍循环是本作第一次出现的"节奏"】它有明确的"该动手了"信号（蓄力那回合），
            // 玩家必须在那之前把它打掉或用护甲扛住第三拍。
            // 前两拍故意偏轻：压力全部集中在一拍上，才有"读意图做决定"的空间。
            cards.Add(new CardSpec("bloater_swell", "鼓胀", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 2) }));

            cards.Add(new CardSpec("bloater_bite", "啃咬", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 6) }));

            cards.Add(new CardSpec("bloater_burst", "溃烂爆裂", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 16) }));

            // ——— S33：荆棘守卫 — 先立荆棘，再撞你 ———
            //
            // 【它把"打不打"变成一道题】荆棘让"每打一下都要付代价"，
            // 于是多段牌（双刃、连环爪）对它特别糟，而"少而重"的一击更划算。
            // 这就是"同一个牌组，遇到不同敌人要有不同最优解"。
            cards.Add(new CardSpec("thornback_curl", "蜷缩护刺", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Thorns, 3) }));

            cards.Add(new CardSpec("thornback_ram", "带刺冲撞", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 9) }));

            // ——— S33：壁垒 — 奇数回合叠甲，偶数回合用"甲的半数"砸你 ———
            //
            // 【为什么两拍就能做出"奇偶"】敌人行动 = 牌组顺序轮转（Turn % Count），
            // 所以 [叠甲, 砸] 这两张自然就是"第 1、3、5 回合叠甲，第 2、4、6 回合砸"。
            // 砸的伤害 = max(当前护甲/2, 9) —— 你越不打它，它甲越厚、砸得越狠。
            cards.Add(new CardSpec("bulwark_plate", "砌墙", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 8) }));

            cards.Add(new CardSpec("bulwark_crush", "壁垒压碎", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.DamageFromBlock, 9) }));

            // ——— S33：双 debuff 群怪 — 一个上虚弱、一个上易伤，各自"挂一次、打一次" ———
            //
            // 两只都只有两拍：debuff → 打。但**弱点不同**：
            // 虚弱让你打不疼，易伤让你挨得重 —— 先杀谁取决于你手里是"输出牌"还是"防御牌"。
            cards.Add(new CardSpec("whisperer_hush", "噤声", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Weak, 2) }));

            cards.Add(new CardSpec("whisperer_lash", "鞭笞", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 6) }));

            cards.Add(new CardSpec("hexer_mark", "刻印", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 2) }));

            cards.Add(new CardSpec("hexer_strike", "诅咒之击", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 7) }));

            // ——— 黑曜守卫（S29 · boss）：护甲 + 延迟重击 ———
            //
            // 【为什么 boss 要有一个"护甲"回合】四个动作一循环，玩家能看出节奏：
            // 打你一下 → 缩起来 → 开始蓄力 → 砸下来。没有护甲回合的话，
            // 玩家永远在"全力输出"，boss 只是一个血条更长的普通敌人。
            cards.Add(new CardSpec(CardIds.WardenSlam, "崩裂一击", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 12) }));

            // Block 的目标解析在 PickTargetFor 里是 source —— 敌人用它就是"给自己加甲"，
            // 这也是本次三种敌人里唯一用到"目标不是玩家"的地方，且**不需要改解析逻辑**。
            cards.Add(new CardSpec(CardIds.WardenBulwark, "黑曜壁垒", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 12) }));

            // 【★ 整个 boss 的看点在这张牌】给玩家挂 Deferred：
            // 玩家**下个回合开始时**一次性受这个数，而且**不吃护甲、不过乘区**
            // （见 StatusRuntime.DeferredPayoutHook 与 StatusCatalog 里 Deferred 的说明）。
            // 于是意图预告必须把这件事说清楚 —— 铭牌上会显示「延迟 12」，
            // 玩家有整整一个回合决定"先把它打死"还是"硬吃这一下"。
            cards.Add(new CardSpec(CardIds.WardenCharge, "蓄能裂变", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Deferred, 12) }));

            cards.Add(new CardSpec(CardIds.WardenQuake, "断层余震", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 6),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 2),
                }));

            // ——— 能力牌（S30）：CardType.Power 第一次有内容 ———
            //
            // 【分类不是装饰】卡框颜色、卡池筛选、"这张牌该不该进战斗"都读 CardType。
            // 之前 Power 这个枚举值一张牌都没有 —— 于是那套紫色永远不出现，
            // 分类看上去"已经有了"，实际上只是三个标签里少了一个。
            //
            // 【为什么能力牌必然是一张"打自己"的牌】它不改这一回合的数，改的是**整场**的数；
            // 而本作唯一整场有效的状态就是力量。所以两张能力牌的差别只在"多少钱买多少力量"：
            // 锋锐 1 费 +2（早买早赚），暴怒 2 费 +5（划算但占一回合节奏）。
            CardSpec edge = new CardSpec(CardIds.Edge, "锋锐", 1, CardCategory.Combat, CardType.Power,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 2) });
            edge.UpgradedIntoId = CardIds.EdgePlus;
            cards.Add(edge);

            cards.Add(new CardSpec(CardIds.EdgePlus, "锋锐+", 1, CardCategory.Combat, CardType.Power,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 3) }));

            CardSpec frenzy = new CardSpec(CardIds.Frenzy, "暴怒", 2, CardCategory.Combat, CardType.Power,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 5) });
            frenzy.UpgradedIntoId = CardIds.FrenzyPlus;
            cards.Add(frenzy);

            cards.Add(new CardSpec(CardIds.FrenzyPlus, "暴怒+", 2, CardCategory.Combat, CardType.Power,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 7) }));

            // ——— 把"多段"和"易伤"交给玩家（S30）———
            //
            // 这两条机制原来只长在敌人身上（裂爪的两段、祭司的易伤）。
            // 同一套机制两边都能用，才说明它是**机制**而不是某个敌人的特殊行为。
            CardSpec twinCut = new CardSpec(CardIds.TwinCut, "双刃", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 4),
                    new EffectSpec(EffectKind.Damage, 4),
                });
            twinCut.UpgradedIntoId = CardIds.TwinCutPlus;
            cards.Add(twinCut);

            cards.Add(new CardSpec(CardIds.TwinCutPlus, "双刃+", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 6),
                    new EffectSpec(EffectKind.Damage, 6),
                }));

            CardSpec gaze = new CardSpec(CardIds.Gaze, "凝视", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 2) });
            gaze.UpgradedIntoId = CardIds.GazePlus;
            cards.Add(gaze);

            cards.Add(new CardSpec(CardIds.GazePlus, "凝视+", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 3) }));

            // 0 费给易伤、1 费换牌 —— 都是"这一回合的节奏牌"，不直接换血。
            CardSpec breathe = new CardSpec(CardIds.Breathe, "喘息", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 4),
                    new EffectSpec(EffectKind.Draw, 1),
                });
            breathe.UpgradedIntoId = CardIds.BreathePlus;
            cards.Add(breathe);

            cards.Add(new CardSpec(CardIds.BreathePlus, "喘息+", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 7),
                    new EffectSpec(EffectKind.Draw, 2),
                }));

            // ——— 事件类卡牌：只能由 CardChoice 模态打，战斗里打出会被显式拒绝 ———
            cards.Add(new CardSpec(CardIds.Rest, "休息", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[] { new EffectSpec(EffectKind.Rest, 12) }));

            cards.Add(new CardSpec(CardIds.Upgrade, "升级", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[] { new EffectSpec(EffectKind.Upgrade, 1) }));

            // S5 时「开启」是靠**复用 Rest 回血 20** 表达的（那次要证明"加内容不改核心"）。
            // S25 起它有了自己的语义：**开箱 = 获得一件遗物**。
            // 这是本轮唯一一次"加新效果种类"—— 于是 Logic 侧多了 GainRelic 一个执行器与一行注册，
            // 而这张卡本身仍然只是一行数据（效果配方 + 数值）。
            //
            // 【为什么不再顺带回血】回血是休息处的职责。开箱若"又给遗物又回血"，
            // 每一排只要放着宝箱，其他两个选项就没有被考虑的理由了 —— 那等于把选择取消了。
            cards.Add(new CardSpec(CardIds.OpenChest, "开启", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[] { new EffectSpec(EffectKind.GainRelic, 1) }));

            cards.Add(new CardSpec(CardIds.LeaveChest, "离开", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new EffectSpec[0]));

            // 「略过」：放弃这次选择的选项卡。它是一张**空效果**牌 ——
            // 打出它什么也不做，但按规则它同样算"完成了一次选择"。
            //
            // 【不再是"靠类别区分收下还是放弃"】S7 时去向是由卡自己的 Category 推断的，
            // 所以「略过」必须伪装成 Event 类。S8 把去向移进数据（CardOptionDestination），
            // 这张卡就只是"一张没效果的牌"，它是不是放弃项由池的 SkipDestination 决定。
            cards.Add(new CardSpec(CardIds.SkipReward, "略过", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new EffectSpec[0]));

            // ——— 「发现」牌（S8）———

            // 打出它 = 从 CardPoolIds.CombatDiscover 现场抽三张，选一张进**本场手牌**。
            //
            // 【它为什么几乎没有"效果"】这张牌不改任何参战者状态 —— 它的产出是"一次选择请求"。
            // 所以 Effects 为空，只声明 DiscoverPoolId。抽几张、去哪、要不要放弃项
            // 全在池上，于是再加一张别的发现牌 = 再写一行 + 换个池 id。
            CardSpec discover = new CardSpec(CardIds.Discover, "翻检", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new EffectSpec[0]);
            discover.DiscoverPoolId = CardPoolIds.CombatDiscover;
            cards.Add(discover);

            return new InMemoryCardLibrary(cards);
        }

        public static List<string> BuildPlayerDeck()
        {
            return new List<string>
            {
                CardIds.Strike, CardIds.Strike, CardIds.Strike,
                CardIds.Bash, CardIds.Defend, CardIds.Defend,

                // 「翻检」一开始就在牌组里。不这么放的话，玩家要等到某次奖励随机给到它
                // 才能看见"局内发现"这条去向 —— 而奖励池里刻意没有它
                // （免得同一张牌既可能进牌库又可能进手牌，语义含糊）。
                CardIds.Discover,
            };
        }

        /// <summary>
        /// 敌人种类表（S10）。**加一种敌人 = 这里加一条。**
        ///
        /// 在这之前，敌人是**内联写在遭遇里**的（同一个敌人出现在两场遭遇就得把血量/牌表抄两遍）。
        /// 现在遭遇只写 id，这里才是敌人的唯一事实来源。版式与 ICardLibrary / IEncounterCatalog 一致。
        /// </summary>
        public static IEnemyCatalog BuildEnemies()
        {
            DictionaryEnemyCatalog catalog = new DictionaryEnemyCatalog();

            // 黏液怪：皮厚、打得重 —— 单挑时像个"小 boss"。
            catalog.Add(new EnemySpec(EnemyIds.Slime, "黏液怪", 24,
                new List<string> { CardIds.SlimeAttack, CardIds.SlimeHeavy }));

            // 孢子兽：血少、打得轻，但会挂虚弱 —— 和黏液怪组成"一肉一扰"。
            // 它让双敌遭遇不是"同一个敌人打两遍"，而是真的要分先后、要取舍。
            catalog.Add(new EnemySpec(EnemyIds.Spore, "孢子兽", 15,
                new List<string> { CardIds.SporeTouch, CardIds.SporeCloud }));

            // ——— S29：三种新敌人 ———
            //
            // 【加敌人的成本必须能看到】一条 catalog.Add + 若干条招式卡，就是全部。
            // 血量 / 名字 / 牌组 = 三个参数；行动顺序 = 牌组顺序（Turn % Count 轮转）。
            // 不需要动 CombatState、不需要动 CardResolver、不需要动意图预告。

            // 裂爪爬虫：血最少、动得最勤。两段 3 点 —— 薄甲会被它咬穿。
            catalog.Add(new EnemySpec(EnemyIds.Crawler, "裂爪爬虫", 18,
                new List<string> { CardIds.CrawlerRake, CardIds.CrawlerBite }));

            // 蚀骨祭司：不打人，只把玩家的防御和输出一起调低。双敌里"该先杀谁"的那道题。
            catalog.Add(new EnemySpec(EnemyIds.Priest, "蚀骨祭司", 20,
                new List<string> { CardIds.PriestCurse, CardIds.PriestDrain, CardIds.PriestWail }));

            // ——— S32：两种"有节奏"的敌人 ———
            //
            // 行动顺序 = 牌组顺序（Turn % Count 轮转），所以"节奏"就是数组顺序。
            // 腐蚀蛛：喷吐(削你) → 重砸(压你) —— 两拍一循环，没有空过回合。
            catalog.Add(new EnemySpec(EnemyIds.Corroder, "腐蚀蛛", 22,
                new List<string> { "corroder_spit", "corroder_slam" }));

            // 鼓胀囊：鼓胀(自增力量) → 啃咬 → 溃烂爆裂(16+力量) —— 三拍，第三拍是"考试"。
            catalog.Add(new EnemySpec(EnemyIds.Bloater, "鼓胀囊", 20,
                new List<string> { "bloater_swell", "bloater_bite", "bloater_burst" }));

            // ——— S33：三种新敌人 ———

            // 荆棘守卫：第一拍把荆棘立起来（3 层），之后每拍撞 9。
            // 血给到 26 —— 它不该被一波带走，否则荆棘根本没机会生效。
            catalog.Add(new EnemySpec(EnemyIds.Thornback, "荆棘守卫", 26,
                new List<string> { "thornback_curl", "thornback_ram" }));

            // 壁垒：奇数拍叠 8 甲，偶数拍砸 max(甲/2, 9)。
            // 血 30：它逼玩家在"打掉甲"和"抢血"之间做选择。
            catalog.Add(new EnemySpec(EnemyIds.Bulwark, "壁垒", 30,
                new List<string> { "bulwark_plate", "bulwark_crush" }));

            // 双 debuff 群怪：各自"挂一次、打一次"，交替。
            catalog.Add(new EnemySpec(EnemyIds.Whisperer, "低语者", 14,
                new List<string> { "whisperer_hush", "whisperer_lash" }));

            catalog.Add(new EnemySpec(EnemyIds.Hexer, "刻咒者", 14,
                new List<string> { "hexer_mark", "hexer_strike" }));

            // 黑曜守卫：boss。四拍循环（打 → 缩 → 蓄力 → 砸），血最厚。
            catalog.Add(new EnemySpec(EnemyIds.Warden, "黑曜守卫", 66,
                new List<string>
                {
                    CardIds.WardenSlam,
                    CardIds.WardenBulwark,
                    CardIds.WardenCharge,
                    CardIds.WardenQuake,
                }));

            return catalog;
        }

        /// <summary>
        /// 遭遇表。**遭遇只写敌人 id 序列** —— 于是"加一场多敌遭遇"只是多一行 id，
        /// 既不需要新的遭遇类型，也不必把敌人定义再抄一遍。
        ///
        /// 顺序有意义：它既是场上的排列顺序，也是敌人行动的先后顺序（见 CombatState.RunEnemyTurn）。
        /// </summary>
        public static IEncounterCatalog BuildEncounters(IEnemyCatalog enemies)
        {
            DictionaryEncounterCatalog catalog = new DictionaryEncounterCatalog(EncounterIds.Slime);

            // ——— S32：两种新敌人各配一场 ———
            //
            //  corrosion_pair：腐蚀蛛 + 孢子兽。**两只都在削你**，但不疼 ——
            //    逼玩家算"先杀谁"（杀蛛能停虚弱，杀孢子能停易伤）。
            // ——— S33：三场新遭遇 ———

            //  荆棘守卫 + 黏液怪：一只扎手、一只肉厚。多段牌在这里会被双重惩罚。
            catalog.Add(new EncounterSpec("thorn_pair", PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Thornback, EnemyIds.Slime })));

            //  壁垒单挑：它自己就是一道题（要不要破甲、什么时候破）。
            catalog.Add(new EncounterSpec("bulwark_hold", PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Bulwark })));

            //  诅咒双子：虚弱 + 易伤。先杀谁取决于你手里是输出牌还是防御牌。
            catalog.Add(new EncounterSpec("curse_duo", PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Whisperer, EnemyIds.Hexer })));

            catalog.Add(new EncounterSpec("corrosion_pair", PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Corroder, EnemyIds.Spore })));

            //  bloater_pair：鼓胀囊 + 裂爪爬虫。一只在倒计时、一只在磨你 ——
            //    逼玩家分配伤害：全打囊则爬虫咬穿，先打爬虫则第三拍扛不住。
            catalog.Add(new EncounterSpec("bloater_pair", PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Bloater, EnemyIds.Crawler })));

            catalog.Add(new EncounterSpec(EncounterIds.Slime, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Slime })));

            catalog.Add(new EncounterSpec(EncounterIds.Pack, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Slime, EnemyIds.Spore })));

            // 同种双敌（S13）：两串**相同**的敌人 id。
            // 这一行本身就是那个修复的验收条件 —— 撞号的实现会让这两只共用 id，
            // 于是第二只死了不发事件、单体牌点到它却打第一只、AOE 少一条伤害事件。
            catalog.Add(new EncounterSpec(EncounterIds.SlimePair, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Slime, EnemyIds.Slime })));

            // ——— S29 ———
            catalog.Add(new EncounterSpec(EncounterIds.Crawler, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Crawler })));

            catalog.Add(new EncounterSpec(EncounterIds.CrawlerPair, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Crawler, EnemyIds.Crawler })));

            // 【顺序有意义：既是排面顺序，也是敌人行动顺序】原始设计是"祭司在前"——
            // 它先挂易伤、黏液怪随后那一下被放大，本意是让"先杀祭司"有即时收益。
            //
            // 但实测发现这个顺序会让**铭牌说谎**（AA8 就是这条的断言）：
            // 第 1 回合铭牌写「易伤 2」+「攻击 7」，实际伤害却是 10 —— 因为祭司在黏液怪
            // 之前行动，把玩家身上的易伤先挂上了。玩家是照着 7 去留护甲的，结果掉得更多。
            //
            // 【为什么改顺序，而不是让预告去"预判"】预告只能看见此刻的状态。
            // 若让它预判"祭司还活着、所以黏液怪会变 10"，那玩家一旦先秒掉祭司，
            // 预告就会反过来高报 —— 变成另一种谎。**唯一的解法是让顺序本身不产生歧义**：
            // 放大类减益必须排在它要放大的攻击**之后**。
            // 收益没有消失，只是挪到了下一回合：第 2 回合的铭牌会把被放大的数字算给你看。
            catalog.Add(new EncounterSpec(EncounterIds.PriestPack, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Slime, EnemyIds.Priest })));

            catalog.Add(new EncounterSpec(EncounterIds.BossWarden, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Warden })));

            return catalog;
        }

        /// <summary>
        /// 事件类节点表。这里是"加一种新节点 ≈ 加一条数据"的示范：
        /// 休息处 = 标题 + 描述 + 两个选项 id 而已。想加宝箱就再加一条 catalog.Add(...)，
        /// 不需要新类、不需要改枚举、不需要改权限表。
        /// </summary>
        public static IEventNodeCatalog BuildEventNodes()
        {
            DictionaryEventNodeCatalog catalog = new DictionaryEventNodeCatalog();

            catalog.Add(new EventNodeSpec(
                EventNodeIds.RestSite,
                "废弃的营地",
                "余烬还没凉透。你可以在这儿喘口气，也可以就着这点火光磨一磨家伙。",
                new[] { CardIds.Rest, CardIds.Upgrade }));

            catalog.Add(new EventNodeSpec(
                EventNodeIds.Chest,
                "锈蚀的补给箱",
                "箱扣一碰就碎了。里面用油布裹着一件旧东西，比这地方本身还旧。",
                new[] { CardIds.OpenChest, CardIds.LeaveChest }));

            // ——— 问号事件（S8）：**随机池节点** ———
            //
            // 整个"加一种节点类型"的代价就是这一行 —— 没有新类、没有新枚举、没有新执行器。
            // 这就是当初那个枚举 CardChoiceKind 里的空格：随机池 × 结算效果。
            // （构造函数重载成"第四个参数是池 id"，节点自己不必知道池里有什么。）
            catalog.Add(new EventNodeSpec(
                EventNodeIds.Shrine,
                "苔藓神龛",
                "石台上供着几朵没见过的菌。风一过，孢子散开，像在等你伸手。",
                CardPoolIds.EventDiscover));

            return catalog;
        }

        /// <summary>
        /// 三份卡池（S8）。「发现」机制的三个消费者 —— 它们的差别**只在最后那个 Destination**。
        ///
        /// 这份函数本身就是那条设计主张的证据：三条池长得几乎一样，
        /// 而三条去向（进牌库 / 结算效果 / 进手牌）没有一行专属代码，全在数据里。
        ///
        /// 加一种发现 = 这里加一条；本文件之外一行不用改。
        /// </summary>
        // ——— 经济（S31）———
        //
        // 【为什么放在 Content】数值就是内容。改"一场给多少 / 开局带多少"不应该碰
        // CombatMode / RunContext 这类核心代码 —— 那条边界这个工程一直在守。
        public const int StartingGold = 99;      // 开局携带：够在第一个商店买 1~2 件

        // 每场战斗的金币（S31 按用户给的规格）：
        //   普通 15 / 精英 30 / boss 60，并且**随层级递增**。
        // 【为什么按 nodeId 取层级而不是数第几场】层级是"玩家现在打到哪了"，
        // 而"第几场"会因为你绕路、撤退、重打而失真。nodeId 里的行号是地图本身的事实。
        public const int GoldNormal = 15;
        public const int GoldElite = 30;
        public const int GoldBoss = 60;

        /// <summary>
        /// 每多**一层**多给多少。注意是「层（act）」不是「排（row）」。
        ///
        /// 【2026-10-22 修】上一版拿 nodeId 里的行号当层级，那是**排** ——
        /// 地图同一条横线上的几个节点。用户指出：一层是一个大段、含很多节点、以 boss 收尾，
        /// 打完 boss 才进下一层。而当前地图的 9 排**全部属于第 1 层**，
        /// 所以"第 9 层给 55 金"这个说法本身就是错的（它其实是第 1 层第 9 排）。
        /// 现在只有 1 层 ⇒ 这一项暂时恒为 0；等第二层做出来它才有意义。
        /// </summary>
        public const int GoldPerAct = 10;

        /// <summary>
        /// 这一场该给多少金币。只看两件事：**敌人档位**和**第几层**。
        ///
        /// 【为什么不看节点 id】排号在同层内不该影响收入 ——
        /// 第 1 层第 1 排和第 1 层第 9 排都是普通怪，给的钱应该一样，
        /// 否则玩家会为了钱去刷"深一点的排"，而那不是设计意图。
        /// </summary>
        public static int GoldFor(string encounterId, int act)
        {
            int baseGold = GoldNormal;

            if (!string.IsNullOrEmpty(encounterId)
                && encounterId.IndexOf("elite", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                baseGold = GoldElite;
            }
            else if (!string.IsNullOrEmpty(encounterId)
                     && encounterId.StartsWith("boss", System.StringComparison.OrdinalIgnoreCase))
            {
                baseGold = GoldBoss;
            }

            int a = act < 1 ? 1 : act;
            return baseGold + (a - 1) * GoldPerAct;
        }

        // ——— 商店（S31）———
        //
        // 【为什么"放几个商店"是一个**纯函数**，而不是散在生成器里】
        // "一层最多两个"是一条**可断言**的规则。写成像 PlaceShopNodes 这样的纯函数，
        // 无头测试就能拿一串假节点直接验；塞进生成器的话，唯一能验它的方式是真跑一局。

        /// <summary>一层最多几个商店。多了会让"钱不够"变成"逛不完"，经济压力就消失了。</summary>
        public const int MaxShopsPerAct = 2;

        public const string ShopTitle = "行脚商人";
        public const string ShopBlurb = "他把布掀开一半，露出底下的货。价钱写在木牌上，没有还价的余地。";
        public const string ShopRemoveTitle = "删掉一张牌";

        /// <summary>
        /// 把地图里的若干**事件节点**改成商店。
        ///
        /// 【为什么从事件节点里借位，而不是新插节点】地图的位置是生成器算好的（避让、可达性、
        /// 一排最多一个挡路牌…），凭空插一个要走完那套校验。借位只改 Kind，
        /// 位置、间距、可达性全部沿用 —— 而"商店和问号事件在地图上都是可交互的立牌"。
        ///
        /// 【为什么两头各取一个，而不是连着放两个】连着的两个商店等于一个商店（钱就那么多）。
        /// 分散在层的前后段，玩家才有"前面这个买不起，留着钱看后面那个"的取舍。
        /// </summary>
        public static int PlaceShopNodes(IList<MapNodeSpec> nodes, int maxShops)
        {
            if (nodes == null || maxShops <= 0) return 0;

            List<int> eventIdx = new List<int>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] != null && nodes[i].Kind == MapNodeKind.Event) eventIdx.Add(i);
            }

            if (eventIdx.Count == 0) return 0;

            int want = maxShops < eventIdx.Count ? maxShops : eventIdx.Count;
            int placed = 0;

            for (int k = 0; k < want; k++)
            {
                // 均匀撒开：第 k 个取"事件列表的 (k+0.5)/want 处"。
                int pick = eventIdx[(int)((k + 0.5f) * eventIdx.Count / want)];
                MapNodeSpec spec = nodes[pick];
                spec.Kind = MapNodeKind.Shop;
                spec.EventDefId = null;     // 商店不用事件定义
                placed++;
            }

            return placed;
        }

        /// <summary>进商店时现组一盘货（含删牌服务）。</summary>
        public static ShopPayload BuildShopPayload(ICardLibrary library, ICardPoolCatalog pools, Rng rng)
        {
            ShopPayload payload = new ShopPayload();
            payload.Title = ShopTitle;
            payload.Blurb = ShopBlurb;

            CardPool reward;
            if (pools == null || !pools.TryGet(CardPoolIds.CombatReward, out reward) || reward == null)
            {
                payload.Offers = new List<ShopOffer>();
                return payload;
            }

            payload.Offers = ShopStock.Build(library, rng, reward.Pool,
                                             2, 2, 1,
                                             ShopPriceAttack, ShopPriceSkill, ShopPricePower);

            payload.Offers.Add(ShopStock.RemoveService(ShopPriceRemoveService, ShopRemoveTitle));
            return payload;
        }

        // ——— 商店定价（S31）———
        //
        // 用户给的规格：能力贵一些（70 左右），攻击与技能 55 左右，删牌作为一项服务。
        // 【为什么定价按**卡牌类型**而不是按费用】费用是战斗内的节奏，类型才是"这张牌有多稀缺"
        // —— 能力牌整场有效，一次购买影响整局，所以贵。
        public const int ShopPriceAttack = 55;
        public const int ShopPriceSkill = 55;
        public const int ShopPricePower = 70;
        public const int ShopPriceRemoveService = 75;

        /// <summary>一件商品的价钱。类型决定价格，未知类型按技能价兜底。</summary>
        public static int ShopPriceOf(CardSpec spec)
        {
            if (spec == null) return ShopPriceSkill;
            switch (spec.Type)
            {
                case CardType.Power: return ShopPricePower;
                case CardType.Attack: return ShopPriceAttack;
                default: return ShopPriceSkill;
            }
        }

        public static ICardPoolCatalog BuildPools()
        {
            DictionaryCardPoolCatalog catalog = new DictionaryCardPoolCatalog();

            // ① 战斗奖励：三选一，收进整局牌库。
            // 牌池**刻意只放基础牌、不放升级版** —— 升级是休息处的产物。
            // 两边都发升级版，休息处就没有存在的理由了（两处奖励互相贬值）。
            catalog.Add(new CardPool(
                CardPoolIds.CombatReward,
                "战利品",
                "黏液还挂在甲片上。你可以挑一件带走，也可以空手走开。",
                3,
                CardIds.SkipReward,
                new List<string>
                {
                    // 【S31：基础牌不进战利品/发现池】打击/防御/重击是**起始牌**，
                    // 它们的去处是"对自己牌库的操作"（休息处升级、商店删牌），
                    // 而不是"从角色卡池里掉一张"。混进来的后果是奖励三选一里
                    // 出现"打击"——玩家会觉得自己白打了一场。
                    CardIds.Cleave, CardIds.IronWave, CardIds.Charge,
                    CardIds.Flurry, CardIds.Harden, CardIds.Corrode, CardIds.Bandage,
                    CardIds.Edge, CardIds.Frenzy, CardIds.TwinCut, CardIds.Gaze, CardIds.Breathe,
                },
                CardOptionDestination.AddToDeck));

            // ② 问号事件：从事件卡里抽两张，去向是**结算效果** ——
            // 和休息处/宝箱走完全同一条路，区别只在"选项是现场抽的"。
            // 标题/描述在走节点时用的是**节点自己的**文案，这里两份只是直接使用本池时的兜底。
            catalog.Add(new CardPool(
                CardPoolIds.EventDiscover,
                "苔藓神龛",
                "石台上供着几朵没见过的菌。风一过，孢子散开，像在等你伸手。",
                2,
                CardIds.LeaveChest,
                new List<string>
                {
                    CardIds.Rest, CardIds.Upgrade, CardIds.OpenChest,
                },
                CardOptionDestination.ResolveEffects));

            // ③ 局内发现：「翻检」打出后三选一，只进**本场战斗**的手牌。
            // 和 ① 的唯一差别是最后一个参数 —— 就这一处，没有任何专属代码。
            catalog.Add(new CardPool(
                CardPoolIds.CombatDiscover,
                "翻检",
                "你蹲下来，在黏液和碎石之间翻找还能用的东西。",
                3,
                CardIds.SkipReward,
                new List<string>
                {
                    // 【S31：基础牌不进战利品/发现池】打击/防御/重击是**起始牌**，
                    // 它们的去处是"对自己牌库的操作"（休息处升级、商店删牌），
                    // 而不是"从角色卡池里掉一张"。混进来的后果是奖励三选一里
                    // 出现"打击"——玩家会觉得自己白打了一场。
                    CardIds.Cleave, CardIds.IronWave, CardIds.Charge,
                    CardIds.Flurry, CardIds.Harden, CardIds.Corrode, CardIds.Bandage,
                    CardIds.Edge, CardIds.Frenzy, CardIds.TwinCut, CardIds.Gaze, CardIds.Breathe,
                },
                CardOptionDestination.AddToHand));

            return catalog;
        }

        /// <summary>
        /// **手写的教学关**（固定表）。
        ///
        /// 【★ S21 起游戏不再用它 —— 但不要删】
        /// 实际开局的节点表由 <see cref="NodeMapGenerator.Build"/> 按种子生成。
        /// 这张表留着有三个用途：
        ///   ① 它是"这套几何到底长什么样"的**可读样板**（每排为什么这么摆，注释都在这儿）；
        ///   ② 无头断言（场景 S / J / R）用它当**固定夹具** —— 断言要的是"同一张表每次都一样"；
        ///   ③ 生成器的锚：场景 T0 断言"生成出来的每个节点都落在这张表的网格上"。
        /// 所以**改这张表的 z/x 等于改几何**，必须同步 NodeMapGenerator 并重跑 verify.sh。
        ///
        /// 加一个地图节点 = 这里加一行 —— GameFlowHost 只负责把表实例化成**立牌**，
        /// 它不需要知道有哪些节点。这条是"加内容不改表现层代码"的兑现。
        ///
        /// 注意它和 BuildEventNodes() 是两件事：
        ///   本表说"场景里摆了几个节点、各在哪儿"；
        ///   事件节点表说"触发后弹出哪几张卡"。
        /// 同一份事件定义可以挂在多个节点上，各自独立消耗。
        ///
        /// ————————————————————————————————————————————————
        /// 【★ 摆位置只有一条硬规则：任意两个节点必须间隔 > 2 × 触发半径】
        /// ————————————————————————————————————————————————
        /// 违反它的后果不是"两个都触发"，而是**其中一个永久哑掉**：
        /// 玩家站在两个半径的重叠区里，同帧两个节点各 Post 一个请求，而
        /// `GameModeMachine.Commit` 同帧**只认一个**（同优先级取先到的），
        /// 输掉的那个请求被静默丢弃 —— 但它的本地状态已经改了，于是那个节点
        /// 以后走上去再也没反应、也不会消失。看得见、踩不响，代码里读不出来。
        ///
        /// 这道规则由 `NodeLayout` 表达、由无头断言（场景 Q）和
        /// `GameFlowHost` 的启动日志两头守着。**改这里的坐标之后务必重跑 verify.sh。**
        ///
        /// 【坐标是怎么定的（2026-10-16 接入 exit-8 走廊后重排 / S19 重排成三层）】
        /// 偏移是相对**玩家出生点**的（X 向右、Z 向前）。
        /// 实测剖面：出生点在原点，正前方是一条 26 米长、中心线 x≈0 的直通道，
        /// 两侧墙面在 x = ±1.95，走廊口在 z≈23.4。横向收进 ±1.3（见 NodeLayout.MaxLateralOffset）。
        ///
        /// 【★ S19：三层 × 三轮 × 三个】
        /// 用户看过走廊之后定下的结构：这条走廊分三段（对应关卡的三层），
        /// **每层固定三轮**，**每一轮都摆满三个**，× 就是走不过去的那一个。
        ///
        ///   层 1（入门）  z = 3.0 / 5.4 / 7.8
        ///   层 2（中段）  z = 10.2 / 12.6 / 15.0
        ///   层 3（末段）  z = 17.4 / 19.8 / 22.2 ← 最后一排是守门排
        ///
        /// 【为什么排距是 2.4 米】
        /// 不是审美，是四条约束取交集：
        ///   ① 相邻两排的节点不能被同时踩到 ⇒ Δz > 两个半径之和 1.17 m；
        ///   ② 排与排之间要留得下"横移"的余地 —— 玩家必须在进这一排之前选好左右，
        ///      否则三选一变成"来不及选"：2.4 − 2×0.585 ≈ 1.23 m 的可横移带；
        ///   ③ 21 米走廊（z 3 ~ 23.4）要塞进 9 排 ⇒ 平均 2.3 m；
        ///   ④ **决定性的一条**：boss 排在 z=22.2 ⇒ 玩家停在 22.2 − 0.585 = **21.615**，
        ///      正好落在 S17 为交叉口场地实测出来的停机位（21.6）上。差 0.8 米看起来不多，
        ///      但交叉口那块宽地面是**从走廊口看过去**才宽的，停机位一挪，锥形就变，
        ///      S17 那整套"排面中心贴可见中点"的功夫全得重做。让它落在原位，是这一格 z 的真正理由。
        ///
        /// 【每排都摆满三个 ⇒ 每排都是一道"必须选一个"的题】
        /// 三并排时相邻图标间距 1.30 m，两个触发圈各 0.585 ⇒ 中间只剩 0.26 m 的缝，
        /// 比玩家宽 0.56 还窄 —— **没有"从中间直着走过去"这个选项**。
        /// 这是横排的代价，也是用户要的形态：整条走廊变成一串三选一。
        /// （想要"可选、可跳"的排，只能用两并排 2.60 —— 那种排在 S18 验证过，本次按用户要求去掉了。）
        ///
        /// 【守门排（boss 排）为什么是「× / boss / ×」】
        /// 两块挡板把左右封死，正中间只剩一扇门。挡板占 |x| ∈ [0.495, 2.105]，
        /// 中间空当 0.99 m 刚好够一个人（0.56）走进去 ⇒ "必须打 boss"是**几何结论**，
        /// 不是靠脚本拦。全图只许有这一排，且必须是最后一排（见 NodeLayout.BlockedRuleOk）。
        ///
        /// 【每一排都要留一个"今天可以不打"的出口】除守门排外，每排至少有一个事件节点。
        /// </summary>
        public static List<MapNodeSpec> BuildMapNodes()
        {
            // 三个槽位的 x 是固定的：三并排的可行域在 1.30 处收成一个点（见 NodeRowMath）。
            const float L = -1.30f;
            const float C = 0f;
            const float R = 1.30f;

            return new List<MapNodeSpec>
            {
                // ——————————————— 第 1 层（z 3.0 ~ 8.0）———————————————

                // 第一排就把规矩教了：**中间是 ×**。要么左边休息，要么右边打一场。
                // 为什么不是"中间放敌人"：那样沿中线走的人会先踩中它 ——
                // 这排的意义正是让"默认那个"变成"走不通"。
                MapNodeSpec.Event(NodeIds.At(1, 'l'), L, 3.0f, EventNodeIds.RestSite),
                MapNodeSpec.Blocked(NodeIds.At(1, 'c'), C, 3.0f),
                MapNodeSpec.Enemy(NodeIds.At(1, 'r'), R, 3.0f, EncounterIds.Slime),

                // 第二排：三个都能通，只是代价不同 —— 宝箱 / 异种双敌 / 问号。
                // 全图唯一"三种都有"的一排，玩家第一次要真正权衡。
                MapNodeSpec.Event(NodeIds.At(2, 'l'), L, 5.4f, EventNodeIds.Chest),
                MapNodeSpec.Enemy(NodeIds.At(2, 'c'), C, 5.4f, EncounterIds.Pack),
                MapNodeSpec.Event(NodeIds.At(2, 'r'), R, 5.4f, EventNodeIds.Shrine),

                // 第三排：× 挪到右边。中间那个变回"默认项"，但这次是个好的（休息）。
                // 一排中间放 ×、一排边上放 ×，是为了让玩家明白 × 的位置不是固定的。
                // S29：新敌人的"教学位"——第三排左侧固定出裂爪爬虫（单只、看得清两段伤害）
                MapNodeSpec.Enemy(NodeIds.At(3, 'l'), L, 7.8f, EncounterIds.Crawler),
                MapNodeSpec.Event(NodeIds.At(3, 'c'), C, 7.8f, EventNodeIds.RestSite),
                MapNodeSpec.Blocked(NodeIds.At(3, 'r'), R, 7.8f),

                // ——————————————— 第 2 层（z 10.5 ~ 15.5）———————————————

                // 第四排：两次事件二选一 —— 一边回血一边拿牌，看血线走。
                MapNodeSpec.Event(NodeIds.At(4, 'l'), L, 10.2f, EventNodeIds.Shrine),
                MapNodeSpec.Blocked(NodeIds.At(4, 'c'), C, 10.2f),
                MapNodeSpec.Event(NodeIds.At(4, 'r'), R, 10.2f, EventNodeIds.Chest),

                // 第五排：全图唯一的"左右都是仗"的排 —— 异种双敌 / 休息 / 单敌。
                // 不想打就站中间。
                MapNodeSpec.Enemy(NodeIds.At(5, 'l'), L, 12.6f, EncounterIds.Pack),
                MapNodeSpec.Event(NodeIds.At(5, 'c'), C, 12.6f, EventNodeIds.RestSite),
                MapNodeSpec.Enemy(NodeIds.At(5, 'r'), R, 12.6f, EncounterIds.Slime),

                // 第六排：× 在右边 ⇒ 中间是敌人，不想打就往左拿宝箱。
                MapNodeSpec.Event(NodeIds.At(6, 'l'), L, 15.0f, EventNodeIds.Chest),
                MapNodeSpec.Enemy(NodeIds.At(6, 'c'), C, 15.0f, EncounterIds.Pack),
                MapNodeSpec.Blocked(NodeIds.At(6, 'r'), R, 15.0f),

                // ——————————————— 第 3 层（z 18.0 ~ 23.0）———————————————

                // 第七排：末段第一道岔口 —— 休息 / × / 问号。
                MapNodeSpec.Event(NodeIds.At(7, 'l'), L, 17.4f, EventNodeIds.RestSite),
                MapNodeSpec.Blocked(NodeIds.At(7, 'c'), C, 17.4f),
                MapNodeSpec.Event(NodeIds.At(7, 'r'), R, 17.4f, EventNodeIds.Shrine),

                // 第八排：进门前的最后一排 —— 单敌 / 宝箱 / 异种双敌。选完就直面 boss。
                MapNodeSpec.Enemy(NodeIds.At(8, 'l'), L, 19.8f, EncounterIds.Slime),
                MapNodeSpec.Event(NodeIds.At(8, 'c'), C, 19.8f, EventNodeIds.Chest),
                MapNodeSpec.Enemy(NodeIds.At(8, 'r'), R, 19.8f, EncounterIds.Pack),

                // 第九排：守门排。左右各一块挡板，中间只剩 boss 那一扇门。
                //
                // 【boss 用的是现有最强的遭遇（同种双敌）】不是因为懒得做，
                // 而是它本来就是**唯一一场打到交叉口宽地面的战斗**（ArenaForNode），
                // 而那块宽地面正是 S17 为了"多只敌人铺开"量出来的。换 boss 种类是
                // 一件独立的事（新敌人 spec + 立绘 + 招式），不该混进这次的结构调整。
                MapNodeSpec.Blocked(NodeIds.At(9, 'l'), L, 22.2f),
                // 打赢守门战给一件遗物（S25）。S25 前它只是"必须打的一关" ——
                // 有了掉落，那扇门后面至少有东西，而不是纯粹的过关税。
                MapNodeSpec.Enemy(NodeIds.Boss, C, 22.2f, EncounterIds.BossWarden, 1),
                MapNodeSpec.Blocked(NodeIds.At(9, 'r'), R, 22.2f),
            };
        }

        /// <summary>
        /// 某个节点在 z 上的偏移（找不到返回 <see cref="float.NaN"/>）。
        ///
        /// 【为什么要暴露它】"从触发点看过去，敌人排面在不在视野里"这件事要同时知道
        /// **节点在哪儿**和**排面在哪儿**（见 ArenaMath.VisibleSpanWorstCase）。
        /// 与其把这个数抄到战场地表里（两处真源，改一处忘一处），不如现查。
        ///
        /// 【★ S21：必须由调用方把**本局那张表**传进来】
        /// 原来这里是自己调 BuildMapNodes() —— 那在"地图是手写固定表"的时代没问题。
        /// 现在每局地图是按种子生成的，自己再生成一次拿到的是**另一张表**
        /// （同一颗种子确实一样，但调用方手里那张才是屏幕上摆着的那张）。
        /// 传进来就没有第二个真源可漂移了。
        /// </summary>
        public static float NodeOffsetZ(List<MapNodeSpec> nodes, string nodeId)
        {
            if (nodes == null || string.IsNullOrEmpty(nodeId)) return float.NaN;

            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Id == nodeId) return nodes[i].OffsetZ;
            }
            return float.NaN;
        }

        /// <summary>
        /// 战斗场地表。**把某场战斗搬到宽处 = 这里加一行 + ArenaForNode 里加一行。**
        ///
        /// ————————————————————————————————————————————————————————
        /// 【为什么需要它：走廊装不下并排的敌人】
        /// ————————————————————————————————————————————————————————
        /// 实测（2026-10-16，0.05 米精度横断面 + 玩家体积 CheckBox）：
        /// 整层是一条**全程净宽 3.9 米**的折线走廊，**最大空地只有 3×3 米**。
        /// 用 ArenaMath 换算一下就很清楚（立牌最宽 1.370 = 孢子兽）：
        ///
        ///   走廊（半宽 1.95）→ 最多站 **2 只**不重叠的敌人；3 只需要半宽 2.39，差 0.44 米
        ///   交叉口（可用半宽 2.80）→ 最多 **4 只**；摆 2 只还能把间距拉到 2.4 米（走廊只能 1.70）
        ///
        /// 所以"敌人挤在玩家脸上"这件事在走廊里**无解** —— 不是间距调不好，是没有地方。
        ///
        /// ————————————————————————————————————————————————————————
        /// 【但那块宽地面只有从主走廊看过去时才是宽的 —— 这是最要紧的一条】
        /// ————————————————————————————————————————————————————————
        /// 交叉口沿 X 铺开 15 米，可纵深只有 3.5 米。玩家**站在主走廊里朝 +Z 看**时，
        /// 横向正好是 X 轴 ⇒ 敌人排面落在交叉口上就铺得开；
        /// 一旦玩家走进交叉口、朝向改成 ±X，横向就变成 Z 轴 ⇒ 又只剩 3.5 米。
        ///
        /// 所以**不能**用"把玩家瞬移过去"来实现"战斗搬到宽处"：
        ///   ① 瞬移会跳过沿途 z=6…18 的四个节点，整条路线就断了；
        ///   ② 瞬移到交叉口之后朝向不定，那块宽地面反而不在玩家的横向。
        ///
        /// 正确做法就是本表做的事：**玩家留在走廊口（他本来就站在那儿），
        /// 敌人站到交叉口那块宽地面上** —— 位置全部用**绝对坐标**表达，
        /// 而不是"玩家前方 N 米"（相对的话玩家早停一点、敌人就退进墙里了）。
        ///
        /// ————————————————————————————————————————————————————————
        /// 【★ 但它还受第二条约束：15 米地板里你只看得见 5.6 米】
        /// ————————————————————————————————————————————————————————
        /// 第一版把排面中心放在 x = −2.0（"那里地板最宽，可用半宽 3.95"），出图一看
        /// **最左边那只黏液怪有一半藏在走廊左墙拐角后面**。
        /// 原因：**地板在那儿 ≠ 看得见它**。视线被走廊自己左墙的末梢挡成一个锥形，
        /// 锥顶就是走廊口那个墙角 —— 站得离口越远，能看见的横向范围越窄（见 ArenaMath.VisibleSpan）。
        ///
        /// 实测（探针：0.05 m 精测出口部在 z≈23.4，然后在触发圆上每 1° 取最坏）：
        ///
        ///   节点 z=21、排面 z=25.2 ⇒ 可见 x ∈ [−2.62, 1.95]，两只 2.4 米间距**装不下**
        ///   节点 z=23、排面 z=26.0 ⇒ 可见 x ∈ [−3.69, 1.95]，宽 5.64 m ⇒ 余量 0.91 m ✔
        ///
        /// 所以本表的排面中心取**可见范围的中点** −0.9，而不是"地板最宽处" −2.0。
        /// 这一条由无头断言（场景 R12/R13）和 GameFlowHost 的排面体检两头守着。
        /// </summary>
        public static List<CombatArena> BuildArenas()
        {
            return new List<CombatArena>
            {
                new CombatArena
                {
                    Id = ArenaIds.Crossroads,
                    DisplayName = "走廊尽头的交叉口",

                    // 敌人排面：世界 (−1.26, 28.0)。出生点在 (0, 2)，所以相对偏移是 (−1.26, 26.0)。
                    //
                    // 【为什么是 −1.26 而不是"最宽处"的 −2.0】取的是**可见范围的中点**：
                    // 可见 x ∈ [−4.43, 1.90] 与物理墙的交集里，中点 −1.26。
                    // 和 NodeLayout 的走廊兜底同理：排面居中，两侧余量才一样。
                    //
                    // 【★ S19：这个数从 −0.90 挪到 −1.26，原因值得记一笔】
                    // boss 节点从"单排（半径 1.4）"变成了"三并排守门排（半径 0.585）"，
                    // 触发圆一下子小了 —— 玩家停机位虽然还在 z=21.6，但**圆上的最坏点变了**
                    // （以前可以站在 x=±1.4 那两头，现在只能站到 ±0.585）。
                    // 锥形是拿最坏点算的，于是可见范围从 [−3.69, 1.90] 变成 [−4.43, 1.90]，
                    // 中点左移 0.36 米。排面不跟着挪，最左边那只就会贴到锥边上。
                    // **这就是"改一个半径，另一个地方的数字跟着失效"的现场。**
                    EnemyLineOffsetX = -1.26f,
                    EnemyLineOffsetZ = 26.0f,

                    // 走廊口（相对偏移）。探针 0.05 m 精测：z=23.35 处左墙还在 1.95 m，
                    // z=23.40 处已经退到 13.65 m —— 所以拐角在 (23.35, 23.40]。
                    // 取**靠后**那一端（23.40）：锥顶越靠前、锥形越窄，是保守的一侧。
                    MouthOffsetZ = 23.40f,
                    MouthLeftOffsetX = -1.95f,
                    MouthRightOffsetX = 1.95f,

                    // 交叉口本身在排面 z 处的墙（实测：左 13.65 / 右 1.95，取保守的 13.60 / 1.90）
                    EdgeLeftOffsetX = -13.60f,
                    EdgeRightOffsetX = 1.90f,

                    // 2.4 米是"两只立牌（最宽 1.37）之间留出 1 米空隙"的间距。
                    // 走廊里是 1.70，这里能到 2.4 —— 那是 1.4 倍。
                    // 再往上就浪费了：玩家在 4~5 米外看，间距超过约 3 米时最外侧那只已经偏出 30°。
                    EnemySpacing = 2.4f,

                    // 排面处可用半宽（= 到最近那面墙的距离：右墙 1.90 距中心 −0.9 是 2.80）。
                    // 它比可见半宽 (3.69+1.90)/2 = 2.795 稍紧一点，两条约束正好势均力敌。
                    FloorHalfWidth = 2.80f,

                    // 实测：交叉口净高 3.0 米（主走廊是 3.09）。立牌高 1.45，绰绰有余。
                    ClearHeight = 3.0f,
                },
            };
        }

        /// <summary>按 id 找战场地；找不到返回 null（= 用走廊兜底摆法）。</summary>
        public static CombatArena FindArena(string arenaId)
        {
            if (string.IsNullOrEmpty(arenaId)) return null;

            List<CombatArena> all = BuildArenas();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i] != null && all[i].Id == arenaId) return all[i];
            }
            return null;
        }

        /// <summary>
        /// 节点 → 战场地。**加一行 = 把一场战斗搬到宽处**，GameFlowHost 一行都不用改。
        ///
        /// 【为什么不用在 MapNodeSpec 上加一个 ArenaId 字段】
        /// 那要改 L3（Orchestration），而核心层指纹（Tools/core-fingerprint.sh）存在的意义
        /// 正是"加内容不该动核心"。节点摆哪儿是**关卡数据**，不是编排规则 —— 所以它留在内容层。
        ///
        /// 【目前只有一场】交叉口在 z≈26，而敌1/敌2 分别在 z=3 / z=12 触发 ——
        /// 那两处离交叉口 23 米 / 14 米，敌人摆过去会小到看不清（1.45 米高的立牌在 14 米外
        /// 只占约 6° 视角）。所以它们只能留在走廊里，同时正好当 A/B 对照。
        /// </summary>
        public static CombatArena ArenaForNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;

            if (nodeId == NodeIds.Boss) return FindArena(ArenaIds.Crossroads);
            return null;
        }

        // ————————————————————————————————————————————————
        //  遗物（S24）
        // ————————————————————————————————————————————————

        /// <summary>
        /// 六件基础遗物。**覆盖三个时机各至少一件** —— 这不是凑数：
        /// 只有"开局型"的遗物表跑起来是看不出时机拆分的，而时机拆错正是这张表最容易犯的错
        /// （"最大生命 +10"写成战斗钩子 ⇒ 每打一场血条长一截）。
        ///
        /// 数值刻意选得小：现阶段要验证的是**管线通不通**，不是平衡。
        /// 但"铜灯笼 +1 能量"是个例外 —— 它足够强，强到玩家一眼能看出"这件遗物生效了"。
        /// </summary>
        public static IRelicCatalog BuildRelics()
        {
            return RelicBuilder.BuildAll(BuildRelicDefinitions());
        }

        /// <summary>
        /// 遗物的**可序列化形态**（S26）。S24 那张表是直接 new RelicSpec 并塞委托，
        /// 那种写法烘不进资产 —— 因为"6 点护甲"只存在于一段"运行时会 new 出 6"的代码里。
        /// 现在数值与种类是两个独立字段，于是它既能在代码里写、也能存进 .asset。
        ///
        /// **加一件遗物 = 在这里加一段**；想让它出现在资产里，跑一次菜单
        /// `yx3d/只重建遗物资产`（或全量 `yx3d/生成原型资产`）。
        /// </summary>
        public static List<RelicDefinition> BuildRelicDefinitions()
        {
            List<RelicDefinition> list = new List<RelicDefinition>();

            // ① 开局型 · 加区
            list.Add(Relic(RelicIds.WornAmulet, "磨旧的护身符", "最大生命 +12",
                Stat(StatKind.MaxHp, 12)));

            // ② 开局型 · 加区（能量是最容易被感知的一件）
            list.Add(Relic(RelicIds.BrassLantern, "铜灯笼", "每回合能量 +1",
                Stat(StatKind.EnergyPerTurn, 1)));

            // ③ 开局型 · 手牌上限（S24 前这做不到：Run.HandSize 是个没人读的死字段）
            list.Add(Relic(RelicIds.WidePouch, "宽口牌袋", "手牌上限 +1（每回合多抽一张）",
                Stat(StatKind.HandSize, 1)));

            // ④ 战斗型 · 只在每场第一回合跑一次
            list.Add(Relic(RelicIds.IronRing, "铁环", "战斗开始时获得 6 点护甲",
                Hook(RelicHookKind.CombatStartBlock, 6)));

            // ⑤ 伤害型 · AfterApply（反伤要读"真正扣了多少血"）
            list.Add(Relic(RelicIds.ThornCharm, "荆棘护符", "受到攻击后，对攻击者造成 3 点伤害",
                Hook(RelicHookKind.Thorn, 3)));

            // ⑥ 伤害型 · PreBlock 150（力量之后、易伤之前）—— Order 的示范件
            list.Add(Relic(RelicIds.HuntersMark, "猎人之印", "你造成的伤害 +25%",
                Hook(RelicHookKind.PlayerDamageBonus, 25)));

            return list;
        }

        private static RelicDefinition Relic(string id, string displayName, string description,
                                            params IRelicPart[] parts)
        {
            RelicDefinition def = new RelicDefinition
            {
                Id = id,
                DisplayName = displayName,
                Description = description,
            };

            if (parts != null)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i] != null) parts[i].ApplyTo(def);
                }
            }

            return def;
        }

        private static RelicStatDef Stat(StatKind kind, int value)
        {
            return new RelicStatDef { Kind = kind, Mode = RelicStatMode.Add, Value = value };
        }

        private static RelicHookDef Hook(RelicHookKind kind, int magnitude)
        {
            return new RelicHookDef { Kind = kind, Magnitude = magnitude };
        }

        /// <summary>
        /// 开局随机抽 count 件（不重复）。种子化，所以同一个 seed 每次开到的遗物相同。
        ///
        /// 【为什么随机而不是写死】写死的话"每局不同"这件事就只能靠地图，
        /// 而玩家对"这局我拿了什么"的感知远强于"这局敌人摆在哪"。
        ///
        /// 【为什么洗牌而不是"随机取 k 次"】取 k 次要不重复就得自己维护已选集合，
        /// 而 Rng.Shuffle 已经是确定性的、且与抽牌堆/奖励池共用同一套口径。
        /// </summary>
        public static List<string> PickStartingRelics(IRelicCatalog catalog, Rng rng, int count)
        {
            // 开局抽取与宝箱/boss 掉落**共用同一个候选定义**（RelicDrops.IsCandidate：
            // 排除角色特性、排除已持有）。各写一遍的话，"角色特性不进随机池"这条
            // 迟早只写在一处 —— 而它不会报错，只会让某局开局多一件专属遗物。
            return RelicDrops.Roll(catalog, null, rng, count);
        }
    }
}
