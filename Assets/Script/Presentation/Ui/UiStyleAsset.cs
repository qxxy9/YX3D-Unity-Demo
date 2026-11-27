// L4 表现层 · UI 主题资产（S55）
//
// 【它解决什么】现在"整体观感"散落在 20 个视图文件里：字号 13/14/15/17/22/24/46 各写各的，
// 面板圆角 6/7/10/12/14 各写各的，血/护甲/能量/金币四色各定义一个 static readonly。
// 想调"字大一点""圆角软一点"要改十几处、重编译、再看效果。
//
// 【为什么不是"把所有颜色搬进来"】查过一遍：颜色字面量最高只重复 3 次 ——
// 说明不存在"公共色"，只有各视图微调出的不同深浅（白色描边有 0.10/0.12/0.14/0.16/0.22 五档，
// 那是**分层**，不是重复）。硬统一会让层级感消失。
// 所以这里只放两类：
//   1. 三个全局缩放（字号 / 圆角 / 描边宽）—— 唯一真正"一处改、全局动"的东西
//   2. 少数语义强调色（卡牌类型色、血量、护甲、能量、金币）—— 玩家最常看、最想调的
//
// 【为什么不做成"结构可配置"】结构（谁在哪、谁跟着谁）留在代码里才能被 review 和 diff。
// 这张表只管数值。见 S55 讨论：面板不搬场景/prefab 的理由。
//
// 【资产缺失时的行为】UiTheme 全部回退到本文件里的默认值 —— 删掉资产游戏照常跑，
// 只是调不动。这是"可选的调参入口"，不是"必需的依赖"。

using UnityEngine;

[CreateAssetMenu(menuName = "yx3d/UI 主题", fileName = "UiStyle")]
public sealed class UiStyleAsset : ScriptableObject
{
    [Header("全局缩放（1 = 原始大小）")]
    [Tooltip("所有字号乘以它。0.9 整体缩小、1.1 整体放大。")]
    [Range(0.7f, 1.6f)] public float fontScale = 1f;

    [Tooltip("所有面板/框的圆角半径乘以它。0 = 全直角，1.5 = 更圆润。")]
    [Range(0f, 2f)] public float cornerScale = 1f;

    [Tooltip("描边宽度乘以它。影响面板边框与能量环。")]
    [Range(0.5f, 2f)] public float edgeScale = 1f;

    [Header("卡牌类型色")]
    public Color cardAttack = new Color(0.85f, 0.35f, 0.19f);
    public Color cardSkill = new Color(0.22f, 0.54f, 0.87f);
    public Color cardPower = new Color(0.50f, 0.47f, 0.87f);
    public Color cardEvent = new Color(0.39f, 0.60f, 0.13f);

    [Header("战斗 HUD")]
    [Tooltip("血量条的高位色。低于 30% 时会自动变亮（那个行为写在代码里，不在这里）。")]
    public Color hp = new Color(0.78f, 0.25f, 0.22f);

    public Color block = new Color(0.30f, 0.53f, 0.78f);
    public Color energy = new Color(0.93f, 0.74f, 0.32f);
    public Color gold = new Color(0.96f, 0.80f, 0.36f);
}
