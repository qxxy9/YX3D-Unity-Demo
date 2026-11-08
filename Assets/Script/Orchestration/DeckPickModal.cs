// L3 编排层 · 选牌模态（S31）：升级 / 删牌共用
//
// 【为什么不认识 UnityEngine】规则在 DeckPickSession 里，这里只是"被模式机推进/推出"的壳，
// 所以整条链路都能在无头测试里跑。

using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public sealed class DeckPickPayload
    {
        public DeckPickPurpose Purpose = DeckPickPurpose.Upgrade;
    }

    public sealed class DeckPickModal : IModal
    {
        private readonly GameFlow _flow;

        public DeckPickModal(GameFlow flow) { _flow = flow; }

        public ModalId Id { get { return ModalId.DeckPick; } }

        /// <summary>当前这次选择。没开时为 null。</summary>
        public DeckPickSession Session { get; private set; }

        public void Enter(object payload)
        {
            DeckPickPayload p = payload as DeckPickPayload;
            DeckPickPurpose purpose = p != null ? p.Purpose : DeckPickPurpose.Upgrade;

            Session = new DeckPickSession(_flow.Run, _flow.Library, purpose);

            // 【没得选就别弹空面板】但**必须**在这里把挂起位清掉 ——
            // 否则"没有可升级的牌"会让标志一直亮着，每次都试图弹一个空面板。
            if (Session.IsEmpty) Session.Cancel();
        }

        public void Tick(float deltaTime)
        {
        }

        public void Exit()
        {
            Session = null;
        }

        /// <summary>玩家选完了（或放弃）。出口只有一个，两个动作都先改状态再关面板。</summary>
        public void Finish()
        {
            _flow.Modes.Post(ModeRequest.PopModal("deckpick", ModePriority.Ui));
        }
    }
}
