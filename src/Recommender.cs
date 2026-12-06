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

    public sealed class GpuResult
    {
        public int CapMhz;
        public string Reason = "";
        public bool Ok;
    }

    /// <summary>从历史报告里推荐 GPU 频率上限：
    /// 取"0 报错的对局"里出现过的最高频率，再往下留 25MHz 余量；
    /// 如果有崩溃报告，则确保上限比崩溃时的峰值低 150MHz。</summary>
    public static GpuResult GpuClockCap(string root)
    {
        var r = new GpuResult();
        try
        {
            string reports = Path.Combine(root, "reports");
            if (!Directory.Exists(reports)) { r.Reason = "还没有报告数据，先用默认 1700"; r.CapMhz = 1700; return r; }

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
                reason = "0 报错的对局里最高 " + cleanMax + " MHz（" + cleanCount + " 局）";
            }
            else
            {
                cap = 1700;
                reason = "还没有 0 报错的对局记录，先用默认 1700";
            }
            if (crashPeak > 0 && crashCount > 0)
            {
                int limit = Round25(crashPeak - 150);
                if (limit < cap)
                {
                    cap = limit;
                    reason += "；崩溃局峰值 " + crashPeak + " MHz（" + crashCount + " 局），再低 150";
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
            r.Reason = "计算失败（" + ex.Message + "），用默认 1700";
            return r;
        }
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

    /// <summary>在游戏运行时采样 20 秒，用 (温度-室温)/功耗 估热阻，再反解"目标温度对应的功耗"。</summary>
    public static CpuResult CpuPower(string root, int targetTemp, int ambient, int seconds)
    {
        var r = new CpuResult();
        try
        {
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
                        rr.Reason = string.Format("用最近 {0} 个采样点：平均 {1:0}°C / {2:0}W → 热阻 {3:0.00} °C/W；按 ×{4:0.00} 热点系数，目标 {5}°C 对应 {6:0}W",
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
                    ? "负载不足（需要持续 ≥35W 的 CPU 负载；请进游戏后重试），先用默认 55/75"
                    : "采样不足（游戏没在跑？），先用默认 55/75";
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
            r.Reason = string.Format("实测 {0:0}°C / {1:0}W → 热阻 {2:0.00} °C/W；按 ×{3:0.00} 热点系数，目标 {4}°C 对应 {5:0}W",
                t, p, res, SafetyFactor, targetTemp, allowed);
            return r;
        }
        catch (Exception ex)
        {
            r.Pl1 = 55; r.Pl2 = 75;
            r.Reason = "计算失败（" + ex.Message + "），用默认 55/75";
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
