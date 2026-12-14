using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// 统一的"设置变更记录"：谁在什么时候把哪个设置从什么改成了什么、为什么。
// 写入 data\changes.csv，菜单「设置变更记录…」可以查看最近 200 条。
public static class ChangeLog
{
    public static string PathOf(string root) { return Path.Combine(root, "data", "changes.csv"); }

    public static void Append(string root, string kind, string action, string before, string after, string reason)
    {
        try
        {
            string path = PathOf(root);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            bool fresh = !File.Exists(path);
            var sb = new StringBuilder();
            if (fresh) sb.AppendLine("time,kind,action,before,after,reason");
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append(',')
              .Append(Quote(kind)).Append(',')
              .Append(Quote(action)).Append(',')
              .Append(Quote(before)).Append(',')
              .Append(Quote(after)).Append(',')
              .Append(Quote(reason));
            File.AppendAllText(path, sb.ToString().TrimEnd() + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>最近 max 条，按时间正序，返回给 TextDialog 看的表格文本。</summary>
    public static string Table(string root, int max)
    {
        try
        {
            string path = PathOf(root);
            if (!File.Exists(path)) return I18n.L("还没有设置变更记录。", "No setting changes recorded yet.");

            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            var rows = new List<string>();
            for (int i = lines.Length - 1; i >= 1 && rows.Count < max; i--)
                if (!string.IsNullOrWhiteSpace(lines[i])) rows.Add(lines[i]);
            rows.Reverse();
            if (rows.Count == 0) return I18n.L("还没有设置变更记录。", "No setting changes recorded yet.");

            var sb = new StringBuilder();
            sb.AppendLine(I18n.L("时间                 类型          动作                 之前 → 之后                        原因",
                                 "time                 kind          action               before -> after                    reason"));
            sb.AppendLine(new string('-', 118));
            foreach (string raw in rows)
            {
                string[] p = SplitCsv(raw);
                if (p.Length < 6) continue;
                sb.AppendLine(string.Format("{0,-19}  {1,-12}  {2,-18}  {3,-32}  {4}",
                    p[0], Cut(p[1], 12), Cut(p[2], 18),
                    Cut(p[3] + " -> " + p[4], 32), p[5]));
            }
            return sb.ToString();
        }
        catch (Exception ex) { return "read failed: " + ex.Message; }
    }

    private static string Cut(string s, int n)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Length <= n ? s : s.Substring(0, Math.Max(0, n - 1)) + "…";
    }

    private static string Quote(string s)
    {
        s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace(",", ";");
        return s.Trim();
    }

    private static string[] SplitCsv(string line)
    {
        // 写入时把逗号替换成 ;，所以这里直接按逗号切即可
        return line.Split(',');
    }
}
