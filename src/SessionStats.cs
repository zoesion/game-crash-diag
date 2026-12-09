using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// Builds the "what should I watch out for" part of a report, for normal sessions as much as crashes.
public sealed class SessionStats
{
    // filled in by MainForm while a game is being tracked
    public int Samples;
    public double GpuTempSum, GpuTempMax = double.MinValue, CpuTempSum, CpuTempMax = double.MinValue, CpuTempMin = double.MaxValue;
    public double PowerSum, PowerMax;
    public double CpuPowerSum;              // 用于估算热阻
    public double SysPowerSum;              // 整机功耗估算（CPU+GPU+其它）
    public double ClockSum, ClockMin = double.MaxValue, ClockMax;
    public double UtilSum, UtilMax;
    public double VramMax;
    public double CpuUtilSum, CpuUtilMax;
    public double CpuFreqSum, CpuFreqMin = double.MaxValue, CpuFreqMax;
    public int TempWallSamples, PowerWallSamples, HotCpuSamples, HotCpu90Samples, HotGpuSamples, VramTightSamples;
    public int ActiveCoresMax;

    public void Reset()
    {
        Samples = 0;
        GpuTempSum = CpuTempSum = PowerSum = ClockSum = UtilSum = CpuUtilSum = CpuFreqSum = CpuPowerSum = SysPowerSum = 0;
        GpuTempMax = CpuTempMax = PowerMax = ClockMax = UtilMax = VramMax = CpuUtilMax = CpuFreqMax = 0;
        CpuTempMin = double.MaxValue; ClockMin = double.MaxValue; CpuFreqMin = double.MaxValue;
        TempWallSamples = PowerWallSamples = HotCpuSamples = HotCpu90Samples = HotGpuSamples = VramTightSamples = 0;
        ActiveCoresMax = 0;
    }

    public void Add(double gpuTemp, double power, double clock, double util, double vramMb,
                    double cpuTemp, double cpuUtil, double cpuFreq, int activeCores, ulong throttle, double cpuPower, double sysPower)
    {
        Samples++;
        if (gpuTemp > 0)
        {
            GpuTempSum += gpuTemp;
            if (gpuTemp > GpuTempMax) GpuTempMax = gpuTemp;
            if (gpuTemp >= 85) HotGpuSamples++;
        }
        if (power > 0) { PowerSum += power; if (power > PowerMax) PowerMax = power; }
        if (clock > 0)
        {
            ClockSum += clock;
            if (clock > ClockMax) ClockMax = clock;
            if (clock < ClockMin) ClockMin = clock;
        }
        if (util >= 0) { UtilSum += util; if (util > UtilMax) UtilMax = util; }
        if (vramMb > VramMax) VramMax = vramMb;
        if (vramMb >= 15000) VramTightSamples++;
        if (cpuTemp > 0)
        {
            CpuTempSum += cpuTemp;
            if (cpuTemp > CpuTempMax) CpuTempMax = cpuTemp;
            if (cpuTemp < CpuTempMin) CpuTempMin = cpuTemp;
            if (cpuTemp >= 95) HotCpuSamples++;
            if (cpuTemp >= 90) HotCpu90Samples++;
        }
        if (cpuUtil >= 0) { CpuUtilSum += cpuUtil; if (cpuUtil > CpuUtilMax) CpuUtilMax = cpuUtil; }
        if (cpuFreq > 0)
        {
            CpuFreqSum += cpuFreq;
            if (cpuFreq > CpuFreqMax) CpuFreqMax = cpuFreq;
            if (cpuFreq < CpuFreqMin) CpuFreqMin = cpuFreq;
        }
        if (cpuPower > 0) CpuPowerSum += cpuPower;
        if (sysPower > 0) SysPowerSum += sysPower;
        if (activeCores > ActiveCoresMax) ActiveCoresMax = activeCores;
        // 0x20 SwThermal / 0x40 HwThermal 才是温度墙；0x4 是 SwPowerCap
        if ((throttle & 0x40UL) != 0 || (throttle & 0x20UL) != 0) TempWallSamples++;
        if ((throttle & 0x4UL) != 0) PowerWallSamples++;
    }

    public double GpuTempAvg { get { return Samples > 0 ? GpuTempSum / Samples : 0; } }
    public double CpuTempAvg { get { return Samples > 0 ? CpuTempSum / Samples : 0; } }
    public double PowerAvg { get { return Samples > 0 ? PowerSum / Samples : 0; } }
    public double CpuPowerAvg { get { return Samples > 0 ? CpuPowerSum / Samples : 0; } }
    public double SysPowerAvg { get { return Samples > 0 ? SysPowerSum / Samples : 0; } }

    /// <summary>热阻估算 (平均温度 − 室温) / 平均功耗，室温按 26°C。</summary>
    public double ThermalResistance { get { return CpuPowerAvg > 15 ? (CpuTempAvg - 26.0) / CpuPowerAvg : 0; } }
    public double ClockAvg { get { return Samples > 0 ? ClockSum / Samples : 0; } }
    public double UtilAvg { get { return Samples > 0 ? UtilSum / Samples : 0; } }
    public double CpuUtilAvg { get { return Samples > 0 ? CpuUtilSum / Samples : 0; } }
    public double CpuFreqAvg { get { return Samples > 0 ? CpuFreqSum / Samples : 0; } }

    public string How() { return Samples > 0 ? I18n.L("游戏内采样 " + Samples + " 次（每 0.5 秒）", Samples + " in-game samples (every 0.5 s)") : I18n.L("没有采集到游戏内数据", "No in-game data collected"); }

    /// <summary>Human readable observations, worst first.</summary>
    public List<string> Observations(TimeSpan duration)
    {
        var list = new List<string>();
        if (Samples == 0) { list.Add(I18n.L("本次会话没有采到数据（可能游戏一闪而过）", "No data collected this session (the game may have flashed by)")); return list; }

        double pctHotCpu = HotCpuSamples * 100.0 / Samples;
        double pctHotCpu90 = HotCpu90Samples * 100.0 / Samples;
        double pctHotGpu = HotGpuSamples * 100.0 / Samples;
        double pctTempWall = TempWallSamples * 100.0 / Samples;

        if (pctHotCpu >= 30)
            list.Add(string.Format(I18n.L("CPU 有 {0:0}% 的时间在 95°C 以上（最高 {1:0}°C），长时间高温会触发降频", "CPU above 95°C for {0:0}% of the time (peak {1:0}°C) - sustained heat causes throttling"), pctHotCpu, CpuTempMax));
        else if (pctHotCpu90 >= 40)
            list.Add(string.Format(I18n.L("CPU 有 {0:0}% 的时间在 90°C 以上（最高 {1:0}°C），属于偏高，但还没到降频区", "CPU above 90°C for {0:0}% of the time (peak {1:0}°C) - high, but not yet throttling"), pctHotCpu90, CpuTempMax));
        else if (CpuTempMax >= 95)
            list.Add(string.Format(I18n.L("CPU 最高到过 {0:0}°C，属于该型号的正常上限附近，注意散热", "CPU peaked at {0:0}°C - near the normal limit for this model, keep an eye on cooling"), CpuTempMax));
        if (pctTempWall >= 10)
            list.Add(string.Format(I18n.L("GPU 有 {0:0}% 的时间撞到温度墙而降频（{1} / {2} 次采样），可能出现掉帧", "GPU hit the thermal wall for {0:0}% of the time ({1} / {2} samples) - expect frame drops"), pctTempWall, TempWallSamples, Samples));
        else if (pctHotGpu >= 20)
            list.Add(string.Format(I18n.L("GPU 有 {0:0}% 的时间在 85°C 以上（最高 {1:0}°C）", "GPU above 85°C for {0:0}% of the time (peak {1:0}°C)"), pctHotGpu, GpuTempMax));
        double pctPowerWall = PowerWallSamples * 100.0 / Samples;
        if (pctPowerWall >= 50 && pctTempWall < 20)
            list.Add(string.Format(I18n.L("GPU 有 {0:0}% 的时间受功耗墙限制（{1:0}°C，说明散热没问题，是功耗上限）", "GPU power-capped for {0:0}% of the time ({1:0}°C, so cooling is fine - it is the power limit)"), pctPowerWall, GpuTempMax));
        else if (pctPowerWall >= 50)
            list.Add(string.Format(I18n.L("GPU 有 {0:0}% 的时间受功耗墙限制", "GPU power-capped for {0:0}% of the time"), pctPowerWall));
        if (VramMax >= 15500)
            list.Add(string.Format(I18n.L("显存峰值 {0:N0} MB，非常接近 16 GB 上限，贴图设最高容易爆显存", "VRAM peaked at {0:N0} MB - very close to the 16 GB limit; max textures can overflow it"), VramMax));
        else if (VramTightSamples > Samples * 0.2)
            list.Add(string.Format(I18n.L("显存有 {0:0}% 的时间在 15 GB 以上（峰值 {1:N0} MB）", "VRAM above 15 GB for {0:0}% of the time (peak {1:N0} MB)"), VramTightSamples * 100.0 / Samples, VramMax));

        if (pctHotCpu < 30 && pctHotCpu90 < 40 && pctHotGpu < 20 && VramMax < 15500 && pctTempWall < 10)
            list.Add(I18n.L("温度和显存都在安全范围，没有观察到降频或爆显存", "Temperatures and VRAM are within safe range - no throttling or VRAM overflow observed"));

        if (duration.TotalMinutes < 3)
            list.Add(string.Format(I18n.L("本局时间很短（{0:0} 分钟），统计意义有限", "Very short session ({0:0} min) - statistics are of limited value"), Math.Round(duration.TotalMinutes)));

        return list;
    }

    /// <summary>用本局自己的功耗/温度/频率判断 CPU 散热余量；不依赖具体机型。</summary>
    public string CpuCoolingLine()
    {
        if (Samples == 0 || CpuPowerSum <= 0 || CpuTempSum <= 0) return "";
        double avgT = CpuTempSum / Samples;
        double avgP = CpuPowerSum / Samples;
        double avgF = CpuFreqSum / Samples;
        int pl1 = 55;
        try { pl1 = CpuPower.GamePl1; } catch { }
        if (pl1 <= 0) pl1 = 55;

        bool hot = CpuTempMax >= 95 || HotCpuSamples * 100.0 / Samples >= 5;
        bool atWall = avgP >= pl1 * 0.9;

        if (hot && atWall)
            return string.Format(I18n.L(
                "  CPU 平均 {0:0.0}W（PL1 {1}W）时已达平均 {2:0}°C、最高 {3:0}°C，频率 {4:0} MHz —— 散热余量很小，PL2 只能瞬时；建议清灰、换硅脂或垫高机身后部",
                "  CPU averaged {0:0.0}W (PL1 {1}W) at {2:0}°C mean / {3:0}°C peak, {4:0} MHz - little headroom left and PL2 only bursts; clean the fans, repaste or raise the rear of the chassis"),
                avgP, pl1, avgT, CpuTempMax, avgF);
        if (hot && !atWall)
            return string.Format(I18n.L(
                "  CPU 只跑到平均 {0:0.0}W（设定 PL1 {1}W）温度就到 {2:0}°C / 最高 {3:0}°C —— 散热明显不足，功耗上不去，建议清灰/换硅脂",
                "  CPU reaches {2:0}°C / {3:0}°C peak at only {0:0.0}W average (PL1 {1}W) - cooling is clearly the limit; clean the fans or repaste"),
                avgP, pl1, avgT, CpuTempMax);
        if (avgT >= 85)
            return string.Format(I18n.L(
                "  CPU 平均 {0:0}°C、平均 {1:0.0}W（PL1 {2}W），偏热但仍有余量",
                "  CPU {0:0}°C average at {1:0.0}W (PL1 {2}W) - warm but still has headroom"),
                avgT, avgP, pl1);
        return string.Format(I18n.L(
            "  CPU 平均 {0:0}°C、平均 {1:0.0}W（PL1 {2}W），散热状态良好",
            "  CPU {0:0}°C average at {1:0.0}W (PL1 {2}W) - cooling looks healthy"),
            avgT, avgP, pl1);
    }

    /// <summary>One or two concrete suggestions derived from the observations.</summary>
    public List<string> Advice()
    {
        var list = new List<string>();
        if (Samples == 0) return list;
        double pctHotCpu = HotCpuSamples * 100.0 / Samples;
        double pctHotCpu90 = HotCpu90Samples * 100.0 / Samples;
        if (pctHotCpu >= 30 || pctHotCpu90 >= 40 || CpuTempMax >= 97)
        {
            list.Add(I18n.L("CPU 温度偏高：垫高机身或加散热底座，电源模式改「平衡」，考虑用 ThrottleStop 降压 -100mV", "CPU runs hot: raise the chassis or add a cooling pad, set the power mode to Balanced, consider a -100mV ThrottleStop undervolt"));
        }
        if (TempWallSamples > Samples * 0.1)
        {
            list.Add(I18n.L("GPU 常撞温度墙：清理风扇灰尘，或用 MSI Afterburner 把功耗墙下调 5~10%，换取更稳的频率", "GPU often hits the thermal wall: clean the fans, or lower the power limit 5-10% in MSI Afterburner for steadier clocks"));
        }
        if (PowerWallSamples > Samples * 0.5 && TempWallSamples < Samples * 0.2)
        {
            list.Add(I18n.L("GPU 受功耗墙限制为主（温度不高）：若要更高帧，可在 MSI Center 调高显卡功耗上限或开启 Dynamic Boost", "GPU is mainly power-limited (temps are fine): for more frames raise the GPU power limit in MSI Center or enable Dynamic Boost"));
        }
        if (VramMax >= 15500)
            list.Add(I18n.L("显存接近上限：把材质质量降一档，关闭高分辨率贴图，避免爆显存导致的卡顿或崩溃", "VRAM near the limit: drop texture quality one step and disable high-res textures to avoid stutter or crashes from VRAM overflow"));
        if (ClockMin > 0 && ClockMin < 800 && ClockMax > 1500)
            list.Add(I18n.L("核心频率波动较大（", "Core clock fluctuates a lot (") + (int)ClockMin + " ~ " + (int)ClockMax + " MHz" + I18n.L("），若同时掉帧可尝试锁频", ") - if you also see frame drops, try locking the clock"));
        return list;
    }

    public string Summary()
    {
        var sb = new StringBuilder();
        if (Samples == 0) return I18n.L("  （无数据）\r\n", "  (no data)\r\n");
        sb.AppendLine(string.Format(I18n.L("  采样次数 : {0}", "  Samples  : {0}"), Samples));
        sb.AppendLine(string.Format(I18n.L("  GPU 温度 : 平均 {0:0.0}°C  最高 {1:0.0}°C", "  GPU temp : avg {0:0.0}°C  max {1:0.0}°C"), GpuTempAvg, GpuTempMax));
        sb.AppendLine(string.Format(I18n.L("  GPU 功耗 : 平均 {0:0}W  最高 {1:0}W", "  GPU power: avg {0:0}W  max {1:0}W"), PowerAvg, PowerMax));
        sb.AppendLine(string.Format(I18n.L("  GPU 频率 : 平均 {0:0} MHz  范围 {1:0} ~ {2:0} MHz", "  GPU clock: avg {0:0} MHz  range {1:0} ~ {2:0} MHz"), ClockAvg, ClockMin == double.MaxValue ? 0 : ClockMin, ClockMax));
        sb.AppendLine(string.Format(I18n.L("  GPU 占用 : 平均 {0:0}%  最高 {1:0}%", "  GPU util : avg {0:0}%  max {1:0}%"), UtilAvg, UtilMax));
        sb.AppendLine(string.Format(I18n.L("  显存峰值 : {0:N0} MB", "  VRAM peak: {0:N0} MB"), VramMax));
        sb.AppendLine(string.Format(I18n.L("  CPU 温度 : 平均 {0:0.0}°C  最高 {1:0.0}°C  最低 {2:0.0}°C", "  CPU temp : avg {0:0.0}°C  max {1:0.0}°C  min {2:0.0}°C"), CpuTempAvg, CpuTempMax, CpuTempMin == double.MaxValue ? 0 : CpuTempMin));
        sb.AppendLine(string.Format(I18n.L("  CPU 频率 : 平均 {0:0} MHz  最高 {1:0} MHz", "  CPU clock: avg {0:0} MHz  max {1:0} MHz"), CpuFreqAvg, CpuFreqMax));
        sb.AppendLine(string.Format(I18n.L("  CPU 占用 : 平均 {0:0}%  最高 {1:0}%  活跃核心最多 {2}", "  CPU util : avg {0:0}%  max {1:0}%  peak active cores {2}"), CpuUtilAvg, CpuUtilMax, ActiveCoresMax));
        if (SysPowerAvg > 0)
            sb.AppendLine(string.Format(I18n.L("  整机功耗 : 平均 {0:0}W（CPU+GPU+其它，估算）", "  System power: avg {0:0}W (CPU+GPU+rest, estimated)"), SysPowerAvg));
        if (Samples > 0)
        {
            double pct90 = HotCpu90Samples * 100.0 / Samples;
            double pct95 = HotCpuSamples * 100.0 / Samples;
            sb.AppendLine(string.Format(I18n.L("  CPU 高温 : 90°C 以上 {0:0.0}%（{1}/{2}）  95°C 以上 {3:0.0}%（{4}/{5}）",
                "  CPU hot  : above 90°C {0:0.0}% ({1}/{2})  above 95°C {3:0.0}% ({4}/{5})"),
                pct90, HotCpu90Samples, Samples, pct95, HotCpuSamples, Samples));
        }
        sb.AppendLine(string.Format(I18n.L("  降频情况 : 温度墙 {0} 次  功耗墙 {1} 次", "  Throttle : thermal {0}x  power {1}x"), TempWallSamples, PowerWallSamples));
        return sb.ToString();
    }
}
