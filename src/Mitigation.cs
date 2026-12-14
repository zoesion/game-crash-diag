using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 缓解措施（"解决问题"这一步）：
// 每次驱动挂死/崩溃后，按阶梯降一档（GPU 频率/功耗、CPU 功耗），并记录到 mitigation.ini。
// 目的是把"发现问题"变成"自动收窄工作点"，而不是只给建议。
public static class Mitigation
{
    public sealed class Level
    {
        public int Index;
        public string Name;
        public int ClockCap;
        public int GpuPower;
        public int Pl1;
        public int Pl2;
        public string Desc;
    }

    public static readonly Level[] Levels = new[]
    {
        new Level { Index = 0, Name = "L0", ClockCap = 1700, GpuPower = 0,   Pl1 = 45, Pl2 = 60,
                    Desc = "1700 MHz / 功耗不限 / CPU 45-60W" },
        new Level { Index = 1, Name = "L1", ClockCap = 1650, GpuPower = 140, Pl1 = 45, Pl2 = 60,
                    Desc = "1650 MHz / GPU 140W / CPU 45-60W" },
        new Level { Index = 2, Name = "L2", ClockCap = 1600, GpuPower = 130, Pl1 = 40, Pl2 = 55,
                    Desc = "1600 MHz / GPU 130W / CPU 40-55W" },
        new Level { Index = 3, Name = "L3", ClockCap = 1550, GpuPower = 120, Pl1 = 35, Pl2 = 50,
                    Desc = "1550 MHz / GPU 120W / CPU 35-50W" },
    };

    private static string _root = "";
    private static int _level = -1;
    private static DateTime _applied = DateTime.MinValue;
    private static string _reason = "";
    private static int _clean;            // 当前档位下连续无崩溃的局数
    private static DateTime _lastCrash = DateTime.MinValue;

    public static int Current { get { if (_level < 0) Load(); return _level; } }
    public static DateTime AppliedAt { get { if (_level < 0) Load(); return _applied; } }
    public static string Reason { get { if (_level < 0) Load(); return _reason; } }
    public static Level CurrentSpec { get { return Levels[Math.Max(0, Math.Min(Levels.Length - 1, Current))]; } }

    private static string IniPath { get { return Path.Combine(_root, "data", "mitigation.ini"); } }

    public static void Init(string root)
    {
        _root = root;
        Load();
    }

    private static void Load()
    {
        _level = 0;
        _applied = DateTime.MinValue;
        _reason = "";
        try
        {
            if (!File.Exists(IniPath)) return;
            foreach (string raw in File.ReadAllLines(IniPath, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                if (k == "level") int.TryParse(v, out _level);
                else if (k == "clean") int.TryParse(v, out _clean);
                else if (k == "last_crash") DateTime.TryParse(v, out _lastCrash);
                else if (k == "applied") DateTime.TryParse(v, out _applied);
                else if (k == "reason") _reason = v;
            }
        }
        catch { }
        if (_level < 0) _level = 0;
        if (_level >= Levels.Length) _level = Levels.Length - 1;
    }

    /// <summary>应用某一档：写 GPU 控制与 CPU 功耗配置，并记录。</summary>
    public static bool Apply(int level, string reason)
    {
        try
        {
            if (level < 0) level = 0;
            if (level >= Levels.Length) level = Levels.Length - 1;
            Level lv = Levels[level];

            // GPU：clock_cap_mhz / power_limit_w
            string gpuIni = Path.Combine(_root, "data", "gpu_control.ini");
            if (File.Exists(gpuIni))
            {
                string t = File.ReadAllText(gpuIni, Encoding.UTF8);
                t = SetKey(t, "enabled", "1");
                t = SetKey(t, "clock_cap_mhz", lv.ClockCap.ToString());
                t = SetKey(t, "power_limit_w", lv.GpuPower.ToString());
                File.WriteAllText(gpuIni, t, new UTF8Encoding(false));
            }

            // CPU：game_pl1 / game_pl2，并同步按游戏条目
            string cpuIni = Path.Combine(_root, "data", "cpu_pl.ini");
            if (File.Exists(cpuIni))
            {
                string t = File.ReadAllText(cpuIni, Encoding.UTF8);
                t = SetKey(t, "enabled", "1");
                t = SetKey(t, "game_pl1", lv.Pl1.ToString());
                t = SetKey(t, "game_pl2", lv.Pl2.ToString());
                t = RewritePerGame(t, lv.Pl1, lv.Pl2);
                File.WriteAllText(cpuIni, t, new UTF8Encoding(false));
            }

            string beforeDesc = (Current >= 0 && Current < Levels.Length) ? Levels[Current].Desc : "?";
            _level = level;
            _applied = DateTime.Now;
            _clean = 0;
            _reason = reason ?? "";
            Save();
            ChangeLog.Append(_root, "mitigation", "level", beforeDesc, lv.Desc, _reason);
            Log("applied L" + level + " " + lv.Desc + " (" + _reason + ")");
            return true;
        }
        catch (Exception ex)
        {
            Log("apply failed: " + ex.Message);
            return false;
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            var sb = new StringBuilder();
            sb.AppendLine("# 缓解措施当前档位（程序自动维护）");
            sb.AppendLine("level=" + _level);
            sb.AppendLine("applied=" + _applied.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("reason=" + _reason);
            sb.AppendLine("clean=" + _clean);
            sb.AppendLine("last_crash=" + (_lastCrash == DateTime.MinValue ? "" : _lastCrash.ToString("yyyy-MM-dd HH:mm:ss")));
            File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>一局正常退出：计数用于判断降档是否有效。</summary>
    public static void RecordClean()
    {
        Load();
        _clean++;
        Save();
        Log("clean session at L" + _level + " (" + _clean + ")");
    }

    /// <summary>崩溃：清零连续计数，记录时间供 SuggestNext 判断。</summary>
    public static void RecordCrash(DateTime when)
    {
        Load();
        _clean = 0;
        _lastCrash = when;
        Save();
        Log("crash at L" + _level + " (" + when.ToString("HH:mm:ss") + ")");
    }

    public static int CleanSessions { get { Load(); return _clean; } }

    /// <summary>新崩溃发生在当前档位之后时，建议降一档。</summary>
    public static int SuggestNext(DateTime lastCrash)
    {
        Load();
        if (lastCrash <= _applied) return -1;              // 这次崩溃已在当前档位下被处理过
        if (Current >= Levels.Length - 1) return -1;       // 已到最低档
        return Current + 1;
    }

    private static string SetKey(string text, string key, string value)
    {
        var sb = new StringBuilder();
        bool done = false;
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw;
            string trimmed = line.Trim();
            if (!done && trimmed.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine(key + "=" + value);
                done = true;
            }
            else sb.AppendLine(line);
        }
        if (!done) sb.AppendLine(key + "=" + value);
        return sb.ToString();
    }

    private static string RewritePerGame(string text, int pl1, int pl2)
    {
        var sb = new StringBuilder();
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw;
            string trimmed = line.Trim();
            if (trimmed.StartsWith("game_pl=", StringComparison.OrdinalIgnoreCase))
            {
                string body = trimmed.Substring("game_pl=".Length);
                var parts = new List<string>();
                foreach (string item in body.Split(';'))
                {
                    string s = item.Trim();
                    if (s.Length == 0) continue;
                    int colon = s.IndexOf(':');
                    if (colon > 0) s = s.Substring(0, colon) + ":" + pl1 + "/" + pl2;
                    parts.Add(s);
                }
                sb.AppendLine("game_pl=" + string.Join(";", parts.ToArray()));
            }
            else sb.AppendLine(line);
        }
        return sb.ToString();
    }

    private static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            File.AppendAllText(Path.Combine(_root, "data", "mitigation.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine,
                new UTF8Encoding(false));
        }
        catch { }
    }

    public static string Describe()
    {
        Level lv = CurrentSpec;
        string extra = "";
        if (_level > 0)
            extra = _clean > 0
                ? string.Format(I18n.L("；本档已连续 {0} 局无崩溃", "; {0} clean sessions at this level"), _clean)
                : I18n.L("；本档还没有干净的局", "; no clean session yet at this level");
        return string.Format(I18n.L("当前档位 {0}：{1}{2}", "Current level {0}: {1}{2}"), lv.Name, lv.Desc, extra);
    }
}
