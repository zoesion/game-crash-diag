using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// CPU 功耗限制（PL1/PL2）：只在游戏时降功耗，退出后恢复。
//
// 为什么这么做而不是直接写 MSR：
//   · 写 MSR 需要内核驱动的写权限，我们不走自研驱动（签名成本/风控）
//   · 本机已有 ThrottleStop（能写 MSR），但它没有命令行接口
//   · 方案：改它的 ini（PL1/PL2 + NoSetPL），由提权助手启动它一次把值写进 MSR，然后立即关闭
//     —— ThrottleStop 退出后 MSR 保持，直到重启；不常驻、不自启
public static class CpuPower
{
    private static string _root;
    private static bool _enabled;
    private static int _gamePl1 = 55;
    private static int _gamePl2 = 75;
    private static int _idlePl1 = 120;   // "不限"用较高值代替（CPU 会自己按温度降频）
    private static int _idlePl2 = 150;
    private static bool _applied;
    // PL 时间窗（秒）：设短一点，进游戏后 1 秒内就生效，而不是等原厂的 ~28 秒
    private static int _tauSec = 1;
    // 每个游戏单独的 PL（优先于全局值）：game_pl=bf6:55/75
    private static readonly System.Collections.Generic.Dictionary<string, int[]> PerGame =
        new System.Collections.Generic.Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
    private static string[] _onlyGames = new string[0];
    private static string _mode = "auto";        // auto = 有 ThrottleStop 用它，否则用 powercfg 降频
    private static int _gameMaxPct = 85;         // powercfg 模式：游戏时处理器最大状态
    private static int _idleMaxPct = 100;
    public static string Mode { get { return _mode; } }
    public static bool ThrottleStopAvailable { get { return File.Exists(ThrottleStopExe); } }
    /// <summary>当前实际会用的后端：MSR（ThrottleStop）或 powercfg。</summary>
    public static string BackendName
    {
        get
        {
            if (_mode == "powercfg") return I18n.L("powercfg（纯 Windows 降频）", "powercfg (pure Windows throttling)");
            if (_mode == "throttlestop") return ThrottleStopAvailable ? I18n.L("MSR（ThrottleStop）", "MSR (ThrottleStop)") : I18n.L("MSR 不可用（缺 ThrottleStop）", "MSR unavailable (ThrottleStop missing)");
            return ThrottleStopAvailable ? I18n.L("MSR（ThrottleStop，推荐）", "MSR (ThrottleStop, recommended)") : I18n.L("powercfg（未装 ThrottleStop）", "powercfg (ThrottleStop not installed)");
        }
    }
    public static int GameMaxPct { get { return _gameMaxPct; } }

    public static bool Enabled { get { return _enabled; } }
    public static bool Applied { get { return _applied; } }
    public static int GamePl1 { get { return _gamePl1; } }
    public static System.Collections.Generic.Dictionary<string, int[]> PerGamePls { get { return PerGame; } }
    public static void SetPerGamePl(string game, int pl1, int pl2)
    {
        if (string.IsNullOrEmpty(game)) return;
        PerGame[game.Trim().ToLowerInvariant()] = new int[] { pl1, pl2 };
    }
    public static int GamePl2 { get { return _gamePl2; } }
    public static int IdlePl1 { get { return _idlePl1; } }
    public static int IdlePl2 { get { return _idlePl2; } }
    public static string OnlyGamesText { get { return string.Join(", ", _onlyGames); } }

    private static string IniPath { get { return Path.Combine(_root, "data", "cpu_pl.ini"); } }

    public static void Init(string root)
    {
        _root = root;
        Load();
    }

    public static void Load()
    {
        _enabled = false;
        _gamePl1 = 55; _gamePl2 = 75; _idlePl1 = 120; _idlePl2 = 150;
        _onlyGames = new string[0];
        try
        {
            if (!File.Exists(IniPath))
            {
                Save(_enabled, _gamePl1, _gamePl2, _idlePl1, _idlePl2, "");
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
                if (k == "enabled") _enabled = (v == "1");
                else if (k == "game_pl1") int.TryParse(v, out _gamePl1);
                else if (k == "game_pl2") int.TryParse(v, out _gamePl2);
                else if (k == "idle_pl1") int.TryParse(v, out _idlePl1);
                else if (k == "idle_pl2") int.TryParse(v, out _idlePl2);
                else if (k == "only_games") _onlyGames = ParseGames(v);
                else if (k == "game_pl")
                {
                    int colon = v.IndexOf(':');
                    int slash = v.IndexOf('/');
                    if (colon > 0 && slash > colon)
                    {
                        string g = v.Substring(0, colon).Trim().ToLowerInvariant();
                        int p1, p2;
                        if (int.TryParse(v.Substring(colon + 1, slash - colon - 1), out p1) &&
                            int.TryParse(v.Substring(slash + 1), out p2) && g.Length > 0)
                            PerGame[g] = new int[] { p1, p2 };
                    }
                }
                else if (k == "mode") _mode = v.ToLowerInvariant();
                else if (k == "game_max_pct") int.TryParse(v, out _gameMaxPct);
                else if (k == "idle_max_pct") int.TryParse(v, out _idleMaxPct);
            }
        }
        catch { }
    }

    public static void Save(bool enabled, int gamePl1, int gamePl2, int idlePl1, int idlePl2, string onlyGames)
    {
        string before = _gamePl1 + "/" + _gamePl2 + "W idle " + _idlePl1 + "/" + _idlePl2 + "W";
        _enabled = enabled;
        _gamePl1 = Math.Max(5, gamePl1);
        _gamePl2 = Math.Max(_gamePl1, gamePl2);
        _idlePl1 = Math.Max(5, idlePl1);
        _idlePl2 = Math.Max(_idlePl1, idlePl2);
        _onlyGames = ParseGames(onlyGames);
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            var sb = new StringBuilder();
            sb.AppendLine("# CPU 功耗限制（只在游戏时生效）");
            sb.AppendLine("# PL 单位 W；idle_* 是退出游戏后恢复的值（不用 0，用较高值代表“不限”）");
            sb.AppendLine("enabled=" + (_enabled ? "1" : "0"));
            sb.AppendLine("game_pl1=" + _gamePl1);
            sb.AppendLine("game_pl2=" + _gamePl2);
            sb.AppendLine("idle_pl1=" + _idlePl1);
            sb.AppendLine("idle_pl2=" + _idlePl2);
            sb.AppendLine("# only_games：只对这些游戏生效，留空 = 所有游戏（与显卡控制的名单独立）");
            sb.AppendLine("only_games=" + string.Join(", ", _onlyGames));
            foreach (var kv in PerGame)
                sb.AppendLine("game_pl=" + kv.Key + ":" + kv.Value[0] + "/" + kv.Value[1]);
            sb.AppendLine("# mode: auto = 有 ThrottleStop 就用它写 MSR（最准）；powercfg = 只用 Windows 降频（不依赖第三方）");
            sb.AppendLine("mode=" + _mode);
            sb.AppendLine("game_max_pct=" + _gameMaxPct);
            sb.AppendLine("idle_max_pct=" + _idleMaxPct);
            File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
        ChangeLog.Append(_root, "cpu", "settings", before,
            _gamePl1 + "/" + _gamePl2 + "W idle " + _idlePl1 + "/" + _idlePl2 + "W", "UI save");
    }

    private static string[] ParseGames(string value)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(value)) return list.ToArray();
        foreach (string part in value.Split(new char[] { ',', '，', '|', ';', '；', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string x = part.Trim().ToLowerInvariant();
            if (x.EndsWith(".exe")) x = x.Substring(0, x.Length - 4);
            if (x.Length > 0) list.Add(x);
        }
        return list.ToArray();
    }

    private static bool InScope(string gameName)
    {
        if (_onlyGames.Length == 0) return true;
        string key = (gameName ?? "").ToLowerInvariant();
        if (key.EndsWith(".exe")) key = key.Substring(0, key.Length - 4);
        foreach (string g in _onlyGames)
            if (string.Equals(g, key, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>游戏开始：把 PL 降到 game_*。</summary>
    public static void OnGameStart(string gameName)
    {
        try
        {
            Load();
            if (!_enabled) return;
            if (!InScope(gameName)) { Log("cpu power: " + gameName + " 不在 only_games，跳过"); return; }
            int usePl1 = _gamePl1, usePl2 = _gamePl2;
            string keyGame = (gameName ?? "").ToLowerInvariant();
            if (keyGame.EndsWith(".exe")) keyGame = keyGame.Substring(0, keyGame.Length - 4);
            int[] per;
            if (PerGame.TryGetValue(keyGame, out per)) { usePl1 = per[0]; usePl2 = per[1]; }

            bool haveTs = File.Exists(ThrottleStopExe);
            if (_mode == "powercfg" || (_mode == "auto" && !haveTs))
            {
                SetMaxState(_gameMaxPct);
                _applied = true;
                Log("cpu power: 游戏开始，处理器最大状态 " + _gameMaxPct + "%（powercfg 模式）");
                return;
            }
            if (!GpuControl.HelperAlive()) { Log("cpu power: 助手没在跑，跳过"); return; }
            GpuControl.Send("cpupl " + usePl1 + " " + usePl2);
            _applied = true;
            // 记录本局实际下发的值，崩溃报告用它做对比（全局 game_pl1 可能被按游戏覆盖）
            try
            {
                File.WriteAllText(Path.Combine(_root, "data", "pl-applied.txt"),
                    usePl1 + "|" + usePl2 + "|" + DateTime.Now.Ticks,
                    new UTF8Encoding(false));
            }
            catch { }
            ChangeLog.Append(_root, "cpu", "game start", "global " + _gamePl1 + "/" + _gamePl2 + "W",
                "applied " + usePl1 + "/" + usePl2 + "W", (per != null ? "per-game" : "global") + " / " + gameName);
            Log("cpu power: 游戏开始，PL 降到 " + usePl1 + "/" + usePl2 + "W" + (per != null ? "（按游戏）" : ""));
        }
        catch (Exception ex) { Log("cpu power: start 失败 " + ex.Message); }
    }

    /// <summary>关闭 CPU PL 限制（保留配置值），并把当前 PL 恢复到 idle。</summary>
    public static void Disable()
    {
        try
        {
            Load();
            string before = (_enabled ? "enabled " : "off ") + _gamePl1 + "/" + _gamePl2 + "W";
            string only = string.Join(", ", _onlyGames);
            int g1 = _gamePl1, g2 = _gamePl2, i1 = _idlePl1, i2 = _idlePl2;
            Save(false, g1, g2, i1, i2, only);
            try { if (GpuControl.HelperAlive()) GpuControl.Send("cpupl " + i1 + " " + i2); } catch { }
            _applied = false;
            ChangeLog.Append(_root, "cpu", "disable all limits", before, "off", "user");
        }
        catch { }
    }

    /// <summary>游戏结束：恢复到 idle_*。</summary>
    public static void OnGameEnd()
    {
        try
        {
            if (!_applied) return;
            if (_mode == "powercfg" || (_mode == "auto" && !File.Exists(ThrottleStopExe)))
            {
                SetMaxState(_idleMaxPct);
                _applied = false;
                Log("cpu power: 游戏结束，处理器最大状态恢复 " + _idleMaxPct + "%");
                return;
            }
            if (GpuControl.HelperAlive())
            {
                GpuControl.Send("cpupl " + _idlePl1 + " " + _idlePl2);
                ChangeLog.Append(_root, "cpu", "game end", "game", "idle " + _idlePl1 + "/" + _idlePl2 + "W", "");
                Log("cpu power: 游戏结束，PL 恢复 " + _idlePl1 + "/" + _idlePl2 + "W");
            }
            _applied = false;
        }
        catch (Exception ex) { Log("cpu power: end 失败 " + ex.Message); }
    }

    public static string StatusText()
    {
        if (!_enabled) return I18n.L("CPU 功耗限制：未启用", "CPU power: off");
        string scope;
        if (_onlyGames.Length == 0) scope = I18n.L("所有游戏", "all games");
        else if (_onlyGames.Length == 1) scope = _onlyGames[0] + I18n.L("（仅名单）", " (list only)");
        else scope = _onlyGames[0] + I18n.L(" 等 " + _onlyGames.Length + " 个（仅名单）", " + " + (_onlyGames.Length - 1) + " more (list only)");
        return I18n.L("CPU 功耗限制：", "CPU power: ") + _gamePl1 + "/" + _gamePl2 + I18n.L("W · 生效于 ", "W · for ") + scope + " · " + (_applied ? I18n.L("已应用", "applied") : I18n.L("待命", "idle"));
    }

    /// <summary>用 MSR 读回验证 PL 是否真的生效；读不到就返回空串。</summary>
    public static string VerifyReadback()
    {
        int p1 = 0, p2 = 0;
        try
        {
            // 优先用提权助手写下的读回值（主进程没有 MSR 权限）
            string f = Path.Combine(_root, "data", "pl-readback.txt");
            if (File.Exists(f))
            {
                string[] parts = File.ReadAllText(f).Trim().Split('|');
                if (parts.Length >= 2) { int.TryParse(parts[0], out p1); int.TryParse(parts[1], out p2); }
            }
        }
        catch { }
        if (p1 <= 0 && p2 <= 0)
        {
            if (!CpuMsrPower.ReadPackageLimits(out p1, out p2)) return "";
        }
        if (p1 <= 0 && p2 <= 0) return "";

        // 期望值优先用"本局实际下发"的 pl-applied.txt（按游戏覆盖时全局值不准）
        int want1 = _gamePl1, want2 = _gamePl2;
        try
        {
            string applied = Path.Combine(_root, "data", "pl-applied.txt");
            if (File.Exists(applied))
            {
                string[] a = File.ReadAllText(applied).Trim().Split('|');
                int x1, x2;
                if (a.Length >= 2 && int.TryParse(a[0], out x1) && int.TryParse(a[1], out x2) && x1 > 0)
                {
                    want1 = x1; want2 = x2;
                }
            }
        }
        catch { }

        // 对局结束后 PL 已恢复成 idle 值，这是正常的，不算不一致
        if (Math.Abs(p1 - _idlePl1) <= 3 && Math.Abs(p2 - _idlePl2) <= 3)
            return string.Format(I18n.L("对局中设定 {0}/{1}W，结束后已恢复 {2}/{3}W",
                                        "set {0}/{1}W in game, restored to {2}/{3}W"),
                                 want1, want2, p1, p2);

        bool ok = Math.Abs(p1 - want1) <= 3 && Math.Abs(p2 - want2) <= 3;
        return string.Format(I18n.L("设定 {0}/{1}W，读回 {2}/{3}W{4}",
                                    "set {0}/{1}W, read back {2}/{3}W{4}"),
                             want1, want2, p1, p2,
                             ok ? I18n.L(" ✓", " ✓") : I18n.L(" ⚠ 不一致", " ⚠ mismatch"));
    }

    private static void Log(string msg)
    {
        try
        {
            if (MainForm.LogHook != null) MainForm.LogHook(msg);
        }
        catch { }
    }

    // ---------- 助手侧：改 ini + 短暂启动 ThrottleStop 写入 MSR ----------

    public const string ThrottleStopExe = @"D:\Tools\ThrottleStop_9.7\ThrottleStop.exe";
    private const string ThrottleStopIni = @"D:\Tools\ThrottleStop_9.7\ThrottleStop.ini";

    /// <summary>提权助手执行：把指定 PL 写进 MSR（借 ThrottleStop 一次启动）。</summary>
    public static string ApplyPl(int pl1, int pl2, string logPath)
    {
        var sb = new StringBuilder();
        try
        {
            if (!File.Exists(ThrottleStopExe)) return "throttlestop not found";
            if (!File.Exists(ThrottleStopIni)) return "throttlestop ini not found";

            string backup = ThrottleStopIni + ".gcd-bak";
            if (!File.Exists(backup)) File.Copy(ThrottleStopIni, backup, true);

            // 已经开着就先关掉，避免它持有旧值。
            // stop_ts=0 时不动用户正在运行的 ThrottleStop（会被部分杀软当成"结束安全进程"），
            // 这时如果它正在跑，就直接返回失败，让上层回退到 powercfg。
            bool stopTs = true;
            try
            {
                string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "cpu_pl.ini");
                if (File.Exists(cfg))
                {
                    foreach (string line in File.ReadAllLines(cfg, Encoding.UTF8))
                    {
                        string s = line.Trim();
                        if (s.StartsWith("stop_ts=")) stopTs = (s.Substring(8).Trim() != "0");
                    }
                }
            }
            catch { }
            if (stopTs)
            {
                try { foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcessesByName("ThrottleStop")) p.Kill(); } catch { }
                System.Threading.Thread.Sleep(500);
            }
            else if (System.Diagnostics.Process.GetProcessesByName("ThrottleStop").Length > 0)
            {
                return "throttlestop already running (stop_ts=0)";
            }

            string text = File.ReadAllText(ThrottleStopIni, Encoding.UTF8);
            // ThrottleStop 的 NoSetPL 位掩码会阻止它写 MSR（0xE 表示不写 PL1/PL2）。
            // 只改 ini 里的 PowerLimit 值是不够的，必须把它清掉。
            text = System.Text.RegularExpressions.Regex.Replace(text, "NoSetPL=0x[0-9A-Fa-f]+", "NoSetPL=0x0");
            text = System.Text.RegularExpressions.Regex.Replace(text, "MSRLock=0x[0-9A-Fa-f]+", "MSRLock=0x0");
            text = System.Text.RegularExpressions.Regex.Replace(text, "SyncMMIO=0x[0-9A-Fa-f]+", "SyncMMIO=0x1");
            text = SetIniValue(text, "PowerLimitEAX0", "0x" + EncodeMsrEax(pl1).ToString("X8"));
            text = SetIniValue(text, "PowerLimitEDX0", "0x" + EncodeMsrEdx(pl2).ToString("X8"));
            text = SetIniValue(text, "NoSetPL", "0xE");   // 让档位 1 应用 PL
            File.WriteAllText(ThrottleStopIni, text, new UTF8Encoding(false));

            var psi = new System.Diagnostics.ProcessStartInfo(ThrottleStopExe);
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetDirectoryName(ThrottleStopExe);
            var proc = System.Diagnostics.Process.Start(psi);
            System.Threading.Thread.Sleep(3500);           // 给它时间写 MSR
            try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
            System.Threading.Thread.Sleep(500);

            // 退出时它可能回写 ini，这里再写一次目标值，保持"下次启动也是这个数"
            if (File.Exists(ThrottleStopIni))
            {
                string again = File.ReadAllText(ThrottleStopIni, Encoding.UTF8);
                again = SetIniValue(again, "PowerLimitEAX0", "0x" + EncodeMsrEax(pl1).ToString("X8"));
                again = SetIniValue(again, "PowerLimitEDX0", "0x" + EncodeMsrEdx(pl2).ToString("X8"));
                again = SetIniValue(again, "NoSetPL", "0xE");
                File.WriteAllText(ThrottleStopIni, again, new UTF8Encoding(false));
            }

            sb.Append("applied PL1=" + pl1 + "W PL2=" + pl2 + "W");
            return sb.ToString();
        }
        catch (Exception ex) { return "cpupl error: " + ex.Message; }
    }

    /// <summary>用 powercfg 调"处理器最大状态"（纯 Windows API，不依赖任何第三方程序）。</summary>
    private static void SetMaxState(int pct)
    {
        try
        {
            const string guid = "bc5038f7-23e0-4960-96da-33abaf5935ec";
            var psi = new System.Diagnostics.ProcessStartInfo("powercfg",
                "/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR " + guid + " " + pct);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            using (var p = System.Diagnostics.Process.Start(psi)) p.WaitForExit(5000);
            var psi2 = new System.Diagnostics.ProcessStartInfo("powercfg", "/setactive SCHEME_CURRENT");
            psi2.UseShellExecute = false;
            psi2.CreateNoWindow = true;
            using (var p2 = System.Diagnostics.Process.Start(psi2)) p2.WaitForExit(5000);
        }
        catch (Exception ex) { Log("cpu power: powercfg 失败 " + ex.Message); }
    }

    private static string SetIniValue(string text, string key, string value)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        bool found = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) { lines[i] = key + "=" + value; found = true; }
        }
        if (!found) return text.TrimEnd() + "\n" + key + "=" + value + "\n";
        return string.Join("\r\n", lines);
    }

    /// <summary>MSR 0x610 的 EAX：PL1（位 14:0，1/8 W）+ 使能（位 15）+ 时间窗（位 23:17，0.25 秒单位）。</summary>
    private static uint EncodeMsrEax(int watts)
    {
        uint units = (uint)Math.Round(watts * 8.0);
        if (units > 0x7FFF) units = 0x7FFF;
        uint tau = TauUnits();
        return (units & 0x7FFFu) | 0x8000u | ((tau & 0x7Fu) << 17);
    }

    /// <summary>MSR 0x610 的 EDX：PL2（位 14:0）+ 使能（位 15）+ 时间窗（位 23:17）。</summary>
    private static uint EncodeMsrEdx(int watts)
    {
        uint units = (uint)Math.Round(watts * 8.0);
        if (units > 0x7FFF) units = 0x7FFF;
        uint tau = TauUnits();
        return (units & 0x7FFFu) | 0x8000u | ((tau & 0x7Fu) << 17);
    }

    /// <summary>时间窗换算：单位 0.25 秒，范围 1~31 秒。</summary>
    private static uint TauUnits()
    {
        int sec = _tauSec;
        if (sec < 1) sec = 1;
        if (sec > 31) sec = 31;
        return (uint)Math.Round(sec / 0.25);
    }
}
