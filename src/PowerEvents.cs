using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Text;

// Collects the power / embedded-controller events that explain "the machine just went to sleep"
// reports: ACPI EC timeouts, critical-battery triggers and sleep transitions.
public sealed class PowerEvents
{
    public int EcTimeouts;
    public int AcpiOther;
    public int CriticalBattery;
    public int LowBattery;
    public int SleepCount;
    public int UnexpectedShutdown;
    public int GpuFaults;                 // nvlddmkm id 13/153: GPU 报错次数
    public DateTime LastGpuFault = DateTime.MinValue;
    public string LastGpuFaultText = "";
    public DateTime LastEc = DateTime.MinValue;
    public DateTime LastBattery = DateTime.MinValue;
    public string LastEcDetail = "";

    public bool HasProblem
    {
        get { return EcTimeouts >= 2 || CriticalBattery >= 1 || UnexpectedShutdown >= 1 || GpuFaults >= 50; }
    }

    public static PowerEvents Collect(DateTime since)
    {
        var r = new PowerEvents();
            DateTime lastGpuBurst = DateTime.MinValue;   // 同一次驱动重置会在几秒内连发多条事件，按 10 秒聚合
        try
        {
            string from = since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            var q = new EventLogQuery("System", PathType.LogName,
                "*[System[TimeCreated[@SystemTime>='" + from + "']]]");
            using (var reader = new EventLogReader(q))
            {
                EventRecord rec;
                int guard = 0;
                while ((rec = reader.ReadEvent()) != null && guard++ < 4000)
                {
                    using (rec)
                    {
                        string provider = rec.ProviderName ?? "";
                        int id = rec.Id;
                        DateTime when = rec.TimeCreated.HasValue ? rec.TimeCreated.Value : DateTime.MinValue;

                        if (provider == "ACPI")
                        {
                            if (id == 13)
                            {
                                r.EcTimeouts++;
                                if (when > r.LastEc)
                                {
                                    r.LastEc = when;
                                    try
                                    {
                                        string msg = rec.FormatDescription() ?? "";
                                        r.LastEcDetail = msg.Length > 160 ? msg.Substring(0, 160) : msg;
                                    }
                                    catch { }
                                }
                            }
                            else r.AcpiOther++;
                            continue;
                        }

                        if (provider.IndexOf(GpuMode.FaultProvider, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (id == 13 || id == 153 || id == 14 || id == 106)
                            {
                                if ((when - lastGpuBurst).TotalSeconds > 10) { r.GpuFaults++; lastGpuBurst = when; }
                                if (when > r.LastGpuFault)
                                {
                                    r.LastGpuFault = when;
                                    try
                                    {
                                        string msg = rec.FormatDescription() ?? "";
                                        r.LastGpuFaultText = msg.Length > 140 ? msg.Substring(0, 140) : msg;
                                    }
                                    catch { }
                                }
                            }
                            continue;
                        }

                        if (provider.IndexOf("Kernel-Power", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (id == 524) { r.CriticalBattery++; if (when > r.LastBattery) r.LastBattery = when; }
                            else if (id == 525) { r.LowBattery++; if (when > r.LastBattery) r.LastBattery = when; }
                            else if (id == 42 || id == 107) r.SleepCount++;
                            else if (id == 41) r.UnexpectedShutdown++;
                        }
                    }
                }
            }
        }
        catch { }
        return r;
    }


    /// <summary>Human readable GPU fault report for the menu: counts by event id plus recent messages.</summary>
    private static int CountGpuFaults(DateTime since)
    {
        try
        {
            var q = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='" + GpuMode.FaultProvider + "'] and TimeCreated[@SystemTime>='" +
                since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + "']]]");
            int n = 0, guard = 0;
            using (var reader = new EventLogReader(q))
            {
                EventRecord rec;
                while ((rec = reader.ReadEvent()) != null && guard++ < 20000)
                {
                    using (rec) n++;
                }
            }
            return n;
        }
        catch { return -1; }
    }

    private static int CountAllGpuFaults()
    {
        try
        {
            var q = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='" + GpuMode.FaultProvider + "']]]");
            int n = 0, guard = 0;
            using (var reader = new EventLogReader(q))
            {
                EventRecord rec;
                while ((rec = reader.ReadEvent()) != null && guard++ < 20000)
                {
                    using (rec) n++;
                }
            }
            return n;
        }
        catch { return -1; }
    }

    public static string GpuFaultReport(int hours)
    {
        var sb = new StringBuilder();
        try
        {
            var byId = new Dictionary<int, int>();
            var recent = new List<string>();
            var q = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='" + GpuMode.FaultProvider + "'] and TimeCreated[@SystemTime>='" +
                DateTime.UtcNow.AddHours(-hours).ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + "']]]");
            using (var reader = new EventLogReader(q))
            {
                EventRecord rec;
                int guard = 0;
                while ((rec = reader.ReadEvent()) != null && guard++ < 20000)
                {
                    using (rec)
                    {
                        if (!byId.ContainsKey(rec.Id)) byId[rec.Id] = 0;
                        byId[rec.Id] = byId[rec.Id] + 1;
                        if (recent.Count < 8)
                        {
                            string msg = "";
                            try
                            {
                                var doc = new System.Xml.XmlDocument();
                                doc.LoadXml(rec.ToXml());
                                var nodes = doc.GetElementsByTagName("Data");
                                if (nodes.Count > 0) msg = nodes[0].InnerText;
                            }
                            catch { }
                            recent.Add(rec.TimeCreated.HasValue ? rec.TimeCreated.Value.ToString("MM-dd HH:mm:ss") + "  id=" + rec.Id + "  " + msg : "id=" + rec.Id);
                        }
                    }
                }
            }

            int total = 0;
            foreach (var kv in byId) total += kv.Value;
            sb.AppendLine(I18n.L("=== 显卡驱动报错（最近 " + hours + " 小时）===", "=== GPU driver errors (last " + hours + " h) ==="));
            sb.AppendLine();
            DateTime boot = DateTime.Now.AddMilliseconds(-(uint)Environment.TickCount);
            int bootCount = CountGpuFaults(boot);
            int allCount = CountAllGpuFaults();
            sb.AppendLine(I18n.L("  统计时间     : ", "  Generated    : ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine(I18n.L("  本次开机以来 : ", "  Since boot   : ") + bootCount + I18n.L(" 条", " events"));
            sb.AppendLine(I18n.L("  最近 24 小时 : ", "  Last 24 h    : ") + total + I18n.L(" 条", " events"));
            sb.AppendLine(I18n.L("  事件日志全部 : ", "  All in log   : ") + allCount + I18n.L(" 条", " events"));
            sb.AppendLine();
            sb.AppendLine(I18n.L("  最近 24 小时按类型:", "  Last 24 h by type:"));
            sb.AppendLine();
            sb.AppendLine(I18n.L("  按类型:", "  By type:"));
            int tdr = 0, sm = 0, other = 0;
            foreach (var kv in byId)
            {
                string name = I18n.L("其他", "other");
                if (kv.Key == 153) { name = I18n.L("TDR 重置（显卡挂死被重置）", "TDR reset (GPU hung and was reset)"); tdr += kv.Value; }
                else if (kv.Key == 13) { name = I18n.L("SM 异常（流处理器计算错误）", "SM error (shader arithmetic error)"); sm += kv.Value; }
                else if (kv.Key == 14) { name = I18n.L("显存/引擎异常", "VRAM / engine error"); other += kv.Value; }
                else if (kv.Key == 106) { name = I18n.L("命令队列异常", "Command queue error"); other += kv.Value; }
                sb.AppendLine(string.Format(I18n.L("    id={0,-4} {1,-28} {2} 条", "    id={0,-4} {1,-28} {2} events"), kv.Key, name, kv.Value));
            }
            sb.AppendLine();
            sb.AppendLine(I18n.L("  最近几条:", "  Most recent:"));
            foreach (string line in recent) sb.AppendLine("    " + line);
            sb.AppendLine();

            if (total == 0)
            {
                sb.AppendLine(I18n.L("  结论: 没有检测到显卡报错 ✅", "  Verdict: no GPU driver errors ✅"));
            }
            else if (tdr >= 3)
            {
                sb.AppendLine(I18n.L("  结论: 出现多次 TDR（显卡挂死重置）", "  Verdict: multiple TDRs (GPU hung and was reset)"));
                sb.AppendLine(I18n.L("    → 先确认没开超频（核心偏移 0、功耗限制 150W）", "    → first make sure no overclock is applied (core offset 0, power limit 150W)"));
                sb.AppendLine(I18n.L("    → 仍出现则换驱动（DDU 后装旧版）", "    → if it continues, change driver (DDU, then install an older version)"));
                sb.AppendLine(I18n.L("    → 还出现则显存/显卡硬件问题，考虑送修", "    → if it still happens, suspect VRAM / GPU hardware and consider RMA"));
            }
            else if (total >= 50)
            {
                sb.AppendLine(I18n.L("  结论: 报错较多，建议先关超频、降低功耗限制后复测", "  Verdict: many errors - turn off overclocking, lower the power limit and retest"));
            }
            else
            {
                sb.AppendLine(I18n.L("  结论: 少量报错，可能是一次性事件（切换分辨率/驱动重置等）", "  Verdict: a few errors, possibly one-off events (resolution switch / driver reset)"));
            }
        }
        catch (Exception ex) { sb.AppendLine(I18n.L("读取失败: ", "Read failed: ") + ex.Message); }
        return sb.ToString();
    }
    public string Summary()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Format(I18n.L("  EC 通信超时 : {0} 次{1}", "  EC timeouts : {0}x{1}"), EcTimeouts,
            LastEc != DateTime.MinValue ? I18n.L("（最近 " + LastEc.ToString("HH:mm:ss") + "）", " (last " + LastEc.ToString("HH:mm:ss") + ")") : ""));
        sb.AppendLine(string.Format(I18n.L("  临界电量误报: {0} 次{1}", "  Battery err : {0}x{1}"), CriticalBattery,
            LastBattery != DateTime.MinValue ? I18n.L("（最近 " + LastBattery.ToString("HH:mm:ss") + "）", " (last " + LastBattery.ToString("HH:mm:ss") + ")") : ""));
        if (LowBattery > 0) sb.AppendLine(string.Format(I18n.L("  低电量事件  : {0} 次", "  Low battery : {0}x"), LowBattery));
        if (SleepCount > 0) sb.AppendLine(string.Format(I18n.L("  睡眠/唤醒   : {0} 次", "  Sleep/wake  : {0}x"), SleepCount));
        if (UnexpectedShutdown > 0) sb.AppendLine(string.Format(I18n.L("  非正常关机  : {0} 次", "  Unclean off : {0}x"), UnexpectedShutdown));
        if (GpuFaults > 0) sb.AppendLine(string.Format(I18n.L("  显卡报错    : {0} 次（最近 {1}）", "  GPU errors  : {0}x (last {1})"), GpuFaults, LastGpuFault.ToString("HH:mm:ss")));
        if (!string.IsNullOrEmpty(LastGpuFaultText)) sb.AppendLine(I18n.L("    最近一条: ", "    Latest: ") + LastGpuFaultText);
        if (AcpiOther > 0) sb.AppendLine(string.Format(I18n.L("  其他 ACPI   : {0} 次", "  Other ACPI  : {0}x"), AcpiOther));
        return sb.ToString();
    }

    /// <summary>Short human sentence used for the in-window banner.</summary>
    public string WarnText()
    {
        var parts = new List<string>();
        if (EcTimeouts > 0) parts.Add(I18n.L("EC 通信超时 " + EcTimeouts + " 次", "EC timeouts " + EcTimeouts + "x"));
        if (CriticalBattery > 0) parts.Add(I18n.L("临界电量误报 " + CriticalBattery + " 次", "battery miscounts " + CriticalBattery + "x"));
        if (UnexpectedShutdown > 0) parts.Add(I18n.L("非正常关机 " + UnexpectedShutdown + " 次", "unclean shutdowns " + UnexpectedShutdown + "x"));
        if (GpuFaults >= 50) parts.Add(I18n.L("显卡驱动报错 " + GpuFaults + " 次（可能是 GPU 不稳定）", "GPU driver errors " + GpuFaults + "x (GPU may be unstable)"));
        if (parts.Count == 0) return "";
        return string.Join(I18n.L("，", ", "), parts.ToArray()) + I18n.L("（建议做 EC 复位：关机拔电源，长按电源键 30 秒）", " (try an EC reset: power off, unplug, hold the power button for 30 s)");
    }
}
