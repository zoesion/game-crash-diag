using System;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Text;

// 监听 nvlddmkm 的驱动重置事件，把"发生时的上下文"写进 data\gpu-resets.log。
// 目的：区分"游戏里重置"和"空闲/切屏时重置"，前者会导致游戏崩，后者可能只是驱动电源状态问题。
public static class GpuResetWatch
{
    private static EventLogWatcher _watcher;
    private static string _root = "";
    private static readonly object _lock = new object();
    public static volatile bool Running;

    public static void Start(string root)
    {
        if (_watcher != null) return;
        _root = root;
        try
        {
            var query = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='" + GpuMode.FaultProvider + "']]]");
            _watcher = new EventLogWatcher(query);
            _watcher.EventRecordWritten += OnEvent;
            _watcher.Enabled = true;
            Running = true;
            Log("watch started");
        }
        catch (Exception ex) { Log("watch failed: " + ex.Message); }
    }

    public static void Stop()
    {
        try { if (_watcher != null) { _watcher.Enabled = false; _watcher.Dispose(); } } catch { }
        _watcher = null;
        Running = false;
    }

    private static void OnEvent(object sender, EventRecordWrittenEventArgs e)
    {
        try
        {
            if (e == null || e.EventRecord == null) return;
            EventRecord rec = e.EventRecord;
            int id = rec.Id;
            string when = rec.TimeCreated.HasValue ? rec.TimeCreated.Value.ToString("yyyy-MM-dd HH:mm:ss") : DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            string ac = "?", screen = "?", fg = "?", game = "", temps = "";
            try { ac = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online ? "AC" : "battery"; } catch { }
            try { screen = ScreenOn() ? "on" : "off"; } catch { }
            try
            {
                IntPtr h = NativeForeground();
                if (h != IntPtr.Zero)
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid > 0)
                    {
                        var p = System.Diagnostics.Process.GetProcessById((int)pid);
                        fg = p.ProcessName;
                    }
                }
            }
            catch { }
            try
            {
                string st = Path.Combine(_root, "data", "ui-state.txt");
                if (File.Exists(st))
                    foreach (string line in File.ReadAllLines(st))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        if (line.Substring(0, eq) == "game") game = line.Substring(eq + 1).Trim();
                    }
            }
            catch { }
            try
            {
                string cs = Path.Combine(_root, "data", "cpu-sample.txt");
                if (File.Exists(cs) && (DateTime.Now - File.GetLastWriteTime(cs)).TotalSeconds <= 20)
                {
                    string[] f = File.ReadAllText(cs).Trim().Split('|');
                    if (f.Length >= 4) temps = "cpu " + f[1] + "C/" + f[3] + "W";
                }
            }
            catch { }

            string drv = "";
            try { drv = StabilityCheck.DriverVersion(); } catch { }
            Log(when + "|id=" + id + "|drv " + (drv.Length > 0 ? drv : "?") + "|" + ac + "|screen " + screen + "|fg=" + fg +
                "|session=" + (game.Length > 0 ? game : "-") + "|" + temps);
        }
        catch { }
        finally { try { if (e != null && e.EventRecord != null) e.EventRecord.Dispose(); } catch { } }
    }

    private static void Log(string line)
    {
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(Path.Combine(_root, "data"));
                File.AppendAllText(Path.Combine(_root, "data", "gpu-resets.log"),
                    line + Environment.NewLine, new UTF8Encoding(false));
            }
        }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private static IntPtr NativeForeground() { return GetForegroundWindow(); }
    private static bool ScreenOn()
    {
        try
        {
            // 屏幕关闭时前台窗口通常不可见；用这个近似判断
            IntPtr h = GetForegroundWindow();
            return h != IntPtr.Zero && IsWindowVisible(h);
        }
        catch { return true; }
    }
}
