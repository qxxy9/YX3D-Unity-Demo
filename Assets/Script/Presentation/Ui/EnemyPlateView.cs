// L4 表现层 · 敌人名牌（屏幕空间，S27）
//
// 每只敌人头上挂一块：意图徽章 + 名字 + 血量数字 + 血条。
//
// 【为什么是屏幕空间，而不是像 S14 那样在世界里画两个 quad】
// 世界空间的条会随距离缩小 —— 玩家退后一步，"12 / 16" 就看不清了，而这恰好是要看的时候。
// 屏幕空间的名牌始终是同一个字号，位置靠每帧 `WorldToScreenPoint` 跟着立牌走。
// 代价是"敌人被墙挡住时名牌还在"，所以下面按相机可见性做了剔除。
//
// 【为什么血量取 Presenter 的读数，意图取 CombatState】
// 血量要与事件流水的播放顺序一致（最后一击要播完，S3 的教训）；
// 意图是"这回合会发生什么"，它只有一个真相来源：逻辑层的 EnemyIntentPreview。
// 两者不同步的那一帧（比如刚挨完打、下回合还没开始）显示的仍然是正确的组合。
//
// 【这块 UI 从 S51 起接管点击】牌的目标选择走 3D 射线（UiRoot 文件头解释过为什么），
// 名牌一旦可命中就会挡住那条射线。所以**接管之后必须自己转发**：
// 点名牌 = 选中这只敌人（EnemyPlateClick → CardBoardView.TryPickTargetFromUi）。
// 不转发的话，敌人头顶会多出一块"看得见、点不动"的死区 —— 比不能悬停更糟。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class EnemyPlateView : MonoBehaviour
{
    // 【S56】宽度只允许有一个定义来源 —— 见 EnemyPlateMath 的文件头。
    // 之前血条槽用 PlateW - 20、填充用 PlateW - 4，满血时戳出槽外 16 px。
    private const float PlateW = EnemyPlateMath.PlateW;
    private const float PlateH = 74f;

    /// <summary>名牌底边离立牌顶边的高度（像素）。0 会贴在一起，看起来像长在头上。</summary>
    private const float PlateLift = 12f;

    /// <summary>名牌离画布边缘至少留多少像素 —— 夹取时用。</summary>
    private const float SafeMargin = 12f;

    /// <summary>同一帧内一块牌最多被上抬几次（防死循环）。</summary>
    private const int MaxNudgePasses = 4;

    private static readonly Color AttackColor = new Color(0.72f, 0.24f, 0.20f);
    private static readonly Color DefendColor = new Color(0.24f, 0.45f, 0.68f);
    private static readonly Color DebuffColor = new Color(0.48f, 0.33f, 0.66f);
    private static readonly Color MixedColor = new Color(0.30f, 0.30f, 0.34f);

    /// <summary>整层的射线开关（S59）。选牌模态期间要关掉 —— 见 SetInteractive。</summary>
    private CanvasGroup _rootGroup;
    private bool _interactive = true;

    private GameFlow _flow;

    /// <summary>点名牌时要转发的目标选择入口（S51）。可能为 null —— 那时点击不做事。</summary>
    private CardBoardView _board;
    private CombatPresenter _presenter;
    private IList<EnemyView> _views;

    private RectTransform _root;
    private readonly Dictionary<string, Plate> _plates = new Dictionary<string, Plate>();
    private readonly List<string> _seen = new List<string>();

    // 每帧重算的两张临时表。做成字段而不是局部变量：这块 UI 每帧都跑，别给 GC 添活。
    private readonly List<Plate> _placed = new List<Plate>();
    private readonly List<Rect> _taken = new List<Rect>();

    // 缓存比较器：直接写 _placed.Sort(LeftToRight) 每次调用都会新建一个委托
    private static readonly System.Comparison<Plate> LeftToRightCmp = LeftToRight;

    private sealed class Plate
    {
        public GameObject Root;
        public RectTransform Rt;
        public Image Chip;
        public Image ChipIcon;
        public Text ChipText;
        public Text Name;
        public Text Hp;
        public RectTransform Fill;
        public StatusChipsView Status;
    }

    public static EnemyPlateView Create(Transform parent)
    {
        GameObject go = new GameObject("EnemyPlates", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        EnemyPlateView view = go.AddComponent<EnemyPlateView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow, CombatPresenter presenter, IList<EnemyView> views)
    {
        _flow = flow;
        _presenter = presenter;
        _views = views;
    }

    private void Build()
    {
        UiRoot.Ensure();

        _root = (RectTransform)transform;
        UiKit.Stretch(_root);
        // 整层接射线：状态 chip 要能悬停出说明（见文件头最后一段，
        // 代价是必须把点击转发给目标选择，否则名牌会变成死区）。
        _rootGroup = _root.gameObject.AddComponent<CanvasGroup>();
        _rootGroup.blocksRaycasts = true;
    }

    private void Update()
    {
        if (_flow == null || _presenter == null) return;

        CombatManager manager = _flow.Combat.Manager;
        if (!_presenter.InCombat || manager == null || manager.State == null)
        {
            HideAll();
            return;
        }

        CombatState state = manager.State;
        Camera cam = UiRoot.ActiveCamera();
        if (cam == null) { HideAll(); return; }

        IReadOnlyList<EnemyReadout> readouts = _presenter.Enemies;
        _seen.Clear();
        _placed.Clear();

        for (int i = 0; i < readouts.Count; i++)
        {
            EnemyReadout readout = readouts[i];
            if (readout.Dead) continue;

            EnemyView view = FindView(readout.Id);
            if (view == null) continue;

            Plate plate = GetOrCreate(readout.Id);
            if (plate == null) continue;

            if (!Place(plate, view, cam)) continue;

            _seen.Add(readout.Id);
            _placed.Add(plate);
            UpdatePlate(plate, readout, state);
        }

        // 全部落位之后再统一处理"谁压着谁" —— 边摆边处理的话，结果会和遍历顺序有关。
        ResolveOverlaps();

        // 不在列表里的一律关掉（敌人死亡 / 换了一场战斗）
        foreach (KeyValuePair<string, Plate> pair in _plates)
        {
            if (!_seen.Contains(pair.Key) && pair.Value.Root.activeSelf) pair.Value.Root.SetActive(false);
        }
    }

    // ————————————————————————————————————————————————

    /// <summary>把名牌摆到立牌头上。返回 false = 这一帧不该显示（在相机背后）。</summary>
    private bool Place(Plate plate, EnemyView view, Camera cam)
    {
        // 【为什么用视口坐标，而不是 WorldToScreenPoint + ScreenPointToLocalPointInRectangle】
        // 后者要求"屏幕像素"和"画布像素"是同一套坐标。真机上通常成立，
        // 但只要相机渲到 RenderTexture（出图、小地图、UI 抓帧）就会错位 ——
        // 实测：1920×1080 的 RT 配上另一套 GameView 尺寸，名牌整体偏到左下角。
        // 视口坐标是 0..1，与分辨率无关；再乘画布自己的 rect 就落在正确的锚点上。
        Vector3 vp = cam.WorldToViewportPoint(view.PlateAnchorWorld);
        if (vp.z <= 0.01f)
        {
            if (plate.Root.activeSelf) plate.Root.SetActive(false);
            return false;
        }

        float w = _root.rect.width;
        float h = _root.rect.height;

        Vector2 target = new Vector2((vp.x - 0.5f) * w, (vp.y - 0.5f) * h + PlateLift);
        plate.Rt.anchoredPosition = ClampIntoView(target, w, h);
        if (!plate.Root.activeSelf) plate.Root.SetActive(true);
        return true;
    }

    /// <summary>
    /// 把名牌拽回画面里（留 SafeMargin 的边），并顺手解决"两个敌人靠太近、牌子互相压住"。
    ///
    /// 【为什么非夹不可】"任何敌人的血条都不该看不到"这句话里，最容易被忽略的一种是
    /// **血条跑到屏幕外**：敌人很高（顶端超出画面上沿）、离得很近（脚在画面下沿之外），
    /// 或者排面被铺到画面两侧 —— 名牌是按世界坐标投影算的，投影结果可以是 -0.3 或 1.4。
    /// 不夹的话表现就是"某个敌人完全没有血条"，而逻辑层一切正常，排查方向全错。
    ///
    /// 【为什么"贴边"是可以接受的】战斗期间镜头锁定在排面焦点上，正常取景下不会触发夹取；
    /// 一旦触发说明取景已经偏了（就是 GameFlowHost.CheckEnemyFraming 报警的那种情况）。
    /// 这时把牌子拽到边上，至少玩家还能读到"那敌人还有多少血、下回合打多少"。
    /// 只隐藏"在相机背后"的那种 —— 那种连方向都定义不了，贴边反而误导。
    /// </summary>
    private Vector2 ClampIntoView(Vector2 pos, float w, float h)
    {
        float halfW = w * 0.5f;
        float halfH = h * 0.5f;

        // pivot 在底边中心 ⇒ 横向按牌宽的一半收，纵向只需让底边别低于下沿、顶边别高于上沿
        float minX = -halfW + SafeMargin + PlateW * 0.5f;
        float maxX = halfW - SafeMargin - PlateW * 0.5f;
        float minY = -halfH + SafeMargin;
        float maxY = halfH - SafeMargin - PlateH;

        // 画布比牌还小的极端情况：上下界会反过来，先归一化再夹，避免 Mathf.Clamp 返回 min
        if (maxX < minX) { float m = (minX + maxX) * 0.5f; minX = m; maxX = m; }
        if (maxY < minY) { float m = (minY + maxY) * 0.5f; minY = m; maxY = m; }

        pos.x = Mathf.Clamp(pos.x, minX, maxX);
        pos.y = Mathf.Clamp(pos.y, minY, maxY);
        return pos;
    }

    /// <summary>
    /// 让同一帧里的名牌互不遮挡。
    ///
    /// 【为什么必须有这一步】名牌是屏幕空间、固定 220×74。两只敌人靠得近（或者相机贴得近）时，
    /// 后画的会整块压住前一块 —— 玩家看到的是"某个敌人没有血条"，实际上只是被另一块盖住了。
    /// 这种错最难查：数据全对，只是画在了别人上面。
    ///
    /// 【规则】按屏幕 x 从左到右依次落位；与已落位的牌相交就整体**上抬**（牌高 + 6），
    /// 直到不相交或抬够 MaxNudgePasses 次。选"上抬"不选"左右推"：
    /// 敌人头顶以上是空的，而左右推会让牌子离开它对应的那只敌人，反而更容易看错归属。
    /// 抬完再夹一次 —— 否则从"被盖住"变成"顶出屏幕"，等于没改。
    /// </summary>
    private void ResolveOverlaps()
    {
        _placed.Sort(LeftToRightCmp);

        _taken.Clear();
        for (int i = 0; i < _placed.Count; i++)
        {
            Plate p = _placed[i];
            Rect r = RectOf(p);

            int pass = 0;
            while (pass++ < MaxNudgePasses && OverlapsAny(r))
            {
                Vector2 pos = p.Rt.anchoredPosition;
                pos.y += PlateH + 6f;
                p.Rt.anchoredPosition = ClampIntoView(pos, _root.rect.width, _root.rect.height);
                r = RectOf(p);
            }

            _taken.Add(r);
        }
    }

    private static int LeftToRight(Plate a, Plate b)
    {
        float ax = a.Rt.anchoredPosition.x;
        float bx = b.Rt.anchoredPosition.x;
        return ax < bx ? -1 : (ax > bx ? 1 : 0);
    }

    /// <summary>名牌在画布里的矩形（pivot 在底边中心）。</summary>
    private static Rect RectOf(Plate p)
    {
        Vector2 pos = p.Rt.anchoredPosition;
        return new Rect(pos.x - PlateW * 0.5f, pos.y, PlateW, PlateH);
    }

    private bool OverlapsAny(Rect r)
    {
        for (int i = 0; i < _taken.Count; i++)
        {
            if (_taken[i].Overlaps(r)) return true;
        }
        return false;
    }

    private void UpdatePlate(Plate plate, EnemyReadout readout, CombatState state)
    {
        CombatantState enemy = FindCombatant(state, readout.Id);

        // 【自身状态】和"意图"是两件不同的事：
        //   意图 = 它这回合要给你上什么（攻击 9 / 虚弱 2）
        //   自身 = 它自己现在身上有什么（荆棘 3 / 力量 2）
        // 少了后者，"打它为什么我自己掉血""它的伤害为什么变高"只能靠猜 ——
        // 而棘刺这类机制最需要被看见的恰恰是"打它会疼"这个前提。
        // 放在名字行（名字最多四五字，有余量），血条数字保持干净可读。
        plate.Name.text = readout.Name;

        // 状态（荆棘 / 力量 / 虚弱 / 易伤 …）改由 chip 行显示（S51）：
        // 以前只有「荆棘 3 · 力量 2」两项拼在名字后面，虚弱/易伤/加固完全看不见。
        if (plate.Status != null) plate.Status.Refresh(enemy);

        plate.Hp.text = readout.Hp + " / " + readout.MaxHp;

        float ratio = readout.MaxHp > 0 ? Mathf.Clamp01((float)readout.Hp / readout.MaxHp) : 0f;
        // 【S56 修】原来写 (PlateW - 4f) * ratio = 216 * ratio，而槽只有 200 宽。
        plate.Fill.sizeDelta = new Vector2(EnemyPlateMath.FillWidth(ratio), 6f);

        // ——— 意图 ———
        EnemyIntent intent = enemy != null ? state.PreviewIntent(enemy, _flow.Library) : EnemyIntent.None;

        if (!intent.Exists)
        {
            if (plate.Chip.gameObject.activeSelf) plate.Chip.gameObject.SetActive(false);
            return;
        }

        string iconKey, shortText, fullText;
        Color color;
        Describe(intent, out iconKey, out shortText, out fullText, out color);

        Sprite icon = StatusIconLibrary.ForIntent(iconKey);
        string text = icon != null ? shortText : fullText;

        if (!plate.Chip.gameObject.activeSelf) plate.Chip.gameObject.SetActive(true);

        plate.Chip.color = color;
        plate.ChipText.text = text;

        if (plate.ChipIcon != null)
        {
            plate.ChipIcon.enabled = icon != null;
            if (icon != null) plate.ChipIcon.sprite = icon;
        }

        // 有图标时给文字左侧让出 21px（图标 20 + 3 边距）
        RectTransform chipTextRt = plate.ChipText.rectTransform;
        chipTextRt.offsetMin = new Vector2(icon != null ? 21f : 2f, 0f);
        chipTextRt.offsetMax = new Vector2(-2f, 0f);

        float chipW = Mathf.Clamp(24f + text.Length * 14f + (icon != null ? 18f : 0f), 76f, 210f);
        plate.Chip.rectTransform.sizeDelta = new Vector2(chipW, 26f);
        plate.Chip.rectTransform.anchoredPosition = new Vector2((PlateW - chipW) * 0.5f, 0f);
    }

    /// <summary>
    /// 意图文案。多段伤害写成 "2×3"（每段已含力量）；同时有攻/防/减益时用 · 连起来。
    /// 颜色按"最该被注意的那一项"给：会掉血 → 红；只加甲 → 蓝；只挂状态 → 紫。
    /// </summary>
    /// <summary>
    /// 意图文案。输出**两份**：
    ///   shortText —— 有图标时用（"9" / "2×3" / "9 · 虚弱 2"），省掉"攻击/防御"四个字
    ///   fullText  —— 图标缺失时用（"攻击 9"），保证任何情况下都读得懂
    /// 图标 key 按"最该被注意的那一项"取：会掉血 → attack；只加甲 → defend；只挂状态 → debuff。
    /// </summary>
    private static void Describe(EnemyIntent intent, out string iconKey,
                                 out string shortText, out string fullText, out Color color)
    {
        iconKey = intent.IsAttack ? "attack" : (intent.IsDefend ? "defend" : "debuff");

        List<string> shortParts = new List<string>(3);
        List<string> fullParts = new List<string>(3);

        if (intent.Damage > 0)
        {
            string dmg = intent.Hits > 1
                ? intent.Hits + " × " + (intent.Damage / intent.Hits)
                : intent.Damage.ToString();
            shortParts.Add(dmg);
            fullParts.Add("攻击 " + dmg);
        }

        if (intent.Block > 0)
        {
            shortParts.Add(intent.Block.ToString());
            fullParts.Add("防御 " + intent.Block);
        }

        for (int i = 0; i < intent.Debuffs.Count; i++)
        {
            string debuff = StatusName(intent.Debuffs[i].Kind) + " " + intent.Debuffs[i].Stacks;
            shortParts.Add(debuff);
            fullParts.Add(debuff);
        }

        shortText = string.Join(" · ", shortParts.ToArray());
        fullText = string.Join(" · ", fullParts.ToArray());

        if (intent.IsAttack) color = intent.IsDefend || intent.HasDebuff ? MixedColor : AttackColor;
        else if (intent.IsDefend) color = DefendColor;
        else color = DebuffColor;
    }

    /// <summary>
    /// 状态显示名。**查状态表，不在界面层维护第二份**。
    ///
    /// 【S52 收口】这里原先有一份 switch，default 返回 kind.ToString() ——
    /// 加新状态时若忘了补这一行，意图里就会冒出 `Fortify` 这种英文枚举名。
    /// 而状态表（StatusCatalog）是唯一权威：它有项就有名，没项会当场抛异常
    /// （不是静默显示英文），所以漏项在开发期就暴露。
    /// </summary>
    private static string StatusName(StatusKind kind)
    {
        return StatusCatalog.NameOf(kind);
    }

    // ————————————————————————————————————————————————

    private Plate GetOrCreate(string id)
    {
        Plate plate;
        if (_plates.TryGetValue(id, out plate)) return plate;

        GameObject root = UiKit.Rect("Plate " + id, _root).gameObject;
        RectTransform rt = (RectTransform)root.transform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(PlateW, PlateH);

        plate = new Plate { Root = root, Rt = rt };

        // 底衬：让白字在亮地面上也读得出来
        Image bg = UiKit.Panel("Bg", rt, 10, new Color(0.05f, 0.05f, 0.07f, 0.72f));
        UiKit.Place(bg.rectTransform, 0f, 20f, PlateW, 54f);
        UiKit.Edge("Edge", bg.transform, 10, 2, new Color(1f, 1f, 1f, 0.10f));

        plate.Chip = UiKit.Panel("Intent", rt, 8, AttackColor);
        UiKit.Anchor(plate.Chip.rectTransform, 0f, 1f, new Vector2((PlateW - 76f) * 0.5f, 0f), new Vector2(76f, 26f));
        UiKit.Edge("Edge", plate.Chip.transform, 8, 2, new Color(1f, 1f, 1f, 0.22f));

        // 意图图标（S51）：形状 = 攻击/防御/减益，文字只剩数值
        Image chipIcon = UiKit.Rect("Icon", plate.Chip.transform).gameObject.AddComponent<Image>();
        chipIcon.preserveAspect = true;
        chipIcon.raycastTarget = false;
        UiKit.Anchor(chipIcon.rectTransform, 0f, 0.5f, new Vector2(3f, 0f), new Vector2(20f, 20f));
        plate.ChipIcon = chipIcon;

        plate.ChipText = UiKit.Label("Text", plate.Chip.transform, 15, FontStyle.Bold,
                                     TextAnchor.MiddleCenter, Color.white);
        UiKit.Stretch(plate.ChipText.rectTransform);

        plate.Name = UiKit.Label("Name", rt, 14, FontStyle.Bold, TextAnchor.UpperLeft,
                                 new Color(0.95f, 0.93f, 0.88f));
        UiKit.Place(plate.Name.rectTransform, 10f, 24f, 120f, 20f);

        plate.Hp = UiKit.Label("Hp", rt, 14, FontStyle.Bold, TextAnchor.UpperRight,
                               new Color(0.92f, 0.88f, 0.84f));
        UiKit.Place(plate.Hp.rectTransform, 110f, 24f, 100f, 20f);

        Image track = UiKit.Panel("Track", rt, 4, new Color(0.14f, 0.14f, 0.17f, 0.95f));
        UiKit.Place(track.rectTransform, EnemyPlateMath.TrackInset, 46f, EnemyPlateMath.TrackW, 8f);

        Image fill = UiKit.Panel("Fill", track.transform, 3, new Color(0.80f, 0.28f, 0.24f));
        RectTransform fillRt = fill.rectTransform;
        fillRt.anchorMin = new Vector2(0f, 0.5f);
        fillRt.anchorMax = new Vector2(0f, 0.5f);
        fillRt.pivot = new Vector2(0f, 0.5f);
        fillRt.anchoredPosition = new Vector2(2f, 0f);
        fillRt.sizeDelta = new Vector2(EnemyPlateMath.FillWidth(1f), 6f);
        plate.Fill = fillRt;

        // ——— 状态 chip 行（S51）：挂在牌**下方**，紧贴牌底 ———
        // 为什么不放进牌里：牌内 56 px 已被 意图 / 名字 / 血条 占满，硬塞会挤成一团。
        // 牌下方是敌人立绘顶部，chip 用半透明深底压上去仍然清楚。
        GameObject statusAnchor = new GameObject("StatusAnchor", typeof(RectTransform));
        statusAnchor.transform.SetParent(rt, false);
        RectTransform statusRt = (RectTransform)statusAnchor.transform;
        statusRt.anchorMin = new Vector2(0f, 0f);
        statusRt.anchorMax = new Vector2(0f, 0f);
        statusRt.pivot = new Vector2(0f, 1f);
        statusRt.anchoredPosition = new Vector2(10f, -4f);
        statusRt.sizeDelta = new Vector2(PlateW - 20f, 22f);

        // interactive = true：状态 chip 可悬停出说明（名牌整体已可命中，见文件头）
        plate.Status = StatusChipsView.Create(statusRt, PlateW - 20f, true, false);

        // 点击转发：点名牌（含 chip）等于选中这只敌人
        EnemyPlateClick click = root.AddComponent<EnemyPlateClick>();
        click.Plates = this;
        click.CombatantId = id;

        _plates[id] = plate;
        return plate;
    }

    /// <summary>
    /// 开关整层的射线（S59）。
    ///
    /// 【为什么需要】名牌为了状态 chip 能悬停，是可命中的（blocksRaycasts = true）。
    /// 而它盖在屏幕中部 —— 选牌时玩家要点手牌，名牌如果压在手牌上方就会把点击吃掉。
    /// 选牌期间关掉它，既提不到"点不中牌"，也不会误触目标选择（那时根本不该选敌人）。
    /// </summary>
    public void SetInteractive(bool value)
    {
        if (_interactive == value) return;

        _interactive = value;
        if (_rootGroup != null) _rootGroup.blocksRaycasts = value;
    }

    /// <summary>由宿主接线：点名牌时把选中转发给牌桌。</summary>
    public void SetBoard(CardBoardView board) { _board = board; }

    internal void OnPlateClicked(string combatantId)
    {
        if (_board != null) _board.TryPickTargetFromUi(combatantId);
    }

    private void HideAll()
    {
        foreach (KeyValuePair<string, Plate> pair in _plates)
        {
            if (pair.Value.Root.activeSelf) pair.Value.Root.SetActive(false);
        }
    }

    private EnemyView FindView(string id)
    {
        if (_views == null) return null;
        for (int i = 0; i < _views.Count; i++)
        {
            if (_views[i] != null && _views[i].CombatantId == id) return _views[i];
        }
        return null;
    }

    private static CombatantState FindCombatant(CombatState state, string id)
    {
        for (int i = 0; i < state.Enemies.Count; i++)
        {
            if (state.Enemies[i].Id == id) return state.Enemies[i];
        }
        return null;
    }
}

/// <summary>
/// 敌人名牌的点击转发。
/// 【为什么单独成文件外的组件】uGUI 的事件接口必须挂在**那个 GameObject** 上，
/// 而名牌是运行时按需创建的 —— 只能在创建时 AddComponent。
/// </summary>
public sealed class EnemyPlateClick : MonoBehaviour, IPointerClickHandler
{
    public EnemyPlateView Plates;
    public string CombatantId;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (Plates != null) Plates.OnPlateClicked(CombatantId);
    }
}
