// L3 编排层 · 商店（S31）
//
// 【为什么商店不是一个"卡池"】卡池解决的是"给你几张，选一张，走人"。
// 商店要的是：看全部、反复买、钱不够要拦住、买过的位子留个"已售出"、最后能关掉。
// 这几件事都**不是"选一张"**能表达的，所以是独立的一份状态（ShopSession），不是池的一个去向。
//
// 【为什么不认识 UnityEngine】这一层要能在无头测试里跑：
// "钱不够不能买 / 买完扣钱进牌库 / 重复点不重复扣" 都能用 RunContext 直接断言。
//
// 【它和 CardChoiceModal 的分工】
//   CardChoiceModal：一次选择，打出一张牌即结束（休息处/宝箱/奖励/发现）
//   ShopModal      ：一个**场景**，开着直到玩家点"离开"

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public enum ShopItemKind
    {
        /// <summary>卖一张牌。买下 = 进牌库。</summary>
        Card = 0,

        /// <summary>卖一项服务（现在是"删掉牌库里的一张牌"）。买下 = 欠玩家一次删牌选择。</summary>
        RemoveService = 1,
    }

    public sealed class ShopOffer
    {
        public ShopItemKind Kind;

        /// <summary>Card 时是牌 id；服务为空。</summary>
        public string CardId;

        /// <summary>服务的显示名（Card 时留空，用卡面自己显示）。</summary>
        public string Title;

        public int Price;

        /// <summary>已售出：位子还在，但买不了了 —— 空位比"整行缩掉"更好读，
        /// 否则玩家会以为货架本来就只有四件。</summary>
        public bool Sold;

        public bool IsCard { get { return Kind == ShopItemKind.Card; } }
    }

    /// <summary>
    /// 组货：按**类型**分桶抽牌。
    ///
    /// 【为什么必须按类型分桶，而不是"从池里随机抽 5 张"】用户给的规格是
    /// "2 攻 2 技 1 能"。纯随机抽出来的货架经常是 4 攻 1 技、或者一张能力都没有 ——
    /// 那就等于把"这局能不能变强"交给了运气，商店会变成"看脸"而不是"做决策"。
    /// </summary>
    public static class ShopStock
    {
        public static List<ShopOffer> Build(ICardLibrary library, Rng rng, IList<string> candidateIds,
                                            int attackSlots, int skillSlots, int powerSlots,
                                            int attackPrice, int skillPrice, int powerPrice)
        {
            List<ShopOffer> offers = new List<ShopOffer>();
            if (library == null || candidateIds == null) return offers;

            List<string> attacks = new List<string>();
            List<string> skills = new List<string>();
            List<string> powers = new List<string>();

            for (int i = 0; i < candidateIds.Count; i++)
            {
                CardSpec spec;
                if (!library.TryGet(candidateIds[i], out spec)) continue;

                if (spec.Type == CardType.Attack) attacks.Add(spec.Id);
                else if (spec.Type == CardType.Skill) skills.Add(spec.Id);
                else if (spec.Type == CardType.Power) powers.Add(spec.Id);
                // 事件牌不进商店：它是"在某个场合才有意义"的东西，买回家没有任何用处。
            }

            if (rng != null)
            {
                rng.Shuffle(attacks);
                rng.Shuffle(skills);
                rng.Shuffle(powers);
            }

            AddSlots(offers, attacks, attackSlots, attackPrice);
            AddSlots(offers, skills, skillSlots, skillPrice);
            AddSlots(offers, powers, powerSlots, powerPrice);

            return offers;
        }

        /// <summary>删牌服务的商品项。</summary>
        public static ShopOffer RemoveService(int price, string title)
        {
            ShopOffer o = new ShopOffer();
            o.Kind = ShopItemKind.RemoveService;
            o.Title = title;
            o.Price = price;
            return o;
        }

        private static void AddSlots(List<ShopOffer> offers, List<string> ids, int slots, int price)
        {
            for (int i = 0; i < slots; i++)
            {
                // 桶里不够就少放一个位子 —— 不拿别的类型来凑，否则"2 攻 2 技 1 能"就成了谎话。
                if (i >= ids.Count) return;

                ShopOffer o = new ShopOffer();
                o.Kind = ShopItemKind.Card;
                o.CardId = ids[i];
                o.Price = price;
                offers.Add(o);
            }
        }
    }

    /// <summary>
    /// 一盘货的运行时状态。**规则全在这里**，UI 只负责把结果画出来。
    /// </summary>
    public sealed class ShopSession
    {
        private readonly IRunState _run;

        public readonly List<ShopOffer> Offers;

        /// <summary>最近一次操作的结果，给面板显示（"金币不够"之类）。</summary>
        public string Message = string.Empty;

        public ShopSession(IRunState run, List<ShopOffer> offers)
        {
            _run = run;
            Offers = offers != null ? offers : new List<ShopOffer>();
        }

        public int Gold { get { return _run != null ? _run.Gold : 0; } }

        /// <summary>这项服务是不是"买下后还要玩家再选一张牌删"。</summary>
        ///
        /// 【S31：改成读 Run 上的挂起位，不再自己存一份】
        /// 删牌这一步已经统一交给 DeckPickSession（和升级共用一个选牌器）。
        /// 这里如果再留一份"待删"标志，就有两个事实来源 ——
        /// 玩家在选牌器里点了放弃，这一份却还亮着，商店再进来又是选牌模式。
        public bool HasPendingRemove { get { return _run != null && _run.PendingRemove; } }

        public bool IsSoldOut
        {
            get
            {
                for (int i = 0; i < Offers.Count; i++) if (!Offers[i].Sold) return false;
                return true;
            }
        }

        /// <summary>
        /// 买一件。返回是否真的成交。
        ///
        /// 【为什么把"钱不够"也返回 false 而不是抛异常】玩家点一下买不起的东西，
        /// 这是**正常操作**，不是程序错误。面板需要一句"金币不够"而不是一次崩溃。
        /// </summary>
        public bool TryBuy(int index)
        {
            if (_run == null || index < 0 || index >= Offers.Count) return false;

            ShopOffer offer = Offers[index];

            if (offer.Sold)
            {
                Message = "这件已经卖出去了。";
                return false;
            }

            if (_run.Gold < offer.Price)
            {
                Message = "金币不够（" + _run.Gold + " / " + offer.Price + "）。";
                return false;
            }

            _run.GrantGold(-offer.Price);
            offer.Sold = true;

            if (offer.IsCard)
            {
                _run.Deck.Add(offer.CardId);
                Message = "买下了。";
            }
            else
            {
                // 删牌服务：钱已经付了，但"删哪一张"得由玩家选 —— 只立挂起位。
                // 选牌面板由宿主在安全点弹出（它会叠在商店面板之上），
                // 玩家选完或放弃都会清掉这个位。
                _run.PendingRemove = true;
                Message = "付过了，接下来从牌库里选一张丢掉。";
            }

            return true;
        }
    }
}
