using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

// 显卡频率/功耗控制（v7 实验功能，默认关闭）
//
// 为什么需要提权助手：这台笔记本上
//   · NVML 的 nvmlDeviceSetPowerManagementLimit → Not Supported
//   · NVAPI 的 ClientPowerPolicies* → 结构不兼容 / 接口未导出
//   · nvidia-smi -lgc / -pl → 驱动支持，但必须管理员
// 所以主程序（普通权限）把命令写成文件，由提权助手（计划任务、最高权限）执行 nvidia-smi。
//
// 备用通道：如果助手没装，可以退回到让 Afterburner 加载档位（不需要助手）。
public static class GpuControl
{
    private static string _root = "";
    private static bool _enabled;
    private static string _mode = "helper";      // helper | afterburner | off
    private static int _clockCapMhz;              // 0 = 不限制
    private static int _powerLimitW;              // 0 = 不改
    private static string _gameAbProfile = "1";
    private static string[] _onlyGames = new string[0];   // 空 = 所有游戏；否则只对名单里的生效
    private static bool _fallbackAll;                     // 名单外的游戏也锁频（只锁名单内 = false）
    public static event Action<string> GameSkipped;       // 被名单挡下时通知界面（弹气泡）
    private static string _idleAbProfile = "2";
    private static bool _applied;

    public static bool Enabled { get { return _enabled; } }
    public static string Mode { get { return _mode; } }
    public static int ClockCapMhz { get { return _clockCapMhz; } }
    public static int PowerLimitW { get { return _powerLimitW; } }
    public static bool Applied { get { return _applied; } }
    public static string[] OnlyGames { get { return _onlyGames; } }
    public static bool FallbackAll { get { return _fallbackAll; } }

    private static string IniPath { get { return Path.Combine(_root, "data", "gpu_control.ini"); } }
    private static string CmdPath { get { return Path.Combine(_root, "data", "gpu_cmd.txt"); } }
    private static string StatusPath { get { return Path.Combine(_root, "data", "gpu_status.txt"); } }
    private static string HelperReadyPath { get { return Path.Combine(_root, "data", "gpu_helper.heartbeat"); } }

    public static void Init(string root)
    {
        _root = root;
        Load();
        ClearLeftoverLock();   // 上次如果崩溃/被强杀，锁频可能还留着，启动时清一次
    }

    /// <summary>启动时清掉可能残留的锁频（rgc 是幂等的，没有锁也能安全执行）。</summary>
    public static void ClearLeftoverLock()
    {
        try
        {
            if (GpuMode.IsIGpu) return;
            if (!HelperAlive()) return;
            Send("rgc");
            Log("gpu control: sent rgc on startup to clear any leftover clock lock");
        }
        catch { }
    }

    public static void Load()
    {
        _enabled = false;
        _mode = "helper";
        _clockCapMhz = 1800;
        _powerLimitW = 0;
        _gameAbProfile = "1";
        _idleAbProfile = "2";
        _onlyGames = new string[0];
        _fallbackAll = false;
        try
        {
            if (!File.Exists(IniPath))
            {
                // 第一次运行写一份默认配置（功能关着）
                Save(false, "helper", 1800, 0, "1", "2", "", false);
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
                else if (k == "mode") _mode = v.ToLowerInvariant();
                else if (k == "clock_cap_mhz") { int.TryParse(v, out n); _clockCapMhz = n; }
                else if (k == "power_limit_w") { int.TryParse(v, out n); _powerLimitW = n; }
                else if (k == "ab_game_profile") _gameAbProfile = v;
                else if (k == "ab_idle_profile") _idleAbProfile = v;
                else if (k == "only_games") _onlyGames = ParseGames(v);
                else if (k == "fallback_all") _fallbackAll = (v == "1");
            }
        }
        catch { }
    }

    public static void Save(bool enabled, string mode, int clockCapMhz, int powerLimitW,
                            string gameProfile, string idleProfile, string onlyGames, bool fallbackAll)
    {
        string before = "cap " + _clockCapMhz + "MHz/PL " + _powerLimitW + "W/enabled " + (_enabled ? 1 : 0);
        _fallbackAll = fallbackAll;
        _onlyGames = ParseGames(onlyGames);
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            var sb = new StringBuilder();
            sb.AppendLine("# 显卡控制（v7 实验功能）");
            sb.AppendLine("# enabled=1 才生效；mode=helper 用 nvidia-smi 提权助手，mode=afterburner 用 AB 档位");
            sb.AppendLine("# clock_cap_mhz=0 表示不限制；power_limit_w=0 表示不改");
            sb.AppendLine("enabled=" + (enabled ? "1" : "0"));
            sb.AppendLine("mode=" + (mode ?? "helper"));
            sb.AppendLine("clock_cap_mhz=" + clockCapMhz);
            sb.AppendLine("power_limit_w=" + powerLimitW);
            sb.AppendLine("ab_game_profile=" + (gameProfile ?? "1"));
            sb.AppendLine("ab_idle_profile=" + (idleProfile ?? "2"));
            sb.AppendLine("# only_games: 只对这些游戏生效（逗号分隔）；留空 = 所有游戏");
            sb.AppendLine("only_games=" + string.Join(", ", _onlyGames));
            sb.AppendLine("# fallback_all=1 表示名单外的游戏也锁频；0 表示只锁名单内");
            sb.AppendLine("fallback_all=" + (_fallbackAll ? "1" : "0"));
            File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
        Load();
        ChangeLog.Append(_root, "gpu", "settings", before,
            "cap " + _clockCapMhz + "MHz/PL " + _powerLimitW + "W/enabled " + (_enabled ? 1 : 0), "UI save");
    }

    /// <summary>助手有没有在跑（心跳文件 5 秒内更新）。</summary>
    public static bool HelperAlive()
    {
        try
        {
            if (!File.Exists(HelperReadyPath)) return false;
            return (DateTime.Now - File.GetLastWriteTime(HelperReadyPath)).TotalSeconds < 6;
        }
        catch { return false; }
    }

    public static string StatusText()
    {
        if (GpuMode.IsIGpu)
            return I18n.L("核显模式：不支持显卡锁频/功耗限制", "iGPU mode: GPU clock/power limits are not supported");
        if (!_enabled)
            return I18n.L("显卡控制：未启用（默认关闭）", "GPU control: off (disabled by default)");
        if (_mode == "afterburner")
            return string.Format(I18n.L("显卡控制：Afterburner 档位（游戏 {0} / 空闲 {1}）", "GPU control: Afterburner profile (game {0} / idle {1})"), _gameAbProfile, _idleAbProfile);
        string helper = HelperAlive() ? I18n.L("助手在线", "helper online") : I18n.L("助手未安装", "helper not installed");
        string scope = _onlyGames.Length == 0 ? I18n.L("所有游戏", "all games") : (string.Join("/", _onlyGames) + (_fallbackAll ? I18n.L("（其余也锁）", " (others capped too)") : I18n.L("（仅名单）", " (list only)")));
        string cap = _clockCapMhz > 0 ? (I18n.L("上限 ", "cap ") + _clockCapMhz + "MHz") : I18n.L("不限频", "no clock cap");
        string pl = _powerLimitW > 0 ? (" / " + _powerLimitW + "W") : "";
        return string.Format(I18n.L("显卡控制：{0} · {1}{2} · 生效于 {3} · {4}", "GPU control: {0} · {1}{2} · for {3} · {4}"), helper, cap, pl, scope, _applied ? I18n.L("已应用", "applied") : I18n.L("待命", "idle"));
    }

    /// <summary>游戏开始：按设置限制频率/功耗。</summary>
    public static void OnGameStart(string gameName)
    {
        Load();
        if (GpuMode.IsIGpu) { Log("gpu control: iGPU mode, clock cap not supported, skipped"); return; }
        if (!_enabled || _mode == "off") return;

        // 只对指定游戏生效时，先看这一局在不在名单里
        if (_onlyGames.Length > 0)
        {
            string key = (gameName ?? "").ToLowerInvariant();
            if (key.EndsWith(".exe")) key = key.Substring(0, key.Length - 4);
            bool match = false;
            foreach (string g in _onlyGames)
                if (Matches(g, key)) { match = true; break; }
            if (!match)
            {
                if (!_fallbackAll)
                {
                    Log("gpu control: " + gameName + " is not in only_games, skipped");
                    try { if (GameSkipped != null) GameSkipped(gameName); } catch { }
                    return;
                }
                Log("gpu control: " + gameName + " not in only_games but fallback_all=1, applying anyway");
            }
        }

        if (_mode == "afterburner")
        {
            ApplyAfterburner(_gameAbProfile, "game start");
            _applied = true;
            return;
        }

        if (!HelperAlive())
        {
            Log("gpu control: helper not running, skipped (run the one-time install script)");
            return;
        }
        if (_clockCapMhz > 0)
            Send("lgc 0," + _clockCapMhz);
        if (_powerLimitW > 0)
            Send("pl " + _powerLimitW);
        _applied = true;
        ChangeLog.Append(_root, "gpu", "game start", "defaults",
            "cap " + _clockCapMhz + "MHz/PL " + _powerLimitW + "W", gameName);
        Log("gpu control: applied clock cap " + _clockCapMhz + "MHz / power " + _powerLimitW + "W");
    }

    /// <summary>关闭锁频/功耗限制（保留配置值，deactivate），并恢复当前频率。</summary>
    public static void Disable()
    {
        try
        {
            Load();
            string before = (_enabled ? "enabled " : "off ") + _clockCapMhz + "MHz/" + _powerLimitW + "W";
            string only = string.Join(", ", _onlyGames);
            Save(false, _mode, _clockCapMhz, _powerLimitW, _gameAbProfile, _idleAbProfile, only, _fallbackAll);
            try { if (HelperAlive()) Send("rgc"); } catch { }
            _applied = false;
            ChangeLog.Append(_root, "gpu", "disable all limits", before, "off", "user");
        }
        catch { }
    }

    /// <summary>游戏结束：恢复默认。</summary>
    public static void OnGameEnd()
    {
        if (!_applied) return;
        if (_mode == "afterburner")
        {
            ApplyAfterburner(_idleAbProfile, "game end");
        }
        else if (HelperAlive())
        {
            Send("rgc");   // 恢复频率上限；本机不支持改功耗，所以不发 pl
        }
        _applied = false;
        ChangeLog.Append(_root, "gpu", "game end", "cap " + _clockCapMhz + "MHz/PL " + _powerLimitW + "W",
            "defaults (rgc)", "");
        Log("gpu control: restored defaults");
    }

    private static void ApplyAfterburner(string profile, string why)
    {
        try
        {
            string ab = @"D:\Program Files (x86)\MSI Afterburner\MSIAfterburner.exe";
            if (!File.Exists(ab)) { Log("gpu control: Afterburner not found"); return; }
            var psi = new ProcessStartInfo(ab, "/profile" + profile);
            psi.UseShellExecute = true;
            psi.WindowStyle = ProcessWindowStyle.Minimized;
            Process.Start(psi);
            Log("gpu control: afterburner profile " + profile + " (" + why + ")");
        }
        catch (Exception ex) { Log("gpu control: afterburner failed: " + ex.Message); }
    }

    public static void Send(string command)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            // 追加而不是覆盖：游戏结束时可能连着发 rgc 和其它命令，覆盖会丢
            File.AppendAllText(CmdPath, command + Environment.NewLine, new UTF8Encoding(false));
            Log("gpu control: queued '" + command + "'");
        }
        catch (Exception ex) { Log("gpu control: queue failed: " + ex.Message); }
    }

    /// <summary>提权助手主循环：读命令文件 → 执行 nvidia-smi → 写结果。</summary>
    public static int RunHelper(string root)
    {
        _root = root;
        try { GpuMode.Detect(); } catch { }
        string log = Path.Combine(root, "data", "gpu_helper.log");
        string heartbeat = Path.Combine(root, "data", "gpu_helper.heartbeat");
        string cmd = Path.Combine(root, "data", "gpu_cmd.txt");
        Directory.CreateDirectory(Path.Combine(root, "data"));

        // 同一个提权进程顺便把 CPU 真实温度写出来（PawnIO 设备只允许管理员访问）
        string cpuSample = Path.Combine(root, "data", "cpu-sample.txt");
        string gpuSample = Path.Combine(root, "data", "gpu-lhm-sample.txt");
        string cpuLog = Path.Combine(root, "data", "cpu-log.csv");
        object tempLock = new object();
        System.Threading.Tasks.Task tempTask = null;
        double tempPkg = 0, tempCore = 0, lastPower = 0, _tmpPower = 0, tempPower = 0;
        int tempCores = 0;
        DateTime tempAt = DateTime.MinValue;
        CpuSensors.Init(Path.Combine(root, "thirdparty", "lhm"));
        CpuMsrPower.Init(Path.Combine(root, "thirdparty", "lhm"));
        WriteLog(log, "cpu msr power available=" + CpuMsrPower.Ready);
        WriteLog(log, "helper started, cpu sensors ready=" + CpuSensors.Ready);
        bool maintPaused = false;
        while (true)
        {
            try
            {
                File.WriteAllText(heartbeat, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), new UTF8Encoding(false));

                // 维护模式：关闭 CPU 传感器（释放 PawnIO），不处理命令；心跳照常
                if (MaintenanceMode.IsActive(root))
                {
                    if (!maintPaused && (tempTask == null || tempTask.IsCompleted))
                    {
                        try { CpuSensors.Close(); } catch { }
                        try { CpuMsrPower.Close(); } catch { }
                        maintPaused = true;
                        WriteLog(log, "maintenance mode: cpu sensors closed (PawnIO released)");
                        try
                        {
                            File.WriteAllText(cpuSample, DateTime.Now.Ticks + "|0|0|0|0|0", new UTF8Encoding(false));
                        }
                        catch { }
                    }
                    System.Threading.Thread.Sleep(1000);
                    continue;
                }
                if (maintPaused)
                {
                    string lhmDir = Path.Combine(root, "thirdparty", "lhm");
                    try { CpuSensors.Init(lhmDir); } catch { }
                    try { CpuMsrPower.Init(lhmDir); } catch { }
                    maintPaused = false;
                    WriteLog(log, "maintenance mode ended: cpu sensors reopened");
                }
                try
                {
                    // 温度：后台线程读，卡住就沿用上次值（LHM 轮询在满载下可能阻塞十几秒）
                    if (tempTask == null || tempTask.IsCompleted)
                    {
                        tempTask = System.Threading.Tasks.Task.Factory.StartNew(delegate
                        {
                            try
                            {
                                double pT, cT, pW;
                                int c;
                                if (CpuSensors.Read(out pT, out cT, out pW, out c))
                                {
                                    _tmpPower = pW;
                                    lock (tempLock)
                                    {
                                        tempPkg = pT; tempCore = cT; tempCores = c; tempPower = _tmpPower;
                                        tempAt = DateTime.Now;
                                    }
                                }
                                // 核显（Intel/AMD）走 LHM：写成和 NVML 相同的采样格式，主程序按模式选择读取
                                try
                                {
                                    if (!GpuMode.IsIGpu) return;
                                    double gT, gP, gMemU, gMemT; int gClk, gUtil; string gName;
                                    if (CpuSensors.ReadGpu(out gT, out gP, out gClk, out gUtil, out gMemU, out gMemT, out gName))
                                    {
                                        string gline = DateTime.Now.Ticks + "|" +
                                            gT.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "|" +
                                            gP.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "|" +
                                            gClk + "|0|" + gUtil + "|0|" +
                                            gMemU.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "|" +
                                            gMemT.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "|P0|0|0|" + gName;
                                        File.WriteAllText(gpuSample, gline, new UTF8Encoding(false));
                                    }
                                }
                                catch { }
                            }
                            catch { }
                        });
                    }

                    // 功耗：直接读 MSR 能量计数器（0x611），几毫秒，不受负载影响
                    double msrWatts = CpuMsrPower.Ready ? CpuMsrPower.ReadWatts() : lastPower;
                    bool tempFresh = tempAt != DateTime.MinValue && (DateTime.Now - tempAt).TotalSeconds <= 5;
                    double watts = tempFresh ? tempPower : msrWatts;
                    lastPower = watts;

                    double pkg, core; int cores; DateTime at;
                    lock (tempLock) { pkg = tempPkg; core = tempCore; cores = tempCores; at = tempAt; }

                    string line = DateTime.Now.Ticks + "|" +
                                  (pkg <= 0 ? "0" : pkg.ToString("0.0")) + "|" +
                                  (core <= 0 ? "0" : core.ToString("0.0")) + "|" +
                                  (watts <= 0 ? "0" : watts.ToString("0.0")) + "|" + cores +
                                  "|" + (tempFresh ? "1" : "0");
                    File.WriteAllText(cpuSample, line, new UTF8Encoding(false));
                    try
                    {
                        var sbLog = new StringBuilder();
                        sbLog.Append(DateTime.Now.ToString("HH:mm:ss")).Append(',')
                             .Append((pkg <= 0 ? "0" : pkg.ToString("0.0"))).Append(',')
                             .Append((watts <= 0 ? "0" : watts.ToString("0.0"))).Append(',')
                             .Append(tempFresh ? "1" : "0").AppendLine();
                        File.AppendAllText(cpuLog, sbLog.ToString(), new UTF8Encoding(false));
                        // 控制文件大小：超过约 200KB 就只留最后 3000 行
                        try
                        {
                            var fi = new FileInfo(cpuLog);
                            if (fi.Exists && fi.Length > 200 * 1024)
                            {
                                string[] all = File.ReadAllLines(cpuLog);
                                int keep = Math.Min(3000, all.Length);
                                var tail = new string[keep];
                                Array.Copy(all, all.Length - keep, tail, 0, keep);
                                File.WriteAllLines(cpuLog, tail, new UTF8Encoding(false));
                            }
                        }
                        catch { }
                    }
                    catch { }
                }
                catch { }
                if (File.Exists(cmd))
                {
                    string[] queued = File.ReadAllLines(cmd, Encoding.UTF8);
                    File.Delete(cmd);
                    foreach (string raw in queued)
                    {
                        string line = (raw ?? "").Trim();
                        if (line.Length == 0) continue;
                        if (System.Text.RegularExpressions.Regex.IsMatch(line, @"^\d{2}:\d{2}:\d{2}$")) continue;
                        string[] tok = line.Split(' ');
                        string verb = tok[0].ToLowerInvariant();
                        string result = "";
                        if (verb == "lgc" && tok.Length > 1)
                            result = RunSmi("-lgc " + tok[1]);
                        else if (verb == "pl" && tok.Length > 1)
                            result = RunSmi("-pl " + tok[1]);
                        else if (verb == "rgc")
                            result = RunSmi("-rgc");
                        else if (verb == "cpupl" && tok.Length > 2)
                        {
                            int pl1v, pl2v;
                            if (int.TryParse(tok[1], out pl1v) && int.TryParse(tok[2], out pl2v))
                            {
                                result = CpuPower.ApplyPl(pl1v, pl2v, log);
                                try
                                {
                                    int a, b;
                                    if (CpuMsrPower.ReadPackageLimits(out a, out b))
                                        File.WriteAllText(Path.Combine(root, "data", "pl-readback.txt"),
                                            a + "|" + b + "|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                                            new UTF8Encoding(false));
                                }
                                catch { }
                            }
                            else
                                result = "bad cpupl args (need: cpupl 55 75)";
                        }
                        else
                            result = "unknown command: " + line;
                        WriteLog(log, line + " -> " + result);
                        if (result.IndexOf("not supported", StringComparison.OrdinalIgnoreCase) >= 0)
                            WriteLog(log, "NOTE: this GPU/driver does not support that command (power limit is unsupported on this laptop)");
                        try
                        {
                            File.WriteAllText(Path.Combine(root, "data", "gpu_status.txt"),
                                DateTime.Now.ToString("HH:mm:ss") + "|" + line + "|" + result + Environment.NewLine,
                                new UTF8Encoding(false));
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { WriteLog(log, "helper error: " + ex.Message); }
            System.Threading.Thread.Sleep(1000);
        }
    }

    private static string RunSmi(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("nvidia-smi", args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                string e = p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                string s = (o + " " + e).Replace("\r", " ").Replace("\n", " ").Trim();
                if (s.Length > 200) s = s.Substring(0, 200);
                return "rc=" + p.ExitCode + " " + s;
            }
        }
        catch (Exception ex) { return "error: " + ex.Message; }
    }

    private static void WriteLog(string path, string msg)
    {
        try
        {
            File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine,
                new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>名单匹配：支持通配符 * 和子串（bf 会匹配 bf6、bf2042）。</summary>
    private static bool Matches(string pattern, string key)
    {
        if (string.IsNullOrEmpty(pattern) || string.IsNullOrEmpty(key)) return false;
        string p = pattern.ToLowerInvariant().Trim();
        if (p == key) return true;
        if (p.IndexOf('*') >= 0)
        {
            var rx = new System.Text.StringBuilder();
            rx.Append("^");
            foreach (char ch in p)
            {
                if (ch == '*') rx.Append(".*");
                else rx.Append(System.Text.RegularExpressions.Regex.Escape(ch.ToString()));
            }
            rx.Append("$");
            try { return System.Text.RegularExpressions.Regex.IsMatch(key, rx.ToString(), System.Text.RegularExpressions.RegexOptions.IgnoreCase); }
            catch { return false; }
        }
        // 无通配符时允许"前缀/子串"：cs2 命中 counterstrike2？反过来 key 包含 p 也算
        return key.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0
            || p.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string[] ParseGames(string value)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(value)) return list.ToArray();
        foreach (string part in value.Split(new char[] { ',', '，', '|', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string x = part.Trim().ToLowerInvariant();
            if (x.EndsWith(".exe")) x = x.Substring(0, x.Length - 4);
            if (x.Length > 0) list.Add(x);
        }
        return list.ToArray();
    }

    private static void Log(string msg)
    {
        try { Action<string> h = MainForm.LogHook; if (h != null) h(msg); }
        catch { }
    }
}
