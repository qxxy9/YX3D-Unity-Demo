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
        // ——— S49：六张"补答案"的牌 ———
        public const string HeavyBlow = "heavy_blow";
        public const string Sunder = "sunder";
        public const string Cleanse = "cleanse";
        public const string Press = "press";
        public const string Fortify = "fortify";
        public const string Drain = "drain";

        public const string HeavyBlowPlus = "heavy_blow_plus";
        public const string SunderPlus = "sunder_plus";
        public const string CleansePlus = "cleanse_plus";
        public const string PressPlus = "press_plus";
        public const string FortifyPlus = "fortify_plus";
        public const string DrainPlus = "drain_plus";

        // ——— S54：消耗牌 ———
        public const string Terminate = "terminate";
        public const string Gamble = "gamble";
        public const string TerminatePlus = "terminate_plus";
        public const string GamblePlus = "gamble_plus";

        // ——— S56：从手牌选牌的卡 ———
        public const string Forfeit = "forfeit";
        public const string Refine = "refine";
        public const string ForfeitPlus = "forfeit_plus";
        public const string RefinePlus = "refine_plus";

        // ——— S58：普通（非消耗）抽牌，用来验"过抽" ———
        public const string Survey = "survey";
        public const string SurveyPlus = "survey_plus";

        // ——— S63：弃牌流（弃置 = 进弃牌堆，还会被抽回来）———
        public const string QuickTurn = "quick_turn";
        public const string QuickTurnPlus = "quick_turn_plus";
        public const string Salvage = "salvage";
        public const string SalvagePlus = "salvage_plus";
        public const string Echo = "echo";
        public const string EchoPlus = "echo_plus";
        public const string HollowRing = "hollow_ring";
        public const string HollowRingPlus = "hollow_ring_plus";
        public const string Ember = "ember";
        public const string EmberPlus = "ember_plus";
        public const string Nightwalk = "nightwalk";
        public const string NightwalkPlus = "nightwalk_plus";

        // ——— S64：被弃置时触发的牌 ———
        public const string EchoPage = "echo_page";
        public const string EchoPagePlus = "echo_page_plus";
        public const string BarbShell = "barb_shell";
        public const string BarbShellPlus = "barb_shell_plus";
        public const string PowderKeg = "powder_keg";
        public const string PowderKegPlus = "powder_keg_plus";

        // ——— S65：牌堆操作（从弃牌堆打捞 / 把弃牌堆洗回去）———
        public const string Dredge = "dredge";
        public const string DredgePlus = "dredge_plus";
        public const string Recycle = "recycle";
        public const string RecyclePlus = "recycle_plus";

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

        // ——— S81：第 2 层的守门人（灰烬君王）———
        //
        // 它和黑曜守卫不是"同一个 boss 换个血条"：一阶段是**两段伤害**和更重的延迟账，
        // 血量过半后换一套只有三拍的暴走表（打得更急、蓄力更重）。
        // 复用的是同一套词条（伤害/护甲/易伤/延迟），没有新效果种类。
        public const string EmberKingCleave = "emberking_cleave";
        public const string EmberKingCarapace = "emberking_carapace";
        public const string EmberKingBrand = "emberking_brand";
        public const string EmberKingCollapse = "emberking_collapse";

        public const string EmberKingStorm = "emberking_storm";       // 二阶段
        public const string EmberKingPyre = "emberking_pyre";         // 二阶段

        // ——— S85：第 2 层小怪招式 ———
        public const string AcolyteKindle = "acolyte_kindle";
        public const string AcolyteBrand = "acolyte_brand";
        public const string AcolyteEmber = "acolyte_ember";

        public const string MawSwallow = "maw_swallow";
        public const string MawFlow = "maw_flow";
        public const string MawShell = "maw_shell";

        public const string MoltenGnaw = "molten_gnaw";
        public const string MoltenHeat = "molten_heat";

        public const string StokerBellows = "stoker_bellows";
        public const string StokerBlast = "stoker_blast";
        public const string StokerScorch = "stoker_scorch";

        // ——— S114：第 2 层第二批小怪 ———
        //
        // 【为什么是这两只】S85 那四只已经把"伤害型 / 叠甲型 / 快攻型 / 成长型"占满了，
        // 但第二层**没有任何一只会削你**：四只全是"它打你、你打它"。
        // 诵者补上控制（虚弱），焦壳兽补上防守（高甲 + 荆棘），
        // 这样"先打谁"在第二层才真的有两种答案。
        public const string ChanterWhisper = "chanter_whisper";
        public const string ChanterStrip = "chanter_strip";
        public const string ChanterRobe = "chanter_robe";

        public const string ShellCurl = "shell_curl";
        public const string ShellGrind = "shell_grind";
        public const string ShellSpray = "shell_spray";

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

        // S72：事件的"另一种付法" —— 同一个收益，两条价签
        public const string BuyChest = "buy_chest";       // 宝箱：用钱换遗物
        public const string Scavenge = "scavenge";        // 尸堆：用血换金币

        // ——— S114：第 2 层两个专属事件的选项 ———
        //
        // 【为什么第二个层的事件要换"价签"而不是换"货"】
        // 第 2 层原来和第一层用同一批事件（营火/宝箱/神龛/尸堆），差别只有数量。
        // 换货（比如"给更强的遗物"）会直接改写经济曲线；换价签只改**你怎么付**，
        // 玩家的决策变了，数值天花板没有动。
        public const string ForgeTemper = "forge_temper";   // 熔炉：用血换一次升级
        public const string ForgeWarm = "forge_warm";       // 熔炉：只要那点余温
        public const string ScaleWeigh = "scale_weigh";     // 熔渣的秤：用血换一大笔钱

        // ——— S92：诅咒遗物的三个货架位（血锈的祭坛）———
        //
        // 每张卡 = 一件**明码标价**的遗物：名字是遗物名，效果只有一条 GainRelicById。
        // 代价写在卡的 Note 上（CardText 会把它接在效果后面），玩家在点之前读得到。
        public const string PactBloodrage = "pact_bloodrage";   // 血怒护符：每回合 −1 血 / +1 力量
        public const string PactEmberHeart = "pact_ember_heart"; // 余烬之心：开场回 3 血 / 战斗结束 −1 上限
        public const string PactBoneBelt = "pact_bone_belt";     // 碎骨腰带：上限 −5 / 开场 6 层荆棘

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

        // ——— S103：两个角色各扩 8 张（池子从 16/18 到 24/26）———
        //
        // 【为什么要扩】一局只看得到 12~15 张候选，而池子只有 16/18 张 ——
        // 覆盖率到八九成，意味着每局的构筑几乎一样。扩到 24/26 才降到五六成。
        //
        // 【其中各 2 张是"补机制空洞"的新种类】
        //   守誓者：盾击 —— 护甲第一次能换成伤害（此前叠甲只为少掉血）
        //   拾荒者：清空弹匣 —— 第一次按"本回合弃了几张"结算（此前弃牌只是过牌成本）
        public const string ShieldBash = "shield_bash";
        public const string ShieldBashPlus = "shield_bash_plus";
        public const string Bedrock = "bedrock";
        public const string BedrockPlus = "bedrock_plus";
        public const string WideSwing = "wide_swing";
        public const string WideSwingPlus = "wide_swing_plus";
        public const string ThornWall = "thorn_wall";
        public const string ThornWallPlus = "thorn_wall_plus";
        public const string BloodOath = "blood_oath";
        public const string BloodOathPlus = "blood_oath_plus";
        public const string IronVigil = "iron_vigil";
        public const string IronVigilPlus = "iron_vigil_plus";
        public const string Hammerfall = "hammerfall";
        public const string HammerfallPlus = "hammerfall_plus";
        public const string LastStand = "last_stand";
        public const string LastStandPlus = "last_stand_plus";

        public const string EmptyMag = "empty_mag";
        public const string EmptyMagPlus = "empty_mag_plus";
        public const string Screech = "screech";
        public const string ScreechPlus = "screech_plus";
        public const string Rummage = "rummage";
        public const string RummagePlus = "rummage_plus";
        public const string Patchwork = "patchwork";
        public const string PatchworkPlus = "patchwork_plus";
        public const string Whetstone = "whetstone";
        public const string WhetstonePlus = "whetstone_plus";
        public const string Sift = "sift";
        public const string SiftPlus = "sift_plus";
        public const string JunkSling = "junk_sling";
        public const string JunkSlingPlus = "junk_sling_plus";
        public const string SalvageRun = "salvage_run";
        public const string SalvageRunPlus = "salvage_run_plus";

        // ——— S125：每角色 6 张，只做"流派核心"与"流派桥"，不做通用牌 ———
        //
        // 【为什么不再加通用牌】24/26 张池子已经让每局覆盖率降到五六成，
        // 真正的短板不是数量，是**流派不成型**：四个流派各只有 5~6 张，
        // 玩家从头到尾只抽到 2~3 张相关牌，凑不出连锁。
        // 所以这 12 张全部投在现有流派上，不开新流派 ——
        // 开新流派会稀释牌池，想抽的那张更难出现。

        // 守誓者 · 护甲流的两块地基。
        // 现有护甲牌（铁壁/磐石/荆棘壁垒/背水/铁卫）全是"这一回合的甲"，
        // 而 Fortify 是**每回合开始自动补甲**的永久状态 —— 这才是"越早打越赚"的核心。
        public const string OathBulwark = "oath_bulwark";
        public const string OathBulwarkPlus = "oath_bulwark_plus";
        public const string IronSpike = "iron_spike";
        public const string IronSpikePlus = "iron_spike_plus";

        // 守誓者 · 第二个护甲 payoff。
        // 盾击是 0 费、基础伤害 0 —— 只在甲很厚时值得打；
        // 碎盾 1 费、基础伤害 5 —— 甲薄时也能当普通攻击用。两者是不同时机，不是重复。
        public const string ShieldCrush = "shield_crush";
        public const string ShieldCrushPlus = "shield_crush_plus";

        // 守誓者 · 两座桥：攻守互换。
        public const string Bladewall = "bladewall";
        public const string BladewallPlus = "bladewall_plus";
        public const string SteadyGrip = "steady_grip";
        public const string SteadyGripPlus = "steady_grip_plus";

        // 守誓者 · 力量流的过牌。力量牌（锋锐/暴怒）都是"打自己"，占节奏；
        // 没牌的时候叠了力量也打不出去，这张是补那个洞的。
        public const string WarCry = "war_cry";
        public const string WarCryPlus = "war_cry_plus";

        // 拾荒者 · 两个 payoff 各自的第二张。
        // 空鸣（按缺手牌）与清空弹匣（按已弃牌数）各只有一张，抽不到就没流派；
        // 补一张便宜的、一张贵的，让"这条轴"在一局里真的能出现两次。
        public const string EmptyChamber = "empty_chamber";
        public const string EmptyChamberPlus = "empty_chamber_plus";
        public const string Pulverize = "pulverize";
        public const string PulverizePlus = "pulverize_plus";

        // 拾荒者 · 循环核心。这个角色的资源是"手牌流转速度"，
        // 抽得不够快，弃牌 payoff 就永远攒不起来。
        public const string Torrent = "torrent";
        public const string TorrentPlus = "torrent_plus";
        public const string SalvagePage = "salvage_page";
        public const string SalvagePagePlus = "salvage_page_plus";

        // 拾荒者 · 两座桥：过牌时顺手防御 / 防御时顺手回能。
        public const string Sidestep = "sidestep";
        public const string SidestepPlus = "sidestep_plus";
        public const string QuickStop = "quick_stop";
        public const string QuickStopPlus = "quick_stop_plus";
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

        /// <summary>第 2 层的守门人（S77）：守卫 + 一只腐蚀蛛，总血量更厚、也要分目标。</summary>
        public const string BossWardenAct2 = "boss_warden_act2";

        // ——— S85：第 2 层专属小怪遭遇 ———
        /// <summary>侍从单只：新敌人第一次出现，先让它单独露一次脸。</summary>
        public const string AcolyteSolo = "act2_acolyte";

        /// <summary>侍从 + 巨口：一个叠甲上易伤、一个纯打你 —— "先打谁"第一次成为问题。</summary>
        public const string AcolytePair = "act2_acolyte_pair";

        /// <summary>两只巨口：没有 debuff，只有 30 点/回合的纯伤害，专门考护甲够不够厚。</summary>
        public const string MawPair = "act2_maw_pair";

        /// <summary>两只爬行者：血少但每回合都咬，逼你"能不能在两回合内清掉一只"。</summary>
        public const string CrawlerPack = "act2_crawler_pack";

        /// <summary>司炉单只：让"倒计时"这套机制单独露一次脸。</summary>
        public const string Stoker = "act2_stoker";

        /// <summary>司炉 + 爬行者：一个越来越疼、一个稳定磨你 —— 先杀谁都很痛。</summary>
        public const string StokerPack = "act2_stoker_pack";

        // ——— S114：第 2 层第二批遭遇 ———
        //
        // 【为什么先给诵者一场单挑】虚弱是这套战斗里最不直观的负面（它不改变数字，
        // 只让你的伤害变钝）。第一次遇到它必须能看清"我打了 12，怎么只掉 9"，
        // 单挑时没有第二个敌人干扰，这一点才读得出来。
        public const string ChanterSolo = "act2_chanter_solo";

        /// <summary>诵者 + 巨口：不打诵者，巨口那一口永远比你以为的更耐打。</summary>
        public const string ChanterMaw = "act2_chanter_maw";

        /// <summary>焦壳兽单只：让"叠甲 + 荆棘"这套防守机制单独露一次脸。</summary>
        public const string ShellSolo = "act2_shell_solo";

        /// <summary>
        /// 焦壳兽 + 诵者：一面墙 + 一个削弱者。
        ///
        /// 【为什么不是"焦壳兽 + 侍从"】第一版是那个组合，自动对局 8 局 **0 胜**（平均 −2.1 血）。
        /// 原因是两个乘数叠在一起：侍从的易伤把焦壳兽的 9 点变成 13.5，而玩家还得同时破两堵墙
        /// （12 甲 / 10 甲）。普通遭遇（不是精英、不是 boss）不该是必死局 —— 玩家走进去是没得选的。
        /// 换成诵者之后压力从"打得疼"变成"打得慢"：虚弱让你的输出掉 25%，墙因此更难破，
        /// 但不至于三个回合就把你打死。
        /// </summary>
        public const string ShellChanter = "act2_shell_chanter";

        /// <summary>
        /// 三敌同场（侍从 + 巨口 + 爬行者）—— **第二层的精英**（S88）。
        ///
        /// 【为什么把它从普通池挪到精英】实测（初始牌组、只打攻击）：
        ///   精英·断骨者 8/8（剩 34）· 精英·守夜 8/8（剩 42）
        ///   act2_ash_trio 0/8（3 回合倒在 −4）
        /// 它已经比第一层精英硬得多，放在普通池里当"随机遭遇"只会让玩家觉得运气差。
        /// 升格成精英之后：位置可选（精英节点那一排通常有出口）、有遗物回报、每局恰好一场。
        ///
        /// 【id 必须以 elite 开头】`GoldFor` 按 id 里的这个词取金币档位（30 + 层级加成）。
        /// 这条约定从 S31 就在用，见 EncounterIds 的注释。
        /// </summary>
        public const string EliteAshTrio = "elite_ash_trio";

        // ——— S61：精英遭遇 ———
        //
        // 【id 必须带 "elite"】GoldFor 按 id 里的这个词取档位（30 金）。
        // 这条约定是**权宜**（命名承担了规则），但它已经在 S31 就写下了，
        // 现在改会让旧存档/日志里的 id 对不上 —— 所以照约定走，并把约定写在这里。
        public const string EliteBonebreaker = "elite_bonebreaker";
        public const string EliteVigil = "elite_vigil";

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

        /// <summary>灰烬君王（S81）：第 2 层的守门人。一阶段四拍，血量过半换三拍暴走表。</summary>
        public const string EmberKing = "emberking";

        // ——— S85：第 2 层专属小怪 ———
        //
        // 【为什么必须专属】第 2 层原来借用第一层后段的敌人池 —— 玩家打到第二层，
        // 遇到的还是"黏液怪 / 爬虫 / 荆棘守卫"，只是组合换了换。
        // 层与层之间最直观的差别是**脸**，不是数值。
        /// <summary>灰烬侍从：给自己叠甲，同时给玩家挂易伤 —— 不打掉它，后面那下会疼一倍。</summary>
        public const string EmberAcolyte = "ember_acolyte";

        /// <summary>熔渣巨口：纯压力型。三拍里两拍是伤害，一拍叠甲，逼你在它叠甲前抢血。</summary>
        public const string SlagMaw = "slag_maw";

        /// <summary>熔核爬行者：28 血、两拍循环、每回合 12~13 点。血少但要抢在它磨死你之前解决。</summary>
        public const string MoltenCrawler = "molten_crawler";

        /// <summary>灰烬司炉：每三拍给自己 +3 力量 —— 打得越久，它每次越疼。是一道倒计时。</summary>
        public const string AshStoker = "ash_stoker";

        // ——— S114：第 2 层第二批小怪 ———
        /// <summary>
        /// 灰烬诵者（38 血，三拍）：唯一会给玩家挂**虚弱**的第二层敌人。
        /// 它自己伤害不高（9 点），但那层虚弱会让你的大牌变钝 ——
        /// 和巨口同时出现时，"先杀谁"第一次有了第二种答案。
        /// </summary>
        public const string AshChanter = "ash_chanter";

        /// <summary>
        /// 焦壳兽（50 血，三拍）：叠甲 + 自挂荆棘。它逼你攒一次大伤害，
        /// 而不是用多段小攻击去磨 —— 第二层唯一一只"惩罚小牌"的敌人。
        /// </summary>
        public const string CinderShell = "cinder_shell";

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

        // ——— S61：精英（一局只遇到一个）———
        //
        // 【为什么不复用现有的 11 种】精英如果只是"同样的怪、血 ×1.6"，
        // 玩家一眼看穿，风险—回报就退化成"多花两回合"。两种精英各提出一个新问题：
        //   · 断骨者：拖不得 —— 它每三拍给自己 +3 力量，晚一回合代价就翻倍。
        //   · 守夜骑士：拖也不得 —— 它的伤害建在自己的护甲上，越拖甲越厚、砸得越狠。

        /// <summary>断骨者：三拍循环（易伤重锤 → 碾骨 → 自增力量），逼你在中段解决。</summary>
        public const string Bonebreaker = "bonebreaker";

        /// <summary>守夜骑士：四拍循环（立盾 → 突刺 → 审判 → 号令），伤害吃自己的护甲。</summary>
        public const string Vigil = "vigil";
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

        /// <summary>尸堆（S72）：唯一"给金币"的事件 —— 代价是血。</summary>
        public const string CorpsePile = "event_corpse_pile";

        // ——— S93：三件诅咒遗物各自的"遭遇" ———
        //
        // 【为什么不再是一个祭坛摆三件】S92 的祭坛把三件货摆在一起，读起来像"货架"，
        // 而这三件各自的代价差得太远（每回合掉血 / 每场掉上限 / 一次性掉 5 点上限），
        // 摆在一起玩家只会挑"最不疼的那件"。拆成三个事件之后，每一件都有自己的处境：
        // 你是在一个具体的场景里遇到它，而不是在菜单上比价。
        // 频率由生成器控制（每层恰好一个，从三件里随机挑），见 NodeMapGenerator.PlaceCurseEvent。
        public const string BloodPact = "event_blood_pact";
        public const string EmberHeart = "event_ember_heart";
        public const string BoneBelt = "event_bone_belt";

        // ——— S114：第 2 层专属事件 ———
        //
        // 【为什么它们只出现在第 2 层】两者的代价都是"当场掉血"，而第 2 层的玩家
        // 已经有一副成型牌组 —— 拿血去换升级/金币才划算。第一层换，换来的东西撑不到底。
        /// <summary>熔炉的嘴：把手伸进还烫的炉膛，换一次升级（或干脆烤烤手）。</summary>
        public const string ForgeMouth = "event_forge_mouth";

        /// <summary>熔渣的秤：一杆还在滴东西的秤，称的是你的血。</summary>
        public const string SlagScale = "event_slag_scale";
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

        // S49
        public const string TacticalNotes = "relic_tactical_notes";
        public const string ThickHide = "relic_thick_hide";
        public const string HuntersMark = "relic_hunters_mark";

        // ——— S62：补齐"让对手变弱"与"乘区生命"两条轴 ———
        public const string CleftMask = "relic_cleft_mask";
        public const string WarDrum = "relic_war_drum";
        public const string PatchCloak = "relic_patch_cloak";
        public const string LinenWrap = "relic_linen_wrap";
        public const string GravelPouch = "relic_gravel_pouch";
        public const string WatchBell = "relic_watch_bell";

        // ——— S92：三件"有价"的遗物（只从血锈的祭坛获得，不进随机掉落）———
        public const string Bloodrage = "relic_bloodrage";
        public const string EmberHeart = "relic_ember_heart";
        public const string BoneBelt = "relic_bone_belt";

        /// <summary>
        /// 夜行契约（S113）：黑夜模式的身份标识。**不可掉落、不可移除**，
        /// 由 GameFlowHost 在开局按模式授予。它只负责显示，结算在宿主里按节点做。
        /// </summary>
        public const string NightPact = "relic_night_pact";
    }

    /// <summary>
    /// 角色 id（S102）。**加一个角色 = 这里加一个常量 + BuildCharacters 里加一条。**
    ///
    /// 【为什么 id 用英文小写、不用中文】id 会进存档、进日志、进断言。
    /// 中文 id 在日志里无法区分"是 id 还是显示名"，排查时容易误读。
    /// </summary>
    public static class CharacterIds
    {
        public const string Oathsworn = "oathsworn";     // 守誓者：力量 / 护甲 / 单体
        public const string Scavenger = "scavenger";     // 拾荒者：弃牌 / 循环 / 手牌
    }

    public static class PrototypeContent
    {
        public const int PlayerMaxHp = 60;
        public const int EnergyPerTurn = 3;
        public const int HandSize = 5;

        /// <summary>
        /// 开局**随机**再给几件遗物（角色专属那件不算在内，S102）。
        ///
        /// 【为什么从 2 改成 1】角色现在固定带 1 件专属遗物，所以随机部分减到 1 之后，
        /// 开局总数仍然是 2 件 —— 强度不变，但"我是谁"由专属那件保证，
        /// 不再被随机性噪声盖住。0 = 只发专属那件。
        /// </summary>
        public const int StartingRelicCount = 1;

        /// <summary>
        /// 两个可玩角色（S102）。**加角色只改这里 + CharacterIds。**
        ///
        /// 【卡池怎么切】34 张非基础牌按"机制"一分为二，**两套清单不相交**（断言 CL4 盯着）：
        ///   守誓者 —— 力量 / 护甲 / 单体爆发：牌与牌之间靠"面板数值"叠加，
        ///             一回合打两三张就够，手牌不讲究顺序。
        ///   拾荒者 —— 弃牌 / 循环 / 手牌经济：靠"抽 → 挑 → 弃"把牌序拧快，
        ///             空鸣吃"手牌少"、刺壳吃"被弃置"，所以它要的是**节奏**而不是面板。
        ///
        /// 【为什么基础牌不进任何一套清单】打击 / 重击 / 防御 / 翻检是**起手牌**，
        /// 它们既是两个角色共用的（不该算谁的专属），也不该出现在战利品三选一里
        /// （老规则 S31：奖励里出现"打击"等于白打一场）。起手牌由 StartingDeck 单独给。
        ///
        /// 【为什么升级版也不进清单】升级是休息处的产物。池里直接发升级版，
        /// 休息处的"磨砺"就没有存在理由了 —— 两处奖励互相贬值。
        /// </summary>
        public static List<CharacterSpec> BuildCharacters()
        {
            List<CharacterSpec> list = new List<CharacterSpec>();

            // ——— 守誓者 ———
            // 起手 = 原来的默认牌组，一张不动。老玩家（如果真有）不会觉得陌生。
            // 遗物「铁环」：开场 6 点护甲 —— 它把"第一回合先挨一下"这件事变得可承受，
            // 正是这个角色"慢但稳"的性格。
            list.Add(new CharacterSpec(
                CharacterIds.Oathsworn,
                "守誓者",
                "把誓言钉进铁里。护甲与力量，一寸一寸往前挪。",
                "血厚、能扛，靠护甲换回合、靠力量滚雪球。前两回合打不出爆发，第三回合开始每张牌都变重。",
                PlayerMaxHp, EnergyPerTurn, HandSize, StartingGold,
                new List<string>
                {
                    CardIds.Strike, CardIds.Strike, CardIds.Strike,
                    CardIds.Bash, CardIds.Defend, CardIds.Defend, CardIds.Discover,
                },
                new List<string> { RelicIds.IronRing },
                CardPoolIds.CombatReward,     // 历史 id，就是它的战利品池
                new List<string>
                {
                    CardIds.Cleave, CardIds.IronWave, CardIds.Harden, CardIds.Flurry,
                    CardIds.HeavyBlow, CardIds.Sunder, CardIds.Fortify, CardIds.Cleanse,
                    CardIds.Press, CardIds.Terminate, CardIds.Edge, CardIds.Frenzy,
                    CardIds.TwinCut, CardIds.Gaze, CardIds.Breathe, CardIds.Drain,
                    // S103：护甲链的零件 + 第二张群伤
                    CardIds.ShieldBash, CardIds.Bedrock, CardIds.WideSwing, CardIds.ThornWall,
                    CardIds.BloodOath, CardIds.IronVigil, CardIds.Hammerfall, CardIds.LastStand,
                    // S125：护甲流两块地基 + 第二个 payoff + 两座桥 + 力量流过牌
                    CardIds.OathBulwark, CardIds.IronSpike, CardIds.ShieldCrush,
                    CardIds.Bladewall, CardIds.SteadyGrip, CardIds.WarCry,
                },
                "#C8A165"));

            // ——— 拾荒者 ———
            // 起手直接给"疾转 + 空鸣"：一进第一场战斗，玩家就能看见这个角色的核心动作
            // （抽一张、丢一张），而不是等第三次奖励才凑出机制。
            // 血少 8 点 —— 它的容错来自"更快把牌打出去"，不是来自血条。
            // 遗物「宽口牌袋」：每回合多抽一张，等于把"循环"这条轴再拧紧一圈。
            list.Add(new CharacterSpec(
                CharacterIds.Scavenger,
                "拾荒者",
                "什么都能捡，什么都能扔。手牌越空，出手越狠。",
                "脆，但牌序快。靠弃牌换来更多抽牌与能量，手牌越少「空鸣」越疼；打错一回合就再也没机会。",
                PlayerMaxHp - 8, EnergyPerTurn, HandSize, StartingGold,
                new List<string>
                {
                    CardIds.Strike, CardIds.Strike, CardIds.Corrode,
                    CardIds.Defend, CardIds.Defend,
                    CardIds.QuickTurn, CardIds.HollowRing,
                },
                new List<string> { RelicIds.WidePouch },
                "reward_combat_scavenger",
                new List<string>
                {
                    CardIds.Charge, CardIds.Corrode, CardIds.Bandage,
                    CardIds.QuickTurn, CardIds.Salvage, CardIds.Echo,
                    CardIds.HollowRing, CardIds.Ember, CardIds.Nightwalk,
                    CardIds.EchoPage, CardIds.BarbShell, CardIds.PowderKeg,
                    CardIds.Dredge, CardIds.Recycle, CardIds.Gamble,
                    CardIds.Forfeit, CardIds.Refine, CardIds.Survey,
                    // S103：弃牌计数的 payoff + 更多能推进循环的牌
                    CardIds.EmptyMag, CardIds.Screech, CardIds.Rummage, CardIds.Patchwork,
                    CardIds.Whetstone, CardIds.Sift, CardIds.JunkSling, CardIds.SalvageRun,
                    // S125：两个 payoff 各补一张 + 循环核心 + 两座桥
                    CardIds.EmptyChamber, CardIds.Pulverize, CardIds.Torrent,
                    CardIds.SalvagePage, CardIds.Sidestep, CardIds.QuickStop,
                },
                "#7FA8C8"));

            return list;
        }

        /// <summary>角色表（按 id 查）。运行时与断言共用同一份，避免"断言测的是另一个表"。</summary>
        public static ICharacterCatalog BuildCharacterCatalog()
        {
            DictionaryCharacterCatalog catalog = new DictionaryCharacterCatalog();
            List<CharacterSpec> all = BuildCharacters();
            for (int i = 0; i < all.Count; i++) catalog.Add(all[i]);
            return catalog;
        }

        /// <summary>
        /// 找不到角色时的兜底：守誓者。
        ///
        /// 【为什么兜底而不是报错崩】角色 id 来自两处：玩家点击、存档。
        /// 存档可能是旧版本写的（那时还没有 CharacterId 字段）。让它崩等于"旧档全部打不开"，
        /// 而正确行为是"当成守誓者继续"—— 那是旧档唯一可能的角色。
        /// </summary>
        public static CharacterSpec DefaultCharacter()
        {
            List<CharacterSpec> all = BuildCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Id == CharacterIds.Oathsworn) return all[i];
            }
            return all.Count > 0 ? all[0] : null;
        }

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
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 18) }));

            // Block 的目标解析在 PickTargetFor 里是 source —— 敌人用它就是"给自己加甲"，
            // 这也是本次三种敌人里唯一用到"目标不是玩家"的地方，且**不需要改解析逻辑**。
            cards.Add(new CardSpec(CardIds.WardenBulwark, "黑曜壁垒", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 16) }));

            // 【★ 整个 boss 的看点在这张牌】给玩家挂 Deferred：
            // 玩家**下个回合开始时**一次性受这个数，而且**不吃护甲、不过乘区**
            // （见 StatusRuntime.DeferredPayoutHook 与 StatusCatalog 里 Deferred 的说明）。
            // 于是意图预告必须把这件事说清楚 —— 铭牌上会显示「延迟 12」，
            // 玩家有整整一个回合决定"先把它打死"还是"硬吃这一下"。
            cards.Add(new CardSpec(CardIds.WardenCharge, "蓄能裂变", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Deferred, 16) }));

            cards.Add(new CardSpec(CardIds.WardenQuake, "断层余震", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 10),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 2),
                }));

            // ——— 灰烬君王（S81）：第 2 层的守门人 ———
            //
            // 【为什么不是"守卫换个血条"】同一场战斗打第二遍，玩家只会觉得"又是它"。
            // 这四拍刻意换了两个东西：
            //   ① **多段伤害**（崩落 10×2）—— 单次大甲挡不住，逼你换计算方式；
            //   ② **更重的延迟账**（20 点）—— 配合 S81 的"延迟真的延后一回合"，
            //      玩家现在有一个完整回合去决定"先压血还是先活下来"。
            cards.Add(new CardSpec(CardIds.EmberKingCleave, "烬灭斩", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 15),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 1),
                }));

            cards.Add(new CardSpec(CardIds.EmberKingCarapace, "灰壳", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 14) }));

            cards.Add(new CardSpec(CardIds.EmberKingBrand, "余烬烙印", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Deferred, 20) }));

            cards.Add(new CardSpec(CardIds.EmberKingCollapse, "崩落", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 10),
                    new EffectSpec(EffectKind.Damage, 10),
                }));

            // ——— 二阶段：血量过半后改用的三拍表 ———
            //
            // 【为什么是"更快"而不是"更疼"】一阶段已经有 15~20 的单拍，再加数值只是数字变大；
            // 三拍循环让**同样的回合数里挨更多次**，玩家的策略要从"挡一下"变成"连续挡"。
            cards.Add(new CardSpec(CardIds.EmberKingStorm, "灰烬风暴", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 9),
                    new EffectSpec(EffectKind.Damage, 9),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 1),
                }));

            cards.Add(new CardSpec(CardIds.EmberKingPyre, "焚身", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Deferred, 24) }));

            // ——— 第 2 层专属小怪（S85）———
            //
            // 两只都只用现有词条（伤害/护甲/易伤/延迟），没有新效果种类 ——
            // 它们的新意来自**组合**：一个叠甲上易伤，一个纯打你。
            cards.Add(new CardSpec(CardIds.AcolyteKindle, "薪火", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 12) }));

            cards.Add(new CardSpec(CardIds.AcolyteBrand, "灼印", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 7),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 1),
                }));

            cards.Add(new CardSpec(CardIds.AcolyteEmber, "引燃", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Deferred, 12) }));

            cards.Add(new CardSpec(CardIds.MawSwallow, "吞咽", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 15) }));

            cards.Add(new CardSpec(CardIds.MawFlow, "熔流", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 7),
                    new EffectSpec(EffectKind.Damage, 7),
                }));

            cards.Add(new CardSpec(CardIds.MawShell, "凝壳", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 14) }));

            // 熔核爬行者（S87）：28 血、两拍循环。和巨口相反 —— 它不叠甲、血也少，
            // 但每回合稳定 12~13 点，拖三回合就吃掉你半条命。
            cards.Add(new CardSpec(CardIds.MoltenGnaw, "啃噬", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 6),
                    new EffectSpec(EffectKind.Damage, 6),
                }));

            cards.Add(new CardSpec(CardIds.MoltenHeat, "灼热", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 7),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 1),
                }));

            // 灰烬司炉（S87）：+3 力量是**整场有效**的（Strength 不衰减），
            // 所以它是一道倒计时：第 1 拍 10、第 4 拍 13、第 7 拍 16……打得越久越疼。
            cards.Add(new CardSpec(CardIds.StokerBellows, "鼓风", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 3) }));

            cards.Add(new CardSpec(CardIds.StokerBlast, "焚风", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 10) }));

            cards.Add(new CardSpec(CardIds.StokerScorch, "余灼", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Deferred, 14) }));

            // ——— 第 2 层第二批小怪（S114）———
            //
            // 灰烬诵者：三拍里有一拍完全不打你，只让你变弱。
            //
            // 【★ 为什么第 1 拍是"低语"（虚弱），而不是"褫夺"（伤害 + 虚弱）】
            // 和侍从那条注释同一个道理：如果它排在同伴前面，先动手会改掉同伴这一拍的伤害，
            // 而**意图铭牌是按基础数值预告的** —— 玩家看到 15，实际挨 11 或 19。
            // 虚弱只减玩家造成的伤害，不影响敌人预告，所以这一拍本身是安全的；
            // 把它放第一拍是为了让玩家在第一回合就看见"我变弱了"，而不是打完了才发现。
            cards.Add(new CardSpec(CardIds.ChanterWhisper, "低语", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Weak, 2) }));

            cards.Add(new CardSpec(CardIds.ChanterStrip, "褫夺", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 9) }));

            cards.Add(new CardSpec(CardIds.ChanterRobe, "灰袍", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 10) }));

            // 焦壳兽：叠甲 + 荆棘。荆棘是**它挨打时反伤**，所以它惩罚的是"多段小攻击"。
            //
            // 【数值为什么是 2 而不是 5】玩家的多段牌多是"3 点打两次"这种量级，
            // 反 2 点正好让"打两下"变成明显亏本，但不至于让多段牌完全不能用 ——
            // 这个敌人的目的是**换一种打法**，不是删掉一整类牌。
            cards.Add(new CardSpec(CardIds.ShellCurl, "蜷壳", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 10),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Thorns, 2),
                }));

            cards.Add(new CardSpec(CardIds.ShellGrind, "碾磨", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 9) }));

            cards.Add(new CardSpec(CardIds.ShellSpray, "喷渣", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 5),
                    new EffectSpec(EffectKind.Damage, 5),
                }));

            // ——— 精英招式（S61）———
            //
            // 【它们和普通敌人的差别不是"数值更大"，是"逼你换打法"】
            //   断骨者：每三拍给自己 +3 力量 —— 打得越久，每次挨的越多。它是一道**倒计时**。
            //   守夜骑士：伤害建在**自己的护甲**上 —— 你越不打它，它甲越厚、砸得越狠。
            // 两者都只用现有词条（力量 / 护甲 / 易伤 / 虚弱），没有引入任何新效果种类。
            // 这就是"内容层扩得起"的真正原因：规则层早就把这些词准备好了。
            cards.Add(new CardSpec("bonebreaker_hammer", "断骨锤", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 11),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 1),
                }));

            cards.Add(new CardSpec("bonebreaker_grind", "碾骨", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 15) }));

            cards.Add(new CardSpec("bonebreaker_roar", "仰天咆哮", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 3) }));

            cards.Add(new CardSpec("vigil_plate", "立盾", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Block, 14) }));

            cards.Add(new CardSpec("vigil_thrust", "盾缘突刺", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 8),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Weak, 1),
                }));

            // 【★ 守夜骑士的看点】伤害 = max(自身护甲 / 2, 10)。
            // 同一张牌在"刚立完盾"和"被破甲之后"打出来完全是两个数 ——
            // 于是「破甲」类牌对它从"锦上添花"变成"必须带"。
            cards.Add(new CardSpec("vigil_judge", "审判", 0, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.DamageFromBlock, 10) }));

            cards.Add(new CardSpec("vigil_order", "号令", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 2) }));

            // ——— 能力牌（S30）：CardType.Power 第一次有内容 ———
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

            // ——— S49：六张"补答案"的牌 ———
            //
            // 【为什么是这六张】敌人已经提出四类问题（荆棘惩罚多段、壁垒叠甲、
            // 双子削弱你、倒计时爆发），而玩家可获卡只有 12 张、几乎没有"应对机制"的牌。
            // 这六张各自对着一个具体问题，不是"再来点数值更大的攻击"。
            //
            // 【为什么它们不改游戏的核心循环】全部只用到 Damage / Block / Heal / Draw /
            // GainEnergy / ApplyStatus 这些已有配方，加上本轮真正新增的两条（破甲 / 净化）
            // 和一个新状态（加固）—— 加牌不需要回来改结算逻辑，这是"数据驱动"该有的样子。

            // ① 重锤：单次高伤。荆棘守卫（每次都反伤）教的正是"别用多段"，这是它的答案。
            CardSpec heavyBlow = new CardSpec(CardIds.HeavyBlow, "重锤", 2, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 13) });
            heavyBlow.UpgradedIntoId = CardIds.HeavyBlowPlus;
            cards.Add(heavyBlow);

            cards.Add(new CardSpec(CardIds.HeavyBlowPlus, "重锤+", 2, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[] { new EffectSpec(EffectKind.Damage, 17) }));

            // ② 破甲：伤害不高，但把目标护甲清零。壁垒（每回合砌 8 甲）的答案。
            // 【为什么先破甲再打】顺序决定它能不能吃到自己的破甲收益 —— 破甲在前，
            // 这一击才打得实；反过来就只是"打完顺手清一下剩下的甲"。
            CardSpec sunder = new CardSpec(CardIds.Sunder, "破甲", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.RemoveBlock, 0),
                    new EffectSpec(EffectKind.Damage, 6),
                });
            sunder.UpgradedIntoId = CardIds.SunderPlus;
            cards.Add(sunder);

            cards.Add(new CardSpec(CardIds.SunderPlus, "破甲+", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.RemoveBlock, 0),
                    new EffectSpec(EffectKind.Damage, 9),
                }));

            // ③ 净化：清掉自己的虚弱 / 易伤 / 延迟。双子（一个上虚弱一个上易伤）的答案。
            CardSpec cleanse = new CardSpec(CardIds.Cleanse, "净化", 1, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Cleanse, 0) });
            cleanse.UpgradedIntoId = CardIds.CleansePlus;
            cards.Add(cleanse);

            cards.Add(new CardSpec(CardIds.CleansePlus, "净化+", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.Cleanse, 0) }));

            // ④ 抢攻：换节奏。0 费换 1 能量 + 1 张牌，手牌不增、能量净赚 —— 用来抢"倒计时"那几拍。
            CardSpec press = new CardSpec(CardIds.Press, "抢攻", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.GainEnergy, 1),
                    new EffectSpec(EffectKind.Draw, 1),
                });
            press.UpgradedIntoId = CardIds.PressPlus;
            cards.Add(press);

            cards.Add(new CardSpec(CardIds.PressPlus, "抢攻+", 0, CardCategory.Combat, CardType.Skill,
                TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.GainEnergy, 2),
                    new EffectSpec(EffectKind.Draw, 2),
                }));

            // ⑤ 铁壁：护甲流的成长核心。每层 = 每回合开场多 N 点护甲，且不衰减。
            // 【为什么不是"一次性给一堆甲"】那样它只是张更大的防御牌，和「强韧」重复；
            // 持久产出才让"这回合堆甲"变成投资而不是消费。
            CardSpec fortify = new CardSpec(CardIds.Fortify, "铁壁", 1, CardCategory.Combat, CardType.Power,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Fortify, 2) });
            fortify.UpgradedIntoId = CardIds.FortifyPlus;
            cards.Add(fortify);

            cards.Add(new CardSpec(CardIds.FortifyPlus, "铁壁+", 1, CardCategory.Combat, CardType.Power,
                TargetKind.Self, new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Fortify, 3) }));

            // ⑥ 饮血：造成伤害并回血。没有新机制（Damage + Heal 都已有），但那点回复
            // 让"贪一刀"变成有回报的选择 —— 现在玩家只能靠休息处回血。
            CardSpec drain = new CardSpec(CardIds.Drain, "饮血", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 8),
                    new EffectSpec(EffectKind.Heal, 4),
                });
            drain.UpgradedIntoId = CardIds.DrainPlus;
            cards.Add(drain);

            cards.Add(new CardSpec(CardIds.DrainPlus, "饮血+", 1, CardCategory.Combat, CardType.Attack,
                TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 10),
                    new EffectSpec(EffectKind.Heal, 6),
                }));

            // ——— S54：两张「消耗」牌 ———
            //
            // 消耗（Exhaust）= 打出后本场不再出现。它和"能力牌"共用一条离场通道，
            // 但**理由不同**：能力牌是"永久状态不能被重复兑现"，消耗牌是"给强牌一个代价"。
            //
            // 【为什么这两张值得存在】现在牌组的问题不是"牌不够强"，而是**每张牌都能反复用**：
            // 一个 20 张的循环里，你能无限次打出同一张强牌。消耗牌第一次引入"这个决定只做一次"，
            // 于是"什么时候用它"本身成了决策 —— 而不是"抽到了就无脑打"。
            CardSpec terminate = new CardSpec(CardIds.Terminate, "终结", 2, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.Damage, 20) });
            terminate.Exhaust = true;
            terminate.UpgradedIntoId = CardIds.TerminatePlus;
            cards.Add(terminate);

            CardSpec terminatePlus = new CardSpec(CardIds.TerminatePlus, "终结+", 2, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.Damage, 26) });
            terminatePlus.Exhaust = true;
            cards.Add(terminatePlus);

            // 0 费的爆发抽牌：用来找关键牌（护甲、破甲），用完就没了。
            // 和「抢攻」的区别是"抽 3 张一次性"对"抽 1 张可循环"——一个是冲刺，一个是引擎。
            CardSpec gamble = new CardSpec(CardIds.Gamble, "孤注", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 3) });
            gamble.Exhaust = true;
            gamble.UpgradedIntoId = CardIds.GamblePlus;
            cards.Add(gamble);

            CardSpec gamblePlus = new CardSpec(CardIds.GamblePlus, "孤注+", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 4) });
            gamblePlus.Exhaust = true;
            cards.Add(gamblePlus);

            // ——— S56：两张「从手牌选牌」的卡 ———
            //
            // 这一类牌引入了本作第一次"跨越多个帧的效果"：打出后不会立刻结束，
            // 而是欠玩家一次选牌（见 HandPickSpec 与 CombatManager.PendingHandPick）。
            //
            // 【两张卡分别演示两条规则】
            //   弃械 = Exactly 1：消耗 1 张是**代价**，少选一张就等于没付代价，必须选满
            //   精炼 = AtMost  2：消耗是**机会**，手牌不够或不想扔时应该允许不选
            // 同一个字段（PickFromHand）靠 Rule 区分 —— 规则只有一处定义，UI 不重复判。
            CardSpec forfeit = new CardSpec(CardIds.Forfeit, "弃械", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 2) });
            // 自身也必须消耗：不标的话"抽 2 弃 1"净赚一张牌，可以无限循环。
            forfeit.Exhaust = true;
            forfeit.PickFromHand = new HandPickSpec(1, HandPickRule.Exactly, HandPickOutcome.Exhaust);
            forfeit.UpgradedIntoId = CardIds.ForfeitPlus;
            cards.Add(forfeit);

            CardSpec forfeitPlus = new CardSpec(CardIds.ForfeitPlus, "弃械+", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 3) });
            forfeitPlus.Exhaust = true;
            forfeitPlus.PickFromHand = new HandPickSpec(1, HandPickRule.Exactly, HandPickOutcome.Exhaust);
            cards.Add(forfeitPlus);

            CardSpec refine = new CardSpec(CardIds.Refine, "精炼", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 2) });
            refine.Exhaust = true;
            refine.PickFromHand = new HandPickSpec(2, HandPickRule.AtMost, HandPickOutcome.Exhaust);
            refine.UpgradedIntoId = CardIds.RefinePlus;
            cards.Add(refine);

            CardSpec refinePlus = new CardSpec(CardIds.RefinePlus, "精炼+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 3) });
            refinePlus.Exhaust = true;
            refinePlus.PickFromHand = new HandPickSpec(2, HandPickRule.AtMost, HandPickOutcome.Exhaust);
            cards.Add(refinePlus);

            // ——— S58：普通抽牌（不消耗） ———
            //
            // 【为什么需要它】牌池里此前所有"抽 2 张"都标了消耗（弃械 / 精炼），
            // 于是无法验证"牌库不够时抽牌会不会把刚打出的自己抽回来" ——
            // 而消耗牌打完就离场，这个边界永远走不到。
            // 这张就是那个探针：1 费抽 2、不消耗，可以反复用，过抽时能看出真行为。
            CardSpec survey = new CardSpec(CardIds.Survey, "勘察", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 2) });
            survey.UpgradedIntoId = CardIds.SurveyPlus;
            cards.Add(survey);

            cards.Add(new CardSpec(CardIds.SurveyPlus, "勘察+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 3) }));

            // ——— S63：弃牌流（六张）———
            //
            // 【为什么是"弃"而不是"消耗"】消耗是**永久删掉**（本场不再出现），代价一次性；
            // 弃置只是进弃牌堆，还会被抽回来。前者是"这张牌没了"，后者是"这张牌等会儿再来"。
            // 所以弃牌流的形状是**循环**（抽 → 挑 → 弃 → 更快抽回），而不是消耗流的"一次性爆发"。
            //
            // 【为什么全部写成"先抽后弃"】PickFromHand 是**待办**，在卡牌效果结算完之后才生效
            // （见 CombatManager.BeginHandPick）。所以"抽 N 再弃 M"的执行顺序天然是对的，
            // 而"先弃 M 再造成伤害"根本表达不出来 —— 弃的时候伤害已经结算完了。
            // 这一条约束决定了整套牌只能围绕"抽完再挑"，不能围绕"弃作代价"。
            CardSpec quickTurn = new CardSpec(CardIds.QuickTurn, "疾转", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 1) });
            quickTurn.PickFromHand = new HandPickSpec(1, HandPickRule.Exactly, HandPickOutcome.Discard);
            quickTurn.UpgradedIntoId = CardIds.QuickTurnPlus;
            cards.Add(quickTurn);

            cards.Add(new CardSpec(CardIds.QuickTurnPlus, "疾转+", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 2) })
            {
                PickFromHand = new HandPickSpec(1, HandPickRule.Exactly, HandPickOutcome.Discard),
            });

            // 拆解 = 把"手上的存量"换成能量。
            //
            // 【★ 必须是 Exactly 2，不能是 AtMost】AtMost 意味着"一张都不弃也能拿 2 能量" ——
            // 那就是一张 1 费换 2 能量的牌，净赚 1 点且没有任何代价，比所有引擎牌都强，
            // 还能反复抽到反复用（它自己不消耗）。用户第一眼就看出来了。
            // 改成必须弃 2 张之后，它才是一笔**交易**：两张手牌换一点净能量。
            CardSpec salvage = new CardSpec(CardIds.Salvage, "拆解", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.GainEnergy, 2) });
            salvage.PickFromHand = new HandPickSpec(2, HandPickRule.Exactly, HandPickOutcome.Discard);
            salvage.UpgradedIntoId = CardIds.SalvagePlus;
            cards.Add(salvage);

            CardSpec salvagePlus = new CardSpec(CardIds.SalvagePlus, "拆解+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[]
                {
                    new EffectSpec(EffectKind.GainEnergy, 2),
                    new EffectSpec(EffectKind.Draw, 1),
                })
            {
                PickFromHand = new HandPickSpec(2, HandPickRule.Exactly, HandPickOutcome.Discard),
            };
            cards.Add(salvagePlus);

            // 回响 = 大过滤：一次抽三张、**必须**丢掉两张。
            //
            // 【S64b 调数值】原来是 2 费「抽 3、至多弃 2」—— 两处都错：
            //   · 2 费抽 3 是**亏节奏**的（同费的攻击牌在打 12~16 伤），没人愿意为过牌付 2 费；
            //   · AtMost 意味着"一张不弃也能抽 3"，那就成了「勘察」（1 费抽 2）的上位替代。
            // 现在 1 费 + Exactly 2：它变成一张**真实的过滤器** —— 你必须扔掉两张，
            // 而"扔掉的两张"正好是弃置触发件的扳机（刺壳 +8 甲 ×2）。
            CardSpec echo = new CardSpec(CardIds.Echo, "回响", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 3) });
            echo.PickFromHand = new HandPickSpec(2, HandPickRule.Exactly, HandPickOutcome.Discard);
            echo.UpgradedIntoId = CardIds.EchoPlus;
            cards.Add(echo);

            cards.Add(new CardSpec(CardIds.EchoPlus, "回响+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 4) })
            {
                PickFromHand = new HandPickSpec(2, HandPickRule.Exactly, HandPickOutcome.Discard),
            });

            // 空鸣 = 弃牌流的收尾。手牌越空越疼 —— 这是这套牌唯一的 payoff 型伤害。
            CardSpec hollowRing = new CardSpec(CardIds.HollowRing, "空鸣", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.DamageFromMissingHand, 6) });
            hollowRing.UpgradedIntoId = CardIds.HollowRingPlus;
            cards.Add(hollowRing);

            cards.Add(new CardSpec(CardIds.HollowRingPlus, "空鸣+", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.DamageFromMissingHand, 9) }));

            // 余烬 = 打完顺手丢一张。弃置在这里是**收招**（精简牌序），不是代价 ——
            // 顺序上它必然发生在伤害之后（PickFromHand 是待办），文案也就不说"用弃牌换伤害"。
            CardSpec ember = new CardSpec(CardIds.Ember, "余烬", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.Damage, 12) });
            ember.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            ember.UpgradedIntoId = CardIds.EmberPlus;
            cards.Add(ember);

            cards.Add(new CardSpec(CardIds.EmberPlus, "余烬+", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.Damage, 16) })
            {
                PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard),
            });

            // 夜行 = 这套牌唯一的防守件。弃牌流会把护甲位挤掉，没有它就只能全靠输出压过去。
            CardSpec nightwalk = new CardSpec(CardIds.Nightwalk, "夜行", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[]
                {
                    new EffectSpec(EffectKind.Block, 8),
                    new EffectSpec(EffectKind.Draw, 1),
                });
            nightwalk.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            nightwalk.UpgradedIntoId = CardIds.NightwalkPlus;
            cards.Add(nightwalk);

            cards.Add(new CardSpec(CardIds.NightwalkPlus, "夜行+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[]
                {
                    new EffectSpec(EffectKind.Block, 11),
                    new EffectSpec(EffectKind.Draw, 1),
                })
            {
                PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard),
            });

            // ——— S64：三张「被弃置时」触发的牌 ———
            //
            // 【它们补的是弃牌流缺的那一半】前面六张解决"怎么弃"，
            // 这三张解决"**为什么要弃它**" —— 没有它们，弃牌只是把牌换掉，
            // 弃哪张只取决于"哪张现在没用"；有了它们，手牌里会有"故意留着等弃"的牌。
            //
            // 【为什么效果不写在 Effects 里】那是"打出来"的行为。这三张的核心价值在**离手方式**：
            // 打出只是保底，被弃置才是全额（见 CardSpec.DiscardEffects 的说明）。
            // 残页：0 费抽 1 / 被弃置时抽 2。
            //
            // 【S64b 调数值】原来是 1 费抽 1、被弃置抽 1 —— 用户原话"弃掉才能抽一张感觉有点太弱"。
            // 那句话对两半都成立：
            //   · 打出：1 费抽 1 比「勘察」（1 费抽 2）还差，没有任何理由带它；
            //   · 被弃置：抽 1 只是"补回自己"，等于**弃它不亏**，而不是"弃它赚"。
            // 现在打出改成 0 费（不占节奏），被弃置抽 2（净赚一张）——
            // 它从"谁都不想带的过牌"变成"留在手里等弃"的燃料。
            CardSpec echoPage = new CardSpec(CardIds.EchoPage, "残页", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 1) });
            echoPage.DiscardEffects = new[] { new EffectSpec(EffectKind.Draw, 2) };
            echoPage.UpgradedIntoId = CardIds.EchoPagePlus;
            cards.Add(echoPage);

            CardSpec echoPagePlus = new CardSpec(CardIds.EchoPagePlus, "残页+", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 2) });
            echoPagePlus.DiscardEffects = new[] { new EffectSpec(EffectKind.Draw, 2) };
            cards.Add(echoPagePlus);

            CardSpec barbShell = new CardSpec(CardIds.BarbShell, "刺壳", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Block, 5) });
            barbShell.DiscardEffects = new[] { new EffectSpec(EffectKind.Block, 8) };
            barbShell.UpgradedIntoId = CardIds.BarbShellPlus;
            cards.Add(barbShell);

            CardSpec barbShellPlus = new CardSpec(CardIds.BarbShellPlus, "刺壳+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Block, 7) });
            barbShellPlus.DiscardEffects = new[] { new EffectSpec(EffectKind.Block, 11) };
            cards.Add(barbShellPlus);

            CardSpec powderKeg = new CardSpec(CardIds.PowderKeg, "炸药包", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.EnemyAll,
                new[] { new EffectSpec(EffectKind.Damage, 4) });
            powderKeg.DiscardEffects = new[] { new EffectSpec(EffectKind.Damage, 7) };
            powderKeg.UpgradedIntoId = CardIds.PowderKegPlus;
            cards.Add(powderKeg);

            CardSpec powderKegPlus = new CardSpec(CardIds.PowderKegPlus, "炸药包+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.EnemyAll,
                new[] { new EffectSpec(EffectKind.Damage, 6) });
            powderKegPlus.DiscardEffects = new[] { new EffectSpec(EffectKind.Damage, 10) };
            cards.Add(powderKegPlus);

            // ——— S65：两张「牌堆操作」 ———
            //
            // 【为什么是"放回牌堆顶"而不是"拿回手牌"】拿回手牌等于**当场多一张可打的牌**，
            // 那是 2 费以上的强度；放回牌堆顶是"下回合开头会抽到它"，
            // 玩家要为它等一整个回合 —— 同一个效果，两种时序，是完全不同的牌。
            //
            // 【为什么它属于弃牌流】弃牌流把牌扔进弃牌堆之后，那些牌就只剩"等自然洗牌"一条路；
            // 这张牌给玩家一次**主动指定**的机会：把刚刚扔掉的关键牌捡回来。
            CardSpec dredge = new CardSpec(CardIds.Dredge, "打捞", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 1) });
            dredge.PickFromDiscardCount = 1;
            dredge.UpgradedIntoId = CardIds.DredgePlus;
            cards.Add(dredge);

            CardSpec dredgePlus = new CardSpec(CardIds.DredgePlus, "打捞+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 2) });
            dredgePlus.PickFromDiscardCount = 1;
            cards.Add(dredgePlus);

            // 回炉 = 把整个弃牌堆洗回抽牌堆。
            //
            // 【它和「打捞」的分工】打捞是"我指定一张"，回炉是"全部回去、但顺序随机"。
            // 后者更适合"弃牌堆已经堆了一大坨、我只想再洗一次牌"的场合，
            // 也是"牌组越薄循环越快"这条思路的收尾件。
            CardSpec recycle = new CardSpec(CardIds.Recycle, "回炉", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.ShuffleDiscardIntoDraw, 1) });
            recycle.UpgradedIntoId = CardIds.RecyclePlus;
            cards.Add(recycle);

            CardSpec recyclePlus = new CardSpec(CardIds.RecyclePlus, "回炉+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[]
                {
                    new EffectSpec(EffectKind.ShuffleDiscardIntoDraw, 1),
                    new EffectSpec(EffectKind.Draw, 1),
                });
            cards.Add(recyclePlus);

            // ——— 事件类卡牌：只能由 CardChoice 模态打，战斗里打出会被显式拒绝 ———
            //
            // 【S72：每张卡都挂价签】原来这三个选项都是**单方面给予**，而一局里必须打的排数
            // 恒为 1（只有 boss），于是"绕开战斗、只走事件"是严格最优解 ——
            // 实测一局拿到 5 件遗物、只打了 1 场。现在每个选项都要付出点什么：
            //   休息 ← 20 金（没钱就选不了，选项直接不出现）
            //   磨砺 ← 6 血
            //   开箱 ← 8 血
            //
            // 【★ S92：火堆退回"纯收益"】上面那套价签里，只有火堆是错的。
            // 理由是一条实测数据：事件节点是**摊在三列上**的（一层 6.4 个事件 ÷ 3 列），
            // 而玩家一局只走其中一列 —— 一条路上真正能撞见的火堆平均只有 **0.76 个**
            // （另一测：40% 的局一个都撞不到）。"全图唯一的回血点"本来就是碰运气，
            // 再给它挂 20 金的价签，等于把"回血"变成了"偶尔能用钱买的回血"。
            // 而 S72 想堵的那个漏洞（绕开战斗只走事件）真正的堵口是**可绕配额**
            // （SkippableRows：一局必打 4~5 场）—— 事件再多也换不来一场战斗。
            // 所以：火堆免费，代价由**稀有度**承担；宝箱（8 血 / 30 金）和尸堆（6 血）
            // 的价签保持不变 —— 它们才是"白拿一件东西"的那两个。
            cards.Add(new CardSpec(CardIds.Rest, "休息", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[]
                {
                    new EffectSpec(EffectKind.Rest, RestHeal),
                }));

            // 【名字从「升级」改成「磨砺」】S72 时它要流血，名字得对得上代价；
            // S92 起不再流血，但这个名字依然贴切 —— 火堆旁做的事就是磨家伙。
            // 这张卡同时被神龛的随机池引用（{休息, 磨砺, 开箱} 里抽两张），
            // 所以"磨砺"这个名字在神龛里也会出现 —— 语义是一致的。
            cards.Add(new CardSpec(CardIds.Upgrade, "磨砺", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[]
                {
                    new EffectSpec(EffectKind.Upgrade, 1),
                }));

            // S5 时「开启」是靠**复用 Rest 回血 20** 表达的（那次要证明"加内容不改核心"）。
            // S25 起它有了自己的语义：**开箱 = 获得一件遗物**。
            // 这是本轮唯一一次"加新效果种类"—— 于是 Logic 侧多了 GainRelic 一个执行器与一行注册，
            // 而这张卡本身仍然只是一行数据（效果配方 + 数值）。
            //
            // 【为什么不再顺带回血】回血是休息处的职责。开箱若"又给遗物又回血"，
            // 每一排只要放着宝箱，其他两个选项就没有被考虑的理由了 —— 那等于把选择取消了。
            cards.Add(new CardSpec(CardIds.OpenChest, "开启", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[]
                {
                    new EffectSpec(EffectKind.GainRelic, 1),
                    // 负数的 Rest = 扣血（RestExecutor 走的是同一个加法，见 EventEffectExecutors）
                    new EffectSpec(EffectKind.Rest, -ChestHurt),
                }));

            // 宝箱的第二种付法：不想流血就掏钱。两条路都通向"一件遗物"，
            // 区别只是拿什么换 —— 选择本身就是这一格的内容。
            cards.Add(new CardSpec(CardIds.BuyChest, "典当", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[]
                {
                    new EffectSpec(EffectKind.SpendGold, ChestBuyCost),
                    new EffectSpec(EffectKind.GainRelic, 1),
                }));

            cards.Add(new CardSpec(CardIds.LeaveChest, "离开", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new EffectSpec[0]));

            // ——— 尸堆（S72）：唯一"给金币"的事件 ———
            // 【为什么需要它】原来金币只有一种来源（打赢战斗给），而没有一种事件消耗它。
            // 于是"钱"在局内是单向堆积的废纸。尸堆把两头接上：拿血换钱，钱再换别的。
            cards.Add(new CardSpec(CardIds.Scavenge, "搜刮", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[]
                {
                    new EffectSpec(EffectKind.Rest, -ScavengeHurt),
                    new EffectSpec(EffectKind.GainGold, ScavengeGold),
                }));

            // ——— 血锈的祭坛（S92）：明码标价的诅咒遗物 ———
            //
            // 【三张卡 = 三个货架位】每张只做一件事：把**指定的**那件遗物放进背包。
            // 代价不在效果链上（它每一场/每一回合都在收），所以写在 Note 里，
            // 由 CardText 接在效果后面 —— 玩家在点之前读得到，这才叫"明知有代价还去拿"。
            //
            // 【为什么不做成"随机给一件诅咒遗物"】那样这个事件就变成了抽奖：
            // 同样的代价换到什么全看运气，玩家没法做决定，也就谈不上取舍。
            cards.Add(PactCard(CardIds.PactBloodrage, "血怒护符", RelicIds.Bloodrage,
                "代价：每回合结束失去 1 点生命"));

            cards.Add(PactCard(CardIds.PactEmberHeart, "余烬之心", RelicIds.EmberHeart,
                "代价：每场战斗结束，生命上限 −1"));

            cards.Add(PactCard(CardIds.PactBoneBelt, "碎骨腰带", RelicIds.BoneBelt,
                "代价：生命上限 −5（立刻生效）"));

            // ——— S114：第 2 层专属事件的两张选项 ———
            //
            // 熔炉：−8 血换一次升级。火堆的「磨砺」是免费的，但火堆一局平均只有 0.76 个
            // （实测值），而且那时你多半更需要回血 —— 这一格是"我愿意用血买那一次"的出口。
            cards.Add(new CardSpec(CardIds.ForgeTemper, "淬火", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[]
                {
                    new EffectSpec(EffectKind.Rest, -ForgeHurt),
                    new EffectSpec(EffectKind.Upgrade, 1),
                }));

            // 同一口炉的另一条用法：不图升级，只图那点余温。
            // 它让"我血量见底、牌也够用"的玩家有一个不亏的选择，而不是只能离开。
            cards.Add(new CardSpec(CardIds.ForgeWarm, "烤火", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[] { new EffectSpec(EffectKind.Rest, ForgeHeal) }));

            // 熔渣的秤：15 血换 55 金。比尸堆贵，但一次给得多 —— 差 5 金就能买下那件东西时才有意义。
            cards.Add(new CardSpec(CardIds.ScaleWeigh, "过秤", 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[]
                {
                    new EffectSpec(EffectKind.Rest, -ScaleHurt),
                    new EffectSpec(EffectKind.GainGold, ScaleGold),
                }));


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

            // ══════════════════════════════════════════════════════════
            //  S103：两个角色各扩 8 张
            //
            //  【设计原则】每张牌只做一件能被一句话说清的事，且**都和角色的主轴有关**。
            //  守誓者扩的是"叠甲 → 打出去"这条链的零件；拾荒者扩的是"多弃 → 更快循环"这条链。
            //  不写"两件事都沾一点"的牌 —— 那种牌在 24 张的池子里不会被记住。
            //
            //  【为什么都有升级版】休息处的「磨砺」靠 UpgradedIntoId 找目标。
            //  只加本体不加升级版，那张牌会在升级面板里直接消失（点了没反应那种）。
            // ══════════════════════════════════════════════════════════

            // ——— 守誓者：护甲 / 力量 / 群伤 ———

            // 盾击：护甲流的 payoff。0 费，所以"攒甲再打"不需要额外节奏。
            CardSpec shieldBash = new CardSpec(CardIds.ShieldBash, "盾击", 0, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.DamageFromOwnBlock, 0) });
            shieldBash.UpgradedIntoId = CardIds.ShieldBashPlus;
            cards.Add(shieldBash);

            cards.Add(new CardSpec(CardIds.ShieldBashPlus, "盾击+", 0, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.DamageFromOwnBlock, 4) }));

            // 磐石：一次攒够一回合的甲，代价是消耗（一场只有一次机会）。
            CardSpec bedrock = new CardSpec(CardIds.Bedrock, "磐石", 2, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Block, 14) });
            bedrock.Exhaust = true;
            bedrock.UpgradedIntoId = CardIds.BedrockPlus;
            cards.Add(bedrock);

            CardSpec bedrockPlus = new CardSpec(CardIds.BedrockPlus, "磐石+", 2, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Block, 18) });
            bedrockPlus.Exhaust = true;
            cards.Add(bedrockPlus);

            // 横扫：第二张群伤。三敌同场（精英）时，只有一张顺劈斩是真的打不动。
            CardSpec wideSwing = new CardSpec(CardIds.WideSwing, "横扫", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemyAll,
                new[] { new EffectSpec(EffectKind.Damage, 7) });
            wideSwing.UpgradedIntoId = CardIds.WideSwingPlus;
            cards.Add(wideSwing);

            cards.Add(new CardSpec(CardIds.WideSwingPlus, "横扫+", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemyAll,
                new[] { new EffectSpec(EffectKind.Damage, 9) }));

            // 荆棘壁垒：护甲 + 反击。它让"我不打你"也变成一种输出。
            CardSpec thornWall = new CardSpec(CardIds.ThornWall, "荆棘壁垒", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 5),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Thorns, 3),
                });
            thornWall.UpgradedIntoId = CardIds.ThornWallPlus;
            cards.Add(thornWall);

            cards.Add(new CardSpec(CardIds.ThornWallPlus, "荆棘壁垒+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 7),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Thorns, 4),
                }));

            // 血誓：用血换力量。**这是这个角色第一张"代价牌"** ——
            // 它把"血也是一份资源"这件事摆到台面上，和诅咒遗物是同一条思路。
            CardSpec bloodOath = new CardSpec(CardIds.BloodOath, "血誓", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    // 【S114 修】这里原来是 Rest(-3)。Rest 是事件层效果（改的是局内血量，
                    // 不是这一场的血），战斗表里它是显式拒绝器 —— 打出这张牌会**抛异常**。
                    // 自动对局第一次跑到它就崩了，栈顶写着"事件类效果 Rest 只能在事件类节点结算"。
                    new EffectSpec(EffectKind.LoseHp, 3),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 3),
                });
            bloodOath.UpgradedIntoId = CardIds.BloodOathPlus;
            cards.Add(bloodOath);

            cards.Add(new CardSpec(CardIds.BloodOathPlus, "血誓+", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.LoseHp, 3),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 4),
                }));

            // 铁卫：甲 + 抽一张。低费，用来在"必须防"的回合顺手找关键牌。
            CardSpec ironVigil = new CardSpec(CardIds.IronVigil, "铁卫", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 6),
                    new EffectSpec(EffectKind.Draw, 1),
                });
            ironVigil.UpgradedIntoId = CardIds.IronVigilPlus;
            cards.Add(ironVigil);

            cards.Add(new CardSpec(CardIds.IronVigilPlus, "铁卫+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 9),
                    new EffectSpec(EffectKind.Draw, 1),
                }));

            // 落锤：中费单体 + 易伤。给"重击 2 费 8 伤"补一个更硬的选择。
            CardSpec hammerfall = new CardSpec(CardIds.Hammerfall, "落锤", 2, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 11),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 2),
                });
            hammerfall.UpgradedIntoId = CardIds.HammerfallPlus;
            cards.Add(hammerfall);

            cards.Add(new CardSpec(CardIds.HammerfallPlus, "落锤+", 2, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Damage, 14),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 3),
                }));

            // 背水：甲 + 保留。它和「铁壁」的区别是"这一回合先撑住，下回合甲还在"，
            // 于是它天然是盾击的前置 —— 两回合攒出一次大伤害。
            CardSpec lastStand = new CardSpec(CardIds.LastStand, "背水", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 8),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Fortify, 1),
                });
            lastStand.UpgradedIntoId = CardIds.LastStandPlus;
            cards.Add(lastStand);

            cards.Add(new CardSpec(CardIds.LastStandPlus, "背水+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 11),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Fortify, 1),
                }));

            // ——— 拾荒者：弃牌 / 循环 / 群体 ———

            // 清空弹匣：弃牌流的 payoff。基础值低，靠"这回合弃了几张"涨起来。
            CardSpec emptyMag = new CardSpec(CardIds.EmptyMag, "清空弹匣", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.DamageFromDiscards, 5) });
            emptyMag.UpgradedIntoId = CardIds.EmptyMagPlus;
            cards.Add(emptyMag);

            cards.Add(new CardSpec(CardIds.EmptyMagPlus, "清空弹匣+", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle,
                new[] { new EffectSpec(EffectKind.DamageFromDiscards, 9) }));

            // 尖啸：群伤 + 顺手弃一张（弃的那张会喂给清空弹匣与三个"被弃置"件）。
            CardSpec screech = new CardSpec(CardIds.Screech, "尖啸", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemyAll,
                new[] { new EffectSpec(EffectKind.Damage, 4) });
            screech.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            screech.UpgradedIntoId = CardIds.ScreechPlus;
            cards.Add(screech);

            CardSpec screechPlus = new CardSpec(CardIds.ScreechPlus, "尖啸+", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemyAll,
                new[] { new EffectSpec(EffectKind.Damage, 6) });
            screechPlus.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            cards.Add(screechPlus);

            // 翻找：大过滤。抽三，扔一张 —— 比「回响」轻，因为它不强制扔两张。
            CardSpec rummage = new CardSpec(CardIds.Rummage, "翻找", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 3) });
            rummage.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            rummage.UpgradedIntoId = CardIds.RummagePlus;
            cards.Add(rummage);

            CardSpec rummagePlus = new CardSpec(CardIds.RummagePlus, "翻找+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 4) });
            rummagePlus.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            cards.Add(rummagePlus);

            // 拼凑：护甲 + 弃一张。这个角色的"防"从来不白给 —— 它同时推进循环。
            CardSpec patchwork = new CardSpec(CardIds.Patchwork, "拼凑", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Block, 6) });
            patchwork.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            patchwork.UpgradedIntoId = CardIds.PatchworkPlus;
            cards.Add(patchwork);

            CardSpec patchworkPlus = new CardSpec(CardIds.PatchworkPlus, "拼凑+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Block, 9) });
            patchworkPlus.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            cards.Add(patchworkPlus);

            // 磨刀：0 费 +1 力量，代价是必须扔一张。它是"力量"在这个角色里唯一的入口，
            // 而代价恰好是它需要的东西（弃牌计数）。
            CardSpec whetstone = new CardSpec(CardIds.Whetstone, "磨刀", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 1) });
            whetstone.PickFromHand = new HandPickSpec(1, HandPickRule.Exactly, HandPickOutcome.Discard);
            whetstone.UpgradedIntoId = CardIds.WhetstonePlus;
            cards.Add(whetstone);

            CardSpec whetstonePlus = new CardSpec(CardIds.WhetstonePlus, "磨刀+", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.ApplyStatus, StatusKind.Strength, 2) });
            whetstonePlus.PickFromHand = new HandPickSpec(1, HandPickRule.Exactly, HandPickOutcome.Discard);
            cards.Add(whetstonePlus);

            // 筛拣：抽二弃二。**恰好换掉一半手牌**，是"清空弹匣"最直接的助跑。
            CardSpec sift = new CardSpec(CardIds.Sift, "筛拣", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 2) });
            sift.PickFromHand = new HandPickSpec(2, HandPickRule.Exactly, HandPickOutcome.Discard);
            sift.UpgradedIntoId = CardIds.SiftPlus;
            cards.Add(sift);

            CardSpec siftPlus = new CardSpec(CardIds.SiftPlus, "筛拣+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self,
                new[] { new EffectSpec(EffectKind.Draw, 3) });
            siftPlus.PickFromHand = new HandPickSpec(2, HandPickRule.Exactly, HandPickOutcome.Discard);
            cards.Add(siftPlus);

            // 掷废：群体 + 弃一张。拾荒者的第二张群伤（第一张是炸药包，得先被弃掉）。
            CardSpec junkSling = new CardSpec(CardIds.JunkSling, "掷废", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemyAll,
                new[] { new EffectSpec(EffectKind.Damage, 6) });
            junkSling.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            junkSling.UpgradedIntoId = CardIds.JunkSlingPlus;
            cards.Add(junkSling);

            CardSpec junkSlingPlus = new CardSpec(CardIds.JunkSlingPlus, "掷废+", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemyAll,
                new[] { new EffectSpec(EffectKind.Damage, 8) });
            junkSlingPlus.PickFromHand = new HandPickSpec(1, HandPickRule.AtMost, HandPickOutcome.Discard);
            cards.Add(junkSlingPlus);

            // 回收跑：2 费换 2 能量 + 抽二，代价是弃二 —— 净节奏为零，但把牌序推快两格，
            // 并且给清空弹匣喂两张。这是这个角色最"像引擎"的一张。
            CardSpec salvageRun = new CardSpec(CardIds.SalvageRun, "回收跑", 2, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.GainEnergy, 2),
                    new EffectSpec(EffectKind.Draw, 2),
                });
            salvageRun.PickFromHand = new HandPickSpec(2, HandPickRule.Exactly, HandPickOutcome.Discard);
            salvageRun.UpgradedIntoId = CardIds.SalvageRunPlus;
            cards.Add(salvageRun);

            CardSpec salvageRunPlus = new CardSpec(CardIds.SalvageRunPlus, "回收跑+", 2, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.GainEnergy, 2),
                    new EffectSpec(EffectKind.Draw, 3),
                });
            salvageRunPlus.PickFromHand = new HandPickSpec(2, HandPickRule.Exactly, HandPickOutcome.Discard);
            cards.Add(salvageRunPlus);

            // ——— S125：每角色 6 张（流派核心 + 流派桥）———

            // 【S125 数值：2 费 / 每回合 6 甲，升级 8】
            // 前面试过两版都不对：
            //   2 费 2 甲 —— 1 费牌本身就给 5 甲，要 5 回合才回本，等于花钱买负债；
            //   1 费 2 甲 —— 回本快了，但总量太小，后期没有存在感。
            // 现在这一版是把"回本速度"和"后期收益"同时拉起来：
            // 2 费 ≈ 10 点护甲的价值，每回合 6 甲 ⇒ 不到 2 回合回本，
            // 从第 3 回合起就是纯赚，而且 6 甲足够单独挡住一次普通攻击 ——
            // 它才真正值"一张能力牌"这个名字。
            CardSpec oathBulwark = new CardSpec(CardIds.OathBulwark, "誓约壁垒", 2, CardCategory.Combat,
                CardType.Power, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Fortify, 6),
                });
            oathBulwark.UpgradedIntoId = CardIds.OathBulwarkPlus;
            cards.Add(oathBulwark);

            cards.Add(new CardSpec(CardIds.OathBulwarkPlus, "誓约壁垒+", 2, CardCategory.Combat,
                CardType.Power, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Fortify, 8),
                }));

            // 铁刺：让"叠甲挨打"本身成为一种赢法。
            // 荆棘壁垒是 Block+Thorns 的一次性复合牌；铁刺是纯粹的永久反伤，
            // 打完它之后玩家叠甲的行为语义变了 —— 从"少掉血"变成"他在替自己流血"。
            CardSpec ironSpike = new CardSpec(CardIds.IronSpike, "铁刺", 1, CardCategory.Combat,
                CardType.Power, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Thorns, 3),
                });
            ironSpike.UpgradedIntoId = CardIds.IronSpikePlus;
            cards.Add(ironSpike);

            cards.Add(new CardSpec(CardIds.IronSpikePlus, "铁刺+", 1, CardCategory.Combat,
                CardType.Power, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Thorns, 4),
                }));

            // 碎盾：第二个护甲 payoff。
            // 「盾击」是 0 费、基础伤害 0，只在甲很厚时值得打；
            // 「碎盾」1 费、基础伤害 5，甲薄时也能当普通攻击 —— 两者是不同时机，不是重复。
            CardSpec shieldCrush = new CardSpec(CardIds.ShieldCrush, "碎盾", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.DamageFromOwnBlock, 5),
                });
            shieldCrush.UpgradedIntoId = CardIds.ShieldCrushPlus;
            cards.Add(shieldCrush);

            cards.Add(new CardSpec(CardIds.ShieldCrushPlus, "碎盾+", 1, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.DamageFromOwnBlock, 8),
                }));

            // 铁壁冲击（内部 id 仍叫 bladewall）：攻守互换的桥。
            //
            // 【S125 修：原设计作废】原先是「刃墙」1 费 6 伤害 + 6 护甲 ——
            // 而「铁流」是 1 费 5 + 5。同样的费用、同样的形状、只是每项 +1，
            // 那不是"桥"，是铁流的纯升级版（设计失误，用户一眼看出来了）。
            //
            // 现在改成 2 费、10 护甲 + 4 伤害：和磐石（2 费 14 甲）、重锤（2 费 13 伤）
            // 同价位，但把预算压在防守上 —— 用它的时候你是"挡大伤害顺便还手"，
            // 而不是"想打伤害顺手拿点甲"。使用时机和铁流完全不同。
            CardSpec bladewall = new CardSpec(CardIds.Bladewall, "铁壁冲击", 2, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Block, 10),
                    new EffectSpec(EffectKind.Damage, 4),
                });
            bladewall.UpgradedIntoId = CardIds.BladewallPlus;
            cards.Add(bladewall);

            cards.Add(new CardSpec(CardIds.BladewallPlus, "铁壁冲击+", 2, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.Block, 12),
                    new EffectSpec(EffectKind.Damage, 6),
                }));

            // 沉势：守 → 力的桥。叠甲的同时把力量垫起来，
            // 让"先苟几回合"和"后面越打越重"接上，而不是两个割裂的打法。
            //
            // 【S125 修：同战吼，力量改成锐气】1 费给"护甲 6 + 永久力量 2"，
            // 对照强韧（1 费只给 2 点永久力量），等于白送 6 点甲。
            // 改成临时力量之后，它是"这一回合既挡住又能打重"的双修牌，不亏也不超。
            CardSpec steadyGrip = new CardSpec(CardIds.SteadyGrip, "沉势", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 6),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.TempStrength, 2),
                });
            steadyGrip.UpgradedIntoId = CardIds.SteadyGripPlus;
            cards.Add(steadyGrip);

            cards.Add(new CardSpec(CardIds.SteadyGripPlus, "沉势+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 8),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.TempStrength, 3),
                }));

            // 战吼：力量流的过牌。
            // 锋锐/暴怒都是"打自己"，占掉一个回合的出牌位；没有牌的时候叠了力量也打不出去。
            // 这张把"叠力量"和"补手牌"合成一个动作。
            //
            // 【S125 修：永久力量 → 锐气（本回合力量）】原先 1 费给"永久力量 +2 再送两张牌"，
            // 而锋锐 1 费只给 2 点永久力量 —— 等于白送两张牌，是明显的超模。
            // 改成一次性之后，同样的数值读作"这一回合的爆发"：
            // 配合多段攻击很强，但过了这回合就没了，强度回到正常区间。
            CardSpec warCry = new CardSpec(CardIds.WarCry, "战吼", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.TempStrength, 2),
                    new EffectSpec(EffectKind.Draw, 2),
                });
            warCry.UpgradedIntoId = CardIds.WarCryPlus;
            cards.Add(warCry);

            cards.Add(new CardSpec(CardIds.WarCryPlus, "战吼+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.TempStrength, 3),
                    new EffectSpec(EffectKind.Draw, 2),
                }));

            // 空仓：空手牌 payoff 的第二张。
            // 空鸣是 1 费基础 6；空仓是 0 费基础 3 —— 便宜、能连打，
            // 配合"把手牌一次打空"的回合，它可以在同一个回合出现两三次。
            CardSpec emptyChamber = new CardSpec(CardIds.EmptyChamber, "空仓", 0, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.DamageFromMissingHand, 3),
                });
            emptyChamber.UpgradedIntoId = CardIds.EmptyChamberPlus;
            cards.Add(emptyChamber);

            cards.Add(new CardSpec(CardIds.EmptyChamberPlus, "空仓+", 0, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.DamageFromMissingHand, 5),
                }));

            // 粉碎：弃牌 payoff 的第二张，贵的那个。
            // 清空弹匣是 1 费基础 5，适合本回合只弃了两三张的时候；
            // 粉碎是 2 费基础 8，弃了五六张之后它才是同费段里最重的攻击。
            CardSpec pulverize = new CardSpec(CardIds.Pulverize, "粉碎", 2, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.DamageFromDiscards, 8),
                });
            pulverize.UpgradedIntoId = CardIds.PulverizePlus;
            cards.Add(pulverize);

            cards.Add(new CardSpec(CardIds.PulverizePlus, "粉碎+", 2, CardCategory.Combat,
                CardType.Attack, TargetKind.EnemySingle, new[]
                {
                    new EffectSpec(EffectKind.DamageFromDiscards, 12),
                }));

            // 倾泻：循环核心。这个角色的资源是"手牌流转速度" ——
            // 抽得不够快，弃牌 payoff 永远攒不起来，空手牌 payoff 也打不出第二张。
            // 2 费抽 5 是"用一整个回合换半副牌"，专门给需要连打的那一回合用。
            CardSpec torrent = new CardSpec(CardIds.Torrent, "倾泻", 2, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Draw, 5),
                });
            torrent.UpgradedIntoId = CardIds.TorrentPlus;
            cards.Add(torrent);

            cards.Add(new CardSpec(CardIds.TorrentPlus, "倾泻+", 2, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Draw, 6),
                }));

            // 拾遗：续航核心。把弃牌堆洗回来再抽 ——
            // 弃牌流的资源都在弃牌堆里，不洗回去，第二条循环就起不来。
            CardSpec salvagePage = new CardSpec(CardIds.SalvagePage, "拾遗", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.ShuffleDiscardIntoDraw, 1),
                    new EffectSpec(EffectKind.Draw, 2),
                });
            salvagePage.UpgradedIntoId = CardIds.SalvagePagePlus;
            cards.Add(salvagePage);

            cards.Add(new CardSpec(CardIds.SalvagePagePlus, "拾遗+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.ShuffleDiscardIntoDraw, 1),
                    new EffectSpec(EffectKind.Draw, 3),
                }));

            // 侧身：过牌的桥。0 费抽 1 顺带 5 甲 ——
            // 它让"我需要过牌"和"我需要活过这回合"不再是二选一。
            CardSpec sidestep = new CardSpec(CardIds.Sidestep, "侧身", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 5),
                    new EffectSpec(EffectKind.Draw, 1),
                });
            sidestep.UpgradedIntoId = CardIds.SidestepPlus;
            cards.Add(sidestep);

            cards.Add(new CardSpec(CardIds.SidestepPlus, "侧身+", 0, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 7),
                    new EffectSpec(EffectKind.Draw, 1),
                }));

            // 急停：防御换能量的桥。这个角色最怕"想连打但没能量"，
            // 一张 1 费回 1 能的防御牌，等于让防御那回合不亏节奏。
            CardSpec quickStop = new CardSpec(CardIds.QuickStop, "急停", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 8),
                    new EffectSpec(EffectKind.GainEnergy, 1),
                });
            quickStop.UpgradedIntoId = CardIds.QuickStopPlus;
            cards.Add(quickStop);

            cards.Add(new CardSpec(CardIds.QuickStopPlus, "急停+", 1, CardCategory.Combat,
                CardType.Skill, TargetKind.Self, new[]
                {
                    new EffectSpec(EffectKind.Block, 10),
                    new EffectSpec(EffectKind.GainEnergy, 1),
                }));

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
            catalog.Add(new EnemySpec(EnemyIds.Slime, "黏液怪", 58,
                new List<string> { CardIds.SlimeAttack, CardIds.SlimeHeavy }));

            // 孢子兽：血少、打得轻，但会挂虚弱 —— 和黏液怪组成"一肉一扰"。
            // 它让双敌遭遇不是"同一个敌人打两遍"，而是真的要分先后、要取舍。
            catalog.Add(new EnemySpec(EnemyIds.Spore, "孢子兽", 36,
                new List<string> { CardIds.SporeTouch, CardIds.SporeCloud }));

            // ——— S29：三种新敌人 ———
            //
            // 【加敌人的成本必须能看到】一条 catalog.Add + 若干条招式卡，就是全部。
            // 血量 / 名字 / 牌组 = 三个参数；行动顺序 = 牌组顺序（Turn % Count 轮转）。
            // 不需要动 CombatState、不需要动 CardResolver、不需要动意图预告。

            // 裂爪爬虫：血最少、动得最勤。两段 3 点 —— 薄甲会被它咬穿。
            catalog.Add(new EnemySpec(EnemyIds.Crawler, "裂爪爬虫", 55,
                new List<string> { CardIds.CrawlerRake, CardIds.CrawlerBite }));

            // 蚀骨祭司：不打人，只把玩家的防御和输出一起调低。双敌里"该先杀谁"的那道题。
            catalog.Add(new EnemySpec(EnemyIds.Priest, "蚀骨祭司", 47,
                new List<string> { CardIds.PriestCurse, CardIds.PriestDrain, CardIds.PriestWail }));

            // ——— S32：两种"有节奏"的敌人 ———
            //
            // 行动顺序 = 牌组顺序（Turn % Count 轮转），所以"节奏"就是数组顺序。
            // 腐蚀蛛：喷吐(削你) → 重砸(压你) —— 两拍一循环，没有空过回合。
            catalog.Add(new EnemySpec(EnemyIds.Corroder, "腐蚀蛛", 50,
                new List<string> { "corroder_spit", "corroder_slam" }));

            // 鼓胀囊：鼓胀(自增力量) → 啃咬 → 溃烂爆裂(16+力量) —— 三拍，第三拍是"考试"。
            catalog.Add(new EnemySpec(EnemyIds.Bloater, "鼓胀囊", 47,
                new List<string> { "bloater_swell", "bloater_bite", "bloater_burst" }));

            // ——— S33：三种新敌人 ———

            // 荆棘守卫：第一拍把荆棘立起来（3 层），之后每拍撞 9。
            // 血给到 26 —— 它不该被一波带走，否则荆棘根本没机会生效。
            // 二阶段（S41）：血量降到一半后不再蜷缩，**只撞**。
            // 这是用户举的例子，也是第一个用上"条件行动"的敌人 ——
            // 前半场它靠荆棘逼你少打，后半场它不再护刺、改成纯粹的输出压力。
            catalog.Add(new EnemySpec(EnemyIds.Thornback, "荆棘守卫", 61,
                new List<string> { "thornback_curl", "thornback_ram" },
                50, new List<string> { "thornback_ram" }));

            // 壁垒：奇数拍叠 8 甲，偶数拍砸 max(甲/2, 9)。
            // 血 30：它逼玩家在"打掉甲"和"抢血"之间做选择。
            catalog.Add(new EnemySpec(EnemyIds.Bulwark, "壁垒", 68,
                new List<string> { "bulwark_plate", "bulwark_crush" }));

            // 双 debuff 群怪：各自"挂一次、打一次"，交替。
            catalog.Add(new EnemySpec(EnemyIds.Whisperer, "低语者", 26,
                new List<string> { "whisperer_hush", "whisperer_lash" }));

            catalog.Add(new EnemySpec(EnemyIds.Hexer, "刻咒者", 26,
                new List<string> { "hexer_mark", "hexer_strike" }));

            // ——— S61：两种精英 ———
            //
            // 【血量为什么是 46 / 40（普通是 14~30，boss 66）】
            // 精英要打 4~6 个回合：短于 4 回合它就是"一只血厚的普通怪"，
            // 长于 6 回合它的成长（力量/护甲）就会把玩家压死，变成"必须天胡才能过"。
            // 46 血 ÷ 玩家每回合 10~12 伤害 ≈ 4~5 回合，正好落在"看得见它的第二、三拍"的位置。
            catalog.Add(new EnemySpec(EnemyIds.Bonebreaker, "断骨者", 46,
                new List<string> { "bonebreaker_hammer", "bonebreaker_grind", "bonebreaker_roar" }));

            // 【S73：40 → 52】它第一拍是「立盾」而不是攻击 —— 玩家白赚一个回合的输出窗口。
            // 结果就是它明显比"第一拍就砸下来"的断骨者（46）轻松：实测剩血 51 vs 34。
            //
            // 【为什么是 +12 而不是 +4】40 → 44 实测**什么都没变**（3.1 回合 / 剩 50.8）——
            // 血量是台阶式的：玩家每回合输出 18~20，4 点血落在同一个台阶里。
            // 52 才让它多撑半回合（3.6 回合 / 剩 45.8）。
            // 要完全追平断骨者得 ~70 血（+75%），那就变成"靠血条硬撑"了 ——
            // 守夜的强度本来就该来自招式（护甲喂审判），血只是给它多一次出牌机会。
            catalog.Add(new EnemySpec(EnemyIds.Vigil, "守夜骑士", 52,
                new List<string> { "vigil_plate", "vigil_thrust", "vigil_judge", "vigil_order" }));

            // 黑曜守卫：boss。四拍循环（打 → 缩 → 蓄力 → 砸），血最厚。
            //
            // 【S71：66 → 120，四招一起提】实测（只打攻击、不防御的激进打法）
            // 初始七张牌 8/8 全胜、平均 3.3 回合、还剩 34 血 —— 它比精英还轻松。
            // 一局里"必须打"的只有它，如果它和精英同级，那整局的难度曲线就不存在。
            // 现在这条曲线的锚点是：**初始牌组打不过**，必须靠路上的战斗奖励与升级变强。
            // 140 是把三档拉开测出来的（见 HeadlessSim 的[平衡]报告）：
            //   裸牌组 0/8（第 5 回合倒下）· +3 张牌 2 遗物 险胜（剩十几血）· +6 张牌 4 遗物 剩二十多。
            catalog.Add(new EnemySpec(EnemyIds.Warden, "黑曜守卫", 140,
                new List<string>
                {
                    CardIds.WardenSlam,
                    CardIds.WardenBulwark,
                    CardIds.WardenCharge,
                    CardIds.WardenQuake,
                }));

            // 灰烬君王（S81）：第 2 层的守门人。
            //
            // 【血量 150、二阶段 50%】它比守卫多 10 血，真正的差别在二阶段：
            // 血量掉到 75 以下换成三拍表 —— 打得更急、延迟账更重。
            // 这用的是 EnemySpec 早就有的 EnragedAtHpPercent/EnragedDeck（S41 就实现了），
            // 之前一直没有任何敌人用过它；它是"加一个 boss 不用写代码"的那条路。
            catalog.Add(new EnemySpec(EnemyIds.EmberKing, "灰烬君王", 135,
                new List<string>
                {
                    CardIds.EmberKingCleave,
                    CardIds.EmberKingCarapace,
                    CardIds.EmberKingBrand,
                    CardIds.EmberKingCollapse,
                },
                50,
                new List<string>
                {
                    CardIds.EmberKingStorm,
                    CardIds.EmberKingPyre,
                    CardIds.EmberKingCollapse,
                }));

            // 灰烬侍从（S85）：第 2 层的小怪。36 血 —— 比第一层最硬的壁垒（38）还薄一点，
            // 但它每三拍里有**两拍**在给你制造麻烦：叠甲（拖时间）+ 易伤（放大下一击）。
            // 【★ 招式顺序不是随便排的：第 1 拍必须是「薪火」（叠甲）】
            // 如果第 1 拍就是「灼印」（伤害 + 易伤），而它在遭遇里排在巨口**前面**，
            // 那么同一回合里：侍从先上易伤 → 巨口那一下被 ×1.5 放大。
            // 结果是**意图预告说谎**（铭牌写 22，实际掉 29）—— 断言 AA8 就是钉这个的。
            // 改成叠甲起手后，易伤那拍永远紧跟在自己的伤害上，且当回合结束就衰减，
            // 不会跨到同伴的攻击上。
            catalog.Add(new EnemySpec(EnemyIds.EmberAcolyte, "灰烬侍从", 58,
                new List<string>
                {
                    CardIds.AcolyteKindle,
                    CardIds.AcolyteBrand,
                    CardIds.AcolyteEmber,
                }));

            // 熔渣巨口（S85）：40 血，三拍里两拍纯伤害（15 / 7×2）。
            // 和侍从放在一起时，"先打谁"才真正成立：侍从留着，巨口那下会被易伤放大。
            catalog.Add(new EnemySpec(EnemyIds.SlagMaw, "熔渣巨口", 64,
                new List<string>
                {
                    CardIds.MawSwallow,
                    CardIds.MawShell,
                    CardIds.MawFlow,
                }));

            // 熔核爬行者（S87）：28 血、两拍。血薄是它的代价，节奏快是它的威胁。
            catalog.Add(new EnemySpec(EnemyIds.MoltenCrawler, "熔核爬行者", 45,
                new List<string>
                {
                    CardIds.MoltenGnaw,
                    CardIds.MoltenHeat,
                }));

            // 灰烬司炉（S87）：44 血、三拍，第 1 拍涨力量。
            // 它逼玩家算"还要几回合"—— 拖下去每回合都在变贵。
            catalog.Add(new EnemySpec(EnemyIds.AshStoker, "灰烬司炉", 70,
                new List<string>
                {
                    CardIds.StokerBellows,
                    CardIds.StokerBlast,
                    CardIds.StokerScorch,
                }));

            // 灰烬诵者（S114）：38 血。**第 2 层唯一会削你的怪** ——
            // 另外四只都只是"它打你"，它是"让你打不疼"，于是队伍里的优先级第一次有第二种答案。
            // 和巨口同场时尤其明显：不打掉它，巨口那 15 点会变成你根本追不上的消耗战。
            catalog.Add(new EnemySpec(EnemyIds.AshChanter, "灰烬诵者", 61,
                new List<string>
                {
                    CardIds.ChanterWhisper,
                    CardIds.ChanterStrip,
                    CardIds.ChanterRobe,
                }));

            // 焦壳兽（S114）：50 血，第 2 层最厚的小怪。它不靠疼赢，靠"你打不穿"——
            // 叠甲 12 + 自挂荆棘 2，多段小攻击打上去是负收益。
            // 【为什么血比司炉（44）还多】它的伤害是全场最低的（10 点），
            // 血量就是它唯一的威胁形式 —— 拿它换时间，逼你把这回合的牌用在别处。
            catalog.Add(new EnemySpec(EnemyIds.CinderShell, "焦壳兽", 70,
                new List<string>
                {
                    CardIds.ShellCurl,
                    CardIds.ShellGrind,
                    CardIds.ShellSpray,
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

            //  孢子兽单挑（S48）：第 1 层最弱的一只（15 血）。
            //  【为什么加它】第 1 层有 4~7 个敌人槽，池里只有 3 种遭遇 —— 怎么排都会重复，
            //  玩家的重复感来自这里，不是随机坏了。多一种就把上限从 3 压到 2。
            catalog.Add(new EncounterSpec("spore_solo", PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Spore })));

            //  荆棘守卫单挑（S43）：第 2 层就能遇到。
            //  【为什么单开一场】原先它只出现在第 3 层的 thorn_pair 里 ——
            //  第 3 层只有第 7、8 两排，从 7 条遭遇里抽 1，一局常常抽不到，
            //  等于"这个敌人做了但玩不到"。单挑版放到第 2 层，既好遇到，也适合当"荆棘"的教学局。
            catalog.Add(new EncounterSpec("thorn_solo", PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Thornback })));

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
                enemies.Resolve(new[] { EnemyIds.Slime, EnemyIds.Spore }), 0.85f));

            // 同种双敌（S13）：两串**相同**的敌人 id。
            // 这一行本身就是那个修复的验收条件 —— 撞号的实现会让这两只共用 id，
            // 于是第二只死了不发事件、单体牌点到它却打第一只、AOE 少一条伤害事件。
            catalog.Add(new EncounterSpec(EncounterIds.SlimePair, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Slime, EnemyIds.Slime }), 0.85f));

            // ——— S29 ———
            catalog.Add(new EncounterSpec(EncounterIds.Crawler, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Crawler })));

            catalog.Add(new EncounterSpec(EncounterIds.CrawlerPair, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Crawler, EnemyIds.Crawler }), 0.85f));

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
                enemies.Resolve(new[] { EnemyIds.Slime, EnemyIds.Priest }), 0.85f));

            catalog.Add(new EncounterSpec(EncounterIds.BossWarden, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Warden })));

            // ——— 第 2 层的守门人（S77）———
            //
            // 【为什么是"守卫 + 一只腐蚀蛛"而不是把守卫的血改高】
            // 一个 EnemySpec 只有一份血量，想给同一只敌人做两个强度就得多开一个 id ——
            // 而新的 enemy id 意味着没有立牌预制体、没有立绘，会掉回兜底剪影。
            // 加一只小怪既把总血量顶上去（140 → 170），也换了打法：
            // 腐蚀蛛会削甲和上虚弱，玩家得决定"先清小怪还是先压 boss"。
            // 【S81：不再是"守卫 + 一只小怪"】那套是上一版为了"不新增 enemy id"凑出来的，
            // 结果玩家看到 boss 关旁边站着一只小怪，第一反应是 bug。
            // 现在有了一只真正的第二层 boss：单目标，靠二阶段换表制造第二段压力。
            catalog.Add(new EncounterSpec(EncounterIds.BossWardenAct2, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.EmberKing })));

            // ——— S85：第 2 层专属小怪遭遇 ———
            //
            // 【为什么是这三场】它们各自回答一个问题：
            //   单只侍从 → 这只新怪怎么打（叠甲 + 易伤，别拖）
            //   侍从+巨口 → 先杀谁（留着侍从，巨口那下被放大）
            //   双巨口   → 护甲够不够（每回合 30 点纯伤害，没有 debuff 可以周旋）
            catalog.Add(new EncounterSpec(EncounterIds.AcolyteSolo, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.EmberAcolyte })));

            catalog.Add(new EncounterSpec(EncounterIds.AcolytePair, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.EmberAcolyte, EnemyIds.SlagMaw }), 0.55f));

            catalog.Add(new EncounterSpec(EncounterIds.MawPair, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.SlagMaw, EnemyIds.SlagMaw }), 0.55f));

            catalog.Add(new EncounterSpec(EncounterIds.CrawlerPack, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.MoltenCrawler, EnemyIds.MoltenCrawler }), 0.55f));

            catalog.Add(new EncounterSpec(EncounterIds.Stoker, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.AshStoker })));

            catalog.Add(new EncounterSpec(EncounterIds.StokerPack, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.AshStoker, EnemyIds.MoltenCrawler }), 0.55f));

            // ——— S114：诵者与焦壳兽的四场 ———
            //
            // 顺序 = 出手顺序。诵者排在前面，它的第一拍是"低语"（虚弱）、不打人，
            // 所以即使它先动，也不会改掉后面那只这一拍的伤害预告。
            catalog.Add(new EncounterSpec(EncounterIds.ChanterSolo, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.AshChanter })));

            catalog.Add(new EncounterSpec(EncounterIds.ChanterMaw, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.AshChanter, EnemyIds.SlagMaw }), 0.55f));

            catalog.Add(new EncounterSpec(EncounterIds.ShellSolo, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.CinderShell })));

            // 一面墙 + 一个削弱者。诵者在前：它首拍是「低语」（只给虚弱、不打人），
            // 不会改掉焦壳兽这一拍的伤害预告。
            catalog.Add(new EncounterSpec(EncounterIds.ShellChanter, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.AshChanter, EnemyIds.CinderShell }), 0.55f));

            // 第二层的精英：三敌同场，唯一一场"要看三块血条"的战斗。
            // 顺序（侍从 → 巨口 → 爬行者）也是它们的出手顺序：侍从先上易伤，
            // 所以第 1 拍必须先叠甲（见 EmberAcolyte 的注释），否则巨口那下会被放大。
            catalog.Add(new EncounterSpec(EncounterIds.EliteAshTrio, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.EmberAcolyte, EnemyIds.SlagMaw, EnemyIds.MoltenCrawler }), 0.35f));

            // ——— S61：精英遭遇 ———
            //
            // 【为什么是单挑】精英是"一个你必须认真读的对手"。塞两只进来会立刻变成
            // "先杀谁"的老题（第 2/3 层已经在考了），反而削弱它自己的节奏。
            catalog.Add(new EncounterSpec(EncounterIds.EliteBonebreaker, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Bonebreaker })));

            catalog.Add(new EncounterSpec(EncounterIds.EliteVigil, PlayerMaxHp, HandSize, BuildPlayerDeck(),
                enemies.Resolve(new[] { EnemyIds.Vigil })));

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

            // 【S72】第三项「离开」不是装饰：两个选项现在都要付东西（钱 / 血），
            // 玩家完全可能两样都不想给 —— 那时他需要一个出口，
            // 否则这一格就变成了"必须交出点什么才能走"。
            //
            // 【S92】火堆的两个选项都不收钱了，但「离开」仍然留着：
            // 血是满的、牌也都升级过了的时候，这一格对玩家就是空的；
            // 一个不能"什么都不做"的节点会把人逼进一次无意义的操作。
            catalog.Add(new EventNodeSpec(
                EventNodeIds.RestSite,
                "废弃的营地",
                "余烬还没凉透。你可以就着这点火光喘口气，或者把家伙磨快一点——两样都做，火就灭了。",
                new[] { CardIds.Rest, CardIds.Upgrade, CardIds.LeaveChest }));

            catalog.Add(new EventNodeSpec(
                EventNodeIds.Chest,
                "锈蚀的补给箱",
                // 【S71】描述必须把代价说出来。宝箱现在是"遗物换 8 点血"，
                // 而玩家只看到"里面裹着一件旧东西"就伸手 —— 那是文案在骗人。
                "箱扣一碰就碎了。里面用油布裹着一件旧东西，比这地方本身还旧。箱底立着几根锈钉。",
                new[] { CardIds.OpenChest, CardIds.BuyChest, CardIds.LeaveChest }));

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

            // ——— 尸堆（S72）———
            //
            // 【为什么加这一格】原来金币只有"打赢战斗"一个来源，而没有任何事件消耗它 ——
            // 钱在局内是单向堆积的废纸。尸堆把两头接上：**拿血换钱**。
            // 它也是"绕路"这条路线里唯一需要付出血量的现金来源。
            catalog.Add(new EventNodeSpec(
                EventNodeIds.CorpsePile,
                "血锈的尸堆",
                "几个人叠在一起，甲片还扣着。他们的钱袋大概率还在——只要你不介意把手伸进去。",
                new[] { CardIds.Scavenge, CardIds.LeaveChest }));

            // ——— 三件诅咒遗物各自的遭遇（S93）———
            //
            // 【为什么拆成三个事件】见 EventNodeIds 的注释：摆在同一个货架上只会变成比价。
            // 每个事件只卖一件，取舍因此变成"这个处境我要不要接"——
            // 而不是"这三件里哪件最划算"。这也是尖塔里强事件的做法：
            // 处境先说话，代价后说话，最后才是那个按钮。
            //
            // 【文案的铁律】描述里必须能让玩家读出"要付账"，但**不要**把数字写进去 ——
            // 数字归卡面（CardSpec.Note），叙事归这里。两处都写数字，改一次数值就漏一处。
            catalog.Add(new EventNodeSpec(
                EventNodeIds.BloodPact,
                "血写的字据",
                "石壁上钉着一张还没干的皮纸，上面是你的名字，笔画很稳，不像刚写的。"
                + "纸角压着一枚护符，摸上去是温的。",
                new[] { CardIds.PactBloodrage, CardIds.LeaveChest }));

            catalog.Add(new EventNodeSpec(
                EventNodeIds.EmberHeart,
                "还在跳的东西",
                "炉膛的灰里埋着一颗拳头大的余烬，隔着一层灰还在轻轻鼓动。"
                + "它没打算熄，只是需要一个能装下它的地方。",
                new[] { CardIds.PactEmberHeart, CardIds.LeaveChest }));

            catalog.Add(new EventNodeSpec(
                EventNodeIds.BoneBelt,
                "缠着布条的腰带",
                "一条旧腰带挂在钉子上，内侧钉着一排碎骨，每一节都刻着一个名字。"
                + "最末一节是空的，刀口还很新。",
                new[] { CardIds.PactBoneBelt, CardIds.LeaveChest }));

            // ——— S114：第 2 层专属事件 ———
            //
            // 【为什么这两个不放在第一层】它们的代价都是"当场掉一大截血"，
            // 而第一层的玩家还没攒出成型牌组 —— 拿血换升级/金币，换来的东西撑不到层底。
            // 第 2 层才有"我知道我要什么"的前提。
            catalog.Add(new EventNodeSpec(
                EventNodeIds.ForgeMouth,
                "熔炉的嘴",
                "炉膛还张着。里面的火不是红的，是烧了太久之后发白的那种颜色。"
                + "你的牌一靠近就开始发烫，边缘卷起来了一点点。",
                new[] { CardIds.ForgeTemper, CardIds.ForgeWarm, CardIds.LeaveChest }));

            catalog.Add(new EventNodeSpec(
                EventNodeIds.SlagScale,
                "熔渣的秤",
                "一杆秤吊在半空，秤盘里凝着一层黑亮的壳。你把手指放上去，"
                + "它自己往下沉了一格，像早知道你会来。",
                new[] { CardIds.ScaleWeigh, CardIds.LeaveChest }));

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

        // ——— 层（S77）———
        //
        // 原来打赢守门排的 boss 就直接通关，`RunContext.Act` 一直是 1 ——
        // `GoldPerAct` 那条注释里写着"等第二层做出来它才有意义"，说的就是这里。
        // 现在两层：第 1 层打完进第 2 层，第 2 层打完才通关。
        public const int TotalActs = 2;

        /// <summary>
        /// 每层之间地图种子的偏移。第 n 层的种子 = 本局种子 + (n−1) × 这个数。
        ///
        /// 【为什么必须有偏移】不加偏移，两层会用同一个种子生成**一模一样的地图** ——
        /// 连哪个槽是敌人、哪个是事件都完全相同。取质数是为了让相邻层的布局差异够大
        /// （连续整数喂给 Rng 时，前几个随机数有时会很像）。
        /// </summary>
        public const int ActSeedStride = 1013;

        // ——— 第 2 层的排数（S79）———
        //
        // 第 1 层 9 排（8 普通 + 守门）= 21.6 m，只有主走廊放得下。
        // 第 2 层要放进交叉口后面那条直道，那条只有十几米 —— 所以 6 排（5 普通 + 守门）。
        //
        // 可绕配额设为 2：6 排里 3 排必须打，加 boss 一局 4 场（和第一层一个节奏）。
        // 只留 2 个事件出口，商店（跳过休息处之后）实际只能抢到 1 个 ——
        // 于是第 2 层只有「休息处 + 1 个商店」，补给比第一层紧，这是有意的。
        public const int Act2Rows = 6;

        /// <summary>
        /// 通过一层（打赢守门人）后回复的最大生命百分比（S84）。
        ///
        /// 【为什么要有它】一局 5 场战斗 + 事件扣血，而总血量只有 60、中间只有 1~2 个休息处
        /// （每个 +9 血；S92 起不再收钱）。实测第二层 boss 前基本只剩十几血 —— 那不是难度，是算术。
        /// 30% = 18 点，够再挨一场硬仗，但不足以抹掉前面的失误。
        /// </summary>
        public const int ActClearHealPercent = 30;
        public const int Act2SkippableRows = 2;

        /// <summary>这一层的排数 / 可绕配额（S79）。</summary>
        public static int RowsForAct(int act) { return act <= 1 ? NodeMapGenerator.Rows : Act2Rows; }

        public static int SkippableRowsForAct(int act)
        {
            return act <= 1 ? NodeMapGenerator.SkippableRows : Act2SkippableRows;
        }

        // ——— 事件的价签（S72 → S92）———
        //
        // 【S72 的原意】给每个事件挂一个代价，掐掉"把事件当资源刷"的路子：
        //   火堆  回血 ← 20 金　｜　升级 ← 6 血
        //   宝箱  遗物 ← 8 血   或 ← 30 金
        //   尸堆  40 金 ← 6 血
        //
        // 【S92 只取消火堆那一档】火堆的稀有度本身就够当代价了 —— 一个玩家一条路
        // 平均只撞见 0.76 个火堆（40% 的局一个都没有，这是实测值，不是估计）。
        // 收钱只会让"整局唯一的回血点"变成"偶尔买得起的回血点"。
        // 宝箱和尸堆保持收费：它们换的是**东西**（遗物 / 金币），白拿才真的会破坏取舍。
        public const int ChestHurt = 8;          // 开箱的代价：箱底有锈钉/碎瓷
        public const int RestHeal = 9;           // 休息回血：60 血的 15%，只能"续一点"
        public const int ChestBuyCost = 30;
        public const int ScavengeGold = 40;
        public const int ScavengeHurt = 6;

        // ——— S114：第 2 层两个专属事件的数值 ———
        //
        // 【为什么"血换升级"定 8 点】第一层宝箱开箱是 8 点血换一件遗物（随机）。
        // 升级比"随机一件遗物"更确定、但收益更小，所以同价 —— 玩家的比较对象是
        // "这 8 点血留着能不能多扛一回合"，而不是"这个事件划不划算"。
        //
        // 【为什么"血换钱"是 15 血 / 55 金】尸堆是 6 血 / 40 金（每点血 6.7 金）。
        // 这一档更贵（每点血 3.7 金）—— 它是"缺钱买到那件东西"的应急口子，
        // 不该比小额兑换更划算，否则尸堆就没人碰了。
        public const int ForgeHurt = 8;
        public const int ForgeHeal = 10;
        public const int ScaleHurt = 15;
        public const int ScaleGold = 55;

        // ——— 每场战斗的金币（S31 按用户给的规格）———
        //   普通 15 / 精英 30 / boss 60，并且**随层级递增**（见 GoldPerAct）。
        // 【为什么按档位取而不是数第几场】档位是这一场的性质，数第几场会因为你绕路、
        // 撤退、重打而失真。而"层级"来自 RunContext.Act —— 它是局面事实。
        public const int GoldNormal = 15;
        public const int GoldElite = 30;
        public const int GoldBoss = 60;

        // ——— 第 2 层的入口坐标（S82 → S83）———
        //
        // 【★ 这里曾经写过 (−6, 35)，是错的】
        // 那次判断只用了"脚下有地板 + 1 米无遮挡"，而这块场景的地板**一直铺到建筑外**，
        // 于是室外空地也被判成"可站"，我把 23×12 的空地当成了第二个房间。
        // 实际铺出来的结果是：节点和玩家都站在灰色虚空里（用户截图）。
        //
        // 换成"头顶 6 米内有天花板"重新扫（结果见下），场景里根本没有第二段够长的走廊：
        //   主走廊   x ±1.5, z −5..25        ← 唯一能放 6 排的地方
        //   交叉口   z 27..28, x −16.5..−3   ← 13.5 m 横道，最多 4 排（且就在守门排旁边）
        //   左侧房间 x −28.5..−15, z 36..40  ← 13.5 × 4.5，同样只够 4 排
        //
        // 所以第 2 层暂时**和第一层共用同一条走廊、同一个起点**：位置一定正确，
        // 靠黑场 + 换种子 + 换守门人来区分。以后场景加长了，把下面 return true 的分支补回来即可。
        public static bool TryActEntry(int act, out float x, out float z, out float yawDegrees)
        {
            x = 0f;
            z = 0f;
            yawDegrees = 0f;
            return false;
        }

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
                if (nodes[i] == null || nodes[i].Kind != MapNodeKind.Event) continue;

                // 【★ S76：不许把休息处改成商店】商店是"借事件节点的位"实现的，
                // 而休息处是**全图唯一的回血点**（EnsureRestSite 保证至少一个）。
                // 借位时不区分事件类型的话，那个唯一的休息处会被静默吃掉 ——
                // 表现是"这局一个能回血的地方都没有"，而日志里一切都正常。
                if (nodes[i].EventDefId == EventNodeIds.RestSite) continue;

                eventIdx.Add(i);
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

            // ① 战利品：**每个角色一份**（S102）。
            //
            // 【为什么从"一份大池"改成"每个角色一份"】之前 34 张全在一个池里，
            // 于是两个角色拿到的是同一批牌 —— 卡池就白分了。
            // 现在清单直接来自 CharacterSpec.CardPool，**这里不再抄第二遍**：
            // 想改某个角色能拿到什么，只改角色定义那一处（断言 CL5 校验两边一致）。
            //
            // 【池里仍然只有基础卡、没有升级版】升级是休息处的产物 ——
            // 两边都发升级版，休息处就没有存在的理由了（两处奖励互相贬值）。
            List<CharacterSpec> lootHeroes = BuildCharacters();
            for (int i = 0; i < lootHeroes.Count; i++)
            {
                CharacterSpec hero = lootHeroes[i];
                if (hero.CardPool.Count == 0) continue;   // 空清单 = 这个池不成立

                catalog.Add(new CardPool(
                    hero.RewardPoolId,
                    "战利品",
                    "黏液还挂在甲片上。你可以挑一件带走，也可以空手走开。",
                    3,
                    CardIds.SkipReward,
                    new List<string>(hero.CardPool),
                    CardOptionDestination.AddToDeck));
            }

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
            // 【S102：翻检的池跟着**拥有它的角色**走】
            // 翻检（Discover）是守誓者的起手牌，拾荒者拿不到它 —— 所以这个池就该是
            // 守誓者的卡池，而不是"全部 34 张"。否则守誓者蹲下去一翻，能翻出拾荒者的牌，
            // 而那张牌他永远在奖励里见不到，读起来像 bug。
            //
            // 如果以后给拾荒者也做一张"发现"牌，做法是：角色定义里给它一个自己的池 id，
            // 卡上写那个 id（CardSpec.DiscoverPoolId）。**不要**在这里按角色写分支。
            CharacterSpec discoverOwner = DefaultCharacter();

            catalog.Add(new CardPool(
                CardPoolIds.CombatDiscover,
                "翻检",
                "你蹲下来，在黏液和碎石之间翻找还能用的东西。",
                3,
                CardIds.SkipReward,
                new List<string>(discoverOwner.CardPool),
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
                // S61：种类从 Enemy 改成 Boss —— 它要有自己的立牌与体型（见 NodeArtLibrary.KeyFor）。
                MapNodeSpec.Boss(NodeIds.Boss, C, 22.2f, EncounterIds.BossWarden, 1),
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
        /// <summary>
        /// 这一层的守门人用哪场遭遇（S77）。
        /// 【为什么不让生成器直接写】生成器不认"层"，它只按种子摆节点；
        /// 而"第几层"是这一局的进度，属于 RunContext。两者的汇合点就在装配节点表这一步。
        /// </summary>
        public static string BossEncounterForAct(int act)
        {
            return act >= TotalActs ? EncounterIds.BossWardenAct2 : EncounterIds.BossWarden;
        }

        /// <param name="act">
        /// 当前层。**必须传** —— 场地表里的排面是"出生点 + 偏移"，
        /// 而第 2 层的出生点换到了右侧大房间，同一个偏移会指回第一层的交叉口。
        /// 于是第 2 层的守门战会莫名其妙跑回第一层那条走廊里打（实测就是这个症状）。
        /// </param>
        public static CombatArena ArenaForNode(string nodeId, int act)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;

            // 交叉口那场是**第一层专属**的：它是主走廊尽头的宽地，和层起点绑在一起。
            if (act >= 2) return null;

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
            list.Add(BossRelic(RelicIds.BrassLantern, "铜灯笼", "每回合能量 +1",
                Stat(StatKind.EnergyPerTurn, 1)));

            // ③ 开局型 · 手牌上限（S24 前这做不到：Run.HandSize 是个没人读的死字段）
            list.Add(Relic(RelicIds.WidePouch, "宽口牌袋", "手牌上限 +1（每回合多抽一张）",
                Stat(StatKind.HandSize, 1)));

            // ④ 战斗型 · 只在每场第一回合跑一次
            list.Add(Relic(RelicIds.IronRing, "铁环", "战斗开始时获得 6 点护甲",
                Hook(RelicHookKind.CombatStartBlock, 6)));

            // ⑤ 战斗型 · 开场把 3 层荆棘放进状态（和敌人身上的荆棘同一套规则）
            list.Add(Relic(RelicIds.ThornCharm, "荆棘护符", "战斗开始时获得 3 层荆棘：受到攻击时反击 3 点",
                Hook(RelicHookKind.CombatStartThorns, 3)));

            // ⑥ 伤害型 · PreBlock 150（力量之后、易伤之前）—— Order 的示范件
            list.Add(BossRelic(RelicIds.HuntersMark, "猎人之印", "你造成的伤害 +25%",
                Hook(RelicHookKind.PlayerDamageBonus, 25)));

            // ⑦ 战斗型 · 开场手牌优势（S49）
            // 【为什么需要它】现在 6 件里没有一件改善"第一回合能做什么"，
            // 而战斗的前两拍恰恰是决定成败的地方。
            list.Add(Relic(RelicIds.TacticalNotes, "战术笔记", "战斗开始时抽 2 张牌",
                Hook(RelicHookKind.CombatStartDraw, 2)));

            // ⑧ 双属性 · 血量 + 开甲（S49）
            // 【为什么组合两件已有机制】"加血"和"开场护甲"都已有实现，
            // 组合起来是一类新的东西：更耐打，且第一回合不用先花一张牌防守。
            list.Add(Relic(RelicIds.ThickHide, "厚重皮甲", "最大生命 +8；战斗开始时获得 4 点护甲",
                Stat(StatKind.MaxHp, 8), Hook(RelicHookKind.CombatStartBlock, 4)));

            // ——— S62：从 8 件补到 14 件 ———
            //
            // 【为什么要挑"轴"而不是"数值"】现有 8 件可以归成三条轴：
            //   加区（生命 / 能量 / 手牌）、开场防御（护甲 / 荆棘 / 抽牌）、伤害乘区。
            // 只在这三条轴上加数字，玩家体感是"抽到的遗物越来越像"。
            // 所以下面 6 件里有 3 件是**新轴**：
            //   ⑨ 让对手变弱（虚弱）  ⑩ 成长（开场力量）  ⑬ 乘区生命（×110%）
            // 剩下的 3 件是"两条已有轴的组合"，用来把 14 件的池子铺开 ——
            // 池子太小的话，开局两件 + 精英/宝箱各一件，三局就能全见完。

            // ⑨ 新轴：削弱。虚弱是乘区（×0.75），对"每回合打两下"的敌人格外值钱 ——
            //    它的强弱取决于这一层遇到谁，而不是一个写死的数字。
            list.Add(Relic(RelicIds.CleftMask, "裂口面具", "战斗开始时，所有敌人获得 2 层虚弱",
                Hook(RelicHookKind.CombatStartWeakAll, 2)));

            // ⑩ 新轴：成长。免费的开场力量，但**每场从零开始** ——
            //    它奖励"打得久"的战斗，对速攻牌组几乎没用。遗物该改变取舍，而不是单纯变强。
            list.Add(Relic(RelicIds.WarDrum, "战鼓", "战斗开始时获得 2 层力量",
                Hook(RelicHookKind.CombatStartStrength, 2)));

            // ⑪ 纯加区：把"要不要吃这一件"变成一道血线上限的题（+18 是目前最高）。
            list.Add(Relic(RelicIds.PatchCloak, "补丁斗篷", "最大生命 +18",
                Stat(StatKind.MaxHp, 18)));

            // ⑫ 新轴：乘区。血量的百分比修正**第一次有用户** ——
            //    它的价值取决于你先拿了多少加区：+18 之后 ×110% ⇒ 85，没加区 ⇒ 66。
            //    这正是"拾取顺序改变数值关系"的一类设计（乘区排在加区之后，见 RunStats.Order）。
            list.Add(Relic(RelicIds.LinenWrap, "粗布护腕", "最大生命 ×110%",
                new RelicStatDef { Kind = StatKind.MaxHp, Mode = RelicStatMode.Percent, Value = 110 }));

            // ⑬ 组合：伤害乘区 + 开场手牌。前者管"打得疼不疼"，后者管"第一回合有没有事做"。
            list.Add(BossRelic(RelicIds.GravelPouch, "碎石袋", "你造成的伤害 +15%；战斗开始时抽 1 张牌",
                Hook(RelicHookKind.PlayerDamageBonus, 15), Hook(RelicHookKind.CombatStartDraw, 1)));

            // ⑭ 组合：开场护甲 + 开场手牌 —— "第一回合不用先防守"的那一类开局。
            list.Add(Relic(RelicIds.WatchBell, "守夜铃", "战斗开始时获得 5 点护甲、抽 1 张牌",
                Hook(RelicHookKind.CombatStartBlock, 5), Hook(RelicHookKind.CombatStartDraw, 1)));

            // ——— S92：三件"要付账"的遗物 ———
            //
            // 【和上面 14 件的真正差别不是强度，是获取方式】Droppable = false：
            // 它们不进随机池，只在血锈的祭坛上明码标价。
            // 之所以要这样，是因为"随机白捡一件诅咒"只有惊吓没有决定 ——
            // 玩家没有机会说"这笔账我认"。摆在货架上，代价才成为选择的一部分。
            list.Add(CursedRelic(RelicIds.Bloodrage, "血怒护符",
                "每回合结束失去 1 点生命，获得 1 层力量。力量不衰减，会一直叠到这场结束",
                Hook(RelicHookKind.TurnEndLoseHp, 1), Hook(RelicHookKind.TurnEndGainStrength, 1)));

            list.Add(CursedRelic(RelicIds.EmberHeart, "余烬之心",
                "每场战斗开始时回复 3 点生命；每场战斗结束，生命上限永久 −1",
                Hook(RelicHookKind.CombatStartHeal, 3), Hook(RelicHookKind.CombatEndLoseMaxHp, 1)));

            list.Add(CursedRelic(RelicIds.BoneBelt, "碎骨腰带",
                "最大生命 −5；战斗开始时获得 6 层荆棘",
                Stat(StatKind.MaxHp, -5), Hook(RelicHookKind.CombatStartThorns, 6)));

            // ——— S113：黑夜的身份标识 ———
            //
            // 【为什么是遗物】遗物栏已经有了图标 + 悬停说明，玩家扫一眼就知道
            // "我这局带着一份契约"。换成角落里一行字，等于把一条会影响每次决策的规则
            // 藏进日志里。
            //
            // 【为什么它没有触发部件（Hooks 全空）】遗物的时机槽只有
            // 开局 / 每场战斗 / 每次伤害 / 每回合结束 / 战斗结束 —— **没有"踏进一个地图节点"**。
            // 硬塞进 CombatStart 会在每场战斗开头扣血，连火堆都会扣（火堆不是战斗）。
            // 所以规则本体在 GameFlowHost.OnNodeEntered 里按节点种类结算，
            // 这件遗物只承担"我是谁、我值多少"的显示。
            //
            // 【数值在这里写死】描述是给玩家看的，真正的 −3 / +6 在 MarkerStyle 里调。
            // 改动那张调参表时，**这句描述要跟着改** —— 否则玩家看到的和实际发生的会不一样。
            RelicDefinition nightPact = Relic(RelicIds.NightPact, "夜行契约",
                "黑夜专属：每踏进一个节点失去 3 点生命；走进篝火时回复 6 点生命。走廊里不会因它而死");
            nightPact.IsIntrinsic = true;    // 角色特性一类：不可移除
            nightPact.Droppable = false;     // 不进随机池 —— 它不是奖励，是规则
            nightPact.HostDriven = true;     // 效果在 GameFlowHost.OnNodeEntered，见 RelicDefinition 里的说明
            list.Add(nightPact);

            return list;
        }

        /// <summary>
        /// 一件**只能从事件买到**的遗物（S92）：和 Relic() 同形，只是不进随机掉落池。
        ///
        /// 【为什么单独一个辅助方法，而不是给 Relic() 加参数】
        /// Relic() 的签名是 (id, 名字, 描述, params 部件) —— 在 params 前面插一个可选 bool
        /// 会让现有 14 处调用全部读起来像"第四个参数是个部件"。一个专用入口更清楚，
        /// 而且它把"Droppable = false"这句话只写一遍。
        /// </summary>
        /// <summary>
        /// 一件 **Boss 专属**遗物（S134）：普通随机掉落不给，只有打完 Boss 才会从 Boss 池里抽。
        ///
        /// 【标准是什么】"整局的乘法级放大器" —— 越早拿越强，而且没有对应代价。
        /// 现在三件：铜灯笼（每回合能量 +1）、猎人之印（伤害 +25%）、碎石袋（伤害 +15% + 抽 1）。
        /// 第 1 层的宝箱就能开出这些的话，后面所有难度设计都不作数了。
        /// </summary>
        private static RelicDefinition BossRelic(string id, string displayName, string description,
                                                 params IRelicPart[] parts)
        {
            RelicDefinition def = Relic(id, displayName, description, parts);
            def.BossOnly = true;
            return def;
        }

        private static RelicDefinition CursedRelic(string id, string displayName, string description,
                                                   params IRelicPart[] parts)
        {
            RelicDefinition def = Relic(id, displayName, description, parts);
            def.Droppable = false;
            return def;
        }

        /// <summary>
        /// 血锈的祭坛上的一张"货架卡"：名字 = 遗物名，效果 = 把那一件放进去，代价写在 Note。
        /// </summary>
        private static CardSpec PactCard(string cardId, string relicName, string relicId, string note)
        {
            CardSpec card = new CardSpec(cardId, relicName, 0, CardCategory.Event, CardType.Event,
                TargetKind.None, new[] { new EffectSpec(EffectKind.GainRelicById, relicId) });
            card.Note = note;
            return card;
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
