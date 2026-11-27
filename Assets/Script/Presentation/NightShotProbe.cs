// L4 表现层 · 黑夜模式的自动出图探针（**只在编辑器里存在**）
//
// 【为什么需要它】
// 视觉参数（压暗到什么程度、多远开始看不见）无法用断言证明，只能看图。
// 而 MCP 桥接在 Play 模式下不响应，人肉截图每改一次都要走一遍
// "进 Play → 走到走廊中段 → 截图 → 退出"，迭代一次两分钟。
//
// 这个探针把一个开关放进 EditorPrefs：打开后下一次 Play 自动完成
//   "等场景就绪 → 截黑夜 → 关黑夜 → 截白天 → 退出 Play"
// 出图落在 _output/<日期>-night-mode/ 下，可以直接对比两张。
//
// 【为什么用 RuntimeInitializeOnLoadMethod 而不是挂在场景里】
// 场景里加对象会被烘焙/提交带进版本库，而且会忘。这里用代码自动注入 ——
// 不玩的时候把 EditorPrefs 关掉就等于不存在，场景文件一个字节都不动。
//
// 【为什么整个文件包在 #if UNITY_EDITOR 里】
// 它引用 UnityEditor（停 Play、写 EditorPrefs）。不包的话打包会编译失败。
// 包起来之后它连进包的资格都没有 —— 这正是想要的。

#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Yx3d.Content;
using Yx3d.Logic;
using Yx3d.Orchestration;

public static class NightShotProbe
{
    /// <summary>出图目录（相对项目根）。</summary>
    private const string OutputDir = "_output/2026-11-23-night-mode";

    /// <summary>
    /// 开关是**文件**而不是 EditorPrefs。
    ///
    /// 【踩过的坑】第一版用 EditorPrefs.SetBool 打开，结果一半的运行里探针根本没启动：
    /// 写 pref 的那一刻 Unity 正在重编译/域重载，写入被吞掉，而 Boot 读到的是 false。
    /// 文件没有这个问题 —— 磁盘上的状态与编辑器当前状态无关，域重载也不会丢。
    /// 用法：`touch _output/night-mode.on` 后进 Play；探针跑完会自己删掉它。
    /// </summary>
    /// <summary>项目根。**不能用 Directory.GetCurrentDirectory()** —— Play 时进程的 CWD
    /// 未必是工程目录（实测有一次就不是），于是开关文件"明明在"却读不到，探针静默不启动。</summary>
    private static string ProjectRoot
    {
        get { return Directory.GetParent(Application.dataPath).FullName; }
    }

    private static string SwitchPath
    {
        get { return Path.Combine(ProjectRoot, "_output/night-mode.on"); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        // 两个开关各自独立：夜景出图 / 遭遇出图。
        // 【为什么遭遇探针不共用 night-mode.on】用夜景那个开关会顺手跑完"夜/昼/火堆"三张，
        // 而遭遇探针截完就退出 —— 两个流程互斥，共用一个文件只会让人以为其中一个坏了。
        bool nightShot = File.Exists(SwitchPath);
        bool encounter = File.Exists(Path.Combine(ProjectRoot, "_output/encounter-probe.txt"));
        bool preview = File.Exists(Path.Combine(ProjectRoot, "_output/preview-probe.txt"))
                       || File.Exists(Path.Combine(ProjectRoot, "_output/cond-probe.txt"));

        if (!nightShot && !encounter && !preview) return;

        Debug.Log("[NightShot] 开关在（夜景=" + nightShot + " 遭遇=" + encounter + " 预览=" + preview
                  + "），开始出图。工程根=" + ProjectRoot);

        GameObject go = new GameObject("[NightShotProbe]");
        Object.DontDestroyOnLoad(go);
        go.AddComponent<Runner>();
    }

    private sealed class Runner : MonoBehaviour
    {
        private float _bootAt;
        private bool _started;

        private void Awake()
        {
            _bootAt = Time.unscaledTime;
            Debug.Log("[NightShot] Runner 起来了（对象存活）。");
        }

        /// <summary>
        /// 用 Update 轮询"场景准备好了没有"，而不是 Start 里 yield。
        ///
        /// 【为什么换掉协程】S114 实测：Boot 日志出来了，Runner 却一句都没输出，
        /// 也没有"场景里没有 XX"的报错 —— 说明协程根本没跑到第一句之后。
        /// 这个工程的 Play 是从 Temp/__Backupscenes 恢复场景的，AfterSceneLoad 的时机
        /// 比备份场景恢复更早，期间创建的对象/协程可能被一并清掉。
        /// 用 unscaledTime 轮询不依赖协程调度，也不受 timeScale 影响（战斗/过场会改它）。
        /// </summary>
        private void Update()
        {
            if (_started) return;
            if (Time.unscaledTime - _bootAt < 2.4f) return;

            _started = true;
            StartCoroutine(Flow());
        }

        private static object GetPrivate(object target, string field)
        {
            System.Reflection.FieldInfo f = target.GetType().GetField(field,
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return f != null ? f.GetValue(target) : null;
        }

        private static void SetPrivate(object target, string field, object value)
        {
            System.Reflection.FieldInfo f = target.GetType().GetField(field,
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (f != null) f.SetValue(target, value);
        }

        private IEnumerator Flow()
        {

            // ——— 遭遇探针（S114）———
            //
            // 【为什么需要它】加新敌人时要看"它在立牌上长什么样"。正常路径得打到第 2 层，
            // 而那要先打赢 boss —— 为了看一张图重打一遍不现实。
            // 这里把一场战斗直接推上去，截完就退出。
            //
            // 开关同样是文件：内容写遭遇 id，跑完自己删。这样同一段代码可以反复用来看任意一场。
            // ——— 卡面伤害预览探针（S114）———
            //
            // 要看的是"6 点伤害打在有易伤的敌人身上，卡面写 9（+3）"。
            // 真实操作是"拖一张牌到敌人身上"，钩子只认指针 —— 所以这里直接写拖拽态：
            //   _dragCard    = 手牌第一张攻击牌
            //   _dragPointer = 那只敌人在屏幕上的位置
            // 之后每帧的 SyncTargetHover / RefreshHandPreview 会按**真实那条路**刷新卡面。
            //
            // 【第一版为什么什么都截不到】它等固定 2.4 秒就假设战斗已就绪，
            // 而战斗入场要多久取决于上一帧在干什么 —— 拿不到 Combat 就直接空引用，
            // 协程静默结束（日志里连一行都没有）。现在改成轮询"战斗真的能出牌了"，
            // 并且每一步都留日志，出问题能一眼看出卡在哪。
            string previewReq = Path.Combine(ProjectRoot, "_output/preview-probe.txt");
            if (File.Exists(previewReq))
            {
                string enc = File.ReadAllText(previewReq).Trim();
                File.Delete(previewReq);

                GameFlowHost ph = FindObjectOfType<GameFlowHost>();
                if (ph != null && !string.IsNullOrEmpty(enc))
                {
                    // 【探针不许改玩家的存档】进战斗会触发 CombatNodeEntering 落盘
                    // （"我正压在这个节点上"），退出 Play 后档里就留着一个待打节点 ——
                    // 下次进游戏会直接恢复那场战斗，玩家莫名其妙被塞回一场仗。
                    // 实测踩过：探针跑完，下次 Play 直接进了 spore_solo，探针自己的 Post 被拒，
                    // 表现为"这次截不到图"。所以整段用备份包起来，结束时原样写回。
                    string savePath = SaveService.FilePath;
                    byte[] saveBackup = File.Exists(savePath) ? File.ReadAllBytes(savePath) : null;

                    // 光有备份不够：退出 Play 时 GameFlowHost 还会存一次，而那次可能晚于恢复。
                    // 从源头堵住写盘，才是真的"探针不碰存档"。
                    SaveService.Suppressed = true;

                    try
                    {
                        // 已经在一场战斗里（比如存档里还有待打节点）就直接用那一场，别硬 Post。
                        CombatManager existing = ph.Flow.Combat != null ? ph.Flow.Combat.Manager : null;
                        if (existing == null)
                        {
                            ph.Flow.Modes.Post(Yx3d.Orchestration.ModeRequest.EnterMode(
                                Yx3d.Orchestration.GameModeId.Combat, "probe",
                                Yx3d.Orchestration.ModePriority.MapNode,
                                new Yx3d.Orchestration.CombatEntryPayload("probe_node", enc)));

                            Debug.Log("[NightShot] 预览探针：已请求战斗 " + enc);
                        }
                        else
                        {
                            Debug.Log("[NightShot] 预览探针：已在一场战斗里，直接用。");
                        }

                    // 等"真的能出牌"（不是等一个猜出来的秒数）。
                    CombatManager cm = null;
                    float waitStart = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - waitStart < 8f)
                    {
                        yield return null;
                        cm = ph.Flow.Combat != null ? ph.Flow.Combat.Manager : null;
                        if (cm != null && cm.State != null && cm.PlayerTurnActive) break;
                    }

                    if (cm == null || cm.State == null || cm.State.Enemies.Count == 0)
                    {
                        Debug.LogError("[NightShot] 预览探针：战斗没起来（cm=" + (cm != null) + "）。");
                        Finish();
                        yield break;
                    }

                    Debug.Log("[NightShot] 预览探针：战斗就绪，手牌 " + cm.State.Hand.Count + " 张");

                    // 【S116 备注：条件伤害不做截图探针】
                    // 试过"直接 Hand.Clear() + Add 三张条件伤害牌"来截图，结果游戏在下一帧卡死：
                    // 手牌不是可以随手改的数组 —— 面板的 Sync、选牌待办、抽牌堆一致性都依赖它。
                    // 这类"数字对不对"改用断言验（场景 BB，跟执行器常量逐条对账），
                    // 截图只留给"观感"（数字是否显眼、文案是否被截断）。
                    // 敌人易伤 ×2 → 这是"×1.5"的来源。
                    // 【为什么不给玩家也挂虚弱】两个修正同乘会互相抵消（×1.5 ×0.75 = ×1.125），
                    // 截图上的数字几乎看不出变化 —— 验证一个修正时只上那一个。
                    cm.State.Enemies[0].AddStatus(StatusKind.Vulnerable, 2);

                    CardBoardView board = FindObjectOfType<CardBoardView>();
                    EnemyView enemyView = FindObjectOfType<EnemyView>();
                    // 【★ 不能用 Camera.main】战斗里画立牌的不是它（S51 换过），
                    // 用它算出来的屏幕坐标落在屏幕最底下（实测 y=3.95），
                    // 于是 EnemyView.Pick 什么都命中不到 —— 表现为"易伤不生效"。
                    Camera cam = UiRoot.ActiveCamera();

                    if (board == null || enemyView == null || cam == null)
                    {
                        Debug.LogError("[NightShot] 预览探针：缺面板/敌人/相机（board=" + (board != null)
                                       + " enemy=" + (enemyView != null) + " cam=" + (cam != null) + "）。");
                        Finish();
                        yield break;
                    }

                    // 手牌里第一张"伤害类"的牌 —— 拿它的 CardView 来拖。
                    CardHandView hand = GetPrivate(board, "_hand") as CardHandView;
                    CardView dragView = null;
                    for (int i = 0; i < cm.State.Hand.Count; i++)
                    {
                        CardView v = hand != null ? hand.ViewAt(i) : null;
                        if (v == null || v.Spec == null) continue;
                        if (v.Spec.Effects != null && v.Spec.Effects.Count > 0
                            && v.Spec.Effects[0].Kind == EffectKind.Damage)
                        {
                            dragView = v;
                            break;
                        }
                    }

                    if (dragView == null)
                    {
                        Debug.LogError("[NightShot] 预览探针：手牌里没有伤害牌。");
                        Finish();
                        yield break;
                    }

                    // 【瞄准点不能拍脑袋】Pick 走的是物理射线，必须真的打到立牌的 Collider。
                    // 第一版用"根节点 + 上 1.0 米"，诵者那张被顶到 Collider 之外，
                    // 射线一路打空 —— 敌人明明挂着易伤，卡面仍是 6（只有基础值）。
                    // 这里在屏幕竖直方向上扫几个点，谁命中就用谁。
                    // 立牌有出场动画（缩放 0.55→1 + 上浮），Collider 跟着缩放走 ——
                    // 战斗刚就绪时它还没"站定"，射线打上去是空的。先等它一下。
                    yield return new WaitForSecondsRealtime(1.4f);

                    Vector3 sp = cam.WorldToScreenPoint(enemyView.transform.position + Vector3.up * 0.7f);
                    Vector2 aimPoint = new Vector2(sp.x, sp.y);

                    for (float dy = -120f; dy <= 120f; dy += 10f)
                    {
                        Vector2 probe = new Vector2(sp.x, sp.y + dy);
                        if (EnemyView.Pick(cam, probe) == enemyView) { aimPoint = probe; break; }
                    }

                    SetPrivate(board, "_dragCard", dragView);
                    SetPrivate(board, "_dragPointer", aimPoint);

                    // 【★ 少了这一行，前面全都白做】SyncTargetHover 只在 `_awaitingTarget`
                    // 为真时才去 pick 敌人；真实拖拽是 OnCardDragBegan 顺手把它置真的，
                    // 而这里是直接写私有字段 —— 不补这一句，指针位置再准也永远命中不到，
                    // 表现为"易伤明明挂上了，卡面还是只加力量的那 +2"。
                    SetPrivate(board, "_awaitingTarget", true);

                    Debug.Log("[NightShot] 预览探针：拖拽 " + dragView.Spec.DisplayName
                              + " → " + enemyView.CombatantId + " @ " + aimPoint
                              + " 命中=" + (EnemyView.Pick(cam, aimPoint) == enemyView));

                    yield return null;
                    yield return null;
                    yield return new WaitForSecondsRealtime(0.5f);
                    yield return Shot("preview_damage");

                    Debug.Log("[NightShot] 卡面预览探针：" + enc);
                    }
                    finally
                    {
                        // 无论中间哪一步失败都把档写回去 —— 探针是"看一眼"，不是"玩一局"。
                        try
                        {
                            if (saveBackup != null) File.WriteAllBytes(savePath, saveBackup);
                            else if (File.Exists(savePath)) File.Delete(savePath);
                        }
                        catch { /* 存档恢复失败不该拦住退出 */ }
                        finally { SaveService.Suppressed = false; }
                    }
                }

                Finish();
                yield break;
            }

            string encounterReq = Path.Combine(ProjectRoot, "_output/encounter-probe.txt");
            if (File.Exists(encounterReq))
            {
                string encounterId = File.ReadAllText(encounterReq).Trim();
                File.Delete(encounterReq);

                GameFlowHost probeHost = FindObjectOfType<GameFlowHost>();
                if (probeHost != null && !string.IsNullOrEmpty(encounterId))
                {
                    probeHost.Flow.Modes.Post(Yx3d.Orchestration.ModeRequest.EnterMode(
                        Yx3d.Orchestration.GameModeId.Combat, "probe",
                        Yx3d.Orchestration.ModePriority.MapNode,
                        new Yx3d.Orchestration.CombatEntryPayload("probe_node", encounterId)));

                    // 立牌有出场动画（缩放 + 上浮），等它站定再截，否则拍到半截。
                    yield return new WaitForSeconds(2.4f);
                    yield return Shot("act2_" + encounterId);

                    Debug.Log("[NightShot] 遭遇探针：" + encounterId);
                }
                else
                {
                    Debug.LogWarning("[NightShot] 遭遇探针：场景里没有 GameFlowHost，或 id 为空。");
                }

                Finish();
                yield break;
            }

            NightModeDirector night = FindObjectOfType<NightModeDirector>();
            if (night == null)
            {
                Debug.LogError("[NightShot] 场景里没有 NightModeDirector —— 黑夜模式根本没建起来。");
                Finish();
                yield break;
            }

            Dump("night_on");
            yield return Shot("night_on");
            yield return new WaitForSeconds(0.4f);

            // ——— 揭晓演出连拍（S112）———
            // 演出只有 0.42 秒，人工截图必然错过。这里把这 0.42 秒切 4 张：
            // 0 = 压扁前、1 = 压扁中、2 = 换图瞬间、3 = 弹出后。
            //
            // 【为什么不搬节点】第一版把它搬到相机前 4 m 再播，结果那块碑在画面里
            // 既小又偏，四张连拍看不出差别。改成"挑离玩家最近的那块、原地播"——
            // 它本来就在视野正中偏下，连拍才看得出换图。
            Camera revealCam = FindObjectOfType<Camera>();
            NodeView revealTarget = null;

            if (revealCam != null)
            {
                float best = float.MaxValue;
                foreach (NodeView v in FindObjectsOfType<NodeView>())
                {
                    if (v == null || v.IsRevealed) continue;

                    float d = Vector3.Distance(v.transform.position, revealCam.transform.position);
                    if (d < best) { best = d; revealTarget = v; }
                }
            }

            if (revealTarget != null)
            {
                revealTarget.PlayReveal();

                for (int i = 0; i < 4; i++)
                {
                    ScreenCapture.CaptureScreenshot(
                        Path.Combine(ProjectRoot, OutputDir, "reveal_" + i + ".png"), 1);
                    yield return null;
                    yield return new WaitForSeconds(0.075f);
                }

                Debug.Log("[NightShot] 揭晓连拍 4 张，目标=" + revealTarget.gameObject.name
                          + " 结束后 revealed=" + revealTarget.IsRevealed);
            }
            else
            {
                Debug.LogWarning("[NightShot] 没有未揭晓的节点，跳过揭晓连拍。");
            }

            yield return new WaitForSeconds(0.4f);

            // 第三张：把火堆搬到眼前，验证它"真的在照亮周围"，
            // 而不只是"没有被我压暗"。搬运节点不影响逻辑（退出 Play 会还原场景）。
            Light glow = FindGlowLight();
            if (glow != null)
            {
                NodeView nv = glow.GetComponentInParent<NodeView>();
                Camera cam = FindObjectOfType<Camera>();
                if (nv != null && cam != null)
                {
                    Vector3 ahead = cam.transform.position + cam.transform.forward * 5f;
                    nv.transform.position = new Vector3(ahead.x, nv.transform.position.y, ahead.z);
                }

                yield return new WaitForSeconds(0.8f);
                Dump("rest");
                yield return Shot("night_rest");
            }
            else
            {
                Debug.LogWarning("[NightShot] 没找到火堆点光 —— SetGlow 没生效。");
            }
            // 关掉黑夜拍第二张：两张同机位对比，才能判断"压暗是不是过了"。
            night.SnapTo(false);
            yield return new WaitForSeconds(1.0f);
            Dump("night_off");
            yield return Shot("night_off");

            Debug.Log("[NightShot] 出图完成：黑夜 darkness=" + night.Darkness.ToString("0.00")
                      + "（两张图在 " + OutputDir + "）");
            Finish();
        }

        /// <summary>
        /// 把每个节点的"距离 / 实际可见度 / 压暗系数"打出来。
        ///
        /// 【为什么不能只靠看图】
        /// 透视会把 20 米压成巴掌大，截图里"远处还有个小点"到底是 8 米还是 18 米，
        /// 肉眼说不准。把数字打出来才能判断：11 米外那几块牌子的 alpha 是不是真的 0。
        /// 字段是 private，所以走反射 —— 探针只在编辑器里跑，不值得为它开后门。
        /// </summary>
        private void Dump(string tag)
        {
            // 不用 Camera.main：本工程的相机 tag 不保证是 MainCamera，
            // 而 Camera.main 返回 null 时这个函数会静默跳过 —— 表现为"探针跑了但没日志"，
            // 让人误以为是 Dump 没被调用（第一次就踩了这个坑）。
            Camera cam = FindObjectOfType<Camera>();
            if (cam == null)
            {
                Debug.LogWarning("[NightShot] 场景里没有相机，跳过 dump。");
                return;
            }

            Vector3 p = cam.transform.position;
            NodeView[] views = FindObjectsOfType<NodeView>();

            FieldInfo alphaField = typeof(NodeView).GetField("_nightAlpha",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo tintField = typeof(NodeView).GetField("_nightTint",
                BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo revealField = typeof(NodeView).GetField("_revealed",
                BindingFlags.NonPublic | BindingFlags.Instance);

            float[] dist = new float[views.Length];
            for (int i = 0; i < views.Length; i++)
            {
                Vector3 q = views[i] != null ? views[i].transform.position : p;
                float dx = q.x - p.x;
                float dz = q.z - p.z;
                dist[i] = Mathf.Sqrt(dx * dx + dz * dz);
            }

            // 按距离从近到远 —— 日志要能一眼看出"哪个距离段开始看不见"。
            System.Array.Sort(dist, views);

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            NightModeDirector night = FindObjectOfType<NightModeDirector>();
            sb.Append("[NightShot][").Append(tag).Append("] darkness=")
              .Append(night != null ? night.Darkness.ToString("0.00") : "无")
              .Append(" 节点 ").Append(views.Length).Append(" 个（近→远）：");

            for (int i = 0; i < views.Length; i++)
            {
                NodeView v = views[i];
                if (v == null) continue;

                float a = alphaField != null ? (float)alphaField.GetValue(v) : -1f;
                float t = tintField != null ? (float)tintField.GetValue(v) : -1f;
                bool revealed = revealField == null || (bool)revealField.GetValue(v);

                sb.Append("\n  ").Append(v.gameObject.name)
                  .Append("  d=").Append(dist[i].ToString("0.0")).Append("m")
                  .Append("  alpha=").Append(a.ToString("0.00"))
                  .Append("  tint=").Append(t.ToString("0.00"))
                  .Append("  ").Append(revealed ? "真" : "碑");
            }

            Debug.Log(sb.ToString());
        }

        private static Light FindGlowLight()
        {
            Light[] lights = FindObjectsOfType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Point) return lights[i];
            }
            return null;
        }

        private IEnumerator Shot(string name)
        {
            string dir = Path.Combine(ProjectRoot, OutputDir);
            Directory.CreateDirectory(dir);

            string path = Path.Combine(dir, name + ".png");
            ScreenCapture.CaptureScreenshot(path, 1);
            yield return null;     // 截图在帧末写入
            yield return null;
            yield return null;

            Debug.Log("[NightShot] " + path + " 存在=" + File.Exists(path));
        }

        private void Finish()
        {
            // 只跑一次：删掉开关文件再退出 Play。否则下次进 Play 又会自动截图 + 退出，
            // 表现为"一按 Play 就闪退"，很难联想到是探针干的。
            try { if (File.Exists(SwitchPath)) File.Delete(SwitchPath); }
            catch { /* 删不掉也不该让 Play 卡住 */ }

            EditorApplication.isPlaying = false;
        }
    }
}
#endif
