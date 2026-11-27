// 原型引导（临时脚手架）
//
// 为什么要有它：要验证的是"玩法闭环通不通"，而不是"场景搭得好不好"。
// 手改 SampleScene.unity（890 行 YAML）在 Unity 打开着的时候是危险动作 ——
// 所以这里改成运行时自举：如果场景里没有 GameFlowHost，就自动建一个。
//
// 于是整条链路**零手工步骤**就能跑：点 Play 即可（UI 也是运行时自建的，见 UiRoot）。
//
// 【什么时候删掉它】
// 真正开始搭场景（往场景里摆节点、UI、灯光）时，把 GameFlowHost 手工挂到场景对象上，
// 本类检测到已存在就什么都不做 —— 那时可以直接删掉这个文件。
//
// 【★ 2026-11-16 修：原来只在"启动时"自举，切场景回来就不建了】
//
// 症状：从 StartScene 点「继续」进 SampleScene —— 没有节点、没有 UI、相机停在一个怪角度。
//
// 原因：`RuntimeInitializeOnLoadMethod(AfterSceneLoad)` **每个进程只跑一次**。
// 第一次点 Play 时它建了宿主，所以一切正常；而 `SceneManager.LoadScene("SampleScene")`
// 是"再加载一次场景"，不会再触发这个初始化方法 —— 于是场景里没有任何东西去建宿主。
// 场景本身也不含 GameFlowHost（正因为它是运行时自举的，见文件头），
// 所以落地表现就是"场景加载成功、玩家能站着，但游戏流程根本不存在"。
//
// 修法：改成订阅 `SceneManager.sceneLoaded`（每次加载场景都会触发，**包括第一次**），
// 于是"从开始界面进游戏"和"直接点 Play"走的是同一条路。

using UnityEngine;
using UnityEngine.SceneManagement;

public static class PrototypeBootstrap
{
    public const string HostObjectName = "[yx3d] GameFlow";

    /// <summary>
    /// 订阅场景加载（在第一个场景加载**之前**订阅，否则首次加载会漏掉）。
    /// 用 -= / += 是防重复订阅：静态事件在域重载之间不会自动清空（关掉 Domain Reload 时尤其明显）。
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureHost();
    }

    private static void EnsureHost()
    {
        // 只对"能玩的场景"自举：没有 Player 的场景（资源包演示关、开始界面）不插手
        Player player = Object.FindObjectOfType<Player>();
        if (player == null) return;

        // 【S19】玩家身体也走同一条"零手工步骤"的路。
        // 为什么不让它挂在场景里的 Player 上：那样得手改 SampleScene.unity 的 YAML，
        // 而场景正被编辑器占用时改 YAML 是危险动作 —— 这正是本文件存在的理由。
        // 顺带它还负责藏掉场景里那个 1×1×1 的占位方块（第一人称下它挡住画面下半截）。
        if (player.GetComponent<PlayerBody>() == null)
        {
            player.gameObject.AddComponent<PlayerBody>();
        }

        if (Object.FindObjectOfType<GameFlowHost>() != null) return;

        GameObject go = new GameObject(HostObjectName);
        go.AddComponent<GameFlowHost>();

        Debug.Log("[yx3d] 场景里没有 GameFlowHost，已自动创建原型脚手架「" + HostObjectName + "」。");
    }
}
