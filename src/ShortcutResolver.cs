using System;
using System.IO;
using System.Text.RegularExpressions;

// 把拖进来的东西（快捷方式 / exe / .url / 文件夹）解析成"游戏条目"。
// 支持：.exe、.lnk（含 Steam/EA 启动参数）、.url（steam://rungameid/xxx 等）、目录。
public static class ShortcutResolver
{
    public sealed class Result
    {
        public GameEntry Entry;
        public string Error;
        public string Detail;
        public bool Ok { get { return Entry != null; } }
    }

    public static Result Resolve(string path)
    {
        var r = new Result();
        try
        {
            if (string.IsNullOrEmpty(path)) { r.Error = I18n.L("路径为空", "Empty path"); return r; }
            if (Directory.Exists(path))
            {
                string exe = FindExeInDir(path);
                if (exe == null) { r.Error = I18n.L("这个文件夹里没找到可执行文件", "No executable found in this folder"); return r; }
                r.Entry = GameScanner.FromExe(exe, I18n.L("拖入", "dropped"));
                r.Detail = exe;
                if (r.Entry == null) r.Error = I18n.L("无法识别该程序", "Could not recognise this program");
                return r;
            }
            if (!File.Exists(path)) { r.Error = I18n.L("文件不存在", "File does not exist"); return r; }

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".exe")
            {
                r.Entry = GameScanner.FromExe(path, I18n.L("拖入", "dropped"));
                r.Detail = path;
                if (r.Entry == null) r.Error = I18n.L("无法识别该程序", "Could not recognise this program");
                return r;
            }
            if (ext == ".lnk")
            {
                string target;
                string args;
                if (!ReadShortcut(path, out target, out args))
                {
                    r.Error = I18n.L("读不出快捷方式的目标（可能被安全策略限制）", "Cannot read the shortcut target (may be blocked by security policy)");
                    return r;
                }
                r.Detail = target + (string.IsNullOrEmpty(args) ? "" : " " + args);
                return FromLaunch(target, args, I18n.L("快捷方式", "shortcut"), r);
            }
            if (ext == ".url")
            {
                string url = ReadUrl(path);
                r.Detail = url;
                return FromUrl(url, r);
            }
            r.Error = I18n.L("不支持的类型：", "Unsupported type: ") + ext + I18n.L("（可拖 .lnk / .exe / .url / 文件夹）", " (drop a .lnk / .exe / .url / folder)");
            return r;
        }
        catch (Exception ex)
        {
            r.Error = ex.Message;
            return r;
        }
    }

    private static Result FromLaunch(string target, string args, string source, Result r)
    {
        try
        {
            string exeName = Path.GetFileName(target ?? "").ToLowerInvariant();
            // 不管目标是谁，先看参数里有没有 Steam 游戏 ID
            // （常见：steam.exe -applaunch 2807960、cmd /c start steam://rungameid/2807960）
            Match m = Regex.Match(args ?? "", "(?:rungameid/|applaunch)\\s*(\\d+)");
            if (m.Success)
            {
                var e = GameScanner.FindBySteamAppId(m.Groups[1].Value);
                if (e != null) { e.Source = source + " · Steam"; r.Entry = e; return r; }
                r.Error = I18n.L("识别到 Steam 游戏 ID ", "Found Steam game ID ") + m.Groups[1].Value + I18n.L("，但没找到安装目录（可能没装在这台机器上）", ", but its install folder is missing (not installed on this PC?)");
                return r;
            }
            // EA / Ubisoft / Epic 等启动器：优先解析链接里的游戏，解析不了就退化成启动器本身
            if (!string.IsNullOrEmpty(target) && File.Exists(target) && !IsLauncher(exeName))
            {
                r.Entry = GameScanner.FromExe(target, source);
                if (r.Entry != null) return r;
            }
            if (!string.IsNullOrEmpty(target) && File.Exists(target))
            {
                r.Entry = GameScanner.FromExe(target, source);
                if (r.Entry != null) { r.Detail = I18n.L("这是启动器：", "This is a launcher: ") + target; return r; }
            }
            r.Error = I18n.L("快捷方式指向的程序不存在：", "The program this shortcut points to does not exist: ") + (target ?? I18n.L("(空)", "(empty)"));
            return r;
        }
        catch (Exception ex) { r.Error = ex.Message; return r; }
    }

    private static bool IsLauncher(string exeName)
    {
        return exeName == "steam.exe" || exeName == "origin.exe" || exeName == "eadesktop.exe"
            || exeName == "upc.exe" || exeName == "ubisoftconnect.exe" || exeName == "epicgameslauncher.exe"
            || exeName == "battle.net.exe" || exeName == "launcher.exe" || exeName == "playnite.desktopapp.exe";
    }

    private static Result FromUrl(string url, Result r)
    {
        try
        {
            if (string.IsNullOrEmpty(url)) { r.Error = I18n.L("空的 url 文件", "Empty .url file"); return r; }
            Match m = Regex.Match(url, "rungameid/(\\d+)");
            if (m.Success)
            {
                var e = GameScanner.FindBySteamAppId(m.Groups[1].Value);
                if (e != null) { e.Source = I18n.L("Steam 链接", "Steam link"); r.Entry = e; return r; }
            }
            m = Regex.Match(url, "steam://launch/(\\d+)");
            if (m.Success)
            {
                var e = GameScanner.FindBySteamAppId(m.Groups[1].Value);
                if (e != null) { e.Source = I18n.L("Steam 链接", "Steam link"); r.Entry = e; return r; }
            }
            r.Error = I18n.L("这个网址不是 Steam 游戏链接：", "This URL is not a Steam game link: ") + url;
            return r;
        }
        catch (Exception ex) { r.Error = ex.Message; return r; }
    }

    private static string ReadUrl(string path)
    {
        try
        {
            foreach (string line in File.ReadAllLines(path))
            {
                string t = line.Trim();
                if (t.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                    return t.Substring(4).Trim();
            }
        }
        catch { }
        return null;
    }

    /// <summary>用 WScript.Shell 读 .lnk 的目标与参数（COM，WinForms 已经是 STA）。</summary>
    private static bool ReadShortcut(string lnkPath, out string target, out string args)
    {
        target = null;
        args = null;
        try
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return false;
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                null, shell, new object[] { lnkPath });
            if (shortcut == null) return false;
            Type st = shortcut.GetType();
            target = st.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
            args = st.InvokeMember("Arguments", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
            return !string.IsNullOrEmpty(target);
        }
        catch { return false; }
    }

    private static string FindExeInDir(string dir)
    {
        try
        {
            string best = null;
            long bestSize = -1;
            foreach (string e in Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly))
            {
                string n = Path.GetFileNameWithoutExtension(e).ToLowerInvariant();
                if (Regex.IsMatch(n, "(unins|setup|installer|crash|report|helper|launcher|updater|vcredist|dxsetup|anticheat|eac|battleye)")) continue;
                long size = 0;
                try { size = new FileInfo(e).Length; } catch { }
                if (size > bestSize) { bestSize = size; best = e; }
            }
            return best;
        }
        catch { return null; }
    }
}
