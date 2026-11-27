// L4 表现层 · 遗物栏（右上角，S27）
//
// 【为什么现在是图标，而不是左上角那行文字】
// S25 那行字是"能看见有几件、叫什么"，但玩家真正需要的是"扫一眼就知道我带的是什么"。
// 六件名字连成一串之后，每个名字只占到 20 像素宽 —— 那不是栏，那是日志。
// 一栏方块每个至少 56 像素，颜色先说"它属于哪一类"，首字再说"是哪一件"。
//
// 【图标从哪来】
// 优先读 `RelicDef.Icon`（资产里那个一直空着的 Sprite 挂点 —— 它是"数据化之后才拿得到"
// 的东西，这轮终于有人读它了）。没有图就退回"色块 + 显示名首字"：
// 现在六件都没有美术，但这一栏不该因此空着 —— 空格子比占位符更难读。
// 真图到位之后，一个字都不用改：把 Sprite 拖进资产就行。
//
// 【为什么颜色按效果种类给】
// 玩家在战斗里要回答的是"我这套东西偏攻还是偏防"。按拾取顺序配色会让同效果的遗物
// 颜色不同，等于把"分类"这件事浪费掉了。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Yx3d.Data;
using Yx3d.Logic;
using Yx3d.Orchestration;

public class RelicBarView : MonoBehaviour
{
    private const float ChipSize = 56f;
    private const float ChipGap = 8f;

    private static readonly Color PassiveColor = new Color(0.58f, 0.46f, 0.24f);   // 开局属性（金）
    private static readonly Color GuardColor = new Color(0.26f, 0.48f, 0.70f);     // 战斗护甲（蓝）
    private static readonly Color OffenseColor = new Color(0.66f, 0.28f, 0.24f);   // 伤害（红）

    private GameFlow _flow;
    private RelicCatalogAsset _catalog;
    private RectTransform _root;
    private RectTransform _row;
    private Image _tipBg;
    private Text _tipTitle;
    private Text _tipDesc;

    private readonly List<GameObject> _chips = new List<GameObject>();
    private string _signature;
    private int _lastRelicCount = -1;

    /// <summary>遗物图标的约定目录（S104）。放一个 <c>&lt;遗物 id&gt;.png</c> 进去就会用上。</summary>
    public const string RelicIconPath = "Relics/";

    private readonly Dictionary<string, Sprite> _iconCache = new Dictionary<string, Sprite>();

    public static RelicBarView Create(Transform parent)
    {
        GameObject go = new GameObject("RelicBar", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        RelicBarView view = go.AddComponent<RelicBarView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow, RelicCatalogAsset catalog)
    {
        _flow = flow;
        _catalog = catalog;
        _signature = null;   // 强制重建一次
    }

    // ————————————————————————————————————————————————

    private void Build()
    {
        UiRoot.Ensure();

        // 【S52：右上 -> 左上】原来钉在右上角。而右上角是"世界坐标系的远角"，
        // 战斗时那里常常是空地/远景，视线很少经过；左上角才是玩家读"我有什么"的位置。
        // 同时右上角腾出来给金币徽章（它是纯数字，更适合放在安静的角落）。
        _root = (RectTransform)transform;
        _root.anchorMin = new Vector2(0f, 1f);
        _root.anchorMax = new Vector2(0f, 1f);
        _root.pivot = new Vector2(0f, 1f);
        _root.anchoredPosition = new Vector2(24f, -18f);
        _root.sizeDelta = new Vector2(0f, ChipSize);

        _row = UiKit.Rect("Row", _root);
        _row.anchorMin = new Vector2(0f, 1f);
        _row.anchorMax = new Vector2(0f, 1f);
        _row.pivot = new Vector2(0f, 1f);
        _row.anchoredPosition = Vector2.zero;
        _row.sizeDelta = new Vector2(0f, ChipSize);

        // ——— 悬停说明 ———
        // 固定挂在栏下方，而不是跟着鼠标飘：飘动的提示框会盖住刚点过的那一格，
        // 而且"鼠标一移就看不清"。
        _tipBg = UiKit.Panel("Tooltip", _root, 10, new Color(0.05f, 0.05f, 0.07f, 0.94f));
        // 说明框挂在栏下方、左对齐（栏在左上角了，右对齐会把它推出屏幕左侧）
        UiKit.Anchor(_tipBg.rectTransform, 0f, 1f, new Vector2(0f, -(ChipSize + 10f)), new Vector2(360f, 96f));
        UiKit.Edge("Edge", _tipBg.transform, 10, 2, new Color(1f, 1f, 1f, 0.12f));

        _tipTitle = UiKit.Label("Title", _tipBg.transform, 17, FontStyle.Bold,
                                TextAnchor.UpperLeft, new Color(0.98f, 0.94f, 0.82f));
        UiKit.Place(_tipTitle.rectTransform, 14f, 10f, 332f, 24f);

        _tipDesc = UiKit.Label("Desc", _tipBg.transform, 13, FontStyle.Normal,
                               TextAnchor.UpperLeft, new Color(0.80f, 0.83f, 0.88f));
        UiKit.Place(_tipDesc.rectTransform, 14f, 38f, 332f, 50f);
        _tipDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
        _tipDesc.verticalOverflow = VerticalWrapMode.Truncate;

        HideTooltip();
    }

    private void Update()
    {
        if (_flow == null || _flow.Run == null) return;

        IList<string> owned = _flow.Run.Relics;
        string signature = SignatureOf(owned);
        if (signature == _signature) return;

        _signature = signature;
        Rebuild(owned);

        // 【获得遗物的提示音】只在"变多"时响 —— 遗物不会在局内减少，
        // 所以数量增加就是"拿到了一件"。第一次建立基线（开局起始遗物）不响：
        // 那不是"获得"，是"读到"。和 GoldBadgeView 同一套判断。
        int count = owned != null ? owned.Count : 0;
        if (_lastRelicCount >= 0 && count > _lastRelicCount)
        {
            SfxPlayer.Play(SfxId.Relic, 0.7f);
        }
        _lastRelicCount = count;
    }

    // ————————————————————————————————————————————————

    private void Rebuild(IList<string> owned)
    {
        for (int i = 0; i < _chips.Count; i++)
        {
            if (_chips[i] != null) Destroy(_chips[i]);
        }
        _chips.Clear();

        if (owned == null || owned.Count == 0)
        {
            _row.sizeDelta = new Vector2(0f, ChipSize);
            HideTooltip();
            return;
        }

        float width = owned.Count * ChipSize + (owned.Count - 1) * ChipGap;
        _row.sizeDelta = new Vector2(width, ChipSize);

        for (int i = 0; i < owned.Count; i++)
        {
            _chips.Add(BuildChip(owned[i], i));
        }
    }

    private GameObject BuildChip(string relicId, int index)
    {
        RelicSpec spec = Lookup(relicId);
        string name = spec != null ? spec.DisplayName : relicId;

        Image chip = UiKit.Panel("Chip " + relicId, _row, 12, ColorOf(relicId));
        chip.raycastTarget = true;
        UiKit.Anchor(chip.rectTransform, 0f, 1f,
                     new Vector2(index * (ChipSize + ChipGap), 0f),
                     new Vector2(ChipSize, ChipSize));

        // 有美术就用美术；没有就退回"首字"。两条路都留着 —— 现在是后者，将来是前者。
        Sprite icon = IconOf(relicId);
        if (icon != null)
        {
            Image art = UiKit.Rect("Icon", chip.transform).gameObject.AddComponent<Image>();
            art.sprite = icon;
            art.preserveAspect = true;
            art.raycastTarget = false;
            UiKit.Stretch(art.rectTransform);
        }
        else
        {
            string glyph = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1);

            Text t = UiKit.Label("Glyph", chip.transform, 26, FontStyle.Bold,
                                 TextAnchor.MiddleCenter, new Color(0.98f, 0.96f, 0.90f));
            UiKit.Stretch(t.rectTransform);
            t.text = glyph;
        }

        // 高光边：让方块在亮地面上也能跟背景分开
        UiKit.Edge("Edge", chip.transform, 12, 2, new Color(1f, 1f, 1f, 0.18f));

        RelicChip hover = chip.gameObject.AddComponent<RelicChip>();
        hover.Bar = this;
        hover.Index = index;

        return chip.gameObject;
    }

    // ————————————————————————————————————————————————

    internal void ShowTooltip(int index)
    {
        IList<string> owned = _flow != null && _flow.Run != null ? _flow.Run.Relics : null;
        if (owned == null || index < 0 || index >= owned.Count) return;

        RelicSpec spec = Lookup(owned[index]);
        if (spec == null) return;

        _tipTitle.text = "「" + spec.DisplayName + "」";
        _tipDesc.text = string.IsNullOrEmpty(spec.Description) ? "（没有描述）" : spec.Description;
        _tipBg.gameObject.SetActive(true);
    }

    internal void HideTooltip()
    {
        if (_tipBg != null) _tipBg.gameObject.SetActive(false);
    }

    private RelicSpec Lookup(string relicId)
    {
        if (_flow == null || _flow.Relics == null) return null;
        RelicSpec spec;
        return _flow.Relics.TryGet(relicId, out spec) ? spec : null;
    }

    /// <summary>
    /// 遗物图标（S104）：先读资产里的 <c>RelicDef.Icon</c>（手工指定的优先），
    /// 没有再退回 <c>Resources/Relics/&lt;id&gt;</c>。
    ///
    /// 【为什么补第二条路】Icon 是一个 Sprite 挂点，要人去 Inspector 里拖 —— 17 件就是 17 次拖。
    /// 而"按 id 读约定路径"是**放一个文件就生效**，和节点立绘（NodeArtLibrary）同一条规矩。
    /// 两条路并存：约定路径负责"批量有图"，Icon 字段负责"某一件要特写"。
    ///
    /// 【结果缓存】这一栏每帧都在拼签名、重建 chip，若每次去 Resources.Load 会反复打 IO。
    /// 缓存以 id 为键，**连"没有图"也缓存**（null）—— 否则缺图的那几件会每帧重试。
    /// </summary>
    private Sprite IconOf(string relicId)
    {
        if (string.IsNullOrEmpty(relicId)) return null;

        Sprite cached;
        if (_iconCache.TryGetValue(relicId, out cached)) return cached;

        Sprite icon = null;

        if (_catalog != null && _catalog.Relics != null)
        {
            for (int i = 0; i < _catalog.Relics.Count; i++)
            {
                RelicDef def = _catalog.Relics[i];
                if (def != null && def.Id == relicId && def.Icon != null) { icon = def.Icon; break; }
            }
        }

        if (icon == null) icon = Resources.Load<Sprite>(RelicIconPath + relicId);

        _iconCache[relicId] = icon;
        return icon;
    }

    /// <summary>
    /// 颜色 = 这件遗物**做什么**。读的是资产里的种类字段（`RelicDef`），不是 `RelicSpec` ——
    /// 后者只剩工厂委托，看不出是护甲还是增伤。资产缺失时退回金色（"开局属性"）：
    /// 错一个颜色只是不好看，不该让整栏消失。
    /// </summary>
    private Color ColorOf(string relicId)
    {
        RelicDef def = FindDef(relicId);
        if (def == null) return PassiveColor;

        bool hasSetup = def.Stats != null && def.Stats.Count > 0;
        if (hasSetup) return PassiveColor;

        if (def.Hooks != null)
        {
            for (int i = 0; i < def.Hooks.Count; i++)
            {
                if (def.Hooks[i].Kind == Yx3d.Content.RelicHookKind.CombatStartBlock) return GuardColor;
            }
            if (def.Hooks.Count > 0) return OffenseColor;
        }

        return PassiveColor;
    }

    private RelicDef FindDef(string relicId)
    {
        if (_catalog == null || _catalog.Relics == null) return null;
        for (int i = 0; i < _catalog.Relics.Count; i++)
        {
            if (_catalog.Relics[i] != null && _catalog.Relics[i].Id == relicId) return _catalog.Relics[i];
        }
        return null;
    }

    private static string SignatureOf(IList<string> owned)
    {
        if (owned == null || owned.Count == 0) return "";
        return string.Join("|", owned);
    }
}

/// <summary>一格的悬停。单独一个组件，因为 uGUI 的事件接口必须挂在**那一格**上。</summary>
public sealed class RelicChip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public RelicBarView Bar;
    public int Index;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (Bar != null) Bar.ShowTooltip(Index);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (Bar != null) Bar.HideTooltip();
    }
}
