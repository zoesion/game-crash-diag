using System;
using System.Runtime.CompilerServices;

// 通过 PawnIO 的 IntelMSR 模块直接读 CPU 封装能量计数器（MSR 0x611），
// 用两次读数的差值算功耗。单次读取只要几毫秒，不受 CPU 负载影响 ——
// 这是 LHM 的传感器轮询在满载下会卡住时的替代方案。
public static class CpuMsrPower
{
    private static object _msr;                 // LibreHardwareMonitor.PawnIo.IntelMsr
    private static bool _failed;
    private static int _energyUnitExp = -1;     // MSR 0x606 的 ESU
    private static ulong _lastEnergy;
    private static DateTime _lastAt = DateTime.MinValue;
    private static double _lastWatts;
    private static readonly object _lock = new object();

    /// <summary>释放 PawnIO 模块（维护模式用）。</summary>
    public static void Close()
    {
        try
        {
            object msr = _msr;
            _msr = null;
            _failed = false;
            _lastAt = DateTime.MinValue;
            _lastWatts = 0;
            if (msr != null)
            {
                var m = msr.GetType().GetMethod("Close");
                if (m != null) m.Invoke(msr, null);
            }
        }
        catch { }
    }

    public static bool Ready { get { return _msr != null; } }

    /// <summary>初始化：加载 LHM 的程序集与 PawnIO 模块（必须在提权进程里调用）。</summary>
    public static bool Init(string lhmDir)
    {
        if (_msr != null) return true;
        if (_failed) return false;
        try
        {
            if (!string.IsNullOrEmpty(lhmDir))
            {
                string lib = System.IO.Path.Combine(lhmDir, "LibreHardwareMonitorLib.dll");
                if (System.IO.File.Exists(lib))
                {
                    try { System.Reflection.Assembly.LoadFrom(lib); } catch { }
                }
            }
            return InitCore();
        }
        catch { _failed = true; return false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool InitCore()
    {
        try
        {
            var t = Type.GetType("LibreHardwareMonitor.PawnIo.IntelMsr, LibreHardwareMonitorLib");
            if (t == null) { _failed = true; return false; }
            object msr = Activator.CreateInstance(t);
            if (msr == null) { _failed = true; return false; }
            _msr = msr;
            _energyUnitExp = ReadUnitExponent();
            return true;
        }
        catch { _failed = true; return false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ReadUnitExponent()
    {
        try
        {
            ulong v;
            if (ReadMsrRaw(0x606, out v))
                return (int)((v >> 8) & 0x1F);
        }
        catch { }
        return 14;   // 常见的 2^-14 J 单位
    }

    /// <summary>读 MSR 0x610 里的 PL1/PL2（瓦），用于验证功耗墙是否真的写进去了。</summary>
    public static bool ReadPackageLimits(out int pl1W, out int pl2W)
    {
        pl1W = 0; pl2W = 0;
        try
        {
            if (!Ready && !Init(null)) return false;
            ulong v;
            if (!ReadMsrRaw(0x610, out v)) return false;
            int p1 = (int)(v & 0x7FFF);
            int p2 = (int)((v >> 32) & 0x7FFF);
            pl1W = (int)Math.Round(p1 / 8.0);
            pl2W = (int)Math.Round(p2 / 8.0);
            return pl1W > 0 || pl2W > 0;
        }
        catch { return false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ReadMsrRaw(uint index, out ulong value)
    {
        value = 0;
        try
        {
            if (_msr == null) return false;
            var mi = _msr.GetType().GetMethod("ReadMsr", new Type[] { typeof(uint), typeof(ulong).MakeByRefType() });
            if (mi == null) return false;
            object[] args = new object[] { index, null };
            bool ok = (bool)mi.Invoke(_msr, args);
            if (!ok) return false;
            value = (ulong)args[1];
            return true;
        }
        catch { return false; }
    }

    /// <summary>读一次封装功耗（瓦）。两次调用间隔太短会返回上次的值。</summary>
    public static double ReadWatts()
    {
        lock (_lock)
        {
            try
            {
                if (_msr == null) return _lastWatts;
                ulong now;
                if (!ReadMsrRaw(0x611, out now)) return _lastWatts;
                DateTime at = DateTime.Now;
                double watts = _lastWatts;
                if (_lastAt != DateTime.MinValue)
                {
                    double sec = (at - _lastAt).TotalSeconds;
                    if (sec >= 0.2)
                    {
                        ulong delta = now >= _lastEnergy ? now - _lastEnergy : (0u - _lastEnergy) + now;
                        double joules = delta * Math.Pow(2.0, -_energyUnitExp);
                        watts = joules / sec;
                        _lastWatts = watts;
                        _lastAt = at;
                        _lastEnergy = now;
                    }
                }
                else
                {
                    _lastEnergy = now;
                    _lastAt = at;
                }
                if (watts < 0) watts = 0;
                if (watts > 300) watts = 300;
                return Math.Round(watts, 1);
            }
            catch { return _lastWatts; }
        }
    }
}
