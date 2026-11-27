// L3 编排层 · 回合节奏旋钮（S37）
//
// 【为什么单独抽出来】节奏是"逻辑层的时长"，不是"表现层的数值"：
// 阶段机要知道自己该停多久，但它不该去读 Unity 的资产（那会让无头测试依赖 Resources）。
//
// 这里只放默认值；表现层启动时用 MarkerStyle 覆盖一次。无头测试不覆盖，
// 永远拿到这里的默认值，行为可预期。

namespace Yx3d.Orchestration
{
    public static class TurnTempo
    {
        /// <summary>「回合结束」阶段的时长（秒）。</summary>
        public static float TurnEndSeconds = 0.35f;

        /// <summary>「敌人回合」的最短时长（秒）。</summary>
        public static float EnemyTurnSeconds = 0.55f;

        /// <summary>回到默认值（测试之间互相污染时用）。</summary>
        public static void Reset()
        {
            TurnEndSeconds = 0.35f;
            EnemyTurnSeconds = 0.55f;
        }
    }
}
