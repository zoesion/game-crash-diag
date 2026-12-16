using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 全部对局统计 + 评分 + 下一步建议。
// 只使用"驱动 + 档位 + 画质指纹 + 时长"齐全的记录；温度用 p95，不用单次最高值。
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
        public string Game = "", Driver = "", Profile = "", Hash = "";
        public double Minutes;
        public bool Crash;
        public int Faults, Cap, Pl1, Pl2;
        public double GpuMax, CpuMax, GpuP95, GpuP99, CpuP95, CpuP99, CpuSec90, CpuSec95, GpuSec85;
    }

    private sealed class Group
    {
        public string Key = "", Game = "", Driver = "", Profile = "", Hash = "";
        public int Sessions, Crashes, Faults;
        public double Minutes, CleanMinutes;
        public double GpuMaxAvg, CpuMaxAvg, GpuP95Avg, GpuP99Avg, CpuP95Avg, CpuP99Avg;
        public double CpuSec90, CpuSec95, GpuSec85;
        public double Score;
    }

    public static string Report(string root)
    {
        var sb = new StringBuilder();
        try
        {
            var all = LoadRows(root);
            if (all.Count == 0) return I18n.L("还没有对局记录。", "No sessions recorded yet.");
            var cfgs = LoadConfigs(root);
            foreach (Row r in all) r.Hash = FindHash(r, cfgs);

            var rows = new List<Row>();
            foreach (Row r in all)
            {
                if (string.IsNullOrEmpty(r.Driver)) continue;
                if (string.IsNullOrEmpty(r.Profile)) continue;
                if (string.IsNullOrEmpty(r.Hash)) continue;
                if (r.Minutes <= 0) continue;
                rows.Add(r);
            }
            int excluded = all.Count - rows.Count;

            sb.AppendLine(I18n.L("=== 统计与建议（只采用参数完整的记录）===", "=== Statistics & advice (complete records only) ==="));
            sb.AppendLine(string.Format(I18n.L("  可信: {0} 局   已排除不完整: {1} 局", "  Credible: {0} sessions   excluded incomplete: {1}"), rows.Count, excluded));
            sb.AppendLine(I18n.L("  可信标准: 驱动 + 档位 + 画质指纹 + 时长 > 0", "  Creditable when: driver + profile + graphics fingerprint + duration > 0"));
            sb.AppendLine();
            if (rows.Count == 0)
            {
                sb.AppendLine(I18n.L("  还没有满足条件的记录。旧记录缺少驱动/档位/画质指纹，先跑一局新记录。",
                                     "  No record meets the rule yet. Old rows lack driver/profile/fingerprint; play one new session first."));
                sb.AppendLine();
                AppendScoreHelp(sb);
                AppendReference(sb);
                return sb.ToString();
            }

            sb.AppendLine(I18n.L("时间              游戏  驱动      档位                          画质指纹       分钟  结果  报错",
                                 "time              game  driver    profile                       cfg            min   result faults"));
            sb.AppendLine(new string('-', 108));
            foreach (Row r in rows)
            {
                sb.AppendLine(string.Format("{0:MM-dd HH:mm}  {1,-5} {2,-9} {3,-29} {4,-12} {5,5:0.0}  {6}  {7}",
                    r.When, Cut(r.Game, 5), Cut(r.Driver, 9), Cut(r.Profile, 29),
                    string.IsNullOrEmpty(r.Hash) ? "-" : r.Hash, r.Minutes,
                    r.Crash ? I18n.L("崩溃", "crash") : I18n.L("正常", "clean"), r.Faults));
            }
            sb.AppendLine();

            var groups = BuildGroups(rows);
            sb.AppendLine(I18n.L("=== 组合与评分 ===", "=== Groups and scores ==="));
            sb.AppendLine(I18n.L("游戏  驱动      档位                          画质指纹       局数  分钟   崩溃  报错  CPU/GPU p95   评分  证据",
                                 "game  driver    profile                       cfg            n     min    crash faults CPU/GPU p95   score evidence"));
            sb.AppendLine(new string('-', 112));
            foreach (Group g in groups)
            {
                sb.AppendLine(string.Format("{0,-5} {1,-9} {2,-29} {3,-12} {4,3}  {5,6:0}  {6,4}  {7,4}  {8:0}/{9:0}°C     {10,4:0}  {11}",
                    Cut(g.Game, 5), Cut(g.Driver, 9), Cut(g.Profile, 29),
                    string.IsNullOrEmpty(g.Hash) ? "-" : g.Hash, g.Sessions, g.Minutes, g.Crashes, g.Faults,
                    g.CpuP95Avg, g.GpuP95Avg, g.Score, EvidenceName(g.Score)));
            }
            sb.AppendLine();

            sb.AppendLine(Advice(rows, groups));
            sb.AppendLine();
            sb.AppendLine(Association(rows));
            sb.AppendLine();
            AppendScoreHelp(sb);
            AppendReference(sb);
            sb.AppendLine(I18n.L("说明: game-config-log.csv 的 start/crash 两行属于同一局；30 分钟以下的短局不计入建议。",
                                 "Note: start/crash rows in game-config-log.csv are the same session; sessions under 30 min are ignored for advice."));
        }
        catch (Exception ex) { sb.AppendLine("failed: " + ex.Message); }
        return sb.ToString();
    }

    private static List<Group> BuildGroups(List<Row> rows)
    {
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
            if (!r.Crash) g.CleanMinutes += r.Minutes;
            if (r.Crash) g.Crashes++;
            g.Faults += r.Faults;
            g.GpuMaxAvg += r.GpuMax; g.CpuMaxAvg += r.CpuMax;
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
            g.Score = ScoreOf(g);
        }
        groups.Sort(delegate (Group a, Group b)
        {
            int c = string.CompareOrdinal(a.Game, b.Game);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Driver, b.Driver);
            if (c != 0) return c;
            return b.Score.CompareTo(a.Score);
        });
        return groups;
    }

    /// <summary>0~100 的证据分：干净分钟 + 局数 − 崩溃 − GPU 报错 − 高温。</summary>
    private static double ScoreOf(Group g)
    {
        double s = 0;
        s += Math.Min(50, g.CleanMinutes * 0.5);
        s += Math.Min(15, g.Sessions * 5);
        s -= g.Crashes * 20;
        s -= g.Faults * 3;
        if (g.CpuP95Avg >= 90) s -= 10;
        if (g.GpuP95Avg >= 85) s -= 10;
        s -= Math.Min(20, g.CpuSec90 * 0.5);   // 高温持续越久扣分越多
        if (g.CpuP99Avg >= 95) s -= 5;
        if (s < 0) s = 0;
        if (s > 100) s = 100;
        return s;
    }

    private static string EvidenceName(double score)
    {
        if (score >= 60) return I18n.L("高", "high");
        if (score >= 40) return I18n.L("中", "medium");
        return I18n.L("低", "low");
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
            if (string.IsNullOrEmpty(g.Profile)) continue;
            sameGame.Add(g);
        }
        sb.AppendLine(I18n.L("=== 建议 ===", "=== Advice ==="));
        if (sameGame.Count == 0)
        {
            sb.AppendLine(I18n.L("  还没有 30 分钟以上的组合，先跑一局再统计。", "  No combination over 30 min yet - play one session first."));
            sb.AppendLine(I18n.L("  下一步: 保持当前设置跑一局 ≥30 分钟。", "  Next: play one session >= 30 min with the current settings."));
            return sb.ToString();
        }

        Group best = null;
        foreach (Group g in sameGame) if (best == null || g.Score > best.Score || (g.Score == best.Score && g.Minutes > best.Minutes)) best = g;

        bool currentBest = string.Equals(best.Driver, latest.Driver, StringComparison.OrdinalIgnoreCase) &&
                           string.Equals(best.Profile, latest.Profile, StringComparison.OrdinalIgnoreCase) &&
                           string.Equals(best.Hash, latest.Hash, StringComparison.OrdinalIgnoreCase);
        sb.AppendLine(I18n.L(currentBest ? "  保持当前设置: " : "  建议改用: ", currentBest ? "  Keep the current settings: " : "  Suggested settings: ") + Describe(best));
        sb.AppendLine("    " + ScoreLine(best));
        sb.AppendLine("    " + TempAdvice(best));

        sb.AppendLine(I18n.L("=== 下一步 ===", "=== Next step ==="));
        if (best.Crashes == 0)
        {
            if (currentBest)
            {
                string from = EvidenceName(best.Score);
                if (best.Score >= 60)
                    sb.AppendLine(I18n.L("  保持当前设置即可；证据已经很高，继续正常使用，出现崩溃再看新建议。",
                                         "  Keep the current settings; the evidence is already high. Use it normally and revisit if a crash appears."));
                else
                    sb.AppendLine(string.Format(I18n.L("  保持完全相同的设置，再跑一局 ≥60 分钟，把证据从「{0}」再往上推。",
                                                       "  Keep the exact same settings and play one more >= 60 min session to push the evidence above '{0}'."), from));
            }
            else
            {
                string varName = "profile";
                string want = best.Profile;
                if (!string.Equals(best.Driver, latest.Driver, StringComparison.OrdinalIgnoreCase)) { varName = "driver"; want = best.Driver; }
                else if (!string.Equals(best.Hash, latest.Hash, StringComparison.OrdinalIgnoreCase)) { varName = "cfg"; want = best.Hash; }
                sb.AppendLine(string.Format(I18n.L("  一次只改一个变量：把 {0} 改成「{1}」，其余保持不变，跑一局 ≥60 分钟。",
                                                   "  Change one variable at a time: set {0} to '{1}' and keep everything else, then play >= 60 min."), VarName(varName), want));
            }
        }
        else
        {
            int nDrv = 0, nProf = 0, nCfg = 0;
            var ds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var ps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var hs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Group g in sameGame)
            {
                if (!ds.ContainsKey(g.Driver)) { ds[g.Driver] = 0; nDrv++; }
                if (!ps.ContainsKey(g.Profile)) { ps[g.Profile] = 0; nProf++; }
                if (!hs.ContainsKey(g.Hash)) { hs[g.Hash] = 0; nCfg++; }
            }
            if (nDrv > 1)
                sb.AppendLine(I18n.L("  目前没有 0 崩溃组合。下一步优先换驱动做一次对照，其余参数保持不变。",
                                     "  No 0-crash combination yet. Next, change the driver for one comparison and keep everything else fixed."));
            else if (nProf > 1)
                sb.AppendLine(I18n.L("  目前没有 0 崩溃组合。下一步换一个档位做一次对照（先降一档），其余保持不变。",
                                     "  No 0-crash combination yet. Next, try one different profile (step down) with everything else fixed."));
            else if (nCfg > 1)
                sb.AppendLine(I18n.L("  目前没有 0 崩溃组合。下一步换一个画质配置做对照，其余保持不变。",
                                     "  No 0-crash combination yet. Next, try one different graphics configuration with everything else fixed."));
            else
                sb.AppendLine(I18n.L("  目前没有 0 崩溃组合。下一步先换驱动，再考虑降一档；每局只改一个变量。",
                                     "  No 0-crash combination yet. Next, try another driver, then a lower profile; change only one variable per session."));
        }
        sb.AppendLine();
        if (best.Crashes > 0)
        {
            sb.AppendLine(I18n.L("  目前没有 0 崩溃的 30 分钟以上组合；统计上相对最好的是: ", "  No 0-crash combination over 30 min yet; statistically the best is: ") + Describe(best));
            sb.AppendLine("    " + ScoreLine(best));
        }
        return sb.ToString();
    }

    private static string VarName(string v)
    {
        if (v == "driver") return I18n.L("驱动", "driver");
        if (v == "profile") return I18n.L("档位", "profile");
        return I18n.L("画质配置", "graphics configuration");
    }

    private static string ScoreLine(Group g)
    {
        double hours = g.Minutes / 60.0;
        double rate = hours > 0 ? g.Crashes / hours : 0;
        double lo = 0, hi = 0;
        PoissonCI(g.Crashes, hours, out lo, out hi);
        return string.Format(I18n.L("评分 {0}/100 · 证据 {1} · 崩溃率 {2:0.00}/小时（95% CI {3:0.00}–{4:0.00}/h）",
                                    "Score {0:0}/100 · evidence {1} · crash rate {2:0.00}/h (95% CI {3:0.00}-{4:0.00}/h)"),
            g.Score, EvidenceName(g.Score), rate, lo, hi);
    }

    private static void PoissonCI(int k, double hours, out double lo, out double hi)
    {
        lo = 0; hi = 0;
        if (hours <= 0) return;
        if (k <= 0) { hi = 3.0 / hours; return; }
        lo = 0.5 * Chi2(2 * k, -1.96) / hours;
        hi = 0.5 * Chi2(2 * (k + 1), 1.96) / hours;
    }

    // Wilson-Hilferty 近似
    private static double Chi2(int df, double z)
    {
        if (df <= 0) return 0;
        double a = 2.0 / (9.0 * df);
        double x = 1.0 - a + z * Math.Sqrt(a);
        if (x < 0) x = 0;
        return df * x * x * x;
    }

    private static string TempAdvice(Group g)
    {
        bool hot = g.CpuP95Avg >= 90 || g.GpuP95Avg >= 85 || g.CpuSec90 >= 5;
        if (hot)
            return string.Format(I18n.L("温度: CPU p95 {0:0}°C、GPU p95 {1:0}°C、CPU≥90°C {2:0}s — 偏高，先降一档或查散热",
                                        "Temp: CPU p95 {0:0}°C, GPU p95 {1:0}°C, CPU>=90°C {2:0}s - high, step down or check cooling first"),
                g.CpuP95Avg, g.GpuP95Avg, g.CpuSec90);
        return string.Format(I18n.L("温度: CPU p95 {0:0}°C、GPU p95 {1:0}°C、CPU≥90°C {2:0}s — 在参考范围内",
                                    "Temp: CPU p95 {0:0}°C, GPU p95 {1:0}°C, CPU>=90°C {2:0}s - within reference"),
            g.CpuP95Avg, g.GpuP95Avg, g.CpuSec90);
    }

    private static string Describe(Group g)
    {
        return string.Format(I18n.L("{0} / {1} / cfg {2}（{3} 局 / {4} 分钟 / {5} 崩溃 / CPU p95 {6}°C / GPU p95 {7}°C / CPU≥90°C {8}s）",
                                    "{0} / {1} / cfg {2} ({3} sessions / {4} min / {5} crashes / CPU p95 {6}°C / GPU p95 {7}°C / CPU>=90°C {8}s)"),
            g.Driver, g.Profile, string.IsNullOrEmpty(g.Hash) ? "-" : g.Hash, g.Sessions,
            g.Minutes.ToString("0", CultureInfo.InvariantCulture), g.Crashes,
            g.CpuP95Avg.ToString("0", CultureInfo.InvariantCulture), g.GpuP95Avg.ToString("0", CultureInfo.InvariantCulture),
            g.CpuSec90.ToString("0", CultureInfo.InvariantCulture));
    }

    private static string Association(List<Row> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(I18n.L("=== 崩溃局 vs 正常局（同游戏）===", "=== Crashed vs clean sessions (same game) ==="));
        Row latest = rows[rows.Count - 1];
        var crash = new List<Row>();
        var clean = new List<Row>();
        foreach (Row r in rows)
        {
            if (!string.Equals(r.Game, latest.Game, StringComparison.OrdinalIgnoreCase)) continue;
            if (r.Crash) crash.Add(r); else clean.Add(r);
        }
        if (crash.Count == 0 || clean.Count == 0)
        {
            sb.AppendLine(I18n.L("  需要至少 1 局崩溃和 1 局正常才能对比。", "  Need at least one crashed and one clean session to compare."));
            sb.AppendLine();
            return sb.ToString();
        }
        sb.AppendLine(I18n.L("  指标             崩溃局     正常局     差", "  metric           crashed    clean      delta"));
        AppendDiff(sb, I18n.L("GPU 上限 MHz", "GPU cap MHz"), crash, clean, delegate (Row r) { return r.Cap; });
        AppendDiff(sb, "CPU PL1 W", crash, clean, delegate (Row r) { return r.Pl1; });
        AppendDiff(sb, "CPU PL2 W", crash, clean, delegate (Row r) { return r.Pl2; });
        AppendDiff(sb, I18n.L("GPU 最高 °C", "GPU max °C"), crash, clean, delegate (Row r) { return r.GpuMax; });
        AppendDiff(sb, I18n.L("CPU 最高 °C", "CPU max °C"), crash, clean, delegate (Row r) { return r.CpuMax; });
        AppendDiff(sb, I18n.L("GPU p95 °C", "GPU p95 °C"), crash, clean, delegate (Row r) { return r.GpuP95; });
        AppendDiff(sb, I18n.L("CPU p95 °C", "CPU p95 °C"), crash, clean, delegate (Row r) { return r.CpuP95; });
        AppendDiff(sb, I18n.L("CPU≥90°C 秒", "CPU>=90°C s"), crash, clean, delegate (Row r) { return r.CpuSec90; });
        AppendDiff(sb, I18n.L("GPU 报错", "GPU faults"), crash, clean, delegate (Row r) { return r.Faults; });
        AppendDiff(sb, I18n.L("时长 分钟", "duration min"), crash, clean, delegate (Row r) { return r.Minutes; });
        sb.AppendLine(string.Format(I18n.L("  样本: 崩溃 {0} 局 / 正常 {1} 局（样本少，仅供参考）",
                                           "  Sample: {0} crashed / {1} clean (small sample, indicative only)"),
            crash.Count, clean.Count));
        sb.AppendLine();
        return sb.ToString();
    }

    private static void AppendDiff(StringBuilder sb, string label, List<Row> a, List<Row> b, Func<Row, double> f)
    {
        double av = 0, bv = 0;
        foreach (Row r in a) av += f(r);
        foreach (Row r in b) bv += f(r);
        av /= Math.Max(1, a.Count); bv /= Math.Max(1, b.Count);
        sb.AppendLine(string.Format("  {0,-16} {1,8:0.0}  {2,8:0.0}  {3,8:+0.0;-0.0;0.0}", label, av, bv, bv - av));
    }

    private static void AppendScoreHelp(StringBuilder sb)
    {
        sb.AppendLine(I18n.L("=== 评分说明 ===", "=== Score explanation ==="));
        sb.AppendLine(I18n.L("  干净分钟×0.5（上限50）+ 局数×5（上限15）− 崩溃×20 − 报错×3 − GPU 高温×10 − CPU 高温×10 − CPU≥90°C 秒数×0.5（上限20）− CPU p99≥95×5；0~100 分。",
                             "  clean minutes*0.5 (max 50) + sessions*5 (max 15) - crashes*20 - faults*3 - GPU hot*10 - CPU hot*10 - CPU>=90C seconds*0.5 (max 20) - CPU p99>=95*5; 0-100."));
        sb.AppendLine(I18n.L("  证据: 高 ≥60 分 / 中 ≥40 分 / 低 <40 分（满分 65：干净分钟 50 + 局数 15）。",
                             "  Evidence: high >=60 / medium >=40 / low <40 (max 65: clean minutes 50 + sessions 15)."));
        sb.AppendLine();
    }

    private static void AppendReference(StringBuilder sb)
    {
        sb.AppendLine(I18n.L("=== 参数参考 ===", "=== References ==="));
        sb.AppendLine(I18n.L("  驱动 + 档位 + 画质指纹 + 时长 > 0 才计入；建议单局 ≥30 分钟。",
                             "  Only counted with driver + profile + graphics fingerprint + duration > 0; >= 30 min per session recommended."));
        sb.AppendLine(I18n.L("  GPU 报错期望 0 条；温度比较用 p95（GPU <85°C、CPU <90°C），单次峰值只做报警；CPU≥90°C 秒数越少越好。",
                             "  GPU faults expected 0; compare temperatures with p95 (GPU <85°C, CPU <90°C), single peaks are alarms only; fewer seconds >=90°C is better."));
        sb.AppendLine(I18n.L("  频率 ≤ 档位上限；CPU PL 读回 = 下发（±3W）。", "  Clock <= profile cap; CPU PL readback equals applied (+/-3W)."));
        sb.AppendLine();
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
            if (r.When > c.Time) d = Math.Abs((c.Time - r.When.AddMinutes(r.Minutes)).TotalMinutes);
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
