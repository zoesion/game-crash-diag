using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// 游戏运行时暂停关屏。
//
// 逻辑很简单：名单里的 exe 在跑 → 把"在此时间后关闭显示"临时改成 0（永不关屏）；
// 不玩了 → 恢复成用户设置好的分钟数（默认 5）。只动"关屏"这一项，绝不碰睡眠/休眠/电源方案。
//
// 实现约束：
//   · 全程无窗口（powercfg 用 CreateNoWindow 起子进程）
//   · 每次写之前先读当前值，值已经对了就不写（避免和其他电源工具打架）
//   · 轮询 10 秒一次，状态不变不写日志
//   · 进程内不调用任何游戏相关 API，不注入、不 hook
public static class DisplayGuard
{
    public const string DefaultListPath = @"D:\AI\worlds\games.txt";

    private static string _root = "";
    private static string _iniPath = "";
    private static bool _inited;

    private static bool _enabled = true;        // 功能总开关
    private static int _minutes = 5;            // 不玩游戏时的关屏分钟数
    private static bool _silentFullscreenOff = true;   // 全屏但没声音时，是否照常关屏（默认 true）
    private static bool _applied;               // 当前是否处于"不关屏"
    private static int _lastTarget = -1;        // 上次成功写入的目标秒数
    private static int _baseAcSec = 300;        // 启动时读到的原始 AC 关屏超时
    private static int _baseDcSec = 300;
    private static bool _haveBase;

    private static string[] _names = new string[0];
    private static DateTime _listAt = DateTime.MinValue;
    private static DateTime _lastPoll = DateTime.MinValue;
    private static string _currentGame = "";
    private static string _autoGameLogged = "";
    private static string _videoAppLogged = "";
    private static string _silentLogged = "";
    private static DateTime _failAt = DateTime.MinValue;
    private static bool _failLogged;

    public static bool Enabled { get { return _enabled; } }
    public static int Minutes { get { return _minutes; } }
    public static bool SilentFullscreenOff { get { return _silentFullscreenOff; } }
    public static bool IsAwakeApplied { get { return _applied; } }
    public static string CurrentGame { get { return _currentGame; } }
    public static string ListPath { get { return DefaultListPath; } }

    /// <summary>菜单/托盘上显示的一行状态。</summary>
    public static string StatusText()
    {
            string policy = !_enabled
                ? I18n.L("不关屏（关屏开关已关）", "disabled")
                : I18n.L("关屏 " + _minutes + " 分钟", _minutes + " min");
            if (_applied)
                return I18n.L("不关屏中", "staying on") + I18n.L(" · 检测到 ", " · detected: ") +
                       (string.IsNullOrEmpty(_currentGame) ? I18n.L("游戏/视频", "game/video") : _currentGame);
            return policy + (_enabled && _currentGame.Length > 0 ? I18n.L(" · 检测到 ", " · detected: ") + _currentGame : "");
    }

    public static void Init(string root)
    {
        if (_inited) return;
        _inited = true;
        _root = root;
        _iniPath = Path.Combine(root, "data", "awake.ini");
        LoadSettings();
        LoadList(true);
        int ac, dc;
        if (QueryTimeouts(out ac, out dc))
        {
            if (ac >= 0) _baseAcSec = ac;
            if (dc >= 0) _baseDcSec = dc;
            _haveBase = true;
        }
        Log("display guard ready: enabled=" + _enabled + " minutes=" + _minutes +
            " silentFullscreenOff=" + _silentFullscreenOff +
            " baseline=" + _baseAcSec + "s/" + _baseDcSec + "s list=" + _names.Length + " names");
    }

    public static void SetEnabled(bool on)
    {
        if (_enabled == on) return;
        _enabled = on;
        SaveSettings();
        Log("display guard " + (on ? "enabled" : "disabled"));
        Tick(DateTime.Now, true);
    }

    public static void SetMinutes(int minutes)
    {
        if (minutes < 1) minutes = 1;
        if (minutes > 60) minutes = 60;
        int old = _minutes;
        _minutes = minutes;
        SaveSettings();
        Log("display minutes " + old + " -> " + minutes);
        if (!_applied) Tick(DateTime.Now, true);   // 不玩游戏时立刻按新值写一次
    }

    /// <summary>不玩游戏时，屏幕应该在多少秒后关闭（0 = 不关屏）。</summary>
    public static int ScreenTargetSeconds()
    {
        if (!_enabled) return 0;      // 关掉 → 永不关屏
        return _minutes * 60;
    }

    /// <summary>设置界面用：一次改开关和分钟数。</summary>
    public static void Apply(bool screenOffEnabled, int minutes, bool silentFullscreenOff)
    {
        if (minutes < 1) minutes = 1;
        if (minutes > 60) minutes = 60;
        bool changed = (_enabled != screenOffEnabled) || (_minutes != minutes) ||
                       (_silentFullscreenOff != silentFullscreenOff);
        _enabled = screenOffEnabled;
        _minutes = minutes;
        _silentFullscreenOff = silentFullscreenOff;
        if (!changed) return;
        SaveSettings();
        Log("settings: screenOff=" + _enabled + " minutes=" + _minutes);
        Tick(DateTime.Now, true);
    }

    /// <summary>每 10 秒检查一次；inGame 判定靠进程名。</summary>
    public static void Tick(DateTime now, bool force = false)
    {
        if (!_inited) return;
        if (!force && (now - _lastPoll).TotalSeconds < 10) return;
        _lastPoll = now;

        LoadList(false);

        // ① 先查名单（本机玩过的游戏都在里面，命中就最省事、零误判）
        string game = FindRunningGame();

        // ② 名单里没有 → 用全屏+内存特征判断是不是游戏
        if (game.Length == 0)
        {
            try
            {
                GameDetect.Hit hit = GameDetect.Find();
                if (hit != null)
                {
                    bool sound = false;
                    try { sound = AudioActivity.IsPlaying(); } catch { }

                    if (!sound && _silentFullscreenOff)
                    {
                        // 全屏但没声音，且设置是"无声也关屏" → 不当作游戏，允许按分钟关屏
                        if (hit.Name != _silentLogged)
                        {
                            _silentLogged = hit.Name;
                            Log("silent full screen ignored: " + hit.Name + " (no audio, option silentFullscreenOff=on)");
                        }
                    }
                    else
                    {
                        game = hit.Name;
                        if (game != _autoGameLogged)
                        {
                            _autoGameLogged = game;
                            Log("auto game detected: " + game + " (not in games.txt, full screen" + (sound ? " + audio" : " + audio off") + ")");
                        }
                    }
                }
            }
            catch { }
        }

        // ③ 还不是游戏 → 看前台是不是视频播放器（看视频时也不该关屏）
        bool video = false;
        if (game.Length == 0)
        {
            string fg = ForegroundProcess();
            if (IsVideoApp(fg) || IsBrowser(fg))
            {
                // 只看"前台是播放器/浏览器"不够（暂停、空界面也会命中），
                // 再确认系统确实在出声：窗口化看视频时这是最可靠的信号。
                bool sound = false;
                float peak = 0f;
                try { peak = AudioActivity.Peak(); sound = peak > 0.002f; } catch (Exception ex) { Log("audio probe failed: " + ex.Message); }

                if (sound)
                {
                    video = true;
                    game = fg;
                    if (fg != _videoAppLogged)
                    {
                        _videoAppLogged = fg;
                        Log("media playing in foreground: " + fg + " -> keeping display on");
                    }
                }
            }
        }

        _currentGame = game;

        // 玩游戏 / 看视频 → 一定不关屏；否则按设置
        int target = (game.Length > 0) ? 0 : ScreenTargetSeconds();
        if (target == _lastTarget) return;
        _lastTarget = target;

        if (SetTimeout(target, target, game.Length > 0 ? "game" : "idle"))
        {
            _applied = target == 0;
            if (game.Length > 0)
                Log("game running (" + game + ") -> monitor timeout 0 (never off)");
            else
                Log("no game -> monitor timeout " + (target == 0 ? "0 (never off)" : (target / 60) + " min"));
        }
        else
        {
            _lastTarget = -1;    // 失败了下轮重试
        }
    }

    /// <summary>退出时恢复到"不玩游戏"的状态，别把 0 留给用户。</summary>
    public static void RestoreOnExit()
    {
        if (!_applied) return;
        try
        {
            if (SetTimeout(_minutes * 60, _minutes * 60, "exit-restore")) _applied = false;
        }
        catch { }
    }

    // ── 名单 ─────────────────────────────────────────────────────

    private static void LoadList(bool force)
    {
        try
        {
            if (!File.Exists(DefaultListPath))
            {
                if (force || _names.Length > 0) _names = new string[0];
                return;
            }
            DateTime ts = File.GetLastWriteTime(DefaultListPath);
            if (!force && ts == _listAt) return;
            _listAt = ts;

            var list = new List<string>();
            foreach (string raw in File.ReadAllLines(DefaultListPath, Encoding.UTF8))
            {
                string s = raw.Trim();
                if (s.Length == 0 || s.StartsWith("#") || s.StartsWith(";")) continue;
                s = s.TrimStart('*');
                if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
                s = Path.GetFileName(s).Trim();
                if (s.Length > 0) list.Add(s);
            }
            _names = list.ToArray();
            Log("games list reloaded: " + _names.Length + " entries");
        }
        catch (Exception ex) { Log("games list load failed: " + ex.Message); }
    }

    // 视频播放器：这些进程在前台时，说明有人在全屏/窗口看视频，也不该关屏。
    // 浏览器不在这里 —— 浏览器全屏播放会被"全屏检测"兜住，窗口化播放时多数播放器会自己
    // 向系统申请 DISPLAY 电源请求，不需要我们干预。
    private static readonly string[] VideoApps = new string[]
    {
        "potplayermini64", "potplayermini", "potplayer64", "potplayer",
        "vlc", "mpv", "mpc-hc64", "mpc-hc", "mpc-be64", "mpc-be",
        "kmplayer", "gom", "gomplayer", "wmplayer",
        "bilibili", "qqplayer", "iqiyi", "youku", "bdcp"
    };

    // 浏览器窗口化看视频也算：只认"前台是浏览器且确实有声音在放"
    private static readonly string[] BrowserApps = new string[]
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc",
        "360se", "360chrome", "qqbrowser", "sogouexplorer", "chromium"
    };

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    /// <summary>当前前台的进程名（小写，不含 .exe）；取不到返回空串。</summary>
    private static string ForegroundProcess()
    {
        try
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return "";
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return "";
            using (var p = System.Diagnostics.Process.GetProcessById((int)pid))
                return (p.ProcessName ?? "").ToLowerInvariant();
        }
        catch { return ""; }
    }

    private static bool IsBrowser(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        for (int i = 0; i < BrowserApps.Length; i++)
            if (string.Equals(BrowserApps[i], name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool IsVideoApp(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        for (int i = 0; i < VideoApps.Length; i++)
            if (string.Equals(VideoApps[i], name, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    private static string FindRunningGame()
    {
        if (_names.Length == 0) return "";
        try
        {
            var wanted = new HashSet<string>(_names, StringComparer.OrdinalIgnoreCase);
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    if (wanted.Contains(p.ProcessName)) return p.ProcessName;
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
        return "";
    }

    // ── powercfg ─────────────────────────────────────────────────

    private static bool SetTimeout(int acSec, int dcSec, string why)
    {
        try
        {
            int ac, dc;
            QueryTimeouts(out ac, out dc);
            if (ac == acSec && dc == dcSec) return true;   // 已经是目标值，不重复写

            int rc1 = Run("powercfg.exe", "/change monitor-timeout-ac " + (acSec / 60));
            int rc2 = Run("powercfg.exe", "/change monitor-timeout-dc " + (dcSec / 60));
            bool ok = rc1 == 0 && rc2 == 0;
            if (!ok && !_failLogged)
            {
                _failLogged = true;
                _failAt = DateTime.Now;
                Log("powercfg failed (" + why + "): rc=" + rc1 + "/" + rc2);
            }
            else if (ok && _failLogged)
            {
                _failLogged = false;
                Log("powercfg recovered");
            }
            return ok;
        }
        catch (Exception ex)
        {
            if (!_failLogged) { _failLogged = true; Log("powercfg exception: " + ex.Message); }
            return false;
        }
    }

    private static bool QueryTimeouts(out int acSec, out int dcSec)
    {
        acSec = -1; dcSec = -1;
        try
        {
            string output = RunCapture("powercfg.exe", "/query SCHEME_CURRENT SUB_VIDEO VIDEOIDLE");
            if (string.IsNullOrEmpty(output)) return false;
            var found = new List<int>();
            foreach (string line in output.Split('\n'))
            {
                // 中文系统是"当前交流/直流电源设置索引"，英文是 "Current AC/DC Power Setting Index"
                if (line.IndexOf("索引", StringComparison.Ordinal) < 0 &&
                    line.IndexOf("Index", StringComparison.OrdinalIgnoreCase) < 0 &&
                    line.IndexOf("index", StringComparison.OrdinalIgnoreCase) < 0) continue;
                Match m = Regex.Match(line, "0x([0-9a-fA-F]{1,8})");
                if (!m.Success) continue;
                int v;
                if (int.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))
                    found.Add(v);
            }
            if (found.Count >= 2) { acSec = found[0]; dcSec = found[1]; return true; }
            if (found.Count == 1) { acSec = found[0]; dcSec = found[0]; return true; }
        }
        catch { }
        return false;
    }

    private static int Run(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (Process p = Process.Start(psi))
            {
                if (p == null) return -1;
                if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } return -1; }
                return p.ExitCode;
            }
        }
        catch { return -1; }
    }

    private static string RunCapture(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.Default,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (Process p = Process.Start(psi))
            {
                if (p == null) return "";
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(8000);
                return output;
            }
        }
        catch { return ""; }
    }

    // ── 设置持久化 ───────────────────────────────────────────────

    private static void LoadSettings()
    {
        try
        {
            if (!File.Exists(_iniPath)) return;
            foreach (string raw in File.ReadAllLines(_iniPath, Encoding.UTF8))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                if (k.Equals("enabled", StringComparison.OrdinalIgnoreCase))
                    _enabled = v != "0";
                else if (k.Equals("silent_fullscreen_off", StringComparison.OrdinalIgnoreCase))
                    _silentFullscreenOff = v != "0";
                else if (k.Equals("minutes", StringComparison.OrdinalIgnoreCase))
                {
                    int m;
                    if (int.TryParse(v, out m) && m >= 1 && m <= 60) _minutes = m;
                }
            }
        }
        catch { }
    }

    private static void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_iniPath));
            File.WriteAllText(_iniPath,
                "# 游戏时暂停关屏\nenabled=" + (_enabled ? "1" : "0") +
                "\nminutes=" + _minutes +
                "\nsilent_fullscreen_off=" + (_silentFullscreenOff ? "1" : "0") + "\n",
                new UTF8Encoding(false));
        }
        catch { }
    }

    private static void Log(string msg)
    {
        try
        {
            Action<string> hook = MainForm.LogHook;
            if (hook != null) hook("display: " + msg);
        }
        catch { }
    }
}
