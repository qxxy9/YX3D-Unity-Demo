// L4 工具 · 生成「开始场景」（S68）
//
// 【为什么用菜单生成，而不是手写 .unity】场景是 YAML + GUID 的混合物，
// 手写一次能跑、改一次就错。让 Unity 自己建：它会把 MonoBehaviour 的脚本 GUID 写对。
//
// 【为什么是 Additive】当前打开的场景不能被关掉 —— 这个菜单是给"开发者正开着
// SampleScene"的情况用的。Additive 建、存、再 CloseScene，前后当前场景不受影响。
//
// 生成结果：
//   Assets/Scenes/StartScene.unity   只有一个空物体（挂 StartSceneHost）+ 一台纯色相机
//   Build Settings                   StartScene 第 0 个，SampleScene 第 1 个
//                                    （顺序有意义：打包后启动的是第 0 个）

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class StartSceneGenerator
{
    private const string ScenePath = "Assets/Scenes/StartScene.unity";
    private const string GameScenePath = "Assets/Scenes/SampleScene.unity";

    [MenuItem("yx3d/生成开始场景（S68）")]
    public static void Generate()
    {
        if (!Directory.Exists("Assets/Scenes")) Directory.CreateDirectory("Assets/Scenes");

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);

        // 相机：没有相机时 Unity 会警告 "No cameras rendering"，且背景色不确定。
        // 纯色 + 深底：开始界面的黑幕是 0.97 alpha，底下这一层负责"剩下那 3%"。
        GameObject camGo = new GameObject("Main Camera", typeof(Camera));
        SceneManager.MoveGameObjectToScene(camGo, scene);
        camGo.tag = "MainCamera";

        Camera cam = camGo.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.045f, 0.043f, 0.055f, 1f);
        cam.orthographic = true;
        camGo.transform.position = new Vector3(0f, 0f, -10f);

        // 唯一的逻辑对象。Canvas / EventSystem / 字体全部由 UiRoot 运行时自建。
        GameObject host = new GameObject("StartSceneHost", typeof(StartSceneHost));
        SceneManager.MoveGameObjectToScene(host, scene);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorSceneManager.CloseScene(scene, true);

        EnsureBuildSettings();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[开始场景] 已生成 " + ScenePath + "，并写入 Build Settings（第 0 位）。");
    }

    private static void EnsureBuildSettings()
    {
        List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>();

        // 先放开始场景，再放游戏场景；其它（如果有）原样跟在后面。
        list.Add(new EditorBuildSettingsScene(ScenePath, true));
        list.Add(new EditorBuildSettingsScene(GameScenePath, true));

        EditorBuildSettingsScene[] old = EditorBuildSettings.scenes;
        for (int i = 0; i < old.Length; i++)
        {
            if (old[i].path == ScenePath || old[i].path == GameScenePath) continue;
            list.Add(old[i]);
        }

        EditorBuildSettings.scenes = list.ToArray();
    }
}
