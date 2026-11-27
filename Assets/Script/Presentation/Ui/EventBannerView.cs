// 表现层 · 事件说明牌（S94）
//
// 【S93 的教训：选项别做成文字行】上一版把事件选项铺成了"一列文字行"（像尖塔那样），
// 结果在 720/1080 的高度里挤成一坨 —— 三行说明叠在一起，读起来像设置菜单，
// 而且它把本作最拿手的东西（卡面）从事件里赶走了。
// 现在的分工是：
//   · **说明牌**（本类）：标题 + 描述，一块带边框的暗色板，只讲"这是个什么处境"；
//   · **选项**：仍然是卡面（CardHandView 的扇形），交给 CardBoardView 画，交互一条不变。
//
// 【它不接任何点击】整块牌子 raycastTarget 全关 —— 它压在屏幕上沿，
// 一旦吃掉射线，玩家点卡就会"点不动"，而那看起来像输入 bug。
//
// 【判据与 CardBoardView 同源】`!string.IsNullOrEmpty(choice.EventDefId)`：
// 有事件定义才是事件节点推上来的模态。两边必须用同一条判据，
// 否则会出现"牌和牌子同时画"或"两边都不画"（S93 已经踩过一次）。
//
// 【它只负责"读"，不负责"选"】关闭、结算、进度全在 CardBoardView / CardChoiceModal 里。
// 本类没有任何游戏逻辑，删掉它最多是少一块牌子，玩法一点不受影响。

using UnityEngine;
using UnityEngine.UI;
using Yx3d.Orchestration;

public class EventBannerView : MonoBehaviour
{
    private const float W = 900f;
    private const float H = 232f;

    private GameFlow _flow;

    private GameObject _root;
    private Text _title;
    private Text _desc;

    private string _lastKey;

    public static EventBannerView Create(Transform parent)
    {
        GameObject go = new GameObject("EventBanner", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        EventBannerView view = go.AddComponent<EventBannerView>();
        view.Build();
        return view;
    }

    public void Bind(GameFlow flow) { _flow = flow; }

    private void Build()
    {
        UiKit.Stretch((RectTransform)transform);

        RectTransform board = UiKit.Rect("Board", transform);
        UiKit.Anchor(board, 0.5f, 1f, new Vector2(0f, -92f), new Vector2(W, H));

        Image bg = UiKit.Panel("Bg", board, 14, new Color(0.055f, 0.055f, 0.075f, 0.88f));
        UiKit.Stretch(bg.rectTransform);

        Image edge = UiKit.Edge("Edge", board, 14, 2, new Color(0.85f, 0.72f, 0.40f, 0.38f));
        UiKit.Stretch(edge.rectTransform);

        _title = UiKit.Label("Title", board, 31, FontStyle.Bold, TextAnchor.MiddleCenter,
                              new Color(0.96f, 0.92f, 0.80f));
        UiKit.Anchor(_title.rectTransform, 0.5f, 1f, new Vector2(0f, -18f), new Vector2(W - 80f, 40f));

        Image rule = UiKit.Panel("Rule", board, 0, new Color(0.85f, 0.72f, 0.40f, 0.30f));
        UiKit.Anchor(rule.rectTransform, 0.5f, 1f, new Vector2(0f, -68f), new Vector2(W - 140f, 1f));

        _desc = UiKit.Label("Desc", board, 16, FontStyle.Normal, TextAnchor.UpperCenter,
                             new Color(0.76f, 0.75f, 0.72f));
        UiKit.Anchor(_desc.rectTransform, 0.5f, 1f, new Vector2(0f, -82f), new Vector2(W - 96f, H - 104f));
        _desc.horizontalOverflow = HorizontalWrapMode.Wrap;
        _desc.verticalOverflow = VerticalWrapMode.Truncate;
        _desc.lineSpacing = 1.18f;

        // 【一块只在看不吃射线的牌子】见文件头。
        bg.raycastTarget = false;
        edge.raycastTarget = false;
        _title.raycastTarget = false;
        _desc.raycastTarget = false;
        rule.raycastTarget = false;

        _root = board.gameObject;
        _root.SetActive(false);
    }

    private void Update()
    {
        if (_flow == null || _flow.Choice == null) return;

        CardChoiceContext choice = _flow.Choice;
        bool open = choice.Active && !string.IsNullOrEmpty(choice.EventDefId);

        if (_root != null && _root.activeSelf != open) _root.SetActive(open);
        if (!open) { _lastKey = null; return; }

        // 只在"换了一个事件"时写文字：每帧写 Text 会让 uGUI 每帧重建一次网格。
        string key = choice.EventDefId + "|" + (choice.Title ?? "");
        if (key == _lastKey) return;
        _lastKey = key;

        _title.text = string.IsNullOrEmpty(choice.Title) ? "事件" : choice.Title;
        _desc.text = choice.Description ?? "";
    }
}
