// 无头验证用卡表（只在 dotnet 侧编译，不属于 Unity 工程）
//
// 这里手写 CardSpec，等价于将来 Unity 侧由 CardDef(SO).ToSpec() 烘出来的结果。
// 两边都产出同一个纯 C# DTO，正是 L0/L1 边界的验证点。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Headless
{
    public static class FixtureCards
    {
        // ——— 卡牌 id 常量：字符串拼错在编译期发现不了，所以集中定义 ———
        public const string Strike = "strike";
        public const string Bash = "bash";
        public const string Defend = "defend";
        public const string SlimeAttack = "slime_attack";
        public const string SlimeHeavy = "slime_heavy";

        public const string Rest = "rest";
        public const string Upgrade = "upgrade";
        public const string OpenChest = "open_chest";
        public const string LeaveChest = "leave_chest";

        public static InMemoryCardLibrary BuildLibrary()
        {
            List<CardSpec> cards = new List<CardSpec>();

            // ——— 战斗卡 ———
            cards.Add(new CardSpec(Strike, "打击", 1, CardCategory.Combat, CardType.Attack, TargetKind.EnemySingle,
                new[]
                {
                    new EffectSpec(EffectKind.Damage, 6),
                }));

            cards.Add(new CardSpec(Bash, "重击", 2, CardCategory.Combat, CardType.Attack, TargetKind.EnemySingle,
                new[]
                {
                    new EffectSpec(EffectKind.Damage, 8),
                    new EffectSpec(EffectKind.ApplyStatus, StatusKind.Vulnerable, 2),
                }));

            cards.Add(new CardSpec(Defend, "防御", 1, CardCategory.Combat, CardType.Skill, TargetKind.Self,
                new[]
                {
                    new EffectSpec(EffectKind.Block, 5),
                }));

            // ——— 敌人行动卡 ———
            cards.Add(new CardSpec(SlimeAttack, "黏液撞击", 0, CardCategory.Combat, CardType.Attack, TargetKind.EnemySingle,
                new[]
                {
                    new EffectSpec(EffectKind.Damage, 7),
                }));

            cards.Add(new CardSpec(SlimeHeavy, "黏液重压", 0, CardCategory.Combat, CardType.Attack, TargetKind.EnemySingle,
                new[]
                {
                    new EffectSpec(EffectKind.Damage, 11),
                }));

            // ——— 事件类卡牌（休息处 / 宝箱）———
            // 注意：它们的效果 Cannot(禁止) 在战斗内执行 —— 由 CombatForbiddenExecutor 显式拒绝。
            cards.Add(new CardSpec(Rest, "休息", 0, CardCategory.Event, CardType.Event, TargetKind.None,
                new[]
                {
                    new EffectSpec(EffectKind.Rest, 12),
                }));

            cards.Add(new CardSpec(Upgrade, "升级", 0, CardCategory.Event, CardType.Event, TargetKind.None,
                new[]
                {
                    new EffectSpec(EffectKind.Upgrade, 1),
                }));

            // 开启 = 获得遗物（S25）。这份 fixture 只给"卡牌化选择"那几条老场景用，
            // 它们不结算这张牌的效果，所以这里换成 GainRelic 只是跟着枚举一起改名。
            cards.Add(new CardSpec(OpenChest, "开启", 0, CardCategory.Event, CardType.Event, TargetKind.None,
                new[]
                {
                    new EffectSpec(EffectKind.GainRelic, 1),
                }));

            cards.Add(new CardSpec(LeaveChest, "离开", 0, CardCategory.Event, CardType.Event, TargetKind.None,
                new EffectSpec[0]));

            return new InMemoryCardLibrary(cards);
        }

        /// <summary>最小遭遇：一个 24 血黏液怪，玩家 60 血、牌组 4 打击 + 1 重击 + 2 防御。</summary>
        public static EncounterSpec BuildSlimeEncounter()
        {
            List<string> deck = new List<string>();
            deck.Add(Strike);
            deck.Add(Strike);
            deck.Add(Strike);
            deck.Add(Strike);
            deck.Add(Bash);
            deck.Add(Defend);
            deck.Add(Defend);

            List<EnemySpec> enemies = new List<EnemySpec>();
            enemies.Add(new EnemySpec("slime", "黏液怪", 24,
                new List<string> { SlimeAttack, SlimeHeavy }));

            return new EncounterSpec("slime_encounter", 60, 5, deck, enemies);
        }
    }
}
