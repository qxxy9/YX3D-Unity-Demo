// L3 编排层 · 回合阶段机（纯 C#）
//
// 只做一件事：按顺序跑阶段对象，并在阶段完成时决定"下一个"还是"循环回去"还是"收工"。
// 它不懂任何卡牌规则 —— 那是阶段对象与逻辑层的事。

using System;
using System.Collections.Generic;

namespace Yx3d.Orchestration
{
    public sealed class TurnPhaseMachine
    {
        private readonly List<ITurnPhase> _phases = new List<ITurnPhase>();

        private int _index = -1;
        private int _loopTarget = 0;

        private bool _stopRequested;
        private bool _loopRequested;

        public bool Finished { get; private set; }

        public string CurrentName
        {
            get { return _index >= 0 && _index < _phases.Count ? _phases[_index].Name : "(无)"; }
        }

        public int PhaseIndex { get { return _index; } }

        public void Add(ITurnPhase phase)
        {
            if (phase != null) _phases.Add(phase);
        }

        /// <summary>循环时回到第几个阶段（回合循环一般指回"回合开始"）。</summary>
        public void SetLoopTarget(int index)
        {
            _loopTarget = index;
        }

        public void Start()
        {
            if (_phases.Count == 0)
            {
                Finished = true;
                return;
            }
            Finished = false;
            _stopRequested = false;
            _loopRequested = false;
            _index = 0;
            _phases[_index].Enter();
        }

        /// <summary>阶段对象用它要求终止整场战斗的流程。</summary>
        public void RequestStop()
        {
            _stopRequested = true;
        }

        /// <summary>阶段对象用它要求回到循环起点（通常是下一个回合）。</summary>
        public void RequestLoop()
        {
            _loopRequested = true;
        }

        /// <summary>
        /// 外部终止条件：每次阶段收工时问一句"这事还有必要继续吗"。返回 true 立即停机。
        /// 存在的理由：战斗胜负一旦定下，对**所有**阶段都成立，不该由某个阶段独占这个判断。
        /// 典型接法 —— CombatMode 里 <c>phases.ShouldTerminate = ...IsOver</c>，
        /// 于是"玩家在自己回合打死最后一个敌人"会当场停机，而不是继续跑完敌人回合与清算。
        /// 为 null 时等于不启用。
        /// </summary>
        public Func<bool> ShouldTerminate;

        /// <summary>
        /// 强行停止（2026-11-04）。**战斗结束时必须调**。
        ///
        /// 【为什么】日志证据：`回到探索` 之后还会冒出 `回合结束 #9`。
        /// 说明退出战斗后阶段机仍在被驱动 —— 它会一轮轮经过"玩家行动"，
        /// 于是 UI 那边"玩家行动 ⇒ 按钮可点"反复成立；玩家点一下，就跳掉一个假回合。
        /// 阶段机不该在战斗之外继续转。
        /// </summary>
        public void Stop()
        {
            Finished = true;
            _stopRequested = false;
        }

        public void Tick(float deltaTime)
        {
            if (Finished) return;

            // 一帧内连续推进"瞬时完成"的阶段（开战→回合开始），避免白等好几十毫秒。
            // guard 防的是阶段互相循环导致的死循环。
            int guard = 0;
            while (guard++ < 16)
            {
                if (_index < 0 || _index >= _phases.Count)
                {
                    Finished = true;
                    return;
                }

                ITurnPhase current = _phases[_index];
                current.Tick(deltaTime);

                if (!current.IsComplete) return;

                current.Exit();

                if (_stopRequested)
                {
                    _stopRequested = false;
                    Finished = true;
                    return;
                }

                // 外部终止条件（战斗胜负已定）。放在这里而非各阶段内部，
                // 是为了让"还要不要继续"只有一个事实来源。
                if (ShouldTerminate != null && ShouldTerminate())
                {
                    Finished = true;
                    return;
                }

                if (_loopRequested)
                {
                    _loopRequested = false;
                    _index = _loopTarget;
                    _phases[_index].Enter();
                    continue;
                }

                _index++;
                if (_index >= _phases.Count)
                {
                    Finished = true;
                    return;
                }
                _phases[_index].Enter();
            }
        }
    }
}
