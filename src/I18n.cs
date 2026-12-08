using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// Tiny key=value language loader (the PowerShell build used .psd1 files, which C# cannot read).
//
// 三种语言形态：
//   zh-CN  → lang\zh-CN.ini
//   en-US  → lang\en-US.ini
//   ru-RU / es-ES → 以英文为基线（en-US.ini），再用 lang\<code>.txt 按"英文原文"翻译
// 未收录的条目自动回退英文，不会显示中文。
public static class I18n
{
    private static readonly Dictionary<string, string> _map = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> _enMap = new Dictionary<string, string>(StringComparer.Ordinal);
    // 第三语言：以"英文原文"为键的翻译表（lang\ru-RU.txt 等）
    private static readonly Dictionary<string, string> _tr = new Dictionary<string, string>(StringComparer.Ordinal);
    public static string Code = "zh-CN";

    private static bool IsZh { get { return Code == null || Code.Equals("zh-CN", StringComparison.OrdinalIgnoreCase); } }
    private static bool IsTw { get { return Code != null && Code.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase); } }
    private static bool IsEn { get { return Code != null && Code.StartsWith("en", StringComparison.OrdinalIgnoreCase); } }
    private static bool IsThird { get { return !IsZh && !IsEn; } }

    public static void Load(string langDir, string code)
    {
        Code = code;
        _map.Clear();
        _enMap.Clear();
        _tr.Clear();

        LoadIni(Path.Combine(langDir, "en-US.ini"), _enMap);
        if (IsZh || IsTw) LoadIni(Path.Combine(langDir, "zh-CN.ini"), _map);
        else if (!IsEn) LoadIni(Path.Combine(langDir, code + ".ini"), _map);

        if (!IsThird && !IsTw) return;
        try
        {
            string trPath = Path.Combine(langDir, code + ".txt");
            if (!File.Exists(trPath)) return;
            foreach (string raw in File.ReadAllLines(trPath, Encoding.UTF8))
            {
                string line = raw;
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int tab = line.IndexOf('\t');
                int eq2 = tab > 0 ? tab : line.IndexOf('=');
                if (eq2 <= 0) continue;
                string k2 = line.Substring(0, eq2);
                string v2 = line.Substring(eq2 + 1).Replace("\\n", "\n");
                if (k2.Length > 0) _tr[k2] = v2;
            }
        }
        catch { }
    }

    private static void LoadIni(string path, Dictionary<string, string> target)
    {
        try
        {
            if (!File.Exists(path)) return;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                if (val.Length >= 2 && val[0] == '\'' && val[val.Length - 1] == '\'')
                    val = val.Substring(1, val.Length - 2);
                val = val.Replace("\\n", "\n");
                target[key] = val;
            }
        }
        catch { }
    }

    /// <summary>内联双语：中文环境返回 zh；英文返回 en；其它语言按英文原文查翻译表。</summary>
    public static string L(string zh, string en)
    {
        if (IsZh) return zh;
        if (IsEn) return en;
        string v;
        if (en != null && _tr.TryGetValue(en, out v) && v.Length > 0) return v;
        return IsTw ? zh : en;   // 繁体缺条目回退简体，其它语言回退英文
    }

    /// <summary>键值查表：中文用 zh-CN.ini；英文用 en-US.ini；其它语言先取英文再查翻译表。</summary>
    public static string T(string key, string fallback)
    {
        string v;
        if (IsZh || IsTw)
        {
            string enKey;
            if (IsTw && _enMap.TryGetValue(key, out enKey))
            {
                string tv;
                if (_tr.TryGetValue(enKey, out tv) && tv.Length > 0) return tv;
            }
            return _map.TryGetValue(key, out v) ? v : fallback;
        }
        if (!_enMap.TryGetValue(key, out v)) return fallback;
        if (IsThird)
        {
            string t;
            if (_tr.TryGetValue(v, out t) && t.Length > 0) return t;
        }
        return v;
    }

    public static string F(string key, string fallback, params object[] args)
    {
        string v = T(key, fallback);
        try { return string.Format(CultureInfo.CurrentCulture, v, args); }
        catch { return v; }
    }
}
