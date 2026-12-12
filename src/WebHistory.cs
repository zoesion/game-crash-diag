using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 给网页用的历史曲线与崩溃列表：从当前 CSV 尾部取最近 120 个点，从 reports 取最近 5 次崩溃。
// 只读、不缓存大文件，每次请求最多读几百 KB。
public static class WebHistory
{
    public static string HistoryJson(string root, int points)
    {
        try
        {
            string csv = NewestCsv(root);
            if (csv.Length == 0) return "[]";
            var lines = new List<string>();
            var all = File.ReadAllLines(csv, Encoding.UTF8);
            int from = Math.Max(1, all.Length - Math.Max(4, points));      // 跳过表头
            for (int i = from; i < all.Length; i++) lines.Add(all[i]);

            var sb = new StringBuilder();
            sb.Append("[");
            bool first = true;
            foreach (string raw in lines)
            {
                string[] p = raw.Split(',');
                if (p.Length < 15) continue;
                double g, c, pw;
                if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out g)) continue;
                if (!double.TryParse(p[14], NumberStyles.Float, CultureInfo.InvariantCulture, out c)) continue;
                double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out pw);
                if (!first) sb.Append(",");
                first = false;
                sb.Append("[\"").Append(Esc(p[0])).Append("\",")
                  .Append(g.ToString("0.0", CultureInfo.InvariantCulture)).Append(",")
                  .Append(c.ToString("0.0", CultureInfo.InvariantCulture)).Append(",")
                  .Append(pw.ToString("0", CultureInfo.InvariantCulture)).Append("]");
            }
            sb.Append("]");
            return sb.ToString();
        }
        catch { return "[]"; }
    }

    public static string CrashesJson(string root)
    {
        try
        {
            string dir = Path.Combine(root, "reports");
            if (!Directory.Exists(dir)) return "[]";
            var files = new DirectoryInfo(dir).GetFiles("crash-*.txt");
            Array.Sort(files, delegate (FileInfo a, FileInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
            var sb = new StringBuilder();
            sb.Append("[");
            int n = 0;
            foreach (FileInfo f in files)
            {
                if (n++ >= 5) break;
                if (n > 1) sb.Append(",");
                string game = "", code = "", module = "";
                try
                {
                    string[] head = File.ReadAllLines(f.FullName, Encoding.UTF8);
                    for (int i = 0; i < head.Length && i < 120; i++)
                    {
                        string line = head[i];
                        if (game.Length == 0 && line.Contains("崩溃报告"))
                            game = line.Split(' ')[0].Trim();
                        if (code.Length == 0 && line.Contains("异常代码") && line.Contains(":"))
                        {
                            string v = line.Substring(line.IndexOf(':') + 1).Trim();
                            code = v.Split(' ')[0];
                        }
                        if (module.Length == 0 && line.Contains("出错模块") && line.Contains(":"))
                            module = line.Substring(line.IndexOf(':') + 1).Trim();
                    }
                }
                catch { }
                sb.Append("{\"t\":\"").Append(f.LastWriteTime.ToString("MM-dd HH:mm")).Append("\",")
                  .Append("\"f\":\"").Append(Esc(f.Name)).Append("\",")
                  .Append("\"g\":\"").Append(Esc(game)).Append("\",")
                  .Append("\"c\":\"").Append(Esc(code)).Append("\",")
                  .Append("\"m\":\"").Append(Esc(module)).Append("\"}");
            }
            sb.Append("]");
            return sb.ToString();
        }
        catch { return "[]"; }
    }

    private static string NewestCsv(string root)
    {
        try
        {
            string logs = Path.Combine(root, "logs");
            if (!Directory.Exists(logs)) return "";
            FileInfo best = null;
            foreach (FileInfo f in new DirectoryInfo(logs).GetFiles("*.csv", SearchOption.AllDirectories))
            {
                if (best == null || f.LastWriteTime > best.LastWriteTime) best = f;
            }
            return best != null ? best.FullName : "";
        }
        catch { return ""; }
    }

    private static string Esc(string s)
    {
        return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
