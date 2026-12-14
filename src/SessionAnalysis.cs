using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 全部对局统计 + 建议：把 profile.csv 里的每一局按
// 游戏 / 驱动 / 档位 / 游戏画质配置 聚合，判断哪种组合没有崩溃，并给出建议。
public static class SessionAnalysis
{
    private sealed class Cfg
    {
        public DateTime Time;
        public string Game = "";
        public string Hash = "";
    }

    private sealed class Row
    {
        public DateTime When;
        public string Game = "";
        public string Driver = "";
        public string Profile = "";
        public string Hash = "";
        public double Minutes;
        public bool Crash;
        public int Faults;
        public int Cap;
        public int Pl1, Pl2;
        public double GpuMax, CpuMax;
    }

    private sealed class Group
    {
        public string Key = "";
        public string Game = "", Driver = "", Profile = "", Hash = "";
        public int Sessions;
        public double Minutes;
        public int Crashes, Faults;
        public double GpuMaxAvg, CpuMaxAvg;
    }

    public static string Report(string root)
    {
        var sb = new StringBuilder();
        try
        {
            var rows = LoadRows(root);
            if (rows.Count == 0) return I18n.L("还没有对局记录。", "No sessions recorded yet.");

            var cfgs = LoadConfigs(root);

            sb.AppendLine(I18n.L("=== 全部对局统计（共 " + rows.Count + " 局）===", "=== All sessions (" + rows.Count + " total) ==="));
            sb.AppendLine();
            sb.AppendLine(I18n.L("时间              游戏  驱动      档位                          画质配置       分钟  结果  报错",
                                 "time              game  driver    profile                       graphics cfg   min   result faults"));
            sb.AppendLine(new string('-', 112));
            foreach (Row r in rows)
            {
                r.Hash = FindHash(r, cfgs);
                string line = string.Format("{0:MM-dd HH:mm}  {1,-5} {2,-9} {3,-29} {4,-12} {5,5:0.0}  {6}  {7}",
                    r.When, Cut(r.Game, 5), Cut(r.Driver, 9), Cut(r.Profile, 29),
                    string.IsNullOrEmpty(r.Hash) ? "-" : r.Hash, r.Minutes,
                    r.Crash ? I18n.L("崩溃", "crash") : I18n.L("正常", "clean"), r.Faults);
                sb.AppendLine(line);
            }
            sb.AppendLine();

            var groups = new List<Group>();
            var map = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
            foreach (Row r in rows)
            {
                string key = r.Game + "|" + r.Driver + "|" + r.Profile + "|" + r.Hash;
                Group g;
                if (!map.TryGetValue(key, out g))
                {
                    g = new Group { Key = key, Game = r.Game, Driver = r.Driver, Profile = r.Profile, Hash = r.Hash };
                    map[key] = g; groups.Add(g);
                }
                g.Sessions++;
                g.Minutes += r.Minutes;
                if (r.Crash) g.Crashes++;
                g.Faults += r.Faults;
                g.GpuMaxAvg += r.GpuMax;
                g.CpuMaxAvg += r.CpuMax;
            }
            foreach (Group g in groups)
            {
                if (g.Sessions > 0) { g.GpuMaxAvg /= g.Sessions; g.CpuMaxAvg /= g.Sessions; }
            }
            groups.Sort(delegate (Group a, Group b)
            {
                int c = string.CompareOrdinal(a.Game, b.Game);
                if (c != 0) return c;
                c = string.CompareOrdinal(a.Driver, b.Driver);
                if (c != 0) return c;
                return b.Minutes.CompareTo(a.Minutes);
            });

            sb.AppendLine(I18n.L("=== 按组合聚合（时长 ≥ 30 分钟才参与建议）===", "=== Grouped (only groups >= 30 min are used for advice) ==="));
            sb.AppendLine();
            sb.AppendLine(I18n.L("游戏  驱动      档位                          画质配置       局数  分钟   崩溃  报错  平均GPU/CPU峰值",
                                 "game  driver    profile                       graphics cfg   n     min    crash faults avg GPU/CPU max"));
            sb.AppendLine(new string('-', 112));
            foreach (Group g in groups)
            {
                sb.AppendLine(string.Format("{0,-5} {1,-9} {2,-29} {3,-12} {4,3}  {5,6:0}  {6,4}  {7,4}  {8:0}/{9:0}°C",
                    Cut(g.Game, 5), Cut(g.Driver, 9), Cut(g.Profile, 29),
                    string.IsNullOrEmpty(g.Hash) ? "-" : g.Hash, g.Sessions, g.Minutes, g.Crashes, g.Faults,
                    g.GpuMaxAvg, g.CpuMaxAvg));
            }
            sb.AppendLine();

            sb.AppendLine(Advice(rows, groups));
            sb.AppendLine();
            sb.AppendLine(I18n.L("说明：画质配置来自 game-config-log.csv（旧局没有记录时显示 -）；30 分钟以下的短局不计入建议。",
                                 "Note: the graphics config comes from game-config-log.csv (older sessions show -); sessions shorter than 30 min are ignored for advice."));
        }
        catch (Exception ex) { sb.AppendLine("failed: " + ex.Message); }
        return sb.ToString();
    }

    private static string Advice(List<Row> rows, List<Group> groups)
    {
        var sb = new StringBuilder();
        Row latest = rows[rows.Count - 1];
        var sameGame = new List<Group>();
        foreach (Group g in groups)
        {
            if (!string.Equals(g.Game, latest.Game, StringComparison.OrdinalIgnoreCase)) continue;
            if (g.Minutes < 30) continue;
            if (string.IsNullOrEmpty(g.Profile)) continue;   // 旧记录没有档位信息，不参与建议
            sameGame.Add(g);
        }
        sb.AppendLine(I18n.L("=== 建议 ===", "=== Advice ==="));
        if (sameGame.Count == 0)
        {
            sb.AppendLine(I18n.L("  还没有单局 30 分钟以上的记录，先跑一局再统计。", "No session over 30 min yet - play one and come back."));
            return sb.ToString();
        }

        Group cleanSameDriver = null, cleanOtherDriver = null;
        foreach (Group g in sameGame)
        {
            if (g.Crashes != 0) continue;
            bool sameDriver = string.Equals(g.Driver, latest.Driver, StringComparison.OrdinalIgnoreCase);
            if (sameDriver)
            {
                if (cleanSameDriver == null || g.Minutes > cleanSameDriver.Minutes) cleanSameDriver = g;
            }
            else
            {
                if (cleanOtherDriver == null || g.Minutes > cleanOtherDriver.Minutes) cleanOtherDriver = g;
            }
        }

        Group best = cleanSameDriver ?? cleanOtherDriver;
        if (best != null)
        {
            bool sameDriver = string.Equals(best.Driver, latest.Driver, StringComparison.OrdinalIgnoreCase);
            bool currentClean = string.Equals(best.Driver, latest.Driver, StringComparison.OrdinalIgnoreCase) &&
                               string.Equals(best.Profile, latest.Profile, StringComparison.OrdinalIgnoreCase) &&
                               string.Equals(best.Hash, latest.Hash, StringComparison.OrdinalIgnoreCase);
            if (currentClean)
                sb.AppendLine(I18n.L("  保持当前设置：", "  Keep the current settings: ") + Describe(best));
            else
                sb.AppendLine(I18n.L("  建议改用：", "  Suggested settings: ") + Describe(best));
            if (!sameDriver)
                sb.AppendLine(I18n.L("    · 这个组合用的是另一个驱动（" + best.Driver + "），不是当前的 " + latest.Driver + "；要切回去再用",
                                     "    · this combination used another driver (" + best.Driver + "), not the current " + latest.Driver + "; switch back to use it"));
            if (!string.Equals(best.Profile, latest.Profile, StringComparison.OrdinalIgnoreCase))
                sb.AppendLine(I18n.L("    · 档位和当前不同：当前是 " + latest.Profile, "    · profile differs from current: " + latest.Profile));
            sb.AppendLine("    · " + Confidence(best));
            return sb.ToString();
        }

        // 没有 0 崩溃的组合：选崩溃率最低的
        Group least = null;
        foreach (Group g in sameGame)
        {
            if (least == null) { least = g; continue; }
            double ra = g.Crashes / Math.Max(1.0, g.Minutes);
            double rb = least.Crashes / Math.Max(1.0, least.Minutes);
            if (ra < rb || (Math.Abs(ra - rb) < 0.0001 && g.Minutes > least.Minutes)) least = g;
        }
        sb.AppendLine(I18n.L("  目前没有 0 崩溃的 30 分钟以上组合；统计上相对最好的是：", "No 0-crash combination over 30 min yet; statistically the least bad is: "));
        sb.AppendLine("    " + Describe(least) + I18n.L("，崩溃率约 ", ", crash rate ") +
                      (least.Crashes * 60.0 / Math.Max(1.0, least.Minutes)).ToString("0.00", CultureInfo.InvariantCulture) +
                      I18n.L(" 次/小时", " per hour"));
        sb.AppendLine(I18n.L("    · 先换驱动或再降一档，跑够 2 局再回来看；单次结果不算数。", "    · change the driver or step down one level and play 2 sessions, then look again; one session proves nothing."));
        return sb.ToString();
    }

    private static string Describe(Group g)
    {
        return g.Driver + " / " + g.Profile + (string.IsNullOrEmpty(g.Hash) ? "" : " / cfg " + g.Hash) +
               "（" + g.Sessions + I18n.L(" 局 / ", " sessions / ") + g.Minutes.ToString("0", CultureInfo.InvariantCulture) +
               I18n.L(" 分钟 / ", " min / ") + g.Crashes + I18n.L(" 崩溃）", " crashes)");
    }

    private static string Confidence(Group g)
    {
        if (g.Minutes >= 120 && g.Sessions >= 3) return I18n.L("证据：高（时长和局数都够）", "Evidence: high (enough time and sessions)");
        if (g.Minutes >= 60 && g.Sessions >= 2) return I18n.L("证据：中（建议再跑一局确认）", "Evidence: medium (confirm with one more session)");
        return I18n.L("证据：低（时长/局数还不够）", "Evidence: low (not enough time/sessions)");
    }

    private static string FindHash(Row r, List<Cfg> cfgs)
    {
        string best = "";
        double bestDelta = 999;
        foreach (Cfg c in cfgs)
        {
            if (string.IsNullOrEmpty(c.Hash)) continue;
            if (!string.Equals(c.Game, r.Game, StringComparison.OrdinalIgnoreCase)) continue;
            double d = Math.Abs((c.Time - r.When).TotalMinutes);
            if (r.When > c.Time) d = Math.Abs((c.Time - (r.When.AddMinutes(r.Minutes))).TotalMinutes);
            if (r.When <= c.Time && c.Time <= r.When.AddMinutes(r.Minutes)) d = 0;
            if (d < bestDelta) { bestDelta = d; best = c.Hash; }
        }
        return bestDelta <= 2 || bestDelta == 0 ? best : "";
    }

    private static List<Row> LoadRows(string root)
    {
        var list = new List<Row>();
        foreach (SessionBook.Row r in SessionBook.Read(root))
        {
            list.Add(new Row
            {
                When = r.When, Game = r.Game, Driver = r.Driver, Profile = r.Profile,
                Minutes = r.Minutes, Crash = r.Crash, Faults = r.Faults,
                Cap = r.GpuCap, Pl1 = r.Pl1, Pl2 = r.Pl2, GpuMax = r.GpuMax, CpuMax = r.CpuMax
            });
        }
        return list;
    }

    private static List<Cfg> LoadConfigs(string root)
    {
        var list = new List<Cfg>();
        try
        {
            string path = Path.Combine(root, "data", "game-config-log.csv");
            if (!File.Exists(path)) return list;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] p = lines[i].Split(',');
                if (p.Length < 12) continue;
                DateTime t;
                if (!DateTime.TryParse(p[0], out t)) continue;
                string hash = p[11].Trim();
                if (string.IsNullOrEmpty(hash)) continue;
                list.Add(new Cfg { Time = t, Game = p[1], Hash = hash });
            }
        }
        catch { }
        return list;
    }

    private static string Cut(string s, int n)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Length <= n ? s : s.Substring(0, Math.Max(0, n - 1)) + "…";
    }
}
