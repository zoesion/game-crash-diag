using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// 温度档案：把 0.5 秒一条的遥测汇总成"每天一行"，长期保存。
//
// 为什么要有它：原始 CSV 每天约 9 MB，一年 3 GB 多，不适合长期留；
// 每天一行只有一百多字节，十年也才几百 KB，却能回答"换硅脂前后温度差多少"。
//
// 数据来源：logs\system\system-yyyyMMdd-HHmmss.csv
// 输出：data\temp-daily.csv（日期、采样数、CPU 平均/最高、GPU 平均/最高、显存峰值、频率峰值、功耗峰值、功耗墙占比、温度墙占比）
public static class TempArchive
{
    private static string _root = "";

    private static string LogsDir { get { return Path.Combine(_root, "logs", "system"); } }
    private static string ArchivePath { get { return Path.Combine(_root, "data", "temp-daily.csv"); } }

    /// <summary>原始 CSV 保留天数（档案永久保留）。</summary>
    public static int RawRetentionDays = 90;

    public static void Init(string root)
    {
        _root = root;
        try { Rebuild(false); } catch { }
        try { PurgeOldRaw(RawRetentionDays); } catch { }
    }

    /// <summary>删掉超过保留期的原始 CSV：档案已经汇总过，原始文件只是用于回查。</summary>
    public static int PurgeOldRaw(int days)
    {
        int removed = 0;
        try
        {
            if (days <= 0 || !Directory.Exists(LogsDir)) return 0;
            DateTime cutoff = DateTime.Now.AddDays(-days);
            foreach (string file in Directory.GetFiles(LogsDir, "*.csv"))
            {
                try
                {
                    if (File.GetLastWriteTime(file) < cutoff) { File.Delete(file); removed++; }
                }
                catch { }
            }
        }
        catch { }
        return removed;
    }

    /// <summary>把目录里每天的 CSV 汇总进档案。full=true 时重算全部（用于首次或修复）。</summary>
    public static void Rebuild(bool full)
    {
        try
        {
            if (!Directory.Exists(LogsDir)) return;
            var known = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!full && File.Exists(ArchivePath))
            {
                foreach (string line in File.ReadAllLines(ArchivePath, Encoding.UTF8))
                {
                    int comma = line.IndexOf(',');
                    if (comma > 0) known[line.Substring(0, comma)] = line;
                }
            }

            // 按日期分组文件（文件名里带日期）
            var byDate = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string file in Directory.GetFiles(LogsDir, "system-*.csv"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.Length < 15) continue;
                string date = name.Substring(7, 8);      // yyyyMMdd
                List<string> list;
                if (!byDate.TryGetValue(date, out list)) { list = new List<string>(); byDate[date] = list; }
                list.Add(file);
            }

            string today = DateTime.Now.ToString("yyyyMMdd");
            var sb = new StringBuilder();
            sb.AppendLine("日期,采样数,CPU平均,CPU最高,CPU90占比,GPU平均,GPU最高,频率峰值MHz,功耗峰值W,功耗墙占比,温度墙占比");

            var dates = new List<string>(byDate.Keys);
            dates.Sort();
            foreach (string date in dates)
            {
                bool isToday = (date == today);
                if (!isToday && known.ContainsKey(FormatDate(date))) continue;   // 已归档的历史日期不重算
                string row = Summarize(date, byDate[date]);
                if (row != null) sb.AppendLine(row);
                known.Remove(FormatDate(date));
            }
            // 档案里还有、但原始文件已经删掉的日期，原样保留
            foreach (var kv in known) sb.AppendLine(kv.Value);

            Directory.CreateDirectory(Path.GetDirectoryName(ArchivePath));
            File.WriteAllText(ArchivePath, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    private static string FormatDate(string yyyymmdd)
    {
        if (yyyymmdd.Length != 8) return yyyymmdd;
        return yyyymmdd.Substring(0, 4) + "-" + yyyymmdd.Substring(4, 2) + "-" + yyyymmdd.Substring(6, 2);
    }

    private static string Summarize(string date, List<string> files)
    {
        long n = 0, cpuCount = 0, gpuCount = 0, cpu90 = 0;
        double cpuSum = 0, gpuSum = 0;
        double cpuMax = 0, gpuMax = 0, vramMax = 0, clkMax = 0, powMax = 0;
        long powerWall = 0, tempWall = 0;

        foreach (string file in files)
        {
            try
            {
                using (var reader = new StreamReader(file, Encoding.UTF8))
                {
                    string header = reader.ReadLine();
                    if (header == null) continue;
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        string[] f = line.Split(',');
                        if (f.Length < 20) continue;
                        // 旧版本 CSV 里有无效值（CPU 温度 0、显存写成了 16xxx），这里做范围过滤
                        double cpu = Parse(f[14]);
                        double gpu = Parse(f[1]);
                        bool cpuOk = !double.IsNaN(cpu) && cpu >= 20 && cpu <= 110;
                        bool gpuOk = !double.IsNaN(gpu) && gpu >= 20 && gpu <= 110;
                        if (!cpuOk && !gpuOk) continue;
                        n++;
                        if (cpuOk) { cpuSum += cpu; cpuCount++; if (cpu > cpuMax) cpuMax = cpu; if (cpu >= 90) cpu90++; }
                        if (gpuOk) { gpuSum += gpu; gpuCount++; if (gpu > gpuMax) gpuMax = gpu; }

                        double c = Parse(f[3]); if (c > 0 && c <= 2500 && c > clkMax) clkMax = c;
                        double p = Parse(f[2]); if (p > 0 && p <= 300 && p > powMax) powMax = p;
                        if (f[10].Trim() == "1") powerWall++;
                        if (f[12].Trim() == "1") tempWall++;
                    }
                }
            }
            catch { }
        }
        if (n == 0) return null;
        return string.Format(CultureInfo.InvariantCulture,
            "{0},{1},{2:0.0},{3:0.0},{4:0.0},{5:0.0},{6:0.0},{7:0},{8:0},{9:0.0}%,{10:0.0}%",
            FormatDate(date), n,
            cpuSum / Math.Max(1, cpuCount), cpuMax,
            cpu90 * 100.0 / Math.Max(1, cpuCount),
            gpuSum / Math.Max(1, gpuCount), gpuMax,
            (long)clkMax, powMax,
            powerWall * 100.0 / n, tempWall * 100.0 / n);
    }

    private static double Parse(string s)
    {
        double v;
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
        return double.NaN;
    }

    /// <summary>最近 N 天的档案行（用于界面展示）。</summary>
    public static string RecentSummary(int days)
    {
        try
        {
            if (!File.Exists(ArchivePath)) return I18n.L("温度档案还没有数据", "No temperature archive data yet");
            string[] lines = File.ReadAllLines(ArchivePath, Encoding.UTF8);
            if (lines.Length <= 1) return I18n.L("温度档案还没有数据", "No temperature archive data yet");
            var sb = new StringBuilder();
            int from = Math.Max(1, lines.Length - days);
            for (int i = from; i < lines.Length; i++) sb.AppendLine(lines[i]);
            return sb.ToString();
        }
        catch (Exception ex) { return I18n.L("读取失败: ", "read failed: ") + ex.Message; }
    }
}
