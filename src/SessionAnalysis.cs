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
        public double GpuMax, CpuMax, GpuP95, GpuP99, CpuP95, CpuP99, CpuSec90, CpuSec95, GpuSec85;
    }

    private sealed class Group
    {
        public string Key = "";
        public string Game = "", Driver = "", Profile = "", Hash = "";
        public int Sessions;
        public double Minutes;
        public int Crashes, Faults;
        public double GpuMaxAvg, CpuMaxAvg, GpuP95Avg, GpuP99Avg, CpuP95Avg, CpuP99Avg, CpuSec90, CpuSec95, GpuSec85;
    }

    public static string Report(string root)
    {
        var sb = new StringBuilder();
        try
        {
            var allRows = LoadRows(root);
            if (allRows.Count == 0) return I18n.L("还没有对局记录。", "No sessions recorded yet.");

            var cfgs = LoadConfigs(root);
            foreach (Row r in allRows) r.Hash = FindHash(r, cfgs);

            // 只有"驱动 + 档位 + 画质配置哈希"齐全的记录才算可信数据
            var rows = new List<Row>();
            foreach (Row r in allRows)
            {
                if (string.IsNullOrEmpty(r.Driver)) continue;
                if (string.IsNullOrEmpty(r.Profile)) continue;
                if (string.IsNullOrEmpty(r.Hash)) continue;
                if (r.Minutes <= 0) continue;
                rows.Add(r);
            }
            int excluded = allRows.Count - rows.Count;

            sb.AppendLine(I18n.L("=== 统计与建议（只采用参数完整的记录）===", "=== Statistics & advice (complete records only) ==="));
            sb.AppendLine(I18n.L("  可信记录: " + rows.Count + " 局   已排除不完整旧记录: " + excluded + " 局",
                                 "  Credible: " + rows.Count + " sessions   excluded incomplete: " + excluded));
            sb.AppendLine(I18n.L("  可信标准: 驱动 + 档位 + 画质配置哈希 + 时长 > 0；缺任何一项都不参与统计和建议",
                                 "  Creditable when: driver + profile + graphics-config hash + duration > 0; any missing field excludes it"));
            sb.AppendLine();
            if (rows.Count == 0)
            {
                sb.AppendLine(I18n.L("  目前没有满足上述标准的记录 —— 旧记录缺少驱动/档位/画质哈希，先跑一局新记录。",
                                     "  No record meets the rule yet - old rows lack driver/profile/config hash; play one new session first."));
                sb.AppendLine();
                AppendReference(sb);
                return sb.ToString();
            }
            sb.AppendLine(I18n.L("时间              游戏  驱动      档位                          画质配置       分钟  结果  报错  CPUp95/GPUmax",
                                 "time              game  driver    profile                       graphics cfg   min   result faults  CPUp95/GPUmax"));
            sb.AppendLine(new string('-', 112));
            foreach (Row r in rows)
            {
                r.Hash = FindHash(r, cfgs);
                string line = string.Format("{0:MM-dd HH:mm}  {1,-5} {2,-9} {3,-29} {4,-12} {5,5:0.0}  {6}  {7}  {8:0}/{9:0}°C",
                    r.When, Cut(r.Game, 5), Cut(r.Driver, 9), Cut(r.Profile, 29),
                    string.IsNullOrEmpty(r.Hash) ? "-" : r.Hash, r.Minutes,
                    r.Crash ? I18n.L("崩溃", "crash") : I18n.L("正常", "clean"), r.Faults, r.CpuP95, r.GpuMax);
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
                g.GpuP95Avg += r.GpuP95; g.GpuP99Avg += r.GpuP99;
                g.CpuP95Avg += r.CpuP95; g.CpuP99Avg += r.CpuP99;
                g.CpuSec90 += r.CpuSec90; g.CpuSec95 += r.CpuSec95; g.GpuSec85 += r.GpuSec85;
            }
            foreach (Group g in groups)
            {
                if (g.Sessions > 0)
                {
                    g.GpuMaxAvg /= g.Sessions; g.CpuMaxAvg /= g.Sessions;
                    g.GpuP95Avg /= g.Sessions; g.GpuP99Avg /= g.Sessions;
                    g.CpuP95Avg /= g.Sessions; g.CpuP99Avg /= g.Sessions;
                }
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
            sb.AppendLine(I18n.L("游戏  驱动      档位                          画质配置       局数  分钟   崩溃  报错  平均峰值   p95   ≥90°C秒",
                                 "game  driver    profile                       graphics cfg   n     min    crash faults avg max    p95   sec>=90C"));
            sb.AppendLine(new string('-', 112));
            foreach (Group g in groups)
            {
                sb.AppendLine(string.Format("{0,-5} {1,-9} {2,-29} {3,-12} {4,3}  {5,6:0}  {6,4}  {7,4}  {8:0}/{9:0}°C  {10:0}/{11:0}°C  {12:0}s",
                    Cut(g.Game, 5), Cut(g.Driver, 9), Cut(g.Profile, 29),
                    string.IsNullOrEmpty(g.Hash) ? "-" : g.Hash, g.Sessions, g.Minutes, g.Crashes, g.Faults,
                    g.GpuMaxAvg, g.CpuMaxAvg, g.CpuP95Avg, g.GpuP95Avg, g.CpuSec90));
            }
            sb.AppendLine();

            sb.AppendLine(Advice(rows, groups));
            sb.AppendLine();
            AppendReference(sb);
            sb.AppendLine();
            sb.AppendLine(I18n.L("说明：game-config-log.csv 的 start/crash 两行属于同一局，只算一局；30 分钟以下的短局不计入建议。",
                                 "Note: the start/crash rows in game-config-log.csv belong to the same session and count once; sessions under 30 min are ignored for advice."));
        }
        catch (Exception ex) { sb.AppendLine("failed: " + ex.Message); }
        return sb.ToString();
    }

    private static void AppendReference(StringBuilder sb)
    {
        sb.AppendLine(I18n.L("=== 参数参考值（用来判断数据是否可信 / 是否异常）===", "=== Reference values (for credibility / abnormality) ==="));
        sb.AppendLine(I18n.L("  画质配置哈希 : 必须存在（来自 data\\game-config-log.csv）", "  graphics hash : required (from data\\game-config-log.csv)"));
        sb.AppendLine(I18n.L("  驱动 / 档位  : 必须存在（profile.csv 后 4 列）", "  driver/profile: required (last columns of profile.csv)"));
        sb.AppendLine(I18n.L("  单局时长     : 建议 ≥ 30 分钟才算有效样本", "  duration      : >= 30 min to count as a usable sample"));
        sb.AppendLine(I18n.L("  GPU 报错     : 期望 0 条；>0 记为异常（TDR/SM）", "  GPU faults    : 0 expected; >0 is abnormal (TDR/SM)"));
        sb.AppendLine(I18n.L("  GPU 温度     : 比较用 p95（参考 <85°C）；单次峰值只做报警", "  GPU temp      : compare with p95 (reference <85°C); single peaks are alarms only"));
        sb.AppendLine(I18n.L("  CPU 温度     : 比较用 p95（参考 <90°C）；同时看 ≥90°C 的累计秒数", "  CPU temp      : compare with p95 (reference <90°C); also check seconds >=90°C"));
        sb.AppendLine(I18n.L("  频率 / 上限  : 必须 ≤ 档位上限（例如 L1=1650MHz）", "  clock / cap   : must be <= the profile cap (e.g. L1=1650MHz)"));
        sb.AppendLine(I18n.L("  CPU PL 生效  : 读回值 = 下发值（误差 ±3W）", "  CPU PL        : readback equals the applied value (+/-3W)"));
        sb.AppendLine();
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
            sb.AppendLine("    · " + TempAdvice(best));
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
        sb.AppendLine("    · " + TempAdvice(least));
        return sb.ToString();
    }

    private static string Describe(Group g)
    {
        return g.Driver + " / " + g.Profile + (string.IsNullOrEmpty(g.Hash) ? "" : " / cfg " + g.Hash) +
               "（" + g.Sessions + I18n.L(" 局 / ", " sessions / ") + g.Minutes.ToString("0", CultureInfo.InvariantCulture) +
               I18n.L(" 分钟 / ", " min / ") + g.Crashes + I18n.L(" 崩溃 / ", " crashes / ") +
               I18n.L("CPU p95 ", "CPU p95 ") + g.CpuP95Avg.ToString("0", CultureInfo.InvariantCulture) +
               I18n.L("°C / GPU p95 ", "°C / GPU p95 ") + g.GpuP95Avg.ToString("0", CultureInfo.InvariantCulture) +
               I18n.L("°C / CPU≥90°C ", "°C / CPU>=90°C ") + g.CpuSec90.ToString("0", CultureInfo.InvariantCulture) + "s）";
    }

    private static string TempAdvice(Group g)
    {
        bool cpuHigh = g.CpuP95Avg >= 90;
        bool gpuHigh = g.GpuP95Avg >= 85;
        if (cpuHigh || gpuHigh)
            return I18n.L("温度：CPU p95 " + g.CpuP95Avg.ToString("0") + "°C、GPU p95 " + g.GpuP95Avg.ToString("0") +
                          "°C，已接近参考上限；先降一档或查散热。",
                          "Temp: CPU p95 " + g.CpuP95Avg.ToString("0") + "°C, GPU p95 " + g.GpuP95Avg.ToString("0") +
                          "°C - near the reference limit; step down or check cooling first.");
        return I18n.L("温度：CPU p95 " + g.CpuP95Avg.ToString("0") + "°C、GPU p95 " + g.GpuP95Avg.ToString("0") +
                      "°C，在参考范围内（比较温度用 p95，不用单次最高值）。",
                      "Temp: CPU p95 " + g.CpuP95Avg.ToString("0") + "°C, GPU p95 " + g.GpuP95Avg.ToString("0") +
                      "°C - within reference (compare p95, not the single max).");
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
                Cap = r.GpuCap, Pl1 = r.Pl1, Pl2 = r.Pl2, GpuMax = r.GpuMax, CpuMax = r.CpuMax,
                GpuP95 = r.GpuP95, GpuP99 = r.GpuP99, CpuP95 = r.CpuP95, CpuP99 = r.CpuP99,
                CpuSec90 = r.CpuSec90, CpuSec95 = r.CpuSec95, GpuSec85 = r.GpuSec85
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
