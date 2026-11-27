// L3 编排层 · 存档编解码（纯 C#，S66）
//
// 【为什么是这种朴素的 key=value 文本，而不是 JSON】
//   ① 逻辑层不许引 UnityEngine，所以 JsonUtility 用不了；引一个第三方 JSON 库只为了
//      十几个字段，是给这个工程加一个永久的依赖面。
//   ② 文本能直接 diff —— 排查"读档后哪里不对"时，肉眼对比两份存档比解析 JSON 快得多。
//   ③ 容错策略可以写成显式的：未知 key 忽略（向前兼容），缺失 key 用默认值，
//      版本不符直接拒绝（半份数据比没有数据更危险）。
//
// 【为什么列表用逗号而不是多行】卡牌/遗物/节点 id 都是 [a-z0-9_]，
// 逗号天然不会出现；写成多行反而要多一套"下一条从哪开始"的规则。

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Yx3d.Orchestration
{
    public static class SaveCodec
    {
        public const string Header = "yx3d-save";

        public static string Encode(RunSnapshot s)
        {
            if (s == null) throw new ArgumentNullException("s");

            StringBuilder sb = new StringBuilder();
            sb.Append(Header).Append(" v").Append(s.Version).Append('\n');

            Line(sb, "seed", s.Seed.ToString(CultureInfo.InvariantCulture));
            Line(sb, "character", s.CharacterId ?? "");

            // 黑夜模式（S113）：这是**这一局**的属性（它会改地图结构），不是全局设置。
            // 不进存档的话，读档只能去问 PlayerPrefs，于是"读黑夜档变白天"。
            // 旧档没有这一行 ⇒ 解码后保持字段初始化值 −1 ⇒ 回落玩家设置（与从前一致）。
            Line(sb, "night", s.NightMode.ToString(CultureInfo.InvariantCulture));

            Line(sb, "act", s.Act.ToString(CultureInfo.InvariantCulture));            Line(sb, "hp", s.PlayerHp.ToString(CultureInfo.InvariantCulture));
            Line(sb, "maxHp", s.PlayerMaxHp.ToString(CultureInfo.InvariantCulture));
            Line(sb, "gold", s.Gold.ToString(CultureInfo.InvariantCulture));
            Line(sb, "combats", s.CombatCount.ToString(CultureInfo.InvariantCulture));

            // 【顺手补的洞（S113）】MaxHpPenalty 一直有字段、有 Capture/ApplyTo，
            // **但从来没被编码进存档** —— 也就是"被诅咒遗物永久削掉的上限"读档就回来了。
            // 那句话一直写在 RunSnapshot 的注释里（"必须单独存"），只是没人检查文件里有没有。
            // 旧档缺这一行 ⇒ 反序列化成 0 ⇒ 与从前完全一致，不会让谁变差。
            Line(sb, "hpPenalty", s.MaxHpPenalty.ToString(CultureInfo.InvariantCulture));

            // "R" = 可往返的浮点格式。用默认 ToString 会在不同区域设置下出现 "1,5"（逗号小数点），
            // 而逗号在这个格式里是列表分隔符 —— 那会把一个坐标拆成两个字段，且只在某些系统上发生。
            Line(sb, "x", s.PosX.ToString("R", CultureInfo.InvariantCulture));
            Line(sb, "z", s.PosZ.ToString("R", CultureInfo.InvariantCulture));
            Line(sb, "yaw", s.Yaw.ToString("R", CultureInfo.InvariantCulture));
            Line(sb, "pitch", s.Pitch.ToString("R", CultureInfo.InvariantCulture));

            Line(sb, "node", s.PendingNodeId ?? "");
            Line(sb, "encounter", s.PendingEncounterId ?? "");

            Line(sb, "deck", Join(s.Deck));
            Line(sb, "relics", Join(s.Relics));
            Line(sb, "resolved", Join(s.ResolvedNodes));

            return sb.ToString();
        }

        /// <summary>解码。返回 null 并给出原因（不抛异常 —— 存档损坏是玩家环境问题，不是程序 bug）。</summary>
        public static RunSnapshot Decode(string text, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(text)) { error = "存档为空"; return null; }

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length == 0 || !lines[0].StartsWith(Header, StringComparison.Ordinal))
            {
                error = "不是本游戏的存档（缺少文件头）";
                return null;
            }

            RunSnapshot s = new RunSnapshot();
            s.Version = ParseVersion(lines[0]);

            if (s.Version != RunSnapshot.CurrentVersion)
            {
                error = "存档版本 " + s.Version + " 与当前 " + RunSnapshot.CurrentVersion + " 不符";
                return null;
            }

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0) continue;

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;      // 未知/损坏的行：跳过，不中断（一行坏不该毁掉整份档）

                string key = line.Substring(0, eq);
                string value = line.Substring(eq + 1);

                switch (key)
                {
                    case "seed": s.Seed = ParseInt(value, s.Seed); break;
                    case "character": s.CharacterId = value; break;   // S102：旧档没有这一行，留空 = 默认角色
                    // S113：旧档没有这一行 ⇒ 保持 −1（"没记"），由宿主回落到玩家设置
                    case "night": s.NightMode = ParseInt(value, s.NightMode); break;
                    case "act": s.Act = ParseInt(value, s.Act); break;
                    case "hp": s.PlayerHp = ParseInt(value, s.PlayerHp); break;
                    case "maxHp": s.PlayerMaxHp = ParseInt(value, s.PlayerMaxHp); break;
                    case "gold": s.Gold = ParseInt(value, s.Gold); break;
                    case "combats": s.CombatCount = ParseInt(value, s.CombatCount); break;
                    case "hpPenalty": s.MaxHpPenalty = ParseInt(value, s.MaxHpPenalty); break;

                    case "x": s.PosX = ParseFloat(value, s.PosX); break;
                    case "z": s.PosZ = ParseFloat(value, s.PosZ); break;
                    case "yaw": s.Yaw = ParseFloat(value, s.Yaw); break;
                    case "pitch": s.Pitch = ParseFloat(value, s.Pitch); break;

                    case "node": s.PendingNodeId = value.Length > 0 ? value : null; break;
                    case "encounter": s.PendingEncounterId = value.Length > 0 ? value : null; break;

                    case "deck": Split(value, s.Deck); break;
                    case "relics": Split(value, s.Relics); break;
                    case "resolved": Split(value, s.ResolvedNodes); break;
                }
            }

            return s;
        }

        // ————————————————————————————————————————————————

        private static void Line(StringBuilder sb, string key, string value)
        {
            sb.Append(key).Append('=').Append(value).Append('\n');
        }

        private static string Join(List<string> items)
        {
            return items == null || items.Count == 0 ? "" : string.Join(",", items.ToArray());
        }

        private static void Split(string value, List<string> into)
        {
            into.Clear();
            if (string.IsNullOrEmpty(value)) return;

            string[] parts = value.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length > 0) into.Add(parts[i]);
            }
        }

        private static int ParseVersion(string headerLine)
        {
            // 形如 "yx3d-save v1"
            int v = headerLine.LastIndexOf('v');
            if (v < 0) return -1;
            int parsed;
            return int.TryParse(headerLine.Substring(v + 1), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out parsed) ? parsed : -1;
        }

        private static int ParseInt(string text, int fallback)
        {
            int v;
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        private static float ParseFloat(string text, float fallback)
        {
            float v;
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }
}
