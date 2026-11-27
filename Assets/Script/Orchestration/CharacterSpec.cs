// L3 编排层 · 角色（纯 C#）
//
// 【一个角色到底是什么】不是"一张立绘 + 一串数值"，而是**四件互相咬合的东西**：
//   ① 起手牌组（第一场战斗你能打出什么）
//   ② 战利品卡池（之后每场三选一里会出现什么）
//   ③ 初始遗物（第一分钟就生效的那条规则）
//   ④ 血/能量/手牌/金币（容错空间与节奏）
//
// 【为什么"卡池"是本类的字段，而不是给每张卡打 owner 标记】
// 给卡打标记的代价：同一张卡出现在两个角色里要写两个 id（或一条多 owner 的列表），
// 而"这张卡属于谁"会散落在卡表各处 —— 想回答"拾荒者能拿到哪些牌"必须遍历全表过滤。
// 反过来，把清单写在角色上：加角色 = 写一个清单；想知道谁拿得到 = 读一个字段。
// **唯一的事实来源只有一处**，而且它天然可以断言（两套清单不许相交）。
//
// 代价：同一张卡想给两个角色，就写两遍。但"两遍"这件事在玩法上本来就该被质疑 ——
// 一张卡如果两个角色都该有，说明它是**中立牌**，那就不该出现在"角色卡池"里。

using System.Collections.Generic;

namespace Yx3d.Orchestration
{
    /// <summary>
    /// 一个可玩角色（S102）。纯数据，不含规则。
    ///
    /// 【为什么所有字段都是 readonly】角色表是**开局时读一次、整局不再变**的东西。
    /// 让它可变只会制造"某一局偷偷改了角色的血量"这类 bug，而那种 bug 表现为
    /// "这一局怎么特别难"，事后极难复现。要变的是**局**，不是角色设计值。
    /// </summary>
    public sealed class CharacterSpec
    {
        public readonly string Id;

        /// <summary>界面上的名字（两个字/三个字最好读，别写成称号）。</summary>
        public readonly string DisplayName;

        /// <summary>一句话人设。选择界面的副标题，也进日志。</summary>
        public readonly string Tagline;

        /// <summary>选择界面上的玩法说明：这个角色靠什么赢、难点在哪。</summary>
        public readonly string Blurb;

        public readonly int MaxHp;
        public readonly int EnergyPerTurn;
        public readonly int HandSize;
        public readonly int StartingGold;

        /// <summary>起手牌组（CardSpec.Id，含重复项 —— 3 张打击就是写 3 次）。</summary>
        public readonly List<string> StartingDeck;

        /// <summary>
        /// 开局固定携带的遗物（不是随机抽）。
        ///
        /// 【为什么从"随机一件"改成"固定"】随机的开局遗物让两个角色的差异被噪声盖住：
        /// 想验证"守誓者更稳"时，你得先排除"这局它运气好抽到厚皮甲"。
        /// 固定之后，角色 = 一个可复现的起点，随机性留给地图与掉落。
        /// </summary>
        public readonly List<string> StartingRelics;

        /// <summary>
        /// 这个角色的战利品池 id（CardChoiceModal 三选一从它抽）。
        ///
        /// 【为什么是角色给 id，而不是运行时按角色过滤一张大池】
        /// 池是**内容**，它该在内容层被写死、被断言、被直视；运行期过滤则要求
        /// "池 + 角色表"两份东西同时在手，还要保证过滤规则不漏（漏了就是把别的角色的牌发出去，
        /// 而且不报错）。给 id = 一行字符串，错在编写期就能看见。
        /// </summary>
        public readonly string RewardPoolId;

        /// <summary>
        /// 这个角色**能拿到**的战斗牌（CardSpec.Id，不含升级版、不含基础牌）。
        ///
        /// 【它和 RewardPoolId 的关系】两份必须一致 —— 后者是"从这份清单生成出来的池"。
        /// 断言（CL5）盯着这一条：清单被人手工改过、池没跟着改，会立刻红。
        /// </summary>
        public readonly List<string> CardPool;

        /// <summary>选择界面上的主色（#RRGGBB）。两个角色必须不同 —— 颜色是"这个和那个不一样"的第一眼信息。</summary>
        public readonly string AccentHex;

        public CharacterSpec(string id, string displayName, string tagline, string blurb,
                             int maxHp, int energyPerTurn, int handSize, int startingGold,
                             List<string> startingDeck, List<string> startingRelics,
                             string rewardPoolId, List<string> cardPool, string accentHex)
        {
            Id = id;
            DisplayName = displayName;
            Tagline = tagline;
            Blurb = blurb;
            MaxHp = maxHp;
            EnergyPerTurn = energyPerTurn;
            HandSize = handSize;
            StartingGold = startingGold;
            StartingDeck = startingDeck ?? new List<string>();
            StartingRelics = startingRelics ?? new List<string>();
            RewardPoolId = rewardPoolId;
            CardPool = cardPool ?? new List<string>();
            AccentHex = accentHex;
        }
    }

    /// <summary>角色表。版式与 ICardLibrary / ICardPoolCatalog 一致：按 id 查 + 全部枚举。</summary>
    public interface ICharacterCatalog
    {
        bool TryGet(string id, out CharacterSpec spec);

        IEnumerable<CharacterSpec> All { get; }

        int Count { get; }
    }

    public sealed class DictionaryCharacterCatalog : ICharacterCatalog
    {
        private readonly Dictionary<string, CharacterSpec> _map =
            new Dictionary<string, CharacterSpec>();

        /// <summary>插入顺序。**不要用 Dictionary 的枚举顺序** —— 它不保证稳定，
        /// 而"角色列表的顺序"会决定选择界面上谁在左边，顺序漂了会让截图对不上。</summary>
        private readonly List<CharacterSpec> _order = new List<CharacterSpec>();

        public void Add(CharacterSpec spec)
        {
            if (spec == null || string.IsNullOrEmpty(spec.Id)) return;
            if (_map.ContainsKey(spec.Id)) return;    // 同 id 只认第一个，重复定义在断言里被挡下

            _map.Add(spec.Id, spec);
            _order.Add(spec);
        }

        public bool TryGet(string id, out CharacterSpec spec)
        {
            if (string.IsNullOrEmpty(id))
            {
                spec = null;
                return false;
            }
            return _map.TryGetValue(id, out spec);
        }

        public IEnumerable<CharacterSpec> All { get { return _order; } }

        public int Count { get { return _order.Count; } }
    }
}
