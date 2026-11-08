// L3 编排层 · 商店模态（S31）
//
// 一个**场景**，不是一次选择：开着直到玩家点"离开"。
// 规则在 ShopSession（纯逻辑、可无头断言），这里只负责"被模式机推进/推出"。

using System.Collections.Generic;
using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    /// <summary>推商店时带的货（由内容层组好、定好价）。</summary>
    public sealed class ShopPayload
    {
        public List<ShopOffer> Offers;
        public string Title = "行脚商人";
        public string Blurb = "他把布掀开一半，露出底下的货。价钱写在木牌上，没有还价的余地。";
    }

    public sealed class ShopModal : IModal
    {
        private readonly GameFlow _flow;

        public ShopModal(GameFlow flow) { _flow = flow; }

        public ModalId Id { get { return ModalId.Shop; } }

        /// <summary>当前这一盘货。没开张时为 null —— 面板据此显示/隐藏。</summary>
        public ShopSession Session { get; private set; }

        public string Title { get; private set; }

        public string Blurb { get; private set; }

        public void Enter(object payload)
        {
            ShopPayload p = payload as ShopPayload;

            Session = new ShopSession(_flow.Run, p != null ? p.Offers : null);
            Title = p != null ? p.Title : "行脚商人";
            Blurb = p != null ? p.Blurb : string.Empty;
        }

        public void Tick(float deltaTime)
        {
        }

        public void Exit()
        {
            Session = null;
        }

        /// <summary>玩家点"离开"。</summary>
        public void Close()
        {
            _flow.Modes.Post(ModeRequest.PopModal("shop", ModePriority.Ui));
        }

        public bool TryBuy(int index)
        {
            return Session != null && Session.TryBuy(index);
        }
    }
}
