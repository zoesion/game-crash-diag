using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 给网页 /api 追加的"洞察"字段：热阻、推荐值、最近崩溃。
// 60 秒缓存，避免手机每 2 秒刷新都去读一遍 CSV。
public static class WebInsights
{
    private static DateTime _at = DateTime.MinValue;
    private static string _json = "";

    public static string Json(string root)
    {
        try
        {
            if ((DateTime.Now - _at).TotalSeconds < 60 && _json.Length > 0) return _json;
            _at = DateTime.Now;

            double thermal = ThermalFromLatestCsv(root);
            int crashes = 0;
            string lastCrash = "";
            try
            {
                string rep = Path.Combine(root, "reports");
                if (Directory.Exists(rep))
                {
                    DateTime newest = DateTime.MinValue;
                    foreach (string f in Directory.GetFiles(rep, "crash-*.txt"))
                    {
                        DateTime t = File.GetLastWriteTime(f);
                        if ((DateTime.Now - t).TotalDays <= 7) crashes++;
                        if (t > newest) newest = t;
                    }
                    if (newest != DateTime.MinValue) lastCrash = newest.ToString("yyyy-MM-dd HH:mm");
                }
            }
            catch { }

            int pl1 = 0, pl2 = 0, cap = 0;
            string game = "", conf = "";
            try
            {
                List<Recommender.GameRec> recs = Recommender.PerGameResults(root, Recommender.TargetCpuTemp, Recommender.AmbientC);
                foreach (Recommender.GameRec r in recs)
                {
                    if (!r.Ok) continue;
                    game = r.Game; pl1 = r.Pl1; pl2 = r.Pl2; conf = r.Confidence;
                    break;
                }
                Recommender.GpuResult g = Recommender.GpuClockCap(root);
                if (g != null && g.Ok) cap = g.CapMhz;
            }
            catch { }

            var sb = new StringBuilder();
            sb.Append("\"thermal_r_c_per_w\":").Append(thermal > 0 ? thermal.ToString("0.00", CultureInfo.InvariantCulture) : "null");
            sb.Append(",\"reco_game\":\"").Append(Esc(game)).Append("\"");
            sb.Append(",\"reco_pl1\":").Append(pl1);
            sb.Append(",\"reco_pl2\":").Append(pl2);
            sb.Append(",\"reco_confidence\":\"").Append(Esc(conf)).Append("\"");
            sb.Append(",\"gpu_cap_reco\":").Append(cap);
            sb.Append(",\"crashes_7d\":").Append(crashes);
            sb.Append(",\"last_crash\":\"").Append(Esc(lastCrash)).Append("\"");
            _json = sb.ToString();
            return _json;
        }
        catch { return ""; }
    }

    private static string Esc(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "/").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
    }

    /// <summary>最近一局 CSV 的热阻：(平均 CPU 温度 − 26) / 平均 CPU 功耗。</summary>
    private static double ThermalFromLatestCsv(string root)
    {
        try
        {
            string logs = Path.Combine(root, "logs");
            if (!Directory.Exists(logs)) return 0;
            string best = null;
            DateTime newest = DateTime.MinValue;
            foreach (string d in Directory.GetDirectories(logs))
            {
                if (string.Equals(Path.GetFileName(d), "system", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (string f in Directory.GetFiles(d, "*.csv"))
                {
                    DateTime t = File.GetLastWriteTime(f);
                    if (t > newest) { newest = t; best = f; }
                }
            }
            if (best == null) return 0;
            string[] lines = File.ReadAllLines(best);
            if (lines.Length < 3) return 0;
            string[] head = lines[0].Split(',');
            int iT = -1, iP = -1;
            for (int i = 0; i < head.Length; i++)
            {
                string h = head[i].Trim();
                if (h == "CPU温度(°C)") iT = i;
                else if (h == "CPU功耗(W)") iP = i;
            }
            if (iT < 0 || iP < 0) return 0;

            double sumT = 0, sumP = 0; int n = 0;
            int start = Math.Max(1, lines.Length - 2400);
            for (int i = start; i < lines.Length; i++)
            {
                string[] p = lines[i].Split(',');
                if (p.Length <= Math.Max(iT, iP)) continue;
                double tv, pv;
                if (!double.TryParse(p[iT], NumberStyles.Float, CultureInfo.InvariantCulture, out tv)) continue;
                if (!double.TryParse(p[iP], NumberStyles.Float, CultureInfo.InvariantCulture, out pv)) continue;
                if (tv <= 30 || pv <= 20) continue;
                sumT += tv; sumP += pv; n++;
            }
            if (n < 50) return 0;
            return (sumT / n - 26.0) / (sumP / n);
        }
        catch { return 0; }
    }
}
