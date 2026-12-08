using System;
using System.Globalization;
using System.IO;
using System.Threading;

// 散热体检：给 CPU 施加 60 秒稳定负载，同时读 cpu-sample.txt（DTS 温度 + MSR 功耗），
// 用 (平均温度 − 26) / 平均功耗 估算热阻，和设备基线比较，给出"正常 / 偏弱 / 明显变差"。
public static class ThermalCheck
{
    public sealed class Result
    {
        public bool Ok;
        public double Resistance;
        public double AvgTemp;
        public double AvgPower;
        public string Verdict = "";
        public string Detail = "";
    }

    /// <summary>阻塞调用：先压 15 秒让温度上来，再采 45 秒。应在后台线程里跑。</summary>
    public static Result Run(string root, int seconds)
    {
        var r = new Result();
        if (seconds < 30) seconds = 30;
        try
        {
            int threads = Math.Max(4, Environment.ProcessorCount / 2);
            bool stop = false;
            var workers = new Thread[threads];
            for (int i = 0; i < threads; i++)
            {
                workers[i] = new Thread(delegate ()
                {
                    double x = 0;
                    while (!stop)
                    {
                        for (int k = 0; k < 20000; k++) x += Math.Sqrt(k + 1.0);
                    }
                    if (x < 0) Console.WriteLine(x.ToString());
                });
                workers[i].IsBackground = true;
                workers[i].Start();
            }

            string sample = Path.Combine(root, "data", "cpu-sample.txt");
            int warmup = 15;
            double sumT = 0, sumP = 0;
            int n = 0;
            var start = DateTime.Now;
            while ((DateTime.Now - start).TotalSeconds < seconds)
            {
                double elapsed = (DateTime.Now - start).TotalSeconds;
                if (elapsed >= warmup)
                {
                    try
                    {
                        if (File.Exists(sample) &&
                            (DateTime.Now - File.GetLastWriteTime(sample)).TotalSeconds <= 10)
                        {
                            string[] f = File.ReadAllText(sample).Trim().Split('|');
                            double pkg, pw;
                            if (f.Length >= 4 &&
                                double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out pkg) &&
                                double.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out pw) &&
                                pkg > 30 && pw > 20)
                            {
                                sumT += pkg; sumP += pw; n++;
                            }
                        }
                    }
                    catch { }
                }
                Thread.Sleep(900);
            }
            stop = true;

            if (n < 5)
            {
                r.Detail = "采样不足（提权助手没在跑？需要 DTS 温度与 MSR 功耗）";
                return r;
            }

            double t = sumT / n, p = sumP / n;
            r.AvgTemp = t;
            r.AvgPower = p;
            r.Resistance = (t - 26.0) / p;
            r.Ok = true;

            double baseline = 0;
            string baseFile = Path.Combine(root, "data", "thermal-baseline.txt");
            try
            {
                if (File.Exists(baseFile))
                {
                    string[] parts = File.ReadAllText(baseFile).Trim().Split(',');
                    double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out baseline);
                }
            }
            catch { }

            if (baseline <= 0)
            {
                try
                {
                    File.WriteAllText(baseFile, r.Resistance.ToString("0.00", CultureInfo.InvariantCulture) +
                                              "," + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                                      new System.Text.UTF8Encoding(false));
                    baseline = r.Resistance;
                }
                catch { }
            }
            double cmp = baseline > 0 ? baseline : 1.0;
            if (r.Resistance <= cmp * 1.10) r.Verdict = "正常";
            else if (r.Resistance <= cmp * 1.30) r.Verdict = "偏弱";
            else r.Verdict = "明显变差";

            r.Detail = string.Format(
                "实测：平均 {0:0.0}°C / {1:0.0}W → 热阻 {2:0.00} °C/W（设备基线 {3}）",
                t, p, r.Resistance,
                baseline > 0 ? baseline.ToString("0.00") + " °C/W" : "尚未建立");

            try
            {
                string log = Path.Combine(root, "data", "thermal-check.log");
                File.AppendAllText(log,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "," +
                    r.Resistance.ToString("0.00", CultureInfo.InvariantCulture) + "," +
                    t.ToString("0.0", CultureInfo.InvariantCulture) + "," +
                    p.ToString("0.0", CultureInfo.InvariantCulture) + Environment.NewLine,
                    new System.Text.UTF8Encoding(false));
            }
            catch { }

            return r;
        }
        catch (Exception ex)
        {
            r.Detail = "体检失败：" + ex.Message;
            return r;
        }
    }
}
