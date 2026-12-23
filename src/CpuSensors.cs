using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

// CPU 真实温度（DTS/包温）：LibreHardwareMonitor 0.9.5 + PawnIO 签名驱动。
//
// 为什么这么绕：
//   · ACPI 热区精度差、会被平台封顶（之前的 96.1°C 就是它）
//   · 读 DTS 必须走内核驱动；WinRing0 在微软漏洞驱动名单里，已弃用
//   · PawnIO 是签名驱动（本机由 Flydigi 空间站装好并常驻），LHM 0.9.5 用它读 MSR
//   · PawnIO 设备只允许管理员访问 → 这部分跑在提权助手进程里，写文件给主程序读
//
// 注意：所有直接引用 LHM 类型的代码都必须放在 NoInlining 的独立方法里，
// 否则 CLR 在 JIT 外层方法时会提前解析程序集，导致"还没加载就抛 FileNotFound"。
public static class CpuSensors
{
    private static string _lhmDir = "";
    private static bool _resolverHooked;
    private static bool _failed;
    private static object _cpu;          // 实际类型是 IHardware，这里用 object 避免类型引用
    private static object _gpu;
    private static object _computer;

    public static bool Ready { get { return _cpu != null; } }

    private static int _pawnIoState = -1;   // -1 未知 / 0 无 / 1 有

    /// <summary>系统里有没有 PawnIO 驱动（没有的话 DTS 读不到，只能退回 ACPI）。</summary>
    public static bool IsPawnIoPresent()
    {
        if (_pawnIoState >= 0) return _pawnIoState == 1;
        try
        {
            using (var searcher = new System.Management.ManagementObjectSearcher(
                "SELECT Name FROM Win32_SystemDriver WHERE Name = 'PawnIO'"))
            {
                _pawnIoState = searcher.Get().Count > 0 ? 1 : 0;
            }
        }
        catch { _pawnIoState = 0; }
        return _pawnIoState == 1;
    }

    private static System.Reflection.Assembly ResolveFromLhmDir(object sender, ResolveEventArgs args)
    {
        try
        {
            if (string.IsNullOrEmpty(_lhmDir)) return null;
            string simple = new System.Reflection.AssemblyName(args.Name).Name;
            string path = Path.Combine(_lhmDir, simple + ".dll");
            if (File.Exists(path)) return System.Reflection.Assembly.LoadFrom(path);
        }
        catch { }
        return null;
    }

    /// <summary>加载 LHM 程序集（不触碰其类型），成功后再进入 InitCore。</summary>
    public static bool Init(string lhmDir)
    {
        if (_cpu != null) return true;
        if (_failed) return false;
        try
        {
            if (!string.IsNullOrEmpty(lhmDir)) _lhmDir = lhmDir;
            if (!_resolverHooked)
            {
                _resolverHooked = true;
                AppDomain.CurrentDomain.AssemblyResolve += ResolveFromLhmDir;
            }
            if (!string.IsNullOrEmpty(_lhmDir))
            {
                string lib = Path.Combine(_lhmDir, "LibreHardwareMonitorLib.dll");
                if (File.Exists(lib)) System.Reflection.Assembly.LoadFrom(lib);
            }
            return InitCore();
        }
        catch
        {
            _failed = true;
            return false;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool InitCore()
    {
        try
        {
            var computer = new LibreHardwareMonitor.Hardware.Computer();
            computer.IsCpuEnabled = true;
            computer.IsGpuEnabled = true;
            computer.Open();
            _computer = computer;
            _gpu = null;
            foreach (LibreHardwareMonitor.Hardware.IHardware hw in computer.Hardware)
            {
                if (hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.Cpu && _cpu == null)
                    _cpu = hw;
                if ((hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.GpuIntel ||
                     hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.GpuAmd ||
                     hw.HardwareType == LibreHardwareMonitor.Hardware.HardwareType.GpuNvidia) && _gpu == null)
                    _gpu = hw;
            }
            if (_cpu == null) { _failed = true; return false; }
            return true;
        }
        catch
        {
            _failed = true;
            return false;
        }
    }

    /// <summary>读一次：封装温度、最高核心温度、封装功耗、核心数。</summary>
    public static bool Read(out double packageTemp, out double coreMax, out double packagePower, out int cores)
    {
        packageTemp = double.NaN;
        coreMax = double.NaN;
        packagePower = double.NaN;
        cores = 0;
        if (_cpu == null && !Init(_lhmDir)) return false;
        return ReadCore(out packageTemp, out coreMax, out packagePower, out cores);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ReadCore(out double packageTemp, out double coreMax, out double packagePower, out int cores)
    {
        packageTemp = double.NaN;
        coreMax = double.NaN;
        packagePower = double.NaN;
        cores = 0;
        try
        {
            var hw = _cpu as LibreHardwareMonitor.Hardware.IHardware;
            if (hw == null) return false;
            hw.Update();
            var coreTemps = new List<double>();
            foreach (LibreHardwareMonitor.Hardware.ISensor s in hw.Sensors)
            {
                if (s.Value == null) continue;
                double v = (double)s.Value;
                if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Temperature)
                {
                    if (s.Name == "CPU Package") packageTemp = Math.Round(v, 1);
                    else if (s.Name == "Core Max") coreMax = Math.Round(v, 1);
                    else if (s.Name.StartsWith("P-Core") || s.Name.StartsWith("E-Core")) coreTemps.Add(v);
                }
                else if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Power && s.Name == "CPU Package")
                {
                    packagePower = Math.Round(v, 1);
                }
            }
            cores = coreTemps.Count;
            if (double.IsNaN(coreMax) && coreTemps.Count > 0)
            {
                double max = coreTemps[0];
                foreach (double t in coreTemps) if (t > max) max = t;
                coreMax = Math.Round(max, 1);
            }
            return !double.IsNaN(packageTemp) || !double.IsNaN(coreMax);
        }
        catch { return false; }
    }

    /// <summary>主程序读取助手写的文件；超过 5 秒没更新视为无效。</summary>
    public static bool TryReadFile(string path, out double packageTemp, out double coreMax, out double packagePower, out int cores)
    {
        packageTemp = double.NaN;
        coreMax = double.NaN;
        packagePower = double.NaN;
        cores = 0;
        try
        {
            if (!File.Exists(path)) return false;
            // 提权助手偶尔会被 PawnIO 阻塞一两秒，窗口给宽一点，避免掉回 ACPI 的假 96.1
            if ((DateTime.Now - File.GetLastWriteTime(path)).TotalSeconds > 20) return false;
            string text = File.ReadAllText(path, Encoding.UTF8).Trim();
            if (text.Length == 0 || text == "unavailable") return false;
            string[] f = text.Split('|');
            if (f.Length < 5) return false;
            packageTemp = double.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture);
            coreMax = double.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture);
            packagePower = double.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture);
            int.TryParse(f[4], out cores);
            return true;
        }
        catch { return false; }
    }

    /// <summary>读核显（Intel/AMD）的 LHM 传感器：温度/功耗/频率/占用/显存。</summary>
    public static bool ReadGpu(out double temp, out double power, out int clockMhz, out int util,
                               out double memUsedMb, out double memTotalMb, out string name)
    {
        temp = 0; power = 0; clockMhz = 0; util = 0; memUsedMb = 0; memTotalMb = 0; name = "";
        try
        {
            if (_cpu == null && !Init(_lhmDir)) return false;
            var hw = _gpu as LibreHardwareMonitor.Hardware.IHardware;
            if (hw == null) return false;
            hw.Update();
            name = hw.Name ?? "";
            foreach (LibreHardwareMonitor.Hardware.ISensor s in hw.Sensors)
            {
                if (s.Value == null) continue;
                double v = (double)s.Value;
                if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Temperature)
                {
                    if (v > temp) temp = v;
                }
                else if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Power)
                {
                    if (v > power) power = v;
                }
                else if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Clock ||
                         s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Frequency)
                {
                    if (v > clockMhz) clockMhz = (int)Math.Round(v);
                }
                else if (s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Load)
                {
                    if (v > util) util = (int)Math.Round(v);
                }
                else
                {
                    string n = s.Name ?? "";
                    if (n.IndexOf("Memory Used", StringComparison.OrdinalIgnoreCase) >= 0 && v > memUsedMb) memUsedMb = v;
                    if (n.IndexOf("Memory Total", StringComparison.OrdinalIgnoreCase) >= 0 && v > memTotalMb) memTotalMb = v;
                }
            }
            temp = Math.Round(temp, 1);
            return temp > 0 || util > 0 || memTotalMb > 0;
        }
        catch { return false; }
    }

    public static void Close()
    {
        try
        {
            var computer = _computer as LibreHardwareMonitor.Hardware.Computer;
            if (computer != null) computer.Close();
        }
        catch { }
        _computer = null;
        _cpu = null;
        _gpu = null;
    }
}
