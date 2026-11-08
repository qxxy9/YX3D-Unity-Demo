// 编辑器 · 启动时自动打开主场景
//
// 【为什么需要这个 —— 2026-10-21 的真实事故】
// 有人打开工程，发现层级视图是空的、按 Play 什么都不发生，第一反应是"场景和玩法全丢了"。
// 实际什么都没丢：`Library/LastSceneManagerSetup.txt` 里是 `sceneSetups: []`，
// 也就是 **Unity 这次启动时没有打开任何场景** —— 它给的是一个 Untitled 空场景。
//
// 【为什么会变成空】`Library` 是可重建的缓存目录，清过一次之后这个"上次打开的场景"记录就没了；
// 而每次 `-batchmode -executeMethod ... -quit` 跑完退出时，也会把它写成空。
// 这个工程有 `Tools/verify.sh` 与成批的探针，批处理跑得非常频繁 —— 于是这件事会反复发生。
//
// 【为什么要写成脚本而不是"记住自己点一下"】
// 这类故障的特征是：**表现像灾难，成因是零**。它每次都消耗一次"是不是我把工程搞坏了"的惊吓，
// 而修它的成本是三行判断。凡是"表现比成因严重"的重复故障，都该被自动化掉。
//
// 【边界：什么时候不介入】
//   ① 批处理模式（Application.isBatchMode）—— 探针自己会 OpenScene，别抢；
//   ② 已经在播 Play 模式；
//   ③ 当前已经有场景（activeScene.path 非空）—— 用户开着别的场景就别动；
//   ④ 主场景文件不存在（工程被裁剪过 / 新建工程）—— 只在 Console 提示，不强行打开。

#if UNITY_EDITOR

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Yx3d.EditorTools
{
    [InitializeOnLoad]
    public static class StartupSceneOpener
    {
        /// <summary>工程唯一的主场景。放在 Build Settings 里的就是它。</summary>
        public const string MainScenePath = "Assets/Scenes/SampleScene.unity";

        static StartupSceneOpener()
        {
            // 静态构造发生在域重载时（含每次改完脚本）。那时资源库可能还没就绪，
            // 直接 OpenScene 会拿到半初始化的状态，所以推迟到第一帧。
            EditorApplication.delayCall += TryOpen;
        }

        private static void TryOpen()
        {
            if (Application.isBatchMode) return;                       // ①
            if (EditorApplication.isPlayingOrWillChangePlaymode) return; // ②

            // ③ 已有场景就不管。注意：Untitled 场景的 path 是空字符串，
            // 而不是 null —— 两者都要当"没有场景"处理。
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && !string.IsNullOrEmpty(active.path)) return;

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MainScenePath) == null)  // ④
            {
                Debug.LogWarning("[启动场景] 找不到主场景 " + MainScenePath
                                 + "，请手动打开一个场景。");
                return;
            }

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            Debug.Log("[启动场景] 启动时没有打开任何场景，已自动打开 " + MainScenePath);
        }
    }
}

#endif
