// L1 逻辑层 · 种子化随机（纯 C#）
//
// 铁律：业务代码禁止调 Random —— 一律走这里，保证同一 seed 可复现。
// 之所以自己写 LCG 而不是用 System.Random：System.Random 的实现跨 .NET 版本变过，
// 换运行时（Mono / IL2CPP / dotnet）可能给出不同序列，headless 与 Unity 就对不上了。

using System.Collections.Generic;

namespace Yx3d.Logic
{
    public sealed class Rng
    {
        private uint _state;

        public int Seed { get; private set; }

        public Rng(int seed)
        {
            Seed = seed;
            _state = Mix((uint)seed);
            if (_state == 0u) _state = 0x9E3779B9u;   // 0 是 LCG 的不动点，避开
        }

        /// <summary>
        /// 32 位混淆（murmur3 的 finalizer）。**种子必须先过这一道。**
        ///
        /// 【为什么不能直接拿种子当初值 —— 2026-10-17 实测发现】
        /// 局内的种子不是随机的，而是**顺序**的：`Run.Seed + CombatCount * 101`。
        /// 相邻种子的 LCG 首输出只差 101×1664525，落在相近的位型上；
        /// 于是第 1、2、3 场战斗的洗牌结果彼此相关 —— 玩家会隐约觉得
        /// "这几场起手总差不多"，而代码里读不出任何问题。
        /// 过一道 finalizer 之后，种子相邻 1 也等于毫无关系。
        /// </summary>
        private static uint Mix(uint x)
        {
            x ^= x >> 16;
            x *= 0x7FEB352Du;
            x ^= x >> 15;
            x *= 0x846CA68Bu;
            x ^= x >> 16;
            return x;
        }

        /// <summary>数值取自 Numerical Recipes 的 32 位 LCG。</summary>
        private uint NextUInt()
        {
            _state = _state * 1664525u + 1013904223u;
            return _state;
        }

        /// <summary>
        /// [0, maxExclusive) 内的整数。
        ///
        /// 【★ 2026-10-17 修：原先写的是 `NextUInt() % maxExclusive`，这是有偏的】
        /// LCG 模 2^32 的**低位周期极短**（第 k 位的周期是 2^(k+1)），而 `% 100` 这类运算
        /// 主要吃低位 —— 于是"按固定节奏连续取几个随机数"会落进规律的位型里。
        /// 实测（真实节奏：每排先取 1 次、每个槽位再取 2 次）：
        ///   设定 40% 的事件，实际抽出 **66.7%**；
        ///   7 张牌洗牌后"第一张是谁"的 4000 次分布是 915 / 919 / 612 / 229 / 566 / 180 / 579
        ///   （均匀应是各约 571）—— **牌堆根本没洗匀**，而且一句错都不报。
        ///
        /// 现在改成 32 位乘移（Lemire）：`(state * n) >> 32`。
        /// 它等价于"把 state 归一化成 [0,1) 再乘 n"，天然只用**高位**，
        /// 既没有取模偏置，也不需要拒绝采样（不会出现"某次抽取不消耗随机数"的分支）。
        /// 实测百万次 NextInt(100) 卡方 103.4（自由度 99，临界值约 124）。
        ///
        /// 【为什么不动 LCG 本身】乘法/增量换掉会让所有历史种子的序列全变，
        /// 而 LCG 的**高位**质量本来够用 —— 问题一直只在"取了低位"。
        /// </summary>
        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;

            // 两个 uint 相乘用 ulong 接住（32×32 → 64），再右移 32 位取高半部分。
            return (int)(((ulong)NextUInt() * (ulong)(uint)maxExclusive) >> 32);
        }

        /// <summary>Fisher-Yates 洗牌，原地。</summary>
        public void Shuffle<T>(IList<T> list)
        {
            if (list == null) return;
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = NextInt(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        public override string ToString()
        {
            return "Rng(seed=" + Seed + ")";
        }
    }
}
