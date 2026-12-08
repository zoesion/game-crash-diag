using System.Collections.Generic;
using System;
using System.Drawing;
using System.Windows.Forms;

// 显卡控制设置（v7 实验功能，默认关闭）
// 两种执行方式：
//   · 提权助手：主程序写命令文件，助手用最高权限跑 nvidia-smi -lgc / -pl（本机唯一可行的原生方式）
//   · Afterburner 档位：让 AB 加载 1/2 号档，不需要助手
public sealed class GpuControlForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly float _s;
    private readonly CheckBox _chkEnable;
    private readonly RadioButton _rbHelper;
    private readonly RadioButton _rbAb;
    private readonly TextBox _txtClock;
    private readonly TextBox _txtPower;
    private readonly TextBox _txtAbGame;
    private readonly TextBox _txtAbIdle;
    private readonly Label _lblHelper;
    private readonly Label _lblHint;
    private readonly TextBox _txtOnlyGames;
    private readonly Button _btnPick;
    private readonly CheckBox _chkFallback;

    public bool ResultEnabled { get; private set; }
    public string ResultMode { get; private set; }
    public int ResultClockCap { get; private set; }
    public int ResultPowerLimit { get; private set; }
    public string ResultAbGame { get; private set; }
    public string ResultAbIdle { get; private set; }
    public string ResultOnlyGames { get; private set; }
    public bool ResultFallbackAll { get; private set; }

    private int S(float v) { return (int)Math.Round(v * _s); }

    public GpuControlForm(bool enabled, string mode, int clockCap, int powerLimit,
                          string abGame, string abIdle, bool helperAlive, string onlyGames, bool fallbackAll)
    {
        ResultOnlyGames = onlyGames ?? "";
        ResultFallbackAll = fallbackAll;
        ResultEnabled = enabled;
        ResultMode = string.IsNullOrEmpty(mode) ? "helper" : mode;
        ResultClockCap = clockCap;
        ResultPowerLimit = powerLimit;
        ResultAbGame = string.IsNullOrEmpty(abGame) ? "1" : abGame;
        ResultAbIdle = string.IsNullOrEmpty(abIdle) ? "2" : abIdle;

        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; }
        catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = I18n.L("显卡控制（实验）", "GPU Control (experimental)");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = CBg;
        ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(460), S(628));

        int left = S(20);
        int width = S(420);

        var lblTitle = new Label();
        lblTitle.Text = I18n.L("显卡控制（实验功能）", "GPU Control (experimental)");
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(16));
        Controls.Add(lblTitle);

        _chkEnable = new CheckBox();
        _chkEnable.Text = I18n.L("启用（游戏开始时限制，结束后恢复）", "Enable (limit while a game runs, restore afterwards)");
        _chkEnable.ForeColor = CText;
        _chkEnable.AutoSize = true;
        _chkEnable.Checked = enabled;
        _chkEnable.Location = new Point(left, S(48));
        Controls.Add(_chkEnable);

        var lblMode = new Label();
        lblMode.Text = I18n.L("执行方式", "Execution method");
        lblMode.ForeColor = CDim;
        lblMode.AutoSize = true;
        lblMode.Location = new Point(left, S(80));
        Controls.Add(lblMode);

        _rbHelper = new RadioButton();
        _rbHelper.Text = I18n.L("提权助手 + nvidia-smi（原生，需要装一次助手）", "Elevated helper + nvidia-smi (native, install helper once)");
        _rbHelper.ForeColor = CText;
        _rbHelper.AutoSize = true;
        _rbHelper.Checked = (ResultMode != "afterburner");
        _rbHelper.Location = new Point(left + S(16), S(102));
        Controls.Add(_rbHelper);

        _rbAb = new RadioButton();
        _rbAb.Text = I18n.L("Afterburner 档位（不需要助手）", "Afterburner profile (no helper needed)");
        _rbAb.ForeColor = CText;
        _rbAb.AutoSize = true;
        _rbAb.Checked = (ResultMode == "afterburner");
        _rbAb.Location = new Point(left + S(16), S(126));
        Controls.Add(_rbAb);

        _lblHelper = new Label();
        _lblHelper.Text = helperAlive ? I18n.L("助手状态：在线", "Helper: online") : I18n.L("助手状态：未安装（点菜单里的安装脚本）", "Helper: not installed (run the install script from the menu)");
        _lblHelper.ForeColor = helperAlive ? CAccent : Color.FromArgb(230, 170, 90);
        _lblHelper.AutoSize = true;
        _lblHelper.Location = new Point(left + S(16), S(150));
        Controls.Add(_lblHelper);

        var lblClock = new Label();
        lblClock.Text = I18n.L("核心频率上限（MHz，0 = 不限）", "Core clock cap (MHz, 0 = unlimited)");
        lblClock.ForeColor = CDim;
        lblClock.AutoSize = true;
        lblClock.Location = new Point(left, S(182));
        Controls.Add(lblClock);

        var btnRec = new Button();
        btnRec.Text = I18n.L("推荐值", "Recommend");
        btnRec.Size = new Size(S(96), S(26));
        btnRec.Location = new Point(left + S(130), S(203));
        btnRec.FlatStyle = FlatStyle.Flat;
        btnRec.FlatAppearance.BorderColor = CDim;
        btnRec.ForeColor = CText;
        btnRec.Click += OnRecommendClock;
        Controls.Add(btnRec);

        _txtClock = new TextBox();
        _txtClock.Location = new Point(left, S(204));
        _txtClock.Size = new Size(S(120), S(26));
        _txtClock.Text = clockCap.ToString();
        _txtClock.BackColor = Color.FromArgb(38, 38, 46);
        _txtClock.ForeColor = CText;
        _txtClock.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtClock);

        var lblPower = new Label();
        lblPower.Text = I18n.L("功耗上限 W（0 = 不改，默认 150）", "Power limit W (0 = keep unchanged, default 150)");
        lblPower.ForeColor = CDim;
        lblPower.AutoSize = true;
        lblPower.Location = new Point(left, S(246));
        Controls.Add(lblPower);

        _txtPower = new TextBox();
        _txtPower.Location = new Point(left, S(268));
        _txtPower.Size = new Size(S(120), S(26));
        _txtPower.Text = powerLimit.ToString();
        _txtPower.BackColor = Color.FromArgb(38, 38, 46);
        _txtPower.ForeColor = CText;
        _txtPower.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtPower);

        var lblAb = new Label();
        lblAb.Text = I18n.L("Afterburner 档位（游戏用 / 空闲用）", "Afterburner profiles (for game / for idle)");
        lblAb.ForeColor = CDim;
        lblAb.AutoSize = true;
        lblAb.Location = new Point(left, S(310));
        Controls.Add(lblAb);

        _txtAbGame = new TextBox();
        _txtAbGame.Location = new Point(left, S(332));
        _txtAbGame.Size = new Size(S(60), S(26));
        _txtAbGame.Text = ResultAbGame;
        _txtAbGame.BackColor = Color.FromArgb(38, 38, 46);
        _txtAbGame.ForeColor = CText;
        _txtAbGame.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtAbGame);

        var lblSlash = new Label();
        lblSlash.Text = "/";
        lblSlash.ForeColor = CDim;
        lblSlash.AutoSize = true;
        lblSlash.Location = new Point(left + S(70), S(336));
        Controls.Add(lblSlash);

        _txtAbIdle = new TextBox();
        _txtAbIdle.Location = new Point(left + S(90), S(332));
        _txtAbIdle.Size = new Size(S(60), S(26));
        _txtAbIdle.Text = ResultAbIdle;
        _txtAbIdle.BackColor = Color.FromArgb(38, 38, 46);
        _txtAbIdle.ForeColor = CText;
        _txtAbIdle.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtAbIdle);

        var lblSeen = new Label();
        lblSeen.Text = I18n.L("扫描本机已安装的游戏，勾选要降频的那些", "Scan the games installed here and tick the ones to downclock");
        lblSeen.ForeColor = CDim;
        lblSeen.AutoSize = true;
        lblSeen.Location = new Point(left, S(362));
        Controls.Add(lblSeen);

        _btnPick = new Button();
        _btnPick.Text = I18n.L("选择游戏（扫描本机）...", "Select games (scan this PC)...");
        _btnPick.Location = new Point(left, S(384));
        _btnPick.Size = new Size(S(240), S(30));
        _btnPick.FlatStyle = FlatStyle.Flat;
        _btnPick.FlatAppearance.BorderColor = CAccent;
        _btnPick.ForeColor = CText;
        _btnPick.Click += OnPickGames;
        Controls.Add(_btnPick);
        var lblOnly = new Label();
        lblOnly.Text = I18n.L("只对这些游戏生效（逗号分隔；留空 = 所有游戏）", "Only applies to these games (comma separated; empty = all games)");
        lblOnly.ForeColor = CDim;
        lblOnly.AutoSize = true;
        lblOnly.Location = new Point(left, S(444));
        Controls.Add(lblOnly);

        _txtOnlyGames = new TextBox();
        _txtOnlyGames.Location = new Point(left, S(466));
        _txtOnlyGames.Size = new Size(width, S(26));
        _txtOnlyGames.Text = ResultOnlyGames;
        _txtOnlyGames.BackColor = Color.FromArgb(38, 38, 46);
        _txtOnlyGames.ForeColor = CText;
        _txtOnlyGames.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtOnlyGames);

        _lblHint = new Label();
        _lblHint.ForeColor = CDim;
        _lblHint.Bounds = new Rectangle(left, S(502), width, S(52));
        _lblHint.Text = I18n.L("说明：\n· 这台笔记本 NVML 不支持改功耗，NVAPI 的功耗接口也不可用\n· nvidia-smi -lgc 可用（已实测生效），必须管理员 → 靠助手执行\n· -pl 改功耗在这台机型返回 not supported，功耗上限填了也会被忽略",
                               "Notes:\n· NVML on this laptop cannot set the power limit, and NVAPI's power interface is unavailable too\n· nvidia-smi -lgc works (verified); it needs admin → run it through the helper\n· -pl returns not supported on this model, so a power cap entered here is ignored");
        Controls.Add(_lblHint);

        var btnOk = new Button();
        btnOk.Text = I18n.L("确定", "OK");
        btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(20) - S(82) - S(10) - S(82), S(572));
        btnOk.FlatStyle = FlatStyle.Flat;
        btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText;
        btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = I18n.L("取消", "Cancel");
        btnCancel.Size = new Size(S(82), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(20) - S(82), S(572));
        btnCancel.FlatStyle = FlatStyle.Flat;
        btnCancel.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnCancel.ForeColor = CText;
        btnCancel.DialogResult = DialogResult.Cancel;
        Controls.Add(btnCancel);

        AcceptButton = btnOk;
        CancelButton = btnCancel;

        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    private void OnRecommendClock(object sender, EventArgs e)
    {
        try
        {
            var r = Recommender.GpuClockCap(AppDomain.CurrentDomain.BaseDirectory);
            string headline = I18n.L("推荐上限 ", "Recommended cap ") + r.CapMhz + " MHz";
            string body = I18n.L("依据：", "Based on: ") + "\r\n" + r.Reason + "\r\n\r\n" +
                          (string.IsNullOrEmpty(r.Confidence) ? "" : I18n.L("样本：", "Sample: ") + r.Confidence + "\r\n\r\n") +
                          I18n.L("点「应用」把这组值填进输入框；点「取消」保持不变。",
                                 "Apply fills the field with this value; Cancel leaves it unchanged.");
            using (var dlg = new ApplyDialog(I18n.L("推荐值（显卡频率上限）", "Recommendation (GPU clock cap)"),
                                             headline, body,
                                             I18n.L("应用", "Apply"), I18n.L("取消", "Cancel")))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK) _txtClock.Text = r.CapMhz.ToString();
            }
        }
        catch (Exception ex) { UiBox.Show(this, ex.Message, I18n.L("推荐值", "Recommendation")); }
    }

    private void OnOk(object sender, EventArgs e)
    {
        int n;
        ResultEnabled = _chkEnable.Checked;
        ResultMode = _rbAb.Checked ? "afterburner" : "helper";
        ResultClockCap = int.TryParse(_txtClock.Text.Trim(), out n) ? Math.Max(0, Math.Min(2500, n)) : 0;
        ResultPowerLimit = int.TryParse(_txtPower.Text.Trim(), out n) ? Math.Max(0, Math.Min(175, n)) : 0;
        ResultAbGame = _txtAbGame.Text.Trim().Length > 0 ? _txtAbGame.Text.Trim() : "1";
        ResultAbIdle = _txtAbIdle.Text.Trim().Length > 0 ? _txtAbIdle.Text.Trim() : "2";
        ResultOnlyGames = _txtOnlyGames.Text.Trim();
        ResultFallbackAll = _chkFallback.Checked;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void OnPickGames(object sender, EventArgs e)
    {
        try
        {
            var current = new List<string>();
            foreach (string part in _txtOnlyGames.Text.Split(new char[] { ',', '，', '|', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = part.Trim().ToLowerInvariant();
                if (p.EndsWith(".exe")) p = p.Substring(0, p.Length - 4);
                if (p.Length > 0) current.Add(p);
            }
            using (var picker = new GamePickerForm(current))
            {
                if (picker.ShowDialog(this) == DialogResult.OK)
                    _txtOnlyGames.Text = string.Join(", ", picker.SelectedKeys.ToArray());
            }
        }
        catch (Exception ex)
        {
            UiBox.Show(this, I18n.L("扫描游戏失败：", "Game scan failed: ") + ex.Message, I18n.L("游戏选择", "Game selection"));
        }
    }
}
