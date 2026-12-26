using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    public static string AwarenessInfo()
    {
        try { return Native.GetAwareness(); } catch { return "?"; }
    }

    // winexe has no console: write UTF-8 bytes to stdout so redirected capture stays readable
    private static System.IO.TextWriter _out;

    private static System.IO.TextWriter Out
    {
        get
        {
            if (_out == null)
            {
                try
                {
                    var sw = new System.IO.StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                    sw.AutoFlush = true;
                    _out = sw;
                }
                catch { _out = System.IO.TextWriter.Null; }
            }
            return _out;
        }
    }

    private static void Say(string s)
    {
        try { Out.WriteLine(s); } catch { }
    }

    private static string Root
    {
        get { return Path.GetDirectoryName(Application.ExecutablePath); }
    }

    // Self tests must never write into the real reports folder
    private static string TestReportRoot()
    {
        string dir = Path.Combine(Path.GetTempPath(), "gcd-test-reports");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        // winexe 没有控制台，设置编码会抛 IOException，忽略即可
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        bool selfTest = false;
        int collectSeconds = 0;
        bool uiTest = false;
        bool testDetect = false;
        bool testReport = false;
        bool testSession = false;
        bool crashTest = false;
        bool startHidden = false;
        bool diagTest = false;
        bool codeTest = false;
        bool updateTest = false;
        bool scrollTest = false;
        bool trayTest = false;
        bool bannerTest = false;
        bool powerTest = false;
        bool trayTipTest = false;
        bool gpuReportTest = false;
        bool statusTest = false;
        bool awakeShot = false;
    bool gpuCtlShot = false;
    bool pickShot = false;
    bool cpuPlShot = false;
    bool recShot = false;
    bool gpuRecShot = false;
    bool updShot = false;
    bool langShot = false;
    bool thermalTest = false;
    bool stabilityTest = false;
    bool shaderTest = false;
    bool dumpTest = false;
    string dumpPath = "";
    bool mitTest = false;
    int mitLevel = 0;
    bool donateShot = false;
    bool powerShot = false;
    bool menuShot = false;
    bool mainShot = false;
    bool subMenuShot = false;
    int subMenuIndex = 0;
        string awakeShotPath = "";
    string gpuCtlShotPath = "";
    string pickShotPath = "";
    string cpuPlShotPath = "";
    string recShotPath = "";
    string gpuRecShotPath = "";
    string updShotPath = "";
    string langShotPath = "";
    int thermalSeconds = 60;
    string donateShotPath = "";
    string powerShotPath = "";
    string menuShotPath = "";
    string mainShotPath = "";
    string subMenuShotPath = "";
        bool trayZoneTest = false;
        bool trayIconsTest = false;
        bool ensureTray = false;
        bool nvmlServer = false;
    bool gpuHelper = false;
        string nvmlSamplePath = "";
        bool elevatedRestart = false;
        bool shutdownTest = false;
        string shotPath = "";
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "-SelfTest") selfTest = true;
            else if (args[i] == "-UiTest") uiTest = true;
            else if (args[i] == "-TestDetect") testDetect = true;
            else if (args[i] == "-TestReport") testReport = true;
            else if (args[i] == "-TestSession") testSession = true;
            else if (args[i] == "-TestCrashFlow") crashTest = true;
            else if (args[i] == "-Tray") startHidden = true;
            else if (args[i] == "-TestDiagnosis") diagTest = true;
            else if (args[i] == "-TestCodes") codeTest = true;
            else if (args[i] == "-TestUpdate") updateTest = true;
            else if (args[i] == "-TestScroll") scrollTest = true;
            else if (args[i] == "-TestTray") trayTest = true;
            else if (args[i] == "-TestBanner") bannerTest = true;
            else if (args[i] == "-TestPower") powerTest = true;
            else if (args[i] == "-TestTrayTip") trayTipTest = true;
            else if (args[i] == "-TestGpuReport") gpuReportTest = true;
            else if (args[i] == "-Status") statusTest = true;
            else if (args[i] == "-TestAwakeShot" && i + 1 < args.Length) { awakeShot = true; awakeShotPath = args[i + 1]; i++; }
            else if (args[i] == "-TestGpuCtlShot" && i + 1 < args.Length) { gpuCtlShot = true; gpuCtlShotPath = args[i + 1]; i++; }
        else if (args[i] == "-TestPickShot" && i + 1 < args.Length) { pickShot = true; pickShotPath = args[i + 1]; i++; }
        else if (args[i] == "-TestCpuPlShot" && i + 1 < args.Length) { cpuPlShot = true; cpuPlShotPath = args[i + 1]; i++; }
        else if (args[i] == "-TestRecShot" && i + 1 < args.Length) { recShot = true; recShotPath = args[i + 1]; i++; }
        else if (args[i] == "-TestGpuRecShot" && i + 1 < args.Length) { gpuRecShot = true; gpuRecShotPath = args[i + 1]; i++; }
        else if (args[i] == "-TestUpdateShot" && i + 1 < args.Length) { updShot = true; updShotPath = args[i + 1]; i++; }
        else if (args[i] == "-TestLangShot" && i + 1 < args.Length) { langShot = true; langShotPath = args[i + 1]; i++; }
        else if (args[i] == "-TestStability") { stabilityTest = true; }
        else if (args[i] == "-TestShaderCache") { shaderTest = true; }
        else if (args[i] == "-TestDump" && i + 1 < args.Length) { dumpTest = true; dumpPath = args[i + 1]; i++; }
        else if (args[i] == "-TestMitigation" && i + 1 < args.Length) { mitTest = true; mitLevel = int.Parse(args[i + 1]); i++; }
        else if (args[i] == "-TestThermalCheck") { thermalTest = true; if (i + 1 < args.Length && int.TryParse(args[i + 1], out thermalSeconds)) i++; }
        else if (args[i] == "-TestDonateShot" && i + 1 < args.Length) { donateShot = true; donateShotPath = args[i + 1]; i++; }
            else if (args[i] == "-TestPowerShot" && i + 1 < args.Length) { powerShot = true; powerShotPath = args[i + 1]; i++; }
            else if (args[i] == "-TestMenuShot" && i + 1 < args.Length) { menuShot = true; menuShotPath = args[i + 1]; i++; }
        else if (args[i] == "-TestMainShot" && i + 1 < args.Length) { mainShot = true; mainShotPath = args[i + 1]; i++; }
            else if (args[i] == "-TestSubMenuShot" && i + 2 < args.Length) { subMenuShot = true; subMenuShotPath = args[i + 1]; int.TryParse(args[i + 2], out subMenuIndex); i += 2; }
            else if (args[i] == "-TestMainShot2") { }
        else if (args[i] == "-TestTrayZone") trayZoneTest = true;
            else if (args[i] == "-TestTrayIcons") trayIconsTest = true;
            else if (args[i] == "-EnsureTray") ensureTray = true;
            else if (args[i] == "-NvmlServer" && i + 1 < args.Length) { nvmlServer = true; nvmlSamplePath = args[i + 1]; i++; }
            else if (args[i] == "-GpuHelper") gpuHelper = true;
            else if (args[i] == "-Elevated") elevatedRestart = true;
            else if (args[i] == "-TestShutdown") shutdownTest = true;
            else if (args[i] == "-Shot" && i + 1 < args.Length) shotPath = args[++i];
            else if (args[i] == "-Collect" && i + 1 < args.Length) int.TryParse(args[++i], out collectSeconds);
        }

        // 任何分支（含测试截图）都先按 settings.ini 载入语言
        try
        {
            string st0 = Path.Combine(Root, "data", "settings.ini");
            string lc0 = "zh-CN";
            if (File.Exists(st0))
                foreach (string ln0 in File.ReadAllLines(st0))
                    if (ln0.StartsWith("lang=")) lc0 = ln0.Substring(5).Trim();
            I18n.Load(Path.Combine(Root, "lang"), lc0);
        }
        catch { }

        if (selfTest || collectSeconds > 0) return Headless(selfTest, collectSeconds);
        if (codeTest) return CodeTest();
        if (updateTest) return UpdateTest();
        if (testDetect) return DetectTest();
        if (testReport) return ReportTest();
        if (testSession) return SessionTest();

        // instance identity: a dev copy carries an instance.txt next to the exe
        string tag = "";
        try
        {
            string f = Path.Combine(Root, "instance.txt");
            if (File.Exists(f)) tag = File.ReadAllText(f, Encoding.UTF8).Trim();
        }
        catch { }

        // 只读查询类开关必须在单实例检查之前处理，否则托盘版在跑的时候外部程序拿不到状态
        if (awakeShot) return AwakeShot(awakeShotPath);
        if (gpuCtlShot) return GpuCtlShot(gpuCtlShotPath);
  if (pickShot) return PickShot(pickShotPath);
  if (cpuPlShot) return CpuPlShot(cpuPlShotPath);
  if (recShot) return RecShot(recShotPath);
  if (gpuRecShot) return GpuRecShot(gpuRecShotPath);
  if (updShot) return UpdShot(updShotPath);
  if (langShot) return LangShot(langShotPath);
  if (thermalTest) return ThermalTest(thermalSeconds);
  if (stabilityTest) return StabilityTest();
  if (shaderTest) { Console.WriteLine(ShaderCache.Describe()); return 0; }
  if (dumpTest) { Console.WriteLine(DumpParser.Describe(DumpParser.Parse(dumpPath))); return 0; }
  if (mitTest) { Mitigation.Init(Root); bool ok = Mitigation.Apply(mitLevel, "test"); Console.WriteLine("applied=" + ok); Console.WriteLine(Mitigation.Describe()); return ok ? 0 : 2; }
  if (donateShot) return DonateShot(donateShotPath);
        if (powerShot) return PowerShot(powerShotPath);
        if (mainShot) return MainShot(mainShotPath);
        if (menuShot) return MenuShot(menuShotPath);
        if (subMenuShot) return SubMenuShot(subMenuShotPath, subMenuIndex);
        if (gpuHelper)
    {
        // 提权助手：必须有管理员权限，否则 nvidia-smi 改不了任何东西
        try
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            return GpuControl.RunHelper(root);
        }
        catch (Exception ex) { LogFatal("gpuhelper", ex); return 3; }
    }
    if (nvmlServer) return NvmlServer.Run(nvmlSamplePath);
        if (ensureTray) return EnsureTray();
        if (trayIconsTest) return TrayIconDebug.Dump();
        if (trayZoneTest) return MainForm.DebugTrayZone();
        if (statusTest) return ReadOnlyStatus();
        if (gpuReportTest)
        {
            Say(PowerEvents.GpuFaultReport(24));
            return 0;
        }
        if (powerTest) return ReadOnlyPowerEvents();
        if (codeTest) return CodeTest();

        try
        {
            string fixedRun = StartupGuard.Ensure(Application.ExecutablePath);
            if (!string.IsNullOrEmpty(fixedRun)) LogFatal("startup", new Exception("autostart: " + fixedRun));
        }
        catch { }

        string mutexName = "Local\\GameCrashDiag_v7_" + (tag.Length > 0 ? tag : "main");
        bool created = false;
        Mutex mutex = null;
        if (elevatedRestart) System.Threading.Thread.Sleep(2000);
        // 提权重启时旧实例还在退出中，给它几秒时间释放互斥体，否则新实例会静默退出
        for (int attempt = 0; attempt < 10; attempt++)
        {
            mutex = new Mutex(true, mutexName, out created);
            if (created) break;
            try { mutex.Dispose(); } catch { }
            mutex = null;
            System.Threading.Thread.Sleep(500);
        }
        if (!created)
        {
            Say("另一个实例正在运行，已退出");
            return 0;
        }
        using (mutex)
        {
            // DPI awareness must be set before any user32 call, otherwise the window is bitmap-scaled
            try { Native.SetProcessDPIAware(); } catch { }
            if (uiTest) Say("DPI awareness: " + Native.GetAwareness());
            string langCode = "zh-CN";
            try
            {
                string st = Path.Combine(Root, "data", "settings.ini");
                if (File.Exists(st))
                    foreach (string line in File.ReadAllLines(st))
                        if (line.StartsWith("lang=")) langCode = line.Substring(5).Trim();
            }
            catch { }
            I18n.Load(Path.Combine(Root, "lang"), langCode);
            try { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); } catch { }

            if (uiTest)
            {
                using (var f = new MainForm(Root, tag))
                {
                    Say("UI 自检通过");
                    Say("  控件数: " + f.Controls.Count);
                    Say("  标题: " + f.Text);
                    Say("  DPI 缩放: " + f.DpiScale);
                    var scr = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                    Say("  屏幕(逻辑): " + scr.Width + "x" + scr.Height);
                    using (var g2 = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                        Say("  桌面 DC DPI: " + g2.DpiX);
                }
                return 0;
            }

            if (shutdownTest)
            {
                Say("测试：判断 23:32:48 前后是否发生过非正常关机");
                DateTime target = new DateTime(2026, 11, 27, 23, 32, 48);
                Say("  target=" + target.ToString("HH:mm:ss") + " -> " + CrashReport.DetectUncleanShutdown(target));
                Say("  日志:");
                foreach (string line in CrashReport.LastDetectionLog.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
                    Say("    " + line);
                Say("测试：一个普通时刻（23:50）应该判为否");
                Say("  23:50 -> " + CrashReport.DetectUncleanShutdown(new DateTime(2026, 11, 27, 23, 50, 0)));
                Say("  23:37 -> " + CrashReport.DetectUncleanShutdown(new DateTime(2026, 11, 27, 23, 37, 9)));
                return 0;
            }

            if (trayTipTest)
            {
                using (var f8 = new MainForm(Root, tag))
                {
                    Say(f8.RunTrayTipTest(shotPath));
                }
                return 0;
            }

            if (powerTest)
            {
                DateTime since = DateTime.Now.AddHours(-24);
                Say("统计最近 24 小时的电源/EC 事件：");
                PowerEvents pe = PowerEvents.Collect(since);
                Say("  EC 超时: " + pe.EcTimeouts + "   临界电量: " + pe.CriticalBattery +
                    "   低电量: " + pe.LowBattery + "   睡眠: " + pe.SleepCount + "   非正常关机: " + pe.UnexpectedShutdown);
                Say("  有问题: " + pe.HasProblem);
                Say(pe.Summary());
                if (pe.HasProblem) Say("  提示文案: " + pe.WarnText());
                if (!string.IsNullOrEmpty(pe.LastEcDetail)) Say("  最近一条 EC 消息: " + pe.LastEcDetail);
                return 0;
            }

            if (bannerTest)
            {
                using (var f7 = new MainForm(Root, tag))
                {
                    Say(f7.RunBannerTest(shotPath));
                }
                return 0;
            }

            if (trayTest)
            {
                using (var f6 = new MainForm(Root, tag))
                {
                    f6.Show();
                    Application.DoEvents();
                    Say(f6.RunTrayTest(shotPath));
                }
                return 0;
            }

            if (!string.IsNullOrEmpty(shotPath))
            {
                using (var f3 = new MainForm(Root, tag))
                {
                    f3.Show();
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(2600);
                    Application.DoEvents();
                    f3.CapturePng(shotPath);
                    f3.Hide();
                }
                Say("saved: " + shotPath);
                return 0;
            }

            if (scrollTest)
            {
                using (var f4 = new MainForm(Root, tag))
                {
                    Say(f4.RunScrollTest());
                }
                return 0;
            }

            if (diagTest)
            {
                using (var f2 = new MainForm(Root, tag))
                {
                    Say(f2.BuildDiagnosisText());
                }
                return 0;
            }

            if (crashTest)
            {
                using (var f = new MainForm(Root, tag))
                {
                    Say(f.RunCrashFlowTest());
                }
                return 0;
            }

            // 全局兜底：任何未处理异常都写日志，避免进程悄无声息消失
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => LogFatal("ThreadException", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => LogFatal("UnhandledException", e.ExceptionObject as Exception);
            Application.Run(new MainForm(Root, tag, startHidden));
        }
        return 0;
    }

    private static int UpdateTest()
    {
        Say("当前版本: " + MainForm.AppVersion);
        var r = Updater.Check(MainForm.AppVersion);
        if (!r.Ok) { Say("检查失败: " + r.Error); return 1; }
        Say("最新版本: " + r.LatestTag + "   " + r.ReleaseName);
        Say("发布时间: " + r.PublishedAt);
        Say("下载页:   " + r.HtmlUrl);
        Say("有新版本: " + r.IsNewer);
        Say("版本比较测试: 6.02 vs 6.0 = " + Updater.CompareVersions("v6.02", "v6.0") +
                          " ; 5.97 vs 6.0 = " + Updater.CompareVersions("v5.97", "v6.0") +
                          " ; 6.10 vs 6.9 = " + Updater.CompareVersions("v6.10", "v6.9") +
                          " ; 8.2.0-alpha2 vs alpha1 = " + Updater.CompareVersions("v8.2.0-alpha2", "v8.2.0-alpha1") +
                          " ; 8.2.0 vs alpha2 = " + Updater.CompareVersions("v8.2.0", "v8.2.0-alpha2"));
        return 0;
    }

    private static int CodeTest()
    {
        ErrorCodes.Load(Root, I18n.Code);
        Say("错误码表: " + ErrorCodes.Count + " 条");
        string sample = "Faulting module dxgi.dll, code 0x887A0006 (DXGI_ERROR_DEVICE_HUNG) at nvlddmkm.sys";
        Say("样本: " + sample);
        Say(ErrorCodes.Explain(sample));
        Say("--- 再试一个 ---");
        Say(ErrorCodes.Explain("WHEA_UNCORRECTABLE_ERROR  0x00000124  bugcheck"));
        return 0;
    }

    private static int DetectTest()
    {
        var hit = GameDetect.Find();
        if (hit == null)
        {
            Say("未检测到游戏（符合预期：当前前台只有浏览器/终端）");
        }
        else
        {
            Say(string.Format("检测到: {0} (PID {1}, {2:N0} MB) {3}",
                hit.Name, hit.Pid, hit.Memory / 1048576.0, hit.Path));
        }
        return 0;
    }

    private static int ReportTest() { return ReportTest(false); }

    private static int SessionTest() { return ReportTest(true); }

    private static int ReportTest(bool normalSession)
    {
        ErrorCodes.Load(Root, I18n.Code);
        Say("错误码表: " + ErrorCodes.Count + " 条");
        Say("查找测试: " + ErrorCodes.Find("code 0x887A0006").Count + " 条命中");
        var input = new CrashReport.ReportInput();
        input.IsCrash = !normalSession;
        input.Reason = normalSession ? I18n.L("正常退出", "normal exit") : I18n.L("应用错误事件 1000", "application error event 1000");
        input.GameName = "bf6";
        input.Category = "bf6";
        input.StartTime = DateTime.Now.AddMinutes(-12);
        input.ExitTime = DateTime.Now;
        input.TelemetryFile = I18n.L("(测试数据)", "(test data)");
        input.IdleGpuTemp = 30.2; input.IdleCpuTemp = 45.0;
        input.GameGpuAvg = 68.4; input.GameGpuMax = 74.0; input.GameCpuAvg = 82.0;
        input.EventText = "Faulting module dxgi.dll, exception code 0x887A0006";
        var st = new SessionStats();
        var rndStats = new Random(7);
        for (int i = 0; i < 1200; i++)
            st.Add(55 + rndStats.Next(0, 12), 140 + rndStats.Next(0, 50), 1650 + rndStats.Next(0, 200),
                   92 + rndStats.Next(0, 8), 11800 + rndStats.Next(0, 900),
                   84 + rndStats.Next(0, 13), 55 + rndStats.Next(0, 25), 3400 + rndStats.Next(0, 400),
                   18 + rndStats.Next(0, 3), (ulong)(i % 7 == 0 ? 4UL : 0UL), 45 + rndStats.Next(0, 10), 90 + rndStats.Next(0, 40));
        input.Stats = st;
        try
        {
            PowerEvents pe = PowerEvents.Collect(DateTime.Now.AddHours(-2));
            input.PowerSummary = pe.Summary();
            input.GpuFaults = pe.GpuFaults;
        }
        catch { }
        var rnd = new Random(7);
        for (int i = 0; i < 50; i++)
        {
            input.TailRows.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "04:0{0}:0{1},{2:0.0},{3:0},{4},8001,{5},20,9000,P0,0x1,0,0,0,正常,{6:0.0},3800,30,8,21,45",
                i / 6, i % 6, 60 + rnd.Next(0, 15), 100 + rnd.Next(0, 60), 1800,
                70 + rnd.Next(0, 20), 30 + rnd.Next(0, 40)));
        }
        string path = CrashReport.Write(TestReportRoot(), input);
        Say("报告已生成: " + path);
        foreach (string line in File.ReadAllLines(path)) Say("  " + line);
        return 0;
    }

    public static void LogFatal(string kind, Exception ex)
    {
        string body = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + kind + Environment.NewLine +
                      (ex != null ? ex.ToString() : "(null)") + Environment.NewLine + Environment.NewLine;
        // 一份写安装目录（方便找），一份写临时目录（安装目录只读时也能留证）
        try
        {
            string dir = Path.Combine(Root, "data");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), body, Encoding.UTF8);
        }
        catch { }
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "v6-crash.txt"), body, Encoding.UTF8);
        }
        catch { }
    }


    /// <summary>
    /// 看护入口：计划任务每 5 分钟调一次。已经在跑就什么都不做；没跑就拉起来。
    /// 尊重用户的主动退出（data\pause.txt），并且一小时最多拉起 3 次，避免崩溃风暴。
    /// </summary>
    private static int EnsureTray()
    {
        try
        {
            string data = Path.Combine(Root, "data");
            try { Directory.CreateDirectory(data); } catch { }

            // 用户主动退出过 → 不动它
            string pause = Path.Combine(data, "pause.txt");
            if (File.Exists(pause)) return 0;

            // 已经在跑 → 不动它。用主程序的互斥体判断，不能只按进程名：
            // 提权助手（-GpuHelper）和 NVML 子进程（-NvmlServer）也叫 GameCrashDiag7.exe，
            // 它们先启动时会把主程序误判为“已在运行”，导致开机后主程序永远起不来。
            try
            {
                using (System.Threading.Mutex m = System.Threading.Mutex.OpenExisting("Local\\GameCrashDiag_v7_main"))
                    return 0;
            }
            catch (System.Threading.WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { return 0; }
            catch { }

            // 一小时最多 3 次
            string log = Path.Combine(data, "watchdog.log");
            var recent = new List<DateTime>();
            try
            {
                if (File.Exists(log))
                {
                    foreach (string line in File.ReadAllLines(log, Encoding.UTF8))
                    {
                        DateTime t;
                        if (DateTime.TryParse(line.Trim(), out t) && (DateTime.Now - t).TotalHours < 1) recent.Add(t);
                    }
                }
            }
            catch { }
            if (recent.Count >= 3)
            {
                try { File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  skip (limit reached)" + Environment.NewLine, Encoding.UTF8); } catch { }
                return 0;
            }

            try { File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  restart" + Environment.NewLine, Encoding.UTF8); } catch { }

            string exe = Application.ExecutablePath;
            var psi = new System.Diagnostics.ProcessStartInfo(exe, "-Tray");
            psi.UseShellExecute = true;
            psi.WorkingDirectory = Root;
            System.Diagnostics.Process.Start(psi);
            return 0;
        }
        catch { return 1; }
    }
    /// <summary>把"关屏设置"对话框按当前 DPI 画出来截图，用来检查排版。</summary>
    /// <summary>把托盘菜单（ContextMenuStrip）渲染成截图，用于检查分组和排版。</summary>
    /// <summary>截取某个子菜单展开后的效果。</summary>
    private static int SubMenuShot(string path, int index)
    {
        try { Application.EnableVisualStyles(); } catch { }
        try
        {
            using (var f = new MainForm(Root, ""))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new System.Drawing.Point(-3000, -3000);
                f.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(300);
                var field = typeof(MainForm).GetField("_menu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var menu = field != null ? field.GetValue(f) as ContextMenuStrip : null;
                if (menu == null) { Say("找不到菜单"); return 1; }
                menu.Show(new System.Drawing.Point(300, 120));
                Application.DoEvents();
                System.Threading.Thread.Sleep(400);
                if (index < 0 || index >= menu.Items.Count) { Say("索引越界"); return 1; }
                var item = menu.Items[index] as ToolStripMenuItem;
                if (item == null) { Say("该索引不是子菜单"); return 1; }
                item.ShowDropDown();
                Application.DoEvents();
                System.Threading.Thread.Sleep(500);
                Application.DoEvents();
                System.Drawing.Rectangle a = menu.Bounds;
                System.Drawing.Rectangle b = item.DropDown.Bounds;
                int left = Math.Min(a.Left, b.Left), top = Math.Min(a.Top, b.Top);
                int right = Math.Max(a.Right, b.Right), bottom = Math.Max(a.Bottom, b.Bottom);
                var rect = System.Drawing.Rectangle.FromLTRB(left, top, right, bottom);
                using (var bmp = new System.Drawing.Bitmap(rect.Width, rect.Height))
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new System.Drawing.Size(rect.Width, rect.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                item.HideDropDown();
                menu.Close();
                f.Close();
                Say("子菜单截图: " + path + "  (" + rect.Width + "x" + rect.Height + ")");
            }
            return 0;
        }
        catch (Exception ex) { Say("子菜单截图失败: " + ex.Message); return 1; }
    }

    private static int MainShot(string path)
    {
        try { Application.EnableVisualStyles(); } catch { }
        try
        {
            using (var f = new MainForm(Root, ""))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new System.Drawing.Point(0, 0);
                f.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(1500);
                Application.DoEvents();
                using (var bmp = new System.Drawing.Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                f.Close();
            }
            return 0;
        }
        catch (Exception ex) { Say(ex.Message); return 1; }
    }

    private static int MenuShot(string path)
    {
        try { Application.EnableVisualStyles(); } catch { }
        try
        {
            using (var f = new MainForm(Root, ""))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new System.Drawing.Point(-3000, -3000);   // 窗口挪到屏幕外，只要菜单
                f.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(300);

                var field = typeof(MainForm).GetField("_menu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var menu = field != null ? field.GetValue(f) as ContextMenuStrip : null;
                if (menu == null) { Say("找不到菜单"); return 1; }

                menu.Show(new System.Drawing.Point(300, 200));
                Application.DoEvents();
                System.Threading.Thread.Sleep(500);
                Application.DoEvents();

                System.Drawing.Rectangle b = menu.Bounds;
                if (b.Width <= 0 || b.Height <= 0) { Say("菜单没有显示出来"); return 1; }
                using (var bmp = new System.Drawing.Bitmap(b.Width, b.Height))
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(b.Left, b.Top, 0, 0, new System.Drawing.Size(b.Width, b.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                menu.Close();
                f.Close();
                Say("菜单截图: " + path + "  (" + b.Width + "x" + b.Height + ")");
            }
            return 0;
        }
        catch (Exception ex) { Say("菜单截图失败: " + ex.Message); return 1; }
    }

    private static int PowerShot(string path)
    {
        try { Application.EnableVisualStyles(); } catch { }
        try
        {
            using (var f = new PowerProfileForm(false, 50, 100, 2, false, true))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new System.Drawing.Point(240, 160);
                f.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(400);
                Application.DoEvents();
                System.Drawing.Rectangle b = f.Bounds;
                using (var bmp = new System.Drawing.Bitmap(b.Width, b.Height))
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(b.Left, b.Top, 0, 0, new System.Drawing.Size(b.Width, b.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                f.Close();
                Say("对话框截图: " + path + "  (" + b.Width + "x" + b.Height + ")");
            }
            return 0;
        }
        catch (Exception ex) { Say("截图失败: " + ex.Message); return 1; }
    }

    private static int DonateShot(string path)
    {
        try
        {
            Application.EnableVisualStyles();
            var form = new DonateForm(AppDomain.CurrentDomain.BaseDirectory);
            form.Shown += delegate
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(600);
                Application.DoEvents();
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                form.Close();
            };
            Application.Run(form);
            return 0;
        }
        catch { return 1; }
    }

    private static int StabilityTest()
    {
        string commands;
        Console.WriteLine(StabilityCheck.BuildReport(out commands));
        Console.WriteLine("--- commands ---");
        Console.WriteLine(commands);
        return 0;
    }

    private static int ThermalTest(int seconds)
    {
        try
        {
            Console.WriteLine("thermal check: " + seconds + " s");
            var r = ThermalCheck.Run(Root, seconds);
            Console.WriteLine("ok=" + r.Ok);
            Console.WriteLine("R=" + r.Resistance.ToString("0.00"));
            Console.WriteLine("avgT=" + r.AvgTemp.ToString("0.0") + " avgP=" + r.AvgPower.ToString("0.0"));
            Console.WriteLine("verdict=" + r.Verdict);
            Console.WriteLine("detail=" + r.Detail);
            return r.Ok ? 0 : 2;
        }
        catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
    }

    private static int LangShot(string path)
    {
        try
        {
            Application.EnableVisualStyles();
            var dlg = new ApplyDialog("GameCrashDiag", "",
                "The interface language changes after a restart. Restart now?", "Yes", "No", false, DialogResult.No);
            dlg.Shown += delegate
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(600);
                Application.DoEvents();
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(dlg.Width, dlg.Height))
                    {
                        dlg.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, dlg.Width, dlg.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                dlg.Close();
            };
            Application.Run(dlg);
            return 0;
        }
        catch { return 1; }
    }

    private static int UpdShot(string path)
    {
        try
        {
            Application.EnableVisualStyles();
            // 用真实语言资源渲染，截图才能反映用户看到的界面
            var dlg = new ApplyDialog(I18n.T("AppTitle", "GameCrashDiag"),
                I18n.L("本地版本比发布版新", "Local build is newer than the latest release"),
                I18n.L("当前版本：", "Current version: ") + "v7.50\r\n" +
                I18n.L("发布版本：", "Released version: ") + "v7.49\r\n\r\n" +
                I18n.L("（本地预览版，未发布到 GitHub）", "(local preview build, not published to GitHub)"),
                I18n.L("确定", "OK"), "", true, DialogResult.Cancel);
            dlg.Shown += delegate
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(600);
                Application.DoEvents();
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(dlg.Width, dlg.Height))
                    {
                        dlg.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, dlg.Width, dlg.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                dlg.Close();
            };
            Application.Run(dlg);
            return 0;
        }
        catch { return 1; }
    }

    private static int GpuRecShot(string path)
    {
        try
        {
            Application.EnableVisualStyles();
            GpuControl.Init(AppDomain.CurrentDomain.BaseDirectory);
            var r = Recommender.GpuClockCap(AppDomain.CurrentDomain.BaseDirectory);
            var dlg = new ApplyDialog("推荐值（显卡频率上限）", "推荐上限 " + r.CapMhz + " MHz",
                "依据：\r\n" + r.Reason + "\r\n\r\n点「应用」把这组值填进输入框；点「取消」保持不变。", "应用", "取消");
            dlg.Shown += delegate
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(800);
                Application.DoEvents();
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(dlg.Width, dlg.Height))
                    {
                        dlg.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, dlg.Width, dlg.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                dlg.Close();
            };
            Application.Run(dlg);
            return 0;
        }
        catch { return 1; }
    }

    private static int RecShot(string path)
    {
        try
        {
            Application.EnableVisualStyles();
            CpuPower.Init(AppDomain.CurrentDomain.BaseDirectory);
            var form = new RecommendForm(AppDomain.CurrentDomain.BaseDirectory, new System.Collections.Generic.List<string> { "bf6" });
            form.Shown += delegate
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(1200);
                Application.DoEvents();
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                form.Close();
            };
            Application.Run(form);
            return 0;
        }
        catch { return 1; }
    }

    private static int CpuPlShot(string path)
    {
        try
        {
            Application.EnableVisualStyles();
            CpuPower.Init(AppDomain.CurrentDomain.BaseDirectory);
            var form = new CpuPowerForm(true, CpuPower.GamePl1, CpuPower.GamePl2, CpuPower.IdlePl1, CpuPower.IdlePl2, "bf6");
            form.Shown += delegate
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(800);
                Application.DoEvents();
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                form.Close();
            };
            Application.Run(form);
            return 0;
        }
        catch { return 1; }
    }

    private static int PickShot(string path)
    {
        try
        {
            Application.EnableVisualStyles();
            GameCatalog.Init(AppDomain.CurrentDomain.BaseDirectory);
            var form = new GamePickerForm(new string[] { "bf6" });
            form.Shown += delegate
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(1500);
                Application.DoEvents();
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { }
                form.Close();
            };
            Application.Run(form);
            return 0;
        }
        catch { return 1; }
    }

    private static int GpuCtlShot(string path)
    {
        try { Application.EnableVisualStyles(); } catch { }
        try
        {
            using (var f = new GpuControlForm(false, "helper", 1800, 0, "1", "2", true, "", false))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new System.Drawing.Point(200, 120);
                f.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(400);
                Application.DoEvents();
                System.Drawing.Rectangle b = f.Bounds;
                using (var bmp = new System.Drawing.Bitmap(b.Width, b.Height))
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(b.Left, b.Top, 0, 0, new System.Drawing.Size(b.Width, b.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                f.Close();
                Say("对话框截图: " + path + "  (" + b.Width + "x" + b.Height + ")");
            }
            return 0;
        }
        catch (Exception ex) { Say("截图失败: " + ex.Message); return 1; }
    }

    private static int AwakeShot(string path)
    {
        try { Application.EnableVisualStyles(); } catch { }
        try
        {
            using (var f = new AwakeSettingsForm(true, 5, true))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new System.Drawing.Point(200, 200);
                f.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(400);
                Application.DoEvents();
                System.Drawing.Rectangle b = f.Bounds;
                using (var bmp = new System.Drawing.Bitmap(b.Width, b.Height))
                using (var g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(b.Left, b.Top, 0, 0, new System.Drawing.Size(b.Width, b.Height));
                    bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                }
                f.Close();
                Say("对话框截图: " + path + "  (" + b.Width + "x" + b.Height + ")");
            }
            return 0;
        }
        catch (Exception ex) { Say("截图失败: " + ex.Message); return 1; }
    }
    /// <summary>Read-only status query; safe while the tray instance owns the mutex.</summary>
    private static int ReadOnlyStatus()
    {
        try { Say(StatusLine.Build()); }
        catch (Exception ex) { Say("{\"error\":\"" + ex.Message.Replace('"', ' ') + "\"}"); }
        return 0;
    }

    /// <summary>Read-only power/EC summary; safe while the tray instance is running.</summary>
    private static int ReadOnlyPowerEvents()
    {
        PowerEvents pe = PowerEvents.Collect(DateTime.Now.AddHours(-24));
        Say("统计最近 24 小时的电源/EC/显卡事件：");
        Say("  EC 超时: " + pe.EcTimeouts + "   临界电量: " + pe.CriticalBattery +
            "   低电量: " + pe.LowBattery + "   睡眠: " + pe.SleepCount +
            "   非正常关机: " + pe.UnexpectedShutdown + "   显卡报错: " + pe.GpuFaults);
        Say("  有问题: " + pe.HasProblem);
        Say(pe.Summary());
        if (pe.HasProblem) Say("  提示文案: " + pe.WarnText());
        return 0;
    }

    private static int Headless(bool selfTest, int collectSeconds)
    {
        int selfFails = selfTest ? SelfTests.Run(Root) : 0;

        bool nv = Nvml.Init();
        Say("NVML: " + (nv ? "OK  " + Nvml.DeviceName : "unavailable - " + Nvml.LastError));
        var cpu = new CpuSampler();
        cpu.Prime();
        Thread.Sleep(600);
        if (!nv)
        {
            if (selfTest) { Say("NVML 不可用，跳过采样检查"); return selfFails; }
            return 2;
        }

        if (selfTest)
        {
            double t, p, mu, mt; int cs, cm, ug, um; string ps; ulong th;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < 20; k++) Nvml.Read(out t, out p, out cs, out cm, out ug, out um, out mu, out mt, out ps, out th);
            watch.Stop();
            double ms = watch.Elapsed.TotalMilliseconds / 20.0;
            int mhz, load, active, total; double ram;
            cpu.Read(out mhz, out load, out active, out total, out ram);
            Nvml.Read(out t, out p, out cs, out cm, out ug, out um, out mu, out mt, out ps, out th);
            Say(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "GPU  {0}: {1:N1}C  {2:N1}W  {3}/{4}MHz  占用{5}%  显存{6:N0}/{7:N0}MB  {8}",
                Nvml.DeviceName, t, p, cs, cm, ug, mu, mt, ps));
            Say(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "CPU  {0}MHz  占用{1}%  活跃{2}/{3}  内存{4}%", mhz, load, active, total, ram));
            Say(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "单次采样耗时: {0:N2} ms（nvidia-smi 版本约 106 ms）", ms));
            cpu.Dispose(); Nvml.Shutdown();
            return selfFails;
        }

        string dir = Path.Combine(Root, "logs", "v6test");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "v6-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
        File.WriteAllText(file,
            "时间,GPU温度,GPU功耗,GPU核心频率,GPU显存频率,GPU占用,显存占用,显存已用,电源状态,降频掩码,CPU温度,CPU频率,CPU占用,活跃核心,总核心,内存占用" + Environment.NewLine,
            new UTF8Encoding(false));
        int count = 0;
        var end = DateTime.Now.AddSeconds(collectSeconds);
        while (DateTime.Now < end)
        {
            double t, p, mu, mt; int cs, cm, ug, um; string ps; ulong th;
            if (!Nvml.Read(out t, out p, out cs, out cm, out ug, out um, out mu, out mt, out ps, out th)) break;
            int mhz, load, active, total; double ram;
            cpu.Read(out mhz, out load, out active, out total, out ram);
            string line = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0},{1:0.00},{2:0.00},{3},{4},{5},{6},{7},{8},{9:X16},0,{10},{11},{12},{13},{14}",
                DateTime.Now.ToString("HH:mm:ss"), t, p, cs, cm, ug, um, (long)mu, ps, th, mhz, load, active, total, ram);
            File.AppendAllText(file, line + Environment.NewLine, new UTF8Encoding(false));
            count++;
            Thread.Sleep(500);
        }
        Say("写入 " + count + " 行 → " + file);
        cpu.Dispose(); Nvml.Shutdown();
        return 0;
    }
}

internal static class Native
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetProcessDPIAwareNative();

    [System.Runtime.InteropServices.DllImport("shcore.dll")]
    private static extern int GetProcessDpiAwareness(IntPtr process, out int value);

    public static void SetProcessDPIAware()
    {
        try { SetProcessDPIAwareNative(); } catch { }
    }

    public static string GetAwareness()
    {
        try
        {
            int v;
            GetProcessDpiAwareness(IntPtr.Zero, out v);
            return v.ToString();
        }
        catch (Exception ex) { return "unknown: " + ex.Message; }
    }
}
