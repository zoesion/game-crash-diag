using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 从一局的遥测 CSV 里算温度的稳健统计：
// p95/p99（比"最高值"更抗 1 秒尖峰）+ 超过阈值累计秒数。
public static class TempAnalysis
{
    public sealed class Result
    {
        public double GpuP95, GpuP99, CpuP95, CpuP99;
        public double CpuSec90, CpuSec95, GpuSec85;
        public int GpuSamples, CpuSamples;
    }

    public static Result FromCsv(string path, double minutes)
    {
        var r = new Result();
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return r;
            var g = new List<double>();
            var c = new List<double>();
            foreach (string raw in File.ReadLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("时间") || line.StartsWith("time")) continue;
                string[] p = line.Split(',');
                if (p.Length < 15) continue;
                double gv, cv;
                if (double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out gv) && gv > 0) g.Add(gv);
                if (double.TryParse(p[14], NumberStyles.Float, CultureInfo.InvariantCulture, out cv) && cv > 0) c.Add(cv);
            }
            if (g.Count > 0)
            {
                r.GpuSamples = g.Count;
                r.GpuP95 = Percentile(g, 0.95);
                r.GpuP99 = Percentile(g, 0.99);
                int over = 0;
                foreach (double v in g) if (v >= 85) over++;
                double sec = minutes > 0 ? minutes * 60.0 / g.Count : 0.5;
                r.GpuSec85 = over * sec;
            }
            if (c.Count > 0)
            {
                r.CpuSamples = c.Count;
                r.CpuP95 = Percentile(c, 0.95);
                r.CpuP99 = Percentile(c, 0.99);
                int o90 = 0, o95 = 0;
                foreach (double v in c) { if (v >= 90) o90++; if (v >= 95) o95++; }
                double sec = minutes > 0 ? minutes * 60.0 / c.Count : 0.5;
                r.CpuSec90 = o90 * sec;
                r.CpuSec95 = o95 * sec;
            }
        }
        catch { }
        return r;
    }

    private static double Percentile(List<double> values, double q)
    {
        try
        {
            var a = new List<double>(values);
            a.Sort();
            if (a.Count == 0) return 0;
            double pos = q * (a.Count - 1);
            int lo = (int)Math.Floor(pos);
            int hi = Math.Min(a.Count - 1, lo + 1);
            double frac = pos - lo;
            return a[lo] + (a[hi] - a[lo]) * frac;
        }
        catch { return 0; }
    }
}
