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

                        if (provider.IndexOf("nvlddmkm", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (id == 13 || id == 153 || id == 14 || id == 106)
                            {
                                r.GpuFaults++;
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
    public static string GpuFaultReport(int hours)
    {
        var sb = new StringBuilder();
        try
        {
            var byId = new Dictionary<int, int>();
            var recent = new List<string>();
            var q = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='nvlddmkm'] and TimeCreated[@SystemTime>='" +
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
            sb.AppendLine("=== 显卡驱动报错（最近 " + hours + " 小时）===");
            sb.AppendLine();
            sb.AppendLine("  总计: " + total + " 条");
            sb.AppendLine();
            sb.AppendLine("  按类型:");
            int tdr = 0, sm = 0, other = 0;
            foreach (var kv in byId)
            {
                string name = "其他";
                if (kv.Key == 153) { name = "TDR 重置（显卡挂死被重置）"; tdr += kv.Value; }
                else if (kv.Key == 13) { name = "SM 异常（流处理器计算错误）"; sm += kv.Value; }
                else if (kv.Key == 14) { name = "显存/引擎异常"; other += kv.Value; }
                else if (kv.Key == 106) { name = "命令队列异常"; other += kv.Value; }
                sb.AppendLine(string.Format("    id={0,-4} {1,-28} {2} 条", kv.Key, name, kv.Value));
            }
            sb.AppendLine();
            sb.AppendLine("  最近几条:");
            foreach (string line in recent) sb.AppendLine("    " + line);
            sb.AppendLine();

            if (total == 0)
            {
                sb.AppendLine("  结论: 没有检测到显卡报错 ✅");
            }
            else if (tdr >= 3)
            {
                sb.AppendLine("  结论: 出现多次 TDR（显卡挂死重置）");
                sb.AppendLine("    → 先确认没开超频（核心偏移 0、功耗限制 150W）");
                sb.AppendLine("    → 仍出现则换驱动（DDU 后装旧版）");
                sb.AppendLine("    → 还出现则显存/显卡硬件问题，考虑送修");
            }
            else if (total >= 50)
            {
                sb.AppendLine("  结论: 报错较多，建议先关超频、降低功耗限制后复测");
            }
            else
            {
                sb.AppendLine("  结论: 少量报错，可能是一次性事件（切换分辨率/驱动重置等）");
            }
        }
        catch (Exception ex) { sb.AppendLine("读取失败: " + ex.Message); }
        return sb.ToString();
    }
    public string Summary()
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Format("  EC 通信超时 : {0} 次{1}", EcTimeouts,
            LastEc != DateTime.MinValue ? "（最近 " + LastEc.ToString("HH:mm:ss") + "）" : ""));
        sb.AppendLine(string.Format("  临界电量误报: {0} 次{1}", CriticalBattery,
            LastBattery != DateTime.MinValue ? "（最近 " + LastBattery.ToString("HH:mm:ss") + "）" : ""));
        if (LowBattery > 0) sb.AppendLine(string.Format("  低电量事件  : {0} 次", LowBattery));
        if (SleepCount > 0) sb.AppendLine(string.Format("  睡眠/唤醒   : {0} 次", SleepCount));
        if (UnexpectedShutdown > 0) sb.AppendLine(string.Format("  非正常关机  : {0} 次", UnexpectedShutdown));
        if (GpuFaults > 0) sb.AppendLine(string.Format("  显卡报错    : {0} 次（最近 {1}）", GpuFaults, LastGpuFault.ToString("HH:mm:ss")));
        if (!string.IsNullOrEmpty(LastGpuFaultText)) sb.AppendLine("    最近一条: " + LastGpuFaultText);
        if (AcpiOther > 0) sb.AppendLine(string.Format("  其他 ACPI   : {0} 次", AcpiOther));
        return sb.ToString();
    }

    /// <summary>Short human sentence used for the in-window banner.</summary>
    public string WarnText()
    {
        var parts = new List<string>();
        if (EcTimeouts > 0) parts.Add("EC 通信超时 " + EcTimeouts + " 次");
        if (CriticalBattery > 0) parts.Add("临界电量误报 " + CriticalBattery + " 次");
        if (UnexpectedShutdown > 0) parts.Add("非正常关机 " + UnexpectedShutdown + " 次");
        if (GpuFaults >= 50) parts.Add("显卡驱动报错 " + GpuFaults + " 次（可能是 GPU 不稳定）");
        if (parts.Count == 0) return "";
        return string.Join("，", parts.ToArray()) + "（建议做 EC 复位：关机拔电源，长按电源键 30 秒）";
    }
}
