// 编辑器工具 · 探测"第二层能放在哪"（S79）
//
// 【为什么要写文件，而不是只 Debug.Log】
// MCP 连接断的时候我读不到 Console。把结果落到 Assets/Resources/Act2Probe.txt，
// 我就能直接读文件 —— 不用等连接恢复，也不用你截图。
//
// 【探什么】二层要 6 排 × 2.40 m = 14.4 m 的连续直道（宽 ≥ 3.9 m，和主走廊一样）。
// 所以这里不是"量一条走廊有多长"，而是"从交叉口出发，四个方向各能走多远、多宽"。

using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class MeasureCorridorMenu
{
    private const string SampleScene = "Assets/Scenes/SampleScene.unity";
    private const string OutPath = "Assets/Resources/Act2Probe.txt";

    /// <summary>交叉口中心（从 CombatArena 的注释推出来的粗值，下面会用射线修正）。</summary>
    private static readonly Vector3 CrossCenter = new Vector3(-5.8f, 0.6f, 26f);

    [MenuItem("Tools/Probe Act 2 Corridor")]
    public static void Run()
    {
        Scene sc = EditorSceneManager.OpenScene(SampleScene, OpenSceneMode.Additive);
        StringBuilder sb = new StringBuilder();

        try
        {
            sb.AppendLine("# 第二层走廊探测（Tools > Probe Act 2 Corridor 生成）");
            sb.AppendLine("# 目标：14.4 m 连续直道 × 宽 3.9 m（6 排 × 2.40 m）");
            sb.AppendLine();

            sb.AppendLine("## 1. 交叉口的八个方向");
            sb.AppendLine("（从 " + CrossCenter.ToString("0.0") + " 打水平射线，看哪边是开的）");
            for (int i = 0; i < 8; i++)
            {
                float deg = i * 45f;
                Vector3 dir = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
                RaycastHit hit;
                string d = Physics.Raycast(CrossCenter, dir, out hit, 60f)
                    ? hit.distance.ToString("0.00") + " m  (" + hit.collider.name + ")"
                    : "60 m 内无墙";
                sb.AppendLine("  " + deg.ToString("000") + "°  " + d);
            }

            sb.AppendLine();
            sb.AppendLine("## 2. 四个方向的走廊剖面（每 2 m 一段：地面高度 + 左右墙）");
            AppendProfile(sb, "−X", Vector3.left);
            AppendProfile(sb, "+X", Vector3.right);
            AppendProfile(sb, "−Z", Vector3.back);
            AppendProfile(sb, "+Z", Vector3.forward);

            sb.AppendLine();
            sb.AppendLine("## 3. 主走廊（z=0 → 26）沿途宽度");
            for (float z = 0f; z <= 26f; z += 2f)
            {
                Vector3 p = new Vector3(0f, 0.6f, z);
                sb.AppendLine("  z=" + z.ToString("0.0") + "  " + SideWalls(p));
            }
        }
        finally
        {
            File.WriteAllText(OutPath, sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[Probe] 已写入 " + OutPath + "\n" + sb);
            EditorSceneManager.CloseScene(sc, true);
        }
    }

    /// <summary>沿某个方向每 2 m 探一次：脚下有没有地、左右两侧多远是墙。</summary>
    private static void AppendProfile(StringBuilder sb, string label, Vector3 dir)
    {
        sb.AppendLine("沿途 " + label + "：");

        Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;

        for (int step = 0; step <= 12; step++)
        {
            float dist = step * 2f;
            Vector3 p = CrossCenter + dir * dist + Vector3.up * 0.2f;

            RaycastHit ground;
            bool hasFloor = Physics.Raycast(p, Vector3.down, out ground, 4f);

            if (!hasFloor)
            {
                sb.AppendLine("  +" + dist.ToString("0") + " m  没有地面（到头了）");
                break;
            }

            sb.AppendLine("  +" + dist.ToString("0") + " m  地面 y=" + ground.point.y.ToString("0.00")
                          + "  " + SideWalls(p));
        }
    }

    /// <summary>左右两侧到墙的距离（沿世界 X 与 Z 各探一次，取较近的一侧当"走廊半宽"）。</summary>
    private static string SideWalls(Vector3 p)
    {
        float a = Dist(p, Vector3.left);
        float b = Dist(p, Vector3.right);
        float c = Dist(p, Vector3.back);
        float d = Dist(p, Vector3.forward);

        return "X[−" + a.ToString("0.0") + " / +" + b.ToString("0.0") + "]"
               + "  Z[−" + c.ToString("0.0") + " / +" + d.ToString("0.0") + "]";
    }

    private static float Dist(Vector3 from, Vector3 dir)
    {
        RaycastHit hit;
        return Physics.Raycast(from, dir, out hit, 30f) ? hit.distance : 99f;
    }
}
