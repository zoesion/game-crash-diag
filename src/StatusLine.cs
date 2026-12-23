using System;
using System.Globalization;
using System.Text;

// One line of machine readable status, meant for the vision pipeline to poll:
//   GameCrashDiag7.exe -Status
// The pipeline can stop when gpu_faults_30m > 0 or when power_limit is not the
// expected 150 W (i.e. some tool raised the power budget again).
public static class StatusLine
{
    public static string Build()
    {
        var sb = new StringBuilder();
        sb.Append("{");
        sb.Append("\"schema\":1,");          // 字段结构版本，改名属于破坏性变更
        sb.Append("\"api\":\"1.0\",");

        // GPU：优先读隔离子进程写出的采样文件，这样 -Status 这个短命进程根本不用加载 nvml.dll，
        // 也就不会因为驱动状态而崩（历史上这里崩过 15 次）。
        if (GpuMode.Kind == "unknown") { try { GpuMode.Detect(); } catch { } }
        string gpuName = "";
        double gpuTemp = 0, gpuPower = 0, gpuUtil = 0, vramUsed = 0, vramTotal = 0, powerLimit = 0;
        int gpuClk = 0;
        bool gotGpu = false;
        string sampleSource = "recovering";
        try
        {
            // NVIDIA 读隔离子进程的 nvml-sample；核显模式读提权助手写的 gpu-lhm-sample
            string sampleFile = GpuMode.IsIGpu ? "gpu-lhm-sample.txt" : "nvml-sample.txt";
            string samplePath = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath),
                "data", sampleFile);
            double t, p, mu, mt, pl;
            int csm, cmem, ug, um;
            string ps, name;
            ulong th;
            if (NvmlServer.TryRead(samplePath, 5.0, out t, out p, out csm, out cmem, out ug, out um,
                                   out mu, out mt, out ps, out th, out pl, out name))
            {
                gpuName = name;
                gpuTemp = t; gpuPower = p; gpuUtil = ug; vramUsed = mu; vramTotal = mt;
                gpuClk = csm;
                powerLimit = pl;
                sampleSource = GpuMode.IsIGpu ? "igpu" : "isolated";
                gotGpu = true;
            }
        }
        catch { }

        if (!gotGpu && !GpuMode.IsIGpu)
        {
            try
            {
                if (Nvml.Init())
                {
                    gpuName = Nvml.DeviceName;
                    double t, p, mu, mt;
                    int csm, cmem, ug, um;
                    string ps;
                    ulong th;
                    if (Nvml.Read(out t, out p, out csm, out cmem, out ug, out um, out mu, out mt, out ps, out th))
                    {
                        gpuTemp = t; gpuPower = p; gpuUtil = ug; vramUsed = mu; vramTotal = mt;
                        gpuClk = csm;
                        sampleSource = "fallback";
                    }
                    powerLimit = Nvml.PowerLimitW;
                }
            }
            catch { }
        }

        if (powerLimit <= 0 && !GpuMode.IsIGpu) powerLimit = NvidiaSmiPowerLimit();

        sb.Append("\"sample_source\":\"" + sampleSource + "\",");
        sb.Append("\"gpu_mode\":\"" + (GpuMode.Kind ?? "unknown") + "\",");
        // 当前对局状态（由主程序写进 data\ui-state.txt）
        string curGame = "";
        string curMinutes = "0";
        bool recording = false;
        bool inSession = false;
        try
        {
            string statePath = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath), "data", "ui-state.txt");
            if (System.IO.File.Exists(statePath))
            {
                foreach (string line in System.IO.File.ReadAllLines(statePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq);
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "game") curGame = v;
                    else if (k == "minutes") curMinutes = v;
                    else if (k == "recording") recording = (v == "1");
                    else if (k == "session") inSession = (v == "1");
                }
            }
        }
        catch { }
        // CPU 温度来源：cpu-sample 新鲜 → DTS；否则 ACPI（精度差，可能被封顶）
        string cpuTempSource = "ACPI";
        double cpuPowerW = 0;
        try
        {
            string cpuSample = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath), "data", "cpu-sample.txt");
            if (System.IO.File.Exists(cpuSample) &&
                (DateTime.Now - System.IO.File.GetLastWriteTime(cpuSample)).TotalSeconds <= 20)
            {
                try
                {
                    string[] f = System.IO.File.ReadAllText(cpuSample).Trim().Split('|');
                    double tval, pw;
                    if (f.Length >= 2 && double.TryParse(f[1], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out tval) && tval > 0)
                        cpuTempSource = "DTS";
                    if (f.Length >= 4 && double.TryParse(f[3], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out pw)) cpuPowerW = pw;
                }
                catch { }
            }
        }
        catch { }
        sb.Append("\"cpu_temp_source\":\"" + cpuTempSource + "\",");
        sb.Append("\"cpu_power_w\":" + Num(cpuPowerW) + ",");
        // 整机功耗 = CPU 封装 + GPU + 其它（屏幕/内存/硬盘/风扇，默认 20W，可在 data\power.ini 改）
        double overhead = 20;
        try
        {
            string ini = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath), "data", "power.ini");
            if (System.IO.File.Exists(ini))
                foreach (string line in System.IO.File.ReadAllLines(ini))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    if (line.Substring(0, eq).Trim().ToLowerInvariant() == "overhead_w")
                    {
                        double v;
                        if (double.TryParse(line.Substring(eq + 1).Trim(), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0 && v < 100) overhead = v;
                    }
                }
        }
        catch { }
        // 有电池放电实测就用实测；否则用自动校准的 overhead；再否则用默认值
        double discharge = 0;
        try { discharge = PowerSense.DischargeW; } catch { }
        if (discharge > 0 && discharge > (cpuPowerW + (gpuPower > 0 ? gpuPower : 0)) + 3)
        {
            sb.Append("\"sys_power_w\":" + Num(discharge) + ",");
            sb.Append("\"sys_power_est\":false,");
            sb.Append("\"sys_power_source\":\"measured\",");
        }
        else
        {
            double cal = 0;
            try { if (PowerCalibration.Ready) cal = PowerCalibration.Overhead; } catch { }
            double rest = cal > 0 ? cal : overhead;
            double charge = 0;
            try { charge = PowerSense.ChargeW; } catch { }
            double sysPower = (cpuPowerW > 0 ? cpuPowerW : 0) + (gpuPower > 0 ? gpuPower : 0);
            if (sysPower > 0) sysPower += rest + charge;
            sb.Append("\"sys_power_w\":" + Num(sysPower) + ",");
            sb.Append("\"sys_power_est\":true,");
            sb.Append("\"sys_power_source\":\"" + (cal > 0 ? "calibrated" : "estimate") + "\",");
            sb.Append("\"sys_power_charge_w\":" + Num(charge) + ",");
            sb.Append("\"sys_power_cal_samples\":" + PowerCalibration.Samples + ",");
            sb.Append("\"sys_power_cal_ready\":" + (PowerCalibration.Ready ? "true" : "false") + ",");
        }
        sb.Append("\"pawnio\":\"" + (CpuSensors.IsPawnIoPresent() ? "present" : "missing") + "\",");
        sb.Append("\"game\":\"" + Escape(curGame) + "\",");
        sb.Append("\"session_minutes\":" + curMinutes + ",");
        sb.Append("\"in_session\":" + (inSession ? "true" : "false") + ",");
        sb.Append("\"recording\":" + (recording ? "true" : "false") + ",");
        sb.Append("\"gpu_name\":\"" + Escape(gpuName) + "\",");
        sb.Append("\"gpu_temp_c\":" + Num(gpuTemp) + ",");
        sb.Append("\"gpu_power_w\":" + Num(gpuPower) + ",");
        sb.Append("\"gpu_util_pct\":" + Num(gpuUtil) + ",");
        sb.Append("\"gpu_clock_mhz\":" + gpuClk + ",");
        sb.Append("\"vram_used_mb\":" + Num(vramUsed) + ",");
        sb.Append("\"vram_total_mb\":" + Num(vramTotal) + ",");
        sb.Append("\"power_limit_w\":" + Num(powerLimit) + ",");

        // CPU / RAM
        double cpuTemp = 0, cpuUtil = 0, ramPct = 0;
        int cpuMhz = 0;
        try
        {
            var cpu = new CpuSampler();
            cpu.Prime();
            System.Threading.Thread.Sleep(120);
            int mhz, load, active, total;
            cpu.Read(out mhz, out load, out active, out total, out ramPct);
            cpuMhz = mhz; cpuUtil = load;
        }
        catch { }
        // 优先用提权助手写的 DTS 真实值（和主界面、报告保持一致）
        bool gotDts = false;
        try
        {
            string sample = System.IO.Path.Combine(
                System.IO.Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath), "data", "cpu-sample.txt");
            if (System.IO.File.Exists(sample) &&
                (DateTime.Now - System.IO.File.GetLastWriteTime(sample)).TotalSeconds <= 20)
            {
                string[] parts = System.IO.File.ReadAllText(sample, System.Text.Encoding.UTF8).Trim().Split('|');
                if (parts.Length >= 3)
                {
                    double pkg, core;
                    if (double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out pkg) &&
                        double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out core))
                    {
                        double best2 = Math.Max(pkg, core);
                        if (best2 > 0) { cpuTemp = Math.Round(best2, 1); gotDts = true; }
                    }
                }
            }
        }
        catch { }
        if (!gotDts)
        {
            try
            {
                var m = new System.Management.ManagementObjectSearcher("SELECT HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
                double best = 0;
                foreach (System.Management.ManagementObject mo in m.Get())
                {
                    object v = mo["HighPrecisionTemperature"];
                    if (v == null) continue;
                    double raw = Convert.ToDouble(v);
                    if (raw <= 2732) continue;
                    double c = raw / 10.0 - 273.15;
                    if (c > best) best = c;
                }
                cpuTemp = Math.Round(best, 1);
            }
            catch { }
        }

        sb.Append("\"cpu_temp_c\":" + Num(cpuTemp) + ",");
        sb.Append("\"cpu_mhz\":" + cpuMhz.ToString(CultureInfo.InvariantCulture) + ",");
        sb.Append("\"cpu_util_pct\":" + Num(cpuUtil) + ",");
        sb.Append("\"ram_used_pct\":" + Num(ramPct) + ",");

        // GPU driver faults and power events in the last 30 minutes
        try
        {
            PowerEvents pe = PowerEvents.Collect(DateTime.Now.AddMinutes(-30));
            sb.Append("\"gpu_faults_30m\":" + pe.GpuFaults + ",");
            sb.Append("\"ec_timeouts_30m\":" + pe.EcTimeouts + ",");
            sb.Append("\"critical_battery_30m\":" + pe.CriticalBattery + ",");
            sb.Append("\"unclean_shutdown_30m\":" + pe.UnexpectedShutdown + ",");
        }
        catch
        {
            sb.Append("\"gpu_faults_30m\":-1,");
            sb.Append("\"ec_timeouts_30m\":-1,");
            sb.Append("\"critical_battery_30m\":-1,");
            sb.Append("\"unclean_shutdown_30m\":-1,");
        }

        // helpers
        bool ts = false;
        try { ts = System.Diagnostics.Process.GetProcessesByName("ThrottleStop").Length > 0; } catch { }
        sb.Append("\"throttlestop\":" + (ts ? "true" : "false") + ",");

        bool ac = false;
        double battV = 0;
        try
        {
            var bs = new System.Management.ManagementObjectSearcher("root\\wmi", "SELECT Voltage,PowerOnline FROM BatteryStatus");
            foreach (System.Management.ManagementObject mo in bs.Get())
            {
                ac = Convert.ToBoolean(mo["PowerOnline"]);
                battV = Math.Round(Convert.ToDouble(mo["Voltage"]) / 1000.0, 2);
            }
        }
        catch { }
        sb.Append("\"ac_online\":" + (ac ? "true" : "false") + ",");
        sb.Append("\"battery_v\":" + Num(battV) + ",");
        sb.Append("\"monitor_running\":" +
                  (System.Diagnostics.Process.GetProcessesByName("GameCrashDiag7").Length > 0 ? "true" : "false") + ",");
        sb.Append("\"time\":\"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\"");
        sb.Append("}");
        return sb.ToString();
    }


    /// <summary>NVML does not report the power limit on every laptop GPU, so fall back to nvidia-smi.</summary>
    private static double NvidiaSmiPowerLimit()
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("nvidia-smi.exe", "-q -d POWER");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                string output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);
                int idx = output.IndexOf("Current Power Limit");
                if (idx < 0) return 0;
                int colon = output.IndexOf(':', idx);
                if (colon < 0) return 0;
                int end = output.IndexOf('W', colon);
                if (end < 0) return 0;
                string num = output.Substring(colon + 1, end - colon - 1).Trim();
                double v;
                if (double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            }
        }
        catch { }
        return 0;
    }
    private static string Num(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
        return Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);
    }

    private static string Escape(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
