using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Windows.Forms;

// Main window: same layout as the PowerShell build, but compiled C#.
public sealed class MainForm : Form
{
    // ── palette (same as v5) ──
    private static readonly Color CBg = Color.FromArgb(24, 24, 28);
    private static readonly Color CCard = Color.FromArgb(34, 34, 40);
    private static readonly Color CGrid = Color.FromArgb(48, 48, 58);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(138, 138, 152);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);
    private static readonly Color CWarn = Color.FromArgb(232, 176, 74);
    private static readonly Color CBad = Color.FromArgb(232, 92, 92);
    private static readonly Color CPower = Color.FromArgb(90, 155, 220);
    private static readonly Color CFreq = Color.FromArgb(150, 130, 220);

    public const string AppVersion = "v8.2.0-alpha2";

    private readonly float _dpi;
    private readonly string _root;
    private readonly string _tag;
    private readonly Storage _store;
    private readonly CpuSampler _cpu = new CpuSampler();
    private Timer _timer;

    // history buffers
    private readonly List<DateTime> _tTime = new List<DateTime>();
    private readonly List<double> _gTemp = new List<double>();
    private readonly List<double> _gPower = new List<double>();
    private readonly List<DateTime> _cTime = new List<DateTime>();
    private readonly List<double> _cTemp = new List<double>();
    private readonly List<double> _cFreq = new List<double>();
    private readonly List<Marker> _markers = new List<Marker>();

    private int _maxPoints = 43200;
    private int _spanPts = 600;
    private int _shiftPts = 0;
    private bool _followLive = true;

    private double _lastCpuTemp = 0;
    private double _cpuHotspot = 0;
    private bool _sysMeasured;
    private double _sysChargeW;
    private string _cpuTempSource = "";
    private double _cpuPower;
    private string _gameFeatures = "";
    private DateTime _featureCheck = DateTime.MinValue;
    private bool _tsRunning = true;
    private DateTime _tsChecked = DateTime.MinValue;
    private int _lastCpuFreq = 0;
    private DateTime _cpuTempAt = DateTime.MinValue;

    // controls
    private Label _lblGpuName, _lblStatus, _lblDetail, _lblStats, _lblHint, _lblVer, _lblCpuName, _lblTitle, _lblTs;
    private UpdateChip _chipUpdate;
    private SupportBar _supportBar;
    private TabHeader _tabs, _expTabs;
    private Panel _expPage, _expList;
    private Label _expSummary;
    private bool _switching;
    private Label _tip;
    private ToolStripItem _miStart;
    private Label[] _unitLabels;
    private Label _valTemp, _valPower, _valClock, _valUtil;
    private Label _valCpuTemp, _valCpuClock, _valCpuUtil, _valCpuCores;
    private PictureBox _chart, _cpuChart;
    private Panel _barTrack, _barThumb;
    private NotifyIcon _tray;
    private TrayTipForm _trayTip;
    private double _lastGpuTemp, _lastGpuPower;
    private DateTime _trayDiag = DateTime.MinValue;
    private bool _tipWasVisible;
    private DateTime _lastSampleAt = DateTime.MinValue;
    private System.Threading.Timer _stallWatch;
    private DateTime _lastSampleFail = DateTime.MinValue;
    private DateTime _trayHoverAt = DateTime.MinValue;
    private ToolStripMenuItem _miMaintEnter, _miMaintExit;
    private int _gpuFaultSeen = -1;
    private int _gpuFaultCount;
    private DateTime _gpuFaultCheck = DateTime.MinValue;
    private ContextMenuStrip _trayMenu;
    private ContextMenuStrip _menu;
    private Bitmap _bmpFront, _bmpBack, _bmpCpuFront, _bmpCpuBack;
    private DateTime _lastDrawAt = DateTime.MinValue;
    private int _lastDrawTotal = -1;
    private int _hoverGpu = -1, _hoverCpu = -1;
    private int _lastHoverGpu = -1, _lastHoverCpu = -1;
    private DateTime _lastHoverDraw = DateTime.MinValue;
    // 滚动条拖动
    private bool _barDrag;
    private int _barDragX;
    private int _barDragLeft;
    private bool _exitFlag;

    // game mode
    private GameDetect.Hit _game;
    private DateTime _gameStart = DateTime.Now;
    private bool _suppressActivation;      // 有游戏在跑时，显示窗口但不抢焦点
    private DateTime _lastShowFromTray = DateTime.MinValue;
    private DateTime _scanAt = DateTime.MinValue;
    private readonly List<string> _tail = new List<string>();
    private int _powerCapCount;
    private int _lastClock;
    private int _lastUtil;
    private double _lastGpuPowerW;
    private int _sessionCount;
    private double _ramGb;
    // 温度基线：不打游戏时累积，游戏内对比
    private readonly SessionStats _stats = new SessionStats();
    private double _idleGpuSum, _idleCpuSum;
    private int _idleCount;
    private double _gameGpuSum, _gameCpuSum, _gameGpuMax;
    private int _gameCount;

    public MainForm(string root, string tag, bool startHidden = false)
    {
        _root = root;
        _tag = tag;
        // 先关掉自动缩放，再设尺寸；否则 WinForms 会按 DPI 反向缩放一次
        AutoScaleMode = AutoScaleMode.None;
        AutoScaleDimensions = new SizeF(96f, 96f);
        // 必须在有窗口句柄/桌面 DC 上取 DPI，控件未创建时拿到的是 96
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _dpi = g.DpiX / 96f;
        if (_dpi < 1f) _dpi = 1f;

        _store = new Storage(root);
        PowerCalibration.Init(root);
        Mitigation.Init(root);
        DataSchema.Ensure(root);
        if (!string.IsNullOrEmpty(DataSchema.Warning)) LogLine("schema: " + DataSchema.Warning);
        GpuMode.Detect();
        GpuResetWatch.Start(root);
        try
        {
            int cleaned = _store.CleanupLogs(30, 500L * 1024 * 1024);
            if (cleaned > 0) LogLine("log cleanup: removed " + cleaned + " file(s)");
        }
        catch { }
        Text = I18n.T("AppTitle", "游戏崩溃诊断器") + (string.IsNullOrEmpty(tag) ? "" : "  [" + tag + "]");
        ClientSize = new Size(S(760), S(620));
        MinimumSize = new Size(S(760), S(620));
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = CBg;
        ForeColor = CText;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        DoubleBuffered = true;
        Font = new Font("Microsoft YaHei UI", 9f);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        ErrorCodes.Load(_root, I18n.Code);
        BuildUi();
        LoadRules();
        LoadLastSessionBanner();
        ApplyDarkTitleBar();

        // 启动 4 秒后把托盘图标设为"固定显示"，否则 Windows 11 会把它塞进隐藏区
        var promote = new Timer();
        promote.Interval = 4000;
        promote.Tick += (s, e) => { promote.Stop(); promote.Dispose(); PromoteTrayIcon(); };
        promote.Start();

        _timer = new Timer();
        _timer.Interval = 2000;          // 无游戏时 2 秒一次，进游戏后切回 500ms
        _timer.Tick += (s, e) => Tick();

        // 卡死看门狗：UI 线程被驱动调用卡住时，Tick 会停，但进程还活着。
        // 独立线程每 20 秒看一眼最后采样时间，超过 90 秒没有任何采样就写日志并强制结束自己，
        // 交给计划任务（每 5 分钟）重新拉起。
        _lastSampleAt = DateTime.Now;
        _stallWatch = new System.Threading.Timer(_ => CheckStall(), null, 20000, 20000);


        LogHook = LogLine;
        LogLine("form load, tag=" + _tag);
        LogLine("ui: dpi=" + _dpi + " client=" + ClientSize.Width + "x" + ClientSize.Height);
        try
        {
            // 手动启动就代表用户想用它 → 清掉"用户主动退出"的标记
            string pause = Path.Combine(_root, "data", "pause.txt");
            if (File.Exists(pause)) File.Delete(pause);

            // 上次如果是异常结束（崩溃/被杀），running.flag 还在 → 记一笔，方便追溯
            string running = Path.Combine(_root, "data", "running.flag");
            if (File.Exists(running))
            {
                string when = "";
                try { when = File.ReadAllText(running, System.Text.Encoding.UTF8).Trim(); } catch { }
                LogLine("previous run ended without a clean exit" + (when.Length > 0 ? " (" + when + ")" : ""));
            }
            File.WriteAllText(running, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), System.Text.Encoding.UTF8);
        }
        catch { }
        Load += (s, e) =>
        {
            // 句柄创建后 WinForms 会按 DPI 再缩放一次，这里强制回到设计尺寸
            if (ClientSize.Width != S(760)) ClientSize = new Size(S(760), S(620));
            if (startHidden) BeginInvoke(new Action(HideToTray));
            _cpu.Prime();
            try
            {
                if (MaintenanceMode.IsActive(_root))
                {
                    _lblHint.Text = I18n.L("维护模式：监控与 CPU 温度采集已暂停（PawnIO 已释放）；更新完成后在设置中退出维护模式。",
                                           "Maintenance mode: monitoring and CPU temperature sampling are paused (PawnIO released); exit from Settings when done.");
                    _lblHint.ForeColor = Color.FromArgb(232, 150, 70);
                }
            }
            catch { }
            try
            {
                _nvmlSamplePath = Path.Combine(_root, "data", "nvml-sample.txt");
                _gpuLhmSamplePath = Path.Combine(_root, "data", "gpu-lhm-sample.txt");
                if (!GpuMode.IsIGpu) EnsureNvmlHelper();
                DisplayGuard.Init(_root);
        GpuHogs.Init(_root);
        GameCatalog.Init(_root);
        CpuPower.Init(_root);
        GpuControl.GameSkipped += OnGpuGameSkipped;
        GpuControl.Init(_root);
        PowerProfile.Init(_root);
        TempArchive.Init(_root);
        WebPanel.Init(_root);
                _awakeTimer = new System.Threading.Timer(
                    _ => { try { DisplayGuard.Tick(DateTime.Now); } catch { } }, null, 4000, 10000);
            }
            catch { }
            RestoreHistory();
            _store.StartLog("system", 500);
            _timer.Start();
        StartAutoUpdateCheck();
        };
        FormClosing += OnClosing;
        Resize += (s, e) => { if (WindowState == FormWindowState.Minimized) HideToTray(); };
    }

    public float DpiScale { get { return _dpi; } }

    private int S(float v) { return (int)Math.Round(v * _dpi); }

    // ── layout ──────────────────────────────────────────────────
    private void BuildUi()
    {
        var btnMenu = new Button();
        btnMenu.Text = "☰";
        btnMenu.Font = new Font("Segoe UI Symbol", 13f);
        btnMenu.FlatStyle = FlatStyle.Flat;
        btnMenu.FlatAppearance.BorderSize = 0;
        btnMenu.ForeColor = CText;
        btnMenu.BackColor = CCard;
        btnMenu.Bounds = new Rectangle(S(6), S(8), S(38), S(34));
        Controls.Add(btnMenu);

        _lblTitle = MakeLabel(I18n.T("AppTitle", "游戏崩溃诊断器"), new Point(S(52), S(2)), 17f, CDim, true);
        _lblGpuName = MakeLabel("GPU", new Point(S(8), S(38)), 9.5f, CDim, false);
        _lblGpuName.AutoSize = false;
        _lblGpuName.Size = new Size(S(560), S(20));
        _lblGpuName.AutoEllipsis = true;
        _lblStatus = MakeLabel("● --", new Point(S(620), S(12)), 9f, CAccent, false);
        _lblStatus.AutoSize = false;
        _lblStatus.Size = new Size(S(134), S(22));
        _lblStatus.TextAlign = ContentAlignment.MiddleRight;

        _chipUpdate = new UpdateChip(_dpi);
        _chipUpdate.Location = new Point(S(420), S(12));
        _chipUpdate.Visible = false;
        _chipUpdate.Click += (s, e) =>
        {
            try
            {
                string url = !string.IsNullOrEmpty(_updateHtmlUrl) ? _updateHtmlUrl : Updater.PageUrl;
                System.Diagnostics.Process.Start(url);
            }
            catch { }
        };
        Controls.Add(_chipUpdate);
        _chipUpdate.BringToFront();
        _lblCpuName = MakeLabel("CPU", new Point(S(8), S(250)), 10f, CDim, false);

        // GPU cards
        var cardTemp = MakeCard(S(6), S(66));
        var cardPower = MakeCard(S(196), S(66));
        var cardClock = MakeCard(S(386), S(66));
        var cardUtil = MakeCard(S(576), S(66));
        var cardCpuTemp = MakeCard(S(6), S(270));
        var cardCpuClock = MakeCard(S(196), S(270));
        var cardCpuUtil = MakeCard(S(386), S(270));
        var cardCores = MakeCard(S(576), S(270));

        _valTemp = MakeBigValue(cardTemp);
        _valPower = MakeBigValue(cardPower);
        _valClock = MakeBigValue(cardClock);
        _valUtil = MakeBigValue(cardUtil);
        _valCpuTemp = MakeBigValue(cardCpuTemp);
        _valCpuClock = MakeBigValue(cardCpuClock);
        _valCpuUtil = MakeBigValue(cardCpuUtil);
        _valCpuCores = MakeBigValue(cardCores);

        AddCardText(cardTemp, I18n.T("CardTemp", "温度"), "°C", 146);
        AddCardText(cardPower, I18n.T("CardPower", "功耗"), "W", 146);
        AddCardText(cardClock, I18n.T("CardClock", "核心频率"), "MHz", 140);
        AddCardText(cardUtil, I18n.T("CardUtil", "GPU 占用"), "%", 150);
        AddCardText(cardCpuTemp, I18n.T("CardCpuTemp", "CPU 温度"), "°C", 146);
        AddCardText(cardCpuClock, I18n.T("CardCpuClock", "CPU 频率"), "MHz", 136);
        AddCardText(cardCpuUtil, I18n.T("CardCpuUtil", "CPU 占用"), "%", 150);
        AddCardText(cardCores, I18n.T("CardCores", "活跃核心"), "", 150);

        _chart = MakeChart(S(6), S(146), true);
        _cpuChart = MakeChart(S(6), S(350), false);

        // scrollbar
        _barTrack = new Panel();
        _barTrack.BackColor = Color.FromArgb(68, 68, 82);
        _barTrack.Bounds = new Rectangle(S(6), S(450), S(748), S(12));
        _barThumb = new Panel();
        _barThumb.BackColor = Color.FromArgb(152, 152, 172);
        _barThumb.Bounds = new Rectangle(0, S(2), S(120), S(8));
        _barTrack.Controls.Add(_barThumb);
        Controls.Add(_barTrack);

        // 拖动手柄
        _barThumb.Cursor = Cursors.Hand;
        _barThumb.MouseDown += (s, e) =>
        {
            _barDrag = true;
            _barDragX = Cursor.Position.X;
            _barDragLeft = _barThumb.Left;
            _barThumb.BackColor = Color.FromArgb(190, 190, 210);
        };
        _barThumb.MouseMove += (s, e) =>
        {
            if (!_barDrag) return;
            int travel = Math.Max(1, _barTrack.Width - _barThumb.Width);
            int dx = Cursor.Position.X - _barDragX;
            int left = _barDragLeft + dx;
            if (left < 0) left = 0;
            if (left > travel) left = travel;
            _barThumb.Left = left;
            SetShiftFromThumb();
        };
        _barThumb.MouseUp += (s, e) =>
        {
            if (!_barDrag) return;
            _barDrag = false;
            _barThumb.BackColor = Color.FromArgb(152, 152, 172);
            Draw();
        };

        // 点击轨道空白处直接跳转
        _barTrack.MouseDown += (s, e) =>
        {
            int travel = Math.Max(1, _barTrack.Width - _barThumb.Width);
            int left = e.X - _barThumb.Width / 2;
            if (left < 0) left = 0;
            if (left > travel) left = travel;
            _barThumb.Left = left;
            SetShiftFromThumb();
            Draw();
        };

        // 鼠标滚轮在图上左右翻
        _chart.MouseWheel += (s, e) => ShiftView(e.Delta > 0 ? 1 : -1);
        _cpuChart.MouseWheel += (s, e) => ShiftView(e.Delta > 0 ? 1 : -1);

        _lblDetail = MakeLabel("", new Point(S(6), S(470)), 9f, CDim, false);
        _lblDetail.AutoSize = false;
        _lblDetail.Size = new Size(S(748), S(20));
        _lblDetail.AutoEllipsis = true;

        _lblTs = MakeLabel("", new Point(S(350), S(578)), 8f, CDim, false);
        _lblTs.AutoSize = false;
        _lblTs.Size = new Size(S(240), S(18));
        _lblTs.TextAlign = ContentAlignment.MiddleRight;
        _lblTs.AutoEllipsis = true;
        _lblTs.BackColor = Color.Transparent;
        var tsTip = new ToolTip();
        tsTip.SetToolTip(_lblTs, I18n.L("ThrottleStop 未运行时，CPU 功耗墙由主板控制（约 200W），长时间高负载可能触发高温关机。\n点击「性能与游戏 → CPU 功耗限制」可以下载并启用它。",
                                        "Without ThrottleStop the CPU power wall is left to the firmware (~200 W); long heavy loads can shut the machine down.\nUse 性能与游戏 -> CPU 功耗限制 to download and enable it."));
        _lblStats = MakeLabel("", new Point(S(6), S(494)), 9f, CDim, false);
        _lblHint = MakeLabel("", new Point(S(6), S(518)), 9f, CDim, false);
        _lblVer = MakeLabel("", new Point(S(8), S(578)), 8f, Color.FromArgb(96, 96, 108), false);
        _lblSrc = MakeLabel("", new Point(S(600), S(578)), 8f, CAccent, true);

        // 底部支持条：捐赠 + 项目主页，可隐藏（对应 DDU 底部那种做法，但不做第三方广告）
        try
        {
            _supportBar = SupportBar.Create(_root, ShowDonate);
            if (_supportBar != null)
            {
                _supportBar.Location = new Point(S(8), ClientSize.Height - _supportBar.Height - S(4));
                _supportBar.Width = ClientSize.Width - S(16);
                _supportBar.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
                Controls.Add(_supportBar);
                _supportBar.BringToFront();
            }
        }
        catch { }

        try { _tsRunning = Process.GetProcessesByName("ThrottleStop").Length > 0; } catch { }
        if (_lblTs != null) _lblTs.Text = _tsRunning ? "" : I18n.L("ThrottleStop 未常驻（按需调用）", "ThrottleStop idle (used on demand)");

        _tip = new Label();
        _tip.AutoSize = true;
        _tip.Visible = false;
        _tip.BackColor = Color.FromArgb(44, 44, 52);
        _tip.ForeColor = Color.FromArgb(226, 226, 234);
        _tip.Font = new Font("Microsoft YaHei UI", 9f);
        _tip.Padding = new Padding(S(6), S(3), S(6), S(3));
        _tip.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_tip);

        // ── 菜单结构（v7.03 重新分组）──────────────────────────────
        // 顶部两个高频操作常驻，其余按用途收进子菜单
        _menu = new ContextMenuStrip();
        _miStart = _menu.Items.Add(I18n.T("MenuStart", "开始记录"));
        _miStart.Click += (s, e) => ToggleLogging();
        var miMain = _menu.Items.Add(I18n.L("打开主窗口", "Open main window"));
        miMain.Click += (s, e) => ShowFromTray();
        _menu.Items.Add(new ToolStripSeparator());

        // ── 数据与报告 ─────────────────────────────────────────────
        var mData = new ToolStripMenuItem(I18n.L("数据与报告", "Data / reports"));
        _menu.Items.Add(mData);
        var dLog = mData.DropDown.Items.Add(I18n.T("MenuLogs", "打开数据目录"));
        dLog.Click += (s, e) => OpenPath(_store.LogDir);
        var dLast = mData.DropDown.Items.Add(I18n.T("MenuLastReport", "打开最近一份报告"));
        dLast.Click += (s, e) => OpenLatestReport();
        var dRep = mData.DropDown.Items.Add(I18n.L("打开报告目录（崩溃 / 对局）", "Open reports folder (crashes / matches)"));
        dRep.Click += (s, e) => OpenPath(Path.Combine(_root, "reports"));
        var dDiag = mData.DropDown.Items.Add(I18n.T("MenuDiag", "诊断报告"));
        dDiag.Click += (s, e) => ShowDiagnosis();
        var dDump = mData.DropDown.Items.Add(I18n.L("解析崩溃转储（.mdmp）…", "Parse crash dump (.mdmp)..."));
        dDump.Click += (s, e) => ParseDumpInteractive();
        var dStats = mData.DropDown.Items.Add(I18n.L("对局统计与建议（全部记录）…", "Session statistics & advice (all sessions)..."));
        dStats.Click += (s, e) =>
        {
            try
            {
                using (var dlg = new TextDialog(I18n.L("对局统计与建议", "Session statistics & advice"),
                                                SessionAnalysis.Report(_root), false, null))
                    dlg.ShowDialog(this);
            }
            catch { }
        };
        var dGpu = mData.DropDown.Items.Add(I18n.T("MenuGpuFaults", "显卡报错统计（TDR / SM 异常）"));
        dGpu.Click += (s, e) =>
        {
            var dlg2 = new TextDialog(I18n.L("显卡报错统计", "GPU fault report"), PowerEvents.GpuFaultReport(24), false, null);
            dlg2.ShowDialog(this);
        };
        var dTemp = mData.DropDown.Items.Add(I18n.L("温度档案（每天一行）", "Temperature archive (one row per day)"));
        dTemp.Click += (s, e) => OpenTempArchive();
        mData.DropDown.Items.Add(new ToolStripSeparator());
        var dClear = new ToolStripMenuItem(I18n.T("MenuClear", "清空数据"));
        mData.DropDown.Items.Add(dClear);
        var dClearChart = dClear.DropDown.Items.Add(I18n.T("ClearChart", "清空曲线（只清屏幕上的）"));
        dClearChart.Click += (s, e) =>
        {
            _tTime.Clear(); _gTemp.Clear(); _gPower.Clear();
            _cTime.Clear(); _cTemp.Clear(); _cFreq.Clear();
            _sessionCount = 0;
            Draw();
        };
        var dClearAll = dClear.DropDown.Items.Add(I18n.T("ClearAll", "清空全部历史（删 logs / reports）"));
        dClearAll.Click += (s, e) => ClearAllData();

        // ── 查看 ───────────────────────────────────────────────────
        var mView = new ToolStripMenuItem(I18n.L("查看", "View"));
        _menu.Items.Add(mView);
        var vWeb = mView.DropDown.Items.Add(I18n.L("监控页面（手机 / 浏览器）", "Monitor page (phone / browser)"));
        var vWebCfg = mView.DropDown.Items.Add(I18n.L("监控页面设置…（端口 / 开关）", "Web page settings… (port / on-off)"));
        vWebCfg.Click += (s, e) => ShowWebPanelSettings();
        vWeb.Click += (s, e) => OpenWebPanel();
        var vApi = mView.DropDown.Items.Add(I18n.T("MenuStatusApi", "状态接口说明（-Status）"));
        vApi.Click += (s, e) => ShowStatusApi();

        // ── 性能与游戏 ─────────────────────────────────────────────
        var mPerf = new ToolStripMenuItem(I18n.L("性能与游戏", "Performance / games"));
        _menu.Items.Add(mPerf);
        _miGpuControl = (ToolStripMenuItem)mPerf.DropDown.Items.Add(I18n.L("显卡控制…", "GPU control…"));
        _miGpuControl.Click += (s, e) => ShowGpuControlSettings();
        _miCpuPower = (ToolStripMenuItem)mPerf.DropDown.Items.Add(I18n.L("CPU 功耗限制…", "CPU power limit…"));
        _miCpuPower.Click += (s, e) => ShowCpuPowerSettings();
        _miPowerProfile = (ToolStripMenuItem)mPerf.DropDown.Items.Add(I18n.L("电源 / CPU…", "Power / CPU…"));
        _miPowerProfile.Click += (s, e) => ShowPowerProfileSettings();
        _miGpuHogs = (ToolStripMenuItem)mPerf.DropDown.Items.Add(I18n.L("游戏时清理后台 GPU 占用…", "Free GPU hogs while gaming…"));
        _miGpuHogs.Click += (s, e) => ShowGpuHogsSettings();
        RefreshCpuPowerMenu();

        // ── 屏幕与启动 ─────────────────────────────────────────────
        var mScreen = new ToolStripMenuItem(I18n.L("屏幕与启动", "Display / startup"));
        _menu.Items.Add(mScreen);
        _miAwakeStatus = (ToolStripMenuItem)mScreen.DropDown.Items.Add(I18n.L("关屏：读取中", "Screen off: reading…"));
        _miAwakeStatus.Enabled = false;
        var miAwakeMin = new ToolStripMenuItem(I18n.L("关屏时间", "Screen-off time"));
        mScreen.DropDown.Items.Add(miAwakeMin);
        _miAwakeMin = miAwakeMin;
        var miOff = miAwakeMin.DropDown.Items.Add(I18n.L("关闭（永不关屏）", "Off (never turn the screen off)"));
        miOff.Click += (s, e) => { DisplayGuard.Apply(false, DisplayGuard.Minutes, DisplayGuard.SilentFullscreenOff); RefreshAwakeMenu(); };
        miAwakeMin.DropDown.Items.Add(new ToolStripSeparator());
        int[] minuteChoices = new int[] { 1, 2, 3, 5, 10, 15, 20, 30, 45, 60 };
        foreach (int mm in minuteChoices)
        {
            int captured = mm;
            var mi = miAwakeMin.DropDown.Items.Add(captured + I18n.L(" 分钟", " min"));
            mi.Click += (s, e) => { DisplayGuard.Apply(true, captured, DisplayGuard.SilentFullscreenOff); RefreshAwakeMenu(); };
        }
        miAwakeMin.DropDown.Items.Add(new ToolStripSeparator());
        var miAwakeCustom = miAwakeMin.DropDown.Items.Add(I18n.L("其他设置…（开关 / 秒数 / 静音全屏）", "Other settings… (on/off / seconds / silent fullscreen)"));
        miAwakeCustom.Click += (s, e) => ShowAwakeSettings();
        mScreen.DropDown.Items.Add(new ToolStripSeparator());
        _miAutoStart = (ToolStripMenuItem)mScreen.DropDown.Items.Add(I18n.T("MenuAuto", "开机自动启动"));
        _miAutoStart.Click += (s, e) => ToggleAutoStart(_miAutoStart);

        // ── 工具 ───────────────────────────────────────────────────
        var mTools = new ToolStripMenuItem(I18n.L("工具", "Tools"));
        _menu.Items.Add(mTools);
        var tDx = mTools.DropDown.Items.Add(I18n.T("MenuDx", "DirectX 检查"));
        tDx.Click += (s, e) => ShowDirectX();
        var tTemp = mTools.DropDown.Items.Add(I18n.L("温度来源说明（CPU 温度准不准）", "CPU temperature source"));
        tTemp.Click += (s, e) => ShowTempSourceHelp();
        var tThermal = mTools.DropDown.Items.Add(I18n.L("散热体检（60 秒负载）", "Cooling check (60 s load)"));
        tThermal.Click += (s, e) => RunThermalCheck();
        var tShader = mTools.DropDown.Items.Add(I18n.L("清理着色器缓存…", "Clear shader cache..."));
        tShader.Click += (s, e) => ShowShaderCache();
        var tMitReset = mTools.DropDown.Items.Add(I18n.L("缓解档位：恢复 L0（GPU 1700MHz / CPU 45-60W）", "Mitigation: restore L0 (GPU 1700MHz / CPU 45-60W)"));
        tMitReset.Click += (s, e) => StepMitigation(-99);
        var tMitOff = mTools.DropDown.Items.Add(I18n.L("缓解档位：关闭全部限制（GPU + CPU 恢复原配）", "Mitigation: turn off all limits (GPU + CPU back to stock)"));
        tMitOff.Click += (s, e) => DisableAllLimits();
        var tStab = mTools.DropDown.Items.Add(I18n.L("显卡驱动 / 系统图形设置检查（TDR / HAGS / MPO）", "GPU driver / Windows graphics settings check (TDR / HAGS / MPO)"));
        tStab.Click += (s, e) => ShowStabilityCheck();
        var tVram = mTools.DropDown.Items.Add(I18n.L("显存占用…", "VRAM usage…"));
        tVram.Click += (s, e) => ShowVramDialog();

        var tGameCfg = mTools.DropDown.Items.Add(I18n.L("游戏配置记录…", "Game config records..."));
        tGameCfg.Click += (s, e) =>
        {
            try
            {
                using (var dlg = new TextDialog(I18n.L("游戏配置记录", "Game config records"),
                                                GameConfigLog.Table(_root, 100), false, null))
                    dlg.ShowDialog(this);
            }
            catch { }
        };

        var tChanges = mTools.DropDown.Items.Add(I18n.L("设置变更记录…", "Setting change log..."));
        tChanges.Click += (s, e) =>
        {
            try
            {
                using (var dlg = new TextDialog(I18n.L("设置变更记录", "Setting change log"),
                                                ChangeLog.Table(_root, 200), false, null))
                    dlg.ShowDialog(this);
            }
            catch { }
        };

        var tCodes = mTools.DropDown.Items.Add(I18n.L("错误码对照表", "Error codes"));
        tCodes.Click += (s, e) =>
        {
            var dlgCodes = new TextDialog(I18n.L("错误码对照表", "Error code reference"), ErrorCodes.Table(), false, null);
            dlgCodes.ShowDialog(this);
        };

        // ── 底部：语言 / 更新 / 关于 / 卸载 / 退出 ──────────────────
        _menu.Items.Add(new ToolStripSeparator());
        var miLang = new ToolStripMenuItem(I18n.T("MenuLang", "语言 / Language"));
        _menu.Items.Add(miLang);
        // 语言按 Steam 语言占比排序；当前语言置顶并打勾
        string[] langCodes = { "en-US", "zh-CN", "ru-RU", "es-ES", "pt-BR", "de-DE", "ja-JP", "fr-FR", "tr-TR", "ko-KR", "zh-TW" };
        string[] langNames = { "English", "简体中文", "Русский", "Español", "Português (Brasil)", "Deutsch",
                               "日本語", "Français", "Türkçe", "한국어", "繁體中文" };
        string curLang = I18n.Code ?? "zh-CN";
        var langOrder = new System.Collections.Generic.List<int>();
        for (int i = 0; i < langCodes.Length; i++) if (langCodes[i] == curLang) langOrder.Add(i);
        for (int i = 0; i < langCodes.Length; i++) if (langCodes[i] != curLang) langOrder.Add(i);
        for (int k = 0; k < langOrder.Count; k++)
        {
            int idx = langOrder[k];
            string code = langCodes[idx];
            string label = langNames[idx] + (code == curLang ? "   ✓" : "");
            var item = miLang.DropDown.Items.Add(label);
            item.Click += (s, e) => SwitchLanguage(code);
            if (k == 0) miLang.DropDown.Items.Add(new ToolStripSeparator());
        }
        var miSettings = new ToolStripMenuItem(I18n.L("设置", "Settings"));
        _menu.Items.Add(miSettings);

        _miMaintEnter = new ToolStripMenuItem(I18n.L("维护模式（暂停监控，释放 PawnIO）…", "Maintenance mode (pause monitoring, release PawnIO)..."));
        _miMaintEnter.Click += (s, e) => EnterMaintenanceMode();
        miSettings.DropDown.Items.Add(_miMaintEnter);
        _miMaintExit = new ToolStripMenuItem(I18n.L("退出维护模式（恢复监控）", "Exit maintenance mode (resume monitoring)"));
        _miMaintExit.Click += (s, e) => ExitMaintenanceMode();
        miSettings.DropDown.Items.Add(_miMaintExit);

        var miCpuTemp = new ToolStripMenuItem(I18n.L("CPU 温度不准确？（安装 PawnIO）…", "CPU temperature inaccurate? (install PawnIO)..."));
        miCpuTemp.Click += (s, e) => ShowCpuTempHelp();
        miSettings.DropDown.Items.Add(miCpuTemp);

        var miSupportBar = new ToolStripMenuItem(I18n.L("显示支持栏", "Show support bar"));
        miSupportBar.CheckOnClick = true;
        miSupportBar.Checked = _supportBar != null;      // 默认显示
        miSupportBar.CheckedChanged += (s, e) =>
        {
            try { SetSupportBarVisible(miSupportBar.Checked); } catch { }
        };
        miSettings.DropDown.Items.Add(miSupportBar);

        _miUpdate = _menu.Items.Add(I18n.T("MenuUpdate", "检查更新"));
        var miUpdate = _miUpdate;
        miUpdate.Click += (s, e) => CheckUpdates();
        var miDonate = _menu.Items.Add(I18n.L("支持开发者…", "Support the developer…"));
        miDonate.Click += (s, e) => ShowDonate();
        var miAbout = _menu.Items.Add(I18n.T("MenuAbout", "关于"));
        miAbout.Click += (s, e) => ShowAbout();
        _menu.Items.Add(new ToolStripSeparator());
        var miUninst = _menu.Items.Add(I18n.L("卸载本程序", "Uninstall"));
        miUninst.Click += (s, e) => RunUninstaller();
        var miExit = _menu.Items.Add(I18n.T("TrayExit", "退出"));
        miExit.Click += (s, e) => { _exitFlag = true; Close(); };

        // 启动 25 秒后自动检查更新（每天一次，失败静默）
        LoadUpdateBadge();

        var updateTimer = new System.Windows.Forms.Timer();
        updateTimer.Interval = 25000;
        updateTimer.Tick += (s, e) => { updateTimer.Stop(); AutoCheckUpdate(); };
        updateTimer.Start();

        _menu.Opening += (s, e) =>
        {
            RefreshAwakeMenu();
            RefreshGpuControlMenu();
            RefreshPowerProfileMenu();
            RefreshCpuPowerMenu();
            RefreshUpdateMenu();
            RefreshAutoStartMenu();
            try
            {
                bool maint = MaintenanceMode.IsActive(_root);
                if (_miMaintEnter != null) _miMaintEnter.Enabled = !maint;
                if (_miMaintExit != null) _miMaintExit.Enabled = maint;
            }
            catch { }
        };

        btnMenu.Click += (s, e) => _menu.Show(btnMenu, new Point(0, btnMenu.Height));

        _tray = new NotifyIcon();
        _tray.BalloonTipClicked += (s, e) =>
        {
            try
            {
                string url = !string.IsNullOrEmpty(_updateHtmlUrl) ? _updateHtmlUrl : Updater.PageUrl;
                System.Diagnostics.Process.Start(url);
            }
            catch { }
        };
        try
        {
            string icoFile = Path.Combine(_root, "app.ico");
            if (File.Exists(icoFile)) _tray.Icon = new Icon(icoFile);
        }
        catch { }
        if (_tray.Icon == null)
        {
            try { _tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        }
        if (_tray.Icon == null)
        {
            _tray.Icon = SystemIcons.Application;
            LogLine("tray icon fallback to system icon");
        }
        LogLine("tray initialised, icon=" + (_tray.Icon != null ? _tray.Icon.Width + "x" + _tray.Icon.Height : "null"));
        _tray.Text = "";          // 原生提示留空，只显示我们自己的两行彩色浮窗
        _tray.Visible = true;
        // 托盘温度用原生提示（NotifyIcon.Text）显示；这里不再挂 MouseMove 弹自定义浮窗，
        // 否则会出现"一行原生提示 + 两行自绘浮窗"两个框，而且 Win11 上会误触发。
        _tray.DoubleClick += (s, e) => ShowFromTray();
        _tray.MouseClick += (s, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowFromTray();   // 右键菜单由 ContextMenuStrip 自动处理
        };
        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add(I18n.T("TrayShow", "显示")).Click += (s, e) => ShowFromTray();
        trayMenu.Items.Add(I18n.T("TrayExit", "退出")).Click += (s, e) => { _exitFlag = true; Close(); };
        trayMenu.ShowImageMargin = false;
        _trayMenu = trayMenu;

        // v8：两个页签（实时监控 / 调参实验），实验页是叠加层，主页控件不动
        _lblTitle.Visible = false;
        _tabs = new TabHeader(new string[] { I18n.L("实时监控", "Live monitor"), I18n.L("调参实验", "Experiments") }, _dpi);
        _tabs.Location = new Point(S(52), S(8));
        _tabs.Selected += OnTabSelected;
        Controls.Add(_tabs);
        BuildExperimentPage();

        _timer = new Timer();
        _timer.Interval = 2000;      // 无游戏时 2 秒一次；进游戏由 SetSampleInterval 切到 500ms
    }

    private void OnTabSelected(int i)
    {
        if (_switching) return;
        _switching = true;
        try
        {
            if (_tabs != null) _tabs.SetIndex(i);
            if (_expTabs != null) _expTabs.SetIndex(i);
            if (_expPage != null)
            {
                _expPage.Visible = i == 1;
                if (i == 1) { _expPage.BringToFront(); RefreshExperimentPage(); }
            }
            // 主页面图表下方的时间轴拖动条，在实验页必须藏起来（之前会透出来横在列表中间）
            if (_barTrack != null) _barTrack.Visible = i == 0;
        }
        catch { }
        finally { _switching = false; }
    }

    /// <summary>v8 的调参实验页：先做外壳，数据逻辑随后补。</summary>
    private Panel _cmpBaseCard, _cmpExpCard;
    private Label _cmpGame, _cmpBaseTitle, _cmpBaseBody, _cmpExpTitle, _cmpExpBody, _cmpVerdict, _cmpConf;
    private Button _btnKeep, _btnRollback, _btnRetest;
    private Label _cmpHistory;
    private Button _btnHistPrev, _btnHistNext;
    private int _cmpRecordIndex = -1;
    private int _cmpSessionIndex = -1;
    private readonly List<SessionBook.Row> _expRows = new List<SessionBook.Row>();

    private sealed class CmpRecord
    {
        public DateTime Time;
        public string Game = "", Base = "", Exp = "", Action = "", Verdict = "", Confidence = "";
    }
    private int _expScroll;
    private bool _expDrag;
    private int _expDragOffset;
    private string _cmpBaseKey = "", _cmpExpKey = "", _cmpVerdictText = "", _cmpConfText = "";

    private void BuildExperimentPage()
    {
        _expPage = new Panel();
        _expPage.BackColor = Color.FromArgb(14, 14, 18);   // 不透明：否则主页面控件会透出来
        _expPage.Dock = DockStyle.Fill;
        _expPage.BackColor = Color.FromArgb(23, 23, 28);
        _expPage.Visible = false;

        _expTabs = new TabHeader(new string[] { I18n.L("实时监控", "Live monitor"), I18n.L("调参实验", "Experiments") }, _dpi);
        _expTabs.Location = new Point(S(52), S(8));
        _expTabs.SetIndex(1);
        _expTabs.Selected += OnTabSelected;
        _expPage.Controls.Add(_expTabs);

        var title = new Label();
        title.Text = I18n.L("调参实验", "Tuning experiments");
        title.Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold);
        title.ForeColor = Color.FromArgb(220, 220, 232);
        title.AutoSize = true;
        title.Location = new Point(S(16), S(46));
        _expPage.Controls.Add(title);

        _cmpGame = new Label();
        _cmpGame.AutoSize = false;
        _cmpGame.Location = new Point(S(16), S(82));
        _cmpGame.Size = new Size(S(728), S(20));
        _cmpGame.Font = new Font("Microsoft YaHei UI", 9.5f);
        _cmpGame.ForeColor = Color.FromArgb(140, 140, 155);
        _expPage.Controls.Add(_cmpGame);

        _cmpBaseCard = MakeCompareCard(S(16), S(108), out _cmpBaseTitle, out _cmpBaseBody);
        _cmpExpCard = MakeCompareCard(S(392), S(108), out _cmpExpTitle, out _cmpExpBody);

        _cmpVerdict = new Label();
        _cmpVerdict.AutoSize = false;
        _cmpVerdict.Location = new Point(S(16), S(238));
        _cmpVerdict.Size = new Size(S(728), S(38));
        _cmpVerdict.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
        _cmpVerdict.ForeColor = Color.FromArgb(86, 214, 178);
        _expPage.Controls.Add(_cmpVerdict);

        _cmpConf = new Label();
        _cmpConf.AutoSize = false;
        _cmpConf.Location = new Point(S(16), S(278));
        _cmpConf.Size = new Size(S(728), S(20));
        _cmpConf.Font = new Font("Microsoft YaHei UI", 9f);
        _cmpConf.ForeColor = Color.FromArgb(150, 150, 165);
        _expPage.Controls.Add(_cmpConf);

        _btnKeep = MakeSmallButton(I18n.L("保留此档", "Keep this"), S(16), S(304), (s, e) => OnKeepProfile());
        _btnRollback = MakeSmallButton(I18n.L("回滚一档", "Step back"), S(150), S(304), (s, e) => OnRollbackProfile());
        _btnRetest = MakeSmallButton(I18n.L("再测一局", "Test again"), S(284), S(304), (s, e) => OnRetest());
        MakeSmallButton(I18n.L("统计与建议", "Stats & advice"), S(418), S(304), (s, e) =>
        {
            try
            {
                using (var dlg = new TextDialog(I18n.L("对局统计与建议", "Session statistics & advice"),
                                                SessionAnalysis.Report(_root), false, null))
                    dlg.ShowDialog(this);
            }
            catch { }
        });

        _btnHistPrev = new Button();
        _btnHistPrev.Text = "◀";
        _btnHistPrev.Bounds = new Rectangle(S(16), S(337), S(24), S(22));
        _btnHistPrev.FlatStyle = FlatStyle.Flat;
        _btnHistPrev.FlatAppearance.BorderColor = Color.FromArgb(60, 60, 74);
        _btnHistPrev.BackColor = Color.FromArgb(32, 32, 42);
        _btnHistPrev.ForeColor = Color.FromArgb(200, 200, 214);
        _btnHistPrev.Font = new Font("Segoe UI Symbol", 8f);
        _btnHistPrev.Click += (s, e) => CycleConclusion(-1);
        _expPage.Controls.Add(_btnHistPrev);

        _btnHistNext = new Button();
        _btnHistNext.Text = "▶";
        _btnHistNext.Bounds = new Rectangle(S(42), S(337), S(24), S(22));
        _btnHistNext.FlatStyle = FlatStyle.Flat;
        _btnHistNext.FlatAppearance.BorderColor = Color.FromArgb(60, 60, 74);
        _btnHistNext.BackColor = Color.FromArgb(32, 32, 42);
        _btnHistNext.ForeColor = Color.FromArgb(200, 200, 214);
        _btnHistNext.Font = new Font("Segoe UI Symbol", 8f);
        _btnHistNext.Click += (s, e) => CycleConclusion(1);
        _expPage.Controls.Add(_btnHistNext);

        _cmpHistory = new Label();
        _cmpHistory.AutoSize = false;
        _cmpHistory.Location = new Point(S(72), S(340));
        _cmpHistory.Size = new Size(S(672), S(20));
        _cmpHistory.Font = new Font("Microsoft YaHei UI", 8.5f);
        _cmpHistory.ForeColor = Color.FromArgb(130, 130, 145);
        _expPage.Controls.Add(_cmpHistory);

        _expList = new Panel();
        _expList.Location = new Point(S(16), S(364));
        _expList.Size = new Size(S(728), S(28) * 8 + S(6));
        _expList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _expList.BackColor = Color.FromArgb(22, 22, 29);
        _expList.AutoScroll = false;      // 8 行放得下，不要任何滚动条
        _expList.MouseDown += (s, e) =>
        {
            if (_expRows.Count == 0) return;

            // 先处理翻页箭头 / 滚动条，避免它们被当成"点击某一行"
            if (_expRows.Count > 8)
            {
                if (ExpArrowRect(true).Contains(e.Location)) { ScrollExp(-8); return; }
                if (ExpArrowRect(false).Contains(e.Location)) { ScrollExp(8); return; }
                Rectangle thumb = ExpThumbRect();
                Rectangle track = ExpTrackRect();
                if (thumb.Contains(e.Location))
                {
                    _expDrag = true;
                    _expDragOffset = e.Y - thumb.Top;
                    return;
                }
                if (track.Contains(e.Location))
                {
                    int travel = Math.Max(1, track.Height - thumb.Height);
                    double frac = Math.Max(0, Math.Min(1, (e.Y - track.Top - thumb.Height / 2) / (double)travel));
                    _expScroll = (int)Math.Round(frac * Math.Max(1, _expRows.Count - 8));
                    _expList.Invalidate();
                    return;
                }
            }

            if (e.X >= _expList.Width - S(12)) return;   // 最右侧留给滚动条
            int rowH = S(28);
            if (e.Y >= S(4) && e.Y < S(4) + rowH * 8)
            {
                int row = (e.Y - S(4)) / rowH;
                int idx = _expScroll + row;
                if (idx >= 0 && idx < _expRows.Count)
                {
                    _cmpSessionIndex = idx;
                    RefreshExperimentPage();
                }
            }
        };
        _expList.MouseMove += (s, e) =>
        {
            if (!_expDrag || _expRows.Count <= 8) return;
            Rectangle track = ExpTrackRect();
            Rectangle thumb = ExpThumbRect();
            int travel = Math.Max(1, track.Height - thumb.Height);
            int top = e.Y - _expDragOffset - track.Top;
            double frac = Math.Max(0, Math.Min(1, top / (double)travel));
            _expScroll = (int)Math.Round(frac * Math.Max(1, _expRows.Count - 8));
            _expList.Invalidate();
        };
        _expList.MouseUp += (s, e) => { _expDrag = false; };
        _expList.MouseCaptureChanged += (s, e) => { _expDrag = false; };

        _expList.Paint += (s, e) => PaintSessionRows(e.Graphics);
        // 鼠标在列表上时用滚轮翻页；面板本身拿不到焦点，所以挂在窗口上
        MouseWheel += (s, e) =>
        {
            try
            {
                if (_expPage == null || !_expPage.Visible) return;
                Point pt = _expList.PointToClient(Cursor.Position);
                if (_expList.ClientRectangle.Contains(pt)) ScrollExp(-e.Delta / 120);
            }
            catch { }
        };
        _expList.MouseEnter += (s, e) => { try { _expList.Focus(); } catch { } };
        _expPage.Controls.Add(_expList);

        _expPage.Resize += (a, b) =>
        {
            try
            {
                _expList.Width = Math.Max(S(200), _expPage.Width - S(32));
            }
            catch { }
        };

        Controls.Add(_expPage);
    }

    private Panel MakeCompareCard(int x, int y, out Label title, out Label body)
    {
        var card = new Panel();
        card.Bounds = new Rectangle(x, y, S(356), S(120));
        card.BackColor = Color.FromArgb(30, 30, 38);
        _expPage.Controls.Add(card);

        var t = new Label();
        t.AutoSize = false;
        t.Bounds = new Rectangle(S(10), S(8), S(336), S(20));
        t.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        t.ForeColor = Color.FromArgb(170, 170, 185);
        card.Controls.Add(t);

        var b = new Label();
        b.AutoSize = false;
        b.Bounds = new Rectangle(S(10), S(32), S(336), S(80));
        b.Font = new Font("Microsoft YaHei UI", 9f);
        b.ForeColor = Color.FromArgb(205, 205, 218);
        card.Controls.Add(b);

        title = t;
        body = b;
        return card;
    }

    private Button MakeSmallButton(string text, int x, int y, EventHandler onClick)
    {
        var btn = new Button();
        btn.Text = text;
        btn.Bounds = new Rectangle(x, y, S(120), S(30));
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderColor = Color.FromArgb(60, 60, 74);
        btn.BackColor = Color.FromArgb(32, 32, 42);
        btn.ForeColor = Color.FromArgb(214, 214, 226);
        btn.Click += onClick;
        _expPage.Controls.Add(btn);
        return btn;
    }

    private void OnKeepProfile()
    {
        try
        {
            string path = Path.Combine(_root, "data", "experiments.log");
            File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  keep  L" + Mitigation.Current + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
        AppendConclusion("keep");
        UiBox.Show(I18n.L("已记录：保留当前档位。下次换档时这里会自动重新对比。",
                          "Recorded: keeping the current profile. The comparison resets when you change it."), Text);
    }

    private void OnRollbackProfile()
    {
        try
        {
            int level = Mitigation.Current;
            if (level > 0)
            {
                Mitigation.Apply(level - 1, "rollback (experiments page)");
                AppendConclusion("rollback");
                UiBox.Show(I18n.L("已回滚一档，下一局生效。", "Stepped back one level - it applies from the next session."), Text);
            }
            else
            {
                UiBox.Show(I18n.L("已经是 L0，没有更低的档位了。", "Already at L0 - there is no lower level."), Text);
            }
        }
        catch (Exception ex) { UiBox.Show(ex.Message, Text); }
        RefreshExperimentPage();
    }

    private void AppendConclusion(string action)
    {
        try
        {
            string path = Path.Combine(_root, "data", "experiments.csv");
            if (!File.Exists(path))
                File.WriteAllText(path, "# time|game|base|experiment|action|verdict|confidence" + Environment.NewLine,
                    new UTF8Encoding(false));
            string line = string.Join("|", new string[] {
                DateTime.Now.ToString("yyyy-MM-dd HH:mm"), _cmpExpKey, _cmpBaseKey, _cmpExpKey,
                action, _cmpVerdictText, _cmpConfText });
            File.AppendAllText(path, line + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
    }

    private List<CmpRecord> LoadCmpRecords()
    {
        var list = new List<CmpRecord>();
        try
        {
            string path = Path.Combine(_root, "data", "experiments.csv");
            if (!File.Exists(path)) return list;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string s = raw.Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                string[] p = s.Split('|');
                if (p.Length < 7) continue;
                DateTime at;
                if (!DateTime.TryParse(p[0], out at)) continue;
                var rec = new CmpRecord();
                rec.Time = at; rec.Game = p[1]; rec.Base = p[2]; rec.Exp = p[3];
                rec.Action = p[4]; rec.Verdict = p[5]; rec.Confidence = p[6];
                list.Add(rec);
            }
        }
        catch { }
        return list;
    }

    private void CycleConclusion(int delta)
    {
        try
        {
            if (_expRows.Count == 0) return;
            // -1 = 当前（最新一局）；0 = 最新一局；1.. = 更早的对局
            int count = _expRows.Count + 1;
            int pos = _cmpSessionIndex + 1;
            // ◀ = 更早（current → 最新一局 → 更早…）；▶ = 更新（回到 current）
            pos = ((pos - delta) % count + count) % count;
            _cmpSessionIndex = pos - 1;
            RefreshExperimentPage();
        }
        catch { }
    }

    private void ShowSelectedConclusion(List<SessionBook.Row> rows)
    {
        // 列表 = 每一局游戏记录（新→旧）；默认 -1 表示"当前"（最新一局）
        if (_expRows.Count == 0)
        {
            _cmpHistory.Text = "";
            _btnHistPrev.Enabled = _btnHistNext.Enabled = false;
            return;
        }
        if (_cmpSessionIndex >= _expRows.Count) _cmpSessionIndex = -1;
        _btnHistPrev.Enabled = _btnHistNext.Enabled = true;
        if (_cmpSessionIndex < 0)
        {
            _cmpHistory.Text = string.Format(I18n.L("最近记录：当前 · 共 {0} 局（◀ ▶ 或点下方某一行）",
                                                    "Recent: current · {0} sessions (◀ ▶ or click a row)"), _expRows.Count);
            _btnKeep.Enabled = true;
            _btnRollback.Enabled = Mitigation.Current > 0;
            _btnRetest.Enabled = true;
            return;
        }

        SessionBook.Row s = _expRows[_cmpSessionIndex];
        string game = s.Game;
        string driver = s.Driver;
        string expKey = ProfileOf(s);
        DateTime at = s.When;

        var rowsAt = new List<SessionBook.Row>();
        foreach (var r in rows)
        {
            if (!string.Equals(r.Game, game, StringComparison.OrdinalIgnoreCase)) continue;
            if (r.When > at) continue;
            if (r.Minutes < 3) continue;
            if (!string.IsNullOrEmpty(driver) && !string.IsNullOrEmpty(r.Driver) &&
                !string.Equals(r.Driver, driver, StringComparison.OrdinalIgnoreCase)) continue;
            rowsAt.Add(r);
        }
        var expRows = new List<SessionBook.Row>();
        foreach (var r in rowsAt) if (ProfileOf(r) == expKey) expRows.Add(r);

        // 基线 = 这一局之前最近一个不同的档位
        string baseKey = "";
        DateTime baseAt = DateTime.MinValue;
        foreach (var r in rowsAt)
        {
            if (r.When >= at) continue;
            if (ProfileOf(r) == expKey) continue;
            if (r.When > baseAt) { baseAt = r.When; baseKey = ProfileOf(r); }
        }
        var baseRows = new List<SessionBook.Row>();
        foreach (var r in rowsAt)
        {
            if (ProfileOf(r) == baseKey) baseRows.Add(r);
            else if (r.When >= at && ProfileOf(r) == baseKey) baseRows.Add(r);
        }

        _cmpHistory.Text = string.Format(I18n.L("最近记录 {0}/{1} · {2} · {3} · {4}",
                                                "Recent {0}/{1} · {2} · {3} · {4}"),
            _cmpSessionIndex + 1, _expRows.Count, at.ToString("MM-dd HH:mm"), expKey,
            s.Crash ? I18n.L("崩溃", "crash") : I18n.L("正常", "clean"));
        _cmpGame.Text = string.Format(I18n.L("{0} · 记录 {1} · 驱动 {2} · 实验档 {3}", "{0} · record {1} · driver {2} · profile {3}"),
                                      game, at.ToString("MM-dd HH:mm"),
                                      string.IsNullOrEmpty(driver) ? "-" : driver, expKey);
        _cmpBaseTitle.Text = baseRows.Count == 0 ? I18n.L("基线（无）", "Baseline (none)") : I18n.L("基线 ", "Baseline ") + baseKey;
        _cmpExpTitle.Text = I18n.L("实验 ", "Experiment ") + expKey;
        _cmpBaseBody.Text = baseRows.Count == 0
            ? I18n.L("这一局之前还没有可对比的档位", "No earlier profile to compare at that point")
            : Summary(baseRows);
        _cmpExpBody.Text = Summary(expRows);

        int expCrashes = CountCrashes(expRows);
        int baseCrashes = CountCrashes(baseRows);
        double expMin = TotalMinutes(expRows);
        int expSessions = expRows.Count;
        string verdict;
        if (baseRows.Count == 0)
            verdict = I18n.L("还没有对比档位 —— 换个设置再跑一局", "No baseline yet - change a setting and play another session");
        else if (expCrashes == 0 && baseCrashes > 0)
            verdict = string.Format(I18n.L("保留 {0} —— 本档 0 崩溃", "Keep {0} - no crashes at this profile"), expKey);
        else if (expCrashes > 0 && baseCrashes == 0)
            verdict = string.Format(I18n.L("建议回滚到 {0}", "Step back to {0}"), baseKey);
        else if (expCrashes == 0 && baseCrashes == 0)
            verdict = I18n.L("两档都没崩，样本还不足以下结论", "Neither profile crashed - not enough data to conclude");
        else
            verdict = I18n.L("两档都出现过崩溃，建议再降一档", "Both profiles crashed - consider stepping down again");
        int needSessions = Math.Max(0, 2 - expSessions);
        string conf = expMin >= 90 && expSessions >= 4 ? I18n.L("置信度：高", "Confidence: high")
                    : expMin >= 30 && expSessions >= 2 ? I18n.L("置信度：中", "Confidence: medium")
                    : string.Format(I18n.L("置信度：低（再跑 {0} 局或 {1} 分钟）",
                                           "Confidence: low ({0} more sessions or {1} min)"),
                                    Math.Max(1, needSessions), Math.Max(0, (int)Math.Ceiling(30 - expMin)));
        _cmpVerdict.Text = verdict;
        _cmpConf.Text = conf;
        _cmpBaseKey = baseKey; _cmpExpKey = expKey;
        _cmpVerdictText = verdict; _cmpConfText = conf;

        // 查看历史记录时不允许直接改档
        _btnKeep.Enabled = false;
        _btnRollback.Enabled = false;
        _btnRetest.Enabled = false;
    }

    private string RecentConclusions()
    {
        try
        {
            string path = Path.Combine(_root, "data", "experiments.csv");
            if (!File.Exists(path)) return "";
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            var sb = new StringBuilder();
            int shown = 0;
            for (int i = lines.Length - 1; i >= 0 && shown < 2; i--)
            {
                string s = lines[i].Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                string[] p = s.Split('|');
                if (p.Length < 7) continue;
                if (shown > 0) sb.Append("   ·   ");
                sb.Append(p[0]).Append("  ").Append(p[4] == "keep" ? I18n.L("保留", "kept") : I18n.L("回滚", "stepped back"));
                shown++;
            }
            return sb.Length > 0 ? I18n.L("最近结论：", "Recent: ") + sb.ToString() : "";
        }
        catch { return ""; }
    }

    private string PendingExperimentPath { get { return Path.Combine(_root, "data", "experiment-pending.txt"); } }

    private void OnRetest()
    {
        try
        {
            if (File.Exists(PendingExperimentPath))
            {
                File.Delete(PendingExperimentPath);
                _lblHint.Text = I18n.L("已取消本轮实验标记。", "Experiment mark cancelled.");
                _lblHint.ForeColor = CDim;
                RefreshExperimentPage();
                return;
            }

            Directory.CreateDirectory(Path.Combine(_root, "data"));
            File.WriteAllText(PendingExperimentPath,
                _cmpExpKey + "|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                new UTF8Encoding(false));
            LogLine("experiment pending: " + _cmpExpKey);
        }
        catch { }

        OnTabSelected(0);
        _lblHint.Text = I18n.L("实验已标记：保持当前设置进游戏跑一局，结束后回「调参实验」看对比。",
                               "Experiment marked: play a session with the current settings, then check Experiments.");
        _lblHint.ForeColor = CAccent;
    }

    /// <summary>把 profile.csv 里最近的对局和两档对比画到实验页。</summary>
    private void RefreshExperimentPage()
    {
        if (_expList == null || _cmpVerdict == null) return;
        try
        {
            _expList.Controls.Clear();
            var rows = SessionBook.Read(_root);
            if (rows.Count == 0)
            {
                _cmpGame.Text = I18n.L("还没有对局数据", "No sessions yet");
                _cmpBaseTitle.Text = I18n.L("基线", "Baseline");
                _cmpExpTitle.Text = I18n.L("实验", "Experiment");
                _cmpBaseBody.Text = _cmpExpBody.Text = "-";
                _cmpVerdict.Text = I18n.L("玩一局后这里会出现第一条记录", "Play one session and the first record appears");
                _cmpConf.Text = "";
                _btnKeep.Enabled = _btnRollback.Enabled = false;
                return;
            }

            SessionBook.Row latest = rows[rows.Count - 1];
            string expKey = ProfileOf(latest);
            var sameGame = new List<SessionBook.Row>();
            foreach (SessionBook.Row r in rows)
            {
                if (!string.Equals(r.Game, latest.Game, StringComparison.OrdinalIgnoreCase)) continue;
                if (r.Minutes < 3) continue;     // 忽略菜单/闪退造成的几秒会话
                if (!string.IsNullOrEmpty(r.Driver) && !string.IsNullOrEmpty(latest.Driver) &&
                    !string.Equals(r.Driver, latest.Driver, StringComparison.OrdinalIgnoreCase)) continue;
                sameGame.Add(r);
            }

            var groups = new List<KeyValuePair<string, List<SessionBook.Row>>>();
            foreach (SessionBook.Row r in sameGame)
            {
                string key = ProfileOf(r);
                var hit = groups.Find(g => g.Key == key);
                if (hit.Value == null) { hit = new KeyValuePair<string, List<SessionBook.Row>>(key, new List<SessionBook.Row>()); groups.Add(hit); }
                hit.Value.Add(r);
            }

            List<SessionBook.Row> expRows = null;
            foreach (var g in groups) if (g.Key == expKey) expRows = g.Value;
            if (expRows == null) expRows = new List<SessionBook.Row>();

            List<SessionBook.Row> baseRows = null;
            string baseKey = "";
            DateTime baseLatest = DateTime.MinValue;
            foreach (var g in groups)
            {
                if (g.Key == expKey) continue;
                DateTime last = DateTime.MinValue;
                foreach (SessionBook.Row r in g.Value) if (r.When > last) last = r.When;
                if (last > baseLatest) { baseLatest = last; baseRows = g.Value; baseKey = g.Key; }
            }

            _cmpGame.Text = string.Format(I18n.L("{0} · 驱动 {1} · 实验档 {2}", "{0} · driver {1} · profile {2}"),
                                          latest.Game, string.IsNullOrEmpty(latest.Driver) ? "-" : latest.Driver, expKey);
            _cmpBaseTitle.Text = (baseRows == null ? I18n.L("基线（无）", "Baseline (none)") : I18n.L("基线 ", "Baseline ") + baseKey);
            _cmpExpTitle.Text = I18n.L("实验 ", "Experiment ") + expKey;
            _cmpBaseBody.Text = baseRows == null
                ? I18n.L("还没有可对比的旧档位", "No earlier profile to compare")
                : Summary(baseRows);
            _cmpExpBody.Text = Summary(expRows);

            int expCrashes = CountCrashes(expRows);
            int baseCrashes = CountCrashes(baseRows);
            double expMin = TotalMinutes(expRows);
            int expSessions = expRows.Count;

            string verdict;
            if (baseRows == null)
                verdict = I18n.L("还没有对比档位 —— 换个设置再跑一局", "No baseline yet - change a setting and play another session");
            else if (expCrashes == 0 && baseCrashes > 0)
                verdict = string.Format(I18n.L("保留 {0} —— 本档 0 崩溃", "Keep {0} - no crashes at this profile"), expKey);
            else if (expCrashes > 0 && baseCrashes == 0)
                verdict = string.Format(I18n.L("建议回滚到 {0}", "Step back to {0}"), baseKey);
            else if (expCrashes == 0 && baseCrashes == 0)
                verdict = I18n.L("两档都没崩，样本还不足以下结论", "Neither profile crashed - not enough data to conclude");
            else
                verdict = I18n.L("两档都出现过崩溃，建议再降一档", "Both profiles crashed - consider stepping down again");
            _cmpVerdict.Text = verdict;
            _cmpBaseKey = baseKey;
            _cmpExpKey = expKey;
            _cmpVerdictText = verdict;

            int needSessions = Math.Max(0, 2 - expSessions);
            string conf = expMin >= 90 && expSessions >= 4 ? I18n.L("置信度：高", "Confidence: high")
                        : expMin >= 30 && expSessions >= 2 ? I18n.L("置信度：中", "Confidence: medium")
                        : string.Format(I18n.L("置信度：低（再跑 {0} 局或 {1} 分钟）",
                                               "Confidence: low ({0} more sessions or {1} min)"),
                                        Math.Max(1, needSessions), Math.Max(0, (int)Math.Ceiling(30 - expMin)));
            string pending = "";
            try
            {
                if (File.Exists(PendingExperimentPath))
                {
                    string[] pp = File.ReadAllText(PendingExperimentPath).Trim().Split('|');
                    pending = string.Format(I18n.L("实验进行中 · 保持 {0} 进游戏，结束后自动记录",
                                                    "Experiment pending · keep {0} and play; it records automatically"),
                                            pp.Length > 0 ? pp[0] : expKey);
                }
            }
            catch { }
            _cmpConf.Text = pending.Length > 0 ? conf + "    " + pending : conf;
            _cmpConfText = conf;
            _cmpHistory.Text = RecentConclusions();

            _btnKeep.Enabled = true;
            _btnRollback.Enabled = Mitigation.Current > 0;

            // 全部对局：单块自绘，滚轮翻页（每页 8 行）
            _expRows.Clear();
            for (int i = rows.Count - 1; i >= 0; i--) _expRows.Add(rows[i]);
            int maxScroll = Math.Max(0, _expRows.Count - 8);
            if (_expScroll > maxScroll) _expScroll = maxScroll;
            if (_expScroll < 0) _expScroll = 0;

            // 卡片默认显示当前（最新一局）；◀ ▶ / 点击下方行查看历史某局
            try { ShowSelectedConclusion(rows); } catch { }
            _expList.Invalidate();
        }
        catch { }

        try
        {
            _expList.AutoScroll = false;
        }
        catch { }
    }

    private void ScrollExp(int steps)
    {
        int max = Math.Max(0, _expRows.Count - 8);
        _expScroll += steps * 1;
        if (_expScroll < 0) _expScroll = 0;
        if (_expScroll > max) _expScroll = max;
        try
        {
            _expList.Invalidate();
        }
        catch { }
    }

    private void PaintSessionRows(Graphics g)
    {
        try
        {
            g.Clear(Color.FromArgb(22, 22, 29));
            int rowH = S(28);
            using (var font = new Font("Microsoft YaHei UI", 9f))
            using (var fmt = new StringFormat())
            {
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                fmt.FormatFlags = StringFormatFlags.NoWrap;
                int last = Math.Min(_expRows.Count, _expScroll + 8);
                for (int i = _expScroll; i < last; i++)
                {
                    var r = _expRows[i];
                    int row = i - _expScroll;
                    if (i == _cmpSessionIndex)
                    {
                        using (var sb2 = new SolidBrush(Color.FromArgb(36, 60, 52)))
                            g.FillRectangle(sb2, S(2), row * rowH + S(1), _expList.Width - S(10), rowH - S(2));
                    }
                    string text = string.Format("{0:MM-dd HH:mm}   {1}   {2:0} 分钟   {3}   {4}   GPU {5:0}°C / CPU {6:0}°C",
                        r.When, r.Game, r.Minutes, ProfileOf(r),
                        r.Crash ? I18n.L("崩溃", "crash") : I18n.L("正常", "clean"),
                        r.GpuMax, r.CpuMax);
                    using (var brush = new SolidBrush(r.Crash ? Color.FromArgb(232, 92, 92) : Color.FromArgb(190, 190, 202)))
                        g.DrawString(text, font, brush, new RectangleF(S(8), row * rowH + S(4), _expList.Width - S(16), rowH), fmt);
                }

                if (_expRows.Count > 8)
                {
                    int total = _expRows.Count;
                    int trackX = _expList.Width - S(6);
                    int trackH = _expList.Height - S(8);
                    using (var tb = new SolidBrush(Color.FromArgb(45, 45, 56)))
                        g.FillRectangle(tb, trackX, S(4), S(4), trackH);
                    int thumbH = Math.Max(S(28), (int)(trackH * 8.0 / total));
                    int travel = Math.Max(1, trackH - thumbH);
                    int pos = (int)Math.Round(travel * (_expScroll / (double)Math.Max(1, total - 8)));
                    using (var th = new SolidBrush(Color.FromArgb(140, 140, 160)))
                        g.FillRectangle(th, trackX, S(4) + pos, S(4), thumbH);
                    using (var f2 = new Font("Microsoft YaHei UI", 8f))
                    using (var b2 = new SolidBrush(Color.FromArgb(150, 150, 168)))
                    using (var fa = new Font("Segoe UI Symbol", 9f))
                    {
                        var cf = new StringFormat();
                        cf.Alignment = StringAlignment.Center;
                        Rectangle cr = new Rectangle(_expList.Width - S(150), _expList.Height - S(22), S(96), S(18));
                        g.DrawString((_expScroll + 1) + "-" + last + " / " + total, f2, b2, cr, cf);
                        cf.Dispose();
                        Rectangle la = ExpArrowRect(true);
                        Rectangle ra = ExpArrowRect(false);
                        g.DrawString("◀", fa, b2, la.X, la.Y);
                        g.DrawString("▶", fa, b2, ra.X, ra.Y);
                    }
                }
            }
        }
        catch { }
    }

    private Rectangle ExpArrowRect(bool left)
    {
        return left
            ? new Rectangle(_expList.Width - S(170), _expList.Height - S(24), S(20), S(20))
            : new Rectangle(_expList.Width - S(28), _expList.Height - S(24), S(20), S(20));
    }

    private Rectangle ExpTrackRect()
    {
        return new Rectangle(_expList.Width - S(6), S(4), S(4), Math.Max(S(40), _expList.Height - S(8)));
    }

    private Rectangle ExpThumbRect()
    {
        int total = _expRows.Count;
        if (total <= 8) return Rectangle.Empty;
        Rectangle t = ExpTrackRect();
        int thumbH = Math.Max(S(28), (int)(t.Height * 8.0 / total));
        int travel = Math.Max(1, t.Height - thumbH);
        int pos = (int)Math.Round(travel * (_expScroll / (double)Math.Max(1, total - 8)));
        return new Rectangle(t.X, t.Y + pos, t.Width, thumbH);
    }

    private static string ProfileOf(SessionBook.Row r)
    {
        return !string.IsNullOrEmpty(r.Profile) ? r.Profile
             : ("cap " + r.GpuCap + "MHz / PL " + r.Pl1 + "-" + r.Pl2 + "W");
    }

    private static int CountCrashes(List<SessionBook.Row> rows)
    {
        if (rows == null || rows.Count == 0) return 0;
        int n = 0;
        foreach (SessionBook.Row r in rows) if (r.Crash) n++;
        return n;
    }

    private static double TotalMinutes(List<SessionBook.Row> rows)
    {
        if (rows == null) return 0;
        double m = 0;
        foreach (SessionBook.Row r in rows) m += r.Minutes;
        return m;
    }

    private static string Summary(List<SessionBook.Row> rows)
    {
        if (rows == null || rows.Count == 0) return "-";
        double minutes = 0, gpuMax = 0, cpuMax = 0, pw = 0, clock = 0;
        int crashes = 0, pwCount = 0;
        foreach (SessionBook.Row r in rows)
        {
            minutes += r.Minutes;
            if (r.GpuMax > gpuMax) gpuMax = r.GpuMax;
            if (r.CpuMax > cpuMax) cpuMax = r.CpuMax;
            if (r.PowerWallPct > 0) { pw += r.PowerWallPct; pwCount++; }
            if (r.ClockMax > clock) clock = r.ClockMax;
            if (r.Crash) crashes++;
        }
        string l1 = string.Format(I18n.L("{0} 局 · {1:0} 分钟 · 崩溃 {2} 次", "{0} sessions · {1:0} min · {2} crashes"),
                                   rows.Count, minutes, crashes);
        string l2 = string.Format(I18n.L("GPU 峰值 {0:0}°C · CPU 峰值 {1:0}°C", "GPU peak {0:0}°C · CPU peak {1:0}°C"),
                                   gpuMax, cpuMax);
        string l3 = string.Format(I18n.L("功耗墙 {0} · 频率峰值 {1} MHz", "power-capped {0} · clock peak {1} MHz"),
                                   pwCount > 0 ? (pw / pwCount).ToString("0") + "%" : "-", (int)clock);

        // 最近几局的结果（✓ 正常 / ✗ 崩溃），一眼看出趋势
        var marks = new StringBuilder();
        int trendN = Math.Min(8, rows.Count);
        for (int i = 0; i < trendN; i++)
        {
            if (i > 0) marks.Append(' ');
            marks.Append(rows[rows.Count - 1 - i].Crash ? "✗" : "✓");
        }
        string l4 = string.Format(I18n.L("最近 {0} 局：{1}", "last {0}: {1}"), trendN, marks.ToString());
        string l5 = string.Format(I18n.L("崩溃率 {0:0}% · 平均 {1:0} 分钟/局", "crash rate {0:0}% · {1:0} min/session"),
                                  rows.Count > 0 ? crashes * 100.0 / rows.Count : 0,
                                  rows.Count > 0 ? minutes / rows.Count : 0);
        return l1 + "\n" + l2 + "\n" + l3 + "\n" + l4 + "\n" + l5;
    }

    private Label MakeLabel(string text, Point pos, float size, Color color, bool bold)
    {
        var l = new Label();
        l.Text = text;
        l.AutoSize = true;
        l.Location = pos;
        l.ForeColor = color;
        l.BackColor = Color.Transparent;
        l.Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
        Controls.Add(l);
        return l;
    }

    private Panel MakeCard(int x, int y)
    {
        var p = new Panel();
        p.Bounds = new Rectangle(x, y, S(178), S(74));
        p.BackColor = CCard;
        Controls.Add(p);
        return p;
    }

    private Label MakeBigValue(Panel card)
    {
        var l = new Label();
        l.Text = "--";
        l.AutoSize = true;
        l.Location = new Point(S(8), S(20));
        l.ForeColor = CAccent;
        l.BackColor = Color.Transparent;
        l.Font = new Font("Microsoft YaHei UI", 22f, FontStyle.Bold);
        card.Controls.Add(l);
        return l;
    }

    private void AddCardText(Panel card, string title, string unit, int unitX)
    {
        var t = new Label();
        t.Text = title;
        t.AutoSize = true;
        t.Location = new Point(S(10), S(5));
        t.ForeColor = CDim;
        t.BackColor = Color.Transparent;
        t.Font = new Font("Microsoft YaHei UI", 8.5f);
        card.Controls.Add(t);
        if (!string.IsNullOrEmpty(unit))
        {
            var u = new Label();
            u.Text = unit;
            u.AutoSize = true;
            u.Location = new Point(S(unitX), S(11));
            u.ForeColor = CDim;
            u.BackColor = Color.Transparent;
            u.Font = new Font("Microsoft YaHei UI", 8.5f);
            card.Controls.Add(u);
        }
    }

    private PictureBox MakeChart(int x, int y, bool isGpu)
    {
        var p = new PictureBox();
        p.Bounds = new Rectangle(x, y, S(748), S(96));
        p.BackColor = CCard;
        p.SizeMode = PictureBoxSizeMode.Normal;
        p.MouseMove += (s, e) => OnChartHover(p, e, isGpu);
        p.MouseLeave += (s, e) => { _hoverGpu = -1; _hoverCpu = -1; if (_tip != null) _tip.Visible = false; _lastDrawTotal = -1; Draw(); };
        Controls.Add(p);
        return p;
    }

    // ── data loop ───────────────────────────────────────────────
    private void Tick()
    {
        // 维护模式：完全暂停监控/记录（helper 同步释放 PawnIO）
        try { if (MaintenanceMode.IsActive(_root)) return; } catch { }
        try { TickCore(); }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "v6-tick-error.txt"), DateTime.Now.ToString("HH:mm:ss") + " " + ex); } catch { }
        }
    }

    private static readonly object _logLock = new object();
    private DateTime _lastBeat = DateTime.MinValue;

    private void LogLine(string msg)
    {
        try
        {
            lock (_logLock)
            {
                string dir = Path.Combine(_root, "data");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "session.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine,
                    new System.Text.UTF8Encoding(false));
            }
        }
        catch { }
    }

    private void TickCore()
    {
        _lastSampleAt = DateTime.Now;
        try { DisplayGuard.Tick(DateTime.Now); } catch { }
        var s = TakeSample();
        if (s.GpuTemp <= 0 && s.CpuMhz <= 0) { _lblStatus.Text = I18n.L("✕ 读取失败", "✕ Read failed"); _lblStatus.ForeColor = CBad; return; }

        int keep = _maxPoints + 600;
        _tTime.Add(s.Time); _gTemp.Add(s.GpuTemp); _gPower.Add(s.GpuPower);
        _cTime.Add(s.Time); _cTemp.Add(s.CpuTemp); _cFreq.Add(s.CpuMhz);
        if (_tTime.Count > keep)
        {
            int drop = _tTime.Count - _maxPoints;
            _tTime.RemoveRange(0, drop); _gTemp.RemoveRange(0, drop); _gPower.RemoveRange(0, drop);
            _cTime.RemoveRange(0, drop); _cTemp.RemoveRange(0, drop); _cFreq.RemoveRange(0, drop);
        }

        _store.AppendHistory(s);
        _sessionCount++;
        if ((s.Throttle & 0x1UL) != 0) _powerCapCount++;
        try
        {
            string csvLine = _store.AppendCsv(s);
            if (!string.IsNullOrEmpty(csvLine))
            {
                _tail.Add(csvLine);
                if (_tail.Count > 200) _tail.RemoveRange(0, _tail.Count - 200);
            }
        }
        catch { }
        CheckGame();

        // 整机功耗与校准：每个采样点都算，不限游戏内（电池校准往往发生在桌面）
        if (_cpuPower > 0 && s.GpuPower > 0)
        {
            double load = _cpuPower + s.GpuPower;
            double dis = PowerSense.DischargeW;
            // 放电必须大于 CPU+GPU，否则说明读数不可信（EC 偶发给个很小的值）
            bool usable = dis > load + 3;
            if (usable) PowerCalibration.Observe(_cpuPower, s.GpuPower, dis);
            double chg = PowerSense.ChargeW;
            s.SysPower = usable ? dis : (load + SysPowerOverheadW() + chg);
            _sysMeasured = usable;
            _sysChargeW = usable ? 0 : chg;
        }

        if (_game == null)
        {
            if (s.GpuTemp > 0) { _idleGpuSum += s.GpuTemp; _idleCount++; }
            if (s.CpuTemp > 0) _idleCpuSum += s.CpuTemp;
        }
        else
        {
            if (s.GpuTemp > 0) { _gameGpuSum += s.GpuTemp; if (s.GpuTemp > _gameGpuMax) _gameGpuMax = s.GpuTemp; _gameCount++; }
            if (s.CpuTemp > 0) _gameCpuSum += s.CpuTemp;
            _stats.Add(s.GpuTemp, s.GpuPower, s.ClockSm, s.UtilGpu, s.MemUsedMb,
                       s.CpuTemp, s.CpuLoad, s.CpuMhz, s.ActiveCores, s.Throttle, s.CpuPower, s.SysPower);
        }

        _lastClock = s.ClockSm;
        _lastUtil = s.UtilGpu;
        _lastGpuPowerW = s.GpuPower;
        _valTemp.Text = Fmt(s.GpuTemp, "0.0");
        _valPower.Text = Fmt(s.GpuPower, "0");
        _valClock.Text = s.ClockSm.ToString("N0");
        _valUtil.Text = s.UtilGpu.ToString();
        _valTemp.ForeColor = s.GpuTemp >= 85 ? CBad : (s.GpuTemp >= 75 ? CWarn : CAccent);

        _valCpuTemp.Text = s.CpuTemp > 0 ? Fmt(s.CpuTemp, "0") : "--";
        _valCpuClock.Text = s.CpuMhz.ToString("N0");
        _valCpuUtil.Text = s.CpuLoad.ToString();
        _valCpuCores.Text = s.ActiveCores + "/" + s.TotalCores;
        _valCpuTemp.ForeColor = s.CpuTemp >= 95 ? CBad : (s.CpuTemp >= 85 ? CWarn : CAccent);
        _valCpuUtil.ForeColor = s.CpuLoad >= 90 ? CBad : (s.CpuLoad >= 70 ? CWarn : CAccent);

        if (_ramGb <= 0) _ramGb = TotalRamGb();
        _lblDetail.Text = string.Format(I18n.L("显存 {0:N0} / {1} MB     系统内存 {2}%  {3}G/{4}G      GPU降频 {5}      性能档 {6}",
            "VRAM {0:N0} / {1} MB     System RAM {2}%  {3}G/{4}G      GPU throttle {5}      Power mode {6}"),
            s.MemUsedMb, s.MemTotalMb > 0 ? s.MemTotalMb.ToString("N0") : "--", (int)s.RamPct,
            Math.Round(s.RamPct / 100.0 * _ramGb, 1), _ramGb,
            ThrottleText(s.Throttle), PStateText(s.PState));
        if (_cpuPower > 0)
            _lblDetail.Text += string.Format(I18n.L("   ·   CPU 功耗 {0:0}W", "   ·   CPU power {0:0}W"), _cpuPower);
        if (_cpuHotspot > 0 && _lastCpuTemp > 0 && _cpuHotspot - _lastCpuTemp >= 8)
            _lblDetail.Text += string.Format(I18n.L("   ·   热点 {0:0}°C", "   ·   hotspot {0:0}°C"), _cpuHotspot);
        // 整机功耗估算：CPU 封装 + GPU + 其它（屏幕/内存/硬盘/风扇）
        if (_cpuPower > 0 && s.GpuPower > 0)
        {
            double sysW = s.SysPower > 0 ? s.SysPower : (_cpuPower + s.GpuPower + SysPowerOverheadW());
            string sysTag = _sysMeasured
                ? (PowerCalibration.Ready
                    ? I18n.L("（实测）", " (measured)")
                    : string.Format(I18n.L("（实测 · 校准中 {0}/5）", " (measured · calibrating {0}/5)"),
                                    Math.Min(5, PowerCalibration.Samples)))
                : (PowerCalibration.Ready ? I18n.L("（已校准）", " (calibrated)") : I18n.L("（估算）", " (estimated)"));
            _lblDetail.Text += string.Format(I18n.L("   ·   整机 ≈ {0:0}W", "   ·   system ≈ {0:0}W"), sysW) + sysTag +
                (_sysChargeW > 1 ? string.Format(I18n.L("+充电 {0:0}W", "+charge {0:0}W"), _sysChargeW) : "");
        }
        if (!_tsRunning)
            // ThrottleStop 提示单独放在右侧标签里，避免挤掉主状态行
        if (_cpuTempSource == "ACPI")
            _lblDetail.Text += I18n.T("TempAcpiHint", I18n.L("   ·   温度源 ACPI", "   ·   ACPI temp"));

        _lblStats.Text = string.Format("{0} {1:N0}{2}    {3} 0    {4} {5}",
            I18n.T("RowLogCount", "已记录"), _sessionCount, I18n.T("StatsThis", "（本次）"),
            I18n.T("RowReports", "报告"), I18n.T("RowFile", "文件"), Path.GetFileName(_store.LogFile));

        // 状态栏每帧刷新：游戏中提示游戏名和目录，否则提示系统监控
        if (_game != null)
        {
            double mins = Math.Max(0, (DateTime.Now - _gameStart).TotalMinutes);
            _lblStatus.Text = "● " + I18n.T("StatusGame", "游戏记录中");
            _lblStatus.ForeColor = CAccent;
            _lblHint.Text = string.Format(
                I18n.T("HintGameRun", "已记录 {0} 分钟 · {1} → logs\\{2}\\ · 退出游戏后自动生成会话报告"),
                (int)mins, _game.Name, SafeName(_game.Name));
            _lblHint.ForeColor = CAccent;
        }
        else
        {
            _lblStatus.Text = "● " + I18n.T("StatusRec", "记录中");
            _lblStatus.ForeColor = CAccent;
            _lblHint.Text = I18n.T("HintNoGame", "未检测到游戏，正在做系统监控（logs\\system\\）");
            if (_powerWarn != "") _lblHint.Text += "   ·   ⚠ " + _powerWarn;
            _lblHint.ForeColor = CDim;
        }

        if ((DateTime.Now - _gpuFaultCheck).TotalSeconds >= 60)
        {
            _gpuFaultCheck = DateTime.Now;
            try
            {
                int count = 0;
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("System",
                    System.Diagnostics.Eventing.Reader.PathType.LogName,
                    "*[System[Provider[@Name='" + GpuMode.FaultProvider + "'] and TimeCreated[@SystemTime>='" +
                    DateTime.UtcNow.AddMinutes(-30).ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + "']]]");
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                {
                    int guard = 0;
                    while (r.ReadEvent() != null && guard++ < 3000) count++;
                }
                _gpuFaultCount = count;
                if (_gpuFaultSeen < 0) _gpuFaultSeen = count;
                else if (count > _gpuFaultSeen)
                {
                    _powerWarn = I18n.L("显卡驱动报错 +" + (count - _gpuFaultSeen) + "（可能超频不稳/显存）",
                                        "GPU driver errors +" + (count - _gpuFaultSeen) + " (unstable OC / VRAM)");
                    LogLine("gpu faults increased to " + count + " (was " + _gpuFaultSeen + ")");
                    _gpuFaultSeen = count;
                }
                else
                {
                    _gpuFaultSeen = count;
                    // 30 分钟窗口已过、没有报错了：清掉之前的 GPU 警告（否则会一直挂在状态栏）
                    if (count == 0 && _powerWarn != "") _powerWarn = "";
                }
            }
            catch { }
        }

        if ((DateTime.Now - _battCheck).TotalSeconds >= 5)
        {
            _battCheck = DateTime.Now;
            try
            {
                var mo = new System.Management.ManagementObjectSearcher(
                    "root\\wmi", "SELECT Voltage,DischargeRate FROM BatteryStatus");
                foreach (System.Management.ManagementObject o in mo.Get())
                {
                    double v = Convert.ToDouble(o["Voltage"]) / 1000.0;      // mV -> V
                    double dr = Convert.ToDouble(o["DischargeRate"]);
                    if (v > 5)
                    {
                        if (_battVMin == 0 || v < _battVMin) _battVMin = v;
                        if (v > _battVMax) _battVMax = v;
                    }
                    if (dr > _battDischargeMax) _battDischargeMax = dr;
                }
            }
            catch { }
        }

        if (_game != null && (DateTime.Now - _featureCheck).TotalSeconds >= 20)
        {
            _featureCheck = DateTime.Now;
            try
            {
                string feats = GameDetect.DetectFeatures(_game.Pid);
                if (feats != _gameFeatures)
                {
                    _gameFeatures = feats;
                    LogLine("game features: " + (string.IsNullOrEmpty(feats) ? "(none)" : feats));
                }
            }
            catch { }
        }

        try
        {
            if (_lblTs != null)
                _lblTs.Text = _tsRunning ? "" : I18n.L("ThrottleStop 未常驻（按需调用）", "ThrottleStop idle (used on demand)");
        }
        catch { }

        if ((DateTime.Now - _tsChecked).TotalSeconds >= 15)
        {
            _tsChecked = DateTime.Now;
            try
            {
                bool running = Process.GetProcessesByName("ThrottleStop").Length > 0;
                if (running != _tsRunning)
                {
                    _tsRunning = running;
                    LogLine("ThrottleStop running=" + running);
                }
            }
            catch { }
        }

        if ((DateTime.Now - _lastBeat).TotalSeconds >= 60)
        {
            _lastBeat = DateTime.Now;
            LogLine("alive samples=" + _sessionCount + " mem=" + (Environment.WorkingSet / 1048576) + "MB");
        }

        // 记录最新数值，托盘提示与悬浮窗都用它
        UpdateSampleSourceLabel();
        if (!string.IsNullOrEmpty(_gpuNameFromHelper))
        {
            string want = "GPU · " + _gpuNameFromHelper;
            if (_lblGpuName.Text != want) { _gpuNameShown = true; try { _lblGpuName.Text = want; } catch { } }
        }
        if (s.ClockSm > _maxClockSeen) _maxClockSeen = s.ClockSm;
        _lastGpuTemp = s.GpuTemp;
        _lastCpuTemp = s.CpuTemp;
        _lastGpuPower = s.GpuPower;
        _lastCpuFreq = s.CpuMhz;
        try
        {
            // Windows 11 的托盘是 XAML 渲染，拿不到单个图标的矩形，自己画浮窗就没法只在自己的
            // 图标上出现（之前会在整块托盘区弹，挡住任务栏）。改用原生提示：文字是单色的，
            // 但由系统精确绑定到图标，绝不会误触发。
            string tip = string.Format("GPU {0}°C · CPU {1}°C{2}",
                s.GpuTemp > 0 ? s.GpuTemp.ToString("0") : "--",
                s.CpuTemp > 0 ? s.CpuTemp.ToString("0") : "--",
                DisplayGuard.IsAwakeApplied ? I18n.L(" · 不关屏", " · screen stays on") : "");
            if (!string.IsNullOrEmpty(_updateLatestTag) && _tray != null)
            tip = tip + I18n.L(" · 有新版本 ", " · new version ") + _updateLatestTag;
        if (_tray.Text != tip)
            {
                try { _tray.Text = tip; } catch { }
            }
        }
        catch { }

        if (_followLive) _shiftPts = 0;
        // 窗口在托盘里隐藏时不画图：省 CPU，也避免后台抢占影响游戏帧率
        if (Visible) Draw();
    }

    private void ApplyDarkTitleBar()
    {
        try
        {
            int on = 1;
            // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE (Windows 10 2004+), 19 = older builds
            if (DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int)) != 0)
                DwmSetWindowAttribute(Handle, 19, ref on, sizeof(int));
        }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private double ReadAcpiTemp()
    {
        try
        {
            var q = new System.Management.ManagementObjectSearcher(
                "SELECT HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            double best = double.NaN;
            foreach (System.Management.ManagementObject mo in q.Get())
            {
                object v = mo["HighPrecisionTemperature"];
                if (v == null) continue;
                double raw = Convert.ToDouble(v);
                if (raw <= 2732) continue;
                double c = Math.Round(raw / 10.0 - 273.15, 1);
                if (double.IsNaN(best) || c > best) best = c;
            }
            return best;
        }
        catch { return double.NaN; }
    }

    private int PhysicalCores()
    {
        try
        {
            var q = new System.Management.ManagementObjectSearcher("SELECT NumberOfCores FROM Win32_Processor");
            foreach (System.Management.ManagementObject mo in q.Get())
            {
                object v = mo["NumberOfCores"];
                if (v != null) return Convert.ToInt32(v);
            }
        }
        catch { }
        return Math.Max(1, Environment.ProcessorCount / 2);
    }

    // ── game detection ──────────────────────────────────────────
    private void SetSampleInterval(int ms)
    {
        try
        {
            if (_timer.Interval == ms) return;
            _timer.Interval = ms;
            LogLine("sample interval -> " + ms + " ms");
        }
        catch { }
    }

    private void CheckGame()
    {
        if ((DateTime.Now - _scanAt).TotalSeconds < 1) return;
        _scanAt = DateTime.Now;

        GameDetect.Hit hit;
        try { hit = GameDetect.Find(); } catch { hit = null; }

        if (hit != null && _game == null)
        {
            _game = hit;
            try
            {
                _settingsHashAtStart = GameSettings.ProfileHash(hit.Name);
                if (!string.IsNullOrEmpty(_settingsHashAtStart))
                {
                    string hf = Path.Combine(_root, "data", "game-config-hash.txt");
                    string prev = "";
                    try { if (File.Exists(hf)) prev = File.ReadAllText(hf).Trim(); } catch { }
                    if (!string.IsNullOrEmpty(prev) && prev != _settingsHashAtStart)
                    {
                        ChangeLog.Append(_root, "game-config", "content changed before start",
                            prev.Substring(0, Math.Min(8, prev.Length)),
                            _settingsHashAtStart.Substring(0, Math.Min(8, _settingsHashAtStart.Length)), hit.Name);
                        try
                        {
                            _tray.ShowBalloonTip(5000, I18n.L("画质配置有变化", "Graphics settings changed"),
                                I18n.L("检测到游戏画质设置变了：建议退出游戏 → 清理一次着色器缓存 → 再进游戏（可降低闪退概率）",
                                       "Game graphics settings changed: quit the game, clear the shader cache once, then relaunch (reduces crash risk)."),
                                ToolTipIcon.Info);
                        }
                        catch { }
                    }
                    try { File.WriteAllText(hf, _settingsHashAtStart, new UTF8Encoding(false)); } catch { }
                }
                GameConfigLog.Append(_root, hit.Name, "start",
                    GameSettings.Snapshot(hit.Name), _settingsHashAtStart, "");
            }
            catch { _settingsHashAtStart = ""; }
            try
            {
                if (!HasNearMarker(DateTime.Now, "start"))
                {
                    _markers.Add(new Marker { Time = DateTime.Now, Kind = "start", Note = hit.Name });
                    _store.SaveMarkers(_markers);
                    LogLine("marker added: game start " + hit.Name);
                }
            }
            catch { }
            SetSampleInterval(500);
            try
            {
                var big = VramTools.Top(1);
                if (big.Count > 0 && big[0].Mb >= 6144)
                {
                    _tray.ShowBalloonTip(4000, I18n.L("显存被占用", "VRAM in use"),
                        big[0].Name + I18n.L(" 占用 ", " uses ") + big[0].Mb + " MB" +
                        I18n.L("，可能影响帧数（游戏工具 → 显存占用 可一键释放）",
                               " - this can hurt frame rate (Tools -> VRAM usage to release)"),
                        ToolTipIcon.Warning);
                }
            }
            catch { }
            _gameStart = hit.StartTime > DateTime.Now.AddDays(-1) ? hit.StartTime : DateTime.Now;
            _gameGpuSum = 0; _gameCpuSum = 0; _gameGpuMax = 0; _gameCount = 0;
            _stats.Reset();
            _gameFeatures = "";
            _maxClockSeen = 0;
            _battVMin = 0; _battVMax = 0; _battDischargeMax = 0;
            _featureCheck = DateTime.MinValue;
            ClearReportBanner();
            _tail.Clear();
            _store.StartLog(SafeName(hit.Name), 500);
            _lblHint.Text = string.Format(I18n.T("HintGame", "已检测到游戏 {0}，正在记录到 logs\\{1}\\"),
                hit.Name, SafeName(hit.Name));
            _lblHint.ForeColor = CAccent;
        GameCatalog.Remember(hit.Name);
            LogLine("game start: " + hit.Name + " -> logs\\" + SafeName(hit.Name));
            try { GpuHogs.OnGameStart(hit.Name); } catch (Exception ex) { LogLine("gpu hogs: " + ex.Message); }
            try { GpuControl.OnGameStart(hit.Name); } catch (Exception ex) { LogLine("gpu control: " + ex.Message); }
            try { CpuPower.OnGameStart(hit.Name); } catch (Exception ex) { LogLine("cpu power: " + ex.Message); }
            try { PowerProfile.OnGameStart(hit.Name); } catch (Exception ex) { LogLine("power profile: " + ex.Message); }
        }
        else if (hit == null && _game != null)
        {
            var closed = _game;
            _game = null;
            SetSampleInterval(2000);
            DateTime exitTime = DateTime.Now;
            LogLine("game end: " + closed.Name + " after " + Math.Round((exitTime - _gameStart).TotalMinutes, 1) + " min");
            try { GpuHogs.OnGameEnd(); } catch { }
            try { GpuControl.OnGameEnd(); } catch { }
            try { CpuPower.OnGameEnd(); } catch { }
            try { PowerProfile.OnGameEnd(); } catch { }

            var verdict = CrashReport.Test(exitTime, closed.Name);

            // 崩溃瞬间的显存占用（游戏已退出，留下的是别的程序）
            List<VramTools.Consumer> vramAtCrash = new List<VramTools.Consumer>();
            try { vramAtCrash = VramTools.Top(8); } catch { }

            bool lowLoadCrash = IsLowLoadCrash();

            var input = new CrashReport.ReportInput
            {
                IsCrash = verdict.IsCrash,
                Reason = verdict.Reason,
                GameName = closed.Name,
                Category = SafeName(closed.Name),
                StartTime = _gameStart,
                ExitTime = exitTime,
                TelemetryFile = _store.LogFile,
                TailRows = new List<string>(_tail),
                EventText = CrashReport.CollectEventText(exitTime.AddMinutes(-2)),
                IdleGpuTemp = _idleCount > 0 ? _idleGpuSum / _idleCount : 0,
                IdleCpuTemp = _idleCount > 0 ? _idleCpuSum / _idleCount : 0,
                GameGpuAvg = _gameCount > 0 ? _gameGpuSum / _gameCount : 0,
                GameGpuMax = _gameGpuMax,
                GameCpuAvg = _gameCount > 0 ? _gameCpuSum / _gameCount : 0,
                Stats = _stats,
                Features = _gameFeatures,
                GraphicsSettings = GameSettings.Read(closed.Name),
                PowerSummary = SafePowerSummary(),
                BatteryLine = BatteryLine(),
                GpuFaults = SafeGpuFaults(),
                ThermalLine = ThermalTrendLine(),
                LoadState = CrashLoadState(),
                LoadAdvice = CrashLoadAdvice(),
                ConfigChangeNote = ConfigChangeNote(closed.Name, exitTime),
                DumpPath = FindRecentDump(exitTime),
                LowLoadCrash = lowLoadCrash,
                VramAtCrash = vramAtCrash
            };
            // 记录"用了什么设置、结果如何"：v8 起带驱动、档位、功耗墙占比、频率峰值
            try
            {
                string profText = "L" + Mitigation.Current + " / " + GpuControl.ClockCapMhz + "MHz / PL" +
                                  CpuPower.GamePl1 + "-" + CpuPower.GamePl2 + "W";
                double pwrWall = _stats.Samples > 0 ? _stats.PowerWallSamples * 100.0 / _stats.Samples : 0;
                string drv = !string.IsNullOrEmpty(Nvml.DriverVersion) ? Nvml.DriverVersion : DriverVersion();
                try
                {
                    if (File.Exists(PendingExperimentPath))
                    {
                        File.Delete(PendingExperimentPath);
                        LogLine("experiment sample recorded: " + closed.Name);
                    }
                }
                catch { }
                TempAnalysis.Result tm = null;
                try { tm = TempAnalysis.FromCsv(_store.LogFile, (exitTime - _gameStart).TotalMinutes); } catch { }
                SessionBook.Append(_root, closed.Name, exitTime, (exitTime - _gameStart).TotalMinutes,
                    GpuControl.ClockCapMhz, CpuPower.GamePl1, CpuPower.GamePl2,
                    _stats.CpuTempAvg, _stats.CpuTempMax, _stats.GpuTempAvg, _stats.GpuTempMax,
                    SafeGpuFaults(), verdict.IsCrash, drv, profText, pwrWall, (int)_stats.ClockMax,
                    tm != null ? tm.GpuP95 : 0, tm != null ? tm.GpuP99 : 0,
                    tm != null ? tm.CpuP95 : 0, tm != null ? tm.CpuP99 : 0,
                    tm != null ? tm.CpuSec90 : 0, tm != null ? tm.CpuSec95 : 0,
                    tm != null ? tm.GpuSec85 : 0);
            }
            catch { }

            try
            {
                GameConfigLog.Append(_root, closed.Name, verdict.IsCrash ? "crash" : "end",
                    GameSettings.Snapshot(closed.Name), GameSettings.ProfileHash(closed.Name),
                    (int)Math.Round((exitTime - _gameStart).TotalMinutes) + " min");
            }
            catch { }

            // 数据完整性提示：缺画质哈希 / 驱动的局不计入统计
            try
            {
                var missing = new List<string>();
                if (string.IsNullOrEmpty(_settingsHashAtStart)) missing.Add("config-hash");
                string drvNow = !string.IsNullOrEmpty(Nvml.DriverVersion) ? Nvml.DriverVersion : DriverVersion();
                if (string.IsNullOrEmpty(drvNow)) missing.Add("driver");
                if (missing.Count > 0)
                {
                    LogLine("session incomplete: missing " + string.Join(",", missing.ToArray()) + " -> excluded from stats");
                    bool bf = (closed.Name ?? "").ToLowerInvariant().Contains("bf6") ||
                              (closed.Name ?? "").ToLowerInvariant().Contains("battlefield");
                    if (bf)
                    {
                        try
                        {
                            _tray.ShowBalloonTip(5000, I18n.L("本局不计入统计", "Session not counted"),
                                I18n.L("缺少：" + string.Join(" / ", missing.ToArray()) + "；补全数据（旧版或解析失败）后再统计",
                                       "Missing: " + string.Join(" / ", missing.ToArray()) + " - this session is excluded from the stats"),
                                ToolTipIcon.Warning);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            // 实验页开着时，一局结束就自动刷新卡片/统计
            try
            {
                if (_expPage != null && _expPage.Visible) RefreshExperimentPage();
            }
            catch { }

            try
            {
                string nowHash = GameSettings.ProfileHash(closed.Name);
                if (!string.IsNullOrEmpty(_settingsHashAtStart) && !string.IsNullOrEmpty(nowHash) &&
                    nowHash != _settingsHashAtStart)
                    ChangeLog.Append(_root, "game-config", "changed during session",
                        _settingsHashAtStart.Substring(0, Math.Min(8, _settingsHashAtStart.Length)),
                        nowHash.Substring(0, Math.Min(8, nowHash.Length)), closed.Name);
            }
            catch { }

            string report = CrashReport.Write(_root, input);
            string snap = verdict.IsCrash
                ? CrashReport.SaveSnapshot(_root, _bmpFront, _bmpCpuFront)
                : "";

            // 正常退出只画蓝色"← bf6"（在下面）；崩溃只画红色"← bf6 崩溃"。
            // 以前正常退出还会追加 gap 标记，导致同时出现"← bf6"和"续接"——已去掉。
            if (verdict.IsCrash)
                _markers.Add(new Marker { Time = exitTime, Kind = "crash",
                                          Note = string.IsNullOrEmpty(closed.Name) ? "" : closed.Name });
            try
            {
                // 正常结束才画"← 游戏"蓝线；崩溃时只画红色"崩溃"线，避免同一时刻两条线叠在一起
                if (!verdict.IsCrash)
                {
                    _markers.Add(new Marker { Time = exitTime, Kind = "end", Note = string.IsNullOrEmpty(closed.Name) ? "" : closed.Name });
                    LogLine("marker added: game end " + closed.Name);
                }
            }
            catch { }
            _store.SaveMarkers(_markers);

            _store.StartLog("system", 500);
            _tail.Clear();

            if (verdict.IsCrash)
            {
                _lblHint.Text = string.Format(I18n.L("⚠ 判定为崩溃（{0}），报告: {1}  已切回系统监控",
                    "⚠ Crash detected ({0}), report: {1}  - switched back to system monitoring"),
                    verdict.Reason, Path.GetFileName(report));
                _lblHint.ForeColor = CBad;
                try
                {
                    string cardVerdict = string.Format(I18n.L("{0}  (依据: {1})", "{0}  (reason: {1})"), closed.Name, verdict.Reason);
                    if (lowLoadCrash)
                        cardVerdict += I18n.L("  · 低负载崩溃，先查显存/驱动（详见报告）",
                                              "  - low-load crash: check VRAM and the driver first (see report)");
                    var card = new CrashCard(I18n.L("游戏崩溃诊断器", "GameCrashDiag"), cardVerdict, report, snap);
                    if (!lowLoadCrash)
                    {
                        // 顺序显示：先让用户看崩溃卡片，关掉后才问是否降档，避免同时弹两个窗口
                        card.FormClosed += (s, e) =>
                        {
                            try { BeginInvoke(new Action(() => OfferMitigation(exitTime, false, vramAtCrash))); }
                            catch { }
                        };
                    }
                    card.Show();
                    LogLine("crash card shown: " + Path.GetFileName(report) +
                            (lowLoadCrash ? " (low-load, no step-down)" : ""));
                    Mitigation.RecordCrash(exitTime);
                }
                catch { }
            }
            else
            {
                string tip = "";
                try
                {
                    var obs = _stats.Observations(exitTime - _gameStart);
                    if (obs.Count > 0) tip = I18n.L("  注意：", "  Note: ") + obs[0];
                }
                catch { }
                Mitigation.RecordClean();
                if (Mitigation.Current > 0 && Mitigation.CleanSessions >= 2)
                    tip += I18n.L("  本档已连续两局无崩溃", "  two clean sessions at this level");
                _lblHint.Text = I18n.L("游戏正常退出，报告已生成: ", "Game exited normally, report written: ") + Path.GetFileName(report) + tip;
                _lblHint.ForeColor = CDim;
                try
                {
                    SaveLastSession(closed.Name, (exitTime - _gameStart).TotalMinutes,
                        _stats.CpuTempMax, _stats.GpuTempMax, _stats.VramMax, report);
                    ShowReportBanner(string.Format(I18n.L("✓ 对局结束 · {0} · {1} 分钟 · 报告 {2}（点此打开）",
                        "✓ Session finished · {0} · {1} min · report {2} (click to open)"),
                        closed.Name, Math.Round((exitTime - _gameStart).TotalMinutes),
                        Path.GetFileName(report)), report);
                    LogLine("session banner shown: " + Path.GetFileName(report));
                }
                catch { }
            }
        }
    }

    // ── crash flow self test (no real game needed) ──────────────
    public string RunCrashFlowTest()
    {
        var sb = new System.Text.StringBuilder();
        var fake = new GameDetect.Hit { Pid = 9999, Name = "testgame", Memory = 3L * 1024 * 1024 * 1024, StartTime = DateTime.Now };
        _game = fake;
        _gameStart = DateTime.Now.AddMinutes(-5);
        _tail.Clear();
        _store.StartLog("testgame", 500);
        sb.AppendLine("开始记录: " + Path.GetFileName(_store.LogFile));
        for (int i = 0; i < 8; i++)
        {
            var s = TakeSample();
            s.Time = DateTime.Now;
            string line = _store.AppendCsv(s);
            if (!string.IsNullOrEmpty(line)) _tail.Add(line);
            System.Threading.Thread.Sleep(200);
        }
        sb.AppendLine("已采集 " + _tail.Count + " 条");

        // 模拟低负载崩溃：利用率 0、GPU 功耗 20W、温度不高
        _lastUtil = 0;
        _lastGpuPowerW = 20;
        bool lowLoad = IsLowLoadCrash();
        sb.AppendLine("低负载判定: " + (lowLoad ? "是（不会降档）" : "否（按原逻辑）"));

        List<VramTools.Consumer> vramNow = new List<VramTools.Consumer>();
        try { vramNow = VramTools.Top(6); } catch { }

        var verdict = CrashReport.Test(DateTime.Now, "testgame");
        var input = new CrashReport.ReportInput
        {
            IsCrash = verdict.IsCrash,
            Reason = verdict.Reason,
            GameName = fake.Name,
            Category = "testgame",
            StartTime = _gameStart,
            ExitTime = DateTime.Now,
            TelemetryFile = _store.LogFile,
            TailRows = new List<string>(_tail),
            LowLoadCrash = lowLoad,
            VramAtCrash = vramNow
        };
        string report = CrashReport.Write(Path.Combine(Path.GetTempPath(), "gcd-test-reports"), input);
        sb.AppendLine(I18n.L("判定: ", "Verdict: ") + (verdict.IsCrash ? I18n.L("崩溃", "crash") : I18n.L("正常退出", "normal exit")) + I18n.L("  依据: ", "  reason: ") + verdict.Reason);
        sb.AppendLine("报告: " + report);
        _markers.Add(new Marker { Time = DateTime.Now, Kind = verdict.IsCrash ? "crash" : "gap" });
        _store.SaveMarkers(_markers);
        sb.AppendLine("标记数: " + _markers.Count);
        _store.StartLog("system", 500);
        sb.AppendLine("已切回: " + Path.GetFileName(_store.LogFile));
        _game = null;
        return sb.ToString();
    }

    private static string SafeName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "game";
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim();
    }

    private double TotalRamGb()
    {
        try
        {
            var searcher = new System.Management.ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
            foreach (System.Management.ManagementObject mo in searcher.Get())
                return Math.Round(Convert.ToUInt64(mo["TotalPhysicalMemory"]) / 1073741824.0, 0);
        }
        catch { }
        return 0;
    }

    private Sample TakeSample()
    {
        var s = new Sample();
        s.Time = DateTime.Now;
        _cpu.Read(out s.CpuMhz, out s.CpuLoad, out s.ActiveCores, out s.TotalCores, out s.RamPct);

        // CPU 温度优先用提权助手写的真实 DTS 读数（PawnIO + LHM），读不到再退回 ACPI 热区
        if ((s.Time - _cpuTempAt).TotalSeconds >= 5)
        {
            double t = double.NaN;
            double coreMax = double.NaN;
            double pkgW = double.NaN;
            int coreCount = 0;
            string cpuSamplePath = Path.Combine(_root, "data", "cpu-sample.txt");
            bool haveReal = false;
            try
            {
                haveReal = CpuSensors.TryReadFile(cpuSamplePath, out t, out coreMax, out pkgW, out coreCount);
            }
            catch { }
            // 只有"读到并且数值有效"才算 DTS，否则按 ACPI 标注并读取 ACPI
            string newSource;
            if (haveReal && !double.IsNaN(t) && t > 0)
            {
                newSource = "DTS";
                if (!double.IsNaN(coreMax)) _cpuHotspot = coreMax;   // 单核最高温度单独记录，不覆盖封装温度
            }
            else
            {
                newSource = "ACPI";
                t = ReadAcpiTemp();
            }
            _cpuTempSource = newSource;
            _cpuPower = (haveReal && !double.IsNaN(pkgW)) ? pkgW : 0;
            if (!double.IsNaN(t) && t > 0) _lastCpuTemp = Math.Round(t, 1);
            _cpuTempAt = s.Time;
        }
        s.CpuTemp = _lastCpuTemp;
        s.CpuPower = _cpuPower;
        WriteUiState();

        double gt, gp, mu, mt; int cs, cm, ug, um; string ps; ulong th;
        double plimitDummy; string nameDummy;
        bool gotGpu = false;

        // 核显模式：读提权助手通过 LHM 写出的 GPU 采样（与 NVML 同样的字段格式）
        if (GpuMode.IsIGpu)
        {
            if (NvmlServer.TryRead(_gpuLhmSamplePath, 5.0, out gt, out gp, out cs, out cm, out ug, out um,
                                   out mu, out mt, out ps, out th, out plimitDummy, out nameDummy))
            {
                s.GpuTemp = Math.Round(gt, 1); s.GpuPower = Math.Round(gp, 1);
                s.ClockSm = cs; s.ClockMem = cm; s.UtilGpu = ug; s.UtilMem = um;
                s.MemUsedMb = mu; s.MemTotalMb = mt; s.PState = ps; s.Throttle = th;
                if (!string.IsNullOrEmpty(nameDummy)) _gpuNameFromHelper = nameDummy;
                _sampleSource = "igpu";
                gotGpu = true;
            }
            if (!gotGpu) _sampleSource = "igpu-recovering";
            return s;
        }

        // ① 优先读隔离子进程写出的采样（它崩了也不影响本进程）
        if (NvmlServer.TryRead(_nvmlSamplePath, 3.0, out gt, out gp, out cs, out cm, out ug, out um,
                               out mu, out mt, out ps, out th, out plimitDummy, out nameDummy))
        {
            s.GpuTemp = Math.Round(gt, 1); s.GpuPower = Math.Round(gp, 1);
            s.ClockSm = cs; s.ClockMem = cm; s.UtilGpu = ug; s.UtilMem = um;
            s.MemUsedMb = mu; s.MemTotalMb = mt; s.PState = ps; s.Throttle = th;
            if (!string.IsNullOrEmpty(nameDummy)) _gpuNameFromHelper = nameDummy;
            _sampleSource = "isolated";
            gotGpu = true;
        }

        // ② 子进程没数据：看看它是不是挂了，顺手拉起来；这段时间用进程内 NVML 兜底
        if (!gotGpu)
        {
            EnsureNvmlHelper();
            if (!_nvmlReady) { try { _nvmlReady = Nvml.Init(); } catch { } }
            if (_nvmlReady && Nvml.Read(out gt, out gp, out cs, out cm, out ug, out um, out mu, out mt, out ps, out th))
            {
                s.GpuTemp = Math.Round(gt, 1); s.GpuPower = Math.Round(gp, 1);
                s.ClockSm = cs; s.ClockMem = cm; s.UtilGpu = ug; s.UtilMem = um;
                s.MemUsedMb = mu; s.MemTotalMb = mt; s.PState = ps; s.Throttle = th;
                _sampleSource = "fallback";
                gotGpu = true;
            }
        }

        if (!gotGpu)
        {
            _sampleSource = "recovering";
        }

        // v7：不再用 LHM 兜底读显卡（NVML 隔离采样 + 进程内 NVML 已经够用）
        return s;
    }

    private bool _nvmlReady;
    private string _gpuLhmSamplePath = "";
    private int _maxClockSeen;

    /// <summary>
    /// 确保"只调 NVML 的子进程"活着。它挂了（驱动状态不好时会访问违规）就在这里重新拉起，
    /// 主程序本身不受影响。5 秒内最多尝试一次，避免崩溃风暴。
    /// </summary>
    private void EnsureNvmlHelper()
    {
        try
        {
            if (GpuMode.IsIGpu) return;
            if (string.IsNullOrEmpty(_nvmlSamplePath)) return;

            bool hasHelper = _nvmlHelper != null;
            bool alive = hasHelper && !_nvmlHelper.HasExited;
            double sampleAge = -1;
            bool stale = true;
            try
            {
                stale = !File.Exists(_nvmlSamplePath) ||
                        (DateTime.Now - File.GetLastWriteTime(_nvmlSamplePath)).TotalSeconds > 12;
                if (File.Exists(_nvmlSamplePath))
                    sampleAge = (DateTime.Now - File.GetLastWriteTime(_nvmlSamplePath)).TotalSeconds;
            }
            catch { }

            // 只要采样文件是新鲜的，就说明某个采集进程在写（可能是上一次启动留下的），不要再拉起新的
            if (!stale) return;
            if ((DateTime.Now - _nvmlHelperAt).TotalSeconds < 8) return;
            _nvmlHelperAt = DateTime.Now;

            // 诊断：把"为什么重启"写清楚（退出码 / 采样年龄 / pid）
            if (hasHelper && !alive)
            {
                int code = int.MinValue;
                try { code = _nvmlHelper.ExitCode; } catch { }
                LogLine("nvml helper exited (code=" + code + ", sample age=" + (int)sampleAge + "s), restarting");
            }
            else if (alive)
            {
                LogLine("nvml helper stale (pid " + _nvmlHelper.Id + ", sample age=" + (int)sampleAge + "s), killing and restarting");
            }
            else
            {
                LogLine("nvml helper missing (sample age=" + (int)sampleAge + "s), starting");
            }

            if (alive)
            {
                try { _nvmlHelper.Kill(); } catch { }
                try { _nvmlHelper.WaitForExit(1500); } catch { }
            }

            // 采集进程可选：C# 自身（默认）或 Rust sidecar（data\vml-mode.txt 写 rust）
            string mode = "";
            try
            {
                string modeFile = Path.Combine(_root, "data", "vml-mode.txt");
                if (File.Exists(modeFile)) mode = File.ReadAllText(modeFile).Trim().ToLowerInvariant();
            }
            catch { }
            string sensorExe = Path.Combine(_root, "gcd-sensor.exe");
            ProcessStartInfo psi;
            if (mode == "rust" && File.Exists(sensorExe))
                psi = new ProcessStartInfo(sensorExe, "\"" + _nvmlSamplePath + "\"");
            else
                psi = new ProcessStartInfo(Application.ExecutablePath,
                                           "-NvmlServer \"" + _nvmlSamplePath + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = _root;
            _nvmlHelper = Process.Start(psi);
            LogLine("nvml helper started (" + (mode == "rust" ? "rust" : "csharp") + ", pid " + (_nvmlHelper != null ? _nvmlHelper.Id : 0) + ")");
        }
        catch (Exception ex)
        {
            try { LogLine("nvml helper start failed: " + ex.Message); } catch { }
        }
    }

    private void StopNvmlHelper()
    {
        try
        {
            if (_nvmlHelper != null && !_nvmlHelper.HasExited)
            {
                _nvmlHelper.Kill();
                _nvmlHelper.WaitForExit(2000);
            }
        }
        catch { }
        finally
        {
            try { if (_nvmlHelper != null) _nvmlHelper.Dispose(); } catch { }
            _nvmlHelper = null;
        }
    }
    /// <summary>给 DisplayGuard 这类静态类用的日志入口。</summary>
    public static Action<string> LogHook;
    private ToolStripMenuItem _miAwakeStatus;
    private ToolStripMenuItem _miAwakeToggle;
    private ToolStripMenuItem _miAwakeMin;
    private ToolStripMenuItem _miGpuHogs;
    private ToolStripMenuItem _miGpuControl;
    private ToolStripMenuItem _miCpuPower;
    private ToolStripItem _miUpdate;
    private ToolStripMenuItem _miPowerProfile;
    private ToolStripMenuItem _miAutoStart;
    private Label _lblSrc;
    private string _sampleSource = "";
    private System.Threading.Timer _awakeTimer;
    private System.Diagnostics.Process _nvmlHelper;
    private string _nvmlSamplePath;
    private DateTime _nvmlHelperAt = DateTime.MinValue;
    private string _gpuNameFromHelper = "";
    private bool _gpuNameShown;

    /// <summary>同一类型、5 分钟内已存在标记时不再重复添加（重启会造成重复）。</summary>
    private bool HasNearMarker(DateTime t, string kind)
    {
        foreach (Marker mk in _markers)
        {
            if (string.Equals(mk.Kind, kind, StringComparison.OrdinalIgnoreCase)
                && Math.Abs((mk.Time - t).TotalMinutes) <= 5) return true;
        }
        return false;
    }

    private void RestoreHistory()
    {
        var loaded = _store.LoadMarkers();
        loaded.Sort(delegate (Marker a, Marker b) { return a.Time.CompareTo(b.Time); });
        foreach (Marker mk in loaded)
        {
            bool near = false;
            foreach (Marker have in _markers)
                if (string.Equals(have.Kind, mk.Kind, StringComparison.OrdinalIgnoreCase)
                    && Math.Abs((have.Time - mk.Time).TotalMinutes) <= 5) { near = true; break; }
            if (!near) _markers.Add(mk);
        }
        int n = _store.LoadHistory(6.0, _maxPoints, _tTime, _gTemp, _gPower, _cTemp, _cFreq);
        for (int i = 0; i < n; i++) _cTime.Add(_tTime[_tTime.Count - n + i]);
        if (n > 0)
        {
            LogLine("restored " + n + " points, last=" + _tTime[_tTime.Count - 1].ToString("yyyy-MM-dd HH:mm:ss") +
                    ", gapMin=" + Math.Round((DateTime.Now - _tTime[_tTime.Count - 1]).TotalMinutes, 1));
            _lblHint.Text = I18n.T("HintNoGame", "未检测到游戏，正在做系统监控") +
                            string.Format(I18n.T("RestoredHint", "（接上次 {0} 点）"), n);
            DateTime last = _tTime[_tTime.Count - 1];
            double mins = (DateTime.Now - last).TotalMinutes;
            // 每次接续都画一条分界线（哪怕只断了 10 秒），这样"上一次会话到今天"看得见
            bool dead = false;
            try { dead = CrashReport.DetectUncleanShutdown(last); } catch { }
            if (dead) LogLine("unclean shutdown detected around " + last.ToString("HH:mm:ss"));
            string note = dead ? I18n.L("宕机", "power loss")
                : (mins >= 60 ? I18n.L("隔 " + Math.Round(mins / 60.0, 1) + " 小时", Math.Round(mins / 60.0, 1) + " h ago")
                : (mins >= 2 ? I18n.L("隔 " + (int)mins + " 分钟", (int)mins + " min ago") : I18n.L("续接", "resumed")));
            _markers.Add(new Marker { Time = last, Kind = dead ? "down" : "gap", Note = note });
            LogLine("marker added: kind=" + (dead ? "down" : "gap") + " note=" + note + " gapMin=" + Math.Round(mins, 1));
            try { _store.SaveMarkers(_markers); } catch { }
            FixGapMarkersAfterUncleanShutdown();
            CheckPowerEvents();
        }
    }

    private string _powerWarn = "";

    /// <summary>热阻趋势：本局 (CPU 平均温度 − 26°C) / CPU 平均功耗，并与首次基线比较。</summary>
    /// <summary>崩溃发生时的负载状态：菜单/加载、战斗中、过渡。</summary>
    private string CrashLoadState()
    {
        if (_lastUtil <= 10 && _lastGpuPowerW <= 60) return I18n.L("菜单 / 加载 / 等待", "menu / loading");
        if (_lastUtil >= 50) return I18n.L("战斗中", "in game");
        return I18n.L("场景切换", "transition");
    }

    /// <summary>按崩溃时的负载状态给不同的排查方向。</summary>
    private string CrashLoadAdvice()
    {
        if (_lastUtil <= 10 && _lastGpuPowerW <= 60)
            return I18n.L("崩在菜单/加载阶段：更可能是驱动或着色器管线问题，不是过热或高频。建议清一次着色器缓存、避免在游戏内改画质，再观察是否复现。",
                          "Crashed in a menu/loading phase: more likely a driver or shader-pipeline issue than heat or clocks. Clear the shader cache, avoid changing graphics settings in-game, and see if it recurs.");
        if (_lastUtil >= 50)
            return I18n.L("崩在战斗中：优先看温度/功耗是否贴着上限，以及峰值频率是否超过你设的上限。",
                          "Crashed while playing: check whether temperature or power was sitting at its limit and whether the peak clock exceeded your cap.");
        return I18n.L("崩在场景切换：先怀疑驱动与画质设置变更，其次才是散热。",
                      "Crashed during a scene change: suspect the driver and recent graphics changes before cooling.");
    }

    /// <summary>崩溃前 10 分钟内是否改过游戏画质配置。</summary>
    private string ConfigChangeNote(string gameName, DateTime exitTime)
    {
        try
        {
            DateTime at = GameSettings.ModifiedAt(gameName);
            if (at == DateTime.MinValue) return "";
            double mins = (exitTime - at).TotalMinutes;
            if (mins < 0 || mins > 10) return "";

            // 游戏自己会在启动/退出时重写配置，mtime 变了但内容没变 —— 不算用户改画质
            try
            {
                string nowHash = GameSettings.ProfileHash(gameName);
                if (!string.IsNullOrEmpty(_settingsHashAtStart) && nowHash == _settingsHashAtStart)
                    return "";
            }
            catch { }
            return I18n.L("崩溃前 ", "Graphics settings changed ") + Math.Round(mins, 1) +
                   I18n.L(" 分钟改过画质设置 —— 建议退出游戏，清理一次着色器缓存（菜单 → 清理着色器缓存…），再重进；别在对局内直接切画质。",
                         " min before the crash. Quit the game, clear the shader cache once (menu -> Clear shader cache), then relaunch; do not apply graphics changes mid-match.");
        }
        catch { return ""; }
    }

    private double _sysOverheadW = -1;
    private string _settingsHashAtStart = "";

    /// <summary>整机功耗里"CPU+GPU 之外"的部分：屏幕、内存、硬盘、风扇。默认 20W，可在 data\power.ini 里改。</summary>
    private double SysPowerOverheadW()
    {
        if (_sysOverheadW > 0) return _sysOverheadW;
        _sysOverheadW = 20;
        try
        {
            string ini = Path.Combine(_root, "data", "power.ini");
            if (File.Exists(ini))
            {
                foreach (string raw in File.ReadAllLines(ini))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    if (line.Substring(0, eq).Trim().ToLowerInvariant() != "overhead_w") continue;
                    double v;
                    if (double.TryParse(line.Substring(eq + 1).Trim(), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0 && v < 100)
                        _sysOverheadW = v;
                }
            }
        }
        catch { }
        return _sysOverheadW;
    }

    private string ThermalTrendLine()
    {
        try
        {
            double r = _stats.ThermalResistance;
            if (r <= 0) return "";
            string path = Path.Combine(_root, "data", "thermal-baseline.txt");
            double baseline = 0;
            if (File.Exists(path))
            {
                string[] parts = File.ReadAllText(path).Trim().Split(',');
                double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out baseline);
            }
            if (baseline <= 0)
            {
                File.WriteAllText(path, r.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) +
                                        "," + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                                  new System.Text.UTF8Encoding(false));
                baseline = r;
            }
            string verdict;
            if (r <= baseline * 1.12) verdict = I18n.L("正常", "normal");
            else if (r <= baseline * 1.30) verdict = I18n.L("略差于基线", "slightly worse than baseline");
            else verdict = I18n.L("明显变差，建议检查散热（硅脂 / 风扇 / 铜管）", "clearly worse - check paste, fans or heat pipes");

            return I18n.L("  热阻估算 : ", "  Thermal resistance : ") + r.ToString("0.00") + " °C/W" +
                   I18n.L("（CPU 平均 ", " (CPU avg ") + _stats.CpuTempAvg.ToString("0.0") + "°C / " +
                   _stats.CpuPowerAvg.ToString("0.0") + "W" +
                   I18n.L("；基线 ", "; baseline ") + baseline.ToString("0.00") + I18n.L("，", ", ") + verdict + "）";
        }
        catch { return ""; }
    }

    private string BatteryLine()
    {
        if (_battVMin <= 0) return "";
        string verdict = _battVMin < 14.4 ? I18n.L("   ← 负载下电压偏低，电池可能已老化", "   <- voltage sag under load, battery may be aging")
                                          : I18n.L("   ← 电压稳定", "   <- voltage stable");
        return string.Format(I18n.L("  电池电压: {0:0.00} ~ {1:0.00} V（负载中），最大放电 {2:0} mW{3}",
            "  Battery voltage: {0:0.00} ~ {1:0.00} V (under load), peak discharge {2:0} mW{3}"),
            _battVMin, _battVMax, _battDischargeMax, verdict);
    }
    private double _battVMin, _battVMax, _battDischargeMax;
    private DateTime _battCheck = DateTime.MinValue;

    private int SafeGpuFaults()
    {
        try { return PowerEvents.Collect(_gameStart.AddMinutes(-5)).GpuFaults; }
        catch { return 0; }
    }

    private string SafePowerSummary()
    {
        try
        {
            PowerEvents pe = PowerEvents.Collect(_gameStart.AddMinutes(-5));
            return pe.Summary();
        }
        catch { return I18n.L("  （读取电源事件失败）", "  (failed to read power events)") + Environment.NewLine; }
    }

    private static DateTime LastBootTime()
    {
        try
        {
            var os = new System.Management.ManagementObjectSearcher("SELECT LastBootUpTime FROM Win32_OperatingSystem");
            foreach (System.Management.ManagementObject o in os.Get())
            {
                object raw = o["LastBootUpTime"];
                if (raw is DateTime) return (DateTime)raw;
                return System.Management.ManagementDateTimeConverter.ToDateTime(raw.ToString());
            }
        }
        catch { }
        return DateTime.Now.AddHours(-2);
    }

    private void CheckPowerEvents()
    {
        try
        {
            DateTime from = DateTime.Now.AddHours(-2);
            DateTime boot = LastBootTime();
            if (boot > from) from = boot;       // 只看本次开机以来的事件（EC 复位后不该再提示旧账）
            PowerEvents pe = PowerEvents.Collect(from);
            LogLine(string.Format("power events: from={0} boot={1} ec={2} batt={3} sleeps={4} unclean={5} gpu={6}",
                from.ToString("HH:mm:ss"), boot.ToString("HH:mm:ss"),
                pe.EcTimeouts, pe.CriticalBattery, pe.SleepCount, pe.UnexpectedShutdown, pe.GpuFaults));
            if (pe.HasProblem)
            {
                var parts = new System.Collections.Generic.List<string>();
                if (pe.EcTimeouts > 0) parts.Add(I18n.L("EC 超时 " + pe.EcTimeouts + " 次", "EC timeouts: " + pe.EcTimeouts));
                if (pe.CriticalBattery > 0) parts.Add(I18n.L("临界电量误报 " + pe.CriticalBattery + " 次", "false low-battery: " + pe.CriticalBattery));
                if (pe.UnexpectedShutdown > 0) parts.Add(I18n.L("非正常关机 " + pe.UnexpectedShutdown + " 次", "unexpected shutdowns: " + pe.UnexpectedShutdown));
                if (pe.GpuFaults >= 50) parts.Add(I18n.L("显卡报错 " + pe.GpuFaults + " 次", "GPU errors: " + pe.GpuFaults));
                _powerWarn = string.Join(" / ", parts.ToArray());
                if (pe.EcTimeouts > 0 || pe.CriticalBattery > 0) _powerWarn += I18n.L("（建议 EC 复位）", " (EC reset recommended)");
                LogLine("power events warning: " + _powerWarn);
            }
        }
        catch (Exception ex) { LogLine("power events check failed: " + ex.Message); }
    }

    private void FixGapMarkersAfterUncleanShutdown()
    {
        try
        {
            bool changed = false;
            for (int i = 0; i < _markers.Count; i++)
            {
                Marker mk = _markers[i];
                if (mk.Kind != "gap") continue;
                if ((DateTime.Now - mk.Time).TotalMinutes > 60) continue;   // 只看最近一小时
                if (!CrashReport.DetectUncleanShutdown(mk.Time)) continue;
                mk.Kind = "down";
                mk.Note = "";
                _markers[i] = mk;
                changed = true;
                LogLine("marker upgraded to down at " + mk.Time.ToString("HH:mm:ss"));
            }
            if (changed) _store.SaveMarkers(_markers);
        }
        catch { }
    }

    private void LoadRules()
    {
        _lblVer.Text = AppVersion + "  " + I18n.T("DataDir", "数据目录") + ": " + _root;
        // 不在这里调 NVML：GPU 名称由隔离子进程写进采样文件后再更新标签
        _lblGpuName.Text = GpuMode.IsIGpu
            ? I18n.L("GPU · 核显（LHM 读取）", "GPU · iGPU (LHM)")
            : I18n.L("GPU · 独立采集（独立进程读取）", "GPU · isolated sampler (separate process)");
        _nvmlReady = false;
        _gpuNameShown = false;
        // v7 起不再加载 LibreHardwareMonitor（它需要注册被微软列入漏洞名单的 WinRing0 驱动）
        _lblCpuName.Text = string.Format(I18n.L("CPU · {0}   {1} 核 / {2} 线程",
            "CPU · {0}   {1} cores / {2} threads"),
            CpuName(), PhysicalCores(), Environment.ProcessorCount);
    }

    private string CpuName()
    {
        try
        {
            var q = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_Processor");
            foreach (System.Management.ManagementObject mo in q.Get()) return (mo["Name"] as string ?? "CPU").Trim();
        }
        catch { }
        return "CPU";
    }

    // ── drawing ─────────────────────────────────────────────────
    private void Draw()
    {
        // 窗口隐藏（最小化到托盘）时不重绘，省 CPU；重新显示时 _lastDrawTotal 会失效触发一次完整重绘
        if (!Visible || WindowState == FormWindowState.Minimized) { _lastDrawTotal = -1; return; }
        if (_tTime.Count == _lastDrawTotal && (DateTime.Now - _lastDrawAt).TotalMilliseconds < 400) return;
        _lastDrawAt = DateTime.Now;
        _lastDrawTotal = _tTime.Count;
        int total = _tTime.Count;
        if (total < 1) return;
        int span = _spanPts;
        if (span > total) span = total;
        int maxShift = Math.Max(0, total - span);
        if (_shiftPts > maxShift) _shiftPts = maxShift;
        if (_shiftPts < 0) _shiftPts = 0;
        int to = total - _shiftPts;
        int from = Math.Max(0, to - span);
        int count = to - from;
        if (count < 2) return;

        double[] a = Slice(_gTemp, from, count);
        double[] b = Slice(_gPower, from, count);
        int n = Math.Min(a.Length, b.Length);
        if (n < 2) return;

        string info = string.Format("{0} · {1} · {2}",
            I18n.F("ChartPerPoint", "每 {0} 秒 1 点", 0.5),
            I18n.F("ChartPoints", "{0} 点", n),
            I18n.F("ChartMinutes", "{0} 分钟", Math.Round(n * 0.5 / 60.0, 1)));
        if (_shiftPts > 0)
            info = I18n.F("ChartPaused", "{0} ~ {1} · {2} 点（回看中）",
                _tTime[from].ToString("HH:mm:ss"), _tTime[to - 1].ToString("HH:mm:ss"), n);

        double mnA = Min(a), mxA = Max(a), mnB = Min(b), mxB = Max(b);
        string labA = string.Format(I18n.L("{0}   最高 {1:N0}  最低 {2:N0}", "{0}   max {1:N0}  min {2:N0}"), I18n.T("LegendGpuTemp", "GPU 温度 °C"), mxA, mnA);
        string labB = string.Format(I18n.L("{0}   最高 {1:N0}  最低 {2:N0}", "{0}   max {1:N0}  min {2:N0}"), I18n.T("LegendPower", "功耗 W"), mxB, mnB);

        EnsureBitmaps();
        if (_bmpBack == null) return;
        int hov = -1;
        if (_hoverGpu >= 0 && _hoverGpu < n) hov = _hoverGpu;
        ChartRenderer.MinSpanA = 10.0;    // 温度至少 10°C 跨度
        ChartRenderer.MinSpanB = 40.0;    // 功耗至少 40W 跨度
        ChartRenderer.Render(_bmpBack, a, b, n, CCard, CGrid, CAccent, CPower, CDim, info, labA, labB, "°C", "W", hov);
        DrawMarkers(_bmpBack, from, n);
        var tmp = _bmpFront; _bmpFront = _bmpBack; _bmpBack = tmp;
        _chart.Image = _bmpFront;

        // CPU chart
        double[] ca = Slice(_cTemp, from, count);
        double[] cb = Slice(_cFreq, from, count);
        int cn = Math.Min(ca.Length, cb.Length);
        if (cn >= 2)
        {
            string cinfo = string.Format("{0} · {1} · {2}",
                I18n.F("ChartPerPoint", "每 {0} 秒 1 点", 0.5),
                I18n.F("ChartPoints", "{0} 点", cn),
                I18n.F("ChartMinutes", "{0} 分钟", Math.Round(cn * 0.5 / 60.0, 1)));
            if (_shiftPts > 0)
                cinfo = I18n.F("ChartPaused", "{0} ~ {1} · {2} 点（回看中）",
                    _cTime[from].ToString("HH:mm:ss"), _cTime[to - 1].ToString("HH:mm:ss"), cn);
            string clabA = string.Format(I18n.L("{0}   最高 {1:N0}  最低 {2:N0}", "{0}   max {1:N0}  min {2:N0}"), I18n.T("LegendCpuTemp", "CPU 温度 °C"), Max(ca), Min(ca));
            string clabB = string.Format(I18n.L("{0}   最高 {1:N0}  最低 {2:N0}", "{0}   max {1:N0}  min {2:N0}"), I18n.T("LegendFreq", "频率 MHz"), Max(cb), Min(cb));
            int chov = (_hoverCpu >= 0 && _hoverCpu < cn) ? _hoverCpu : -1;
            ChartRenderer.MinSpanA = 10.0;   // 温度至少 10°C
            ChartRenderer.MinSpanB = 300.0;  // 频率至少 300MHz
            ChartRenderer.Render(_bmpCpuBack, ca, cb, cn, CCard, CGrid, CAccent, CFreq, CDim, cinfo, clabA, clabB, "°C", "MHz", chov);
            DrawMarkers(_bmpCpuBack, from, cn);
            var tmp2 = _bmpCpuFront; _bmpCpuFront = _bmpCpuBack; _bmpCpuBack = tmp2;
            _cpuChart.Image = _bmpCpuFront;
        }

        UpdateScrollbar(total, span);
    }

    private void EnsureBitmaps()
    {
        if (_bmpFront == null || _bmpFront.Width != _chart.Width || _bmpFront.Height != _chart.Height)
        {
            if (_bmpFront != null) _bmpFront.Dispose();
            if (_bmpBack != null) _bmpBack.Dispose();
            _bmpFront = new Bitmap(_chart.Width, _chart.Height);
            _bmpBack = new Bitmap(_chart.Width, _chart.Height);
        }
        if (_bmpCpuFront == null || _bmpCpuFront.Width != _cpuChart.Width || _bmpCpuFront.Height != _cpuChart.Height)
        {
            if (_bmpCpuFront != null) _bmpCpuFront.Dispose();
            if (_bmpCpuBack != null) _bmpCpuBack.Dispose();
            _bmpCpuFront = new Bitmap(_cpuChart.Width, _cpuChart.Height);
            _bmpCpuBack = new Bitmap(_cpuChart.Width, _cpuChart.Height);
        }
    }

    /// <summary>标记文字按当前语言生成；旧数据里存的中文会被识别并转换。</summary>
    private void AddConfigMarker(string note)
    {
        try
        {
            _markers.Add(new Marker { Time = DateTime.Now, Kind = "config", Note = note });
            _store.SaveMarkers(_markers);
            LogLine("config marker: " + note);
        }
        catch { }
    }

    private string MarkerText(Marker m)
    {
        if (m.Kind == "start") return "→ " + (string.IsNullOrEmpty(m.Note) ? I18n.L("游戏", "game") : m.Note);
        if (m.Kind == "end") return "← " + (string.IsNullOrEmpty(m.Note) ? I18n.L("游戏", "game") : m.Note);
        if (m.Kind == "crash")
        {
            string cg = string.IsNullOrEmpty(m.Note) ? "" : m.Note + " ";
            return "← " + cg + I18n.L("崩溃", "crash");
        }
        if (m.Kind == "down") return I18n.L("宕机", "power loss");
        if (m.Kind == "config") return string.IsNullOrEmpty(m.Note) ? I18n.L("改设置", "settings") : m.Note;
        double mins = ParseGapMinutes(m.Note);
        if (mins >= 60) return I18n.L("隔 " + Math.Round(mins / 60.0, 1) + " 小时", Math.Round(mins / 60.0, 1) + " h ago");
        if (mins >= 2) return I18n.L("隔 " + (int)mins + " 分钟", (int)mins + " min ago");
        return I18n.L("续接", "resumed");
    }

    /// <summary>把旧版本存进 Note 的中文（"隔 2.7 小时"/"续接"）算出分钟数。</summary>
    private static double ParseGapMinutes(string note)
    {
        if (string.IsNullOrEmpty(note)) return 0;
        double v;
        if (double.TryParse(note, System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out v)) return v;
        int h = note.IndexOf("小时");
        int mIdx = note.IndexOf("分钟");
        try
        {
            if (h > 0)
            {
                string num = note.Substring(0, h).Replace("隔", "").Trim();
                if (double.TryParse(num, System.Globalization.NumberStyles.Float,
                                    System.Globalization.CultureInfo.InvariantCulture, out v)) return v * 60;
            }
            if (mIdx > 0)
            {
                string num = note.Substring(0, mIdx).Replace("隔", "").Trim();
                if (double.TryParse(num, System.Globalization.NumberStyles.Float,
                                    System.Globalization.CultureInfo.InvariantCulture, out v)) return v;
            }
        }
        catch { }
        return 0;
    }

    private void DrawMarkers(Bitmap bmp, int from, int count)
    {
        if (_markers.Count == 0 || count < 2) return;
        try
        {
            using (var g = Graphics.FromImage(bmp))
            {
                var font = new Font("Microsoft YaHei UI", 7f);
                var labelRows = new List<Tuple<float, float, float>>();
                foreach (var m in _markers)
                {
                    // 旧数据兼容：结束/崩溃 60 秒内的 gap 不再画（以前会叠出"续接"）
                    if (m.Kind == "gap")
                    {
                        bool covered = false;
                        foreach (var e in _markers)
                        {
                            if (e.Kind != "end" && e.Kind != "crash") continue;
                            if (Math.Abs((e.Time - m.Time).TotalSeconds) <= 60) { covered = true; break; }
                        }
                        if (covered) continue;
                    }
                    DateTime t0 = _tTime[from];
                    DateTime t1 = _tTime[from + count - 1];
                    if (m.Time < t0 || m.Time > t1) continue;
                    int idx = -1;
                    for (int q = from; q < from + count; q++) { if (_tTime[q] >= m.Time) { idx = q; break; } }
                    if (idx < 0) continue;
                    float frac = (idx - from) / (float)(count - 1);
                    float x = 6f + frac * (bmp.Width - 12);
                    Color col = m.Kind == "start" ? Color.FromArgb(210, 110, 205, 140)
                              : m.Kind == "end" ? Color.FromArgb(210, 120, 170, 240)
                              : m.Kind == "crash" ? Color.FromArgb(220, 235, 90, 90)
                              : m.Kind == "down" ? Color.FromArgb(220, 232, 150, 70)
                              : m.Kind == "config" ? Color.FromArgb(230, 86, 214, 178)
                              : Color.FromArgb(120, 150, 150, 172);
                    using (var pen = new Pen(col, m.Kind == "gap" ? 1f : 1.6f))
                    {
                        if (m.Kind == "gap") pen.DashStyle = DashStyle.Dash;
                        g.DrawLine(pen, x, 4, x, bmp.Height - 4);
                    }
                    string txt = MarkerText(m);
                    using (var brush = new SolidBrush(col))
                    {
                        SizeF sz = g.MeasureString(txt, font);
                        float tx = x - sz.Width - 4;
                        if (tx < 2) tx = x + 4;
                        // 标签避让：挨得近的标记往上错开一行，避免文字叠在一起
                        float ty = bmp.Height - 18;
                        for (int row = 0; row < 4; row++)
                        {
                            bool clash = false;
                            foreach (var used in labelRows)
                            {
                                if (Math.Abs(used.Item2 - ty) < 1 && tx < used.Item3 && tx + sz.Width > used.Item1) { clash = true; break; }
                            }
                            if (!clash) break;
                            ty -= 13;
                        }
                        labelRows.Add(new Tuple<float, float, float>(tx, ty, tx + sz.Width));
                        g.DrawString(txt, font, brush, tx, ty);
                    }
                }
                font.Dispose();
            }
        }
        catch { }
    }

    private void UpdateScrollbar(int total, int span)
    {
        // 实验页盖住主页面时，时间轴拖动条必须保持隐藏，否则会横在列表中间
        if (_expPage != null && _expPage.Visible) { _barTrack.Visible = false; return; }
        if (total <= span) { _barTrack.Visible = false; return; }
        _barTrack.Visible = true;
        int w = _barTrack.Width;
        int tw = Math.Max(S(60), (int)Math.Round(w * (span / (double)total)));
        if (tw > w) tw = w;
        if (_barThumb.Width != tw) _barThumb.Width = tw;
        int travel = Math.Max(0, w - tw);
        int scrollable = Math.Max(1, total - span);
        int pos = (int)Math.Round(travel * (1 - Math.Min(1.0, _shiftPts / (double)scrollable)));
        _barThumb.Left = pos;
        _barTrack.BringToFront();
    }

    /// <summary>Thumb position -> view offset. Called while dragging or after a track click.</summary>
    private void SetShiftFromThumb()
    {
        int total = _tTime.Count;
        int span = Math.Min(_spanPts, Math.Max(1, total));
        int scrollable = Math.Max(0, total - span);
        int travel = Math.Max(1, _barTrack.Width - _barThumb.Width);
        double ratio = Math.Min(1.0, Math.Max(0.0, _barThumb.Left / (double)travel));
        _shiftPts = (int)Math.Round((1 - ratio) * scrollable);
        if (_shiftPts < 0) _shiftPts = 0;
        if (_shiftPts > scrollable) _shiftPts = scrollable;
        _followLive = (_shiftPts <= 0);
        if (!_followLive)
        {
            _lblHint.Text = I18n.T("HintPaused", "回看中：拖回最右侧恢复跟随（45 秒不动也会自动恢复）");
            _lblHint.ForeColor = CDim;
        }
        Draw();
    }

    /// <summary>Mouse wheel paging: positive delta goes further back in time.</summary>
    private void ShiftView(int dir)
    {
        int total = _tTime.Count;
        int span = Math.Min(_spanPts, Math.Max(1, total));
        int scrollable = Math.Max(0, total - span);
        if (scrollable <= 0) return;
        int step = Math.Max(1, span / 4);
        _shiftPts += dir * step;
        if (_shiftPts < 0) _shiftPts = 0;
        if (_shiftPts > scrollable) _shiftPts = scrollable;
        _followLive = (_shiftPts <= 0);
        Draw();
    }

    private void OnChartHover(PictureBox box, MouseEventArgs e, bool isGpu)
    {
        int total = _tTime.Count;
        if (total < 2) return;
        int span = Math.Min(_spanPts, total);
        int to = total - _shiftPts;
        int from = Math.Max(0, to - span);
        int count = to - from;
        if (count < 2) return;
        double usable = box.Width - 12.0;
        double frac = (e.X - 6.0) / usable;
        if (frac < 0) frac = 0; if (frac > 1) frac = 1;
        int idx = (int)Math.Round(frac * (count - 1));
        if (isGpu) _hoverGpu = idx; else _hoverCpu = idx;

        // 提示框：贴着鼠标显示该点的数值与时刻
        int abs = from + idx;
        string txt;
        if (isGpu)
        {
            double t = abs < _gTemp.Count ? _gTemp[abs] : 0;
            double pw = abs < _gPower.Count ? _gPower[abs] : 0;
            string when = abs < _tTime.Count ? _tTime[abs].ToString("HH:mm:ss") : "";
            txt = string.Format(I18n.L("温度 {0:0.0}°C   功耗 {1:0}W   {2}", "Temp {0:0.0}°C   Power {1:0}W   {2}"), t, pw, when);
        }
        else
        {
            double t = abs < _cTemp.Count ? _cTemp[abs] : 0;
            double f2 = abs < _cFreq.Count ? _cFreq[abs] : 0;
            string when = abs < _cTime.Count ? _cTime[abs].ToString("HH:mm:ss") : "";
            txt = string.Format(I18n.L("温度 {0:0}°C   频率 {1:0}MHz   {2}", "Temp {0:0}°C   Clock {1:0}MHz   {2}"), t, f2, when);
        }
        _tip.Text = txt;
        Size sz = TextRenderer.MeasureText(txt, _tip.Font);
        int tipW = sz.Width + S(14);
        int tipH = sz.Height + S(8);
        int tipX = box.Left + e.X + S(14);
        if (tipX + tipW > ClientSize.Width - S(4)) tipX = box.Left + e.X - tipW - S(10);
        if (tipX < S(2)) tipX = S(2);
        int tipY = box.Top + e.Y - tipH - S(6);
        if (tipY < S(2)) tipY = box.Top + e.Y + S(18);
        _tip.Bounds = new Rectangle(tipX, tipY, tipW, tipH);
        _tip.Visible = true;
        _tip.BringToFront();

        // 只在悬停位置真的变了、且距上次重画超过 50ms 时才重画，避免鼠标一动就卡
        bool moved = (isGpu ? _lastHoverGpu : _lastHoverCpu) != idx;
        _lastHoverGpu = isGpu ? idx : _lastHoverGpu;
        _lastHoverCpu = isGpu ? _lastHoverCpu : idx;
        if (moved && (DateTime.Now - _lastHoverDraw).TotalMilliseconds >= 50)
        {
            _lastHoverDraw = DateTime.Now;
            Draw();
        }
    }

    // ── helpers ─────────────────────────────────────────────────
    private static string Fmt(double v, string f) { return v.ToString(f, CultureInfo.InvariantCulture); }
    private static double[] Slice(List<double> src, int from, int count)
    {
        var arr = new double[count];
        for (int i = 0; i < count; i++) arr[i] = src[from + i];
        return arr;
    }
    private static double Min(double[] a) { double m = a[0]; for (int i = 1; i < a.Length; i++) if (a[i] < m) m = a[i]; return m; }
    private static double Max(double[] a) { double m = a[0]; for (int i = 1; i < a.Length; i++) if (a[i] > m) m = a[i]; return m; }

    private string ThrottleText(ulong mask)
    {
        // P8/P5 待机时 NVIDIA 也会置位，这时显示"待机"更有意义
        if (_lastClock < 600 && _lastUtil < 5) return I18n.T("ThrottleIdle", "待机");
        // nvmlClocksEventReasons 的真实位定义：
        //   0x1  GpuIdle            0x2  ApplicationsClocks
        //   0x4  SwPowerCap         0x8  HwSlowdown
        //   0x10 SyncBoost          0x20 SwThermalSlowdown
        //   0x40 HwThermalSlowdown  0x80 HwPowerBrake
        if ((mask & 0x40UL) != 0 || (mask & 0x20UL) != 0) return I18n.T("ThrottleThermal", "温度墙");
        if ((mask & 0x4UL) != 0) return I18n.T("ThrottlePower", "功耗墙");
        if ((mask & 0x8UL) != 0 || (mask & 0x80UL) != 0) return I18n.T("ThrottleHw", "硬件降频");
        if ((mask & 0x2UL) != 0) return I18n.T("ThrottleApp", "应用限频");
        return I18n.T("ThrottleNone", "正常");
    }

    private string PStateText(string ps)
    {
        if (ps == "P0") return I18n.T("PStateFull", "P0 满速");
        if (ps == "-" || string.IsNullOrEmpty(ps)) return "-";
        return ps;
    }

    private void OpenPath(string path)
    {
        try { Directory.CreateDirectory(path); Process.Start("explorer.exe", "\"" + path + "\""); } catch { }
    }

    // ── menu actions ────────────────────────────────────────────
    private bool _logging = true;

    private void ToggleLogging()
    {
        if (_logging)
        {
            _timer.Stop();
            _logging = false;
            _lblStatus.Text = "◼ " + I18n.T("StatusIdle", "已停止");
            _lblStatus.ForeColor = CDim;
            _miStart.Text = I18n.T("MenuStart", "开始记录");
        }
        else
        {
            _store.StartLog(_game != null ? SafeName(_game.Name) : "system", 500);
            _tail.Clear();
            _timer.Start();
            _logging = true;
            _lblStatus.Text = "● " + I18n.T("StatusRec", "记录中");
            _lblStatus.ForeColor = CAccent;
            _miStart.Text = I18n.T("MenuStop", "停止记录");
        }
    }

    private void ClearAllData()
    {
        var ans = UiBox.Show(I18n.T("ClearAsk", "确定清空全部历史数据？会删除 logs 和 reports 里的所有文件，不可恢复。"),
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (ans != DialogResult.Yes) return;
        _timer.Stop();
        try
        {
            foreach (string sub in new[] { "logs", "reports" })
            {
                string dir = Path.Combine(_root, sub);
                if (Directory.Exists(dir))
                    foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    { try { File.Delete(f); } catch { } }
            }
            _tTime.Clear(); _gTemp.Clear(); _gPower.Clear();
            _cTime.Clear(); _cTemp.Clear(); _cFreq.Clear();
            _markers.Clear();
            _store.SaveMarkers(_markers);
            _sessionCount = 0;
            _store.StartLog(_game != null ? SafeName(_game.Name) : "system", 500);
            _lblHint.Text = I18n.T("ClearDone", "已清空全部历史");
        }
        catch { }
        _logging = true;
        _timer.Start();
        Draw();
    }

    private void ShowShaderCache()
    {
        string body = ShaderCache.Describe();
        if (UiBox.Show(this, body + Environment.NewLine + I18n.L("清空后请重启游戏；改过画质一定要这样做一次。", "Restart the game afterwards; always do this once after changing graphics settings."),
                       I18n.L("清理着色器缓存", "Clear shader cache"), MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
            return;

        int failed;
        long freed = ShaderCache.Clear(out failed);
        UiBox.Show(this, string.Format(I18n.L("已释放 {0:0.0} MB{1}。请重启游戏。", "Freed {0:0.0} MB{1}. Restart the game now."),
                                       freed / 1048576.0, failed > 0 ? string.Format(I18n.L("，{0} 个文件被占用未删", ", {0} files were in use"), failed) : ""),
                   I18n.L("清理完成", "Done"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ShowStabilityCheck()
    {
        string commands;
        string body = StabilityCheck.BuildReport(out commands);
        using (var dlg = new ApplyDialog(Text, I18n.L("显卡驱动 / 系统图形设置检查", "GPU driver / Windows graphics settings check"), body,
                                         I18n.L("复制修复命令", "Copy fix commands"), I18n.L("关闭", "Close"), false, DialogResult.Cancel))
        {
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                try { Clipboard.SetText(commands); } catch { }
                UiBox.Show(this, I18n.L("已复制。请用管理员 PowerShell 粘贴执行，然后重启。", "Copied. Paste into an elevated PowerShell, then reboot."),
                           I18n.L("修复命令", "Fix commands"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    private bool _thermalRunning;

    /// <summary>散热体检：后台压 60 秒 CPU，测热阻并与基线比较。</summary>
    private void RunThermalCheck()
    {
        if (_thermalRunning) return;
        _thermalRunning = true;
        string oldHint = _lblHint.Text;
        _lblHint.Text = I18n.L("散热体检中（60 秒）… 请勿关闭程序", "Cooling check running (60 s)... keep the app open");
        _lblHint.ForeColor = CWarn;
        string root = _root;
        System.Threading.Tasks.Task.Factory.StartNew(delegate
        {
            ThermalCheck.Result res = ThermalCheck.Run(root, 60);
            try
            {
                BeginInvoke((Action)delegate
                {
                    _thermalRunning = false;
                    _lblHint.Text = oldHint;
                    _lblHint.ForeColor = CDim;
                    if (!res.Ok)
                    {
                        using (var d = new ApplyDialog(Text, I18n.L("体检未完成", "Cooling check incomplete"), res.Detail,
                                                       I18n.L("确定", "OK"), "", true, DialogResult.Cancel))
                            d.ShowDialog(this);
                        return;
                    }
                    string head = I18n.L("散热", "Cooling: ") + res.Verdict + "（" + res.Resistance.ToString("0.00") + " °C/W）";
                    string body = res.Detail + "\r\n\r\n" +
                        (res.Verdict == "正常" ? I18n.L("散热与该机型基线一致，不需要重新涂硅脂。", "Cooling matches the machine baseline - no repaste needed.") :
                         res.Verdict == "偏弱" ? I18n.L("比基线差 10~30%：建议清理灰尘、检查风扇曲线。", "10-30% worse than baseline: clean the fans and check the fan curve.") :
                                                  I18n.L("比基线差 30% 以上：建议检查硅脂、散热器压力或铜管。", "More than 30% worse: check the paste, mounting pressure or heat pipes."));
                    using (var d = new ApplyDialog(Text, head, body, I18n.L("确定", "OK"), "", true, DialogResult.Cancel))
                        d.ShowDialog(this);
                });
            }
            catch { }
        });
    }

    private void ShowStatusApi()
    {
        try
        {
            // 按界面语言挑文档：zh-CN/zh-TW/en-US 有专门文件，其它语言看 Status-API.<code>.md
            string code = I18n.Code ?? "zh-CN";
            string name = "Status-API.md";
            if (code.StartsWith("en", StringComparison.OrdinalIgnoreCase)) name = "Status-API.en.md";
            else if (code.StartsWith("zh-TW", StringComparison.OrdinalIgnoreCase)) name = "Status-API.zh-TW.md";
            else if (!code.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) name = "Status-API." + code + ".md";

            string doc = Path.Combine(_root, "docs", name);
            if (!File.Exists(doc)) doc = Path.Combine(_root, "docs", "Status-API.en.md");
            if (!File.Exists(doc)) doc = Path.Combine(_root, "docs", "Status-API.md");
            if (File.Exists(doc)) { Process.Start("notepad.exe", "\"" + doc + "\""); return; }
        }
        catch { }
        string body = I18n.L("状态接口（供其他程序调用）\n\n", "Status API (for other programs to call)\n\n") +
                      I18n.L("命令行：\n", "Command line:\n") +
                      "  " + Application.ExecutablePath + " -Status\n\n" +
                      I18n.L("输出（一行 JSON，schema 1）：\n", "Output (one JSON line, schema 1):\n") +
                      "  {\"schema\":1,\"api\":\"1.0\",\"gpu_temp_c\":38,\"gpu_power_w\":27,\n" +
                      "   \"gpu_faults_30m\":0,\"power_limit_w\":150,...}\n\n" +
                      I18n.L("常用开关：\n", "Common switches:\n") +
                      I18n.L("  -Status         当前状态 JSON\n", "  -Status         current status JSON\n") +
                      I18n.L("  -TestGpuReport  24 小时显卡报错统计\n", "  -TestGpuReport  24 h GPU fault stats\n") +
                      I18n.L("  -TestPower      EC / 电池 / 关机事件统计\n\n", "  -TestPower      EC / battery / shutdown event stats\n\n") +
                      I18n.L("Python 示例：\n", "Python example:\n") +
                      "  import subprocess, json\n" +
                      "  out = subprocess.check_output([r\"" + Application.ExecutablePath + "\", \"-Status\"], text=True, encoding=\"utf-8\")\n" +
                      "  s = json.loads(out.strip())\n\n" +
                      I18n.L("完整字段说明见 docs\\Status-API.md", "Full field reference: docs\\Status-API.en.md");
        var dlg = new TextDialog(I18n.L("状态接口说明", "Status API"), body, false, null);
        dlg.ShowDialog(this);
    }

    private void ShowDonate()
    {
        try
        {
            using (var dlg = new DonateForm(_root)) dlg.ShowDialog(this);
        }
        catch (Exception ex) { LogLine("donate failed: " + ex.Message); }
    }

    /// <summary>显示/隐藏底部支持栏，并把选择写进 data\ui.ini（保留其它键）。</summary>
    private void SetSupportBarVisible(bool show)
    {
        try
        {
            string ini = Path.Combine(_root, "data", "ui.ini");
            var keep = new System.Collections.Generic.List<string>();
            if (File.Exists(ini))
            {
                foreach (string raw in File.ReadAllLines(ini, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("support_bar=")) continue;
                    if (line.Length > 0) keep.Add(line);
                }
            }
            if (!show) keep.Add("support_bar=0");
            Directory.CreateDirectory(Path.GetDirectoryName(ini));
            File.WriteAllText(ini, string.Join(Environment.NewLine, keep.ToArray()) + (keep.Count > 0 ? Environment.NewLine : ""), new UTF8Encoding(false));

            if (show && _supportBar == null)
            {
                _supportBar = SupportBar.Create(_root, ShowDonate);
                if (_supportBar != null)
                {
                    _supportBar.Location = new Point(S(8), ClientSize.Height - _supportBar.Height - S(4));
                    _supportBar.Width = ClientSize.Width - S(16);
                    _supportBar.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
                    Controls.Add(_supportBar);
                    _supportBar.BringToFront();
                }
            }
            else if (!show && _supportBar != null)
            {
                Controls.Remove(_supportBar);
                _supportBar.Dispose();
                _supportBar = null;
            }
        }
        catch (Exception ex) { LogLine("support bar toggle failed: " + ex.Message); }
    }

    private void ShowVramDialog()
    {
        try
        {
            var top = VramTools.Top(6);
            var sb = new StringBuilder();
            sb.AppendLine(I18n.L("当前显存占用（前 6 名）：", "VRAM used (top 6):"));
            if (top.Count == 0) sb.AppendLine(I18n.L("  读不到按进程统计（可能没有权限）", "  per-process counters unavailable"));
            foreach (var c in top)
                sb.AppendLine("  " + c.Mb + " MB   " + c.Name);
            sb.AppendLine();
            sb.AppendLine(I18n.L("可以尝试：让 ComfyUI 卸载模型、关闭壁纸类程序；其它程序需要手动关闭。",
                                 "Can try: ask ComfyUI to unload models, close wallpaper apps; others must be closed manually."));
            if (UiBox.Show(sb.ToString() + "\r\n\r\n" + I18n.L("要尝试一键释放吗？", "Try releasing now?"),
                           I18n.L("显存占用", "VRAM usage"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            string msg;
            bool comfy = VramTools.TryFreeComfyUi(out msg);
            var closed = VramTools.StopWallpaperApps();
            var after = VramTools.Top(3);
            var res = new StringBuilder();
            res.AppendLine(I18n.L("ComfyUI：", "ComfyUI: ") + (comfy ? I18n.L("已请求卸载模型", "unload requested") : I18n.L("未检测到或失败（", "not found or failed (") + msg + ")"));
            res.AppendLine(I18n.L("壁纸程序：", "Wallpaper apps: ") + (closed.Count > 0 ? string.Join(", ", closed.ToArray()) : I18n.L("无", "none")));
            res.AppendLine();
            res.AppendLine(I18n.L("释放后：", "After release:"));
            foreach (var c in after) res.AppendLine("  " + c.Mb + " MB   " + c.Name);
            UiBox.Show(res.ToString(), I18n.L("显存占用", "VRAM usage"));
        }
        catch (Exception ex) { UiBox.Show(ex.Message, I18n.L("显存占用", "VRAM usage")); }
    }

    private void ShowAbout()
    {
        string body =
            I18n.T("AppTitle", "游戏崩溃诊断器") + "   GameCrashDiag  " + AppVersion + "\n\n" +
            I18n.L("【它是什么】\n一个轻量的本地监控与崩溃取证工具：游戏运行时自动记录显卡和 CPU 的温度、功耗、频率、占用，\n",
                   "[What it is]\nA lightweight local monitor and crash-forensics tool: while a game runs it records GPU and CPU temperature, power, clock and usage,\n") +
            I18n.L("游戏闪退后自动生成一份能直接看懂的诊断报告。\n\n",
                   "and when the game crashes it writes a diagnosis report you can actually read.\n\n") +
            I18n.L("【为什么会有它】\n最早是为了排查《战地 6》的 DXGI_ERROR_DEVICE_HUNG 闪退写的。\n",
                   "[Why it exists]\nIt started out to chase DXGI_ERROR_DEVICE_HUNG crashes in Battlefield 6.\n") +
            I18n.L("在翻了几百个崩溃转储之后，发现绝大多数问题都集中在三个地方：散热、驱动、超频。\n\n",
                   "After going through hundreds of crash dumps, almost every case came down to three things: cooling, drivers, overclocking.\n\n") +
            I18n.L("【能做什么】\n", "[What it does]\n") +
            I18n.L(" · 实时监控 GPU / CPU 共 12 项指标，双曲线走势，鼠标悬停看具体数值\n",
                   " · Live monitoring of 12 GPU / CPU metrics, two trend charts, hover for exact values\n") +
            I18n.L(" · 自动识别全屏游戏，按游戏名分目录记录\n",
                   " · Detects fullscreen games and records into per-game folders\n") +
            I18n.L(" · 崩溃后自动判定并生成报告，带崩溃前 40 条遥测\n",
                   " · After a crash: verdict plus a report with the last 40 telemetry rows\n") +
            I18n.L(" · 诊断报告：硬件 / 驱动 / 当前状态 / 本次统计 / 崩溃历史 / 建议\n\n",
                   " · Diagnosis report: hardware / driver / current state / session stats / crash history / advice\n\n") +
            I18n.L("【技术】\n", "[Tech]\n") +
            I18n.L("C# + WinForms，零安装依赖；GPU 走 NVML 直连（0.09ms/次），CPU 走性能计数器，\n",
                   "C# + WinForms, no install dependencies; GPU through NVML (0.09 ms per read), CPU through performance counters,\n") +
            I18n.L("AMD / Intel 显卡通过内置的 LibreHardwareMonitor 读取。\n\n",
                   "AMD / Intel GPUs are read through the bundled LibreHardwareMonitor.\n\n") +
            I18n.L("版本: ", "Version: ") + AppVersion + I18n.L(" (C#)\n数据目录: ", " (C#)\nData dir: ") + _root +
            "\n" + StartupGuard.StatusText(Application.ExecutablePath);
        var dlg = new TextDialog(I18n.T("AboutTitle", "关于 游戏崩溃诊断器"), body, false, null);
        dlg.ShowDialog(this);
    }

    private void ShowDirectX()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(I18n.L("=== DirectX 检查 ===", "=== DirectX check ==="));
        sb.AppendLine();
        try
        {
            using (var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\DirectX"))
            {
                object v = key != null ? key.GetValue("Version") : null;
                sb.AppendLine(I18n.L("DirectX 版本: ", "DirectX version: ") + (v != null ? v.ToString() : I18n.L("未检测到", "not detected")));
            }
        }
        catch { sb.AppendLine(I18n.L("DirectX 版本: 读取失败", "DirectX version: read failed")); }

        sb.AppendLine();
        sb.AppendLine(I18n.L("核心组件:", "Core components:"));
        string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
        foreach (string name in new[] { "d3d11.dll", "d3d12.dll", "dxgi.dll", "d3dcompiler_47.dll", "dxdiagn.dll", "d3dx9_43.dll" })
        {
            string p = Path.Combine(sys, name);
            string where = File.Exists(p) ? "OK   " + p : I18n.L("缺失", "missing");
            sb.AppendLine("  " + name.PadRight(20) + where);
        }

        sb.AppendLine();
        sb.AppendLine(I18n.L("DirectX 运行时（DXSETUP）:", "DirectX runtime (DXSETUP):"));
        bool dxsetup = false;
        foreach (string dir in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "D3DCompiler_47.dll"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32")
        })
        {
            if (File.Exists(dir)) { dxsetup = true; break; }
        }
        sb.AppendLine(dxsetup ? I18n.L("  已安装或系统自带，通常无需修复", "  installed or part of Windows, a repair is usually not needed")
                              : I18n.L("  未找到，可点下方按钮运行微软官方修复", "  not found - the button below runs Microsoft's official repair"));
        sb.AppendLine();
        sb.AppendLine(I18n.L("如果游戏报 0x887A0006 / 0x887A0005，多半是显卡驱动或显存问题，建议先更新/回滚驱动。",
            "If a game reports 0x887A0006 / 0x887A0005 it is usually the GPU driver or VRAM - update or roll back the driver first."));

        var dlg = new TextDialog(I18n.L("DirectX 检查 - 游戏崩溃诊断器", "DirectX check - GameCrashDiag"), sb.ToString(), true, RunDxRepair);
        dlg.ShowDialog(this);
    }

    private void RunDxRepair()
    {
        var ans = UiBox.Show(
            I18n.L("将用管理员权限运行系统文件检查：\n\nDISM /Online /Cleanup-Image /RestoreHealth\n\n这可能需要几分钟，确定继续？",
                   "This runs a system file check as administrator:\n\nDISM /Online /Cleanup-Image /RestoreHealth\n\nIt can take a few minutes. Continue?"),
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (ans != DialogResult.Yes) return;
        try
        {
            var psi = new ProcessStartInfo("cmd.exe",
                "/c echo " + I18n.L("正在修复 DirectX 组件...", "Repairing DirectX components...") + " & DISM /Online /Cleanup-Image /RestoreHealth & pause")
            { Verb = "runas", UseShellExecute = true };
            Process.Start(psi);
        }
        catch (Exception ex) { UiBox.Show(I18n.L("启动失败: ", "Start failed: ") + ex.Message, Text); }
    }

    private string _updateLatestTag = null;
    private string _updateAssetUrl = null;
    private string _updateHtmlUrl = null;

    /// <summary>启动后后台检查一次（每天最多一次），发现新版本弹气泡，不打扰。</summary>
    private void AutoCheckUpdate()
    {
        try
        {
            string state = Path.Combine(_root, "data", "update-state.txt");
            DateTime last = DateTime.MinValue;
            if (File.Exists(state))
            {
                DateTime.TryParse(File.ReadAllText(state).Trim(), out last);
            }
            if ((DateTime.Now - last).TotalHours < 24) return;

            var worker = new System.ComponentModel.BackgroundWorker();
            worker.DoWork += (s, e) => { e.Result = Updater.Check(AppVersion); };
            worker.RunWorkerCompleted += (s, e) =>
            {
                try
                {
                    File.WriteAllText(state, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                    var r = e.Result as Updater.Result;
                    if (r == null || !r.Ok || !r.IsNewer) return;
                    _updateLatestTag = r.LatestTag;
                    _updateAssetUrl = r.AssetUrl;
                    _updateHtmlUrl = r.HtmlUrl;
                    ShowUpdateBadge(r.LatestTag, r.HtmlUrl);
                    try
                    {
                        File.WriteAllText(Path.Combine(_root, "data", "update-available.txt"),
                            r.LatestTag + "|" + r.HtmlUrl, new System.Text.UTF8Encoding(false));
                    }
                    catch { }
                    LogLine("update available: " + r.LatestTag + " (current " + AppVersion + ")");
                }
                catch { }
            };
            worker.RunWorkerAsync();
        }
        catch { }
    }

    /// <summary>右上角红字提示有新版本，点一下打开下载页。</summary>
    /// <summary>菜单里的"检查更新"：有新版本时加粗 + 琥珀色。</summary>
    private void RefreshUpdateMenu()
    {
        try
        {
            if (_miUpdate == null) return;
            bool hasNew = !string.IsNullOrEmpty(_updateLatestTag);
            _miUpdate.Text = hasNew
                ? I18n.T("MenuUpdate", "检查更新") + I18n.L("（发现 " + _updateLatestTag + "）", " (" + _updateLatestTag + " available)")
                : I18n.T("MenuUpdate", "检查更新");
            _miUpdate.Font = hasNew ? new Font(_menu.Font, FontStyle.Bold) : _menu.Font;
            _miUpdate.ForeColor = hasNew ? Color.FromArgb(232, 176, 74) : CText;
        }
        catch { }
    }

    private void ShowUpdateBadge(string tag, string url)
    {
        try
        {
            if (_chipUpdate == null) return;
            _updateLatestTag = tag;
            if (!string.IsNullOrEmpty(url)) _updateHtmlUrl = url;
            _chipUpdate.Text = I18n.L("有新版本 " + tag + " 可更新", tag + " available");
            _chipUpdate.Visible = true;
            try { _chipUpdate.BringToFront(); } catch { }
            RefreshUpdateMenu();
        }
        catch { }
    }

    /// <summary>启动时读上次记下的"有新版本"，离线也能提示。</summary>
    private void LoadUpdateBadge()
    {
        try
        {
            string path = Path.Combine(_root, "data", "update-available.txt");
            if (!File.Exists(path)) return;
            string[] parts = File.ReadAllText(path).Trim().Split('|');
            if (parts.Length >= 1 && !string.IsNullOrEmpty(parts[0]))
            {
                if (Updater.CompareVersions(parts[0], AppVersion) > 0)
                {
                    ShowUpdateBadge(parts[0], parts.Length > 1 ? parts[1] : Updater.PageUrl);
                }
                else
                {
                    // 升级之后旧记录会残留：只有比当前新才显示
                    try { File.Delete(path); } catch { }
                    try { if (_chipUpdate != null) _chipUpdate.Visible = false; } catch { }
                }
            }
        }
        catch { }
    }

    private void CheckUpdates()
    {
        _lblHint.Text = I18n.L("正在检查更新...", "Checking for updates...");
        _lblHint.ForeColor = CDim;
        var worker = new System.ComponentModel.BackgroundWorker();
        worker.DoWork += (s, e) => { e.Result = Updater.Check(AppVersion); };
        worker.RunWorkerCompleted += (s, e) =>
        {
            var r = e.Result as Updater.Result;
            if (r == null || !r.Ok)
            {
                _lblHint.Text = I18n.L("检查更新失败：", "Update check failed: ") + (r != null ? r.Error : I18n.L("未知错误", "unknown error"));
                _lblHint.ForeColor = CWarn;
                UiBox.Show(I18n.L("检查更新失败：", "Update check failed: ") + "\r\n\r\n" + (r != null ? r.Error : I18n.L("未知错误", "unknown error")) + "\r\n\r\n" +
                    I18n.L("可以手动打开下载页：", "You can open the download page manually:") + "\r\n" + Updater.PageUrl, Text);
                return;
            }
            _lblHint.Text = I18n.L("已检查更新：最新 ", "Update check done: latest ") + r.LatestTag + I18n.L("，当前 ", ", current ") + AppVersion;
            _lblHint.ForeColor = CDim;
            if (!r.IsNewer)
            {
                int cmp = Updater.CompareVersions(r.LatestTag, AppVersion);
                string head = cmp == 0
                    ? I18n.L("已经是最新版本", "Already up to date")
                    : I18n.L("本地版本比发布版新", "Local build is newer than the latest release");
                string body = I18n.L("当前版本：", "Current version: ") + AppVersion + "\r\n" +
                              I18n.L("发布版本：", "Released version: ") + r.LatestTag +
                              (cmp < 0 ? "\r\n\r\n" + I18n.L("（本地预览版，未发布到 GitHub）", "(local preview build, not published to GitHub)") : "");
                using (var dlg = new ApplyDialog(Text, head, body, I18n.L("确定", "OK"), "", true, DialogResult.Cancel))
                    dlg.ShowDialog(this);
                return;
            }
            string notes = TrimNotes(r.Notes, 900);
            string headNew = I18n.L("发现新版本：", "New version available: ") + r.LatestTag;
            string bodyNew = I18n.L("当前版本：", "Current version: ") + AppVersion + "\r\n" +
                          I18n.L("最新版本：", "Latest version: ") + r.LatestTag + "\r\n" +
                          I18n.L("发布日期：", "Published: ") + r.PublishedAt +
                          (notes.Length > 0 ? "\r\n\r\n" + I18n.L("本次更新：", "What's new:") + "\r\n" + notes : "");
            using (var dlg = new ApplyDialog(Text, headNew, bodyNew, I18n.L("确定", "OK"), "", true, DialogResult.Cancel))
                dlg.ShowDialog(this);

            if (UiBox.Show(I18n.L("要现在下载并安装吗？", "Download and install now?"), Text,
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                DownloadUpdate(r);
            else
            {
                try { Process.Start(r.HtmlUrl); } catch { }
            }
        };
        worker.RunWorkerAsync();
    }

    private static string TrimNotes(string notes, int max)
    {
        if (string.IsNullOrEmpty(notes)) return "";
        string s = notes.Replace("\r", "").Trim();
        // 去掉 markdown 标题符号和多余空行
        var lines = new List<string>();
        foreach (string raw in s.Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("#")) line = line.TrimStart('#').Trim();
            if (line.Length == 0 && lines.Count > 0 && lines[lines.Count - 1].Length == 0) continue;
            lines.Add(line);
        }
        s = string.Join("\n", lines.ToArray()).Trim();
        if (s.Length > max) s = s.Substring(0, max) + "…";
        return s;
    }

    /// <summary>下载安装包（校验大小与 sha256）后运行安装程序。</summary>
    private void DownloadUpdate(Updater.Result r)
    {
        if (string.IsNullOrEmpty(r.AssetUrl))
        {
            try { Process.Start(r.HtmlUrl); } catch { }
            return;
        }
        _lblHint.Text = I18n.L("正在下载更新...", "Downloading update...");
        _lblHint.ForeColor = CWarn;
        string target = Path.Combine(Path.GetTempPath(), "GameCrashDiag7-" + r.LatestTag + "-setup.exe");
        var worker = new System.ComponentModel.BackgroundWorker();
        string error = "";
        worker.DoWork += (s, e) =>
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "GameCrashDiag");
                    wc.DownloadFile(r.AssetUrl, target);
                }
                var fi = new FileInfo(target);
                if (r.AssetSize > 0 && fi.Length != r.AssetSize)
                    throw new Exception("size mismatch: " + fi.Length + " != " + r.AssetSize);
                if (!string.IsNullOrEmpty(r.Digest) && r.Digest.StartsWith("sha256:"))
                {
                    string want = r.Digest.Substring(7).Trim().ToLowerInvariant();
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    using (var fs = File.OpenRead(target))
                    {
                        byte[] hash = sha.ComputeHash(fs);
                        var sb = new System.Text.StringBuilder();
                        foreach (byte b in hash) sb.Append(b.ToString("x2"));
                        if (sb.ToString() != want) throw new Exception("sha256 mismatch");
                    }
                }
            }
            catch (Exception ex) { error = ex.Message; }
        };
        worker.RunWorkerCompleted += (s, e) =>
        {
            if (error.Length > 0)
            {
                try { if (File.Exists(target)) File.Delete(target); } catch { }
                _lblHint.Text = I18n.L("下载失败", "Download failed");
                _lblHint.ForeColor = CWarn;
                UiBox.Show(I18n.L("下载失败：", "Download failed: ") + error + "\r\n\r\n" +
                           I18n.L("可以手动打开下载页：", "You can open the download page manually:") + "\r\n" + r.HtmlUrl, Text);
                return;
            }
            _lblHint.Text = I18n.L("更新已下载", "Update downloaded");
            _lblHint.ForeColor = CAccent;
            if (UiBox.Show(I18n.L("下载完成，将退出并运行安装程序。继续吗？", "Downloaded. The app will exit and run the installer. Continue?"),
                           Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { Process.Start(target); } catch (Exception ex) { UiBox.Show(ex.Message, Text); return; }
            _exitFlag = true;
            Close();
        };
        worker.RunWorkerAsync();
    }

    /// <summary>后台自动检查（启动后 1 分钟一次，之后每 12 小时），只更新徽标，不弹窗。</summary>
    private void StartAutoUpdateCheck()
    {
        var timer = new Timer();
        timer.Interval = 60 * 1000;
        timer.Tick += (s, e) =>
        {
            timer.Interval = 12 * 60 * 60 * 1000;
            var worker = new System.ComponentModel.BackgroundWorker();
            worker.DoWork += (s2, e2) => { e2.Result = Updater.Check(AppVersion); };
            worker.RunWorkerCompleted += (s2, e2) =>
            {
                try
                {
                    var r = e2.Result as Updater.Result;
                    if (r == null || !r.Ok || !r.IsNewer) return;
                    ShowUpdateBadge(r.LatestTag, r.HtmlUrl);
                    File.WriteAllText(Path.Combine(_root, "data", "update-available.txt"),
                        r.LatestTag + "|" + r.HtmlUrl, new System.Text.UTF8Encoding(false));
                }
                catch { }
            };
            worker.RunWorkerAsync();
        };
        timer.Start();
    }

    private void RunUninstaller()
    {
        string script = Path.Combine(_root, "uninstall6.ps1");
        if (!File.Exists(script))
        {
            UiBox.Show(I18n.L("找不到卸载脚本 uninstall6.ps1，请从安装目录手动删除。",
                "Uninstall script uninstall6.ps1 not found - delete the folder manually from the install directory."), Text);
            return;
        }
        var ans = UiBox.Show(I18n.L("确定要卸载本程序吗？日志和崩溃报告会保留。",
            "Uninstall this app? Logs and crash reports are kept."), Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (ans != DialogResult.Yes) return;
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"")
            { UseShellExecute = true };
            Process.Start(psi);
            _exitFlag = true;
            Close();
        }
        catch (Exception ex) { UiBox.Show(I18n.L("启动卸载程序失败: ", "Could not start the uninstaller: ") + ex.Message, Text); }
    }

    private void SwitchLanguage(string code)
    {
        try
        {
            string dir = Path.Combine(_root, "data");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "settings.ini"), "lang=" + code, new System.Text.UTF8Encoding(false));
            // 提示语用"目标语言"显示：切到俄语就用俄语问，而不是用当前语言问
            string oldCode = I18n.Code;
            string langDir = Path.Combine(_root, "lang");
            DialogResult ans;
            try
            {
                I18n.Load(langDir, code);
                string askTitle = I18n.T("AppTitle", I18n.L("游戏崩溃诊断器", "GameCrashDiag"));
                string askBody = I18n.L("语言将在重启后生效，现在就重启吗？", "Language will be applied after restart. Restart now?");
                ans = UiBox.Show(askBody, askTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            }
            finally
            {
                I18n.Load(langDir, oldCode);
            }
            if (ans != DialogResult.Yes) return;
            var psi = new ProcessStartInfo(Application.ExecutablePath);
            Process.Start(psi);
            _exitFlag = true;
            Close();
        }
        catch { }
    }

    // ── diagnosis dialog ────────────────────────────────────────
    /// <summary>找到崩溃时间附近（±5 分钟）最新的 .mdmp。</summary>
    private static string FindRecentDump(DateTime around)
    {
        var dirs = new List<string>();
        try { dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Battlefield 6", "CrashDumps")); } catch { }
        try { dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps")); } catch { }
        string best = "";
        TimeSpan bestDelta = TimeSpan.MaxValue;
        foreach (string d in dirs)
        {
            try
            {
                if (!Directory.Exists(d)) continue;
                foreach (string f in Directory.GetFiles(d, "*.mdmp"))
                {
                    TimeSpan delta = (File.GetLastWriteTime(f) - around).Duration();
                    if (delta <= TimeSpan.FromMinutes(5) && delta < bestDelta) { best = f; bestDelta = delta; }
                }
            }
            catch { }
        }
        return best;
    }

    private void ParseDumpInteractive()
    {
        using (var dlg = new OpenFileDialog())
        {
            dlg.Title = I18n.L("选择崩溃转储", "Choose a crash dump");
            dlg.Filter = "Crash dump (*.mdmp)|*.mdmp|All files (*.*)|*.*";
            try
            {
                string guess = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Battlefield 6", "CrashDumps");
                if (Directory.Exists(guess)) dlg.InitialDirectory = guess;
            }
            catch { }
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            var text = new TextDialog(I18n.L("崩溃转储解析", "Crash dump analysis"), DumpParser.Describe(DumpParser.Parse(dlg.FileName)), false, null);
            text.ShowDialog(this);
        }
    }

    /// <summary>关闭 GPU 锁频/功耗限制和 CPU PL，回到原配；下次进游戏不再下发。</summary>
    private void DisableAllLimits()
    {
        try
        {
            GpuControl.Disable();
            CpuPower.Disable();
            AddConfigMarker(I18n.L("关闭全部限制", "limits off"));
            UiBox.Show(this,
                I18n.L("已关闭 GPU 锁频/功耗限制和 CPU PL，下次进游戏恢复原配。",
                       "GPU clock/power limits and CPU PL are now off; the next game runs stock.") + Environment.NewLine +
                I18n.L("注意：之后如果接受崩溃卡片的降档建议，限制会重新启用。",
                       "Note: accepting a step-down offer after a crash will turn them back on."),
                I18n.L("缓解档位", "Mitigation"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            UiBox.Show(this, I18n.L("关闭限制失败：", "Failed to turn limits off: ") + ex.Message,
                       I18n.L("缓解档位", "Mitigation"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>进入维护模式：暂停监控，助手关闭 PawnIO；用于更新飞智/驱动等。</summary>
    private void EnterMaintenanceMode()
    {
        try
        {
            if (MaintenanceMode.IsActive(_root))
            {
                UiBox.Show(this, I18n.L("当前已经在维护模式。", "Maintenance mode is already active."),
                           I18n.L("维护模式", "Maintenance mode"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_game != null)
            {
                UiBox.Show(this, I18n.L("游戏正在记录中，不能进入维护模式。请先退出游戏。",
                                       "A game is being recorded - exit the game before entering maintenance mode."),
                           I18n.L("维护模式", "Maintenance mode"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string text =
                I18n.L("维护模式用于更新飞智空间站、显卡驱动等可能替换驱动文件的操作。",
                       "Use maintenance mode before updating Flydigi Space Station, GPU drivers, etc.") + "\r\n\r\n" +
                I18n.L("进入后：", "While active:") + "\r\n" +
                I18n.L("· 暂停本程序的监控与记录", "- monitoring and recording are paused") + "\r\n" +
                I18n.L("· 暂停 CPU 温度采集，并让提权助手关闭 PawnIO（释放驱动文件占用）",
                       "- CPU temperature sampling stops and the elevated helper closes PawnIO (releasing the driver file)") + "\r\n" +
                I18n.L("· 不会修改飞智空间站或散热底座", "- Flydigi Space Station and the cooling pad are not modified") + "\r\n\r\n" +
                I18n.L("更新完成后，请在「设置 → 退出维护模式」恢复监控。",
                       "When done, resume via Settings -> Exit maintenance mode.");
            if (UiBox.Show(this, text, I18n.L("进入维护模式", "Enter maintenance mode"),
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            MaintenanceMode.Enter(_root);
            LogLine("maintenance mode entered");
            _lblHint.Text = I18n.L("维护模式：监控已暂停，CPU 温度采集准备释放 PawnIO；更新完成后请退出维护模式。",
                                   "Maintenance mode: monitoring paused; CPU sampling is releasing PawnIO. Exit maintenance mode when done.");
            _lblHint.ForeColor = Color.FromArgb(232, 150, 70);
            UiBox.Show(this, I18n.L("已进入维护模式。请等 2~3 秒让助手释放 PawnIO，再更新飞智/驱动；完成后在设置里退出维护模式。",
                                   "Maintenance mode on. Wait 2-3 s for the helper to release PawnIO, then run the Flydigi/driver update; exit maintenance mode when done."),
                       I18n.L("维护模式", "Maintenance mode"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { UiBox.Show(this, ex.Message, I18n.L("维护模式", "Maintenance mode")); }
    }

    private void ExitMaintenanceMode()
    {
        try
        {
            if (!MaintenanceMode.IsActive(_root))
            {
                UiBox.Show(this, I18n.L("当前没有在维护模式。", "Maintenance mode is not active."),
                           I18n.L("维护模式", "Maintenance mode"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            MaintenanceMode.Exit(_root);
            LogLine("maintenance mode exited");
            _lblHint.Text = I18n.L("已退出维护模式，监控恢复；CPU 温度采集会在几秒内重新初始化。",
                                   "Maintenance mode off; monitoring resumed and CPU sampling will reinitialize within a few seconds.");
            _lblHint.ForeColor = CDim;
            UiBox.Show(this, I18n.L("已退出维护模式。", "Maintenance mode exited."),
                       I18n.L("维护模式", "Maintenance mode"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { UiBox.Show(this, ex.Message, I18n.L("维护模式", "Maintenance mode")); }
    }

    private void ShowCpuTempHelp()
    {
        string title = I18n.L("CPU 温度精度", "CPU temperature accuracy");
        try
        {
            if (CpuSensors.IsPawnIoPresent())
            {
                UiBox.Show(this, I18n.L("PawnIO 已安装：CPU 温度使用 DTS（芯片内部温度，准确）。",
                                       "PawnIO is installed: CPU temperature uses DTS (on-die sensor, accurate)."),
                           title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string setup = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "thirdparty", "pawnio", "PawnIO_setup.exe");
            if (File.Exists(setup))
            {
                string ask =
                    I18n.L("未检测到 PawnIO。随包带有官方 PawnIO 安装程序（2.2.0，已签名）。",
                           "PawnIO was not found. The official signed PawnIO installer (2.2.0) is bundled.") + "\r\n\r\n" +
                    I18n.L("点击「是」将请求管理员权限并静默安装；安装后请重新启动本程序。",
                           "Click Yes to request administrator rights and install it silently; restart this app afterwards.") + "\r\n\r\n" +
                    I18n.L("没有 PawnIO 时 CPU 温度会退回 ACPI 热区，很多笔记本会恒定显示 95~97°C，只能当参考。",
                           "Without PawnIO, CPU temperature falls back to ACPI thermal zones, which on many laptops sit at 95-97°C and are only indicative.");
                if (UiBox.Show(this, ask, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

                var psi = new System.Diagnostics.ProcessStartInfo(setup, "-install -silent");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;
                int code;
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    p.WaitForExit();
                    code = p.ExitCode;
                }
                if (code == 0)
                    UiBox.Show(this, I18n.L("PawnIO 安装完成。请重新启动本程序以启用 DTS 温度。",
                                           "PawnIO installed. Restart this app to enable DTS temperature."),
                               title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                else if (code == 3010)
                    UiBox.Show(this, I18n.L("PawnIO 安装完成，但需要重启电脑（3010）。请重启后再使用。",
                                           "PawnIO installed but Windows requires a reboot (3010). Reboot before using it."),
                               title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    UiBox.Show(this, I18n.L("PawnIO 安装失败，退出码：", "PawnIO install failed, exit code: ") + code,
                               title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string body =
                I18n.L("未检测到 PawnIO，且没有找到随包安装程序。",
                       "PawnIO was not found and no bundled installer is available.") + "\r\n" +
                I18n.L("将在浏览器打开官方下载页；安装后重启本程序即可使用 DTS（更准确的 CPU 温度）。",
                       "The official download page will open in your browser; install it and restart this app to use DTS (more accurate CPU temperature).");
            UiBox.Show(this, body, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            System.Diagnostics.Process.Start("https://pawnio.eu/");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            try
            {
                UiBox.Show(this, I18n.L("已取消 PawnIO 安装（未获得管理员权限）。",
                                       "PawnIO install cancelled (administrator rights not granted)."),
                           title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch { }
        }
        catch (Exception ex)
        {
            try { UiBox.Show(this, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { }
        }
    }

    private void StepMitigation(int delta)
    {
        if (delta == -99)
        {
            if (!Mitigation.Apply(0, I18n.L("手动恢复 L0", "manual reset L0"))) return;
            AddConfigMarker(I18n.L("恢复 L0", "reset L0"));
            UiBox.Show(this, I18n.L("已恢复 L0 基础档（GPU 1700MHz / CPU 45-60W），下次进游戏生效。", "L0 base restored (GPU 1700MHz / CPU 45-60W); it applies on the next game start."),
                       I18n.L("缓解措施", "Mitigation"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        int next = Math.Min(Mitigation.Levels.Length - 1, Mitigation.Current + delta);
        if (next == Mitigation.Current)
        {
            UiBox.Show(this, I18n.L("已经是最低档。", "Already at the lowest level."),
                       I18n.L("缓解措施", "Mitigation"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Mitigation.Apply(next, I18n.L("手动降档", "manual step down"));
        AddConfigMarker("L" + next);
        UiBox.Show(this, I18n.L("已降档，下次进游戏生效：", "Stepped down; applies on the next game start:") + Environment.NewLine + Environment.NewLine +
                   Mitigation.Describe(), I18n.L("缓解措施", "Mitigation"), MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>低负载崩溃：菜单/加载 + GPU 温度正常 + 频率没超上限（不是热/频率问题）。</summary>
    private bool IsLowLoadCrash()
    {
        try
        {
            bool menu = _lastUtil <= 10 && _lastGpuPowerW <= 60;
            bool cool = _stats == null || _stats.GpuTempMax < 70;
            bool clockOk = GpuControl.ClockCapMhz <= 0 || _stats == null ||
                           _stats.ClockMax <= GpuControl.ClockCapMhz * 1.02;
            return menu && cool && clockOk;
        }
        catch { return false; }
    }

    /// <summary>崩溃后自动建议降一档；低负载崩溃（菜单/加载、温度频率正常）只给排查方向，不降档。</summary>
    private void OfferMitigation(DateTime crashTime, bool lowLoad, List<VramTools.Consumer> vram)
    {
        try
        {
            if (lowLoad)
            {
                var sb = new StringBuilder();
                sb.AppendLine(I18n.L("这次崩溃发生在菜单 / 加载阶段，GPU 温度和频率都正常 —— 不是过热或高频导致的。",
                                     "This crash happened in a menu/loading phase with normal GPU temperature and clocks - not heat or frequency."));
                sb.AppendLine();
                sb.AppendLine(I18n.L("建议先排查：", "Check first:"));
                sb.AppendLine("  · " + I18n.L("显存被别的程序占用（见下方列表）", "VRAM held by another process (see list below)"));
                sb.AppendLine("  · " + I18n.L("清一次游戏着色器缓存", "Clear the game shader cache once"));
                sb.AppendLine("  · " + I18n.L("更新或回滚显卡驱动", "Update or roll back the GPU driver"));
                sb.AppendLine("  · " + I18n.L("改完画质后重启游戏，不要在对局内切换", "Restart the game after changing graphics settings"));
                sb.AppendLine();
                sb.AppendLine(I18n.L("崩溃时显存占用（前 6）：", "VRAM at crash (top 6):"));
                int shown = 0;
                if (vram != null)
                {
                    foreach (var c in vram)
                    {
                        if (c.Mb < 64) continue;
                        sb.AppendLine("  " + c.Name.PadRight(20) + c.Mb.ToString("N0") + " MB");
                        if (++shown >= 6) break;
                    }
                }
                if (shown == 0) sb.AppendLine("  " + I18n.L("（读不到按进程统计）", "(unavailable)"));
                sb.AppendLine();
                sb.AppendLine(I18n.L("所以本次不自动降档 —— 降频解决不了显存/驱动问题，只会掉帧。",
                                     "No automatic step-down this time - lowering clocks would not fix a VRAM or driver issue, it would only cost FPS."));
                LogLine("mitigation: skipped (low-load crash, normal temps/clocks)");
                UiBox.Show(this, sb.ToString(), I18n.L("崩溃分析", "Crash advice"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int next = Mitigation.SuggestNext(crashTime);
            if (next < 0) return;
            var lv = Mitigation.Levels[next];
            string head = I18n.L("检测到显卡驱动挂死，建议降一档", "A GPU driver hang was detected - step down one level");
            string body = I18n.L("当前：", "Current: ") + Mitigation.Describe() + "\r\n" +
                          I18n.L("建议：", "Suggested: ") + lv.Name + "  " + lv.Desc + "\r\n\r\n" +
                          I18n.L("这些改动会在下一局生效；如果连续两局不再崩溃，就保留这一档。", "It takes effect on the next game; keep this level if the next two sessions stay clean.");
            using (var dlg = new ApplyDialog(Text, head, body,
                                             I18n.L("应用降档", "Apply"), I18n.L("稍后", "Later"), false, DialogResult.Cancel))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
            }
            Mitigation.Apply(next, I18n.L("崩溃后自动建议", "suggested after a crash"));
            LogLine("mitigation: stepped down to L" + next + " after crash");
        }
        catch { }
    }

    private void ShowDiagnosis()
    {
        var dlg = new TextDialog(I18n.L("诊断报告 - 游戏崩溃诊断器", "Diagnosis - GameCrashDiag"), BuildDiagnosisText(), false, null);
        dlg.ShowDialog(this);
    }

    /// <summary>Shows the report banner with the newest report and renders the window.</summary>
    public string RunBannerTest(string shotPath)
    {
        string dir = Path.Combine(_root, "reports");
        string newest = "";
        try
        {
            var files = new DirectoryInfo(dir).GetFiles("*.txt");
            if (files.Length > 0)
            {
                Array.Sort(files, delegate (FileInfo a, FileInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
                newest = files[0].FullName;
            }
        }
        catch { }
        ShowReportBanner("✓ 对局结束 · bf6 · 35 分钟 · CPU 最高 96°C · GPU 最高 57°C · 显存峰值 8,075 MB · 报告 " +
                         (newest != "" ? Path.GetFileName(newest) : "（无）") + "（点此打开）", newest);
        Show();
        Application.DoEvents();
        System.Threading.Thread.Sleep(400);
        Draw();
        Application.DoEvents();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("横幅可见: " + (_lblBanner != null && _lblBanner.Visible));
        sb.AppendLine("横幅文字: " + (_lblBanner != null ? _lblBanner.Text : ""));
        if (!string.IsNullOrEmpty(shotPath))
        {
            try
            {
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(shotPath, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch { }
        }
        Hide();
        return sb.ToString();
    }

    /// <summary>Hide to tray, then restore, reporting whether the window really came back.</summary>
    public string RunTrayTest(string shotPath)
    {
        var sb = new System.Text.StringBuilder();
        HideToTray();
        Application.DoEvents();
        System.Threading.Thread.Sleep(600);
        sb.AppendLine("隐藏后 Visible=" + Visible);

        ShowFromTray();
        Application.DoEvents();
        System.Threading.Thread.Sleep(900);

        sb.AppendLine("显示后 Visible=" + Visible + "  WindowState=" + WindowState);
        var fg = GetForegroundWindow();
        sb.AppendLine("前台窗口 == 本窗口: " + (fg == Handle) + "  (前台=" + fg + ", 本窗口=" + Handle + ")");
        if (!string.IsNullOrEmpty(shotPath))
        {
            try
            {
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(shotPath, System.Drawing.Imaging.ImageFormat.Png);
                }
                sb.AppendLine("截图: " + shotPath);
            }
            catch (Exception ex) { sb.AppendLine("截图失败: " + ex.Message); }
        }
        return sb.ToString();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    /// <summary>Injects the three marker kinds and renders, so the separators can be verified.</summary>
    public string RunMarkerTest(string shotPath = "")
    {
        _tTime.Clear(); _gTemp.Clear(); _gPower.Clear(); _cTime.Clear(); _cTemp.Clear(); _cFreq.Clear();
        _markers.Clear();
        DateTime t0 = DateTime.Now.AddMinutes(-20);
        for (int i = 0; i < 2400; i++)
        {
            DateTime t = t0.AddMilliseconds(500 * i);
            _tTime.Add(t); _cTime.Add(t);
            _gTemp.Add(45 + (i % 12)); _gPower.Add(120 + (i % 40));
            _cTemp.Add(62 + (i % 10)); _cFreq.Add(3900 + (i % 200));
        }
        _markers.Add(new Marker { Time = t0.AddMinutes(4), Kind = "gap", Note = "隔 2.3 小时" });
        _markers.Add(new Marker { Time = t0.AddMinutes(9), Kind = "crash", Note = "崩溃" });
        _markers.Add(new Marker { Time = t0.AddMinutes(14), Kind = "down", Note = "宕机" });
        _markers.Add(new Marker { Time = t0.AddMinutes(17), Kind = "crash", Note = "崩溃" });
        Show();
        Application.DoEvents();
        Draw();
        Application.DoEvents();
        if (!string.IsNullOrEmpty(shotPath))
        {
            try
            {
                using (var bmp = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(shotPath, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch { }
        }
        Hide();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("标记数: " + _markers.Count);
        foreach (var m in _markers) sb.AppendLine("  " + m.Time.ToString("HH:mm:ss") + "  " + m.Kind + "  " + m.Note);
        return sb.ToString();
    }

    /// <summary>Headless check of the scrollbar maths (no mouse needed).</summary>
    public string RunScrollTest()
    {
        var sb = new System.Text.StringBuilder();
        _tTime.Clear(); _gTemp.Clear(); _gPower.Clear(); _cTime.Clear(); _cTemp.Clear(); _cFreq.Clear();
        DateTime t0 = DateTime.Now.AddMinutes(-25);
        for (int i = 0; i < 3000; i++)
        {
            DateTime t = t0.AddMilliseconds(500 * i);
            _tTime.Add(t); _cTime.Add(t);
            _gTemp.Add(40 + (i % 20)); _gPower.Add(100 + (i % 50));
            _cTemp.Add(60 + (i % 15)); _cFreq.Add(3800 + (i % 300));
        }
        Show();
        Application.DoEvents();
        Draw();
        Application.DoEvents();
        sb.AppendLine("点数: " + _tTime.Count + "  窗口跨度: " + _spanPts + "  滚动条可见: " + _barTrack.Visible);
        int travel = Math.Max(1, _barTrack.Width - _barThumb.Width);
        sb.AppendLine("轨道宽 " + _barTrack.Width + "  手柄宽 " + _barThumb.Width + "  可移动 " + travel);
        foreach (double frac in new[] { 1.0, 0.75, 0.5, 0.25, 0.0 })
        {
            _barThumb.Left = (int)Math.Round(travel * frac);
            SetShiftFromThumb();
            sb.AppendLine(string.Format("手柄 {0,4:P0} → 偏移 {1,6} 点，跟随最新={2}，窗口 {3} ~ {4}",
                frac, _shiftPts, _followLive,
                _tTime[Math.Max(0, _tTime.Count - _shiftPts - Math.Min(_spanPts, _tTime.Count))].ToString("HH:mm:ss"),
                _tTime[Math.Max(0, _tTime.Count - _shiftPts - 1)].ToString("HH:mm:ss")));
        }
        Hide();
        return sb.ToString();
    }

    /// <summary>Renders the whole window to a PNG (used by -Shot for verification).</summary>
    public void CapturePng(string path)
    {
        try
        {
            CreateControl();
            foreach (Control c in Controls) c.CreateControl();
            using (var bmp = new Bitmap(Width, Height))
            {
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
        catch { }
    }

    public string LastSessionPath = "";

    public string BuildDiagnosisText()
    {
        var head = new System.Text.StringBuilder();
        try
        {
            if (File.Exists(LastSessionFile))
            {
                string[] lp = File.ReadAllText(LastSessionFile, System.Text.Encoding.UTF8).Split('|');
                if (lp.Length >= 7 && File.Exists(lp[6]))
                {
                    DateTime wt;
                    string when = DateTime.TryParse(lp[0], out wt) ? wt.ToString("MM-dd HH:mm") : lp[0];
                    head.AppendLine(I18n.L("【上一次对局】", "[Last session]"));
                    head.AppendLine(string.Format(I18n.L("  {0}  {1}  {2} 分钟   CPU 最高 {3}°C   GPU 最高 {4}°C   显存峰值 {5} MB",
                        "  {0}  {1}  {2} min   CPU max {3}°C   GPU max {4}°C   VRAM peak {5} MB"),
                        when, lp[1], lp[2], lp[3], lp[4], lp[5]));
                    head.AppendLine(I18n.L("  报告: ", "  Report: ") + lp[6]);
                    head.AppendLine();
                    LastSessionPath = lp[6];
                }
            }
        }
        catch { }
        _cpu.Prime();
        System.Threading.Thread.Sleep(350);
        var d = new Diagnosis.Input();
        d.GpuName = Nvml.IsReady ? Nvml.DeviceName : I18n.L("未检测到 NVIDIA 显卡", "No NVIDIA GPU detected");
        d.Driver = !string.IsNullOrEmpty(Nvml.DriverVersion) ? Nvml.DriverVersion : DriverVersion();
        d.CpuName = CpuName();
        d.Cores = PhysicalCores();
        d.Threads = Environment.ProcessorCount;
        d.RamGb = _ramGb > 0 ? _ramGb : TotalRamGb();
        d.OsName = OsName();
        d.Version = AppVersion + " (C#)";
        d.Now = TakeSample();
        d.Samples = _tTime.Count;
        foreach (double v in _gTemp)
        {
            if (v > d.MaxTemp) d.MaxTemp = v;
            if (v < d.MinTemp) d.MinTemp = v;
        }
        foreach (double v in _gPower) if (v > d.MaxPower) d.MaxPower = v;
        foreach (double v in new List<double>()) { }
        d.Markers = new List<Marker>(_markers);
        d.PowerCapSamples = _powerCapCount;
        d.IdleGpuTemp = _idleCount > 0 ? _idleGpuSum / _idleCount : 0;
        d.IdleCpuTemp = _idleCount > 0 ? _idleCpuSum / _idleCount : 0;

        string text = Diagnosis.Build(d);
        return text + Environment.NewLine + head.ToString();
    }

    private string DriverVersion()
    {
        try
        {
            var q = new System.Management.ManagementObjectSearcher(
                "SELECT DriverVersion FROM Win32_VideoController WHERE Name LIKE '%NVIDIA%'");
            foreach (System.Management.ManagementObject mo in q.Get())
            {
                object v = mo["DriverVersion"];
                if (v != null) return v.ToString();
            }
        }
        catch { }
        return "?";
    }

    private string OsName()
    {
        try
        {
            var q = new System.Management.ManagementObjectSearcher("SELECT Caption, Version FROM Win32_OperatingSystem");
            foreach (System.Management.ManagementObject mo in q.Get())
            {
                string cap = (mo["Caption"] as string ?? "").Trim();
                string ver = mo["Version"] as string ?? "";
                return cap + "  " + ver;
            }
        }
        catch { }
        return "?";
    }

    // ── autostart ───────────────────────────────────────────────
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "GameCrashDiag7";

    private void RefreshAutoStartMenu()
    {
        try
        {
            if (_miAutoStart == null) return;
            bool on = false;
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                if (key != null) on = key.GetValue(RunName) != null;
            }
            _miAutoStart.Text = I18n.T("MenuAuto", "开机自动启动") + (on ? I18n.L("    ✓ 已开启", "    ✓ On") : I18n.L("    ✗ 已关闭", "    ✗ Off"));
        }
        catch { }
    }

    private void RefreshAwakeMenu()
    {
        try
        {
            if (_miAwakeStatus != null)
                _miAwakeStatus.Text = I18n.L("关屏：", "Screen off: ") + DisplayGuard.StatusText();
            if (_miAwakeMin != null)
            {
                string suffix = DisplayGuard.Enabled
                    ? I18n.L("（当前 " + DisplayGuard.Minutes + " 分钟）", " (now " + DisplayGuard.Minutes + " min)")
                    : I18n.L("（已关闭）", " (off)");
                _miAwakeMin.Text = I18n.L("关屏时间", "Screen-off time") + suffix;
                foreach (ToolStripItem it in _miAwakeMin.DropDownItems)
                {
                    ToolStripMenuItem mi = it as ToolStripMenuItem;
                    if (mi == null) continue;
                    if (mi.Text.StartsWith(I18n.L("关闭", "Off"), StringComparison.Ordinal))
                    {
                        mi.Checked = !DisplayGuard.Enabled;
                        continue;
                    }
                    string first = mi.Text.Split((char)32)[0];
                    int n;
                    if (int.TryParse(first, out n))
                        mi.Checked = DisplayGuard.Enabled && (n == DisplayGuard.Minutes);
                }
            }
        }
        catch { }
    }

    private void ShowAwakeSettings()
    {
        try
        {
            using (var dlg = new AwakeSettingsForm(DisplayGuard.Enabled, DisplayGuard.Minutes, DisplayGuard.SilentFullscreenOff))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    DisplayGuard.Apply(dlg.ResultEnabled, dlg.ResultMinutes, dlg.ResultSilentFullscreenOff);
                    RefreshAwakeMenu();
                }
            }
        }
        catch (Exception ex) { LogLine("awake settings failed: " + ex.Message); }
    }
    private readonly System.Collections.Generic.HashSet<string> _gpuSkipNotified =
        new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>游戏不在锁频名单时提醒一次：告诉用户怎么把它加进去。</summary>
    private void OnGpuGameSkipped(string game)
    {
        try
        {
            if (string.IsNullOrEmpty(game)) return;
            if (!_gpuSkipNotified.Add(game)) return;
            string zh = GameCatalog.Display(game, true);
            _tray.ShowBalloonTip(4000, zh + I18n.L(" 不在显卡锁频名单", " is not in the GPU clock-cap list"),
                I18n.L("这局没有降频。需要的话在 显卡控制 设置里加入 ", "No clock cap this session. Add it in the GPU control settings if you want: ") + game, ToolTipIcon.Info);
        }
        catch { }
    }

    private void ShowCpuPowerSettings()
    {
        try
        {
            CpuPower.Load();
            using (var dlg = new CpuPowerForm(CpuPower.Enabled, CpuPower.GamePl1, CpuPower.GamePl2,
                                              CpuPower.IdlePl1, CpuPower.IdlePl2, CpuPower.OnlyGamesText))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    CpuPower.Save(dlg.ResultEnabled, dlg.ResultPl1, dlg.ResultPl2,
                                  dlg.ResultIdle1, dlg.ResultIdle2, dlg.ResultGames);
                    RefreshCpuPowerMenu();
                    LogLine("cpu power saved: enabled=" + dlg.ResultEnabled + " pl=" + dlg.ResultPl1 + "/" + dlg.ResultPl2
                            + " idle=" + dlg.ResultIdle1 + "/" + dlg.ResultIdle2);
                    string msg = dlg.ResultEnabled
                        ? I18n.L("已启用。\r\n游戏开始：PL ", "Enabled.\r\nOn game start: PL ") + dlg.ResultPl1 + "/" + dlg.ResultPl2 + I18n.L("W\r\n退出游戏：恢复 ", "W\r\nOn game exit: restore ") + dlg.ResultIdle1 + "/" + dlg.ResultIdle2 + "W"
                        : I18n.L("已关闭 CPU 功耗限制。", "CPU power limit disabled.");
                    if (!string.IsNullOrEmpty(dlg.AppliedSummary))
                        msg += "\r\n\r\n" + I18n.L("按游戏写入：", "Per-game values:") + "\r\n" + dlg.AppliedSummary +
                               "\r\n" + I18n.L("下一局开始时生效。", "They take effect at that game's next start.");
                    UiBox.Show(msg, Text);
                }
            }
        }
        catch (Exception ex) { LogLine("cpu power settings failed: " + ex.Message); }
    }

    private void ShowTempSourceHelp()
    {
        try
        {
            bool pawn = CpuSensors.IsPawnIoPresent();
            string cpuSample = Path.Combine(_root, "data", "cpu-sample.txt");
            bool dts = File.Exists(cpuSample) && (DateTime.Now - File.GetLastWriteTime(cpuSample)).TotalSeconds <= 20;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(I18n.L("当前状态", "Current state"));
            sb.AppendLine(I18n.L("  CPU 温度来源 : ", "  CPU temp source: ") + (dts ? I18n.L("DTS（CPU 内部传感器，准确）", "DTS (on-die CPU sensor, accurate)") : I18n.L("ACPI 热区 —— 误差可能很大，仅供参考", "ACPI thermal zone - can be far off, rough only")));
            sb.AppendLine(I18n.L("  PawnIO 驱动  : ", "  PawnIO driver : ") + (pawn ? I18n.L("已安装", "installed") : I18n.L("未安装", "not installed")));
            sb.AppendLine();
            sb.AppendLine(I18n.L("为什么会有差别", "Why they differ"));
            sb.AppendLine(I18n.L("  · DTS 是 CPU 硅片内部的数字温度传感器，逐核读数，最准", "  · DTS is a digital sensor inside the CPU die; per-core, the most accurate"));
            sb.AppendLine(I18n.L("  · ACPI 热区是主板/固件报给系统的平台值，粒度粗、常被封顶", "  · The ACPI thermal zone is a platform value from the board/firmware: coarse and often capped"));
            sb.AppendLine(I18n.L("    （本机曾长期报 96.1°C，实际硅片只有 50~60°C）", "    (this machine reported 96.1°C for months while the die was only 50~60°C)"));
            sb.AppendLine();
            sb.AppendLine(I18n.L("读 DTS 需要什么", "What reading DTS needs"));
            sb.AppendLine(I18n.L("  · 需要一个能读 CPU MSR 寄存器的内核驱动", "  · A kernel driver that can read CPU MSR registers"));
            sb.AppendLine(I18n.L("  · 老方案 WinRing0 已被微软列入漏洞驱动名单，Defender 会拦", "  · The old WinRing0 driver is on Microsoft's vulnerable-driver list, Defender blocks it"));
            sb.AppendLine(I18n.L("  · 现在用 PawnIO（开源 + 官方签名），由 LibreHardwareMonitor 0.9.5 调用", "  · Now PawnIO (open source, officially signed), called by LibreHardwareMonitor 0.9.5"));
            sb.AppendLine();
            sb.AppendLine(I18n.L("想要准确温度怎么办", "How to get accurate temperatures"));
            sb.AppendLine(I18n.L("  1. 安装 PawnIO： https://github.com/namazso/PawnIO/releases", "  1. Install PawnIO: https://github.com/namazso/PawnIO/releases"));
            sb.AppendLine(I18n.L("  2. 装完重启本程序（提权助手会自动开始读 DTS）", "  2. Restart this app afterwards (the elevated helper starts reading DTS)"));
            sb.AppendLine(I18n.L("  3. 网页/报告的 CPU 温度会变成 (DTS 准确)", "  3. Web page and reports will show (DTS accurate) for CPU temperature"));
            sb.AppendLine();
            sb.AppendLine(I18n.L("注意：不装也能用，只是 CPU 温度按“仅供参考”处理。", "Note: it works without this; CPU temperature is just treated as rough."));
            var dlg = new TextDialog(I18n.L("温度来源说明", "CPU temperature source"), sb.ToString(), false, null);
            dlg.ShowDialog(this);
        }
        catch (Exception ex) { LogLine("temp source help failed: " + ex.Message); }
    }

    private void ShowWebPanelSettings()
    {
        try
        {
            WebPanel.Load();
            using (var dlg = new WebPanelForm(WebPanel.Enabled, WebPanel.Port, WebPanel.Fixed))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    WebPanel.Apply(dlg.ResultEnabled, dlg.ResultPort, dlg.ResultFixed);
                    LogLine("web panel saved: enabled=" + dlg.ResultEnabled + " port=" + dlg.ResultPort);
                    UiBox.Show(dlg.ResultEnabled
                        ? I18n.L("已保存，访问地址：\r\n\r\n", "Saved. Open: \r\n\r\n") + WebPanel.Url()
                        : I18n.L("已关闭监控页面。", "Monitor page disabled."), Text);
                }
            }
        }
        catch (Exception ex) { LogLine("web panel settings failed: " + ex.Message); }
    }

    private void OpenWebPanel()
    {
        try
        {
            if (!WebPanel.Enabled) WebPanel.Apply(true, WebPanel.Port);
            if (!WebPanel.Running) WebPanel.Start();
            string url = WebPanel.Url();
            LogLine("web panel opened: " + url);
            System.Diagnostics.Process.Start(url);
        }
        catch (Exception ex) { LogLine("web panel open failed: " + ex.Message); }
    }

    private void OpenTempArchive()
    {
        try
        {
            string path = Path.Combine(_root, "data", "temp-daily.csv");
            TempArchive.Rebuild(false);
            if (File.Exists(path)) System.Diagnostics.Process.Start("notepad.exe", "\"" + path + "\"");
            else UiBox.Show(I18n.L("温度档案还没有生成，等监控运行一天后再看。", "The temperature archive is not ready yet - check again after a day of monitoring."), Text);
        }
        catch (Exception ex) { LogLine("temp archive open failed: " + ex.Message); }
    }

    private void ShowPowerProfileSettings()
    {
        try
        {
            PowerProfile.Load();
            using (var dlg = new PowerProfileForm(PowerProfile.Enabled, PowerProfile.GameMinPct,
                       PowerProfile.GameMaxPct, PowerProfile.GameBoostMode, PowerProfile.BoostSupported,
                       PowerProfile.SwitchScheme))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    PowerProfile.Save(dlg.ResultEnabled, dlg.ResultMinPct, dlg.ResultMaxPct, dlg.ResultBoostMode, dlg.ResultSwitchScheme);
                    LogLine("power profile saved: enabled=" + dlg.ResultEnabled + " min=" + dlg.ResultMinPct +
                            " max=" + dlg.ResultMaxPct + " boost=" + dlg.ResultBoostMode);
                }
            }
            RefreshPowerProfileMenu();
        }
        catch (Exception ex) { LogLine("power profile settings failed: " + ex.Message); }
    }

    private void RefreshPowerProfileMenu()
    {
        try { if (_miPowerProfile != null) _miPowerProfile.Text = PowerProfile.StatusText() + "…"; } catch { }
    }

    private void ShowGpuControlSettings()
    {
        try
        {
            GpuControl.Load();
            using (var dlg = new GpuControlForm(GpuControl.Enabled, GpuControl.Mode,
                       GpuControl.ClockCapMhz, GpuControl.PowerLimitW, "1", "2", GpuControl.HelperAlive(),
                       string.Join(",", GpuControl.OnlyGames), GpuControl.FallbackAll))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    GpuControl.Save(dlg.ResultEnabled, dlg.ResultMode, dlg.ResultClockCap,
                                    dlg.ResultPowerLimit, dlg.ResultAbGame, dlg.ResultAbIdle, dlg.ResultOnlyGames, dlg.ResultFallbackAll);
                    LogLine("gpu control saved: enabled=" + dlg.ResultEnabled + " mode=" + dlg.ResultMode +
                            " cap=" + dlg.ResultClockCap + " pl=" + dlg.ResultPowerLimit);
                }
            }
            RefreshGpuControlMenu();
        }
        catch (Exception ex) { LogLine("gpu control settings failed: " + ex.Message); }
    }

    private DateTime _uiStateAt = DateTime.MinValue;

    /// <summary>把"当前在录什么游戏"写进 data\ui-state.txt，供 -Status 和网页读取。</summary>
    private void WriteUiState()
    {
        try
        {
            if ((DateTime.Now - _uiStateAt).TotalSeconds < 5) return;
            _uiStateAt = DateTime.Now;
            double minutes = _game != null ? Math.Round((DateTime.Now - _gameStart).TotalMinutes, 1) : 0;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("game=" + (_game != null ? _game.Name : ""));
            sb.AppendLine("minutes=" + minutes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            sb.AppendLine("recording=" + (_logging ? "1" : "0"));
            sb.AppendLine("session=" + (_game != null ? "1" : "0"));
            sb.AppendLine("updated=" + DateTime.Now.ToString("HH:mm:ss"));
            File.WriteAllText(Path.Combine(_root, "data", "ui-state.txt"), sb.ToString(), new System.Text.UTF8Encoding(false));
        }
        catch { }
    }

    private void RefreshGpuControlMenu()
    {
        try { if (_miGpuControl != null) _miGpuControl.Text = GpuControl.StatusText() + "…"; } catch { }
    }

    private void RefreshCpuPowerMenu()
    {
        try { if (_miCpuPower != null) _miCpuPower.Text = CpuPower.StatusText() + "…"; } catch { }
    }

    private void ShowGpuHogsSettings()
    {
        try
        {
            List<GpuHogs.GpuProc> procs = null;
            try { procs = GpuHogs.Scan(12, new string[] { "bf6", "gamecrashdiag7" }); } catch { }
            using (var dlg = new GpuHogsForm(GpuHogs.Enabled, GpuHogs.CloseMode, GpuHogs.Names, procs))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    GpuHogs.Save(dlg.ResultEnabled, dlg.ResultCloseMode, dlg.ResultNames);
                    LogLine("gpu hogs saved: enabled=" + dlg.ResultEnabled + " mode=" + (dlg.ResultCloseMode ? "close" : "suspend") + " count=" + dlg.ResultNames.Length);
                }
            }
        }
        catch (Exception ex) { LogLine("gpu hogs settings failed: " + ex.Message); }
    }

    private void OpenGamesList()
    {
        try
        {
            string path = DisplayGuard.ListPath;
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,
                    I18n.L("# 游戏 exe 名单：一行一个，玩这些游戏时不关屏\r\n", "# Game exe list: one per line - the screen stays on while these games run\r\n") +
                    I18n.L("# 例：d2.exe 是指 D:\\...\\d2.exe（不用写路径，只写文件名）\r\n", "# Example: d2.exe means D:\\...\\d2.exe (no path needed, just the file name)\r\n") +
                    "d2.exe\r\nbf6.exe\r\n", new System.Text.UTF8Encoding(true));
            }
            Process.Start("notepad.exe", "\"" + path + "\"");
        }
        catch (Exception ex)
        {
            UiBox.Show(I18n.L("打开名单失败：", "Could not open the list: ") + ex.Message, Text);
        }
    }
    private void ToggleAutoStart(ToolStripItem item)
    {
        if (!string.IsNullOrEmpty(_tag))
        {
            UiBox.Show(I18n.L("测试副本不注册开机自启，避免顶掉正式版。", "The test copy does not register auto-start, so it cannot replace the release build."), Text);
            return;
        }
        try
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (key == null) return;
                if (key.GetValue(RunName) != null)
                {
                    key.DeleteValue(RunName, false);
                    UiBox.Show(I18n.L("已关闭开机自动启动。", "Auto-start disabled."), Text);
                }
                else
                {
                    key.SetValue(RunName, "\"" + Application.ExecutablePath + "\" -Tray");
                    UiBox.Show(I18n.L("已开启开机自动启动（启动后进托盘）。", "Auto-start enabled (it starts in the tray)."), Text);
                }
            }
        }
        catch (Exception ex) { UiBox.Show(I18n.L("修改失败: ", "Change failed: ") + ex.Message, Text); }
    }

    private void PromoteTrayIcon()
    {
        try
        {
            using (var baseKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings", true))
            {
                if (baseKey == null) return;
                foreach (string name in baseKey.GetSubKeyNames())
                {
                    using (var sub = baseKey.OpenSubKey(name, true))
                    {
                        if (sub == null) continue;
                        string exe = sub.GetValue("ExecutablePath") as string;
                        if (exe == null) continue;
                        if (!string.Equals(exe, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase)) continue;
                        object cur = sub.GetValue("IsPromoted");
                        if (cur == null || Convert.ToInt32(cur) == 0)
                        {
                            sub.SetValue("IsPromoted", 1, Microsoft.Win32.RegistryValueKind.DWord);
                            LogLine("tray promoted (key " + name + ")");
                        }
                    }
                }
            }
        }
        catch (Exception ex) { LogLine("tray promote failed: " + ex.Message); }
    }

    private void HideToTray()
    {
        Hide();
        _tray.BalloonTipTitle = Text;
        _tray.BalloonTipText = I18n.T("TrayBalloon", "已缩到托盘，仍在后台记录");
        try { _tray.ShowBalloonTip(1200); } catch { }
    }

    private Label _lblBanner;
    private string _bannerReport = "";
    private DateTime _bannerShown = DateTime.MinValue;

    private void ShowReportBanner(string text, string reportPath)
    {
        if (_lblBanner == null)
        {
            _lblBanner = MakeLabel("", new Point(S(6), S(544)), 8.5f, CAccent, false);
            _lblBanner.AutoSize = false;
            _lblBanner.Size = new Size(S(748), S(20));
            _lblBanner.Cursor = Cursors.Hand;
            _lblBanner.Click += (s, e) => OpenReportFile(_bannerReport);
            Controls.Add(_lblBanner);
        }
        _bannerReport = reportPath;
        _bannerShown = DateTime.Now;
        _lblBanner.Text = text;
        _lblBanner.Visible = true;
        _lblBanner.BringToFront();
    }

    private string LastSessionFile { get { return Path.Combine(_root, "data", "last-session.txt"); } }

    private void SaveLastSession(string game, double minutes, double cpuMax, double gpuMax, double vramMax, string report)
    {
        try
        {
            Directory.CreateDirectory(Path.Combine(_root, "data"));
            File.WriteAllText(LastSessionFile,
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "|" + game + "|" + Math.Round(minutes) + "|" +
                Math.Round(cpuMax) + "|" + Math.Round(gpuMax) + "|" + Math.Round(vramMax) + "|" + report,
                new System.Text.UTF8Encoding(false));
        }
        catch { }
    }

    private void LoadLastSessionBanner()
    {
        try
        {
            if (!File.Exists(LastSessionFile)) return;
            string[] p = File.ReadAllText(LastSessionFile, System.Text.Encoding.UTF8).Split('|');
            if (p.Length < 7) return;
            string when = p[0], game = p[1], report = p[6];
            if (!File.Exists(report)) return;
            DateTime tt;
            string clock = DateTime.TryParse(when, out tt) ? tt.ToString("MM-dd HH:mm") : when;
            ShowReportBanner(string.Format(I18n.L("上一次对局 · {0} · {1} · {2} 分钟 · 报告 {3}（点此打开）",
                "Last session · {0} · {1} · {2} min · report {3} (click to open)"),
                clock, game, p[2], Path.GetFileName(report)), report);
        }
        catch { }
    }
    private void OpenReportFile(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) Process.Start("notepad.exe", "\"" + path + "\"");
        }
        catch (Exception ex) { UiBox.Show(I18n.L("打开失败: ", "Open failed: ") + ex.Message, Text); }
    }

    private void ClearReportBanner()
    {
        if (_lblBanner != null) _lblBanner.Visible = false;
        _bannerReport = "";
    }

    private void OpenLatestReport()
    {
        try
        {
            string dir = Path.Combine(_root, "reports");
            if (!Directory.Exists(dir)) { UiBox.Show(I18n.L("还没有任何报告。", "No reports yet."), Text); return; }
            var files = new DirectoryInfo(dir).GetFiles("*.txt");
            if (files.Length == 0) { UiBox.Show(I18n.L("还没有任何报告。", "No reports yet."), Text); return; }
            Array.Sort(files, delegate (FileInfo a, FileInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
            Process.Start("notepad.exe", "\"" + files[0].FullName + "\"");
        }
        catch (Exception ex) { UiBox.Show(I18n.L("打开失败: ", "Open failed: ") + ex.Message, Text); }
    }

    /// <summary>Renders the tray hover popup with sample values (test hook).</summary>
    public string RunTrayTipTest(string shotPath)
    {
        var sb = new System.Text.StringBuilder();
        _lastGpuTemp = 78; _lastGpuPower = 140; _lastCpuTemp = 92; _lastCpuFreq = 3200;
        if (_trayTip == null) _trayTip = new TrayTipForm();
        _trayTip.SetValues(_lastGpuTemp, _lastGpuPower, _lastCpuTemp, _lastCpuFreq);
        _trayTip.ShowAt(new Point(1200, 900));
        Application.DoEvents();
        System.Threading.Thread.Sleep(400);
        sb.AppendLine("悬浮窗可见: " + _trayTip.Visible + "  位置: " + _trayTip.Location + "  尺寸: " + _trayTip.Size);
        if (!string.IsNullOrEmpty(shotPath))
        {
            try
            {
                using (var bmp = new Bitmap(_trayTip.Width, _trayTip.Height))
                {
                    _trayTip.DrawToBitmap(bmp, new Rectangle(0, 0, _trayTip.Width, _trayTip.Height));
                    bmp.Save(shotPath, System.Drawing.Imaging.ImageFormat.Png);
                }
                sb.AppendLine("截图: " + shotPath);
            }
            catch (Exception ex) { sb.AppendLine("截图失败: " + ex.Message); }
        }
        _trayTip.Hide();
        return sb.ToString();
    }


    // ── 托盘区域精确定位（只在自己的图标附近弹浮窗，不遮挡任务栏按钮）──
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string win);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string win);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private static Rectangle _trayRect = Rectangle.Empty;
    private static DateTime _trayRectAt = DateTime.MinValue;

    private static Rectangle TrayArea()
    {
        // 缓存 30 秒；任务栏位置/大小变化不频繁
        if (_trayRect != Rectangle.Empty && (DateTime.Now - _trayRectAt).TotalSeconds < 30) return _trayRect;
        try
        {
            IntPtr bar = FindWindow("Shell_TrayWnd", null);
            if (bar != IntPtr.Zero)
            {
                IntPtr notify = FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
                if (notify != IntPtr.Zero)
                {
                    RECT r;
                    if (GetWindowRect(notify, out r))
                    {
                        _trayRect = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                        _trayRectAt = DateTime.Now;
                        return _trayRect;
                    }
                }
            }
        }
        catch { }
        return Rectangle.Empty;
    }

    /// <summary>诊断用：打印自己的图标矩形和几个探针的判定（纯 ASCII，避免控制台编码干扰）。</summary>
    public static int DebugTrayZone()
    {
        Console.WriteLine("screen: " + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height);
        Rectangle tray = TrayArea();
        Console.WriteLine("tray: " + (tray == Rectangle.Empty ? "none" : tray.Left + "," + tray.Top + " - " + tray.Right + "," + tray.Bottom));
        Rectangle icon = TrayIconLocator.Find(IntPtr.Zero);
        Console.WriteLine("my icon: " + (icon == Rectangle.Empty ? "NOT FOUND" : icon.Left + "," + icon.Top + " - " + icon.Right + "," + icon.Bottom));
        Rectangle tb = TrayIconLocator.Taskbar();
        Console.WriteLine("taskbar: " + (tb == Rectangle.Empty ? "none" : tb.Left + "," + tb.Top + " - " + tb.Right + "," + tb.Bottom));
        Point c = Cursor.Position;
        Console.WriteLine("cursor: " + c.X + "," + c.Y + "  inZone=" + HitIcon(icon, c));
        int[,] probes = new int[,]
        {
            { 400, 1420 }, { 1200, 1420 }, { 1800, 1420 }, { 2100, 1420 }, { 2400, 1420 }, { 2550, 1435 }
        };
        for (int i = 0; i < probes.GetLength(0); i++)
        {
            Point p = new Point(probes[i, 0], probes[i, 1]);
            Console.WriteLine("  probe " + p.X + "," + p.Y + " -> " + (HitIcon(icon, p) ? "POPUP" : "quiet"));
        }
        return 0;
    }

    private static bool HitIcon(Rectangle icon, Point p)
    {
        if (icon == Rectangle.Empty) return false;
        Rectangle hit = new Rectangle(icon.Left - 8, icon.Top - 8, icon.Width + 16, icon.Height + 16);
        return hit.Contains(p);
    }
    private static Rectangle _myIconRect = Rectangle.Empty;
    private static DateTime _myIconAt = DateTime.MinValue;
    private static bool _iconMissLogged;

    /// <summary>我们自己的托盘图标矩形（2 秒缓存，找不到时返回空）。</summary>
    private Rectangle MyIconRect()
    {
        if (_myIconRect != Rectangle.Empty && (DateTime.Now - _myIconAt).TotalSeconds < 2) return _myIconRect;
        Rectangle r = TrayIconLocator.Find(IntPtr.Zero);
        if (r != Rectangle.Empty)
        {
            _myIconRect = r;
            _myIconAt = DateTime.Now;
            _iconMissLogged = false;
        }
        else if (!_iconMissLogged)
        {
            _iconMissLogged = true;
            LogLine("tray icon rect not found, hover popup waits for the icon");
        }
        return r;
    }

    private bool InTrayZone(Point p)
    {
        try
        {
            Rectangle icon = MyIconRect();
            if (icon == Rectangle.Empty) return false;   // 找不到自己的图标就不弹，绝不覆盖整块托盘

            // 图标周围留 8px 容差：够鼠标抖一下，又不会扩到相邻图标
            Rectangle hit = new Rectangle(icon.Left - 8, icon.Top - 8, icon.Width + 16, icon.Height + 16);
            return hit.Contains(p);
        }
        catch { return false; }
    }

    private void CheckStall()
    {
        try
        {
            if (_lastSampleAt == DateTime.MinValue) return;
            double idle = (DateTime.Now - _lastSampleAt).TotalSeconds;
            if (idle < 90) return;
            LogLine("sampling stalled for " + (int)idle + "s, restarting myself");
            try { _timer.Stop(); } catch { }
            // Environment.Exit 会在退出前跑终结器，UI 线程还卡在驱动调用里时可能一起卡住；
            // 这里直接用 Kill，保证几秒内一定退出，让计划任务把我们重新拉起来。
            try { System.Diagnostics.Process.GetCurrentProcess().Kill(); } catch { }
            Environment.Exit(3);
        }
        catch { }
    }

    /// <summary>右下角显示当前 GPU 数据来自哪里，切换时才更新控件。</summary>
    private void UpdateSampleSourceLabel()
    {
        try
        {
            if (_lblSrc == null) return;
            string text;
            Color color;
            if (_sampleSource == "igpu") { text = I18n.L("采样源 核显（LHM）", "Source: iGPU (LHM)"); color = CAccent; }
        else if (_sampleSource == "igpu-recovering") { text = I18n.L("采样源 核显（等待数据）", "Source: iGPU (waiting)"); color = CWarn; }
        else if (_sampleSource == "isolated") { text = I18n.L("采样源 隔离进程", "Source: isolated process"); color = CAccent; }
            else if (_sampleSource == "fallback") { text = I18n.L("采样源 主进程（兜底）", "Source: main process (fallback)"); color = CWarn; }
            else { text = I18n.L("采样源 恢复中…", "Source: recovering…"); color = CWarn; }

            if (_lblSrc.Text != text)
            {
                _lblSrc.Text = text;
                _lblSrc.ForeColor = color;
                _lblSrc.Left = Math.Max(S(6), ClientSize.Width - _lblSrc.Width - S(8));
            }
        }
        catch { }
    }
    private void HideTrayTip()
    {
        try { if (_trayTip != null && _trayTip.Visible) _trayTip.Hide(); } catch { }
    }

    private void ShowTrayTip()
    {
        try
        {
            if (_trayTip == null) _trayTip = new TrayTipForm();
            _trayTip.SetValues(_lastGpuTemp, _lastGpuPower, _lastCpuTemp, _lastCpuFreq);
            _trayTip.ShowAt(Cursor.Position);
            if (!_tipWasVisible) { _tipWasVisible = true; LogLine("tray tip shown"); }
        }
        catch (Exception ex) { LogLine("tray tip failed: " + ex.Message); }
    }

    private void ShowTrayMenu()
    {
        try
        {
            if (_trayMenu != null) _trayMenu.Show(Cursor.Position);
        }
        catch { }
    }

    private void ShowFromTray()
    {
        try
        {
            // 双击托盘会同时触发 DoubleClick + 两次 MouseClick，1.5 秒内只处理一次
            if ((DateTime.Now - _lastShowFromTray).TotalMilliseconds < 1500) return;
            _lastShowFromTray = DateTime.Now;

            bool inGame = _game != null;
            ShowInTaskbar = true;
            if (!Visible)
            {
                if (inGame)
                {
                    // 游戏正在进行：显示窗口但绝不抢焦点，否则游戏收不到按键会被判定"长时间挂机"
                    _suppressActivation = true;
                    try { Show(); } finally { _suppressActivation = false; }
                }
                else
                {
                    Show();
                }
            }
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            ShowWindow(Handle, SW_RESTORE);

            // 防御：窗口可能被缩成 0 或被移到屏幕外（多显示器/截图工具都可能造成），
            // 这种情况 Show() 也看不见，直接恢复到默认尺寸并居中。
            try
            {
                Rectangle wa = Screen.FromControl(this).WorkingArea;
                bool bad = Width < S(400) || Height < S(300) || Width > S(1100) || Height > S(950) || !wa.IntersectsWith(Bounds);
                if (bad)
                {
                    ClientSize = new Size(S(760), S(620));
                    Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2),
                                         wa.Top + Math.Max(0, (wa.Height - Height) / 2));
                    LogLine("window bounds restored (was off-screen or zero-size)");
                }
            }
            catch { }

            if (inGame)
            {
                LogLine("show from tray (game running, focus kept)");
                return;      // 不置顶、不 Activate、不 SetForegroundWindow
            }

            // 从后台进程抢前台需要一点技巧：短暂置顶再恢复，配合 SetForegroundWindow
            bool wasTop = TopMost;
            TopMost = true;
            TopMost = wasTop;
            Activate();
            SetForegroundWindow(Handle);
            BringToFront();
            LogLine("show from tray");
            try { Draw(); } catch { }
        }
        catch (Exception ex) { LogLine("show from tray failed: " + ex.Message); }
    }

    protected override bool ShowWithoutActivation { get { return _suppressActivation; } }

    private const int SW_RESTORE = 9;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private void OnClosing(object sender, FormClosingEventArgs e)
    {
        try { GpuResetWatch.Stop(); } catch { }
        if (!_exitFlag && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        LogLine("closing, reason=" + e.CloseReason + " exitFlag=" + _exitFlag);
        try { GpuHogs.ResumeAll(); } catch { }
        try { if (GpuControl.Applied) GpuControl.OnGameEnd(); } catch { }
        try { CpuPower.OnGameEnd(); } catch { }
        try { WebPanel.Stop(); } catch { }
        try
        {
            // 用户主动退出 → 留标记，让看护任务别再把它拉起来
            if (_exitFlag) File.WriteAllText(Path.Combine(_root, "data", "pause.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            // 正常退出 → 删掉"运行中"标记，表示这次是干净的
            string running = Path.Combine(_root, "data", "running.flag");
            if (File.Exists(running)) File.Delete(running);
        }
        catch { }
        _timer.Stop();
        _store.SaveMarkers(_markers);
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        try { if (_awakeTimer != null) _awakeTimer.Dispose(); } catch { }
        try { DisplayGuard.RestoreOnExit(); } catch { }
        StopNvmlHelper();
        try { Nvml.Shutdown(); } catch { }
        _cpu.Dispose();
    }
}
