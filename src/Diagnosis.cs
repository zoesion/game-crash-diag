using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// Builds the plain-text diagnosis report shown in the dialog and copied to the clipboard.
public static class Diagnosis
{
    public sealed class Input
    {
        public string GpuName = "";
        public string Driver = "";
        public string CpuName = "";
        public int Cores;
        public int Threads;
        public double RamGb;
        public string OsName = "";
        public Sample Now;
        public double MaxTemp = -1, MinTemp = 999, MaxPower = -1, MinClock = 1e9, MaxClock = -1;
        public int Samples;
        public int PowerCapSamples;
        public List<Marker> Markers = new List<Marker>();
        public string Version = "";
        public double IdleGpuTemp, IdleCpuTemp;
    }

    public static string Build(Input d)
    {
        var sb = new StringBuilder();
        string line = new string('=', 62);
        sb.AppendLine(line);
        sb.AppendLine(I18n.L(" 游戏崩溃诊断器 · 诊断报告", " Game Crash Diagnoser · Diagnostic report"));
        sb.AppendLine(I18n.L(" 生成时间: ", " Generated: ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine(line);
        sb.AppendLine();

        sb.AppendLine(I18n.L("【硬件 / 驱动】", "[Hardware / Driver]"));
        sb.AppendLine(I18n.L(" 显卡    : ", " GPU     : ") + Value(d.GpuName));
        sb.AppendLine(I18n.L(" 驱动    : ", " Driver  : ") + Value(d.Driver));
        sb.AppendLine(I18n.L(" 处理器  : ", " CPU     : ") + Value(d.CpuName));
        sb.AppendLine(string.Format(I18n.L(" 核心    : {0} 核 / {1} 线程", " Cores   : {0} cores / {1} threads"), d.Cores, d.Threads));
        sb.AppendLine(I18n.L(" 内存    : ", " RAM     : ") + (d.RamGb > 0 ? d.RamGb.ToString("0") + " GB" : "?"));
        sb.AppendLine(I18n.L(" 系统    : ", " OS      : ") + Value(d.OsName));
        sb.AppendLine(I18n.L(" 程序    : ", " App     : ") + d.Version);
        sb.AppendLine();

        sb.AppendLine(I18n.L("【当前状态】", "[Current state]"));
        sb.AppendLine(string.Format(I18n.L(" GPU : {0}°C  {1}W  {2}MHz  占用 {3}% {4}", " GPU : {0}°C  {1}W  {2}MHz  util {3}% {4}"),
            d.Now.GpuTemp.ToString("0.0"), d.Now.GpuPower.ToString("0"), d.Now.ClockSm, d.Now.UtilGpu, Throttle(d.Now.Throttle)));
        sb.AppendLine(string.Format(I18n.L(" CPU : {0}°C  {1}MHz  占用 {2}%  活跃 {3}/{4}", " CPU : {0}°C  {1}MHz  util {2}%  active {3}/{4}"),
            d.Now.CpuTemp > 0 ? d.Now.CpuTemp.ToString("0.0") : "--",
            d.Now.CpuMhz, d.Now.CpuLoad, d.Now.ActiveCores, d.Now.TotalCores));
        sb.AppendLine(string.Format(I18n.L(" 内存: {0}%   显存 {1:N0}/{2:N0} MB", " RAM : {0}%   VRAM {1:N0}/{2:N0} MB"), (int)d.Now.RamPct, d.Now.MemUsedMb, d.Now.MemTotalMb));
        sb.AppendLine();

        sb.AppendLine(I18n.L("【本次记录统计】", "[Session statistics]"));
        if (d.Samples > 0 && d.MaxTemp > 0)
            sb.AppendLine(string.Format(I18n.L(" 采样 {0:N0} 条   最高温度 {1:0.0}°C   最低温度 {2:0.0}°C   最高功耗 {3:0}W",
                " Samples {0:N0}   max temp {1:0.0}°C   min temp {2:0.0}°C   max power {3:0}W"),
                d.Samples, d.MaxTemp, d.MinTemp, d.MaxPower));
        else
            sb.AppendLine(I18n.L(" 采样 0 条（刚启动，还没有统计数据）", " 0 samples (just started, no statistics yet)"));
        if (d.MaxClock > 0)
            sb.AppendLine(string.Format(I18n.L(" 核心频率 {0:N0} ~ {1:N0} MHz   撞功耗墙 {2:0.#}% 的采样",
                " Core clock {0:N0} ~ {1:N0} MHz   {2:0.#}% of samples at power cap"),
                d.MinClock, d.MaxClock, d.Samples > 0 ? d.PowerCapSamples * 100.0 / d.Samples : 0));
        sb.AppendLine();

        if (d.IdleGpuTemp > 0 && d.Now.GpuTemp > 0)
        {
            sb.AppendLine(I18n.L("【温度基线】", "[Temperature baseline]"));
            sb.AppendLine(string.Format(I18n.L(" 空闲 GPU {0:0.0}°C   CPU {1:0.0}°C   （当前 {2:0.0}°C / {3:0.0}°C）",
                " Idle GPU {0:0.0}°C   CPU {1:0.0}°C   (now {2:0.0}°C / {3:0.0}°C)"),
                d.IdleGpuTemp, d.IdleCpuTemp, d.Now.GpuTemp, d.Now.CpuTemp));
            sb.AppendLine();
        }

        sb.AppendLine(I18n.L("【崩溃历史】", "[Crash history]"));
        DateTime cut = DateTime.Now.AddDays(-7);
        int crashCount = 0, downCount = 0;
        foreach (var m in d.Markers)
        {
            if (m.Time < cut) continue;
            if (m.Kind == "crash") crashCount++;
            else if (m.Kind == "down") downCount++;
        }
        sb.AppendLine(string.Format(I18n.L(" 最近 7 天: 崩溃 {0} 次，死机/断电 {1} 次", " Last 7 days: {0} crashes, {1} hang / power loss"), crashCount, downCount));
        int shown = 0;
        for (int i = d.Markers.Count - 1; i >= 0 && shown < 6; i--)
        {
            var m = d.Markers[i];
            if (m.Time < cut) continue;
            if (m.Kind == "start" || m.Kind == "end" || m.Kind == "config") continue;
            sb.AppendLine(string.Format("   · {0}  {1}", m.Time.ToString("MM-dd HH:mm"),
                m.Kind == "crash" ? I18n.L("游戏崩溃", "Game crash") : (m.Kind == "down" ? I18n.L("死机 / 断电", "Hang / power loss") : I18n.L("监控中断", "Monitoring interrupted"))));
            shown++;
        }
        if (shown == 0) sb.AppendLine(I18n.L("   · 没有记录到崩溃", "   · no crashes recorded"));
        sb.AppendLine();

        sb.AppendLine(I18n.L("【建议】", "[Advice]"));
        foreach (string tip in Advice(d))
            sb.AppendLine(" · " + tip);
        return sb.ToString();
    }

    private static IEnumerable<string> Advice(Input d)
    {
        bool any = false;
        if (d.MaxTemp >= 85)
        {
            any = true;
            yield return string.Format(I18n.L("GPU 最高 {0:0}°C 已接近上限，先查散热（风扇曲线、积灰、硅脂）", "GPU peaked at {0:0}°C, close to the limit - check cooling first (fan curve, dust, thermal paste)"), d.MaxTemp);
        }
        if (d.Samples > 0 && d.PowerCapSamples * 100.0 / d.Samples > 30)
        {
            any = true;
            yield return I18n.L("超过三成采样撞到功耗墙，游戏时会降频；笔记本属正常，可考虑限制帧率", "Over 30% of samples hit the power cap, so the GPU throttles in game; normal on laptops - consider capping the frame rate");
        }
        if (d.MaxClock > 0 && d.MaxClock < 1500)
        {
            any = true;
            yield return I18n.L("核心频率上不去 1500MHz，检查是否被功耗墙或电源模式限制", "Core clock stays below 1500MHz - check whether a power cap or the power plan is limiting it");
        }
        if (!any)
            yield return I18n.L("当前数据未发现异常；如果仍然崩溃，请在崩溃后立刻生成一次报告", "No anomalies in the current data; if it still crashes, generate a report right after the crash");
        yield return I18n.L("崩溃判定依据：崩溃转储 / 应用错误事件 1000 / 显卡驱动错误事件", "Crash criteria: crash dump / Application error event 1000 / GPU driver error event");
    }

    private static string Value(string s) { return string.IsNullOrEmpty(s) ? "?" : s; }

    private static string Throttle(ulong mask)
    {
        if ((mask & 0x20UL) != 0 || (mask & 0x40UL) != 0) return I18n.L("降频 温度墙", "throttle: thermal");
        if ((mask & 0x4UL) != 0) return I18n.L("降频 功耗墙", "throttle: power");
        if ((mask & 0x8UL) != 0 || (mask & 0x80UL) != 0) return I18n.L("降频 硬件", "throttle: hardware");
        return I18n.L("降频 正常", "throttle: none");
    }
}
