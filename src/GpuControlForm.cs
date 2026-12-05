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
    private readonly ComboBox _cmbSeen;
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
        Text = "显卡控制（实验）";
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
        lblTitle.Text = "显卡控制（实验功能）";
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(16));
        Controls.Add(lblTitle);

        _chkEnable = new CheckBox();
        _chkEnable.Text = "启用（游戏开始时限制，结束后恢复）";
        _chkEnable.ForeColor = CText;
        _chkEnable.AutoSize = true;
        _chkEnable.Checked = enabled;
        _chkEnable.Location = new Point(left, S(48));
        Controls.Add(_chkEnable);

        var lblMode = new Label();
        lblMode.Text = "执行方式";
        lblMode.ForeColor = CDim;
        lblMode.AutoSize = true;
        lblMode.Location = new Point(left, S(80));
        Controls.Add(lblMode);

        _rbHelper = new RadioButton();
        _rbHelper.Text = "提权助手 + nvidia-smi（原生，需要装一次助手）";
        _rbHelper.ForeColor = CText;
        _rbHelper.AutoSize = true;
        _rbHelper.Checked = (ResultMode != "afterburner");
        _rbHelper.Location = new Point(left + S(16), S(102));
        Controls.Add(_rbHelper);

        _rbAb = new RadioButton();
        _rbAb.Text = "Afterburner 档位（不需要助手）";
        _rbAb.ForeColor = CText;
        _rbAb.AutoSize = true;
        _rbAb.Checked = (ResultMode == "afterburner");
        _rbAb.Location = new Point(left + S(16), S(126));
        Controls.Add(_rbAb);

        _lblHelper = new Label();
        _lblHelper.Text = helperAlive ? "助手状态：在线" : "助手状态：未安装（点菜单里的安装脚本）";
        _lblHelper.ForeColor = helperAlive ? CAccent : Color.FromArgb(230, 170, 90);
        _lblHelper.AutoSize = true;
        _lblHelper.Location = new Point(left + S(16), S(150));
        Controls.Add(_lblHelper);

        var lblClock = new Label();
        lblClock.Text = "核心频率上限（MHz，0 = 不限）";
        lblClock.ForeColor = CDim;
        lblClock.AutoSize = true;
        lblClock.Location = new Point(left, S(182));
        Controls.Add(lblClock);

        _txtClock = new TextBox();
        _txtClock.Location = new Point(left, S(204));
        _txtClock.Size = new Size(S(120), S(26));
        _txtClock.Text = clockCap.ToString();
        _txtClock.BackColor = Color.FromArgb(38, 38, 46);
        _txtClock.ForeColor = CText;
        _txtClock.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtClock);

        var lblPower = new Label();
        lblPower.Text = "功耗上限 W（0 = 不改，默认 150）";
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
        lblAb.Text = "Afterburner 档位（游戏用 / 空闲用）";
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
        lblSeen.Text = "从检测到的游戏里选（选中会加进下面的框）";
        lblSeen.ForeColor = CDim;
        lblSeen.AutoSize = true;
        lblSeen.Location = new Point(left, S(362));
        Controls.Add(lblSeen);

        _cmbSeen = new ComboBox();
        _cmbSeen.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbSeen.Location = new Point(left, S(384));
        _cmbSeen.Size = new Size(S(240), S(26));
        _cmbSeen.BackColor = Color.FromArgb(38, 38, 46);
        _cmbSeen.ForeColor = CText;
        _cmbSeen.FlatStyle = FlatStyle.Flat;
        var seen = GameCatalog.Seen();
        if (seen.Count == 0)
        {
            _cmbSeen.Items.Add("（还没有检测到游戏）");
            _cmbSeen.SelectedIndex = 0;
            _cmbSeen.Enabled = false;
        }
        else
        {
            foreach (string k in seen) _cmbSeen.Items.Add(GameCatalog.Label(k, true));
            _cmbSeen.SelectedIndex = 0;
        }
        _cmbSeen.SelectedIndexChanged += OnSeenPicked;
        Controls.Add(_cmbSeen);

        _chkFallback = new CheckBox();
        _chkFallback.Text = "名单外的游戏也锁频（不勾 = 只锁上面列出的）";
        _chkFallback.ForeColor = CText;
        _chkFallback.AutoSize = true;
        _chkFallback.Checked = ResultFallbackAll;
        _chkFallback.Location = new Point(left, S(410));
        Controls.Add(_chkFallback);

        var lblOnly = new Label();
        lblOnly.Text = "只对这些游戏生效（逗号分隔；留空 = 所有游戏）";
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
        _lblHint.Text = "说明：\n· 这台笔记本 NVML 不支持改功耗，NVAPI 的功耗接口也不可用\n· nvidia-smi -lgc 可用（已实测生效），必须管理员 → 靠助手执行\n· -pl 改功耗在这台机型返回 not supported，功耗上限填了也会被忽略";
        Controls.Add(_lblHint);

        var btnOk = new Button();
        btnOk.Text = "确定";
        btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(20) - S(82) - S(10) - S(82), S(572));
        btnOk.FlatStyle = FlatStyle.Flat;
        btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText;
        btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = "取消";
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

    private void OnSeenPicked(object sender, EventArgs e)
    {
        try
        {
            if (_cmbSeen == null || _cmbSeen.SelectedIndex < 0) return;
            string text = _cmbSeen.SelectedItem as string;
            if (string.IsNullOrEmpty(text) || text.StartsWith("（")) return;
            int open = text.LastIndexOf((char)0xFF08);
            int close = text.LastIndexOf((char)0xFF09);
            string key = (open >= 0 && close > open) ? text.Substring(open + 1, close - open - 1) : text;
            key = key.Trim().ToLowerInvariant();
            if (key.Length == 0) return;
            var existing = new List<string>();
            foreach (string part in _txtOnlyGames.Text.Split(new char[] { ',', '，', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = part.Trim().ToLowerInvariant();
                if (p.Length > 0 && !existing.Contains(p)) existing.Add(p);
            }
            if (existing.Contains(key)) return;
            existing.Add(key);
            _txtOnlyGames.Text = string.Join(", ", existing.ToArray());
        }
        catch { }
    }
}
