// 表现层 · 战斗节拍器（S34）
//
// 【它解决的问题】回合推进原先没有任何"表现层还在忙"的概念：
// 敌人回合在逻辑上一瞬间跑完，"结束回合"和"下一回合开始"落在同一帧，
// 玩家连点就把好几轮伤害一起结算，而画面还在播第一轮 —— 表现为"血量掉得比显示快"。
//
// 【它怎么解决】逻辑层只问一句 `CombatManager.PresentationBusy`：
// 这里忙（队列里还有没播完的拍子）就**不推进**。时间属于表现层，逻辑层不该知道动画多长。
//
// 【为什么现在没有动画】用户要求"可以先不做动画，但预留位置/阶段"。
// 所以这里**只有节拍与时长**：每一拍占多少秒、先后顺序如何，都是真的；
// `Played` 事件就是动画的挂载点 —— 之后把"卡牌右扫""立牌前扑"接上去即可，逻辑侧不用再动。

using System;
using System.Collections.Generic;

public enum CombatBeat
{
    /// <summary>结束回合：手牌向右侧扫走（预留）。</summary>
    TurnEndSweep = 0,

    /// <summary>敌人出手：立牌朝玩家方向扑一下再退回（预留）。</summary>
    EnemyAttack = 1,
}

public sealed class CombatBeatPlayer
{
    private struct Beat
    {
        public CombatBeat Kind;
        public float Seconds;
    }

    private readonly Queue<Beat> _queue = new Queue<Beat>();
    private float _remaining;

    /// <summary>某一拍开始时触发。**动画挂这里**（现在没人监听，等于空转）。</summary>
    public event Action<CombatBeat> Played;

    public bool IsBusy { get { return _remaining > 0f || _queue.Count > 0; } }

    public static float LengthOf(CombatBeat beat)
    {
        switch (beat)
        {
            case CombatBeat.TurnEndSweep: return 0.35f;
            case CombatBeat.EnemyAttack: return 0.55f;
            default: return 0.2f;
        }
    }

    public void Enqueue(CombatBeat beat)
    {
        Beat b;
        b.Kind = beat;
        b.Seconds = LengthOf(beat);
        _queue.Enqueue(b);
    }

    public void Tick(float deltaTime)
    {
        if (_remaining > 0f)
        {
            _remaining -= deltaTime;
            if (_remaining > 0f) return;
            _remaining = 0f;
        }

        if (_queue.Count == 0) return;

        Beat next = _queue.Dequeue();
        _remaining = next.Seconds;

        if (Played != null) Played(next.Kind);
    }

    /// <summary>战斗结束/切场景时清空，避免把上一场的节拍带进下一场。</summary>
    public void Clear()
    {
        _queue.Clear();
        _remaining = 0f;
    }
}
