using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// 游戏画质配置的单独记录表：每个游戏、每次开局/结束各一行，带时间与哈希。
// 写入 data\game-config-log.csv，菜单「游戏配置记录…」按游戏做前后对比。
public static class GameConfigLog
{
    public static string PathOf(string root) { return Path.Combine(root, "data", "game-config-log.csv"); }

    public static void Append(string root, string game, string eventName, Dictionary<string, string> snap, string hash, string note)
    {
        try
        {
            string path = PathOf(root);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            bool fresh = !File.Exists(path);
            string res = "";
            try
            {
                string w, h;
                if (snap != null && snap.TryGetValue("W", out w) && snap.TryGetValue("H", out h))
                    res = w + "x" + h;
            }
            catch { }
            // 画质指纹统一按"字段"计算，不按整个文件；旧记录也会用同一算法迁移
            string canon = GameSettings.CanonicalKey(res, Get(snap, "Q"), Get(snap, "DLSS"),
                Get(snap, "FG"), RtText(snap), Get(snap, "VSync"), Num(Get(snap, "Scale")));
            hash = GameSettings.HashText(canon);
            var sb = new StringBuilder();
            if (fresh) sb.AppendLine("time,game,event,resolution,refresh,quality,upscale,framegen,rt,vsync,scale,hash,note");
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append(',')
              .Append(Q(game)).Append(',')
              .Append(Q(eventName)).Append(',')
              .Append(Q(res)).Append(',')
              .Append(Q(HzText(Get(snap, "Hz")))).Append(',')
              .Append(Q(Get(snap, "Q"))).Append(',')
              .Append(Q(Get(snap, "DLSS"))).Append(',')
              .Append(Q(Get(snap, "FG"))).Append(',')
              .Append(Q(RtText(snap))).Append(',')
              .Append(Q(Get(snap, "VSync"))).Append(',')
              .Append(Q(Num(Get(snap, "Scale")))).Append(',')
              .Append(Q(Short(hash))).Append(',')
              .Append(Q(note));
            File.AppendAllText(path, sb.ToString().TrimEnd() + Environment.NewLine, new UTF8Encoding(false));
            Trim(root, 50);
            MigrateHashes(root);
        }
        catch { }
    }

    /// <summary>旧记录用整文件哈希；统一改为"画质字段指纹"（与 GameSettings.GraphicsHash 相同）。</summary>
    public static void MigrateHashes(string root)
    {
        try
        {
            string path = PathOf(root);
            if (!File.Exists(path)) return;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            bool changed = false;
            for (int i = 1; i < lines.Length; i++)
            {
                string s = lines[i];
                if (string.IsNullOrWhiteSpace(s)) continue;
                string[] p = s.Split(',');
                if (p.Length < 13) continue;
                string res = p[3], q = p[5], up = p[6], fg = p[7], rt = p[8], vs = p[9], sc = p[10];
                string canon = GameSettings.CanonicalKey(res, q, up, fg, rt, vs, sc);
                string h = GameSettings.HashText(canon);
                if (h.Length > 12) h = h.Substring(0, 12);
                if (!string.Equals(p[11], h, StringComparison.Ordinal))
                {
                    p[11] = h;
                    lines[i] = string.Join(",", p);
                    changed = true;
                }
            }
            if (changed) File.WriteAllLines(path, lines, new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>每个游戏只保留最近 perGame 行，避免文件无限增长。</summary>
    public static void Trim(string root, int perGame)
    {
        try
        {
            string path = PathOf(root);
            if (!File.Exists(path)) return;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length <= 1) return;

            var keep = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                string[] p = lines[i].Split(',');
                if (p.Length < 3) continue;
                string game = p[1];
                List<string> list;
                if (!keep.TryGetValue(game, out list)) { list = new List<string>(); keep[game] = list; }
                list.Add(lines[i]);
            }

            var rows = new List<string>();
            foreach (var kv in keep)
            {
                int start = Math.Max(0, kv.Value.Count - perGame);
                for (int i = start; i < kv.Value.Count; i++) rows.Add(kv.Value[i]);
            }
            rows.Sort(StringComparer.Ordinal);   // 时间格式 yyyy-MM-dd HH:mm:ss，可直接排序

            var sb = new StringBuilder();
            sb.AppendLine(lines[0]);
            foreach (string r in rows) sb.AppendLine(r);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    public static string Table(string root, int max)
    {
        try
        {
            string path = PathOf(root);
            if (!File.Exists(path)) return I18n.L("还没有游戏配置记录。", "No game config records yet.");

            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            var perGame = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                string[] p = lines[i].Split(',');
                if (p.Length < 13) continue;
                List<string[]> list;
                if (!perGame.TryGetValue(p[1], out list)) { list = new List<string[]>(); perGame[p[1]] = list; }
                list.Add(p);
            }
            if (perGame.Count == 0) return I18n.L("还没有游戏配置记录。", "No game config records yet.");

            var all = new List<string[]>();
            foreach (var kv in perGame)
            {
                int first = Math.Max(0, kv.Value.Count - max);
                for (int i = first; i < kv.Value.Count; i++) all.Add(kv.Value[i]);
            }
            all.Sort(delegate (string[] a, string[] b) { return string.CompareOrdinal(a[0], b[0]); });
            var rows = all;

            var last = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder();
            sb.AppendLine(I18n.L("时间                 游戏        事件   分辨率        刷新  画质 上采样 帧生成 光追 与上次对比",
                                 "time                 game        event  resolution    Hz    Q    upsc   FG     RT   vs previous"));
            sb.AppendLine(new string('-', 132));
            int start = Math.Max(0, rows.Count - max);
            for (int i = start; i < rows.Count; i++)
            {
                string[] r = rows[i];
                string game = r[1];
                string diff = Diff(last.ContainsKey(game) ? last[game] : null, r);
                sb.AppendLine(string.Format("{0,-19}  {1,-10}  {2,-5}  {3,-12}  {4,-4}  {5,-4} {6,-6} {7,-6} {8,-4} {9}",
                    r[0], Cut(game, 10), Cut(r[2], 5), Cut(r[3], 12), Cut(r[4], 4), Cut(r[5], 4),
                    Cut(r[6], 6), Cut(r[7], 6), Cut(r[8], 4), diff));
                last[game] = r;
            }
            sb.AppendLine();
            sb.AppendLine(I18n.L("说明：每个游戏只保留最近 50 条；目前只有战地 6 有解析器，其它游戏记录名称与时间。",
                                 "Note: the last 50 rows per game are kept; only Battlefield 6 has a parser so far, others record name and time."));
            return sb.ToString();
        }
        catch (Exception ex) { return "read failed: " + ex.Message; }
    }

    private static string Diff(string[] prev, string[] cur)
    {
        if (prev == null) return I18n.L("首次记录", "first record");
        var parts = new List<string>();
        string[] names = { "", "", "", I18n.L("分辨率", "res"), I18n.L("刷新", "Hz"), I18n.L("画质", "Q"),
                           I18n.L("上采样", "upsc"), I18n.L("帧生成", "FG"), I18n.L("光追", "RT") };
        for (int i = 3; i <= 8; i++)
        {
            if (i == 10) break;
            if (!string.Equals(prev[i], cur[i], StringComparison.Ordinal))
                parts.Add(names[i] + " " + prev[i] + "→" + cur[i]);
        }
        return parts.Count == 0 ? I18n.L("无变化", "unchanged") : string.Join("; ", parts.ToArray());
    }

    private static string HzText(string s)
    {
        double d;
        if (double.TryParse(s, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out d) && d > 0)
            return Math.Round(d).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        return s ?? "";
    }

    private static string Num(string s)
    {
        double d;
        if (double.TryParse(s, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out d))
            return d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        return s ?? "";
    }

    private static string RtText(Dictionary<string, string> snap)
    {
        string rt = Get(snap, "RT"), rtq = Get(snap, "RTQ"), on = Get(snap, "RTOn");
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(on)) parts.Add("on=" + on);
        if (!string.IsNullOrEmpty(rt)) parts.Add("AO=" + rt);
        if (!string.IsNullOrEmpty(rtq)) parts.Add("Q=" + rtq);
        return string.Join("/", parts.ToArray());
    }

    private static string Get(Dictionary<string, string> d, string k)
    {
        if (d == null) return "";
        string v;
        return d.TryGetValue(k, out v) ? v : "";
    }

    private static string Short(string hash)
    {
        if (string.IsNullOrEmpty(hash)) return "";
        return hash.Length <= 12 ? hash : hash.Substring(0, 12);
    }

    private static string Cut(string s, int n)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Length <= n ? s : s.Substring(0, Math.Max(0, n - 1)) + "…";
    }

    private static string Q(string s)
    {
        return (s ?? "").Replace("\r", " ").Replace("\n", " ").Replace(",", ";").Trim();
    }
}
