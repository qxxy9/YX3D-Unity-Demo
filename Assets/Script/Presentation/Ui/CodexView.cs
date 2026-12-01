// L4 表现层 · 图鉴（S104，S105 重排为"按角色分栏"）
//
// 【为什么按角色分栏，而不是把所有人的牌混成一页】
// 图鉴要回答的第一个问题是"**这张牌是谁的**"。混排的话，玩家看到「盾击」和「清空弹匣」
// 并列，只能从文案里猜哪些是他这局能拿的。分栏之后，页签本身就是答案：
// 守誓者 / 拾荒者 / 通用 / 遗物。
//
// 【为什么格子里必须有"效果"，不能只放图】
// 第一版只画了卡图 + 名字，一格里的信息只有"它叫什么" —— 玩家点开才知道它干什么，
// 那图鉴就退化成一张壁纸。现在每格是"图 + 费用 + 名字 + 一行效果"，扫一眼就能比较两张牌。
// 这一行的文字来自 `CardText.OneLine`（和卡面详情同源），不另写一套描述。
//
// 【为什么是分页而不是滚动】
// 条目数是固定的（每栏最多 26 张、一页 12 格），翻页按钮比 ScrollRect 可靠得多：
// 不用处理内容尺寸、遮罩、拖拽惯性与"拖动时不该触发点击"的冲突。
//
// 【为什么只列本体，不列升级版】
// 升级版是同一张牌的另一个形态，单独占格会让条目翻倍。升级后的数值写在详情里（"升级后：…"）。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Yx3d.Content;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class CodexView : MonoBehaviour
{
    // 5 列 × 2 行 = 10 项/页。
    //
    // 【为什么是卡面尺寸，不是"图 + 说明"的自绘格子】图鉴里看到的必须和**手牌 / 牌库里看到的是同一张牌**。
    // 自绘格子只能表达"图 + 一行摘要"，而卡面本身就带着费用、类型色条、完整效果 —— 信息更全，
    // 而且玩家不用在两套视觉之间来回翻译"这张牌长什么样"。
    private const int Columns = 5;
    private const int Rows = 2;
    private const int PageSize = Columns * Rows;

    private const float CellW = CardView.Width;    // 190
    private const float CellH = CardView.Height;   // 264
    private const float CellGapX = 20f;
    private const float CellGapY = 20f;

    private const float TabW = 152f;
    private const float TabGap = 8f;

    private sealed class Entry
    {
        public string Id;
        public string Name;
        public string Detail;
        public string OneLine;
        public string Meta;        // "攻击 · 1 费" / "诅咒遗物 · 只能从事件获得"
        public int Cost = -1;      // -1 = 遗物（没有费用）
        public Sprite Art;

        /// <summary>卡牌的 spec（图鉴要用 CardView 渲染它；遗物为 null）。</summary>
        public CardSpec Spec;

        /// <summary>
        /// 没有图标时那个占位块的底色。
        /// 【为什么要这个字段】原先占位块是写死的灰色 —— 而状态条目全都没有图标，
        /// 于是 7 个状态会显示成 7 个灰方块，看起来像"资源缺失"而不是"这是一个减益"。
        /// 默认值就是原来那个灰，所以遗物缺图时的表现完全不变。
        /// </summary>
        public Color Tint = new Color(0.22f, 0.22f, 0.24f);

        /// <summary>占位块正中间的一个字（状态用首字当临时图标）。空 = 不画。</summary>
        public string Sigil;
    }

    private sealed class Section
    {
        public string Label;
        public Color Accent;
        public List<Entry> Entries = new List<Entry>();
    }

    public System.Action Closed;

    private List<Section> _sections;
    private int _section;
    private int _page;
    private int _selected = -1;

    private RectTransform _grid;
    private Text _pageText;
    private Text _detailTitle;
    private Text _detailBody;
    private Button _prev;
    private Button _next;
    private readonly List<Image> _tabBgs = new List<Image>();
    private readonly List<Text> _tabLabels = new List<Text>();

    private readonly List<GameObject> _cells = new List<GameObject>();

    public static CodexView Create(Transform parent)
    {
        GameObject go = new GameObject("Codex", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        CodexView view = go.AddComponent<CodexView>();
        view.Build();
        return view;
    }

    public void Open()
    {
        _section = 0;
        _page = 0;
        _selected = -1;

        Rebuild();
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    public bool IsOpen { get { return gameObject.activeSelf; } }

    /// <summary>
    /// Esc 也能关（S107）。
    ///
    /// 【为什么要它】只靠一个按钮关一页全屏界面，玩家一旦没找到按钮就等于"卡住了"。
    /// 而 Esc 是这个动作在玩家脑子里的默认键 —— 成本一行，兜底效果最大。
    /// </summary>
    private void Update()
    {
        if (!gameObject.activeSelf) return;
        if (Input.GetKeyDown(KeyCode.Escape)) OnClose();
    }

    // ———————————————————————————————————————————————— 构建

    private void Build()
    {
        UiRoot.Ensure();

        _sections = BuildSections();

        RectTransform root = (RectTransform)transform;
        UiKit.Stretch(root);

        // 唯一吃射线的满屏层：挡住底下的开始界面。
        Image scrim = UiKit.Panel("Scrim", root, 0, new Color(0.02f, 0.021f, 0.028f, 0.96f));
        UiKit.Stretch(scrim.rectTransform);
        scrim.raycastTarget = true;

        Text title = UiKit.Label("Title", root, 32, FontStyle.Bold, TextAnchor.MiddleCenter,
                                 new Color(0.96f, 0.93f, 0.84f));
        UiKit.Anchor(title.rectTransform, 0.5f, 0.5f, new Vector2(0f, 452f), new Vector2(800f, 48f));
        title.text = "图鉴";

        // ——— 页签（数据驱动：几栏就有几个）———
        RectTransform tabRow = UiKit.Rect("Tabs", root);
        UiKit.Anchor(tabRow, 0.5f, 0.5f, new Vector2(0f, 400f),
                     new Vector2(_sections.Count * TabW + (_sections.Count - 1) * TabGap, 46f));

        for (int i = 0; i < _sections.Count; i++)
        {
            int captured = i;
            float x = i * (TabW + TabGap);

            RectTransform rt = UiKit.Rect("Tab_" + _sections[i].Label, tabRow);
            UiKit.Anchor(rt, 0f, 1f, new Vector2(x, 0f), new Vector2(TabW, 46f));

            Image bg = UiKit.Panel("Bg", rt, 8, new Color(0.14f, 0.15f, 0.18f));
            UiKit.Stretch(bg.rectTransform);
            bg.raycastTarget = true;

            Button button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(delegate { SelectSection(captured); });

            Text label = UiKit.Label("Label", rt, 16, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            UiKit.Stretch(label.rectTransform);
            label.text = _sections[i].Label;

            _tabBgs.Add(bg);
            _tabLabels.Add(label);
        }

        // ——— 网格 ———
        _grid = UiKit.Rect("Grid", root);
        UiKit.Anchor(_grid, 0.5f, 0.5f, new Vector2(0f, 60f),
                     new Vector2(Columns * CellW + (Columns - 1) * CellGapX,
                                 Rows * CellH + (Rows - 1) * CellGapY));

        // ——— 详情条 ———
        Image detailBg = UiKit.Panel("DetailBg", root, 12, new Color(0.07f, 0.072f, 0.085f, 1f));
        UiKit.Anchor(detailBg.rectTransform, 0.5f, 0.5f, new Vector2(0f, -390f), new Vector2(1420f, 130f));
        detailBg.raycastTarget = false;

        _detailTitle = UiKit.Label("DetailTitle", detailBg.transform, 18, FontStyle.Bold,
                                   TextAnchor.UpperLeft, new Color(0.95f, 0.90f, 0.76f));
        UiKit.Anchor(_detailTitle.rectTransform, 0f, 1f, new Vector2(26f, -16f), new Vector2(1360f, 26f));

        _detailBody = UiKit.Label("DetailBody", detailBg.transform, 14, FontStyle.Normal,
                                  TextAnchor.UpperLeft, new Color(0.76f, 0.77f, 0.80f));
        UiKit.Anchor(_detailBody.rectTransform, 0f, 1f, new Vector2(26f, -48f), new Vector2(1360f, 70f));
        _detailBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        _detailBody.verticalOverflow = VerticalWrapMode.Truncate;
        _detailBody.lineSpacing = 1.15f;

        // ——— 翻页 / 关闭 ———
        _prev = MakeTextButton("Prev", root, "‹", new Vector2(-150f, -272f), new Vector2(56f, 44f), PagePrev);
        _next = MakeTextButton("Next", root, "›", new Vector2(150f, -272f), new Vector2(56f, 44f), PageNext);

        _pageText = UiKit.Label("PageText", root, 14, FontStyle.Normal, TextAnchor.MiddleCenter,
                                new Color(0.62f, 0.63f, 0.68f));
        UiKit.Anchor(_pageText.rectTransform, 0.5f, 0.5f, new Vector2(0f, -272f), new Vector2(240f, 24f));

        // 【为什么在右上角】原来放在屏幕底部中间（-502），用户反馈"没找到退出键"——
        // 那个位置太贴边，而且是整页唯一一个不按常理摆的功能键。
        // 右上角是"关掉这一页"的通用位置，和标题同一水平线，一眼就能看见。
        // 另外还支持 Esc（见 Update）—— 两处都能关，不依赖玩家先找按钮。
        MakeTextButton("Close", root, "× 关闭", new Vector2(-52f, -40f), new Vector2(136f, 46f), OnClose,
                       new Color(0.20f, 0.22f, 0.26f), 1f, 1f);

        gameObject.SetActive(false);
    }

    /// <summary>
    /// 一个"文字按钮"。返回的是挂在**外层矩形**上的 Button，底图 Image 在**子物体「Bg」**上 ——
    /// 所以想改颜色请用 tint 参数，**不要**对 Button 取 GetComponent&lt;Image&gt;()（那是 null）。
    /// 2026-11-23 就是在这里炸的。
    /// </summary>
    private Button MakeTextButton(string name, Transform parent, string label, Vector2 pos, Vector2 size,
                                  UnityEngine.Events.UnityAction onClick, Color? tint = null,
                                  float anchorX = 0.5f, float anchorY = 0.5f)
    {
        RectTransform rt = UiKit.Rect(name, parent);
        UiKit.Anchor(rt, anchorX, anchorY, pos, size);

        Image bg = UiKit.Panel("Bg", rt, 8, tint.HasValue ? tint.Value : new Color(0.16f, 0.17f, 0.21f));
        UiKit.Stretch(bg.rectTransform);
        bg.raycastTarget = true;

        Button button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;
        button.onClick.AddListener(onClick);

        Text text = UiKit.Label("Label", rt, 17, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        UiKit.Stretch(text.rectTransform);
        text.text = label;

        return button;
    }

    // ———————————————————————————————————————————————— 状态

    private Section Current { get { return _sections[_section]; } }

    private int PageCount
    {
        get
        {
            int n = Current.Entries.Count;
            int pages = (n + PageSize - 1) / PageSize;
            return pages < 1 ? 1 : pages;
        }
    }

    private void SelectSection(int index)
    {
        if (_section == index) return;

        _section = index;
        _page = 0;
        _selected = -1;
        Rebuild();
    }

    private void PagePrev()
    {
        if (_page <= 0) return;
        _page--;
        _selected = -1;
        Rebuild();
    }

    private void PageNext()
    {
        if (_page >= PageCount - 1) return;
        _page++;
        _selected = -1;
        Rebuild();
    }

    private void OnClose()
    {
        Close();
        if (Closed != null) Closed();
    }

    // ———————————————————————————————————————————————— 重建

    private void Rebuild()
    {
        for (int i = 0; i < _cells.Count; i++)
        {
            if (_cells[i] != null) Destroy(_cells[i]);
        }
        _cells.Clear();

        Section section = Current;
        int start = _page * PageSize;

        for (int i = 0; i < PageSize; i++)
        {
            int index = start + i;
            if (index >= section.Entries.Count) break;

            int col = i % Columns;
            int row = i / Columns;

            // CardView 的锚点是"底边中心"（anchor/pivot 都是 (0.5, 0)），
            // 所以这里算的是**底边**位置：行 0 的底边在最上面一行的下沿。
            float halfGrid = (Columns * CellW + (Columns - 1) * CellGapX) * 0.5f;
            float x = col * (CellW + CellGapX) - halfGrid + CellW * 0.5f;
            // 网格高 - 卡高 = 第一行卡底边相对父中心的 y；再按行往下挪。
            // 父 _grid 的锚点在**中心**，而 CardView 的锚点在**底边**（(0.5,0)），
            // 所以 anchoredPosition.y 要加上"父底边到父中心"的那半个高度 —— 下面一并折算进去了。
            float gridH = Rows * CellH + (Rows - 1) * CellGapY;
            float y = gridH - CellH - row * (CellH + CellGapY);   // 相对父底边

            BuildCell(section.Entries[index], index, new Vector2(x, y));
        }

        // 页签高亮：当前栏用它自己的主色，其余保持深灰
        for (int k = 0; k < _tabBgs.Count; k++)
        {
            bool active = k == _section;
            Color accent = _sections[k].Accent;

            _tabBgs[k].color = active
                ? new Color(accent.r * 0.55f, accent.g * 0.55f, accent.b * 0.55f, 1f)
                : new Color(0.14f, 0.15f, 0.18f);

            _tabLabels[k].color = active ? new Color(0.98f, 0.95f, 0.86f) : new Color(0.62f, 0.64f, 0.70f);
        }

        _pageText.text = PageCount > 1 ? (_page + 1) + " / " + PageCount : "";
        _prev.gameObject.SetActive(PageCount > 1);
        _next.gameObject.SetActive(PageCount > 1);

        if (_selected >= 0 && _selected < section.Entries.Count)
        {
            Entry e = section.Entries[_selected];
            _detailTitle.text = e.Name + "　<color=#8A8F99>· " + e.Meta + "</color>";
            _detailBody.text = e.Detail;
        }
        else
        {
            _detailTitle.text = section.Label + "　<color=#8A8F99>共 " + section.Entries.Count + " 项</color>";
            _detailBody.text = "点一张牌，看完整效果与升级后的数值；牌面就是牌库里那一张。";
        }
    }

    private void BuildCell(Entry e, int index, Vector2 bottomCenter)
    {
        // ——— 卡牌：直接复用战斗里那张卡面 ———
        //
        // 【为什么不再自绘】第一版是"图 + 费用 + 一行摘要"，看着像卡片但其实不是卡 ——
        // 玩家要看的是"这张牌拿在手里是什么样"。CardView 已经把这套东西做好了（费用角、
        // 类型色条、效果文本、升级标记），另画一套只会让两处慢慢长得不一样。
        //
        // 【为什么不接 Drag 回调】图鉴是只读的：能拖起来的牌会让人以为能打出去。
        if (e.Spec != null)
        {
            Sprite art = e.Art;
            if (art == null) art = Resources.Load<Sprite>("Cards/card_art_default");

            CardInstance inst = new CardInstance(900000 + index, e.Id);
            CardView view = CardView.Create(_grid, inst, e.Spec, art);

            int captured = index;
            view.Clicked = delegate { SelectEntry(captured); };

            view.SetTarget(bottomCenter, 0f, 0f, 1f);
            view.SnapToTarget();

            _cells.Add(view.gameObject);
            return;
        }

        // ——— 遗物：没有卡面，用同样尺寸的一块"牌"来放图标 ———
        //
        // 【为什么尺寸要和卡牌一致】一栏一栏翻的时候，格子忽大忽小最难读。
        // 遗物不是卡，但它在图鉴里占的**位置**应该是同一格。
        RectTransform cell = UiKit.Rect("Cell_" + e.Id, _grid);
        UiKit.Anchor(cell, 0.5f, 0f, bottomCenter, new Vector2(CellW, CellH));

        Image bg = UiKit.Panel("Bg", cell, 12,
                               index == _selected
                                   ? new Color(0.32f, 0.28f, 0.18f)
                                   : new Color(0.13f, 0.135f, 0.155f));
        UiKit.Stretch(bg.rectTransform);
        bg.raycastTarget = true;

        Button button = cell.gameObject.AddComponent<Button>();
        button.targetGraphic = bg;
        int capturedRelic = index;
        button.onClick.AddListener(delegate { SelectEntry(capturedRelic); });

        RectTransform artRt = UiKit.Rect("Art", cell);
        UiKit.Anchor(artRt, 0.5f, 1f, new Vector2(0f, -22f), new Vector2(CellW - 28f, 150f));

        if (e.Art != null)
        {
            Image art = artRt.gameObject.AddComponent<Image>();
            art.sprite = e.Art;
            art.preserveAspect = true;
            art.raycastTarget = false;
        }
        else
        {
            // 没有图标：用条目自带的颜色画占位块。
            // 状态条目给的是增益/减益色 + 一个首字，所以它看起来像"一个图标"，
            // 而不是"这里缺了张图"。
            Image missing = UiKit.Panel("Missing", artRt, 8, e.Tint);
            UiKit.Stretch(missing.rectTransform);
            missing.raycastTarget = false;

            if (!string.IsNullOrEmpty(e.Sigil))
            {
                Text sigil = UiKit.Label("Sigil", artRt, 46, FontStyle.Bold, TextAnchor.MiddleCenter,
                                         new Color(0.96f, 0.94f, 0.88f, 0.92f));
                UiKit.Stretch(sigil.rectTransform);
                sigil.raycastTarget = false;
                sigil.text = e.Sigil;
            }
        }

        Text name = UiKit.Label("Name", cell, 15, FontStyle.Bold, TextAnchor.MiddleCenter,
                                new Color(0.93f, 0.90f, 0.80f));
        UiKit.Anchor(name.rectTransform, 0.5f, 1f, new Vector2(0f, -182f), new Vector2(CellW - 16f, 24f));
        name.text = e.Name;

        Text line = UiKit.Label("Line", cell, 11, FontStyle.Normal, TextAnchor.UpperLeft,
                                new Color(0.64f, 0.66f, 0.72f));
        UiKit.Anchor(line.rectTransform, 0.5f, 1f, new Vector2(0f, -208f), new Vector2(CellW - 22f, 46f));
        line.horizontalOverflow = HorizontalWrapMode.Wrap;
        line.verticalOverflow = VerticalWrapMode.Truncate;
        line.lineSpacing = 1.1f;
        line.text = e.OneLine;

        _cells.Add(cell.gameObject);
    }

    /// <summary>点某一项：记住它并刷新详情（**不重建整个网格**，避免卡面重建导致闪烁）。</summary>
    private void SelectEntry(int index)
    {
        _selected = index;

        Section section = Current;
        if (index < 0 || index >= section.Entries.Count) return;

        Entry e = section.Entries[index];
        _detailTitle.text = e.Name + "　<color=#8A8F99>· " + e.Meta + "</color>";
        _detailBody.text = e.Detail;
    }

    // ———————————————————————————————————————————————— 数据

    private static List<Section> BuildSections()
    {
        ICardLibrary lib = PrototypeContent.BuildLibrary();
        IRelicCatalog relics = PrototypeContent.BuildRelics();
        List<CharacterSpec> heroes = PrototypeContent.BuildCharacters();

        List<Section> sections = new List<Section>();

        // 每个角色一栏 —— 顺序跟着角色表走，加角色就自动多一栏。
        for (int i = 0; i < heroes.Count; i++)
        {
            CharacterSpec hero = heroes[i];

            Section s = new Section();
            s.Label = hero.DisplayName;
            s.Accent = ParseColor(hero.AccentHex, new Color(0.78f, 0.72f, 0.56f));

            for (int k = 0; k < hero.CardPool.Count; k++)
            {
                Entry e = MakeCardEntry(lib, hero.CardPool[k]);
                if (e != null) s.Entries.Add(e);
            }

            sections.Add(s);
        }

        // 通用：起手牌 + 事件牌（两个角色共用、或者只在事件里出现）
        Section common = new Section();
        common.Label = "通用";
        common.Accent = new Color(0.62f, 0.64f, 0.70f);

        string[] commonIds =
        {
            CardIds.Strike, CardIds.Bash, CardIds.Defend, CardIds.Discover,
            CardIds.Rest, CardIds.Upgrade, CardIds.OpenChest,
            CardIds.BuyChest, CardIds.LeaveChest, CardIds.Scavenge, CardIds.SkipReward,
        };
        for (int i = 0; i < commonIds.Length; i++)
        {
            Entry e = MakeCardEntry(lib, commonIds[i]);
            if (e != null) common.Entries.Add(e);
        }
        sections.Add(common);

        // 遗物：全局池，不分角色（谁都能捡到）
        Section relicSection = new Section();
        relicSection.Label = "遗物";
        relicSection.Accent = new Color(0.72f, 0.60f, 0.32f);

        foreach (RelicSpec spec in relics.All)
        {
            if (spec == null) continue;

            Entry e = new Entry();
            e.Id = spec.Id;
            e.Name = spec.DisplayName;
            e.Meta = spec.Droppable ? "遗物" : "诅咒遗物 · 只能从事件获得";
            e.Detail = spec.Description;
            e.OneLine = spec.Description;
            e.Art = Resources.Load<Sprite>(RelicBarView.RelicIconPath + spec.Id);
            e.Cost = -1;

            relicSection.Entries.Add(e);
        }
        sections.Add(relicSection);

        // ——— 状态（S126）———
        //
        // 【为什么需要这一页】战斗里状态 chip 有悬停说明（StatusChipsView），
        // 但图鉴才是"我不在战斗里、想把规则看清楚"的地方。
        // 玩家翻图鉴发现"易伤 / 虚弱 / 锐气"没有解释 —— 那不是文案缺失，
        // 是这一页根本不存在。
        //
        // 【为什么不能在这里写死状态列表】StatusCatalog 的注释明确说过：
        // "加一种状态 = 改枚举 + 加表项"，它自己会用断言保证两处一致。
        // 图鉴如果另抄一份清单，就会出现"表里有、图鉴没有"的漂移 ——
        // 和之前脚底路径那个 bug 是同一种病（副本与真源各写一遍）。
        // 所以这里只遍历表，一个状态名都不写。
        Section statusSection = new Section();
        statusSection.Label = "状态";
        statusSection.Accent = new Color(0.56f, 0.62f, 0.76f);

        for (int k = 0; k < StatusCatalog.Count; k++)
        {
            StatusKind kind = (StatusKind)k;
            StatusSpec spec;
            if (!StatusCatalog.TryGet(kind, out spec) || spec == null) continue;

            Entry e = new Entry();
            e.Id = "status_" + kind;
            e.Name = spec.DisplayName;
            e.Meta = spec.IsDebuff ? "减益状态" : "增益状态";
            e.Detail = spec.Description;
            e.OneLine = spec.Description;
            e.Cost = -1;

            // 和战斗里状态 chip 用同一套配色（见 StatusChipsView），
            // 玩家在战斗里认识的"红色=减益 / 绿色=增益"在这里能直接对上。
            e.Tint = spec.IsDebuff
                ? new Color(0.42f, 0.16f, 0.22f, 0.95f)
                : new Color(0.14f, 0.32f, 0.26f, 0.95f);

            // 首字当临时图标：没有美术也能一眼分辨。
            e.Sigil = string.IsNullOrEmpty(spec.DisplayName)
                ? "?"
                : spec.DisplayName.Substring(0, 1);

            statusSection.Entries.Add(e);
        }
        sections.Add(statusSection);

        return sections;
    }

    private static Entry MakeCardEntry(ICardLibrary lib, string id)
    {
        CardSpec spec;
        if (!lib.TryGet(id, out spec) || spec == null) return null;

        Entry e = new Entry();
        e.Id = id;
        e.Name = spec.DisplayName;
        e.Cost = spec.Cost;
        e.Meta = CardText.TypeName(spec.Type) + " · " + spec.Cost + " 费";
        e.Spec = spec;

        e.Art = Resources.Load<Sprite>("Cards/" + id);
        if (e.Art == null) e.Art = Resources.Load<Sprite>("Cards/card_art_default");

        e.OneLine = CardText.OneLine(spec);

        string detail = CardText.Detailed(spec);

        CardSpec upgraded;
        if (!string.IsNullOrEmpty(spec.UpgradedIntoId)
            && lib.TryGet(spec.UpgradedIntoId, out upgraded) && upgraded != null)
        {
            detail += "\n升级后：「" + upgraded.DisplayName + "」" + CardText.OneLine(upgraded);
        }

        e.Detail = detail;
        return e;
    }

    private static Color ParseColor(string hex, Color fallback)
    {
        if (string.IsNullOrEmpty(hex)) return fallback;

        Color c;
        return ColorUtility.TryParseHtmlString(hex, out c) ? c : fallback;
    }
}
