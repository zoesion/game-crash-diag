using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

// 游戏目录：把检测到的进程名映射成中英文显示名，供设置界面下拉选择。
public static class GameCatalog
{
    private static string _root;

    // 常见游戏的中英文名（key 用小写进程名，不带 .exe）
    private static readonly string[,] Known =
    {
        { "bf6",        "战地6",        "Battlefield 6" },
        { "bf2042",     "战地2042",     "Battlefield 2042" },
        { "bf1",        "战地1",        "Battlefield 1" },
        { "bfv",        "战地5",        "Battlefield V" },
        { "cs2",        "反恐精英2",    "Counter-Strike 2" },
        { "csgo",       "反恐精英",     "Counter-Strike" },
        { "lol",        "英雄联盟",     "League of Legends" },
        { "valorant",   "无畏契约",     "VALORANT" },
        { "deltaforce", "三角洲行动",   "Delta Force" },
        { "apex",       "Apex 英雄",    "Apex Legends" },
        { "pubg",       "绝地求生",     "PUBG" },
        { "genshin",    "原神",         "Genshin Impact" },
        { "starrail",   "崩坏：星穹铁道", "Honkai: Star Rail" },
        { "zzz",        "绝区零",       "Zenless Zone Zero" },
        { "wuthering",  "鸣潮",         "Wuthering Waves" },
        { "dota2",      "Dota 2",       "Dota 2" },
        { "r5apex",     "Apex 英雄",    "Apex Legends" },
        { "cod",        "使命召唤",     "Call of Duty" },
        { "cyberpunk2077", "赛博朋克2077", "Cyberpunk 2077" },
        { "eldenring",  "艾尔登法环",   "Elden Ring" },
        { "blackmyth",  "黑神话：悟空", "Black Myth: Wukong" },
        { "forza",      "极限竞速",     "Forza" },
        { "gta5",       "侠盗猎车手5",  "GTA V" },
        { "rdr2",       "荒野大镖客2",  "Red Dead Redemption 2" },
        { "minecraft",  "我的世界",     "Minecraft" },
    };

    public static void Init(string root) { _root = root; }

    private static string Root()
    {
        if (!string.IsNullOrEmpty(_root)) return _root;
        try { return Path.GetDirectoryName(Application.ExecutablePath); }
        catch { return ""; }
    }

    /// <summary>内置名单里的所有进程名（小写）。</summary>
    public static string[] KnownKeys()
    {
        var list = new List<string>(Known.GetLength(0));
        for (int i = 0; i < Known.GetLength(0); i++) list.Add(Known[i, 0]);
        return list.ToArray();
    }

    /// <summary>进程名 → 显示名（中文优先）。</summary>
    public static string Display(string key, bool chinese)
    {
        if (string.IsNullOrEmpty(key)) return "";
        string k = key.ToLowerInvariant();
        if (k.EndsWith(".exe")) k = k.Substring(0, k.Length - 4);
        for (int i = 0; i < Known.GetLength(0); i++)
        {
            if (Known[i, 0] == k) return Known[i, chinese ? 1 : 2];
        }
        return key;
    }

    /// <summary>记下检测到的游戏，供下拉框使用。</summary>
    public static void Remember(string key)
    {
        try
        {
            string root = Root();
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(key)) return;
            string k = key.ToLowerInvariant();
            if (k.EndsWith(".exe")) k = k.Substring(0, k.Length - 4);
            if (k.Length == 0) return;
            string path = Path.Combine(root, "data", "games-seen.txt");
            var seen = new List<string>();
            if (File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (t.Length > 0 && !seen.Contains(t)) seen.Add(t);
                }
            }
            if (seen.Contains(k)) return;
            seen.Add(k);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var sb = new StringBuilder();
            foreach (string s in seen) sb.AppendLine(s);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>所有见过的游戏：检测记录 + 日志目录 + 内置常见名单里已经出现过的。</summary>
    public static List<string> Seen()
    {
        var list = new List<string>();
        try
        {
            string root = Root();
            if (string.IsNullOrEmpty(root)) return list;
            string path = Path.Combine(root, "data", "games-seen.txt");
            if (File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string t = line.Trim().ToLowerInvariant();
                    if (t.Length > 0 && !list.Contains(t)) list.Add(t);
                }
            }
            string logs = Path.Combine(root, "logs");
            if (Directory.Exists(logs))
            {
                foreach (string dir in Directory.GetDirectories(logs))
                {
                    string name = Path.GetFileName(dir).ToLowerInvariant();
                    if (name == "system" || name.Length == 0) continue;
                    if (!list.Contains(name)) list.Add(name);
                }
            }
        }
        catch { }
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    /// <summary>下拉框用："战地6（bf6）" 这种，返回 key 放在 Tag 里更稳，这里直接给显示串。</summary>
    public static string Label(string key, bool chinese)
    {
        string d = Display(key, chinese);
        if (string.Equals(d, key, StringComparison.OrdinalIgnoreCase)) return key;
        return d + I18n.L("（", " (") + key + I18n.L("）", ")");
    }
}
