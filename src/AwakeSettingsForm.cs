using System;
using System.Drawing;
using System.Windows.Forms;

// 关屏设置对话框：一个开关 + 1~60 分钟下拉框。
// 开 → 到你选的时间后关屏；关 → 永不关屏（不管选了几分钟）。
// 玩游戏时自动暂停关屏（由 DisplayGuard 负责），这里只改用户偏好。
//
// 注意：主程序是 DPI-aware 且用 AutoScaleMode.None，所以这里也必须自己按 DPI 缩放，
// 否则 150% 缩放下字会变大但控件框不变，出现文字重叠。
public sealed class AwakeSettingsForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly float _s;
    private readonly CheckBox _chk;
    private readonly ComboBox _cmb;
    private readonly Label _lblPreview;
    private readonly CheckBox _chkSilent;

    public bool ResultEnabled { get; private set; }
    public int ResultMinutes { get; private set; }
    public bool ResultSilentFullscreenOff { get; private set; }

    private int S(float v) { return (int)Math.Round(v * _s); }

    public AwakeSettingsForm(bool enabled, int minutes, bool silentFullscreenOff)
    {
        ResultEnabled = enabled;
        ResultMinutes = minutes;
        ResultSilentFullscreenOff = silentFullscreenOff;

        // 按当前屏幕 DPI 算缩放（150% → 1.5）
        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; }
        catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = I18n.L("关屏设置", "Screen Off Settings");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = CBg;
        ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(380), S(310));

        int left = S(20);
        int width = S(340);

        var lblTitle = new Label();
        lblTitle.Text = I18n.L("关屏时间", "Screen Off After");
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(14));
        Controls.Add(lblTitle);

        _chk = new CheckBox();
        _chk.Text = I18n.L("关屏开关（勾选 = 到时间关屏；不勾 = 一直不关屏）", "Screen-off switch (ticked = off after the delay; unticked = never)");
        _chk.ForeColor = CText;
        _chk.AutoSize = true;
        _chk.Location = new Point(left, S(48));
        _chk.Checked = enabled;
        _chk.CheckedChanged += (s, e) => UpdatePreview();
        Controls.Add(_chk);

        var lblMin = new Label();
        lblMin.Text = I18n.L("分钟：", "Minutes:");
        lblMin.ForeColor = CDim;
        lblMin.AutoSize = true;
        lblMin.Location = new Point(left, S(84));
        Controls.Add(lblMin);

        _cmb = new ComboBox();
        _cmb.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmb.Font = new Font("Microsoft YaHei UI", 9.5f);
        _cmb.Width = S(96);
        _cmb.Location = new Point(left + S(58), S(80));
        // 1~60 分钟；"不关屏"由上面的开关负责，所以这里不出现 0
        for (int i = 1; i <= 60; i++) _cmb.Items.Add(i + I18n.L(" 分钟", " min"));
        _cmb.SelectedIndex = Math.Max(1, Math.Min(60, minutes)) - 1;
        _cmb.SelectedIndexChanged += (s, e) => UpdatePreview();
        Controls.Add(_cmb);

        var lblHint = new Label();
        lblHint.Text = I18n.L("玩游戏时（名单见 games.txt）会自动暂停关屏，退出游戏后恢复。", "While a game runs (list in games.txt) screen-off is paused, and resumes after the game exits.");
        lblHint.ForeColor = CDim;
        lblHint.AutoSize = true;
        lblHint.MaximumSize = new Size(width, 0);   // 自动换行，按实际内容撑高度
        lblHint.Location = new Point(left, S(116));
        Controls.Add(lblHint);

        _chkSilent = new CheckBox();
        _chkSilent.Text = I18n.L("全屏但没有声音时也关屏（静音视频 / 无声监控）", "Also off for silent fullscreen (muted video / silent monitor)");
        _chkSilent.ForeColor = CText;
        _chkSilent.AutoSize = true;
        _chkSilent.Checked = silentFullscreenOff;
        _chkSilent.Location = new Point(left, S(162));
        Controls.Add(_chkSilent);

        _lblPreview = new Label();
        _lblPreview.ForeColor = CAccent;
        _lblPreview.AutoSize = true;
        _lblPreview.Location = new Point(left, S(200));
        Controls.Add(_lblPreview);

        var btnOk = new Button();
        btnOk.Text = I18n.L("确定", "OK");
        btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(20) - S(82) - S(10) - S(82), S(262));
        btnOk.FlatStyle = FlatStyle.System;
        btnOk.Click += (s, e) =>
        {
            ResultEnabled = _chk.Checked;
            ResultMinutes = _cmb.SelectedIndex + 1;
            ResultSilentFullscreenOff = _chkSilent.Checked;
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = I18n.L("取消", "Cancel");
        btnCancel.DialogResult = DialogResult.Cancel;
        btnCancel.Size = new Size(S(82), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(20) - S(82), S(262));
        btnCancel.FlatStyle = FlatStyle.System;
        Controls.Add(btnCancel);

        AcceptButton = btnOk;
        CancelButton = btnCancel;

        UpdatePreview();
    }

    private void UpdatePreview()
    {
        try
        {
            if (!_chk.Checked)
                _lblPreview.Text = I18n.L("→ 一直不关屏", "→ Never turns the screen off");
            else
                _lblPreview.Text = "→ " + (_cmb.SelectedIndex + 1) + I18n.L(" 分钟无操作后关屏", " min idle, then screen off");
        }
        catch { }
    }
}
