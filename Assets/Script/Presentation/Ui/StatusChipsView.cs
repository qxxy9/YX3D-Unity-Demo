// L4 表现层 · 状态 chip 行（玩家 / 敌人共用）
//
// 【为什么要有它】战斗里的状态（力量 / 虚弱 / 易伤 / 延迟 / 荆棘 / 加固）曾经只有
// 敌人名牌上那半行 "荆棘 3 · 力量 2" 的纯文字，玩家自己身上的状态**完全看不见**。
// 而状态恰恰是这个游戏最需要被看见的东西：
//   · 虚弱 = 我的伤害 ×0.75（不算清楚就会误判能不能斩杀）
//   · 易伤 = 我受到的伤害 ×1.5
//   · 加固 = 每回合开场白给护甲
// 看不见它们，玩家只能凭感觉打。
//
// 【为什么做成 chip 而不是一段文字】
// ① 层数是会变的，"力量 12" 和 "力量 2" 在文字里宽度不同，整行会左右跳；chip 有固定位置。
// ② chip 可以悬停 —— 名称 + 说明，和底部遗物栏是同一套交互，玩家不用再学一遍。
// ③ 负面/正面用底色区分，扫一眼就知道哪个是"要处理的"。
//
// 【为什么敌人那边不可交互】敌人名牌整体挂了 CanvasGroup.blocksRaycasts = false ——
// 那是为了**不挡住 3D 拾取**（否则点敌人会被一块透明 UI 吃掉，永远选不中目标）。
// 一旦让 chip 可悬停，就得把名牌改成可命中，并给名牌补"点击 = 选中这个敌人"的处理，
// 否则会换来判断：看得见状态说明，但点不中敌人。取舍先取"看得见"。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Yx3d.Logic;

public class StatusChipsView : MonoBehaviour
{
    private const float ChipH = 22f;
    private const float Gap = 6f;
    private const float TipW = 300f;
    private const float TipH = 80f;

    private RectTransform _row;
    private bool _interactive;
    private bool _tipAbove;

    private RectTransform _tipBg;
    private Text _tipTitle;
    private Text _tipDesc;

    private string _signature = "?";
    private readonly List<GameObject> _chips = new List<GameObject>();

    /// <summary>
    /// 建一行状态 chip。
    /// interactive = true 时 chip 可悬停出说明（玩家侧用）；
    /// interactive = false 时纯显示（敌人侧用，原因见文件头）。
    /// </summary>
    public static StatusChipsView Create(Transform parent, float width, bool interactive, bool tipAbove)
    {
        GameObject go = new GameObject("StatusChips", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        StatusChipsView view = go.AddComponent<StatusChipsView>();
        view._interactive = interactive;
        view._tipAbove = tipAbove;

        view._row = (RectTransform)go.transform;
        view._row.anchorMin = new Vector2(0f, 1f);
        view._row.anchorMax = new Vector2(0f, 1f);
        view._row.pivot = new Vector2(0f, 1f);
        view._row.anchoredPosition = Vector2.zero;
        view._row.sizeDelta = new Vector2(width, ChipH);

        if (interactive) view.BuildTooltip();
        return view;
    }

    /// <summary>
    /// 按当前状态刷新。签名没变就什么都不做 —— 每帧重建 chip 会持续产生 GC，
    /// 而状态一秒只可能变几次。
    /// </summary>
    public void Refresh(CombatantState who)
    {
        string sig = SignatureOf(who);
        if (sig == _signature) return;

        _signature = sig;
        Rebuild(who);
        HideTooltip();
    }

    // ————————————————————————————————————————————————

    private void BuildTooltip()
    {
        _tipBg = UiKit.Panel("StatusTip", transform.parent, 10, new Color(0.05f, 0.05f, 0.07f, 0.95f)).rectTransform;
        UiKit.Edge("Edge", _tipBg, 10, 2, new Color(1f, 1f, 1f, 0.12f));

        // 行本身锚在左上，所以提示框的 y 用"向上为正"来摆：
        // 玩家 HUD 在屏幕底部，提示只能在行上方；敌人牌在上方，提示只能往下。
        float tipTop = _tipAbove ? (TipH + 8f) : -(ChipH + 8f);
        UiKit.Anchor(_tipBg, 0f, 1f, new Vector2(0f, tipTop), new Vector2(TipW, TipH));

        _tipTitle = UiKit.Label("Title", _tipBg, 16, FontStyle.Bold,
                                TextAnchor.UpperLeft, new Color(0.98f, 0.94f, 0.82f));
        UiKit.Place(_tipTitle.rectTransform, 12f, 8f, TipW - 24f, 22f);

        _tipDesc = UiKit.Label("Desc", _tipBg, 13, FontStyle.Normal,
                               TextAnchor.UpperLeft, new Color(0.80f, 0.83f, 0.88f));
        UiKit.Place(_tipDesc.rectTransform, 12f, 32f, TipW - 24f, 42f);
        _tipDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
        _tipDesc.verticalOverflow = VerticalWrapMode.Truncate;

        HideTooltip();
    }

    private void Rebuild(CombatantState who)
    {
        for (int i = 0; i < _chips.Count; i++)
        {
            if (_chips[i] != null) Destroy(_chips[i]);
        }
        _chips.Clear();

        if (who == null) return;

        float x = 0f;

        // 固定按枚举顺序排（力量→易伤→虚弱→延迟→荆棘→加固）：
        // 顺序固定，玩家才能"照位置看"，而不是每次重新找。
        for (int k = 0; k < StatusCatalog.Count; k++)
        {
            StatusKind kind = (StatusKind)k;
            int stacks = who.GetStatus(kind);
            if (stacks <= 0) continue;

            StatusSpec spec;
            bool known = StatusCatalog.TryGet(kind, out spec);
            string plain = (known ? spec.DisplayName : kind.ToString()) + " " + stacks;

            // 【S127：加下划线，暗示"可以悬停"】
            // 状态图标资源完全没做（StatusIcons/ 不存在），所以 chip 只能是纯文字。
            // 而"力量 2 / 易伤 1"这种标签看起来就是装饰，玩家不会想到去悬停 ——
            // 悬停提示做了却没人发现，等于没做。下划线是"这里可以点/看"的通用暗示。
            // 只在可交互的那些上加（敌人面板里也有只读的状态条）。
            string label = _interactive ? "<u>" + plain + "</u>" : plain;

            // 宽度按纯文字算：<u></u> 是实现细节，不该影响布局
            float w = Mathf.Max(52f, 16f + plain.Length * 13f);
            bool debuff = known && spec.IsDebuff;

            Color bg = debuff
                ? new Color(0.42f, 0.16f, 0.22f, 0.95f)
                : new Color(0.14f, 0.32f, 0.26f, 0.95f);

            // 有图标就用"图标 + 数字"（形状表达是哪种状态，数字表达层数）；
            // 缺图标时回退整段文字 —— 绝不能让 chip 变空白。
            Sprite icon = StatusIconLibrary.ForStatus(kind);
            if (icon != null) w = 38f;

            Image chip = UiKit.Panel("Chip", _row, 7, bg);
            chip.raycastTarget = _interactive;
            UiKit.Place(chip.rectTransform, x, 0f, w, ChipH);

            if (icon != null)
            {
                Image ico = UiKit.Rect("Icon", chip.transform).gameObject.AddComponent<Image>();
                ico.sprite = icon;
                ico.preserveAspect = true;
                ico.raycastTarget = false;
                UiKit.Place(ico.rectTransform, 3f, 2f, 18f, 18f);

                Text num = UiKit.Label("Num", chip.transform, 13, FontStyle.Bold,
                                       TextAnchor.MiddleCenter,
                                       debuff ? new Color(1f, 0.86f, 0.88f) : new Color(0.86f, 1f, 0.94f));
                UiKit.Place(num.rectTransform, 21f, 2f, 14f, 18f);
                num.text = stacks.ToString();
                num.raycastTarget = false;
            }
            else
            {
                Text t = UiKit.Label("Text", chip.transform, 13, FontStyle.Bold,
                                     TextAnchor.MiddleCenter,
                                     debuff ? new Color(1f, 0.84f, 0.86f) : new Color(0.84f, 1f, 0.92f));
                t.rectTransform.anchorMin = Vector2.zero;
                t.rectTransform.anchorMax = Vector2.one;
                t.rectTransform.offsetMin = Vector2.zero;
                t.rectTransform.offsetMax = Vector2.zero;
                t.text = label;
                t.raycastTarget = false;
            }

            if (_interactive)
            {
                StatusChip hook = chip.gameObject.AddComponent<StatusChip>();
                hook.View = this;
                hook.Spec = spec;
                hook.Known = known;
                hook.Kind = kind;
            }

            _chips.Add(chip.gameObject);
            x += w + Gap;
        }
    }

    internal void ShowTooltip(StatusSpec spec, bool known, StatusKind kind)
    {
        if (_tipBg == null) return;

        _tipTitle.text = "「" + (known ? spec.DisplayName : StatusCatalog.NameOf(kind)) + "」";
        _tipDesc.text = known && !string.IsNullOrEmpty(spec.Description)
            ? spec.Description
            : "（这个状态还没有写说明）";

        _tipBg.gameObject.SetActive(true);
    }

    internal void HideTooltip()
    {
        if (_tipBg != null) _tipBg.gameObject.SetActive(false);
    }

    private static string SignatureOf(CombatantState who)
    {
        if (who == null) return "";

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        for (int k = 0; k < StatusCatalog.Count; k++)
        {
            int stacks = who.GetStatus((StatusKind)k);
            if (stacks <= 0) continue;
            sb.Append(k).Append(':').Append(stacks).Append('|');
        }
        return sb.ToString();
    }
}

/// <summary>一个 chip 的悬停。uGUI 的事件接口必须挂在**那一格**上，所以单独一个组件。</summary>
public sealed class StatusChip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public StatusChipsView View;
    public StatusSpec Spec;
    public bool Known;
    public StatusKind Kind;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (View != null) View.ShowTooltip(Spec, Known, Kind);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (View != null) View.HideTooltip();
    }
}
