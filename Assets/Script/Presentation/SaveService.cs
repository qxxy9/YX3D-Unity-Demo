// L4 表现层 · 存档文件读写（S66）
//
// 【为什么 IO 在表现层】逻辑层（Logic/Orchestration）不许引 UnityEngine ——
// 而"文件放在哪"是平台问题（Windows 的 persistentDataPath、WebGL 的 IndexedDB…）。
// 所以分工是：**快照与编解码在 L3（纯 C#、可断言）**，落盘与读盘在这里。
//
// 【为什么写临时文件再替换】直接覆盖写到一半断电/崩溃，会留下**半份存档**。
// 读的时候它看起来像"这个档坏了"，而坏的其实是写。先写 .tmp 再替换，最坏结果是
// "新档没写成、旧档还在"，玩家最多回到上一次自动存档点。
//
// 【所有异常都吞掉但必须留日志】存档失败不该让游戏崩（玩家可能只是磁盘满了），
// 但静默失败会让"为什么读不到档"变成玄学 —— 所以一律 Debug.LogWarning 带上路径与原因。

using System;
using System.IO;
using UnityEngine;
using Yx3d.Orchestration;

public static class SaveService
{
    public const string FileName = "yx3d_run.sav";

    /// <summary>存档路径。放在 persistentDataPath 下 —— 重装/清缓存之外都会留着。</summary>
    public static string FilePath
    {
        get { return Path.Combine(Application.persistentDataPath, FileName); }
    }

    public static bool Exists
    {
        get
        {
            try { return File.Exists(FilePath); }
            catch (Exception e) { Debug.LogWarning("[存档] 检查文件失败：" + e.Message); return false; }
        }
    }

    /// <summary>读档。没有档 / 档坏了都返回 null 并给出原因（不抛）。</summary>
    public static RunSnapshot LoadOrNull(out string error)
    {
        error = null;
        try
        {
            if (!File.Exists(FilePath)) { error = "没有存档"; return null; }

            string text = File.ReadAllText(FilePath);
            RunSnapshot s = SaveCodec.Decode(text, out error);
            if (s == null) Debug.LogWarning("[存档] 读取失败（" + FilePath + "）：" + error);
            return s;
        }
        catch (Exception e)
        {
            error = e.Message;
            Debug.LogWarning("[存档] 读取异常（" + FilePath + "）：" + e.Message);
            return null;
        }
    }

    public static RunSnapshot LoadOrNull()
    {
        string ignored;
        return LoadOrNull(out ignored);
    }

    /// <summary>
    /// 临时禁止写盘（S116）。
    ///
    /// 【为什么需要】自动截图探针要起一场真战斗，而进战斗会触发"先落盘再开打"，
    /// 退出 Play 时 GameFlowHost 还会再存一次 —— 探针跑完，玩家的档就被一场**没打过**的仗
    /// 改掉了（实测：血从 69 变 66，还带着一个待打节点）。
    /// 探针那侧虽然会备份并写回，但"退出时的保存"可能晚于它的恢复，所以还得从这里堵住。
    ///
    /// 只在探针里打开，游戏正常运行永远为 false。
    /// </summary>
    public static bool Suppressed;

    /// <summary>写档（原子替换）。失败只记日志。</summary>
    public static bool Save(RunSnapshot snapshot)
    {
        if (snapshot == null) return false;
        if (Suppressed)
        {
            Debug.Log("[存档] 已被探针抑制，本次不写盘。");
            return true;
        }

        string tmp = FilePath + ".tmp";
        try
        {
            string text = SaveCodec.Encode(snapshot);

            File.WriteAllText(tmp, text);

            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);

            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[存档] 写入失败（" + FilePath + "）：" + e.Message);
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* 清不掉就算了 */ }
            return false;
        }
    }

    /// <summary>删档（死亡 / 通关 / 主动重开）。</summary>
    public static void Delete()
    {
        try
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[存档] 删除失败：" + e.Message);
        }
    }
}
