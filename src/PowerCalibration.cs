using System;
using System.Globalization;
using System.IO;
using System.Management;
using System.Text;

// 整机功耗的两块拼图：
//   1. PowerSense：读电池放电功率（root\wmi BatteryStatus.DischargeRate），只在没插电时有效
//   2. PowerCalibration：用"放电功率 − CPU − GPU"反推"其它"（屏幕/内存/硬盘/风扇）的固定开销
//      这个反推是后台自动做的：只要在电池模式下跑过几次，就会学到本机真实的 overhead。
public static class PowerSense
{
    private static DateTime _at = DateTime.MinValue;
    private static double _dischargeW;
    private static double _voltage;
    private static double _chargeW;
    private static bool _ac;
    private static bool _charging;

    public static bool OnAc { get { return _ac; } }

    /// <summary>电池放电功率（瓦）。插电或读不到时返回 0。</summary>
    public static double DischargeW
    {
        get
        {
            Refresh();
            return _dischargeW;
        }
    }

    /// <summary>电池充电功率（瓦）。不在充电时为 0。</summary>
    public static double ChargeW
    {
        get
        {
            Refresh();
            return _chargeW;
        }
    }

    public static bool Charging
    {
        get
        {
            Refresh();
            return _charging;
        }
    }

    public static double Voltage
    {
        get
        {
            Refresh();
            return _voltage;
        }
    }

    private static void Refresh()
    {
        if ((DateTime.Now - _at).TotalSeconds < 5) return;
        _at = DateTime.Now;
        try
        {
            using (var searcher = new ManagementObjectSearcher("root\\wmi", "SELECT DischargeRate, ChargeRate, Voltage, PowerOnline, Charging FROM BatteryStatus"))
            {
                foreach (ManagementObject mo in searcher.Get())
                {
                    try
                    {
                        object online = mo["PowerOnline"];
                        _ac = online != null && Convert.ToBoolean(online);
                        object v = mo["Voltage"];
                        if (v != null) _voltage = Convert.ToDouble(v) / 1000.0;
                        object chg = mo["Charging"];
                        _charging = chg != null && Convert.ToBoolean(chg);
                        object cr = mo["ChargeRate"];
                        if (cr != null && _charging)
                        {
                            double cmw = Convert.ToDouble(cr);
                            _chargeW = (cmw > 0 && cmw < 200000) ? cmw / 1000.0 : 0;
                        }
                        else _chargeW = 0;
                        object d = mo["DischargeRate"];
                        if (d != null && !_ac)
                        {
                            double mw = Convert.ToDouble(d);
                            if (mw > 0 && mw < 200000) _dischargeW = mw / 1000.0;   // mW → W
                            else _dischargeW = 0;
                        }
                        else _dischargeW = 0;
                        return;
                    }
                    catch { }
                }
            }
        }
        catch { }
        _dischargeW = 0;
    }
}

/// <summary>把"实测放电 − CPU − GPU"的差值记下来，取中位数作为"其它"开销。</summary>
public static class PowerCalibration
{
    private static readonly object _lock = new object();
    private static string _root = "";
    private static double _overhead = -1;
    private static int _samples;
    private static DateTime _updated = DateTime.MinValue;
    private static readonly System.Collections.Generic.List<double> _recent = new System.Collections.Generic.List<double>();

    public static double Overhead { get { return _overhead; } }
    public static int Samples { get { return _samples; } }
    public static DateTime Updated { get { return _updated; } }
    public static bool Ready { get { return _overhead > 0 && _samples >= 5; } }

    private static string IniPath { get { return Path.Combine(_root, "data", "power-cal.ini"); } }

    public static void Init(string root)
    {
        _root = root;
        Load();
    }

    private static void Load()
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(IniPath)) return;
                foreach (string raw in File.ReadAllLines(IniPath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "overhead_w") double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _overhead);
                    else if (k == "samples") int.TryParse(v, out _samples);
                    else if (k == "updated") DateTime.TryParse(v, out _updated);
                }
            }
            catch { }
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            var sb = new StringBuilder();
            sb.AppendLine("# 自动校准：用电池放电功率反推 CPU/GPU 之外的固定开销");
            sb.AppendLine("overhead_w=" + _overhead.ToString("0.0", CultureInfo.InvariantCulture));
            sb.AppendLine("samples=" + _samples);
            sb.AppendLine("updated=" + _updated.ToString("yyyy-MM-dd HH:mm"));
            File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>每个采样点调用；只有在电池模式、且 CPU+GPU 有实际负载时才会记样本。</summary>
    public static void Observe(double cpuW, double gpuW, double dischargeW)
    {
        try
        {
            if (dischargeW <= 0 || cpuW <= 2) return;
            // 核显/独显休眠时 gpuW 可能为 0，这时只用 CPU 反推也能成立
            double load = cpuW + (gpuW > 0 ? gpuW : 0);
            if (dischargeW < 8) return;                  // 放电太小，比例误差大
            if (cpuW + (gpuW > 0 ? gpuW : 0) < 12) return;   // 太轻的负载下反推噪声大
            double rest = dischargeW - load;
            if (rest < 5 || rest > 80) return;           // 不合理就丢弃

            lock (_lock)
            {
                // 取最近 20 个样本的中位数：比滑动平均更抗偶发异常读数
                _recent.Add(rest);
                if (_recent.Count > 20) _recent.RemoveAt(0);
                var sorted = new System.Collections.Generic.List<double>(_recent);
                sorted.Sort();
                _overhead = sorted[sorted.Count / 2];
                if (_overhead < 8) _overhead = 8;
                if (_overhead > 40) _overhead = 40;
                _samples++;
                _updated = DateTime.Now;
                if (_samples % 20 == 0) Save();          // 不每次都写盘
            }
        }
        catch { }
    }

    public static void Reset()
    {
        lock (_lock) { _overhead = -1; _samples = 0; _updated = DateTime.MinValue; Save(); }
    }
}
