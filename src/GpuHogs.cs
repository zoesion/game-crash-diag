using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// 游戏时清理后台 GPU 占用
//
// 思路：有些常驻程序（桌面挂件、压测工具、浏览器、AI 客户端）会长期占着显存和 3D 引擎，
// 玩游戏时它们就是掉帧和卡顿的来源。这里提供两种处理方式：
//   · 暂停（挂起所有线程，游戏结束后恢复）—— 推荐，不丢状态
//   · 关闭（直接结束进程）—— 彻底，但对方未保存的数据会丢
//
// 名单存在 data\gpu_hogs.ini，只处理名单里点名的进程；系统进程、游戏自己、v6 自己永远不会被碰。
public static class GpuHogs
{
    private const int PROCESS_SUSPEND_RESUME = 0x0800;
    private const int PROCESS_TERMINATE = 0x0001;
    private const int PROCESS_QUERY_INFORMATION = 0x0400;

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    // 这些进程永远不碰（碰了轻则界面异常，重则系统不稳）
    private static readonly string[] Never =
    {
        "system", "idle", "csrss", "wininit", "winlogon", "services", "lsass", "smss",
        "dwm", "explorer", "sihost", "taskhostw", "ctfmon", "fontdrvhost", "audiodg",
        "gamecrashdiag7", "nvmlserver", "msmpeng", "nissrv", "securityhealthservice",
        "registry", "memory compression", "searchhost", "startmenuexperiencehost",
        "shellexperiencehost", "textinputhost", "runtimebroker"
    };

    private static bool _enabled;
    private static bool _closeMode;          // true = 关闭进程，false = 暂停
    private static string[] _names = new string[0];
    private static readonly List<string> _suspended = new List<string>();   // "pid|name"
    private static string _root = "";

    public static bool Enabled { get { return _enabled; } }
    public static bool CloseMode { get { return _closeMode; } }
    public static string[] Names { get { return _names; } }
    public static int SuspendedCount { get { return _suspended.Count; } }

    private static string IniPath { get { return Path.Combine(_root, "data", "gpu_hogs.ini"); } }

    // 日志通道可能还没接上（比如单独测试时），不能因为 LogHook 是 null 就抛异常
    private static void Log(string msg)
    {
        try { Action<string> h = MainForm.LogHook; if (h != null) h(msg); }
        catch { }
    }
    private static string StatePath { get { return Path.Combine(_root, "data", "suspended.txt"); } }

    public static void Init(string root)
    {
        _root = root;
        Load();
        ResumeLeftovers();   // 上次如果是被强杀/崩溃退出，挂起的程序要救回来
    }

    /// <summary>上次运行留下的挂起记录：进程还在就恢复，然后清空记录。</summary>
    private static void ResumeLeftovers()
    {
        try
        {
            if (!System.IO.File.Exists(StatePath)) return;
            foreach (string line in System.IO.File.ReadAllLines(StatePath, Encoding.UTF8))
            {
                string s = (line ?? "").Trim();
                if (s.Length == 0) continue;
                int bar = s.IndexOf('|');
                if (bar <= 0) continue;
                int pid;
                if (!int.TryParse(s.Substring(0, bar), out pid)) continue;
                string name = s.Substring(bar + 1);
                if (Resume(pid)) Log("gpu hogs: resumed leftover " + name + " (pid " + pid + ")");
            }
            System.IO.File.Delete(StatePath);
        }
        catch { }
    }

    private static void SaveState()
    {
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(_root, "data"));
            if (_suspended.Count == 0)
            {
                if (System.IO.File.Exists(StatePath)) System.IO.File.Delete(StatePath);
                return;
            }
            System.IO.File.WriteAllLines(StatePath, _suspended.ToArray(), new UTF8Encoding(false));
        }
        catch { }
    }

    public static void Load()
    {
        try
        {
            _enabled = false;
            _closeMode = false;
            var list = new List<string>();
            if (File.Exists(IniPath))
            {
                foreach (string raw in File.ReadAllLines(IniPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "enabled") _enabled = (v == "1");
                    else if (k == "mode") _closeMode = (v == "close");
                    else if (k == "process")
                    {
                        string n = Normalize(v);
                        if (n.Length > 0) list.Add(n);
                    }
                }
            }
            _names = list.ToArray();
        }
        catch { }
    }

    public static void Save(bool enabled, bool closeMode, string[] names)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            var sb = new StringBuilder();
            sb.AppendLine("# 游戏时清理后台 GPU 占用");
            sb.AppendLine("# enabled=1 开启；mode=suspend 暂停（可恢复）/ mode=close 直接关闭");
            sb.AppendLine("enabled=" + (enabled ? "1" : "0"));
            sb.AppendLine("mode=" + (closeMode ? "close" : "suspend"));
            if (names != null)
            {
                foreach (string n in names)
                {
                    string x = Normalize(n);
                    if (x.Length > 0) sb.AppendLine("process=" + x);
                }
            }
            File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
            _enabled = enabled;
            _closeMode = closeMode;
            var keep = new List<string>();
            foreach (string n in names) { string x = Normalize(n); if (x.Length > 0) keep.Add(x); }
            _names = keep.ToArray();
        }
        catch { }
    }

    private static string Normalize(string name)
    {
        string s = (name ?? "").Trim();
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
        s = Path.GetFileName(s).Trim().ToLowerInvariant();
        for (int i = 0; i < Never.Length; i++)
            if (Never[i] == s) return "";
        return s;
    }

    /// <summary>游戏开始了：按设置处理名单里正在跑的进程。</summary>
    public static void OnGameStart(string gameName)
    {
        Load();
        if (!_enabled || _names.Length == 0) return;
        ResumeAll();   // 上一局如果没恢复干净，先补一次

        string game = Normalize(gameName);
        foreach (string want in _names)
        {
            if (want.Length == 0 || want == game) continue;
            foreach (Process p in Process.GetProcessesByName(want))
            {
                try
                {
                    if (_closeMode)
                    {
                        p.Kill();
                        Log("gpu hogs: closed " + want + " (pid " + p.Id + ")");
                    }
                    else
                    {
                        if (Suspend(p.Id))
                        {
                            _suspended.Add(p.Id + "|" + want);
                            Log("gpu hogs: suspended " + want + " (pid " + p.Id + ")");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log("gpu hogs: " + want + " failed: " + ex.Message);
                }
                finally { try { p.Dispose(); } catch { } }
            }
        }
        SaveState();
    }

    /// <summary>游戏结束了：把暂停过的进程恢复。</summary>
    public static void OnGameEnd()
    {
        ResumeAll();
    }

    public static void ResumeAll()
    {
        if (_suspended.Count == 0) return;
        var still = new List<string>();
        foreach (string item in _suspended)
        {
            int bar = item.IndexOf('|');
            if (bar <= 0) continue;
            int pid;
            if (!int.TryParse(item.Substring(0, bar), out pid)) continue;
            string name = item.Substring(bar + 1);
            if (Resume(pid)) Log("gpu hogs: resumed " + name + " (pid " + pid + ")");
            else still.Add(item);
        }
        _suspended.Clear();
        _suspended.AddRange(still);
        SaveState();
    }

    private static bool Suspend(int pid)
    {
        IntPtr h = OpenProcess(PROCESS_SUSPEND_RESUME, false, pid);
        if (h == IntPtr.Zero) return false;
        try { return NtSuspendProcess(h) == 0; }
        finally { CloseHandle(h); }
    }

    private static bool Resume(int pid)
    {
        IntPtr h = OpenProcess(PROCESS_SUSPEND_RESUME, false, pid);
        if (h == IntPtr.Zero) return false;
        try { return NtResumeProcess(h) == 0; }
        finally { CloseHandle(h); }
    }

    /// <summary>当前占用显存/3D 引擎的进程（用于设置界面展示）。</summary>
    public static List<GpuProc> Scan(int top, string[] skipNames)
    {
        var result = new List<GpuProc>();
        var seen = new Dictionary<int, int>();
        try
        {
            var cat = new PerformanceCounterCategory("GPU Process Memory");
            var cpuCat = new PerformanceCounterCategory("GPU Engine");
            var vram = new Dictionary<int, long>();

            foreach (string inst in cat.GetInstanceNames())
            {
                int pid;
                if (!InstanceToPid(inst, out pid)) continue;
                try
                {
                    using (var pc = new PerformanceCounter("GPU Process Memory", "Dedicated Usage", inst, true))
                    {
                        float v = pc.NextValue();
                        if (v > 0)
                        {
                            long old;
                            vram.TryGetValue(pid, out old);
                            vram[pid] = old + (long)v;
                        }
                    }
                }
                catch { }
            }

            var busy = new Dictionary<int, float>();
            try
            {
                foreach (string inst in cpuCat.GetInstanceNames())
                {
                    int pid2;
                    if (!InstanceToPid(inst, out pid2)) continue;
                    int dot = inst.IndexOf("eng_", StringComparison.OrdinalIgnoreCase);
                    if (dot > 0 && inst.IndexOf("_3d", dot, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try
                    {
                        using (var pc2 = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true))
                        {
                            float u = pc2.NextValue();
                            if (u > 0)
                            {
                                float old2;
                                busy.TryGetValue(pid2, out old2);
                                busy[pid2] = old2 + u;
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }

            foreach (var kv in vram)
            {
                if (kv.Value < 20L * 1024 * 1024) continue;   // 20MB 以下不看
                int pid = kv.Key;
                if (seen.ContainsKey(pid)) continue;
                seen[pid] = 1;
                string name = "";
                try { using (var p = Process.GetProcessById(pid)) name = p.ProcessName; }
                catch { continue; }
                if (name.Length == 0) continue;
                string low = name.ToLowerInvariant();
                bool skip = false;
                if (skipNames != null)
                    for (int i = 0; i < skipNames.Length; i++)
                        if (string.Equals(Normalize(skipNames[i]), low, StringComparison.OrdinalIgnoreCase)) { skip = true; break; }
                if (skip) continue;
                if (Normalize(name).Length == 0) continue;    // 系统进程
                float gpu;
                busy.TryGetValue(pid, out gpu);
                result.Add(new GpuProc { Name = name, Pid = pid, VramMb = (int)(kv.Value / (1024 * 1024)), GpuPct = gpu });
            }
        }
        catch { }

        result.Sort(delegate (GpuProc a, GpuProc b) { return b.VramMb.CompareTo(a.VramMb); });
        if (top > 0 && result.Count > top) result = result.GetRange(0, top);
        return result;
    }

    private static bool InstanceToPid(string inst, out int pid)
    {
        pid = 0;
        if (string.IsNullOrEmpty(inst)) return false;
        int at = inst.IndexOf("pid_", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return false;
        int start = at + 4;
        int end = inst.IndexOf('_', start);
        if (end < 0) return false;
        return int.TryParse(inst.Substring(start, end - start), out pid);
    }

    public sealed class GpuProc
    {
        public string Name = "";
        public int Pid;
        public int VramMb;
        public float GpuPct;
    }
}
