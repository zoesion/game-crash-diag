using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

// 扫描本机已安装的游戏（Steam 库 + Epic 清单 + v7 见过的进程名），供"锁频名单"挑选。
public sealed class GameEntry
{
    public string Key;        // 进程名（小写，不带 .exe）
    public string Display;    // 显示名（优先商店名，其次 GameCatalog 的中文名）
    public string Source;     // Steam / Epic / 已检测 / 运行中
    public string Path;       // exe 路径（可能为空）
}

public static class GameScanner
{
    /// <summary>扫描本机游戏。耗时约 0.1~1 秒（取决于库大小）。</summary>
    public static List<GameEntry> Scan()
    {
        var map = new Dictionary<string, GameEntry>(StringComparer.OrdinalIgnoreCase);
        try { ScanSteam(map); } catch { }
        try { ScanEpic(map); } catch { }
        try { ScanSeen(map); } catch { }
        try { ScanRunning(map); } catch { }

        var list = new List<GameEntry>(map.Values);
        list.Sort(delegate (GameEntry a, GameEntry b) { return string.Compare(a.Display, b.Display, StringComparison.CurrentCultureIgnoreCase); });
        return list;
    }

    private static void Add(Dictionary<string, GameEntry> map, string key, string display, string source, string path)
    {
        if (string.IsNullOrEmpty(key)) return;
        string k = key.ToLowerInvariant();
        if (k.EndsWith(".exe")) k = k.Substring(0, k.Length - 4);
        if (k.Length == 0) return;
        if (map.ContainsKey(k)) return;
        var e = new GameEntry();
        e.Key = k;
        string zh = GameCatalog.Display(k, true);
        bool hasZh = !string.Equals(zh, k, StringComparison.OrdinalIgnoreCase);
        if (hasZh && !string.IsNullOrEmpty(display) && !string.Equals(display, zh, StringComparison.OrdinalIgnoreCase))
            e.Display = zh + " / " + display;          // 中英文都给：战地6 / Battlefield 6
        else if (hasZh)
            e.Display = zh;
        else
            e.Display = string.IsNullOrEmpty(display) ? k : display;
        e.Source = source;
        e.Path = path ?? "";
        map[k] = e;
    }

    /// <summary>按 Steam appid 找到安装目录里的主程序（给快捷方式/url 解析用）。</summary>
    public static GameEntry FindBySteamAppId(string appId)
    {
        try
        {
            if (string.IsNullOrEmpty(appId)) return null;
            foreach (string lib in SteamLibraries())
            {
                string acf = Path.Combine(lib, "steamapps", "appmanifest_" + appId + ".acf");
                if (!File.Exists(acf)) continue;
                string text = File.ReadAllText(acf, Encoding.UTF8);
                Match mName = Regex.Match(text, "\"name\"\\s+\"(.+?)\"");
                Match mDir = Regex.Match(text, "\"installdir\"\\s+\"(.+?)\"");
                if (!mDir.Success) continue;
                string name = mName.Success ? mName.Groups[1].Value : appId;
                string dir = Path.Combine(lib, "steamapps", "common", mDir.Groups[1].Value);
                string exe = FindMainExe(dir, mDir.Groups[1].Value);
                if (exe == null) continue;
                var e = new GameEntry();
                e.Key = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
                string zh = GameCatalog.Display(e.Key, true);
                bool hasZh = !string.Equals(zh, e.Key, StringComparison.OrdinalIgnoreCase);
                string clean = CleanName(name);
                e.Display = hasZh && !string.Equals(clean, zh, StringComparison.OrdinalIgnoreCase) ? zh + " / " + clean : (hasZh ? zh : clean);
                e.Source = "Steam";
                e.Path = exe;
                return e;
            }
        }
        catch { }
        return null;
    }

    /// <summary>Steam 库目录列表（含主安装目录）。</summary>
    public static List<string> SteamLibraries()
    {
        var libs = new List<string>();
        string steam = null;
        try { steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; } catch { }
        if (string.IsNullOrEmpty(steam))
        {
            try { steam = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string; } catch { }
        }
        if (string.IsNullOrEmpty(steam) || !Directory.Exists(steam)) return libs;

        string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            try
            {
                foreach (string line in File.ReadAllLines(vdf, Encoding.UTF8))
                {
                    Match m = Regex.Match(line, "\"path\"\\s+\"(.+?)\"");
                    if (!m.Success) continue;
                    string p = m.Groups[1].Value.Replace(@"\\", @"\");
                    if (Directory.Exists(p) && !libs.Contains(p)) libs.Add(p);
                }
            }
            catch { }
        }
        if (!libs.Contains(steam)) libs.Add(steam);
        return libs;
    }

    /// <summary>把一个 exe 路径包装成条目（拖拽/手动指定时用）。</summary>
    public static GameEntry FromExe(string exePath, string source)
    {
        try
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
            var e = new GameEntry();
            e.Key = Path.GetFileNameWithoutExtension(exePath).ToLowerInvariant();
            string zh = GameCatalog.Display(e.Key, true);
            e.Display = string.Equals(zh, e.Key, StringComparison.OrdinalIgnoreCase) ? e.Key : zh + " / " + e.Key;
            e.Source = source;
            e.Path = exePath;
            return e;
        }
        catch { return null; }
    }

    private static void ScanSteam(Dictionary<string, GameEntry> map)
    {
        string steam = null;
        try { steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string; } catch { }
        if (string.IsNullOrEmpty(steam))
        {
            try { steam = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string; } catch { }
        }
        if (string.IsNullOrEmpty(steam) || !Directory.Exists(steam)) return;

        var libs = SteamLibraries();
        string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            try
            {
                foreach (string line in File.ReadAllLines(vdf, Encoding.UTF8))
                {
                    Match m = Regex.Match(line, "\"path\"\\s+\"(.+?)\"");
                    if (m.Success)
                    {
                        string p = m.Groups[1].Value.Replace(@"\\", @"\");
                        if (Directory.Exists(p) && !libs.Contains(p)) libs.Add(p);
                    }
                }
            }
            catch { }
        }
        if (!libs.Contains(steam)) libs.Add(steam);

        foreach (string lib in libs)
        {
            string apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            string[] acfs;
            try { acfs = Directory.GetFiles(apps, "*.acf"); } catch { continue; }
            foreach (string acf in acfs)
            {
                try
                {
                    string text = File.ReadAllText(acf, Encoding.UTF8);
                    Match mName = Regex.Match(text, "\"name\"\\s+\"(.+?)\"");
                    Match mDir = Regex.Match(text, "\"installdir\"\\s+\"(.+?)\"");
                    if (!mDir.Success) continue;
                    string name = mName.Success ? mName.Groups[1].Value : Path.GetFileNameWithoutExtension(acf);
                    string installDir = mDir.Groups[1].Value;
                    // 跳过明显不是游戏的东西
                    string lower = name.ToLowerInvariant();
                    if (lower.Contains("redistributable") || lower.Contains("soundtrack") || lower.Contains("sdk")
                        || lower.Contains("server") || lower.Contains("wallpaper engine") || lower.Contains("3dmark")
                        || lower.Contains("benchmark")) continue;

                    string dir = Path.Combine(apps, "common", installDir);
                    string exe = FindMainExe(dir, installDir);
                    if (exe == null) continue;
                    Add(map, Path.GetFileNameWithoutExtension(exe), CleanName(name), "Steam", exe);
                }
                catch { }
            }
        }
    }

    /// <summary>在游戏目录里找主程序：排除辅助程序，优先同名，否则取体积最大的。</summary>
    private static string FindMainExe(string dir, string hint)
    {
        try
        {
            if (!Directory.Exists(dir)) return null;
            string[] exes = Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories);
            if (exes.Length == 0) return null;

            string hintFlat = Regex.Replace(hint ?? "", @"[^A-Za-z0-9]", "").ToLowerInvariant();
            string best = null;
            long bestSize = -1;
            string bestShipping = null;
            long bestShippingSize = -1;

            foreach (string e in exes)
            {
                string n = Path.GetFileNameWithoutExtension(e);
                string lower = n.ToLowerInvariant();

                // 明显不是游戏主程序
                if (Regex.IsMatch(lower, "(unins|setup|installer|crash|report|helper|launcher|updater|vcredist|dxsetup|eac|anticheat|battleye|epicwebhelper|easyanticheat|steam_api|cef|notification)"))
                    continue;

                long size = 0;
                try { size = new FileInfo(e).Length; } catch { }

                string flat = Regex.Replace(n, @"[^A-Za-z0-9]", "").ToLowerInvariant();
                if (hintFlat.Length > 3 && flat == hintFlat) return e;
                if (hintFlat.Length > 3 && flat.StartsWith(hintFlat)) return e;

                // UE 游戏的主程序通常叫 xxx-Win64-Shipping.exe
                if (lower.Contains("shipping") && size > bestShippingSize) { bestShippingSize = size; bestShipping = e; }
                if (size > bestSize) { bestSize = size; best = e; }
            }
            if (bestShipping != null && bestShippingSize > 20L * 1024 * 1024) return bestShipping;
            return best;
        }
        catch { return null; }
    }
    private static string CleanName(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        return name.Replace("™", "").Replace("®", "").Replace("©", "").Replace("  ", " ").Trim();
    }

    private static void ScanEpic(Dictionary<string, GameEntry> map)
    {
        string manifests = @"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests";
        if (!Directory.Exists(manifests)) return;
        foreach (string file in Directory.GetFiles(manifests, "*.item"))
        {
            try
            {
                string text = File.ReadAllText(file, Encoding.UTF8);
                string display = JsonValue(text, "DisplayName");
                string install = JsonValue(text, "InstallLocation");
                string launch = JsonValue(text, "LaunchExecutable");
                if (string.IsNullOrEmpty(display) || string.IsNullOrEmpty(install)) continue;
                string exe = null;
                if (!string.IsNullOrEmpty(launch))
                {
                    string p = Path.Combine(install, launch.Replace('/', '\\'));
                    if (File.Exists(p)) exe = p;
                }
                if (exe == null) exe = FindMainExe(install, display);
                if (exe == null) continue;
                Add(map, Path.GetFileNameWithoutExtension(exe), CleanName(display), "Epic", exe);
            }
            catch { }
        }
    }

    private static string JsonValue(string json, string key)
    {
        Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        if (!m.Success) return null;
        return Regex.Unescape(m.Groups[1].Value);
    }

    /// <summary>v7 以前检测到过的游戏（data\games-seen.txt 与 logs 目录）。</summary>
    private static void ScanSeen(Dictionary<string, GameEntry> map)
    {
        foreach (string k in GameCatalog.Seen()) Add(map, k, null, I18n.L("已检测", "detected"), "");
    }

    /// <summary>当前正在运行、且像游戏的进程。</summary>
    private static void ScanRunning(Dictionary<string, GameEntry> map)
    {
        string[] names = GameCatalog.KnownKeys();
        foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcesses())
        {
            try
            {
                string k = p.ProcessName.ToLowerInvariant();
                if (Array.IndexOf(names, k) < 0) continue;
                Add(map, k, null, I18n.L("运行中", "running"), null);
            }
            catch { }
            finally { try { p.Dispose(); } catch { } }
        }
    }
}
