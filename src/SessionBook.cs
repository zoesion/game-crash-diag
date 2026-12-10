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
                              double powerWallPct, int clockMax)
    {
        try
        {
            string path = PathOf(root);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (!File.Exists(path))
                File.WriteAllText(path,
                    "时间,游戏,GPU上限,PL1,PL2,CPU平均,CPU最高,GPU平均,GPU最高,报错,崩溃,分钟,驱动,档位,功耗墙%,频率峰值" + Environment.NewLine,
                    new UTF8Encoding(true));
            string line = string.Format(CultureInfo.InvariantCulture,
                "{0:yyyy-MM-dd HH:mm},{1},{2},{3},{4},{5:0.0},{6:0.0},{7:0.0},{8:0.0},{9},{10},{11:0.0},{12},{13},{14:0},{15}",
                end, game, gpuCap, pl1, pl2, cpuAvg, cpuMax, gpuAvg, gpuMax,
                faults, crash ? 1 : 0, minutes,
                driver ?? "", profile ?? "", powerWallPct, clockMax);
            File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
    }
}
