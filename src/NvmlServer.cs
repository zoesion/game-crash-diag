using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

// NVML 崩溃隔离：这个文件包含两半 ——
//   ① 子进程（-NvmlServer <文件>）：只有它调用 nvml.dll，每 500 毫秒写一行采样
//   ② 主进程用的读取函数 TryRead：读那一行，太旧就当作没有数据
//
// 为什么要这样：驱动状态不好时，任何进程调 nvml.dll 都可能访问违规（c0000005），
// 这种原生崩溃没法用 try/catch 完全挡住。把调用放进独立进程，最坏结果是子进程死掉，
// 主程序的界面/记录/报告不受影响；主程序发现采样过期就重新拉起子进程。
//
// 采样行格式（竖线分隔，固定 13 段）：
//   ticks|temp|power|clockSm|clockMem|utilGpu|utilMem|memUsedMb|memTotalMb|pstate|throttle|powerLimitW|name
public static class NvmlServer
{
    public const string Separator = "|";
    public const int FieldCount = 13;

    /// <summary>子进程入口。</summary>
    public static int Run(string samplePath)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        string tmp = samplePath + ".tmp";
        // 内部看门狗：nvml 调用有可能在驱动里卡死不返回（不只是崩），那时下面的循环不会再执行，
        // 采样文件就不再更新。这个独立线程只看"文件多久没更新"，超时就自杀，让主程序重启我们。
        StartWatchdog(samplePath);
        bool ready = Nvml.Init();
        int failures = 0;

        while (true)
        {
            try
            {
                if (!ready)
                {
                    Thread.Sleep(2000);
                    ready = Nvml.Init();
                    continue;
                }

                double temp, power, mu, mt;
                int cs, cm, ug, um;
                string ps;
                ulong th;
                if (Nvml.Read(out temp, out power, out cs, out cm, out ug, out um, out mu, out mt, out ps, out th))
                {
                    failures = 0;
                    double plimit = 0;
                    try { plimit = Nvml.PowerLimitW; } catch { }
                    string name = (Nvml.DeviceName ?? "").Replace(Separator, "/");

                    string line = string.Join(Separator, new string[]
                    {
                        DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture),
                        temp.ToString("0.0", CultureInfo.InvariantCulture),
                        power.ToString("0.0", CultureInfo.InvariantCulture),
                        cs.ToString(CultureInfo.InvariantCulture),
                        cm.ToString(CultureInfo.InvariantCulture),
                        ug.ToString(CultureInfo.InvariantCulture),
                        um.ToString(CultureInfo.InvariantCulture),
                        mu.ToString("0.0", CultureInfo.InvariantCulture),
                        mt.ToString("0.0", CultureInfo.InvariantCulture),
                        string.IsNullOrEmpty(ps) ? "-" : ps,
                        th.ToString(CultureInfo.InvariantCulture),
                        plimit.ToString("0.0", CultureInfo.InvariantCulture),
                        name
                    });

                    try
                    {
                        File.WriteAllText(tmp, line, new UTF8Encoding(false));
                        if (File.Exists(samplePath))
                        {
                            try { File.Replace(tmp, samplePath, null); }
                            catch
                            {
                                try { File.Copy(tmp, samplePath, true); } catch { }
                                try { File.Delete(tmp); } catch { }
                            }
                        }
                        else
                        {
                            try { File.Move(tmp, samplePath); }
                            catch
                            {
                                try { File.Copy(tmp, samplePath, true); } catch { }
                                try { File.Delete(tmp); } catch { }
                            }
                        }
                    }
                    catch { }
                }
                else
                {
                    failures++;
                    if (failures >= 3)
                    {
                        try { Nvml.Reinit(); ready = Nvml.IsReady; } catch { ready = false; }
                        failures = 0;
                    }
                }
            }
            catch
            {
                try { Nvml.Reinit(); ready = Nvml.IsReady; } catch { ready = false; }
            }
            Thread.Sleep(500);
        }
    }

    private static void StartWatchdog(string samplePath)
    {
        var th = new Thread(() =>
        {
            DateTime started = DateTime.Now;
            while (true)
            {
                Thread.Sleep(3000);
                try
                {
                    if (!File.Exists(samplePath))
                    {
                        // 还没写出第一行：给 25 秒宽限
                        if ((DateTime.Now - started).TotalSeconds > 25) Environment.Exit(9);
                        continue;
                    }
                    double age = (DateTime.Now - File.GetLastWriteTime(samplePath)).TotalSeconds;
                    if (age > 10)
                    {
                        try { File.AppendAllText(samplePath + ".stuck", DateTime.Now.ToString("HH:mm:ss") + " age=" + (int)age + Environment.NewLine); } catch { }
                        Environment.Exit(9);
                    }
                }
                catch { }
            }
        });
        th.IsBackground = true;
        th.Start();
    }
    /// <summary>主进程：读子进程写的最新一行。maxAgeSeconds 内没更新就算失败。</summary>
    public static bool TryRead(string samplePath, double maxAgeSeconds,
                               out double temp, out double power, out int clockSm, out int clockMem,
                               out int utilGpu, out int utilMem, out double memUsedMb, out double memTotalMb,
                               out string pstate, out ulong throttle, out double powerLimitW, out string gpuName)
    {
        temp = 0; power = 0; clockSm = 0; clockMem = 0; utilGpu = 0; utilMem = 0;
        memUsedMb = 0; memTotalMb = 0; pstate = "-"; throttle = 0; powerLimitW = 0; gpuName = "";

        try
        {
            if (string.IsNullOrEmpty(samplePath) || !File.Exists(samplePath)) return false;
            if ((DateTime.Now - File.GetLastWriteTime(samplePath)).TotalSeconds > maxAgeSeconds) return false;

            string line = null;
            for (int attempt = 0; attempt < 3 && line == null; attempt++)
            {
                try
                {
                    using (var fs = new FileStream(samplePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var sr = new StreamReader(fs, Encoding.UTF8))
                        line = sr.ReadLine();
                }
                catch { Thread.Sleep(20); }
            }
            if (string.IsNullOrEmpty(line)) return false;

            string[] parts = line.Split(new[] { Separator }, StringSplitOptions.None);
            if (parts.Length < FieldCount) return false;

            long ticks;
            if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)) return false;
            double age = (DateTime.Now - new DateTime(ticks)).TotalSeconds;
            if (age > maxAgeSeconds)
            {
                // Rust 采集进程写的是 UTC 时间戳（本地时间会差 8 小时），两种都接受
                DateTime utc = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
                double ageUtc = (DateTime.Now - utc).TotalSeconds;
                if (ageUtc <= maxAgeSeconds) age = ageUtc;
            }
            if (age > maxAgeSeconds) return false;

            temp = ParseDouble(parts[1]);
            power = ParseDouble(parts[2]);
            clockSm = (int)ParseDouble(parts[3]);
            clockMem = (int)ParseDouble(parts[4]);
            utilGpu = (int)ParseDouble(parts[5]);
            utilMem = (int)ParseDouble(parts[6]);
            memUsedMb = ParseDouble(parts[7]);
            memTotalMb = ParseDouble(parts[8]);
            pstate = string.IsNullOrEmpty(parts[9]) ? "-" : parts[9];
            ulong th;
            throttle = ulong.TryParse(parts[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out th) ? th : 0;
            powerLimitW = ParseDouble(parts[11]);
            gpuName = parts[12];
            return temp > 0 || memTotalMb > 0;
        }
        catch { return false; }
    }

    private static double ParseDouble(string s)
    {
        double v;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
    }
}
