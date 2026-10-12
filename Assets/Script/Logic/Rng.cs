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
            _state = (uint)seed;
            if (_state == 0u) _state = 0x9E3779B9u;   // 0 是 LCG 的不动点，避开
        }

        /// <summary>数值取自 Numerical Recipes 的 32 位 LCG。</summary>
        private uint NextUInt()
        {
            _state = _state * 1664525u + 1013904223u;
            return _state;
        }

        /// <summary>[0, maxExclusive) 内的整数。</summary>
        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;
            return (int)(NextUInt() % (uint)maxExclusive);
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
