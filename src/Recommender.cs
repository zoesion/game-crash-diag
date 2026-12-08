using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

// 根据本机历史数据和当前热阻，算出"推荐值"而不是拍脑袋的固定值。
public static class Recommender
{
    // 目标温度与室温：目标取 88°C（离 TjMax 还有 12°C），室温按常见 26°C 估
    public const int TargetCpuTemp = 88;
    public const int AmbientC = 26;
    // 均匀负载测到的热阻偏乐观：游戏里热点集中在少数核心，实际更差，留 25% 安全系数
    public const double SafetyFactor = 1.25;
    private static string _lastFitGame = "";
    private static int _lastFitSessions;
    public static string LastFitGame { get { return _lastFitGame; } }
    public static int LastFitSessions { get { return _lastFitSessions; } }

    public sealed class GpuResult
    {
        public int CapMhz;
        public string Reason = "";
        public string Confidence = "";   // 样本是否足够
        public bool Ok;
    }

    /// <summary>从历史报告里推荐 GPU 频率上限：
    /// 取"0 报错的对局"里出现过的最高频率，再往下留 25MHz 余量；
    /// 如果有崩溃报告，则确保上限比崩溃时的峰值低 150MHz。</summary>
    /// <summary>阶梯法：按 profile.csv 统计每个上限的存活情况，取"最高且安全"的档位。</summary>
    private static GpuResult GpuLadder(string root)
    {
        try
        {
            string prof = Path.Combine(root, "data", "profile.csv");
            if (!File.Exists(prof)) return null;

            var caps = new System.Collections.Generic.SortedDictionary<int, int[]>();
            string[] lines = File.ReadAllLines(prof);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] p = lines[i].Split(',');
                if (p.Length < 12) continue;
                int cap, crash;
                double minutes;
                if (!int.TryParse(p[2].Trim(), out cap) || cap <= 0) continue;
                if (!int.TryParse(p[10].Trim(), out crash)) continue;
                if (!double.TryParse(p[11].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out minutes)) continue;
                if (!caps.ContainsKey(cap)) caps[cap] = new int[3];
                caps[cap][0] += 1;
                caps[cap][1] += (int)Math.Round(minutes);
                if (crash != 0) caps[cap][2] += 1;
            }
            if (caps.Count == 0) return null;

            int best = 0, bestSessions = 0, bestMinutes = 0, bestCrash = 0;
            var notes = new System.Text.StringBuilder();
            foreach (var kv in caps)
            {
                int cap = kv.Key, sessions = kv.Value[0], mins = kv.Value[1], crashes = kv.Value[2];
                // 崩溃率不超过一半才算"可用"：菜单/加载阶段的驱动重置不该否定一个档位
                bool safe = mins >= 30 && crashes * 2 <= sessions;
                notes.Append(cap + I18n.L("：", ": ") + sessions + I18n.L(" 局/", " sessions / ") + mins + I18n.L(" 分/", " min / ") + (crashes == 0 ? I18n.L("0 崩", "0 crashes") : crashes + I18n.L(" 崩", " crashes")) + I18n.L("；", "; "));
                if (safe && cap > best) { best = cap; bestSessions = sessions; bestMinutes = mins; bestCrash = crashes; }
            }
            if (best == 0) return null;

            var r = new GpuResult();
            r.CapMhz = best;
            r.Ok = true;
            r.Reason = I18n.L("阶梯统计：", "Ladder stats: ") + notes.ToString().TrimEnd('；', ';', ' ') + I18n.L(" → 推荐 ", " -> recommended ") + best + " MHz" +
                       I18n.L("（", " (") + bestSessions + I18n.L(" 局 ", " sessions ") + bestMinutes + I18n.L(" 分钟", " min") + I18n.L("，崩溃 ", ", crashes ") + bestCrash + I18n.L(" 次）", ")");
            int next = best + 50;
            if (next <= 2000 && !caps.ContainsKey(next)) r.Reason += I18n.L("；下个可试档位 ", "; next ladder step to try ") + next + I18n.L("（暂无数据）", " (no data yet)");
            r.Confidence = bestSessions >= 3 && bestMinutes >= 60
                ? I18n.L("数据足够（", "enough data (") + bestSessions + I18n.L(" 局 / ", " sessions / ") + bestMinutes + I18n.L(" 分钟）", " min)")
                : I18n.L("数据偏少（", "thin data (") + bestSessions + I18n.L(" 局 / ", " sessions / ") + bestMinutes +
                  I18n.L(" 分钟，建议再打 ", " min, play ") + Math.Max(1, 3 - bestSessions) + I18n.L(" 局后再看）", " more session(s) before trusting it)");
            return r;
        }
        catch { return null; }
    }

    public static GpuResult GpuClockCap(string root)
    {
        var r = new GpuResult();
        try
        {
            var ladder = GpuLadder(root);
            if (ladder != null && ladder.Ok) return ladder;
            string reports = Path.Combine(root, "reports");
            if (!Directory.Exists(reports)) { r.Reason = I18n.L("还没有报告数据，先用默认 1700", "No reports yet - starting from the default 1700"); r.CapMhz = 1700; return r; }

            int cleanMax = 0, cleanCount = 0;
            int crashPeak = 0, crashCount = 0;
            foreach (string f in Directory.GetFiles(reports, "*.txt"))
            {
                string text;
                try { text = File.ReadAllText(f); } catch { continue; }
                if (text.Length == 0) continue;

                bool isCrash = Path.GetFileName(f).StartsWith("crash", StringComparison.OrdinalIgnoreCase);
                Match mRange = Regex.Match(text, @"GPU 频率\s*:.*?(\d{3,4})\s*~\s*(\d{3,4})\s*MHz");
                Match mPeak = Regex.Match(text, @"GPU 频率\s*:.*?最高\s*(\d{3,4})");
                Match mFaults = Regex.Match(text, @"显卡报错\s*:\s*(\d+)\s*条");

                if (!isCrash)
                {
                    bool zeroFaults = mFaults.Success && mFaults.Groups[1].Value == "0";
                    if (!zeroFaults) continue;
                    int peak = 0;
                    if (mRange.Success) peak = int.Parse(mRange.Groups[2].Value);
                    else if (mPeak.Success) peak = int.Parse(mPeak.Groups[1].Value);
                    int cfgCap = GpuControl.ClockCapMhz;
                    if (cfgCap > 0 && peak > cfgCap + 30) peak = cfgCap;   // 忽略锁频生效前的峰值
                    if (peak > cleanMax) cleanMax = peak;
                    cleanCount++;
                }
                else
                {
                    int peak = 0;
                    if (mPeak.Success) peak = int.Parse(mPeak.Groups[1].Value);
                    else if (mRange.Success) peak = int.Parse(mRange.Groups[2].Value);
                    if (peak > crashPeak) crashPeak = peak;
                    crashCount++;
                }
            }

            int cap;
            string reason;
            if (cleanMax > 0)
            {
                cap = Round25(cleanMax - 25);
                reason = I18n.L("0 报错的对局里最高 ", "Highest in clean sessions: ") + cleanMax + " MHz" + I18n.L("（", " (") + cleanCount + I18n.L(" 局）", " sessions)");
            }
            else
            {
                cap = 1700;
                reason = I18n.L("还没有 0 报错的对局记录，先用默认 1700", "No clean sessions recorded yet - starting from the default 1700");
            }
            if (crashPeak > 0 && crashCount > 0)
            {
                int limit = Round25(crashPeak - 150);
                if (limit < cap)
                {
                    cap = limit;
                    reason += I18n.L("；崩溃局峰值 ", "; crash-session peak ") + crashPeak + " MHz" + I18n.L("（", " (") + crashCount + I18n.L(" 局），再低 150", " sessions), lowered another 150");
                }
            }
            if (cap < 1500) cap = 1500;
            if (cap > 2000) cap = 2000;
            r.CapMhz = cap;
            r.Reason = reason;
            r.Ok = true;
            return r;
        }
        catch (Exception ex)
        {
            r.CapMhz = 1700;
            r.Reason = I18n.L("计算失败（", "Calculation failed (") + ex.Message + I18n.L("），用默认 1700", ") - using the default 1700");
            return r;
        }
    }

    public sealed class GameRec
    {
        public string Game = "";
        public int Sessions;
        public int Samples;
        public int Pl1;
        public int Pl2;
        public string Reason = "";
        public string Confidence = "";   // 样本是否足够
        public bool Ok;
    }

    /// <summary>按游戏分别算推荐的 PL（每个 logs\子目录一个游戏）。</summary>
    public static System.Collections.Generic.List<GameRec> PerGameResults(string root, int targetTemp, int ambient)
    {
        var list = new System.Collections.Generic.List<GameRec>();
        try
        {
            string logDir = Path.Combine(root, "logs");
            var games = new System.Collections.Generic.List<string>();
            if (Directory.Exists(logDir))
                foreach (string d in Directory.GetDirectories(logDir))
                {
                    string g = Path.GetFileName(d);
                    if (!string.Equals(g, "system", StringComparison.OrdinalIgnoreCase)) games.Add(g);
                }

            // profile.csv：每个游戏用过的 PL 与结果
            var hist = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string[]>>(StringComparer.OrdinalIgnoreCase);
            string prof = Path.Combine(root, "data", "profile.csv");
            if (File.Exists(prof))
            {
                string[] lines = File.ReadAllLines(prof);
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] p = lines[i].Split(',');
                    if (p.Length < 12) continue;
                    string g = p[1].Trim();
                    if (g.Length == 0) continue;
                    if (!hist.ContainsKey(g)) hist[g] = new System.Collections.Generic.List<string[]>();
                    hist[g].Add(p);
                }
            }

            foreach (string game in games)
            {
                var rec = new GameRec();
                rec.Game = game;
                System.Collections.Generic.List<string[]> rows;
                if (!hist.TryGetValue(game, out rows) || rows.Count == 0)
                {
                    rec.Reason = I18n.L("还没有对局记录（打一局后就会有）", "No sessions recorded yet (play one game and it appears)");
                    list.Add(rec);
                    continue;
                }

                rec.Sessions = rows.Count;
                string[] last = rows[rows.Count - 1];
                int pl1, pl2;
                if (!int.TryParse(last[3], out pl1) || !int.TryParse(last[4], out pl2)) { rec.Reason = I18n.L("配置解析失败", "Could not parse the saved config"); list.Add(rec); continue; }

                // 用最近一局的遥测分布判断，而不是单个最高值（瞬时尖刺不代表持续过热）
                double avg = 0, p95 = 0, share90 = 0, minutes = 0;
                int samples = 0;
                string latestCsv = LatestCsv(Path.Combine(logDir, game));
                if (latestCsv != null) ReadTempStats(latestCsv, out avg, out p95, out share90, out samples);
                if (samples == 0)
                {
                    // 没有 CSV 就退回 profile 里的平均值/最高值
                    double.TryParse(last[5], NumberStyles.Float, CultureInfo.InvariantCulture, out avg);
                    double.TryParse(last[6], NumberStyles.Float, CultureInfo.InvariantCulture, out p95);
                    share90 = 0;
                    samples = (int)Math.Round((double.TryParse(last[11], NumberStyles.Float, CultureInfo.InvariantCulture, out minutes) ? minutes : 0) * 120);
                }
                else
                {
                    double m;
                    double.TryParse(last[11], NumberStyles.Float, CultureInfo.InvariantCulture, out m);
                    minutes = m;
                }
                rec.Samples = samples;

                int sug1 = pl1, sug2 = pl2;
                string verdict;
                if (avg >= 88 || share90 >= 25) { sug1 = pl1 - 5; sug2 = pl2 - 10; verdict = I18n.L("持续偏热，建议下调一档", "Sustained heat - step down one notch"); }
                else if (avg <= 82 && share90 <= 5 && p95 <= 90) { sug1 = pl1 + 5; sug2 = pl2 + 10; verdict = I18n.L("余量充足，可上调一档", "Plenty of headroom - step up one notch"); }
                else { verdict = I18n.L("温度合适，保持", "Temperature is fine - keep it"); }

                if (sug1 < 35) sug1 = 35;
                if (sug1 > 110) sug1 = 110;
                if (sug2 < sug1 + 10) sug2 = sug1 + 10;

                rec.Pl1 = sug1; rec.Pl2 = sug2; rec.Ok = true;
                rec.Reason = string.Format(I18n.L(
                    "上一局 {0}/{1}W：平均 {2:0}°C、95 分位 {3:0}°C、超 90°C 占 {4:0}%（{5:0} 分钟）→ {6}",
                    "Last session {0}/{1}W: avg {2:0}°C, p95 {3:0}°C, {4:0}% above 90°C ({5:0} min) -> {6}"),
                    pl1, pl2, avg, p95, share90, minutes, verdict);
                rec.Confidence = rows.Count >= 3 && minutes >= 60
                    ? I18n.L("数据足够（", "enough data (") + rows.Count + I18n.L(" 局）", " sessions)")
                    : I18n.L("数据偏少（", "thin data (") + rows.Count + I18n.L(" 局，建议再打 ", " session(s), play ") +
                      Math.Max(1, 3 - rows.Count) + I18n.L(" 局后再看）", " more before trusting it)");
                list.Add(rec);
            }
        }
        catch { }
        return list;
    }

    private static string LatestCsv(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return null;
            string[] files = Directory.GetFiles(dir, "*.csv");
            if (files.Length == 0) return null;
            Array.Sort(files, delegate (string a, string b) { return File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a)); });
            return files[0];
        }
        catch { return null; }
    }

    /// <summary>读一局的 CPU 温度分布：平均、95 分位、超过 90°C 的比例。</summary>
    private static void ReadTempStats(string csv, out double avg, out double p95, out double share90, out int samples)
    {
        avg = 0; p95 = 0; share90 = 0; samples = 0;
        try
        {
            string[] lines = File.ReadAllLines(csv);
            if (lines.Length < 2) return;
            string[] head = lines[0].Split(',');
            int idx = -1;
            for (int i = 0; i < head.Length; i++) if (head[i].Trim() == "CPU温度(°C)") { idx = i; break; }
            if (idx < 0) return;

            var temps = new System.Collections.Generic.List<double>();
            foreach (string ln in lines)
            {
                string[] p = ln.Split(',');
                if (p.Length <= idx) continue;
                double v;
                if (!double.TryParse(p[idx], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (v <= 20) continue;
                temps.Add(v);
            }
            if (temps.Count < 20) return;
            temps.Sort();
            samples = temps.Count;
            double sum = 0;
            int hot = 0;
            foreach (double v in temps) { sum += v; if (v >= 90) hot++; }
            avg = sum / temps.Count;
            p95 = temps[(int)(temps.Count * 0.95) - 1];
            share90 = 100.0 * hot / temps.Count;
        }
        catch { }
    }
    /// <summary>返回 [pl1, pl2, budget, typicalGpu, samples, a, b, c]</summary>
    private static double[] Fit(System.Collections.Generic.List<double[]> rows, int targetTemp, int ambient)
    {
        try
        {
            double s00 = 0, s01 = 0, s02 = 0, s11 = 0, s12 = 0, s22 = 0, y0 = 0, y1 = 0, y2 = 0;
            foreach (double[] r in rows)
            {
                s00 += 1; s01 += r[1]; s02 += r[2];
                s11 += r[1] * r[1]; s12 += r[1] * r[2]; s22 += r[2] * r[2];
                y0 += r[3]; y1 += r[1] * r[3]; y2 += r[2] * r[3];
            }
            double[,] A = { { s00, s01, s02 }, { s01, s11, s12 }, { s02, s12, s22 } };
            double[] B = { y0, y1, y2 };
            double[] beta = Solve3(A, B);
            if (beta == null || beta[1] <= 0.05) return null;
            var gpus = new System.Collections.Generic.List<double>();
            foreach (double[] r in rows) gpus.Add(r[2]);
            gpus.Sort();
            double typicalGpu = gpus[(int)(gpus.Count * 0.9) - 1];
            double budget = (targetTemp - beta[0] - beta[2] * typicalGpu) / beta[1];
            int pl1 = Round5(budget * 0.85);
            int pl2 = Round5(budget * 1.15);
            if (pl1 < 35) pl1 = 35;
            if (pl1 > 110) pl1 = 110;
            if (pl2 < pl1 + 10) pl2 = pl1 + 10;
            if (pl2 > 130) pl2 = 130;
            return new double[] { pl1, pl2, budget, typicalGpu, rows.Count, beta[0], beta[1], beta[2] };
        }
        catch { return null; }
    }

    public sealed class CpuResult
    {
        public int Pl1;
        public int Pl2;
        public double Resistance;   // °C/W
        public double AvgTemp;
        public double AvgPower;
        public string Reason = "";
        public bool Ok;
    }

    /// <summary>用最近的会话 CSV 做二元回归：T = a + b*Pcpu + c*Pgpu。
    /// CSV 里同时有 CPU功耗(W)、GPU功耗(W)、CPU温度(°C)，按行即天然对齐。</summary>
    private static bool TwoVariableFit(string root, int targetTemp, out CpuResult result)
    {
        result = null;
        try
        {
            string logDir = Path.Combine(root, "logs");
            if (!Directory.Exists(logDir)) return false;

            var files = new System.Collections.Generic.List<string>();
            foreach (string d in Directory.GetDirectories(logDir))
            {
                foreach (string f in Directory.GetFiles(d, "*.csv"))
                {
                    try
                    {
                        if ((DateTime.Now - File.GetLastWriteTime(f)).TotalDays > 14) continue;
                        files.Add(f);
                    }
                    catch { }
                }
            }
            files.Sort(delegate (string a, string b) { return File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a)); });
            if (files.Count > 8) files = files.GetRange(0, 8);

            var rows = new System.Collections.Generic.List<double[]>();
            foreach (string f in files)
            {
                try
                {
                    string[] lines = File.ReadAllLines(f);
                    if (lines.Length < 2) continue;
                    string[] head = lines[0].Split(',');
                    int iCpuP = -1, iGpuP = -1, iCpuT = -1;
                    for (int i = 0; i < head.Length; i++)
                    {
                        string h = head[i].Trim();
                        if (h == "CPU功耗(W)") iCpuP = i;
                        else if (h == "GPU功耗(W)") iGpuP = i;
                        else if (h == "CPU温度(°C)") iCpuT = i;
                    }
                    if (iCpuP < 0 || iGpuP < 0 || iCpuT < 0) continue;
                    for (int r = 1; r < lines.Length; r++)
                    {
                        string[] p = lines[r].Split(',');
                        if (p.Length <= Math.Max(iCpuP, Math.Max(iGpuP, iCpuT))) continue;
                        double cp, gp, ct;
                        if (!double.TryParse(p[iCpuP], NumberStyles.Float, CultureInfo.InvariantCulture, out cp)) continue;
                        if (!double.TryParse(p[iGpuP], NumberStyles.Float, CultureInfo.InvariantCulture, out gp)) continue;
                        if (!double.TryParse(p[iCpuT], NumberStyles.Float, CultureInfo.InvariantCulture, out ct)) continue;
                        if (cp <= 10 || gp <= 10 || ct <= 40) continue;
                        rows.Add(new double[] { 1.0, cp, gp, ct });
                    }
                }
                catch { }
            }
            _lastFitSessions = files.Count;
            if (rows.Count < 100) return false;

            // 正态方程 (X'X)β = X'y
            double s00 = 0, s01 = 0, s02 = 0, s11 = 0, s12 = 0, s22 = 0;
            double y0 = 0, y1 = 0, y2 = 0;
            foreach (double[] r in rows)
            {
                s00 += 1; s01 += r[1]; s02 += r[2];
                s11 += r[1] * r[1]; s12 += r[1] * r[2]; s22 += r[2] * r[2];
                y0 += r[3]; y1 += r[1] * r[3]; y2 += r[2] * r[3];
            }
            double[,] A = { { s00, s01, s02 }, { s01, s11, s12 }, { s02, s12, s22 } };
            double[] B = { y0, y1, y2 };
            double[] beta = Solve3(A, B);
            if (beta == null) return false;
            double fa = beta[0], fb = beta[1], fc = beta[2];
            if (fb <= 0.05) return false;

            // 取 90 分位的显卡功耗作为"典型满载"
            var gpus = new System.Collections.Generic.List<double>();
            foreach (double[] r in rows) gpus.Add(r[2]);
            gpus.Sort();
            double typicalGpu = gpus[(int)(gpus.Count * 0.9) - 1];
            if (typicalGpu < 50) return false;

            double budget = (targetTemp - fa - fc * typicalGpu) / fb;
            int pl1 = Round5(budget * 0.85);
            int pl2 = Round5(budget * 1.15);
            if (pl1 < 35) pl1 = 35;
            if (pl1 > 110) pl1 = 110;
            if (pl2 < pl1 + 10) pl2 = pl1 + 10;
            if (pl2 > 130) pl2 = 130;

            var rr = new CpuResult();
            rr.Resistance = fb;
            rr.AvgTemp = targetTemp; rr.AvgPower = budget;
            rr.Reason = string.Format(I18n.L(
                "二元回归（{0} 个采样点）：T = {1:0.0} + {2:0.00}×Pcpu + {3:0.00}×Pgpu；按显卡 {4:0}W，目标 {5}°C 对应 CPU {6:0}W",
                "Two-variable fit ({0} samples): T = {1:0.0} + {2:0.00}xPcpu + {3:0.00}xPgpu; at {4:0}W GPU, a {5}°C target means {6:0}W CPU"),
                rows.Count, fa, fb, fc, typicalGpu, targetTemp, budget);
            result = rr;
            return true;
        }
        catch { return false; }
    }

    private static double[] Solve3(double[,] A, double[] B)
    {
        try
        {
            double[,] m = new double[3, 4];
            for (int i = 0; i < 3; i++) { for (int j = 0; j < 3; j++) m[i, j] = A[i, j]; m[i, 3] = B[i]; }
            for (int col = 0; col < 3; col++)
            {
                int piv = col;
                for (int r = col + 1; r < 3; r++) if (Math.Abs(m[r, col]) > Math.Abs(m[piv, col])) piv = r;
                if (Math.Abs(m[piv, col]) < 1e-9) return null;
                if (piv != col) for (int k = 0; k < 4; k++) { double tmp = m[col, k]; m[col, k] = m[piv, k]; m[piv, k] = tmp; }
                double d = m[col, col];
                for (int k = col; k < 4; k++) m[col, k] /= d;
                for (int r = 0; r < 3; r++)
                {
                    if (r == col) continue;
                    double factor = m[r, col];
                    if (Math.Abs(factor) < 1e-12) continue;
                    for (int k = col; k < 4; k++) m[r, k] -= factor * m[col, k];
                }
            }
            return new double[] { m[0, 3], m[1, 3], m[2, 3] };
        }
        catch { return null; }
    }
    /// <summary>在游戏运行时采样 20 秒，用 (温度-室温)/功耗 估热阻，再反解"目标温度对应的功耗"。</summary>
    public static CpuResult CpuPower(string root, int targetTemp, int ambient, int seconds)
    {
        var r = new CpuResult();
        try
        {
            CpuResult fit;
            if (TwoVariableFit(root, targetTemp, out fit) && fit != null) return fit;

            string sample = Path.Combine(root, "data", "cpu-sample.txt");
            string logPath = Path.Combine(root, "data", "cpu-log.csv");

            // 优先用助手写下的历史采样：不受"采样线程被负载饿死"的影响
            try
            {
                if (File.Exists(logPath))
                {
                    string[] lines = File.ReadAllLines(logPath);
                    int start = Math.Max(0, lines.Length - 4000);
                    var ratios2 = new System.Collections.Generic.List<double>();
                    double st = 0, sp = 0; int sn = 0;
                    for (int i = start; i < lines.Length; i++)
                    {
                        string[] c = lines[i].Split(',');
                        if (c.Length < 4) continue;
                        double tt, pp;
                        if (!double.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out tt)) continue;
                        if (!double.TryParse(c[2], NumberStyles.Float, CultureInfo.InvariantCulture, out pp)) continue;
                        if (c[3].Trim() != "1") continue;
                        if (pp < 35 || tt < 45) continue;
                        ratios2.Add((tt - ambient) / pp);
                        st += tt; sp += pp; sn++;
                    }
                    if (sn >= 2)
                    {
                        ratios2.Sort();
                        double res2 = ratios2[ratios2.Count / 2];
                        if (res2 < 0.3) res2 = 0.3;
                        if (res2 > 3.0) res2 = 3.0;
                        double allowed2 = (targetTemp - ambient) / (res2 * SafetyFactor);
                        int pl1b = Round5(allowed2 * 0.85);
                        int pl2b = Round5(allowed2 * 1.15);
                        if (pl1b < 35) pl1b = 35;
                        if (pl1b > 110) pl1b = 110;
                        if (pl2b < pl1b + 10) pl2b = pl1b + 10;
                        if (pl2b > 130) pl2b = 130;
                        var rr = new CpuResult();
                        rr.Pl1 = pl1b; rr.Pl2 = pl2b; rr.Resistance = res2;
                        rr.AvgTemp = st / sn; rr.AvgPower = sp / sn; rr.Ok = true;
                        rr.Reason = string.Format(I18n.L(
                            "用最近 {0} 个采样点：平均 {1:0}°C / {2:0}W → 热阻 {3:0.00} °C/W；按 ×{4:0.00} 热点系数，目标 {5}°C 对应 {6:0}W",
                            "Last {0} samples: avg {1:0}°C / {2:0}W -> thermal resistance {3:0.00} °C/W; with a {4:0.00}x hotspot factor, a {5}°C target means {6:0}W"),
                            sn, rr.AvgTemp, rr.AvgPower, res2, SafetyFactor, targetTemp, allowed2);
                        return rr;
                    }
                }
            }
            catch { }
            double sumT = 0, sumP = 0;
            int n = 0;
            var ratios = new System.Collections.Generic.List<double>();
            int strong = 0;
            DateTime end = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < end)
            {
                try
                {
                    if (File.Exists(sample) &&
                        (DateTime.Now - File.GetLastWriteTime(sample)).TotalSeconds <= 30)
                    {
                        string[] f = File.ReadAllText(sample).Trim().Split('|');
                        double pkg, pw;
                        if (f.Length >= 4 &&
                            double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out pkg) &&
                            double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out pw) &&
                            pkg > 0 && pw > 15)
                        {
                            sumT += pkg; sumP += pw; n++;
                            // 热阻只在"有实际负载"的点上算，避免空转把结果拉偏
                            if (pw >= 35 && pkg > 45)
                            {
                                ratios.Add((pkg - ambient) / pw);
                                strong++;
                            }
                        }
                    }
                }
                catch { }
                System.Threading.Thread.Sleep(1500);
            }

            if (n < 3 || strong < 3)
            {
                r.Reason = strong < 3
                    ? I18n.L("负载不足（需要持续 ≥35W 的 CPU 负载；请进游戏后重试），先用默认 55/75", "Not enough load (needs a sustained >=35W CPU load; retry while in game) - starting from the default 55/75")
                    : I18n.L("采样不足（游戏没在跑？），先用默认 55/75", "Not enough samples (is the game running?) - starting from the default 55/75");
                r.Pl1 = 55; r.Pl2 = 75;
                return r;
            }

            double t = sumT / n, p = sumP / n;
            // 用逐点热阻的中位数，比"平均值相除"更抗个别尖刺
            ratios.Sort();
            double res = ratios[ratios.Count / 2];
            if (res < 0.3) res = 0.3;
            if (res > 3.0) res = 3.0;

            double allowed = (targetTemp - ambient) / (res * SafetyFactor);   // 目标温度允许的封装功耗（含热点安全系数）
            int pl1 = Round5(allowed * 0.85);
            int pl2 = Round5(allowed * 1.15);
            if (pl1 < 35) pl1 = 35;
            if (pl1 > 110) pl1 = 110;
            if (pl2 < pl1 + 10) pl2 = pl1 + 10;
            if (pl2 > 130) pl2 = 130;

            r.Pl1 = pl1; r.Pl2 = pl2;
            r.Resistance = res;
            r.AvgTemp = t;
            r.AvgPower = p;
            r.Ok = true;
            r.Reason = string.Format(I18n.L(
                "实测 {0:0}°C / {1:0}W → 热阻 {2:0.00} °C/W；按 ×{3:0.00} 热点系数，目标 {4}°C 对应 {5:0}W",
                "Measured {0:0}°C / {1:0}W -> thermal resistance {2:0.00} °C/W; with a {3:0.00}x hotspot factor, a {4}°C target means {5:0}W"),
                t, p, res, SafetyFactor, targetTemp, allowed);
            return r;
        }
        catch (Exception ex)
        {
            r.Pl1 = 55; r.Pl2 = 75;
            r.Reason = I18n.L("计算失败（", "Calculation failed (") + ex.Message + I18n.L("），用默认 55/75", ") - using the default 55/75");
            return r;
        }
    }

    private static int Round25(int v)
    {
        return (int)(Math.Round(v / 25.0) * 25);
    }

    private static int Round5(double v)
    {
        return (int)(Math.Round(v / 5.0) * 5);
    }
}
