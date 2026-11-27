// L4 表现层 · 事件流水的播放器
//
// 职责单一：从 CombatManager 的事件流水里按顺序取事件、按节奏表现出去。
// 逻辑层不等它 —— 逻辑早就算完了，它只是在"回放"。
//
// 为什么是手写计时器而不是 async/await：本工程没装 UniTask，
// 而这里只需要"每隔 0.1 秒取一条"，一个 float 计时器就够。
//
// 血量数字由本类自己跟着事件累加（而不是去读 CombatState），
// 这样表现顺序与事件顺序严格一致，不会出现"血条已经掉到底、但伤害动画还没播"的错位。
//
// 【一个必须处理的边界】—— 战斗结束时 CombatContext.End() 会把 Manager 置空。
// 如果直接跟着 flow.Combat.Manager 走，最后的 CombatEnded 就永远读不到了。
// 所以本类持有自己的 _current 引用，把剩余事件播完才放手。
//
// 【S10：从"一个敌人"变成"一串敌人"】
// 血量的唯一对齐凭据是 **CombatantState.Id**（也就是 EnemyView.CombatantId）——
// 事件里的 TargetId 拿它去查，于是"打的是哪一只"不会靠位置或顺序去猜。
// 顺序（_enemies 的次序）只用于显示，不用于路由。

using System.Collections.Generic;
using UnityEngine;
using Yx3d.Logic;
using Yx3d.Orchestration;

/// <summary>一只敌人在面板上要显示的东西。血量由 Presenter 按事件累加，保证与结算顺序一致。</summary>
public sealed class EnemyReadout
{
    public string Id;
    public string Name;
    public int Hp;
    public int MaxHp;

    public bool Dead { get { return Hp <= 0; } }
}

public sealed class CombatPresenter
{
    /// <summary>每条事件之间的播放间隔。调小 = 结算播得更快。</summary>
    public float StepDelay = 0.10f;

    /// <summary>
    /// 音效出口：(音效, 相对音量)。为 null 时全部静默。
    /// 【为什么要外部注入】本类是纯 C# 类，不持有 AudioSource；
    /// 由 GameFlowHost 接上 SfxPlayer.Play 即可，也让 Headless 复用不需要改这里。
    /// 音量不是 0/1 二元 —— 敌人的动作、次要反馈都应该比玩家的轻声一档。
    /// </summary>
    public System.Action<SfxId, float> Sfx;

    private void PlaySfx(SfxId id, float volumeScale)
    {
        if (Sfx != null) Sfx(id, volumeScale);
    }

    public int PlayerHp { get; private set; }
    public int PlayerMaxHp { get; private set; }

    /// <summary>最近一条事件的可读描述。HUD 直接显示，方便肉眼核对结算顺序。</summary>
    public string LastLine { get; private set; }

    /// <summary>战斗是否还在演（含打完但事件还没播完的尾巴）。</summary>
    public bool InCombat { get { return _current != null; } }

    /// <summary>场上敌人（含已死的，供面板显示"已清除"）。顺序 = 遭遇里的敌人顺序。</summary>
    public IReadOnlyList<EnemyReadout> Enemies { get { return _enemies; } }

    private readonly List<EnemyReadout> _enemies = new List<EnemyReadout>();

    private CombatManager _current;   // 正在播的那一场
    private CombatManager _handled;   // 最近一次已经开始播的（用来识别"换了一场新战斗"）
    private float _timer;

    public void Tick(float deltaTime, GameFlow flow, IList<EnemyView> enemyViews)
    {
        if (flow == null || flow.Combat == null) return;

        CombatManager incoming = flow.Combat.Manager;

        // 新的一场战斗（Manager 实例换了）。
        // 用 _handled 而不是 _current 比较：播完尾巴后 _current 会被清空，
        // 但 flow 上的 Manager 还是同一个，那时不能被误判成"新战斗"重播一遍。
        if (incoming != null && !ReferenceEquals(incoming, _handled))
        {
            _handled = incoming;
            _current = incoming;
            OnCombatBegin(incoming, enemyViews);
        }

        if (_current == null) return;

        if (_current.UnreadCount == 0)
        {
            // 事件播完 + 已经退出战斗 = 彻底放手，HUD 切回探索提示
            if (!flow.Combat.Active) _current = null;
            return;
        }

        _timer -= deltaTime;
        if (_timer > 0f) return;

        IGameEvent evt;
        if (!_current.TryReadNext(out evt)) return;

        Apply(evt, _current, enemyViews);
        _timer = StepDelay;
    }

    /// <summary>换场景/重开时用。</summary>
    public void Reset()
    {
        _current = null;
        _handled = null;
        _timer = 0f;
        LastLine = null;
        PlayerHp = 0;
        PlayerMaxHp = 0;
        _enemies.Clear();
    }

    private void OnCombatBegin(CombatManager manager, IList<EnemyView> enemyViews)
    {
        CombatState st = manager.State;
        if (st == null) return;

        PlayerHp = st.Player.Hp;
        PlayerMaxHp = st.Player.MaxHp;

        // 快照：按 CombatState.Enemies 的次序建档（含之后会死的），
        // 于是"哪一行对应哪一只"在整个战斗期间是稳定的。
        _enemies.Clear();
        for (int i = 0; i < st.Enemies.Count; i++)
        {
            CombatantState e = st.Enemies[i];
            EnemyReadout readout = new EnemyReadout
            {
                Id = e.Id,
                Name = e.DisplayName,
                Hp = e.Hp,
                MaxHp = e.MaxHp,
            };
            _enemies.Add(readout);

            // 表现对象按 id 对齐（数量/顺序可能与列表不同：只给活着的建了视图）
            EnemyView view = FindView(enemyViews, e.Id);
            if (view != null) view.Bind(e.Hp, e.MaxHp);
        }

        LastLine = "战斗开始";
    }

    private void Apply(IGameEvent evt, CombatManager manager, IList<EnemyView> enemyViews)
    {
        CombatState st = manager.State;

        if (evt is CardPlayedEvent cp)
        {
            CardSpec spec = manager.GetSpec(cp.CardId);
            bool byPlayer = st != null && cp.SourceId == st.Player.Id;
            string who = byPlayer ? "你" : cp.SourceId;
            string suffix = string.IsNullOrEmpty(cp.TargetId) ? "" : " → " + NameOf(cp.TargetId);
            LastLine = who + " 打出「" + (spec != null ? spec.DisplayName : cp.CardId) + "」" + suffix;

            // 【出牌本身不配音效（S118）】一条 CardPlayedEvent 后面紧跟着的就是它造成的后果：
            // 攻击牌 → DamageDealt，防御牌 → BlockGained，抽牌牌 → CardsDrawn。
            // 出牌音和这些音是**同一瞬间**的两个声音，听感上就是"重复"。
            // 卡牌的反馈交给"它做了什么"，而不是"它被打了出去"。
            // sfx_card_play 资源仍保留在 SfxCatalog 里 —— 将来若要做"拖牌吸附"之类的
            // 纯手感反馈，那才是它该出现的地方。
            return;
        }

        if (evt is DamageDealtEvent dd)
        {
            bool targetIsPlayer = st != null && dd.TargetId == st.Player.Id;
            if (targetIsPlayer)
            {
                PlayerHp -= dd.Amount;
                if (PlayerHp < 0) PlayerHp = 0;
                LastLine = "你受到 " + dd.Amount + " 点伤害"
                           + (dd.BlockAbsorbed > 0 ? "（护甲挡了 " + dd.BlockAbsorbed + "）" : "");

                PlaySfx(SfxId.Hurt, 1f);
            }
            else
            {
                // 只扣"被打的那一只"的血 —— 这正是多敌时最容易错的地方
                EnemyReadout readout = FindReadout(dd.TargetId);
                if (readout != null)
                {
                    readout.Hp -= dd.Amount;
                    if (readout.Hp < 0) readout.Hp = 0;
                }

                EnemyView view = FindView(enemyViews, dd.TargetId);
                if (view != null) view.ApplyDamage(dd.Amount);

                LastLine = NameOf(dd.TargetId) + " 受到 " + dd.Amount + " 点伤害"
                           + (dd.BlockAbsorbed > 0 ? "（护甲挡了 " + dd.BlockAbsorbed + "）" : "");

                // 【一个容易听错的细节】伤害全被护甲吃掉时（Amount == 0），
                // 该响的是"铛"而不是"砰" —— 否则玩家会以为自己打空了。
                bool fullyBlocked = dd.Amount <= 0 && dd.BlockAbsorbed > 0;
                PlaySfx(fullyBlocked ? SfxId.Block : SfxId.Hit, fullyBlocked ? 0.55f : 0.9f);
            }
            return;
        }

        if (evt is BlockGainedEvent bg)
        {
            LastLine = NameOf(bg.TargetId) + " 获得 " + bg.Amount + " 点护甲";

            bool self = st != null && bg.TargetId == st.Player.Id;
            PlaySfx(SfxId.Block, self ? 0.8f : 0.4f);
            return;
        }

        if (evt is StatusAppliedEvent sa)
        {
            LastLine = NameOf(sa.TargetId) + " 被施加 " + sa.Status + " ×" + sa.Stacks;
            return;
        }

        if (evt is HealedEvent he)
        {
            if (st != null && he.TargetId == st.Player.Id) PlayerHp += he.Amount;
            LastLine = "回复 " + he.Amount + " 点生命";

            PlaySfx(SfxId.Heal, 0.7f);
            return;
        }

        if (evt is EnemyDiedEvent ed)
        {
            EnemyReadout readout = FindReadout(ed.CombatantId);
            if (readout != null && readout.Hp > 0) readout.Hp = 0;

            EnemyView view = FindView(enemyViews, ed.CombatantId);
            if (view != null) view.Die();     // 倒伏 + 淡出，而不是跟"挨了一拳"长得一样的闪白

            LastLine = NameOf(ed.CombatantId) + " 被击败";

            PlaySfx(SfxId.EnemyDie, 0.9f);
            return;
        }

        if (evt is CardsDrawnEvent cd)
        {
            // 一次抽 5 张只有一条事件 —— 播一声，不是五声
            PlaySfx(SfxId.Draw, 0.6f);
            return;
        }

        if (evt is CombatEndedEvent ce)
        {
            LastLine = ce.Outcome == CombatOutcome.Victory ? "★ 战斗胜利" : "✖ 战斗失败";

            PlaySfx(ce.Outcome == CombatOutcome.Victory ? SfxId.Victory : SfxId.Defeat, 1f);
            return;
        }

        if (evt is TurnStartedEvent ts)
        {
            LastLine = "第 " + ts.Turn + " 回合开始";
        }
    }

    // ————————————————————————————————————————————————
    // 按 id 找（视图 / 血量档）。找不到就安静跳过 —— 表现层不该因为
    // "多了一条自己不认识的 id" 就崩掉整个战斗回放。
    // ————————————————————————————————————————————————

    private EnemyReadout FindReadout(string combatantId)
    {
        if (string.IsNullOrEmpty(combatantId)) return null;
        for (int i = 0; i < _enemies.Count; i++)
        {
            if (_enemies[i].Id == combatantId) return _enemies[i];
        }
        return null;
    }

    private static EnemyView FindView(IList<EnemyView> views, string combatantId)
    {
        if (views == null || string.IsNullOrEmpty(combatantId)) return null;
        for (int i = 0; i < views.Count; i++)
        {
            // 注意用 Unity 的 != ：敌人被销毁后它是"假 null"，不会在这里炸
            if (views[i] != null && views[i].CombatantId == combatantId) return views[i];
        }
        return null;
    }

    /// <summary>把 id 翻成给人看的名字；查不到就原样返回 id。</summary>
    private string NameOf(string combatantId)
    {
        EnemyReadout readout = FindReadout(combatantId);
        if (readout != null) return readout.Name;
        return combatantId == "player" ? "你" : combatantId;
    }
}
