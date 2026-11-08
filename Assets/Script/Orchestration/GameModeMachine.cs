// L3 编排层 · 顶层模式状态机（纯 C#）
//
// 核心机制三条，全部照搬既有 CharacterActionFSM 的成熟做法：
//   ① 请求只入信箱（Post 零副作用）
//   ② 帧末/帧外统一 Commit —— 这是**唯一安全点**，Exit/Enter 只在里面发生
//   ③ 同帧多个请求按 Priority 择优；切到自己直接丢弃（防重入）

using System.Collections.Generic;

namespace Yx3d.Orchestration
{
    public sealed class GameModeMachine
    {
        private readonly Dictionary<GameModeId, IGameMode> _modes =
            new Dictionary<GameModeId, IGameMode>();

        private readonly Dictionary<ModalId, IModal> _modalRegistry =
            new Dictionary<ModalId, IModal>();

        private readonly List<ModeRequest> _inbox = new List<ModeRequest>();
        private readonly List<ModalEntry> _modals = new List<ModalEntry>();

        private IGameMode _current;

        /// <summary>
        /// 模态栈里的一项。
        /// 【S4 修正】旧版栈里只存 ModalId，PushModal 的 Payload 被直接丢弃 ——
        /// 于是"这是哪个节点、有哪些选项"根本传不到模态手里。
        /// 既然请求里给了数据，栈就必须记住它，否则 Push 之后无从查证。
        /// </summary>
        private readonly struct ModalEntry
        {
            public readonly ModalId Id;
            public readonly object Payload;

            public ModalEntry(ModalId id, object payload)
            {
                Id = id;
                Payload = payload;
            }
        }

        public GameModeId CurrentId { get { return _current != null ? _current.Id : GameModeId.Exploration; } }

        public bool Started { get { return _current != null; } }

        /// <summary>模态栈是否非空。宿主靠它决定要不要锁住角色移动。</summary>
        public bool HasModal { get { return _modals.Count > 0; } }

        public ModalId TopModal { get { return _modals.Count > 0 ? _modals[_modals.Count - 1].Id : ModalId.None; } }

        public int ModalDepth { get { return _modals.Count; } }

        /// <summary>上一帧 Commit 做了什么，给宿主做"进战斗了/回探索了"的边沿检测。</summary>
        public int CommitSeq { get; private set; }

        public void Register(IGameMode mode)
        {
            if (mode == null) return;
            _modes[mode.Id] = mode;
        }

        /// <summary>
        /// 注册模态实现。
        /// **不注册也能推** —— 那时 Push/Pop 只维护栈深度与 TopModal（场景 D 的安全点测试就是这么用的），
        /// 只是不会调 Enter/Exit。这让"模态机制"可以独立于"某个具体模态"被测试。
        /// </summary>
        public void RegisterModal(IModal modal)
        {
            if (modal == null) return;
            _modalRegistry[modal.Id] = modal;
        }

        /// <summary>启动时用一次：直接进入，不经安全点（此时还没有"当前模式"可退）。</summary>
        public void Initialize(GameModeId id)
        {
            IGameMode mode;
            if (!_modes.TryGetValue(id, out mode))
            {
                throw new KeyNotFoundException("没有注册 GameModeId：" + id);
            }
            _current = mode;
            _modals.Clear();
            _current.Enter(null);
            CommitSeq++;
        }

        /// <summary>提一个请求。**零副作用** —— 只入队，不改任何状态。</summary>
        public void Post(in ModeRequest request)
        {
            _inbox.Add(request);
        }

        /// <summary>
        /// 驱动当前模式跑一帧。注意这里**不做**切换。
        /// 顺序是"先稳态、后模态"（自底向上）：模态只叠加行为、不接管驱动力，
        /// 让它先跑就会在稳态还没更新时读到上一帧的状态。
        /// </summary>
        public void Step(float deltaTime)
        {
            if (_current == null) return;

            _current.Tick(deltaTime);

            IModal modal = TopModalInstance;
            if (modal != null) modal.Tick(deltaTime);
        }

        /// <summary>栈顶模态的实现体。没注册过则为 null。</summary>
        private IModal TopModalInstance
        {
            get
            {
                if (_modals.Count == 0) return null;
                IModal modal;
                return _modalRegistry.TryGetValue(_modals[_modals.Count - 1].Id, out modal) ? modal : null;
            }
        }

        /// <summary>
        /// 安全点。由宿主在 Step 之后显式调用 —— 这样 Exit/Enter 永远不在模式自己的 Tick 中途发生，
        /// 天然不可能重入。
        /// </summary>
        public void Commit()
        {
            if (_inbox.Count == 0) return;

            // 同帧多个请求：优先级最高者胜；同优先级按入队先后（先到的保留）
            int winnerIndex = 0;
            int best = _inbox[0].Priority;
            for (int i = 1; i < _inbox.Count; i++)
            {
                if (_inbox[i].Priority > best)
                {
                    best = _inbox[i].Priority;
                    winnerIndex = i;
                }
            }
            ModeRequest winner = _inbox[winnerIndex];
            _inbox.Clear();

            switch (winner.Kind)
            {
                case ModeRequestKind.PushModal:
                    if (winner.Modal == ModalId.None) break;
                    PushModal(winner.Modal, winner.Payload);
                    break;

                case ModeRequestKind.PopModal:
                    if (_modals.Count == 0) break;
                    PopTopModal();
                    break;

                case ModeRequestKind.EnterMode:
                    if (_current == null) break;
                    if (winner.Target == _current.Id) break;   // 防重入：切到自己等于没切

                    IGameMode next;
                    if (!_modes.TryGetValue(winner.Target, out next)) break;
                    if (!next.CanEnter(_current.Id)) break;

                    ExitReflex();
                    _current.Exit();
                    _current = next;
                    _current.Enter(winner.Payload);
                    break;
            }

            CommitSeq++;
        }

        /// <summary>入栈并 Enter。</summary>
        private void PushModal(ModalId id, object payload)
        {
            _modals.Add(new ModalEntry(id, payload));

            IModal modal;
            if (_modalRegistry.TryGetValue(id, out modal)) modal.Enter(payload);
        }

        /// <summary>
        /// 弹出栈顶并 Exit。
        /// **先出栈、再 Exit** —— 这样 Exit 里若又发 PopModal，不会把同一层弹两次。
        /// </summary>
        private void PopTopModal()
        {
            ModalId top = _modals[_modals.Count - 1].Id;
            _modals.RemoveAt(_modals.Count - 1);

            IModal modal;
            if (_modalRegistry.TryGetValue(top, out modal)) modal.Exit();
        }

        /// <summary>丢弃所有模态（例如战斗结算强行接管时）。</summary>
        public void ClearModals()
        {
            // 从栈顶往下退，保证 Exit 的配对顺序与 Enter 严格相反
            while (_modals.Count > 0) PopTopModal();
        }

        /// <summary>
        /// 退出前的反射动作：切模式一定要把模态栈清空。
        /// 不放在各个 Exit 里，是因为"忘清"是必然会犯的错 —— 放这儿只需对一次。
        /// </summary>
        private void ExitReflex()
        {
            // 走 ClearModals 而不是 _modals.Clear()：切模式时每个模态的 Exit 也得跑，
            // 否则模态持有的上下文（牌型选择面板等）会残留到下一个模式里去。
            ClearModals();
        }
    }
}
