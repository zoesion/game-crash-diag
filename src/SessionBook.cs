using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// v8 的会话档案：读取 profile.csv（v2 起就在写，v8 追加了驱动/档位/功耗墙等列）。
// 老文件只有 12 列，新文件 16 列，解析时按"至少 12 列"兼容。
public static class SessionBook
{
    public sealed class Row
    {
        public DateTime When;
        public string Game = "";
        public int GpuCap;
        public int Pl1, Pl2;
        public double CpuAvg, CpuMax, GpuAvg, GpuMax;
        public int Faults;
        public bool Crash;
        public double Minutes;
        public string Driver = "";
        public string Profile = "";
        public double PowerWallPct;
        public int ClockMax;
    public double GpuP95, GpuP99, CpuP95, CpuP99, CpuSec90, CpuSec95, GpuSec85;
    }

    public static string PathOf(string root) { return Path.Combine(root, "data", "profile.csv"); }

    public static List<Row> Read(string root)
    {
        var list = new List<Row>();
        try
        {
            string path = PathOf(root);
            if (!File.Exists(path)) return list;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] p = lines[i].Split(',');
                if (p.Length < 12) continue;
                var r = new Row();
                DateTime t;
                if (!DateTime.TryParse(p[0].Trim(), out t)) continue;
                r.When = t;
                r.Game = p[1].Trim();
                int.TryParse(p[2].Trim(), out r.GpuCap);
                int.TryParse(p[3].Trim(), out r.Pl1);
                int.TryParse(p[4].Trim(), out r.Pl2);
                double.TryParse(p[5].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.CpuAvg);
                double.TryParse(p[6].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.CpuMax);
                double.TryParse(p[7].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.GpuAvg);
                double.TryParse(p[8].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.GpuMax);
                int crush;
                int.TryParse(p[9].Trim(), out r.Faults);
                if (int.TryParse(p[10].Trim(), out crush)) r.Crash = crush != 0;
                double.TryParse(p[11].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.Minutes);

                if (p.Length >= 13) r.Driver = p[12].Trim();
                if (p.Length >= 14) r.Profile = p[13].Trim();
                if (p.Length >= 15) double.TryParse(p[14].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.PowerWallPct);
                if (p.Length >= 16) int.TryParse(p[15].Trim(), out r.ClockMax);
                if (p.Length >= 17) double.TryParse(p[16].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.GpuP95);
                if (p.Length >= 18) double.TryParse(p[17].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.GpuP99);
                if (p.Length >= 19) double.TryParse(p[18].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.CpuP95);
                if (p.Length >= 20) double.TryParse(p[19].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.CpuP99);
                if (p.Length >= 21) double.TryParse(p[20].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.CpuSec90);
                if (p.Length >= 22) double.TryParse(p[21].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.CpuSec95);
                if (p.Length >= 23) double.TryParse(p[22].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.GpuSec85);
                if (r.Game.Length == 0) continue;
                list.Add(r);
            }
        }
        catch { }
        return list;
    }

    /// <summary>游戏结束时追加一行；已有文件的表头不动，只追加数据。</summary>
    public static void Append(string root, string game, DateTime end, double minutes,
                              int gpuCap, int pl1, int pl2,
                              double cpuAvg, double cpuMax, double gpuAvg, double gpuMax,
                              int faults, bool crash, string driver, string profile,
                              double powerWallPct, int clockMax,
                              double gpuP95 = 0, double gpuP99 = 0, double cpuP95 = 0, double cpuP99 = 0,
                              double cpuSec90 = 0, double cpuSec95 = 0, double gpuSec85 = 0)
    {
        try
        {
            string path = PathOf(root);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string header = "时间,游戏,GPU上限,PL1,PL2,CPU平均,CPU最高,GPU平均,GPU最高,报错,崩溃,分钟,驱动,档位,功耗墙%,频率峰值,GPU_P95,GPU_P99,CPU_P95,CPU_P99,CPU_90秒,CPU_95秒,GPU_85秒";
            if (!File.Exists(path))
                File.WriteAllText(path, header + Environment.NewLine, new UTF8Encoding(true));
            else
            {
                // 旧文件补表头（数据行保持原样，读取端对缺失列给默认值）
                try
                {
                    string[] oldLines = File.ReadAllLines(path, Encoding.UTF8);
                    if (oldLines.Length > 0 && !oldLines[0].Contains("GPU_P95"))
                    {
                        oldLines[0] = header;
                        File.WriteAllLines(path, oldLines, new UTF8Encoding(true));
                    }
                }
                catch { }
            }
            string line = string.Format(CultureInfo.InvariantCulture,
                "{0:yyyy-MM-dd HH:mm},{1},{2},{3},{4},{5:0.0},{6:0.0},{7:0.0},{8:0.0},{9},{10},{11:0.0},{12},{13},{14:0},{15},{16:0.0},{17:0.0},{18:0.0},{19:0.0},{20:0.0},{21:0.0},{22:0.0}",
                end, game, gpuCap, pl1, pl2, cpuAvg, cpuMax, gpuAvg, gpuMax,
                faults, crash ? 1 : 0, minutes,
                driver ?? "", profile ?? "", powerWallPct, clockMax,
                gpuP95, gpuP99, cpuP95, cpuP99, cpuSec90, cpuSec95, gpuSec85);
            File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
    }
}
