using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

// 电源与 CPU 状态控制（v7，默认关闭）
//
// 只动 Windows 官方的 powercfg 设置，不碰固件、不需要管理员：
//   · 处理器最小状态（PROCTHROTTLEMIN）—— 拉高让频率更稳，减少卡顿
//   · 处理器最大状态（PROCTHROTTLEMAX）—— 拉低可省电降温
//   · 睿频模式（PERFBOOSTMODE）—— Aggressive 让响应更快
//
// 进入游戏时应用"游戏配置"，退出时恢复成"进入前保存的值"，所以不会留下副作用。
public static class PowerProfile
{
    private static string _root = "";
    private static bool _enabled;
    private static int _gameMinPct = 50;
    private static int _gameMaxPct = 100;
    private static int _gameBoostMode = 2;      // 2 = Aggressive
    private static bool _applied;
    private static bool _switchScheme = true;         // 游戏时切到专用电源方案
    private static string _savedScheme = "";          // 进入游戏前的方案 GUID

    // 进入游戏前保存的原始值
    private static int _savedMin = -1;
    private static int _savedMax = -1;
    private static int _savedBoost = -1;

    public static bool Enabled { get { return _enabled; } }
    public static int GameMinPct { get { return _gameMinPct; } }
    public static int GameMaxPct { get { return _gameMaxPct; } }
    public static int GameBoostMode { get { return _gameBoostMode; } }
    public static bool Applied { get { return _applied; } }
    public static bool SwitchScheme { get { return _switchScheme; } }
    public const string GameSchemeName = "GameCrashDiag 游戏";
    /// <summary>这台机器的电源方案是否暴露了睿频模式设置（有些 MSI 机型没有）。</summary>
    public static bool BoostSupported { get { return ReadValue("PERFBOOSTMODE") >= 0; } }

    private static string IniPath { get { return Path.Combine(_root, "data", "power_profile.ini"); } }

    public static void Init(string root)
    {
        _root = root;
        Load();
    }

    public static void Load()
    {
        _enabled = false;
        _gameMinPct = 50;
        _gameMaxPct = 100;
        _gameBoostMode = 2;
        _savedMin = -1; _savedMax = -1; _savedBoost = -1;
        try
        {
            if (!File.Exists(IniPath))
            {
                Save(false, 50, 100, 2);
                return;
            }
            foreach (string raw in File.ReadAllLines(IniPath, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                string v = line.Substring(eq + 1).Trim();
                int n;
                if (k == "enabled") _enabled = (v == "1");
                else if (k == "game_min_pct" && int.TryParse(v, out n)) _gameMinPct = Clamp(n, 5, 100);
                else if (k == "game_max_pct" && int.TryParse(v, out n)) _gameMaxPct = Clamp(n, 5, 100);
                else if (k == "game_boost_mode" && int.TryParse(v, out n)) _gameBoostMode = Clamp(n, 0, 6);
                else if (k == "saved_min" && int.TryParse(v, out n)) _savedMin = n;
                else if (k == "saved_max" && int.TryParse(v, out n)) _savedMax = n;
                else if (k == "saved_boost" && int.TryParse(v, out n)) _savedBoost = n;
                else if (k == "switch_scheme") _switchScheme = (v == "1");
            }
        }
        catch { }
    }

    public static void Save(bool enabled, int minPct, int maxPct, int boostMode)
    {
        Save(enabled, minPct, maxPct, boostMode, _switchScheme);
    }

    public static void Save(bool enabled, int minPct, int maxPct, int boostMode, bool switchScheme)
    {
        _switchScheme = switchScheme;
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            var sb = new StringBuilder();
            sb.AppendLine("# 电源与 CPU 状态（v7）");
            sb.AppendLine("# game_min_pct: 游戏时处理器最小状态 %（拉高 = 频率更稳）");
            sb.AppendLine("# game_max_pct: 游戏时处理器最大状态 %（拉低 = 省电降温）");
            sb.AppendLine("# game_boost_mode: 0 关闭 / 1 开启 / 2 激进 / 3 高效激进 / 4 高效开启");
            sb.AppendLine("enabled=" + (enabled ? "1" : "0"));
            sb.AppendLine("game_min_pct=" + Clamp(minPct, 5, 100));
            sb.AppendLine("game_max_pct=" + Clamp(maxPct, 5, 100));
            sb.AppendLine("game_boost_mode=" + Clamp(boostMode, 0, 6));
            sb.AppendLine("switch_scheme=" + (_switchScheme ? "1" : "0"));
            if (_savedMin >= 0) sb.AppendLine("saved_min=" + _savedMin);
            if (_savedMax >= 0) sb.AppendLine("saved_max=" + _savedMax);
            if (_savedBoost >= 0) sb.AppendLine("saved_boost=" + _savedBoost);
            File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
        Load();
    }

    private static int Clamp(int v, int lo, int hi)
    {
        if (v < lo) return lo;
        if (v > hi) return hi;
        return v;
    }

    public static string StatusText()
    {
        int cur = ReadValue("PROCTHROTTLEMIN");
        string state = cur >= 0 ? (I18n.L("当前最小状态 ", "current min state ") + cur + "%") : I18n.L("读不到当前状态", "cannot read current state");
        if (!_enabled) return I18n.L("电源/CPU：未启用（", "Power/CPU: off (") + state + I18n.L("）", ")");
        return string.Format(I18n.L("电源/CPU：游戏 {0}%~{1}% · 睿频 {2} · {3}", "Power/CPU: in game {0}%~{1}% · boost {2} · {3}"),
            _gameMinPct, _gameMaxPct, BoostName(_gameBoostMode), _applied ? I18n.L("已应用", "applied") : state);
    }

    public static string BoostName(int mode)
    {
        switch (mode)
        {
            case 0: return I18n.L("关闭", "Off");
            case 1: return I18n.L("开启", "On");
            case 2: return I18n.L("激进", "Aggressive");
            case 3: return I18n.L("高效激进", "Efficient Aggressive");
            case 4: return I18n.L("高效开启", "Efficient On");
            case 5: return I18n.L("保障", "Guaranteed");
            case 6: return I18n.L("极致", "Ultimate");
            default: return mode.ToString();
        }
    }

    public static void OnGameStart(string gameName)
    {
        Load();
        if (!_enabled) return;
        // 先记下"进入游戏前"的原值，再切方案，否则会把游戏方案的值当成原值
        _savedMin = ReadValue("PROCTHROTTLEMIN");
        _savedMax = ReadValue("PROCTHROTTLEMAX");
        _savedBoost = ReadValue("PERFBOOSTMODE");
        _savedScheme = ActiveScheme();
        if (_switchScheme) SwitchToGameScheme();
        Save(_enabled, _gameMinPct, _gameMaxPct, _gameBoostMode);
        SetValue("PROCTHROTTLEMIN", _gameMinPct);
        SetValue("PROCTHROTTLEMAX", _gameMaxPct);
        if (_savedBoost >= 0) SetValue("PERFBOOSTMODE", _gameBoostMode);
        else Log("power profile: PERFBOOSTMODE not exposed on this machine, skipped");
        Log(string.Format("power profile: game start -> min {0}% max {1}% boost {2} (saved {3}/{4}/{5})",
            _gameMinPct, _gameMaxPct, BoostName(_gameBoostMode), _savedMin, _savedMax, _savedBoost));
        _applied = true;
    }

    public static void OnGameEnd()
    {
        if (!_applied) return;
        int min = _savedMin >= 0 ? _savedMin : 5;
        int max = _savedMax >= 0 ? _savedMax : 100;
        int boost = _savedBoost >= 0 ? _savedBoost : 1;
        SetValue("PROCTHROTTLEMIN", min);
        SetValue("PROCTHROTTLEMAX", max);
        if (_savedBoost >= 0) SetValue("PERFBOOSTMODE", boost);
        if (_switchScheme && _savedScheme.Length > 0)
        {
            Run("powercfg /setactive " + _savedScheme);
            Log("power profile: scheme restored to " + _savedScheme);
        }
        Log(string.Format("power profile: game end -> restored min {0}% max {1}% boost {2}", min, max, BoostName(boost)));
        _applied = false;
    }

    /// <summary>当前电源方案 GUID。</summary>
    public static string ActiveScheme()
    {
        try
        {
            string output = Run("powercfg /getactivescheme");
            int idx = output.IndexOf("GUID:", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            string rest = output.Substring(idx + 5).Trim();
            int sp = rest.IndexOf((char)0x20);
            if (sp > 0) rest = rest.Substring(0, sp);
            return rest.Trim();
        }
        catch { return ""; }
    }

    /// <summary>找到（必要时创建）专用游戏方案，然后切过去。</summary>
    private static void SwitchToGameScheme()
    {
        try
        {
            string guid = FindSchemeByName(GameSchemeName);
            if (guid.Length == 0)
            {
                // 复制当前方案，再改名
                string cur = ActiveScheme();
                if (cur.Length == 0) { Log("power profile: cannot read active scheme, skipped switching"); return; }
                string output = Run("powercfg -duplicatescheme " + cur);
                int idx = output.IndexOf("GUID:", StringComparison.OrdinalIgnoreCase);
                if (idx < 0) { Log("power profile: duplicate failed: " + output.Trim()); return; }
                string rest = output.Substring(idx + 5).Trim();
                int sp = rest.IndexOf((char)0x20);
                if (sp > 0) rest = rest.Substring(0, sp);
                guid = rest.Trim();
                Run("powercfg -changename " + guid + " \"" + GameSchemeName + "\" \"GameCrashDiag 游戏时使用：处理器最小状态拉高、PCIe 不节能\"");
                Log("power profile: created scheme " + guid);
            }
            Run("powercfg /setactive " + guid);
            Log("power profile: switched to game scheme " + guid);
        }
        catch (Exception ex) { Log("power profile: switch scheme failed: " + ex.Message); }
    }

    private static string FindSchemeByName(string name)
    {
        try
        {
            string output = Run("powercfg /list");
            foreach (string line in output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                int idx = line.IndexOf("GUID:", StringComparison.OrdinalIgnoreCase);
                if (idx < 0) continue;
                string rest = line.Substring(idx + 5).Trim();
                int sp = rest.IndexOf((char)0x20);
                if (sp > 0) rest = rest.Substring(0, sp);
                return rest.Trim();
            }
        }
        catch { }
        return "";
    }

    // ── powercfg 封装 ─────────────────────────────────────────────

    private static int ReadValue(string alias)
    {
        try
        {
            string output = Run("powercfg /query SCHEME_CURRENT SUB_PROCESSOR " + alias);
            int idx = output.IndexOf("当前交流电源设置索引", StringComparison.Ordinal);
            if (idx < 0) return -1;
            string rest = output.Substring(idx);
            int colon = rest.IndexOf(':');
            if (colon < 0) return -1;
            string hex = rest.Substring(colon + 1).Trim();
            int sp = hex.IndexOf(' ');
            if (sp > 0) hex = hex.Substring(0, sp);
            int value;
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(hex.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out value)) return value;
            }
            return -1;
        }
        catch { return -1; }
    }

    private static bool SetValue(string alias, int value)
    {
        try
        {
            string hex = value.ToString("X");
            Run("powercfg /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR " + alias + " 0x" + hex);
            Run("powercfg /setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR " + alias + " 0x" + hex);
            Run("powercfg /setactive SCHEME_CURRENT");
            return true;
        }
        catch (Exception ex) { Log("power profile: set " + alias + " failed: " + ex.Message); return false; }
    }

    private static string Run(string args)
    {
        string exe = Path.Combine(Environment.SystemDirectory, "powercfg.exe");
        // 调用方写的是 "powercfg /query ..."，这里把前缀去掉，否则会变成 "powercfg.exe powercfg /query"
        if (args.StartsWith("powercfg ", StringComparison.OrdinalIgnoreCase))
            args = args.Substring("powercfg ".Length);
        var psi = new ProcessStartInfo(exe, args);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = Encoding.Default;
        psi.StandardErrorEncoding = Encoding.Default;
        using (var p = Process.Start(psi))
        {
            string o = p.StandardOutput.ReadToEnd();
            string e = p.StandardError.ReadToEnd();
            p.WaitForExit(8000);
            return o + e;
        }
    }

    private static void Log(string msg)
    {
        try { Action<string> h = MainForm.LogHook; if (h != null) h(msg); } catch { }
    }
}
