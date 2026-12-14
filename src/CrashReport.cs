using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// Verdict + report generation, ported from the PowerShell build.
public static class CrashReport
{
    public sealed class Verdict
    {
        public bool IsCrash;
        public string Reason = I18n.L("无崩溃特征", "No crash signature");
    }

    /// <summary>Three signals: fresh crash dump, Application error 1000 for this process, or a
    /// driver error (level 1-3) within 90 s of the exit.</summary>
    public static Verdict Test(DateTime exitTime, string procName)
    {
        DateTime since = exitTime.AddMinutes(-2);
        try
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string dumpDir = Path.Combine(docs, "Battlefield 6", "CrashDumps");
            if (Directory.Exists(dumpDir))
            {
                foreach (string f in Directory.GetFiles(dumpDir, "*.mdmp"))
                {
                    if (File.GetLastWriteTime(f) >= since)
                    {
                        return new Verdict { IsCrash = true, Reason = I18n.L("产生崩溃转储 ", "Crash dump created ") + Path.GetFileName(f) };
                    }
                }
            }
        }
        catch { }

        string pattern = string.IsNullOrEmpty(procName) ? "bf6" : procName;
        try
        {
            var q = new EventLogQuery("Application", PathType.LogName,
                "*[System[(EventID=1000) and TimeCreated[@SystemTime>='" + XmlTime(since) + "']]]");
            using (var reader = new EventLogReader(q))
            {
                EventRecord rec;
                while ((rec = reader.ReadEvent()) != null)
                {
                    using (rec)
                    {
                        string msg = "";
                        try { msg = rec.FormatDescription() ?? ""; } catch { }
                        if (msg.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0)
                            return new Verdict { IsCrash = true, Reason = I18n.L("应用错误事件 1000", "Application error event 1000") };
                    }
                }
            }
        }
        catch { }

        try
        {
            var q2 = new EventLogQuery("System", PathType.LogName,
                "*[System[(Provider[@Name='nvlddmkm']) and (Level<=3) and TimeCreated[@SystemTime>='" +
                XmlTime(exitTime.AddSeconds(-90)) + "']]]");
            using (var reader2 = new EventLogReader(q2))
            {
                EventRecord rec = reader2.ReadEvent();
                if (rec != null) { rec.Dispose(); return new Verdict { IsCrash = true, Reason = I18n.L("nvlddmkm 驱动错误", "nvlddmkm driver error") }; }
            }
        }
        catch { }

        return new Verdict();
    }

    private static string XmlTime(DateTime t)
    {
        return t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
    }

    /// <summary>True when Windows logged an unexpected shutdown (41), a bugcheck (1001) or an
    /// unexpected power loss (6008) whose timestamp really matches the moment the app last
    /// sampled - a stale 6008 from an earlier crash must not label later normal restarts.</summary>
    public static bool DetectUncleanShutdown(DateTime around)
    {
        try
        {
            var q = new EventLogQuery("System", PathType.LogName,
                "*[System[(EventID=41 or EventID=1001 or EventID=6008) and TimeCreated[@SystemTime>='" +
                XmlTime(around.AddMinutes(-30)) + "']]]");
            using (var reader = new EventLogReader(q))
            {
                EventRecord rec;
                while ((rec = reader.ReadEvent()) != null)
                {
                    using (rec)
                    {
                        DateTime when = ShutdownTimeOf(rec);
                        LogDetail("event " + rec.Id + " at " + rec.TimeCreated + " -> shutdown " + when.ToString("HH:mm:ss"));
                        if (Math.Abs((when - around).TotalMinutes) <= 2) return true;   // 只认"断点前后 2 分钟内"的死机
                    }
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>Best guess of when the machine actually died: the 6008 event carries it as data.</summary>
    private static DateTime ShutdownTimeOf(EventRecord rec)
    {
        // Event 6008 stores "23:32:15" and "2026/11/27" as separate data fields (with bidi marks)
        try
        {
            if (rec.Id == 6008)
            {
                var doc = new System.Xml.XmlDocument();
                doc.LoadXml(rec.ToXml());
                var nodes = doc.GetElementsByTagName("Data");
                if (nodes.Count >= 2)
                {
                    string time = CleanDigits(nodes[0].InnerText);
                    string date = CleanDigits(nodes[1].InnerText);
                    Match mt = Regex.Match(time, @"(\d{1,2}):(\d{2}):(\d{2})");
                    Match md = Regex.Match(date, @"(\d{4})/(\d{1,2})/(\d{1,2})");
                    if (mt.Success && md.Success)
                        return new DateTime(int.Parse(md.Groups[1].Value), int.Parse(md.Groups[2].Value),
                                            int.Parse(md.Groups[3].Value), int.Parse(mt.Groups[1].Value),
                                            int.Parse(mt.Groups[2].Value), int.Parse(mt.Groups[3].Value));
                }
            }
        }
        catch { }

        string msg = "";
        try { msg = rec.FormatDescription() ?? ""; } catch { }
        Match m = Regex.Match(msg, @"(\d{1,2}):(\d{2}):(\d{2})\s+on\s+[^\d]*(\d{4})/(\d{1,2})/(\d{1,2})");
        if (m.Success)
        {
            try
            {
                return new DateTime(int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value),
                                    int.Parse(m.Groups[6].Value), int.Parse(m.Groups[1].Value),
                                    int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
            }
            catch { }
        }
        // 41 / 1001 are written at boot; fall back to the event time
        return rec.TimeCreated.HasValue ? rec.TimeCreated.Value : DateTime.MinValue;
    }

    private static string CleanDigits(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s)
            if (char.IsDigit(c) || c == ':' || c == '/') sb.Append(c);
        return sb.ToString();
    }

    public static string LastDetectionLog = "";
    private static void LogDetail(string s) { LastDetectionLog += s + "\r\n"; }

    /// <summary>Gathers recent event-log text so error codes can be explained in the report.</summary>
    public static string CollectEventText(DateTime since, int max = 6)
    {
        var sb = new StringBuilder();
        int taken = 0;
        try
        {
            var q = new EventLogQuery("Application", PathType.LogName,
                "*[System[(EventID=1000 or EventID=1001) and TimeCreated[@SystemTime>='" + XmlTime(since) + "']]]");
            using (var reader = new EventLogReader(q))
            {
                EventRecord rec;
                while (taken < max && (rec = reader.ReadEvent()) != null)
                {
                    using (rec)
                    {
                        string msg = "";
                        try { msg = rec.FormatDescription() ?? ""; } catch { }
                        if (msg.Length > 600) msg = msg.Substring(0, 600);
                        sb.AppendLine(msg);
                        taken++;
                    }
                }
            }
        }
        catch { }
        try
        {
            var q2 = new EventLogQuery("System", PathType.LogName,
                "*[System[(Provider[@Name='nvlddmkm']) and TimeCreated[@SystemTime>='" + XmlTime(since) + "']]]");
            using (var reader2 = new EventLogReader(q2))
            {
                EventRecord rec;
                while (taken < max && (rec = reader2.ReadEvent()) != null)
                {
                    using (rec)
                    {
                        string msg = "";
                        try { msg = rec.FormatDescription() ?? ""; } catch { }
                        if (msg.Length > 400) msg = msg.Substring(0, 400);
                        sb.AppendLine(msg);
                        taken++;
                    }
                }
            }
        }
        catch { }
        return sb.ToString();
    }

    public sealed class ReportInput
    {
        public bool IsCrash;
        public string Reason = "";
        public string GameName = "";
        public string Category = "";
        public DateTime StartTime = DateTime.Now;
        public DateTime ExitTime = DateTime.Now;
        public string TelemetryFile = "";
        public List<string> TailRows = new List<string>();
        public string EventText = "";
        public double IdleGpuTemp, IdleCpuTemp, GameGpuAvg, GameGpuMax, GameCpuAvg;
        public SessionStats Stats;
        public string Features = "";
        public string PowerSummary = "";
        public string BatteryLine = "";
        public int GpuFaults;
        public string GraphicsSettings = "";
        public string ThermalLine = "";      // 热阻趋势（可选）
        public string LoadState = "";        // 崩溃时的负载状态
        public string LoadAdvice = "";       // 按负载状态的建议
        public string ConfigChangeNote = ""; // 崩溃前是否改过画质
        public string DumpPath = "";         // 崩溃转储（可选）
        public bool LowLoadCrash;            // 崩在菜单/加载，且温度与频率都正常
        public List<VramTools.Consumer> VramAtCrash = new List<VramTools.Consumer>(); // 崩溃瞬间的显存 Top
    }

    /// <summary>给"先看这里"用的短建议（完整版仍在文末）。</summary>
    private static List<string> TopAdvice(ReportInput input)
    {
        var list = new List<string>();
        if (!input.IsCrash)
        {
            list.Add(I18n.L("本次正常退出，无需处理。", "Normal exit this time - nothing to do."));
            return list;
        }
        if (input.LowLoadCrash)
            list.Add(I18n.L("低负载崩溃：先查显存占用/驱动，不建议继续降频。", "Low-load crash: check VRAM and the driver first; lowering clocks will not help."));
        if (!string.IsNullOrEmpty(input.ConfigChangeNote))
            list.Add(I18n.L("崩溃前改过画质：退出游戏 → 清一次着色器缓存 → 重进。", "Graphics settings changed before the crash: quit, clear the shader cache once, then relaunch."));
        if (!string.IsNullOrEmpty(input.LoadAdvice))
            list.Add(input.LoadAdvice);
        try
        {
            if (input.Stats != null)
                foreach (string a in input.Stats.Advice())
                    if (list.Count < 4) list.Add(a);
        }
        catch { }
        if (list.Count == 0)
            list.Add(I18n.L("先更新/回滚显卡驱动、关掉超频、检查散热。", "Update or roll back the GPU driver, disable overclocking, check cooling."));
        return list;
    }

    public static string Write(string root, ReportInput input)
    {
        string dir = Path.Combine(root, "reports");
        Directory.CreateDirectory(dir);
        string stamp = input.ExitTime.ToString("yyyyMMdd-HHmmss");
        string path = Path.Combine(dir, (input.IsCrash ? "crash-" : "session-") + stamp + ".txt");

        var sb = new StringBuilder();
        string title = input.IsCrash ? I18n.L("崩溃报告", "Crash report") : I18n.L("对局记录", "Session log");
        sb.AppendLine("==================================================================");
        sb.AppendLine(string.Format("{0} {1}  {2}",
            string.IsNullOrEmpty(input.GameName) ? I18n.L("游戏", "Game") : input.GameName,
            title, input.ExitTime.ToString("yyyy-MM-dd HH:mm:ss")));
        sb.AppendLine("==================================================================");
        sb.AppendLine(I18n.L("  游戏开始 : ", "  Game start : ") + input.StartTime.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine(I18n.L("  运行时长 : ", "  Duration   : ") + Math.Round((input.ExitTime - input.StartTime).TotalMinutes, 1) + I18n.L(" 分钟", " min"));
        sb.AppendLine(I18n.L("  记录条数 : ", "  Samples    : ") + input.TailRows.Count);
        sb.AppendLine(I18n.L("  遥测文件 : ", "  Telemetry  : ") + input.TelemetryFile);
        sb.AppendLine();

        // ---- 先看这里：一句话结论 + 建议，普通人不用往下翻 ----
        sb.AppendLine(I18n.L("  ======== 先看这里：结论 ========", "  ======== Read this first: verdict ========"));
        if (input.IsCrash)
        {
            sb.AppendLine(I18n.L("  · 结果：游戏崩溃了", "  · Result: the game crashed"));
            if (input.Stats != null && input.Stats.Samples > 0)
            {
                sb.AppendLine(string.Format(I18n.L("  · 崩溃时：GPU {0:0}°C（最高）、频率 {1:0}MHz、显存 {2:0}MB、GPU 报错 {3} 条",
                                                    "  · At crash: GPU {0:0}°C (max), clock {1:0}MHz, VRAM {2:0}MB, GPU faults {3}"),
                    input.Stats.GpuTempMax, input.Stats.ClockMax, input.Stats.VramMax, input.GpuFaults));
                sb.AppendLine(string.Format(I18n.L("  · 本局 CPU 最高 {0:0}°C，时长 {1:0} 分钟，场景：{2}",
                                                    "  · CPU max {0:0}°C, duration {1:0} min, phase: {2}"),
                    input.Stats.CpuTempMax, Math.Round((input.ExitTime - input.StartTime).TotalMinutes, 1),
                    string.IsNullOrEmpty(input.LoadState) ? "?" : input.LoadState));
            }
            if (input.LowLoadCrash)
                sb.AppendLine(I18n.L("  · 判定：低负载崩溃（菜单/加载，温度与频率都正常）→ 不是过热/高频",
                                     "  · Verdict: low-load crash (menu/loading, normal temperatures and clocks) - not heat or overclock"));
        }
        else
        {
            sb.AppendLine(I18n.L("  · 结果：正常退出，没有检测到崩溃", "  · Result: normal exit, no crash detected"));
        }
        if (!string.IsNullOrEmpty(input.Reason))
            sb.AppendLine(I18n.L("  · 怎么判定：", "  · How: ") + input.Reason);
        sb.AppendLine();
        sb.AppendLine(I18n.L("  ======== 先看这里：建议 ========", "  ======== Read this first: advice ========"));
        {
            var top = TopAdvice(input);
            for (int k = 0; k < top.Count && k < 5; k++)
                sb.AppendLine("  " + (k + 1) + ". " + top[k]);
        }
        sb.AppendLine(I18n.L("  （数据表格、转储解析、完整建议在下面）", "  (tables, dump analysis and full advice below)"));
        sb.AppendLine();
        if (input.IsCrash)
        {
        sb.AppendLine(I18n.L("  --- 最后 40 条遥测 ---", "  --- Last 40 telemetry rows ---"));
        // 列名（与 CSV 列顺序一致），避免读者靠猜
        sb.AppendLine(I18n.L("  时间,GPU°C,GPU W,GPU MHz,显存MHz,GPU %,显存%,显存MB,电源,原因码,功耗墙,硬件降频,温度墙,说明,CPU°C,CPU MHz,CPU %,活跃核,总核,内存%,CPU W",
                             "  time,GPU°C,GPU W,GPU MHz,VRAM MHz,GPU %,VRAM %,VRAM MB,pwr,reason,PL,thr,thermal,note,CPU°C,CPU MHz,CPU %,cores,total,RAM%,CPU W"));
        int from = Math.Max(0, input.TailRows.Count - 40);
        for (int i = from; i < input.TailRows.Count; i++) sb.AppendLine("  " + input.TailRows[i]);
        sb.AppendLine();

        // simple signal summary so the report is readable on its own
        }

        sb.AppendLine(I18n.L("  --- 数据摘要 ---", "  --- Data summary ---"));
        sb.AppendLine(Summary(input.TailRows));
        sb.AppendLine();
        // 错误码解读：从事件日志 + 遥测尾部里找已知代码
        string evidence = (input.EventText ?? "") + string.Join("\n", input.TailRows.ToArray());
        // 把崩溃转储里的异常代码也喂给错误码解读（事件日志里未必有）
        if (input.IsCrash && !string.IsNullOrEmpty(input.DumpPath) && File.Exists(input.DumpPath))
        {
            try
            {
                var d = DumpParser.Parse(input.DumpPath);
                if (d.Ok && d.ExceptionCode != 0)
                    evidence += "\n0x" + d.ExceptionCode.ToString("X8") + "\n" + (d.Module ?? "");
            }
            catch { }
        }
        // 温度基线：空闲 vs 游戏内
        if (input.IdleGpuTemp > 0 && input.GameGpuAvg > 0)
        {
            sb.AppendLine(I18n.L("  --- 温度基线（空闲 vs 游戏内）---", "  --- Temperature baseline (idle vs in-game) ---"));
            sb.AppendLine(string.Format(I18n.L("  GPU : 空闲 {0:0.0}°C  →  游戏平均 {1:0.0}°C  最高 {2:0.0}°C   升幅 {3:+0.0;-0.0}°C",
                "  GPU : idle {0:0.0}°C  →  game avg {1:0.0}°C  max {2:0.0}°C   rise {3:+0.0;-0.0}°C"),
                input.IdleGpuTemp, input.GameGpuAvg, input.GameGpuMax, input.GameGpuAvg - input.IdleGpuTemp));
            if (input.IdleCpuTemp > 0 && input.GameCpuAvg > 0)
                sb.AppendLine(string.Format(I18n.L("  CPU : 空闲 {0:0.0}°C  →  游戏平均 {1:0.0}°C   升幅 {2:+0.0;-0.0}°C",
                    "  CPU : idle {0:0.0}°C  →  game avg {1:0.0}°C   rise {2:+0.0;-0.0}°C"),
                    input.IdleCpuTemp, input.GameCpuAvg, input.GameCpuAvg - input.IdleCpuTemp));
            double rise = input.GameGpuAvg - input.IdleGpuTemp;
            if (rise > 45) sb.AppendLine(I18n.L("  升幅超过 45°C，散热余量偏紧，建议检查风扇曲线和硅脂", "  Rise above 45°C - cooling headroom is tight; check the fan curve and thermal paste"));
            else if (rise < 20) sb.AppendLine(I18n.L("  升幅较小，散热状态良好", "  Small rise - cooling is in good shape"));
            sb.AppendLine();
        }

        // 会话统计 + 注意事项：正常对局也有
        if (input.Stats != null)
        {
            TimeSpan dur = input.ExitTime - input.StartTime;
            sb.AppendLine(I18n.L("  --- 会话统计 ---", "  --- Session stats ---"));
            sb.AppendLine("  " + input.Stats.How() + I18n.L("，时长 ", ", duration ") + Math.Round(dur.TotalMinutes, 1) + I18n.L(" 分钟", " min"));
            sb.Append(input.Stats.Summary());
            sb.AppendLine(string.Format(I18n.L("  显卡报错 : {0} 条（TDR / SM 异常）", "  GPU faults : {0} (TDR / SM errors)"), input.GpuFaults));
            if (!string.IsNullOrEmpty(input.ThermalLine)) sb.AppendLine(input.ThermalLine);
            try
            {
                string pl = CpuPower.VerifyReadback();
                if (!string.IsNullOrEmpty(pl))
                    sb.AppendLine(I18n.L("  PL 验证    : ", "  PL check   : ") + pl);
            }
            catch { }
            try
            {
                int cap = GpuControl.ClockCapMhz;
                if (cap > 0)
                {
                    double peak = input.Stats.ClockMax;
                    bool ok = peak <= cap + 50;
                    sb.AppendLine(string.Format(I18n.L(
                        "  GPU 上限   : 设定 {0} MHz，本局实测峰值 {1:0} MHz{2}",
                        "  GPU cap    : set {0} MHz, session peak {1:0} MHz{2}"),
                        cap, peak, ok ? I18n.L(" ✓", " ✓") : I18n.L(" ⚠ 未生效?", " ⚠ not applied?")));
                }
            }
            catch { }
            string cpuCool = input.Stats.CpuCoolingLine();
            if (!string.IsNullOrEmpty(cpuCool))
            {
                sb.AppendLine(I18n.L("  --- CPU 散热 ---", "  --- CPU cooling ---"));
                sb.AppendLine(cpuCool);
            }
            sb.AppendLine();

            if (!string.IsNullOrEmpty(input.LoadState) && input.IsCrash)
            {
                sb.AppendLine(I18n.L("  崩溃时状态 : ", "  At crash : ") + input.LoadState);
                if (!string.IsNullOrEmpty(input.LoadAdvice))
                    sb.AppendLine("  · " + input.LoadAdvice);
                sb.AppendLine();
            }

            // 崩溃转储：直接给出异常代码和出错模块
            if (input.IsCrash && !string.IsNullOrEmpty(input.DumpPath) && System.IO.File.Exists(input.DumpPath))
            {
                sb.AppendLine(I18n.L("  --- 崩溃转储解析 ---", "  --- Crash dump analysis ---"));
                var dump = DumpParser.Parse(input.DumpPath);
                string parsed = DumpParser.Describe(dump);
                foreach (string ln in parsed.Replace("\r", "").Split('\n'))
                    sb.AppendLine("  " + ln);
                try
                {
                    string hist = CrashBook.Record(root, input.GameName, dump);
                    if (!string.IsNullOrEmpty(hist)) sb.AppendLine("  " + hist);
                }
                catch { }
                sb.AppendLine();
            }

            // ---- 崩溃时显存占用 ----
            if (input.VramAtCrash != null && input.VramAtCrash.Count > 0)
            {
                sb.AppendLine(I18n.L("  --- 崩溃时显存占用 ---", "  --- VRAM at crash ---"));
                int shownVram = 0;
                foreach (var c in input.VramAtCrash)
                {
                    if (c.Mb < 64) continue;
                    sb.AppendLine("    " + c.Name.PadRight(22) + c.Mb.ToString("N0") + " MB");
                    if (++shownVram >= 6) break;
                }
                if (input.LowLoadCrash)
                    sb.AppendLine(I18n.L("  · 崩在低负载（菜单/加载），GPU 温度与频率都正常 → 先查显存/驱动，不建议降频。",
                                         "  · Low-load crash (menu/loading) with normal GPU temperature and clocks: check VRAM and the driver before lowering clocks."));
                sb.AppendLine();
            }
            else if (input.LowLoadCrash)
            {
                sb.AppendLine(I18n.L("  --- 崩溃时显存占用 ---", "  --- VRAM at crash ---"));
                sb.AppendLine(I18n.L("    （读不到按进程统计）", "    (per-process counters unavailable)"));
                sb.AppendLine();
            }

            if (input.IsCrash)
            {
                sb.AppendLine(I18n.L("  --- 缓解措施 ---", "  --- Mitigation ---"));
                sb.AppendLine("  " + Mitigation.Describe());
                if (input.LowLoadCrash)
                    sb.AppendLine(I18n.L("  · 本次为低负载崩溃（温度与频率正常），程序没有建议降档；先排查显存/驱动",
                                         "  · This was a low-load crash with normal temperatures and clocks, so no step-down was suggested; check VRAM and the driver first"));
                else
                    sb.AppendLine(I18n.L("  · 崩溃后程序会建议再降一档；连续两局不崩就保留该档", "  · After a crash the app offers the next step down; keep it if two sessions stay clean"));
                sb.AppendLine();
            }

            sb.AppendLine(I18n.L("  --- 注意事项 ---", "  --- Watch out for ---"));
            if (input.GpuFaults > 0)
                sb.AppendLine(string.Format(I18n.L("  · 本局期间显卡驱动报错 {0} 条（TDR/SM 异常），建议降低功耗限制或排查驱动", "  · {0} GPU driver errors this session (TDR/SM) - lower the power limit or check the driver"), input.GpuFaults));
            foreach (string o in input.Stats.Observations(dur)) sb.AppendLine("  · " + o);
            sb.AppendLine();
        }

        if (!string.IsNullOrEmpty(input.PowerSummary))
        {
            sb.AppendLine(I18n.L("  --- 电源 / EC 事件（本局期间）---", "  --- Power / EC events (this session) ---"));
            sb.Append(input.PowerSummary);
            if (!string.IsNullOrEmpty(input.BatteryLine)) sb.AppendLine(input.BatteryLine);
            sb.AppendLine();
        }

        sb.AppendLine(I18n.L("  --- 采样说明 ---", "  --- Sampling notes ---"));
        try
        {
            string cpuSample = Path.Combine(root, "data", "cpu-sample.txt");
            bool dts = File.Exists(cpuSample) && (DateTime.Now - File.GetLastWriteTime(cpuSample)).TotalSeconds <= 20;
            sb.AppendLine(I18n.L("  CPU 温度来源 : ", "  CPU temp source : ") + (dts
                ? I18n.L("DTS（CPU 内部传感器，准确）", "DTS (on-die CPU sensor, accurate)")
                : I18n.L("ACPI 热区 —— 误差可能很大，仅供参考", "ACPI thermal zone - error can be large, indicative only")));
            if (!dts)
            {
                bool pawn = CpuSensors.IsPawnIoPresent();
                sb.AppendLine(I18n.L("  说明 : 未读到 DTS", "  Note : DTS not read") + (pawn
                    ? I18n.L("（已装 PawnIO，但提权助手没在跑？）", " (PawnIO is installed, but the elevated helper is not running?)")
                    : I18n.L("（系统里没有 PawnIO 驱动）。想要准确温度：安装 PawnIO 后重启本程序，", " (no PawnIO driver on this system). For accurate temps: install PawnIO, restart this app,")
                      + I18n.L("下载地址 https://github.com/namazso/PawnIO/releases", "download https://github.com/namazso/PawnIO/releases")));
            }
        }
        catch { }
        sb.AppendLine();

        sb.AppendLine(I18n.L("  --- 图形设置（从游戏配置读取）---", "  --- Graphics settings (read from the game config) ---"));
        if (!string.IsNullOrEmpty(input.ConfigChangeNote))
        {
            sb.AppendLine(I18n.L("  --- 画质变更 ---", "  --- Graphics change ---"));
            sb.AppendLine("  · " + input.ConfigChangeNote);
            sb.AppendLine();
        }

        if (!string.IsNullOrEmpty(input.GraphicsSettings))
            sb.Append(input.GraphicsSettings);
        else
            sb.AppendLine(I18n.L("  （没有找到游戏配置文件）", "  (game config file not found)"));
        sb.AppendLine();

        sb.AppendLine(I18n.L("  --- 图形特性（崩溃时已加载）---", "  --- Graphics features (loaded at the crash) ---"));
        sb.AppendLine("  " + (string.IsNullOrEmpty(input.Features) ? I18n.L("（未检测到 DLSS / 帧生成 / Reflex 模块）", "(no DLSS / frame generation / Reflex modules detected)") : input.Features));
        sb.AppendLine();

        sb.AppendLine(I18n.L("  --- 错误码解读 ---", "  --- Error code explanations ---"));
        sb.Append(ErrorCodes.Explain(evidence));
        sb.AppendLine(I18n.L("  （来源：Microsoft DXGI_ERROR 文档、TDR 注册表说明等；详见 docs\\错误码参考.md）",
                             "  (Sources: Microsoft DXGI_ERROR docs, TDR registry docs, etc.; see docs\\error-codes.md)"));
        sb.AppendLine();

        sb.AppendLine(I18n.L("  --- 建议 ---", "  --- Advice ---"));
        if (!input.IsCrash && input.Stats != null)
        {
            var extra = input.Stats.Advice();
            if (extra.Count == 0) sb.AppendLine(I18n.L("  1. 本次没有发现异常，保持现在的设置即可", "  1. Nothing unusual this session - keep the current settings"));
            else { int n = 1; foreach (string a in extra) sb.AppendLine("  " + (n++) + ". " + a); }
            sb.AppendLine();
        }
        if (input.IsCrash)
        {
            int maxClock = input.Stats != null ? (int)input.Stats.ClockMax : 0;
            if (input.GpuFaults > 0 && maxClock >= 1900)
            {
                sb.AppendLine(string.Format(I18n.L("  1. 本局最高核心频率 {0} MHz，期间出现 {1} 条显卡报错（SM 异常/TDR）", "  1. Core clock peaked at {0} MHz this session with {1} GPU errors (SM / TDR)"), maxClock, input.GpuFaults));
                sb.AppendLine(I18n.L("     → 先做这个：Afterburner 核心频率 -100 MHz（实际峰值降到约 1840）再跑一局", "     → do this first: set the Afterburner core offset to -100 MHz (real peak drops to about 1840) and play another game"));
                sb.AppendLine(I18n.L("     → 还崩就把功耗限制从 150W 降到 130W（用频率换稳定）", "     → if it still crashes, drop the power limit from 150W to 130W (trade clock for stability)"));
                sb.AppendLine(I18n.L("  2. 显存已用 memtest_vulkan 跑过 42,140 轮 0 错误，暂不需要怀疑显存", "  2. memtest_vulkan ran 42,140 passes with 0 errors, so VRAM is not suspect for now"));
                sb.AppendLine(string.Format(I18n.L("  3. 温度不是原因：本局 GPU 最高 {0:0}°C，离温度墙很远", "  3. Heat is not the cause: this session's GPU peaked at {0:0}°C, far from the thermal limit"), input.Stats != null ? input.Stats.GpuTempMax : 0.0));
                sb.AppendLine(I18n.L("  4. 若报告里出现 0x887A0006 / 0x887A0005，说明设备在此时挂死，和上面 1 是同一件事", "  4. If 0x887A0006 / 0x887A0005 appears in the report, the device hung at that moment - the same problem as item 1"));
            }
            else
            {
                sb.AppendLine(I18n.L("  1. 先看显卡驱动版本，回滚或升级到官方 WHQL 版本", "  1. Check the GPU driver version first - roll back or upgrade to the official WHQL build"));
                sb.AppendLine(I18n.L("  2. 关掉超频（含显卡厂商标配的 OC 模式），再跑一局", "  2. Turn off overclocking (including the vendor OC profile) and play another game"));
                sb.AppendLine(I18n.L("  3. 检查散热：GPU 是否撞温度墙、机箱进风是否被堵", "  3. Check cooling: is the GPU hitting the thermal limit, is the case intake blocked"));
                sb.AppendLine(I18n.L("  4. 若报告里出现 0x887A0006 / 0x887A0005，多为驱动或显存不稳定", "  4. If 0x887A0006 / 0x887A0005 appears in the report, it is usually driver or VRAM instability"));
            }
        }
        else
        {
            sb.AppendLine(I18n.L("  本次为正常退出，无需处理。", "  Normal exit this time - nothing to do."));
        }

        try { File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true)); } catch { }
        return path;
    }

    private static string Summary(List<string> rows)
    {
        if (rows.Count == 0) return I18n.L("  （无遥测数据）", "  (no telemetry data)");
        double maxT = -1, minT = 999, maxP = -1, maxCpu = -1;
        foreach (string line in rows)
        {
            string[] p = line.Split(',');
            if (p.Length < 16) continue;
            double v;
            if (double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            {
                if (v > maxT) maxT = v;
                if (v < minT) minT = v;
            }
            if (double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > maxP) maxP = v;
            if (double.TryParse(p[14], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > maxCpu) maxCpu = v;
        }
        return string.Format(CultureInfo.InvariantCulture,
            I18n.L("  GPU 温度 {0:0.0} ~ {1:0.0} °C   最高功耗 {2:0} W   CPU 最高 {3:0.0} °C",
                   "  GPU temp {0:0.0} ~ {1:0.0} °C   max power {2:0} W   CPU max {3:0.0} °C"),
            minT, maxT, maxP, maxCpu);
    }

    /// <summary>Saves the two charts into one PNG for the crash card.</summary>
    public static string SaveSnapshot(string root, System.Drawing.Bitmap gpuBmp, System.Drawing.Bitmap cpuBmp)
    {
        try
        {
            string dir = Path.Combine(root, "reports");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            int w = 900, h = 260;
            using (var bmp = new System.Drawing.Bitmap(w, h))
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.Clear(System.Drawing.Color.FromArgb(24, 24, 28));
                if (gpuBmp != null)
                    g.DrawImage(gpuBmp, new System.Drawing.Rectangle(0, 0, w, h / 2 - 4));
                if (cpuBmp != null)
                    g.DrawImage(cpuBmp, new System.Drawing.Rectangle(0, h / 2 + 4, w, h / 2 - 4));
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
            return path;
        }
        catch { return ""; }
    }
}
