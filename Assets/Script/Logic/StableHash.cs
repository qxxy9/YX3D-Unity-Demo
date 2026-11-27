// L0 通用 · 稳定字符串哈希（纯 C#）
//
// 【为什么不能用 string.GetHashCode()】它在 .NET Core / .NET 5+ 里**每个进程随机化种子**，
// 同一个 "node_r3c" 这次运行得到 12345、下次得到 -98765。一旦它参与"战斗种子派生"，
// 后果是：退出重进后同一场战斗的洗牌**变了**，而"同种子同一场"是存档能不能用的前提。
//
// 【为什么不用 Unity 的 Hash128 / Animator.StringToHash】那是引擎类型，
// 逻辑层不许引（Yx3d.Logic.asmdef 的 noEngineReferences），而且引擎版本间也不保证稳定。
//
// 所以自己实现 FNV-1a：11 行、无分配、跨平台跨版本恒定，正是"种子派生"需要的东西。

namespace Yx3d.Logic
{
    public static class StableHash
    {
        private const uint FnvOffset = 2166136261u;
        private const uint FnvPrime = 16777619u;

        /// <summary>FNV-1a 32 位。空字符串返回 0（调用方据此退回别的派生方式）。</summary>
        public static int Of(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;

            uint hash = FnvOffset;
            for (int i = 0; i < text.Length; i++)
            {
                // 逐字节喂（char 取低 8 位 + 高 8 位），避免中文/宽字符只占一个字节导致碰撞聚集。
                char c = text[i];
                hash = (hash ^ (byte)(c & 0xFF)) * FnvPrime;
                hash = (hash ^ (byte)((c >> 8) & 0xFF)) * FnvPrime;
            }

            // 转成非负 int：种子是 int，负号本身没问题，但返回负数会让调用方误以为"失败"。
            return (int)(hash & 0x7FFFFFFF);
        }
    }
}
