// L4 表现层 · 敌人配色的纯规则（**不 using UnityEngine**）
//
// 【抽出来的理由（与 EnemyPoseMath / CardGridLayout 同一个模式）】
// "同种敌人长得一样、异种才换色"这条规则看着简单，但它有一个不显眼的陷阱：
// 一旦按**下标**配色（`palette[i]`），同种双敌就会一个红一个紫 ——
// 而那等于告诉玩家"它们不一样"，与配色本身的语义自相矛盾。
//
// 它是纯字符串运算，所以抽出来让 Tools/HeadlessSim 编译它、用断言钉住，
// 而不是靠"Play 的时候看一眼" —— 后者恰好是最容易漏掉同种多敌的地方
// （要看出来得先凑出一场同种双敌）。
//
// 只吃 string，连 L1 类型都不依赖：最简签名 = 最好断言。

using System.Collections.Generic;

public static class EnemyPaletteMath
{
    /// <summary>
    /// 第 index 个敌人该用哪个色号。
    ///
    /// 规则：按"该种类**第几次出现**"分配 ——
    ///   同种的几只拿到同一个色号（长得一样），异种按首次出现的顺序各拿一个。
    ///
    /// [黏液怪, 孢子兽, 黏液怪] → 0, 1, 0
    /// [黏液怪, 黏液怪]         → 0, 0
    ///
    /// 调用方拿它去索引调色板（并对调色板长度取模，见 GameFlowHost.EnemyPalette）。
    /// index 越界时返回 0 —— 配色不该让整场战斗崩掉。
    /// </summary>
    public static int ColorSlot(IReadOnlyList<string> speciesIds, int index)
    {
        if (speciesIds == null || index < 0 || index >= speciesIds.Count) return 0;

        string species = speciesIds[index];
        int slot = 0;

        for (int k = 0; k < speciesIds.Count; k++)
        {
            if (k == index) return slot;

            // 同种在前面已经出现过 → 色号不变（这正是"同种同色"的落地）
            if (speciesIds[k] == species) return slot;

            // 前面出现了一个新种类 → 占掉一个色号
            slot++;
        }

        return slot;
    }
}
