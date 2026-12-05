using System.Collections.Generic;
using System;
using System.Drawing;
using System.Windows.Forms;

// CPU 功耗限制设置：只在游戏时降 PL1/PL2，退出后恢复。
public sealed class CpuPowerForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly float _s;
    private readonly CheckBox _chkEnable;
    private readonly NumericUpDown _numPl1;
    private readonly NumericUpDown _numPl2;
    private readonly NumericUpDown _numIdle1;
    private readonly NumericUpDown _numIdle2;
    private readonly TextBox _txtGames;
    private readonly Label _lblBackend;
    private readonly Button _btnGetTs;

    public bool ResultEnabled { get; private set; }
    public int ResultPl1 { get; private set; }
    public int ResultPl2 { get; private set; }
    public int ResultIdle1 { get; private set; }
    public int ResultIdle2 { get; private set; }
    public string ResultGames { get; private set; }

    private int S(float v) { return (int)Math.Round(v * _s); }

    public CpuPowerForm(bool enabled, int pl1, int pl2, int idle1, int idle2, string games)
    {
        ResultEnabled = enabled; ResultPl1 = pl1; ResultPl2 = pl2;
        ResultIdle1 = idle1; ResultIdle2 = idle2; ResultGames = games ?? "";

        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = "CPU 功耗限制";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        BackColor = CBg; ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(460), S(430));

        int left = S(18);

        var lblTitle = new Label();
        lblTitle.Text = "游戏时限制 CPU 功耗（PL1 / PL2）";
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText; lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(14));
        Controls.Add(lblTitle);

        _chkEnable = new CheckBox();
        _chkEnable.Text = "启用（游戏开始降低功耗，退出后恢复）";
        _chkEnable.ForeColor = CText; _chkEnable.AutoSize = true;
        _chkEnable.Checked = enabled;
        _chkEnable.Location = new Point(left, S(46));
        Controls.Add(_chkEnable);

        var lblGame = new Label();
        lblGame.Text = "游戏时（瓦特）：PL1 持续 / PL2 短时";
        lblGame.ForeColor = CDim; lblGame.AutoSize = true;
        lblGame.Location = new Point(left, S(78));
        Controls.Add(lblGame);

        _numPl1 = MakeNum(left, S(100), pl1);
        var lbl1 = new Label(); lbl1.Text = "PL1"; lbl1.ForeColor = CDim; lbl1.AutoSize = true;
        lbl1.Location = new Point(left + S(96), S(103));
        Controls.Add(lbl1);

        _numPl2 = MakeNum(left + S(140), S(100), pl2);
        var lbl2 = new Label(); lbl2.Text = "PL2"; lbl2.ForeColor = CDim; lbl2.AutoSize = true;
        lbl2.Location = new Point(left + S(236), S(103));
        Controls.Add(lbl2);

        var lblIdle = new Label();
        lblIdle.Text = "退出游戏后恢复成（瓦特）：";
        lblIdle.ForeColor = CDim; lblIdle.AutoSize = true;
        lblIdle.Location = new Point(left, S(140));
        Controls.Add(lblIdle);

        _numIdle1 = MakeNum(left, S(162), idle1);
        _numIdle2 = MakeNum(left + S(140), S(162), idle2);

        var lblScope = new Label();
        lblScope.Text = "只对这些游戏生效（逗号或竖线分隔；留空 = 所有游戏）";
        lblScope.ForeColor = CDim; lblScope.AutoSize = true;
        lblScope.Location = new Point(left, S(202));
        Controls.Add(lblScope);

        _txtGames = new TextBox();
        _txtGames.Location = new Point(left, S(224));
        _txtGames.Size = new Size(S(400), S(26));
        _txtGames.Text = games ?? "";
        _txtGames.BackColor = Color.FromArgb(38, 38, 46);
        _txtGames.ForeColor = CText;
        _txtGames.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtGames);

        var lblHint = new Label();
        lblHint.ForeColor = CDim;
        lblHint.Bounds = new Rectangle(left, S(326), S(424), S(48));
        lblHint.Text = "原理：借用本机已安装的 ThrottleStop 写入 CPU 的 PL 寄存器，写完立即关闭它（不常驻、不自启）。\n" +
                       "建议：55 / 75 → CPU 约 85~88°C；60 / 85 → 约 90~92°C。\n" +
                       "AI 渲染、编译等非游戏负载不会触发，保持全功率。";
        Controls.Add(lblHint);

        _lblBackend = new Label();
        _lblBackend.ForeColor = CAccent;
        _lblBackend.AutoSize = true;
        _lblBackend.Location = new Point(left, S(258));
        _lblBackend.Text = "当前后端：" + CpuPower.BackendName;
        Controls.Add(_lblBackend);

        var btnPick = new Button();
        btnPick.Text = "选择游戏（扫描本机）...";
        btnPick.Size = new Size(S(200), S(28));
        btnPick.Location = new Point(left, S(288));
        btnPick.FlatStyle = FlatStyle.Flat;
        btnPick.FlatAppearance.BorderColor = CAccent;
        btnPick.ForeColor = CText;
        btnPick.Click += OnPickGames;
        Controls.Add(btnPick);

        _btnGetTs = new Button();
        _btnGetTs.Text = "下载 ThrottleStop";
        _btnGetTs.Size = new Size(S(160), S(28));
        _btnGetTs.Location = new Point(left + S(212), S(288));
        _btnGetTs.FlatStyle = FlatStyle.Flat;
        _btnGetTs.FlatAppearance.BorderColor = CDim;
        _btnGetTs.ForeColor = CText;
        _btnGetTs.Click += OnGetThrottleStop;
        Controls.Add(_btnGetTs);
        var btnOk = new Button();
        btnOk.Text = "确定"; btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(18) - S(82) - S(10) - S(82), S(384));
        btnOk.FlatStyle = FlatStyle.Flat; btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText; btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = "取消"; btnCancel.Size = new Size(S(82), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(18) - S(82), S(384));
        btnCancel.FlatStyle = FlatStyle.Flat; btnCancel.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnCancel.ForeColor = CText; btnCancel.DialogResult = DialogResult.Cancel;
        Controls.Add(btnCancel);

        AcceptButton = btnOk; CancelButton = btnCancel;
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    private NumericUpDown MakeNum(int x, int y, int value)
    {
        var n = new NumericUpDown();
        n.Minimum = 5; n.Maximum = 200; n.Increment = 1;
        n.Value = Math.Max(5, Math.Min(200, value));
        n.Location = new Point(x, y);
        n.Size = new Size(S(82), S(26));
        n.BackColor = Color.FromArgb(38, 38, 46);
        n.ForeColor = CText;
        n.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(n);
        return n;
    }

    private void OnPickGames(object sender, EventArgs e)
    {
        try
        {
            var current = new List<string>();
            foreach (string part in _txtGames.Text.Split(new char[] { ',', '，', '|', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = part.Trim().ToLowerInvariant();
                if (p.EndsWith(".exe")) p = p.Substring(0, p.Length - 4);
                if (p.Length > 0) current.Add(p);
            }
            using (var picker = new GamePickerForm(current))
            {
                if (picker.ShowDialog(this) == DialogResult.OK)
                    _txtGames.Text = string.Join(", ", picker.SelectedKeys.ToArray());
            }
        }
        catch (Exception ex) { MessageBox.Show(this, "扫描游戏失败：" + ex.Message, "选择游戏"); }
    }

    private void OnGetThrottleStop(object sender, EventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start("https://www.techpowerup.com/download/techpowerup-throttlestop/");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "打不开浏览器：" + ex.Message, "获取 ThrottleStop");
        }
    }

    private void OnOk(object sender, EventArgs e)
    {
        ResultEnabled = _chkEnable.Checked;
        ResultPl1 = (int)_numPl1.Value;
        ResultPl2 = (int)_numPl2.Value;
        ResultIdle1 = (int)_numIdle1.Value;
        ResultIdle2 = (int)_numIdle2.Value;
        ResultGames = _txtGames.Text.Trim();
        DialogResult = DialogResult.OK;
        Close();
    }
}
