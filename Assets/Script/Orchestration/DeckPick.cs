// L3 编排层 · "从牌库里挑一张"（S31）
//
// 【它解决什么】休息处的「升级」原来是 `UpgradeExecutor` 里一句话：
// 从牌库第一张能升的开始升 —— **玩家零选择权**。而删牌、升级本质是同一件事：
// 让玩家在自己的牌库里点一张，然后把那张改掉。
//
// 【为什么不是"维护一个未升级列表"这种常驻状态】
// 候选每次都要按当前牌库现算：牌可能在这一步之前刚被别的效果改过（升级/删掉/加入）。
// 常驻列表会在"牌库变了但列表没跟"的时候说谎，而且说谎的方式很难看出来
// （列表里有一张，点下去却发现牌库里已经没有它了）。所以这里**进这个会话时现筛一次**，
// 会话很短（一次点击就结束），期间牌库不会被别的东西改 —— 这是它能省掉同步的原因。
//
// 【为什么每次现算候选，而不是维护一份"可升级列表"】
//   ① 开销：整副牌 10~20 张，现算就是 20 次字典查询（微秒级），而且**每次开面板只算一次**，
//      不是每帧算。缓存要赢，得是上万张牌或每帧重算 —— 都不是这个游戏。
//   ② 正确性：缓存必须在每次牌库变动（升级/删牌/加牌/换牌）时失效。漏一处的表现是
//      "列表里有一张，点下去发现牌库里已经没有了"，而且**不报错**。少一份状态少一类 bug。
//   ③ 存档：这条最要紧。**派生状态不进存档，只存事实。**
//      要存的是 Deck（事实）+ PendingUpgrade / PendingRemove（欠玩家的操作，也是事实）；
//      **不要**存这份候选列表 —— 它是"Deck 现在长什么样"的函数，读档后会重新算出来。
//      而且要命的细节：候选里存的是**牌库下标**，读档/增删牌之后下标全变。
//      把它序列化出去，等于存了一堆"看起来能用、其实指向别处"的数字。
//      现算 ⇒ 派生量天然不跨存档边界，读档时 `PendingUpgrade` 还在，面板照常弹，
//      候选自动是新的 —— 中途存档也安全。
//
// 【什么情况下才该改成缓存】牌库规模到上万、或候选要按帧刷新时。真到那天，
// 缓存也必须挂在"牌库变更"事件上失效，而不是手动记得去更新。

// 【为什么不认识 UnityEngine】规则要能在无头测试里跑：
// "只显示能升的 / 升完真的换了 / 放弃之后牌库不动" 都能直接断言。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public enum DeckPickPurpose
    {
        /// <summary>删掉一张（商店的删牌服务）。</summary>
        Remove = 0,

        /// <summary>把一张换成它的升级版（休息处）。</summary>
        Upgrade = 1,
    }

    public sealed class DeckPickSession
    {
        private readonly IRunState _run;
        private readonly ICardLibrary _library;

        /// <summary>候选：**牌库下标**（不是卡 id —— 同名三张必须能分得开）。</summary>
        public readonly List<int> Indices = new List<int>();

        public readonly DeckPickPurpose Purpose;

        /// <summary>会话结束（选中或放弃）。两种出口都会把它置真 —— 没有第三种状态。</summary>
        public bool Done { get; private set; }

        public string Message = string.Empty;

        public DeckPickSession(IRunState run, ICardLibrary library, DeckPickPurpose purpose)
        {
            _run = run;
            _library = library;
            Purpose = purpose;

            BuildCandidates();
        }

        public string Title
        {
            get { return Purpose == DeckPickPurpose.Upgrade ? "升级一张牌" : "删掉一张牌"; }
        }

        public string Blurb
        {
            get
            {
                return Purpose == DeckPickPurpose.Upgrade
                    ? "选一张变成它的强化版本。已经强化过的不会再出现在这里。"
                    : "选一张，它会永久离开你的牌库。";
            }
        }

        public int Count { get { return Indices.Count; } }

        /// <summary>候选为空 = 没得选。调用方应直接放弃（不要弹一个空面板）。</summary>
        public bool IsEmpty { get { return Indices.Count == 0; } }

        private void BuildCandidates()
        {
            Indices.Clear();
            if (_run == null || _run.Deck == null) return;

            for (int i = 0; i < _run.Deck.Count; i++)
            {
                if (Purpose == DeckPickPurpose.Remove)
                {
                    Indices.Add(i);
                    continue;
                }

                // 升级：**只收"有升级版"的**。已升级过的牌 UpgradedIntoId 为空，
                // 自然不会进这个列表 —— 这就是"升级页不该显示升过的牌"那条规则的落点。
                CardSpec spec;
                if (_library == null || !_library.TryGet(_run.Deck[i], out spec) || spec == null) continue;
                if (string.IsNullOrEmpty(spec.UpgradedIntoId)) continue;

                Indices.Add(i);
            }
        }

        /// <summary>点中一张（传**牌库下标**）。返回是否真的生效。</summary>
        public bool Pick(int deckIndex)
        {
            if (Done || _run == null) return false;
            if (!Indices.Contains(deckIndex)) return false;

            // 【前置校验：必须真的"欠着"这次操作】面板只在挂起位亮着时才会被弹出，
            // 但"能弹"和"该允许"是两件事 —— 万一有第二处误推、或玩家连点两次，
            // 没有这道校验就会**不付钱改牌库**（删牌）或**白升一张**（升级）。
            // 这条守卫以前在 ShopSession.RemoveFromDeck 里，现在集中到这里。
            bool owed = Purpose == DeckPickPurpose.Upgrade ? _run.PendingUpgrade : _run.PendingRemove;
            if (!owed)
            {
                Message = "这次操作已经用掉了。";
                return false;
            }

            if (Purpose == DeckPickPurpose.Upgrade)
            {
                CardSpec spec;
                if (_library == null || !_library.TryGet(_run.Deck[deckIndex], out spec) || spec == null) return false;
                if (string.IsNullOrEmpty(spec.UpgradedIntoId)) return false;

                _run.Deck[deckIndex] = spec.UpgradedIntoId;
                _run.PendingUpgrade = false;
                Message = "升级完成。";
            }
            else
            {
                _run.Deck.RemoveAt(deckIndex);
                _run.PendingRemove = false;
                Message = "删掉了。";
            }

            Done = true;
            return true;
        }

        /// <summary>
        /// 放弃。**这个出口必须有** —— 没有它，挂起位就可能永远没人清：
        /// 玩家关掉窗口之后，事件节点已消耗、效果却没发生。
        /// </summary>
        public void Cancel()
        {
            if (Done) return;

            _run.PendingUpgrade = false;
            _run.PendingRemove = false;
            Message = "放弃了。";
            Done = true;
        }
    }
}
