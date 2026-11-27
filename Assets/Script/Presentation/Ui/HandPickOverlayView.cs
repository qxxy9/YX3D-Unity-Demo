// L4 表现层 · 手牌选取的黑幕与操作条（S58 建立 / S60 重排）
//
// 【它要解决什么】S56 的选牌是"直接在手牌区点两下"：点一下选中、再点一下立刻消耗。
// 屏幕不动、颜色不变，玩家很难意识到"现在处于一个要付代价的模态里"。
// 这里补三件事：压暗战场、手牌保持可点、一个明确的提交入口。
//
// ——— S60：按反馈重做排版 ———
//
// 用户的三条意见，逐条对应到这里：
//   ① 「不选还是等于跳过，没必要做文字变化」→ 按钮文字**恒为「确认」**，
//      合法就亮、不合法就灰（interactable=false，点了也不响应）。
//      一个控件只有"能按/不能按"两种状态，不再有第二种语义。
//   ② 「UI 为什么这么小」→ 旧面板 236×168，在 1920 参考分辨率里只占 12% 宽，
//      因为当初是按"三行堆叠文字"量的尺寸：标题 17、进度 14、按钮 46 全挤在
//      一根 236 宽的竖条里，只能缩。现在改成**横向两栏**，宽度翻倍到 440，
//      数字字号从 14 提到 44 —— 信息更少，所以能更大。
//   ③ 「多余的文字能不能用数字表示」→ 标题「必须消耗 2 张手牌」删掉（卡面已经写了
//      「必须消耗 2 张手牌」，面板再念一遍是重复）；进度「已选 1 / 2」压成一个
//      **大号分数 1/2**；规则只剩两个字「必选 / 可选」。
//
// 结果：面板上总共 2 + 3 个字（必选/可选 + 确认），其余全是数字。
//
// 【为什么黑幕不吃点击】它的 raycastTarget = false。
// 吃了点击就会挡住下面的手牌 —— 而选牌恰恰要点手牌。挡板由 CardBoardView 那块
// 全屏透明层负责（它本来就在做"点空白 = 取消"）。
//
// 【为什么操作条放右侧中部】左下是玩家状态、左上是遗物、右上是金币、右下是结束回合、
// 底部中央是手牌。只剩左右两侧中部是空的，而右侧离手牌更近（右手操作）。

using UnityEngine;
using UnityEngine.UI;
using Yx3d.Logic;

public class HandPickOverlayView : MonoBehaviour
{
    // ——— 尺寸（1920×1080 参考分辨率下的像素）———
    private const float PanelW = 440f;
    private const float PanelH = 160f;
    private const float BtnW = 172f;
    private const float BtnH = 64f;

    private static readonly Color PanelBg = new Color(0.07f, 0.08f, 0.10f, 0.96f);
    private static readonly Color BtnOn = new Color(0.26f, 0.44f, 0.64f);
    private static readonly Color BtnOff = new Color(0.16f, 0.17f, 0.20f);
    private static readonly Color TextOn = new Color(0.98f, 0.87f, 0.62f);   // 米金
    private static readonly Color TextOff = new Color(0.62f, 0.65f, 0.72f);
    private static readonly Color TextDim = new Color(0.55f, 0.58f, 0.64f);

    private RectTransform _backdrop;
    private RectTransform _panel;

    private Text _rule;        // 「必选」/「可选」
    private Text _fraction;    // 1/2

    private Button _confirm;
    private Image _confirmBg;
    private Text _confirmLabel;

    private bool _built;

    /// <summary>按了「确认」（只在按钮合法时触发）。</summary>
    public System.Action Confirmed;

    public static HandPickOverlayView Create(Transform parent)
    {
        GameObject go = new GameObject("HandPickOverlay", typeof(RectTransform));
        go.transform.SetParent(parent, false);

        HandPickOverlayView view = go.AddComponent<HandPickOverlayView>();
        view.Build();
        return view;
    }

    private void Build()
    {
        UiRoot.Ensure();

        RectTransform root = (RectTransform)transform;
        UiKit.Stretch(root);

        // ——— 黑幕 ———
        // 【★ 关键：插到父节点的第 0 层】手牌容器在本节点之后创建，
        // 于是手牌盖在黑幕之上（可见、可点）；而本节点的面板保持最后（在最上层）。
        // 如果黑幕和面板是同一层，要么黑幕盖住手牌、要么按钮被手牌盖住。
        _backdrop = UiKit.Rect("Backdrop", root);
        UiKit.Stretch(_backdrop);
        Image dim = _backdrop.gameObject.AddComponent<Image>();
        dim.sprite = UiSprites.Solid();
        // 黑幕压在手牌**之上**（见 SetState 的层级说明），所以不能太深：
        // 0.45 既压暗战场又看得清牌。
        dim.color = new Color(0f, 0f, 0f, 0.45f);
        dim.raycastTarget = false;      // 让点击穿过去，手牌才点得到

        // ——— 右侧中部的操作条 ———
        Image panel = UiKit.Panel("Panel", root, 14, PanelBg);
        _panel = panel.rectTransform;
        UiKit.Anchor(_panel, 1f, 0.5f, new Vector2(-48f, 0f), new Vector2(PanelW, PanelH));
        UiKit.Edge("Edge", panel.transform, 14, 2, new Color(1f, 1f, 1f, 0.14f));

        // 【★ 面板本体要吃射线】UiKit.Panel 默认关（装饰用）。不打开的话，
        // 点在这块面板上（而不是按钮上）会穿到下面 CardBoardView 的"点空白 = 取消标记"层，
        // 玩家的已选会被莫名其妙清空。
        panel.raycastTarget = true;

        // ——— 左栏：规则两字 + 大号分数 ———
        _rule = UiKit.Label("Rule", panel.transform, 14, FontStyle.Normal,
                            TextAnchor.MiddleLeft, TextDim);
        UiKit.Place(_rule.rectTransform, 26f, 34f, 172f, 22f);
        _rule.text = "";

        _fraction = UiKit.Label("Fraction", panel.transform, 44, FontStyle.Bold,
                                TextAnchor.MiddleLeft, TextOn);
        UiKit.Place(_fraction.rectTransform, 24f, 56f, 180f, 66f);
        _fraction.text = "";

        // 竖分隔线：把"读的数字"和"按的按钮"分开，避免都堆在中间
        Image divider = UiKit.Panel("Divider", panel.transform, 0, new Color(1f, 1f, 1f, 0.10f));
        divider.sprite = UiSprites.Solid();
        UiKit.Place(divider.rectTransform, 212f, 28f, 1f, PanelH - 56f);

        // ——— 右栏：确认 ———
        _confirmBg = UiKit.Panel("Confirm", panel.transform, 11, BtnOff);
        UiKit.Place(_confirmBg.rectTransform, 240f, (PanelH - BtnH) * 0.5f, BtnW, BtnH);
        UiKit.Edge("Edge", _confirmBg.transform, 11, 2, new Color(1f, 1f, 1f, 0.18f));

        // 【★ 必须显式打开射线】UiKit.Panel() 建出来的是"装饰块"，raycastTarget = false。
        // 关着的时候按钮**看得见、点不到** —— 这正是 S59「确认按钮点不动」的一半原因
        // （另一半是敌人名牌盖在上面）。商店面板当初也踩过同一个坑（见 ShopPanelView）。
        _confirmBg.raycastTarget = true;

        _confirm = _confirmBg.gameObject.AddComponent<Button>();
        _confirm.targetGraphic = _confirmBg;

        // 不用 ColorTint 过渡：颜色由 SetState 直接控制（蓝=可用 / 灰=不可用），
        // 两条路同时改 targetGraphic 的颜色会互相打架，看起来会闪。
        _confirm.transition = Selectable.Transition.None;
        _confirm.onClick.AddListener(delegate
        {
            if (Confirmed != null) Confirmed();
        });

        _confirmLabel = UiKit.Label("Label", _confirmBg.transform, 19, FontStyle.Bold,
                                    TextAnchor.MiddleCenter, Color.white);
        UiKit.Stretch(_confirmLabel.rectTransform);
        _confirmLabel.text = "确认";

        _built = true;
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 每帧同步状态。uGUI 的 Text 赋值同值不会重建（setter 内部比较），所以直接写。
    /// </summary>
    /// <param name="need">这次还要选几张（已按手牌数夹过）。</param>
    public void SetState(bool visible, HandPickSpec spec, int picked, int need)
    {
        if (!_built) return;

        visible = visible && spec != null && need > 0;
        if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        if (!visible) return;

        // 【★ S59 修：整个遮罩层提到最上层】
        // 那个根在 CardBoardView 之后、又在敌人名牌之前 —— 名牌可命中（状态 chip 悬停）
        // 之后会盖在右侧面板上，把「确认」的点击全吃掉。现在根提到最后。
        if (transform.GetSiblingIndex() != transform.parent.childCount - 1)
            transform.SetAsLastSibling();

        // 黑幕在根内部排第 0（在面板之下）；每帧校正，防止被别的插入顶掉。
        if (_backdrop.GetSiblingIndex() != 0) _backdrop.SetSiblingIndex(0);
        _panel.SetAsLastSibling();

        bool exactly = spec.Rule == HandPickRule.Exactly;

        // 【S60】按钮只有"能按/不能按"两种状态，文字恒为「确认」。
        //   Exactly：选满才合法（少选 = 没付完代价）
        //   AtMost ：任何张数都合法 —— 0 张按下去等于放弃，不需要第二个按钮。
        bool legal = exactly ? picked == need : true;

        // 【S64】左栏那两个字不再是「必选 / 可选」——
        // "必选"是废话：选不满时按钮本来就是灰的，玩家点一下就知道了。
        // 现在写的是**这张牌会怎么处理你选中的牌**（消耗 / 弃置），
        // 只有 AtMost 才加「至多」两个字 —— 那才是唯一需要额外说明的规则（能不能少选）。
        string verb = spec.Outcome == HandPickOutcome.Exhaust ? "消耗" : "弃置";
        _rule.text = exactly ? verb : "至多" + verb;
        _rule.color = legal ? TextDim : TextOff;

        // 分数：分子亮、分母暗 —— 一眼看出"还差多少"和"上限是多少"
        _fraction.text = "<color=#" + (legal ? "FFDE9B" : "C9CDD6") + ">" + picked + "</color>"
                       + "<color=#7C828F>/" + need + "</color>";

        // interactable=false 时 Button 自己会拦下点击；transition=None 保住了手动配色。
        _confirm.interactable = legal;
        _confirmBg.color = legal ? BtnOn : BtnOff;
        _confirmLabel.color = legal ? Color.white : TextDim;
    }
}
