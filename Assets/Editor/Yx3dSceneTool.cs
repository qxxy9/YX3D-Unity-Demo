// 把"导入的场景模型"接进当前场景，并让它真的可以被站上去。
//
// 【为什么需要这个工具 —— 一句话：导入的模型默认没有碰撞体】
// ModelImporter 的 `addColliders` 默认是关的，而且**即使打开也不会生效**：
// 它对 MeshRenderer 生成 collider，而 Blender 导出的场景挂在 SkinnedMeshRenderer 上
// （Blender 一定会带一个 Armature 节点，哪怕没有骨骼）。所以
// "FBX 拖进场景 → 看着有、走上去直接穿过去掉下去"，这是导入模型当关卡时最常见的坑。
//
// 【为什么是菜单工具而不是运行时脚本】
// 摆放位置、缩不缩放、要不要替换现有的地面 —— 这些是**关卡设计决定**，该由人来做。
// 这个工具只负责那件纯机械、且必须做对的事：实例化 + 补碰撞体 + 自我验证。
//
// 【为什么它自带验证】
// "加了 MeshCollider" 不等于 "碰撞体在正确的位置"：
// SkinnedMeshRenderer 的顶点在骨骼空间，若 rootBone 不是它自己，
// 把 sharedMesh 直接塞给同物体的 MeshCollider 就会得到一个漂在别处的碰撞体 ——
// 而且不会有任何报错。所以这里加完之后从上方打一条射线自查，把结果写进日志。
//
// 用法：Unity 菜单栏 → yx3d → 切换导入场景 / 场景/接进来 / 撤掉

using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class Yx3dSceneTool
{
    /// <summary>要接入的模型。换场景时改这里（或复制一份这个文件）。</summary>
    private const string FbxPath = "Assets/exit-8.fbx";

    /// <summary>实例在场景里的名字。用它做"是否已经放过了"的判断。</summary>
    private const string InstanceName = "[Level] exit-8";

    /// <summary>现有地面在场景里的名字。放进来之后要把它关掉，否则两层地板会 z-fighting。</summary>
    private const string ExistingGroundName = "Ground";

    /// <summary>玩家在场景里的名字。接入之后要把它放到新地面上，否则会陷进地板或悬空。</summary>
    private const string PlayerObjectName = "Player";

    /// <summary>
    /// 玩家出生点的世界 XZ。
    ///
    /// 【为什么要有这个常量】换地面之后只把玩家的 **Y** 贴到地上是不够的 ——
    /// 玩家可能站在新场景里一处根本没通道的地方（实测踩到过：玩家被留在上一个场景
    /// 挑出来的 (-12, 16)，而那在旋转后的走廊里是虚空）。
    ///
    /// 这里填 (0, 2)：旋转 180° 之后，x=0 就是那条 26 米长直通道的中心线
    /// （实测中心 x=0.01，宽 3.9 米），而 z=2 这一处**地板上确实有面**
    /// （实测 z=0 处地板恰好缺了一块，FloorY 探到的是 y=3.09 的顶棚 —— 出生点落在洞里很难看）。
    ///
    /// 它和原场景的出生点很接近（原来 Player 就在 (0,0,0)），所以改回原场景也没问题。
    /// </summary>
    private static readonly Vector3 PlayerSpawnXZ = new Vector3(0f, 0f, 2f);

    /// <summary>补光用的平行光在场景里的名字。</summary>
    private const string FillLightName = "[Level] 补光";

    /// <summary>
    /// 接入时绕 Y 轴转多少度。
    ///
    /// 【为什么需要它 —— 实测出来的，不是设计出来的】
    /// 这条走廊是一条 **Z 形折线**（沿 Z 每 2 米量通道中心与宽度得到）：
    ///
    ///   z  4 ~  16   中心 x=-11.70   宽 3.9m   ← 北竖段
    ///   z  2 ~   4   中心 x= -5.85   宽 15.6m  ← 横段（这一行的"宽"是折线拐弯处的合计量）
    ///   z  0 ~ -26   中心 x=  0.00   宽 3.9m   ← 26 米长直段
    ///   z -26 ~ -28  中心 x=  5.85   宽 15.6m
    ///   z -30 ~ -36  中心 x= 11.70   宽 3.9m
    ///   z -38 ~ -40  中心 x= 20.13   宽 20.8m
    ///
    /// 出生点是世界原点，它恰好在**长直段（x=0）的北端**；而长直段指向 **-Z**。
    /// 玩家出生时 `PlayerData.CameraYaw` 初值是 0 —— 也就是**朝 +Z**：
    /// 不转的话一开局正对着 4.5 米外那个拐角墙，26 米的走廊全在背后。
    ///
    /// 绕 Y 转 180° 之后长直段变成 +Z，出生点仍然是原点（走廊在 z=0 处中心线
    /// 实测 x=0.00，绕原点转完还在原点），**游戏代码一行都不用改**。
    ///
    /// 换场景时把这一行一起改（或者删掉 —— 0 度就是不转）。
    /// </summary>
    private const float LevelEulerY = 180f;

    [MenuItem("yx3d/场景/接进导入的场景 (exit-8)", false, 100)]
    public static void PlaceMenu()
    {
        Debug.Log(Place(disableExistingGround: true));
    }

    [MenuItem("yx3d/场景/为导入场景补可行走范围（地板 + 边界）", false, 102)]
    public static void PlayableAreaMenu()
    {
        Debug.Log(AddPlayableArea());
    }

    [MenuItem("yx3d/场景/给导入场景补光（环境光 + 补光）", false, 103)]
    public static void LightingMenu()
    {
        Debug.Log(AddLighting());
    }

    [MenuItem("yx3d/场景/撤掉导入的场景 (exit-8)", false, 101)]
    public static void RemoveMenu()
    {
        Debug.Log(Remove());
    }

    /// <summary>
    /// 实例化导入的场景并补上碰撞体。返回一份报告（菜单会把它打进 Console；
    /// 批处理会把它写进文件 —— 两种入口共用同一段逻辑，免得"工具里能用、脚本里不能用"）。
    /// </summary>
    public static string Place(bool disableExistingGround)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("[yx3d 场景工具] 接入 " + FbxPath);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (prefab == null)
        {
            sb.AppendLine("✗ 找不到 " + FbxPath + " —— 先确认它已经导入。");
            return sb.ToString();
        }

        GameObject existing = FindIncludingInactive(InstanceName);
        if (existing != null)
        {
            sb.AppendLine("· 场景里已经有「" + InstanceName + "」，先执行「撤掉导入的场景」再放。");
            return sb.ToString();
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        if (inst == null)
        {
            sb.AppendLine("✗ 实例化失败。");
            return sb.ToString();
        }
        inst.name = InstanceName;
        inst.transform.rotation = Quaternion.Euler(0f, LevelEulerY, 0f);
        Undo.RegisterCreatedObjectUndo(inst, "接入导入的场景");
        sb.AppendLine("· 位置 " + inst.transform.position.ToString("F2")
                      + "，绕 Y " + LevelEulerY.ToString("0") + "°（让长直段朝 +Z，见 LevelEulerY 的注释）");

        // ——— 补碰撞体 ———
        int added = 0, already = 0, skipped = 0;
        Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            Mesh mesh = ResolveMesh(r);
            if (mesh == null) { skipped++; continue; }

            if (r.gameObject.GetComponent<Collider>() != null) { already++; continue; }

            MeshCollider mc = r.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            added++;
        }

        sb.AppendLine("· 渲染器 " + renderers.Length + " 个：新增 MeshCollider " + added
                      + "，已有 " + already + "，无网格跳过 " + skipped);

        // ——— 关掉原地面 ———
        if (disableExistingGround)
        {
            GameObject ground = FindIncludingInactive(ExistingGroundName);
            if (ground != null && ground.activeSelf)
            {
                ground.SetActive(false);
                sb.AppendLine("· 已停用现有地面「" + ExistingGroundName + "」（两层地板重叠会闪烁；" +
                              "确认新场景可用后可以把它删掉）");
            }
        }

        // ——— 把玩家放到新地面上 ———
        // 不做这一步的后果是实打实的：玩家方块中心在 y=0、半高 0.5，
        // 而旧地面顶面在 y=-1.02、新走廊地板在 y=0 —— 换地面之后玩家会**嵌进地板 0.5 米**。
        sb.AppendLine(PutPlayerOnGround());

        // ——— 自查 ———
        Bounds bounds = BoundsOf(inst);
        sb.AppendLine("· 尺寸 " + bounds.size.x.ToString("0.00") + " × " + bounds.size.y.ToString("0.00")
                      + " × " + bounds.size.z.ToString("0.00") + " 米，低点 y = " + bounds.min.y.ToString("0.000"));
        sb.AppendLine(Coverage(inst, includePlayableArea: false));
        sb.AppendLine("· 材质：实测 47 个全部是 Universal Render Pipeline/Lit（26 张贴图已绑定），" +
                      "URP 下不会变粉红，**不需要**逐张改 shader；要改的是参数，那才需要先 Extract Materials。");
        sb.AppendLine("· 光照：这条走廊有天花板，默认的方向光照不进室内 —— 需要另加顶灯或改用无阴影的补光。");

        EditorSceneManager.MarkSceneDirty(inst.scene.IsValid() ? inst.scene : UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    /// <summary>
    /// 给导入场景补一层**看不见的**可行走范围：一块地板 + 四面边界墙。
    ///
    /// 【为什么需要它 —— 实测数据】
    /// exit-8 看着是个室内空间，但它的几何其实很稀疏：
    ///   ① 在 XZ 平面上撒 315 个点从上往下打，**只有 53 个命中**（17%）；
    ///   ② 全部 22742 个三角面里，水平的只占 132 个（0.6%），其余 99.4% 都是竖直面。
    /// 也就是说：它是一组"墙/招牌/门"拼起来的布景，**没有连续的地板**。
    /// 补了 MeshCollider 也只是"能挡住墙"，玩家走两步照样踩空掉下去。
    ///
    /// 【为什么不可见】
    /// 场景自己那点地板还在。铺一块**渲染层**的地板会和它 z-fighting，
    /// 而这里要的只是"脚下有个面"，视觉交给场景本身。
    ///
    /// 【为什么边界必须封】落地面积只覆盖场景的一部分，边界之外是空的 ——
    /// 没有墙，玩家会一路走出场景边缘然后永远往下掉。
    /// </summary>
    public static string AddPlayableArea()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("[yx3d 场景工具] 补可行走范围");

        GameObject level = FindIncludingInactive(InstanceName);
        if (level == null)
        {
            sb.AppendLine("· 场景里没有「" + InstanceName + "」，先执行「接进导入的场景」。");
            return sb.ToString();
        }

        GameObject existing = FindIncludingInactive(AreaRootName);
        if (existing != null)
        {
            sb.AppendLine("· 已经有「" + AreaRootName + "」了，先撤掉再补。");
            return sb.ToString();
        }

        Bounds b = BoundsOf(level);
        const float margin = 1f;      // 外扩一点：贴着模型边界站会卡在墙上
        const float thickness = 0.2f;
        const float wallHeight = 4f;  // 比 3 米层高高一些，免得能看到墙顶外面

        GameObject root = new GameObject(AreaRootName);
        Undo.RegisterCreatedObjectUndo(root, "补可行走范围");

        // 地板：顶面正好落在场景最低点，和场景自己的地板同高
        float floorTop = b.min.y;
        AddBox(root.transform, "Floor",
                new Vector3(b.center.x, floorTop - thickness * 0.5f, b.center.z),
                new Vector3(b.size.x + margin * 2f, thickness, b.size.z + margin * 2f));

        float w = b.size.x + margin * 2f, d = b.size.z + margin * 2f;
        float halfH = wallHeight * 0.5f;
        float cy = floorTop + halfH;

        AddBox(root.transform, "Wall +X", new Vector3(b.center.x + w * 0.5f, cy, b.center.z),
               new Vector3(thickness, wallHeight, d + thickness * 2f));
        AddBox(root.transform, "Wall -X", new Vector3(b.center.x - w * 0.5f, cy, b.center.z),
               new Vector3(thickness, wallHeight, d + thickness * 2f));
        AddBox(root.transform, "Wall +Z", new Vector3(b.center.x, cy, b.center.z + d * 0.5f),
               new Vector3(w + thickness * 2f, wallHeight, thickness));
        AddBox(root.transform, "Wall -Z", new Vector3(b.center.x, cy, b.center.z - d * 0.5f),
               new Vector3(w + thickness * 2f, wallHeight, thickness));

        sb.AppendLine("· 已生成「" + AreaRootName + "」：地板 1 块 + 边界墙 4 面（都没有 Renderer，场景视图里看不见）");
        sb.AppendLine("· 范围 X " + (b.min.x - margin).ToString("0.0") + " ~ " + (b.max.x + margin).ToString("0.0")
                      + "，Z " + (b.min.z - margin).ToString("0.0") + " ~ " + (b.max.z + margin).ToString("0.0")
                      + "，地面高度 y = " + floorTop.ToString("0.000"));
        sb.AppendLine(Coverage(level, includePlayableArea: true));

        // 补完地板之后再放一次玩家：Place 那一步跑在它前面，
        // 如果出生点底下恰好是场景地板的一个缺口，那一步会找不到支撑面而放弃。
        sb.AppendLine(PutPlayerOnGround());

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    /// <summary>
    /// 给导入的场景补光。
    ///
    /// 【为什么必须有这一步 —— 实测，不是预防性写上】
    /// 只加碰撞体和地板的话，进 Play 会看到**走廊有一整面墙是纯黑**。
    /// 原因不是法线反了（加一盏灯它立刻亮起来，说明几何是好的），而是：
    /// ① 这条走廊有顶棚，Unity 默认的 Skybox 环境光照不进室内；
    /// ② 场景里只有一盏方向光（euler 50/330），它的入射方向只对口朝 +X 的那面墙，
    ///    另一面墙的 dot(N, L) < 0，在环境光≈0 的情况下就是纯黑。
    ///
    /// 所以补两样：
    ///   ① **环境光**改成 Flat —— 让"照不到的面"不再掉到 0，这是最主要的一味；
    ///   ② 一盏**不投影**的弱平行光当补光 —— 它只负责抬暗部，
    ///      打阴影反而会把主光的影子覆盖掉，所以 shadows 明确关掉。
    ///
    /// 【为什么不做天花灯】走廊模型里本来就有灯具网格，但那是子网格，
    /// 按位置自动摆灯需要先把它们识别出来 —— 属于下一步的活，这里先把"黑得看不见"解决掉。
    /// </summary>
    public static string AddLighting()
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("[yx3d 场景工具] 补光");

        sb.AppendLine("· 环境光：Mode " + RenderSettings.ambientMode
                      + " → Flat，颜色 → (0.22, 0.23, 0.26)");
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.22f, 0.23f, 0.26f);

        GameObject existing = FindIncludingInactive(FillLightName);
        if (existing != null)
        {
            sb.AppendLine("· 场景里已经有「" + FillLightName + "」，没重复加。");
        }
        else
        {
            GameObject fill = new GameObject(FillLightName);
            Undo.RegisterCreatedObjectUndo(fill, "补光");
            Light l = fill.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = new Color(0.80f, 0.85f, 1.00f);
            l.intensity = 0.55f;
            l.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(20f, 150f, 0f);
            sb.AppendLine("· 已加「" + FillLightName + "」：方向 (20, 150)、强度 0.55、**不投影**"
                          + "（它只抬暗部；打阴影会盖掉主光的影子）");
        }

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return sb.ToString();
    }

    private const string AreaRootName = "[Level] 可行走范围";

    private static void AddBox(Transform parent, string name, Vector3 center, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.size = size;      // 根节点 scale 是 1，所以局部尺寸就是世界尺寸
    }

    public static string Remove()
    {
        GameObject existing = FindIncludingInactive(InstanceName);
        GameObject area = FindIncludingInactive(AreaRootName);
        GameObject fill = FindIncludingInactive(FillLightName);

        if (existing == null && area == null && fill == null)
            return "[yx3d 场景工具] 场景里没有「" + InstanceName + "」。";

        if (fill != null) Undo.DestroyObjectImmediate(fill);
        if (area != null) Undo.DestroyObjectImmediate(area);
        if (existing != null) Undo.DestroyObjectImmediate(existing);

        // 把地面放回来 —— 撤掉场景之后没地板，玩家会一直往下掉
        GameObject ground = FindIncludingInactive(ExistingGroundName);
        if (ground != null && !ground.activeSelf) ground.SetActive(true);

        // 地面换了高度，玩家得跟着走，否则它会悬在（或陷进）新地面上
        string playerNote = PutPlayerOnGround();

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return "[yx3d 场景工具] 已移除「" + InstanceName + "」（及可行走范围、补光），并恢复原地面。\n"
               + playerNote
               + "\n· 注意：环境光仍是 Flat —— 它是**场景设置**不是物体，不做逆操作。" +
                 "要改回去：Window → Rendering → Lighting → Environment。";
    }

    /// <summary>
    /// 把玩家放到出生点、并贴合脚下的地面。
    ///
    /// 【为什么不能直接用 Physics.Raycast】它返回**最近**的命中，而这条走廊有天花板：
    /// 从 y=8 往下打，第一个命中的是 y=3.09 的顶棚 —— 玩家会被抬到天花板上。
    /// 这是实际踩到的坑（第一次跑就把玩家从 y=0 抬到了 3.587）。
    /// 所以这里用 RaycastAll，只取"不高于玩家上方 1 米"的那些命中里最高的一个 = 支撑面。
    ///
    /// 【为什么必须排除玩家自己】玩家身上有碰撞体，射线会打到它自己 ——
    /// 于是"修正"变成"每跑一次往上抬一点"。第二次踩到，玩家从 3.587 被抬到 4.487。
    /// </summary>
    private static string PutPlayerOnGround()
    {
        GameObject player = FindIncludingInactive(PlayerObjectName);
        if (player == null)
            return "· 场景里没有「" + PlayerObjectName + "」，玩家落点得自己拖（会陷进或悬在新地面上）。";

        Collider pc = player.GetComponent<Collider>();
        float half = pc != null ? pc.bounds.extents.y : 0.5f;
        Vector3 p = player.transform.position;

        Undo.RecordObject(player.transform, "把玩家放到地面上");

        // 先归位到出生点的 XZ —— 只贴地面的话，玩家会站在"新场景里恰好没通道"的地方
        float x = PlayerSpawnXZ.x, z = PlayerSpawnXZ.z;
        player.transform.position = new Vector3(x, p.y, z);

        Physics.SyncTransforms();
        RaycastHit[] hs = Physics.RaycastAll(new Vector3(x, p.y + 6f, z), Vector3.down, 30f);

        float support = float.MinValue;
        string who = null;
        for (int i = 0; i < hs.Length; i++)
        {
            if (hs[i].collider.transform.IsChildOf(player.transform)) continue;   // 别打到自己
            if (hs[i].point.y > p.y + 1.0f) continue;                              // 顶棚不是支撑面
            if (hs[i].point.y > support) { support = hs[i].point.y; who = hs[i].collider.name; }
        }

        if (support == float.MinValue)
            return "· 出生点 (" + x.ToString("0.0") + ", " + z.ToString("0.0") + ") 脚下 6 米内没有地面 —— " +
                   "玩家会掉下去，检查一下场景是不是放在了别处。";

        float want = support + half;
        player.transform.position = new Vector3(x, want, z);
        return "· 玩家 → (" + x.ToString("0.0") + ", " + want.ToString("0.000") + ", " + z.ToString("0.0") + ")"
               + "（原 y " + p.y.ToString("0.000") + "；脚下「" + who + "」顶面 y=" + support.ToString("0.000")
               + "，玩家半高 " + half.ToString("0.000") + "）";
    }

    private static Mesh ResolveMesh(Renderer r)
    {
        SkinnedMeshRenderer smr = r as SkinnedMeshRenderer;
        if (smr != null) return smr.sharedMesh;

        MeshFilter mf = r.GetComponent<MeshFilter>();
        return mf != null ? mf.sharedMesh : null;
    }

    private static Bounds BoundsOf(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);

        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    /// <summary>
    /// 按名字找物体，**包括被 SetActive(false) 的**。
    ///
    /// 【为什么不能用 GameObject.Find】它只搜**激活**的物体。
    /// 于是"放场景时把原地面关掉、撤场景时再打开"这条链会断在第二步 ——
    /// 关掉之后就再也找不到它，撤掉场景后地面上不回来，玩家一直往下掉。
    /// 这个是实测跑出来的：Place 之后 Ground.active=False，Remove 之后仍然是 False。
    /// </summary>
    private static GameObject FindIncludingInactive(string name)
    {
        UnityEngine.SceneManagement.Scene sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        GameObject[] roots = sc.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i].name == name) return roots[i];
            Transform t = FindDeep(roots[i].transform, name);
            if (t != null) return t.gameObject;
        }
        return null;
    }

    private static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        for (int i = 0; i < t.childCount; i++)
        {
            Transform r = FindDeep(t.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }

    /// <summary>
    /// 采样一遍，量出"这个导入场景到底有多少地方是能站的"。
    /// 放在 XZ 平面上按网格从上往下打射线，统计命中的最低面落在低处的比例。
    ///
    /// 【为什么必须用多点采样，而不是打一条】第一版这里只从包围盒中心打了一条，
    /// 结果是"没命中"—— 而碰撞体其实是对的（实测：顶点分布与射线命中分布完全一致）。
    /// 单点采样的结论会因为"那个点恰好是空的"而完全反过来。
    /// </summary>
    /// <param name="includePlayableArea">
    /// 把「可行走范围」也算作可站立面。补完范围之后再检查时必须打开它 ——
    /// 否则隐形地板会顶着"别的物体"的名头把每次射线都吃掉，
    /// 于是刚补完范围、报告里还在劝你去补范围。
    /// </param>
    private static string Coverage(GameObject level, bool includePlayableArea)
    {
        Bounds b = BoundsOf(level);
        Physics.SyncTransforms();

        GameObject area = includePlayableArea ? FindIncludingInactive(AreaRootName) : null;

        const int nx = 9, nz = 13;
        const float floorBand = 0.6f;      // 落在最低点以上 0.6 米内，就算"有地板"
        int total = nx * nz, hit = 0, floor = 0, foreign = 0;

        for (int ix = 0; ix < nx; ix++)
        {
            for (int iz = 0; iz < nz; iz++)
            {
                float x = Mathf.Lerp(b.min.x, b.max.x, (ix + 0.5f) / nx);
                float z = Mathf.Lerp(b.min.z, b.max.z, (iz + 0.5f) / nz);
                RaycastHit[] hs = Physics.RaycastAll(new Vector3(x, b.max.y + 2f, z), Vector3.down, b.size.y + 20f);
                if (hs.Length == 0) continue;

                float top = float.MaxValue;
                for (int i = 0; i < hs.Length; i++)
                {
                    Transform ct = hs[i].collider.transform;
                    bool mine = ct.IsChildOf(level.transform)
                                || (area != null && ct.IsChildOf(area.transform));
                    if (!mine) { foreign++; continue; }
                    if (hs[i].point.y < top) top = hs[i].point.y;
                }
                if (top == float.MaxValue) continue;

                hit++;
                if (top < b.min.y + floorBand) floor++;
            }
        }

        StringBuilder sb = new StringBuilder();
        sb.Append("· 踩空检查：撒 " + total + " 个点，落点 " + hit + "，其中在低处（可站）的 " + floor);
        if (foreign > 0) sb.Append("，被别的物体挡住 " + foreign + " 次");

        float ratio = floor / (float)total;
        if (includePlayableArea)
        {
            sb.Append(ratio >= 0.99f
                ? " —— 全覆盖，走到哪都站得住。"
                : " —— **还有 " + (total - floor) + " 个点会踩空**，检查一下可行走范围是不是没覆盖全。");
        }
        else if (ratio >= 0.5f)
        {
            sb.Append(" —— 地板覆盖良好，直接走没问题。");
        }
        else if (floor > 0)
        {
            sb.Append(" —— **大部分区域会踩空**。这个模型的几何很稀疏，执行" +
                      "「为导入场景补可行走范围」即可。");
        }
        else
        {
            sb.Append(" —— **没有任何地板**。玩家会直接掉下去，必须先补可行走范围。");
        }

        return sb.ToString();
    }
}
