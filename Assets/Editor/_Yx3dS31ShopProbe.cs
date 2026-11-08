// 临时探针（S31 · 商店面板）—— 跑完即删
//
// 【它要回答】面板能不能开、货架是不是 2攻2技1能+服务、买一件会不会扣钱进牌库/变"已售出"。
//
// 【UI 怎么拍到】UI 默认可能是 ScreenSpaceOverlay，那种 UI **不进 RenderTexture**。
// 出图前把 Canvas 临时切成 ScreenSpaceCamera 并指向游戏相机 —— 这是拍 uGUI 的标准手法。

using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Yx3d.Content;
using Yx3d.Logic;
using Yx3d.Orchestration;

public static class _Yx3dS31ShopProbe
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string OutDir = @"E:\AI agent\_output\2026-10-22-yx3d-shop\shots";
    private const string LogPath = @"E:\AI agent\_output\2026-10-22-yx3d-shop\probe.txt";

    private const int W = 1920;
    private const int H = 1080;

    private static readonly StringBuilder Log = new StringBuilder();
    private static GameFlowHost _host;
    private static Camera _cam;

    public static void Run()
    {
        try { RunBody(); }
        catch (Exception e)
        {
            Line("✗ 探针抛异常：" + e);
            Flush();
            throw;
        }
    }

    private static void RunBody()
    {
        EditorSceneManager.OpenScene(ScenePath);
        Directory.CreateDirectory(OutDir);

        _cam = Camera.main;
        _host = BuildHost();
        if (_host == null || _host.Flow == null) { Line("✗ 宿主没起来"); Flush(); return; }

        GameFlow flow = _host.Flow;

        // 造一盘货：直接推商店模态（不走节点，省掉寻路）
        ShopPayload payload = PrototypeContent.BuildShopPayload(
            flow.Library, PrototypeContent.BuildPools(), flow.Run.Rng);

        flow.Modes.Post(ModeRequest.PushModal(ModalId.Shop, "probe", ModePriority.MapNode, payload));

        for (int i = 0; i < 30; i++) Tick(1f / 60f);

        ShopModal shop = flow.Shop;
        ShopSession session = shop != null ? shop.Session : null;

        if (session == null) { Line("✗ 商店没开起来（Session 为空）"); Flush(); return; }

        Line("【货架】金币 " + session.Gold + "，共 " + session.Offers.Count + " 件");
        for (int i = 0; i < session.Offers.Count; i++)
        {
            ShopOffer o = session.Offers[i];
            string name = o.IsCard ? NameOf(flow, o.CardId) : o.Title;
            string type = o.IsCard ? TypeOf(flow, o.CardId) : "服务";
            Line("  " + i + "　" + name + "（" + type + "）　" + o.Price + " 金");
        }

        Shoot("shop-01.png");

        // 买第一件
        int goldBefore = session.Gold;
        int deckBefore = flow.Run.Deck.Count;
        bool ok = shop.TryBuy(0);

        for (int i = 0; i < 10; i++) Tick(1f / 60f);

        Line("");
        Line("【买第 0 件】" + (ok ? "成功" : "失败")
             + "　金币 " + goldBefore + " → " + session.Gold
             + "　牌库 " + deckBefore + " → " + flow.Run.Deck.Count
             + "　该位已售出 = " + session.Offers[0].Sold
             + "　提示：" + session.Message);

        Shoot("shop-02.png");

        // 钱不够的情况
        flow.Run.Gold = 1;
        for (int i = 0; i < 5; i++) Tick(1f / 60f);
        bool poorOk = shop.TryBuy(1);
        Line("");
        Line("【只带 1 金买第 1 件】" + (poorOk ? "✗ 居然买成了" : "✓ 被拦住")
             + "　提示：" + session.Message);

        Shoot("shop-03.png");

        Flush();
    }

    // ————————————————————————————————————————————————

    private static string NameOf(GameFlow flow, string id)
    {
        CardSpec s;
        return flow.Library.TryGet(id, out s) && s != null ? s.DisplayName : id;
    }

    private static string TypeOf(GameFlow flow, string id)
    {
        CardSpec s;
        return flow.Library.TryGet(id, out s) && s != null ? CardText.TypeName(s.Type) : "";
    }

    private static GameFlowHost BuildHost()
    {
        GameFlowHost host = UnityEngine.Object.FindObjectOfType<GameFlowHost>();
        if (host == null)
        {
            GameObject go = new GameObject(PrototypeBootstrap.HostObjectName);
            host = go.AddComponent<GameFlowHost>();
        }

        Player player = UnityEngine.Object.FindObjectOfType<Player>();
        if (player != null) { Invoke(player, "Awake"); Invoke(player, "Start"); }

        Invoke(host, "Awake");
        Invoke(host, "Start");
        return host;
    }

    private static void Tick(float dt)
    {
        GameFlow flow = _host.Flow;
        if (flow == null) return;

        flow.Tick(dt);
        Invoke(_host, "ApplyModeEdges");
        Invoke(_host, "SyncInputLocks");
        Invoke(_host, "SweepResolvedNodes");
        if (Field(_host, "_enemyFocus") != null) Invoke(_host, "RefreshFocusOnSurvivors");

        RefreshUi();
    }

    private static void RefreshUi()
    {
        MonoBehaviour[] all = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
        for (int i = 0; i < all.Length; i++)
        {
            MonoBehaviour mb = all[i];
            if (mb == null || !mb.isActiveAndEnabled) continue;

            string n = mb.GetType().Name;
            if (n != "PlayerHudView" && n != "ShopPanelView" && n != "CardHandView"
                && n != "CardBoardView") continue;

            Invoke(mb, "Update");
        }
    }

    /// <summary>把 Canvas 切成 ScreenSpaceCamera，让 uGUI 能进 RenderTexture。</summary>
    private static void PrepareCanvas()
    {
        Canvas canvas = UiRoot.Root;
        if (canvas == null || _cam == null) return;

        if (canvas.renderMode != RenderMode.ScreenSpaceCamera)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _cam;
            canvas.planeDistance = 3f;
        }
    }

    private static void Shoot(string file)
    {
        if (_cam == null) return;

        PrepareCanvas();
        Canvas.ForceUpdateCanvases();

        RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
        rt.antiAliasing = 4;

        RenderTexture prev = _cam.targetTexture;
        _cam.targetTexture = rt;
        _cam.Render();

        RenderTexture.active = rt;
        Texture2D tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;

        _cam.targetTexture = prev;

        File.WriteAllBytes(Path.Combine(OutDir, file), tex.EncodeToPNG());

        UnityEngine.Object.DestroyImmediate(tex);
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);

        Line("  → " + file);
    }

    private static object Field(object target, string name)
    {
        if (target == null) return null;
        FieldInfo f = target.GetType().GetField(name,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return f != null ? f.GetValue(target) : null;
    }

    private static void Invoke(object target, string method)
    {
        if (target == null) return;
        MethodInfo m = target.GetType().GetMethod(method,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (m != null) m.Invoke(target, null);
    }

    private static void Line(string s)
    {
        Log.Append(s).Append('\n');
        Debug.Log("[S31] " + s);
    }

    private static void Flush()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
        File.WriteAllText(LogPath, Log.ToString(), new UTF8Encoding(false));
        Debug.Log("[S31] 日志 → " + LogPath);
    }
}
