// L4 表现层 · UI 根（运行时自建 Canvas / EventSystem / 字体）
//
// 【为什么运行时建，而不是放预制体】
// 本阶段的铁律是"点 Play 就能跑"。往场景里手工摆 Canvas、挂 EventSystem、
// 调 CanvasScaler —— 那是正式搭场景阶段的事，现在做只会让每次验证都先要改场景文件。
//
// 【字体是个真坑】Unity 2022 移除了内置 Arial.ttf；顶替它的 LegacyRuntime.ttf
// **不含中文字形**（动态字体没有 fallback 列表时，缺字形就画方块）。
// 所以优先挑系统里的中文字体，全失败才退回内置字体。
//
// 【3D 拾取为什么不挂 PhysicsRaycaster】
// 选中一张"需要目标"的牌之后，要能点中场景里的 3D 敌人。直觉做法是给相机挂
// PhysicsRaycaster，把 3D 命中翻译成 uGUI 事件 —— **那条路走不通**：
// CardBoardView 有一块铺满屏幕的透明挡板（用来接"点空白 = 取消选中"），
// 而 EventSystem 排序时 Overlay 画布的命中永远排在物理射线之前
// （PhysicsRaycaster.sortOrderPriority = int.MinValue），点击会被挡板全部吃掉，
// 敌人在任何情况下都收不到事件 —— 表现就是"怎么点都选不中敌人"。
// 所以敌人拾取改成显式射线：CardBoardView 收到点击/移动后自己打 Physics 射线
// 去找敌人（EnemyView.Pick）。GameFlowHost 里做地面吸附用的也是同一招。

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class UiRoot
{
    public const float RefWidth = 1920f;
    public const float RefHeight = 1080f;

    private static Canvas _canvas;
    private static Font _font;
    private static bool _ready;

    /// <summary>本工程统一的 UI 根画布（Screen Space Overlay）。</summary>
    public static Canvas Root { get { Ensure(); return _canvas; } }

    /// <summary>本工程统一的 UI 字体（优先系统中文字体）。</summary>
    public static Font UiFont { get { Ensure(); return _font; } }

    /// <summary>
    /// 屏幕坐标转 Canvas 局部坐标时要用的相机。
    ///
    /// Screen Space - Overlay 必须传 **null**，其它模式必须传画布的 camera ——
    /// 传错不会报错，`ScreenPointToLocalPointInRectangle` 只返回 false，
    /// 于是拖拽这类依赖坐标换算的功能会"静默不工作"。所以收敛成一处置。
    /// </summary>
    public static Camera UiCamera
    {
        get
        {
            Ensure();
            if (_canvas == null) return null;
            return _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
        }
    }

    /// <summary>建一个铺满屏幕的层。层与层之间靠 sibling 顺序决定前后。</summary>
    public static RectTransform CreateLayer(string name, bool blocksClicks)
    {
        Ensure();

        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(_canvas.transform, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        if (blocksClicks)
        {
            // 铺满屏的透明挡板：用来接"点了空白处 = 取消选中"。
            // alpha 不设 0 —— 某些平台下 alpha=0 的 Image 会被优化掉射线检测。
            Image img = go.AddComponent<Image>();
            img.sprite = UiSprites.Solid();
            img.color = new Color(0f, 0f, 0f, 0.004f);
            img.raycastTarget = true;
        }

        return rt;
    }

    /// <summary>只确保初始化，不自建层。宿主 Start 里调一次即可。</summary>
    public static void Ensure() { EnsureInternal(); }

    // ————————————————————————————————————————————————

    private static void EnsureInternal()
    {
        // 【★ 2026-11-16 修：静态缓存活不过场景切换】
        //
        // `_ready` 只说明"初始化过一次"。但画布和 EventSystem 都是**场景对象** ——
        // LoadScene 会把它们连同旧场景一起销毁，而 `_ready` 仍是 true，
        // 于是下一次 `CreateLayer` 直接去摸一个已销毁的 Canvas：
        //   MissingReferenceException: The object of type 'Canvas' has been destroyed...
        //
        // 后果远比"抛个异常"严重：异常发生在 `GameFlowHost.Start → BuildUi` 里，
        // Start 就此中断，后面的 `Flow.Initialize()` 从没跑过 ——
        // 模式机没有当前模式，节点触发的请求全部进了收件箱后被 `Commit` 静默丢弃。
        // 玩家看到的就是：场景能走、节点在、但走进去毫无反应。
        //
        // 判据改成"对象还在不在"（Unity 的伪 null 会正确判断已销毁对象），
        // 而不是一个再也翻不回来的布尔开关。
        bool canvasAlive = _canvas != null;
        bool fontAlive = _font != null;
        bool hasEventSystem = EventSystem.current != null;

        if (_ready && canvasAlive && fontAlive && hasEventSystem) return;

        _ready = true;
        if (!fontAlive) _font = ResolveFont();
        if (!canvasAlive) _canvas = ResolveCanvas();
        if (!hasEventSystem) ResolveEventSystem();
    }

    private static Canvas ResolveCanvas()
    {
        Canvas found = Object.FindObjectOfType<Canvas>();
        if (found != null) return found;

        GameObject go = new GameObject("UI (Runtime)");

        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(RefWidth, RefHeight);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;   // 宽高各让一半，16:9 与 16:10 都不至于太离谱

        go.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    private static void ResolveEventSystem()
    {
        if (Object.FindObjectOfType<EventSystem>() != null) return;

        GameObject go = new GameObject("EventSystem (Runtime)");
        go.AddComponent<EventSystem>();
        go.AddComponent<StandaloneInputModule>();
    }

    /// <summary>取当前真正在渲染的那台相机。Camera.main 依赖 tag，场景里不一定标对。</summary>
    public static Camera ActiveCamera()
    {
        Camera main = Camera.main;
        if (main != null && main.isActiveAndEnabled) return main;

        Camera[] all = Object.FindObjectsOfType<Camera>();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].isActiveAndEnabled) return all[i];
        }
        return null;
    }

    private static Font ResolveFont()
    {
        // 按优先级试系统字体。微软雅黑在中文 Windows 上必有，且字形覆盖最全。
        string[] candidates =
        {
            "Microsoft YaHei UI",
            "Microsoft YaHei",
            "SimHei",
            "SimSun",
            "Noto Sans CJK SC",
            "Arial Unicode MS",
        };

        try
        {
            Font f = Font.CreateDynamicFontFromOSFont(candidates, 24);
            if (f != null)
            {
                // 打一条出来：中文要是显示成方块，第一件事就是看这里用了什么字体
                Debug.Log("[UiRoot] UI 字体 = " + f.name);
                return f;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[UiRoot] 系统字体不可用，退回内置字体：" + e.Message);
        }

        Font builtin = null;
        try { builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
        catch (System.Exception) { /* 2022 之前的版本没有这个名字 */ }

        if (builtin == null)
        {
            try { builtin = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
            catch (System.Exception) { /* 2022 之后已移除 */ }
        }

        return builtin;
    }
}
