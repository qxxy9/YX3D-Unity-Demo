// L3 编排层 · 卡牌化选择模态
//
// 这是本作核心差异（"把点击选项按钮换成打出一张卡"）的机制本体。只做三件事：
//   ① 供货方给一组选项卡（事件节点定义 / 现场从卡池 roll）
//   ② 等玩家打出一张（意图来自 CardChoiceQueue，本类不碰 UI）
//   ③ **按那个选项的去向**结算 + 请求弹出
//
// 【为什么是模态而不是 GameMode】
// 稳态只有"探索/战斗"两种，因为它们要换相机、换 HUD、换驱动力。
// 休息处/宝箱/问号/战斗奖励/局内发现不换任何这些东西 —— 它们只是"在此刻给几个选项"。
// 做成 GameMode 的话，每加一种场合就要动 GameModeId 枚举和权限表；做成模态，加场合只是加数据。
//
// 【三条去向，一个分岔点】
//   ResolveEffects → 结算这张牌自己的效果（休息/升级/开箱），并标记场景节点已消耗
//   AddToDeck      → 把这张牌收进整局牌库（战斗奖励）
//   AddToHand      → 把这张牌加进本场战斗手牌（局内发现）
//   Nothing        → 放弃（「略过」），同样算"完成的选择"
// 下面那个 switch 是**enum 键派发**，不是"状态机写成 switch"（本类只有一个状态：等一张牌）。
// 加一种去向要改这里一行；加一种**内容**（卡 / 池 / 节点）不用改 —— 这条线就是文档里划的那条。
//
// 【它不认识 UnityEngine】所以整条"卡牌化选择"链路都能在无头测试里跑。

using Yx3d.Logic;

namespace Yx3d.Orchestration
{
    public sealed class CardChoiceModal : IModal
    {
        private readonly GameFlow _flow;

        private bool _popPosted;

        public CardChoiceModal(GameFlow flow) { _flow = flow; }

        public ModalId Id { get { return ModalId.CardChoice; } }

        public void Enter(object payload)
        {
            _popPosted = false;

            CardChoicePayload p = payload as CardChoicePayload;

            if (p != null && p.Source == CardOptionSource.CardPool)
            {
                EnterPool(p);
                return;
            }

            EnterEventNode(p);
        }

        /// <summary>
        /// 事件节点。选项可能来自节点的固定列表，也可能来自节点引用的池（问号事件）——
        /// 那个子分支由 EventNodeSpec 自己决定，本类不需要知道。
        /// </summary>
        private void EnterEventNode(CardChoicePayload p)
        {
            string eventDefId = p != null ? p.EventDefId : null;
            string mapNodeId = p != null ? p.MapNodeId : null;

            EventNodeSpec spec = null;
            if (_flow.EventNodes != null && !string.IsNullOrEmpty(eventDefId))
            {
                _flow.EventNodes.TryGet(eventDefId, out spec);
            }

            if (spec == null)
            {
                // 兜底不静默：节点 id 配错必须看得见，否则表现成"走进去什么都没发生"，
                // 那是这类问题里最难查的一种。
                _flow.Choice.End();
                _flow.Choice.LastError = "找不到事件节点定义：" + (eventDefId ?? "(null)");
                PostPop("choice-bad-node");
                return;
            }

            // 传入当前金币：付不起的选项在这一步就不会被摆上桌（S72）。
            _flow.Choice.BeginEvent(spec, mapNodeId, _flow.Library, _flow.Pools, _flow.Run.Rng,
                                    _flow.Run != null ? _flow.Run.Gold : -1);
            FinishOffer();
        }

        /// <summary>
        /// 现场从卡池 roll（战斗奖励 / 局内发现）。
        /// 局内种子化随机 → 同种子同结果，于是无头测试与 Unity 里抽到的是同一组牌。
        /// </summary>
        private void EnterPool(CardChoicePayload p)
        {
            string poolId = p != null ? p.PoolId : null;
            string label = p != null ? p.SourceLabel : null;

            CardPool pool;
            if (_flow.Pools == null || string.IsNullOrEmpty(poolId) || !_flow.Pools.TryGet(poolId, out pool))
            {
                _flow.Choice.End();
                _flow.Choice.LastError = "找不到卡池：" + (poolId ?? "(null)");
                PostPop("choice-bad-pool");
                return;
            }

            _flow.Choice.BeginPool(pool, _flow.Library, _flow.Run.Rng, label);
            FinishOffer();
        }

        /// <summary>
        /// 面板摆好了 —— 发一条 ChoiceOffered，或者收摊。
        ///
        /// 【空面板必须收摊】否则玩家会卡在一张牌都没有的选择里，而"必须打出一张才能离开"
        /// 意味着他永远离不开。三种"发不出来"都保留**具体原因**，不要用一句笼统的话盖掉。
        /// </summary>
        private void FinishOffer()
        {
            if (_flow.Choice.Options.Count > 0)
            {
                EventSink sink = new EventSink();
                sink.Emit(new ChoiceOfferedEvent(_flow.Choice.SourceLabel, _flow.Choice.Options.Count));
                _flow.Choice.Absorb(sink);
                return;
            }

            string why = _flow.Choice.LastError;
            string label = _flow.Choice.SourceLabel;

            _flow.Choice.End();   // End 会清 LastError，所以先把原因留出来
            _flow.Choice.LastError = string.IsNullOrEmpty(why)
                ? "这次选择没有任何选项（来源：" + (label ?? "未知") + "）"
                : why;

            PostPop("choice-empty");
        }

        public void Tick(float deltaTime)
        {
            if (_popPosted) return;

            if (!_flow.Choice.Active)
            {
                PostPop("choice-inactive");
                return;
            }

            CardChoiceIntent intent;
            if (!_flow.Choices.TryDequeue(out intent)) return;

            ResolveChoice(intent);
        }

        public void Exit()
        {
            _flow.Choice.End();
            _flow.Choices.Clear();
        }

        // ————————————————————————————————————————————————

        private void ResolveChoice(in CardChoiceIntent intent)
        {
            CardOption option = _flow.Choice.FindOption(intent.CardUid);
            if (option == null) return;   // 不认识的 uid：多半是上一轮残留的点击，安静忽略

            CardSpec spec;
            if (_flow.Library == null || !_flow.Library.TryGet(option.Card.DefId, out spec)) return;

            // 去向决定一切 —— 本文件唯一的分岔点。三条路共用同一套
            // "摆选项卡 + 必须打出一张才能离开" 的规则。
            switch (option.Destination)
            {
                case CardOptionDestination.ResolveEffects:
                    if (!ApplyEffects(option.Card, spec)) return;
                    break;

                case CardOptionDestination.AddToDeck:
                    AddToDeck(spec);
                    break;

                case CardOptionDestination.AddToHand:
                    if (!AddToHand(spec)) return;
                    break;

                default:
                    // Nothing：放弃。刻意什么都不做 —— 但它仍然会走到下面那条 ChoiceResolved，
                    // 于是"选了放弃"和"根本没选"在事件流里能区分开。
                    break;
            }

            EventSink tail = new EventSink();
            tail.Emit(new ChoiceResolvedEvent(_flow.Choice.SourceLabel, spec.Id));
            _flow.Choice.Absorb(tail);

            _flow.Choice.ResolvedCardId = spec.Id;
            _flow.Choice.ChoiceCount++;
            _flow.Run.ChoicesMade++;

            // 标记消耗的是**场景节点**，不是事件定义 —— 同一份定义可能摆在多处，各自消耗。
            // 而且消耗是**整排**的：这一排选了一个，剩下的两个不该继续拦你
            // （排规则在 RunContext.ResolveNode 里，三处消耗共用同一个入口）。
            // 奖励/发现没有地图节点，这里是 no-op（RunContext 自己会忽略空值）。
            _flow.Run.ResolveNode(_flow.Choice.MapNodeId);

            PostPop("choice-resolved");
        }

        /// <summary>
        /// 结算这张牌自己的效果（休息 / 升级 / 开箱）。
        ///
        /// 返回 false = 被权限表拒了。那种情况下调用方**什么都不要改** ——
        /// 否则会变成"状态改了一半、选择却没完成"，比直接拒绝更难查。
        /// </summary>
        private bool ApplyEffects(CardInstance card, CardSpec spec)
        {
            // 权限表的消费点：此刻真的允许打事件类卡吗？
            // 与战斗侧共用同一张表 —— 这正是"加新场合只改表、枚举一个字不动"的兑现处。
            if (!_flow.Permissions.CanPlay(_flow.Modes.CurrentId, _flow.Modes.TopModal, spec.Category))
            {
                _flow.Choice.LastError = "此刻不允许打出「" + spec.DisplayName + "」";
                return false;
            }

            // 同步结算，产出事件流水 —— 与战斗侧同构，逻辑层不等动画。
            _flow.Choice.Absorb(_flow.Events.ResolveEventCard(_flow.Run, card));
            return true;
        }

        /// <summary>
        /// 战斗奖励：把这张牌的**身份**收进牌库。
        ///
        /// 【刻意不结算这张牌自己的效果】打出它是"收下"，不是"使用"。
        /// 否则选中「包扎」会顺手回 6 点血 —— 那是一个玩家完全没打算做的动作。
        /// 【刻意不查权限表】奖励牌是 Combat 类，而此刻的场合是 CardChoice 模态。
        /// 权限表回答的是"能不能**打出**这张牌"，而这里压根不是打出。
        /// 【刻意不 ResolveNode】奖励没有地图节点。
        /// （这三条"刻意不做"以前挂在 Kind == Reward 那个分支上，现在自然落在去向这一支上。）
        /// </summary>
        private void AddToDeck(CardSpec spec)
        {
            _flow.Run.Deck.Add(spec.Id);

            EventSink sink = new EventSink();
            sink.Emit(new CardGainedEvent(spec.Id, _flow.Run.Deck.Count));
            _flow.Choice.Absorb(sink);

            _flow.Run.RewardsTaken++;
        }

        /// <summary>
        /// 局内发现：把选中的牌加进**本场战斗**的手牌。
        ///
        /// 【为什么是 Hand 而不是 DrawPile】"发现"的语义是"我现在拿到它、现在就能用"。
        /// 塞进抽牌堆得等下一次洗牌才见到，手感上等于"没拿到"。
        ///
        /// 【为什么不在战斗中就直接拒绝】选择的结果必须落到一个真实存在的地方 ——
        /// 静默丢弃会表现成"选了却没反应"。报可见错误、状态不变，玩家还能改选别的。
        /// </summary>
        private bool AddToHand(CardSpec spec)
        {
            CombatState state = _flow.Combat.Active && _flow.Combat.Manager != null
                ? _flow.Combat.Manager.State
                : null;

            if (state == null)
            {
                _flow.Choice.LastError = "「" + spec.DisplayName + "」要进手牌，但此刻不在战斗中";
                return false;
            }

            // uid 由 CombatState 统一发放 —— 手牌里已有的牌也用它，两套编号会撞。
            CardInstance added = new CardInstance(state.NextUid(), spec.Id);
            state.AddToHand(added);

            EventSink sink = new EventSink();
            sink.Emit(new CardAddedToHandEvent(spec.Id, state.Hand.Count));
            _flow.Choice.Absorb(sink);
            return true;
        }

        private void PostPop(string source)
        {
            if (_popPosted) return;
            _popPosted = true;

            // 只发请求 —— 真正出栈发生在下一个安全点（Commit）。
            // 模态绝不能在自己的 Tick 中途改变栈结构。
            _flow.Modes.Post(ModeRequest.PopModal(source, ModePriority.Ui));
        }
    }
}
