using System;
using System.Drawing;
using System.Windows.Forms;

// 关屏设置对话框：一个开关 + 0~60 分钟下拉框。
// 开 → 到你选的时间后关屏；关 → 永不关屏（不管选了几分钟）。
// 玩游戏时自动暂停关屏（由 DisplayGuard 负责），这里只改用户偏好。
public sealed class AwakeSettingsForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(150, 150, 165);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly CheckBox _chk;
    private readonly ComboBox _cmb;
    private readonly Label _lblPreview;

    public bool ResultEnabled { get; private set; }
    public int ResultMinutes { get; private set; }

    public AwakeSettingsForm(bool enabled, int minutes)
    {
        ResultEnabled = enabled;
        ResultMinutes = minutes;

        Text = "关屏设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = CBg;
        ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(360, 200);

        var lblTitle = new Label();
        lblTitle.Text = "关屏时间";
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(20, 16);
        Controls.Add(lblTitle);

        _chk = new CheckBox();
        _chk.Text = "关屏开关（勾选 = 到时间关屏；不勾 = 一直不关屏）";
        _chk.ForeColor = CText;
        _chk.AutoSize = true;
        _chk.Location = new Point(20, 50);
        _chk.Checked = enabled;
        _chk.CheckedChanged += (s, e) => UpdatePreview();
        Controls.Add(_chk);

        var lblMin = new Label();
        lblMin.Text = "分钟：";
        lblMin.ForeColor = CDim;
        lblMin.AutoSize = true;
        lblMin.Location = new Point(20, 86);
        Controls.Add(lblMin);

        _cmb = new ComboBox();
        _cmb.DropDownStyle = ComboBoxStyle.DropDownList;
        _cmb.Width = 90;
        _cmb.Location = new Point(70, 82);
        for (int i = 0; i <= 60; i++) _cmb.Items.Add(i + " 分钟");
        int idx = Math.Max(0, Math.Min(60, minutes));
        _cmb.SelectedIndex = idx;
        _cmb.SelectedIndexChanged += (s, e) => UpdatePreview();
        Controls.Add(_cmb);

        var lblHint = new Label();
        lblHint.Text = "玩游戏时（名单见 games.txt）会自动暂停关屏，退出游戏后恢复。";
        lblHint.ForeColor = CDim;
        lblHint.AutoSize = false;
        lblHint.Size = new Size(320, 36);
        lblHint.Location = new Point(20, 112);
        Controls.Add(lblHint);

        _lblPreview = new Label();
        _lblPreview.ForeColor = CAccent;
        _lblPreview.AutoSize = true;
        _lblPreview.Location = new Point(20, 148);
        Controls.Add(_lblPreview);

        var btnOk = new Button();
        btnOk.Text = "确定";
        btnOk.DialogResult = DialogResult.OK;
        btnOk.Size = new Size(78, 28);
        btnOk.Location = new Point(176, 160);
        btnOk.FlatStyle = FlatStyle.System;
        btnOk.Click += (s, e) =>
        {
            ResultEnabled = _chk.Checked;
            ResultMinutes = _cmb.SelectedIndex;
            DialogResult = DialogResult.OK;
            Close();
        };
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = "取消";
        btnCancel.DialogResult = DialogResult.Cancel;
        btnCancel.Size = new Size(78, 28);
        btnCancel.Location = new Point(262, 160);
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
                _lblPreview.Text = "→ 一直不关屏（推荐：游戏时不用再依赖外部脚本）";
            else if (_cmb.SelectedIndex <= 0)
                _lblPreview.Text = "→ 一直不关屏（0 分钟 = 从不关屏）";
            else
                _lblPreview.Text = "→ " + _cmb.SelectedIndex + " 分钟无操作后关屏";
        }
        catch { }
    }
}
