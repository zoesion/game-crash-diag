using System;
using System.Drawing;
using System.Windows.Forms;

// 电源与 CPU 状态设置（v7，默认关闭）
public sealed class PowerProfileForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly float _s;
    private readonly CheckBox _chkEnable;
    private readonly NumericUpDown _numMin;
    private readonly NumericUpDown _numMax;
    private readonly ComboBox _cmbBoost;
    private readonly CheckBox _chkScheme;

    public bool ResultEnabled { get; private set; }
    public int ResultMinPct { get; private set; }
    public int ResultMaxPct { get; private set; }
    public int ResultBoostMode { get; private set; }
    public bool ResultSwitchScheme { get; private set; }

    private int S(float v) { return (int)Math.Round(v * _s); }

    public PowerProfileForm(bool enabled, int minPct, int maxPct, int boostMode, bool boostSupported, bool switchScheme)
    {
        ResultSwitchScheme = switchScheme;
        ResultEnabled = enabled;
        ResultMinPct = minPct;
        ResultMaxPct = maxPct;
        ResultBoostMode = boostMode;

        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; }
        catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = I18n.L("电源与 CPU 状态", "Power & CPU State");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = CBg;
        ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(440), S(392));

        int left = S(20);
        int width = S(400);

        var lblTitle = new Label();
        lblTitle.Text = I18n.L("电源与 CPU 状态", "Power & CPU State");
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(16));
        Controls.Add(lblTitle);

        _chkEnable = new CheckBox();
        _chkEnable.Text = I18n.L("启用（游戏开始时应用，结束后恢复原值）", "Enable (apply when a game starts, restore original values afterwards)");
        _chkEnable.ForeColor = CText;
        _chkEnable.AutoSize = true;
        _chkEnable.Checked = enabled;
        _chkEnable.Location = new Point(left, S(48));
        Controls.Add(_chkEnable);

        var lblMin = new Label();
        lblMin.Text = I18n.L("游戏时处理器最小状态 %（拉高 = 频率更稳，默认 50）", "Processor min state % while gaming (higher = steadier clocks, default 50)");
        lblMin.ForeColor = CDim;
        lblMin.AutoSize = true;
        lblMin.Location = new Point(left, S(82));
        Controls.Add(lblMin);

        _numMin = new NumericUpDown();
        _numMin.Minimum = 5; _numMin.Maximum = 100; _numMin.Increment = 1;
        _numMin.Value = Clamp(minPct, 5, 100);
        _numMin.Location = new Point(left, S(104));
        _numMin.Size = new Size(S(90), S(26));
        _numMin.BackColor = Color.FromArgb(38, 38, 46);
        _numMin.ForeColor = CText;
        _numMin.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_numMin);

        var lblMax = new Label();
        lblMax.Text = I18n.L("游戏时处理器最大状态 %（拉低 = 省电降温，默认 100）", "Processor max state % while gaming (lower = cooler and less power, default 100)");
        lblMax.ForeColor = CDim;
        lblMax.AutoSize = true;
        lblMax.Location = new Point(left, S(142));
        Controls.Add(lblMax);

        _numMax = new NumericUpDown();
        _numMax.Minimum = 5; _numMax.Maximum = 100; _numMax.Increment = 1;
        _numMax.Value = Clamp(maxPct, 5, 100);
        _numMax.Location = new Point(left, S(164));
        _numMax.Size = new Size(S(90), S(26));
        _numMax.BackColor = Color.FromArgb(38, 38, 46);
        _numMax.ForeColor = CText;
        _numMax.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_numMax);

        var lblBoost = new Label();
        lblBoost.Text = I18n.L("睿频模式", "Boost mode");
        lblBoost.ForeColor = CDim;
        lblBoost.AutoSize = true;
        lblBoost.Location = new Point(left, S(202));
        Controls.Add(lblBoost);

        _cmbBoost = new ComboBox();
        _cmbBoost.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmbBoost.Items.AddRange(new object[] { I18n.L("关闭 (0)", "Off (0)"), I18n.L("开启 (1)", "On (1)"), I18n.L("激进 (2)", "Aggressive (2)"), I18n.L("高效激进 (3)", "Efficient aggressive (3)"), I18n.L("高效开启 (4)", "Efficient on (4)") });
        if (boostSupported)
        {
            _cmbBoost.SelectedIndex = Clamp(boostMode, 0, 4);
        }
        else
        {
            _cmbBoost.Items.Clear();
            _cmbBoost.Items.Add(I18n.L("此机型未暴露该设置", "This model does not expose this setting"));
            _cmbBoost.SelectedIndex = 0;
            _cmbBoost.Enabled = false;
            lblBoost.Text = I18n.L("睿频模式（此机型不支持，跳过）", "Boost mode (unsupported on this model, skipped)");
        }
        _cmbBoost.Location = new Point(left, S(224));
        _cmbBoost.Size = new Size(S(180), S(26));
        _cmbBoost.BackColor = Color.FromArgb(38, 38, 46);
        _cmbBoost.ForeColor = CText;
        Controls.Add(_cmbBoost);

        _chkScheme = new CheckBox();
        _chkScheme.Text = I18n.L("游戏时切换到专用电源方案（第一次会自动创建）", "Switch to a dedicated power plan while gaming (created on first use)");
        _chkScheme.ForeColor = CText;
        _chkScheme.AutoSize = true;
        _chkScheme.Checked = switchScheme;
        _chkScheme.Location = new Point(left, S(258));
        Controls.Add(_chkScheme);

        var lblHint = new Label();
        lblHint.ForeColor = CDim;
        lblHint.Bounds = new Rectangle(left, S(290), width, S(44));
        lblHint.Text = I18n.L("说明：只改 Windows 电源方案里的处理器设置（powercfg），不需要管理员，不碰固件。",
                               "Notes: only changes processor settings in the Windows power plan (powercfg); no admin, no firmware.");
        Controls.Add(lblHint);

        var btnOk = new Button();
        btnOk.Text = I18n.L("确定", "OK");
        btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(20) - S(82) - S(10) - S(82), S(344));
        btnOk.FlatStyle = FlatStyle.Flat;
        btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText;
        btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = I18n.L("取消", "Cancel");
        btnCancel.Size = new Size(S(82), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(20) - S(82), S(344));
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

    private static int Clamp(int v, int lo, int hi)
    {
        if (v < lo) return lo;
        if (v > hi) return hi;
        return v;
    }

    private void OnOk(object sender, EventArgs e)
    {
        ResultEnabled = _chkEnable.Checked;
        ResultMinPct = (int)_numMin.Value;
        ResultMaxPct = (int)_numMax.Value;
        ResultBoostMode = _cmbBoost.Enabled ? _cmbBoost.SelectedIndex : ResultBoostMode;
        ResultSwitchScheme = _chkScheme.Checked;
        DialogResult = DialogResult.OK;
        Close();
    }
}
