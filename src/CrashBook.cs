using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 崩溃签名聚类：同一游戏 + 同一异常代码 + 同一模块 + 同一 4KB 偏移，视为"同一类崩溃"。
// 用来回答"这是第几次同样的崩溃"，而不是每次孤零零看一份报告。
public static class CrashBook
{
    private sealed class Entry
    {
        public string Key = "";
        public int Count;
        public DateTime First;
        public DateTime Last;
    }

    public static string Record(string root, string game, DumpParser.Result r)
    {
        try
        {
            if (r == null || !r.Ok) return "";
            long bucket = ((long)r.ModuleOffset / 4096) * 4096;
            string key = (game ?? "").ToLowerInvariant() + "|0x" + r.ExceptionCode.ToString("X8") + "|" +
                         (r.Module ?? "").ToLowerInvariant() + "|0x" + bucket.ToString("X");

            string path = Path.Combine(root, "data", "crash-signatures.txt");
            var list = Load(path);
            Entry hit = null;
            foreach (Entry e in list) if (e.Key == key) { hit = e; break; }
            if (hit == null)
            {
                hit = new Entry { Key = key, Count = 0, First = DateTime.Now };
                list.Add(hit);
            }
            hit.Count++;
            hit.Last = DateTime.Now;
            Save(path, list);

            if (hit.Count <= 1) return "";
            return string.Format(I18n.L("同类崩溃第 {0} 次（首次 {1}）",
                                        "Same crash seen {0} times (first {1})"),
                                 hit.Count, hit.First.ToString("yyyy-MM-dd HH:mm"));
        }
        catch { return ""; }
    }

    private static List<Entry> Load(string path)
    {
        var list = new List<Entry>();
        try
        {
            if (!File.Exists(path)) return list;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] p = line.Split('|');
                if (p.Length < 5) continue;
                var e = new Entry { Key = p[0] + "|" + p[1] + "|" + p[2] + "|" + p[3] };
                int.TryParse(p[4], out e.Count);
                DateTime t;
                if (DateTime.TryParse(p.Length > 5 ? p[5] : "", out t)) e.First = t;
                if (DateTime.TryParse(p.Length > 6 ? p[6] : "", out t)) e.Last = t;
                list.Add(e);
            }
        }
        catch { }
        return list;
    }

    private static void Save(string path, List<Entry> list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var sb = new StringBuilder();
            sb.AppendLine("# 崩溃签名统计（程序自动维护）");
            foreach (Entry e in list)
            {
                sb.Append(e.Key).Append('|').Append(e.Count).Append('|')
                  .Append(e.First.ToString("yyyy-MM-dd HH:mm")).Append('|')
                  .Append(e.Last.ToString("yyyy-MM-dd HH:mm")).AppendLine();
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }
}
