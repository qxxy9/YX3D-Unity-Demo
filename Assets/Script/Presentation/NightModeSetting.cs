// L4 表现层 · 玩家对「黑夜模式」的选择（S112）
//
// 【为什么需要它】黑夜模式同时改了两件事：观感（压暗 + 遮蔽）和**地图结构**
// （把非守门排的 × 换成真实内容）。后者在生成地图时就已经定死，局中改不了 ——
// 所以这个开关必须在**开局之前**决定，玩家的选择要能跨场景、跨进程记住。
//
// 【为什么用 PlayerPrefs 而不是 MarkerStyle】MarkerStyle 是**开发者**的调参表
// （在 Project 窗口里，玩家看不到，也不该改）。玩家要的是一个"选项"：
// 这次想不想玩黑夜。两者是不同的东西，所以分开存：
//   MarkerStyle.nightMode = 这个玩法在项目里开不开放（开发者开关）
//   NightModeSetting.Enabled = 玩家这一次要不要它（玩家开关）
// 最终是否黑夜 = 两者都为真。任何一个关掉都不该硬拗成黑夜。
//
// 【为什么局内 F1 还能切】F1 切的是**观感**（压暗/遮蔽），不影响已经生成的地图 ——
// 想临时看清走廊时按一下，再按回去。它不写 PlayerPrefs：那是一次性的视线需求，
// 不该覆盖玩家在开始界面的选择。

using UnityEngine;

public static class NightModeSetting
{
    private const string PrefKey = "yx3d.nightMode";

    /// <summary>玩家是否要黑夜模式。默认开（与 MarkerStyle.nightMode 的默认一致）。</summary>
    public static bool Enabled
    {
        get { return PlayerPrefs.GetInt(PrefKey, 1) != 0; }
        set
        {
            PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
            // 立刻落盘：玩家可能选完直接关掉编辑器，不该丢掉这次选择。
            PlayerPrefs.Save();
        }
    }
}
