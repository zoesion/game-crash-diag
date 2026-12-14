using System;
using System.Drawing;
using System.Windows.Forms;

// 监控页面设置：开关 + 端口
public sealed class WebPanelForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly float _s;
    private readonly CheckBox _chkEnable;
    private readonly NumericUpDown _numPort;
    private readonly Label _lblUrl;
    private readonly CheckBox _chkFixed;

    public bool ResultEnabled { get; private set; }
    public int ResultPort { get; private set; }
    public bool ResultFixed { get; private set; }

    private int S(float v) { return (int)Math.Round(v * _s); }

    public WebPanelForm(bool enabled, int port, bool fixedPort)
    {
        ResultEnabled = enabled;
        ResultPort = port;
        ResultFixed = fixedPort;

        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; }
        catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = I18n.L("监控页面设置", "Web page settings");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = CBg;
        ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(400), S(290));

        int left = S(20);

        var lblTitle = new Label();
        lblTitle.Text = I18n.L("局域网监控页面", "LAN monitor page");
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(16));
        Controls.Add(lblTitle);

        _chkEnable = new CheckBox();
        _chkEnable.Text = I18n.L("启用（手机 / 浏览器可访问）", "Enable (reachable from phone / browser)");
        _chkEnable.ForeColor = CText;
        _chkEnable.AutoSize = true;
        _chkEnable.Checked = enabled;
        _chkEnable.Location = new Point(left, S(50));
        _chkEnable.CheckedChanged += (s, e) => UpdateUrl();
        Controls.Add(_chkEnable);

        var lblPort = new Label();
        lblPort.Text = I18n.L("端口（1024 ~ 65535，改完立即重启监听）", "Port (1024-65535, applied immediately)");
        lblPort.ForeColor = CDim;
        lblPort.AutoSize = true;
        lblPort.Location = new Point(left, S(84));
        Controls.Add(lblPort);

        _numPort = new NumericUpDown();
        _numPort.Minimum = 1024;
        _numPort.Maximum = 65535;
        _numPort.Increment = 1;
        _numPort.Value = (port >= 1024 && port <= 65535) ? port : 9876;
        _numPort.Location = new Point(left, S(106));
        _numPort.Size = new Size(S(120), S(26));
        _numPort.BackColor = Color.FromArgb(38, 38, 46);
        _numPort.ForeColor = CText;
        _numPort.BorderStyle = BorderStyle.FixedSingle;
        _numPort.ValueChanged += (s, e) => UpdateUrl();
        Controls.Add(_numPort);

        _chkFixed = new CheckBox();
        _chkFixed.Text = I18n.L("固定此端口（不自动顺延，方便收藏地址）", "Keep this port fixed (no auto-fallback, bookmarkable)");
        _chkFixed.ForeColor = CText;
        _chkFixed.AutoSize = true;
        _chkFixed.Checked = fixedPort;
        _chkFixed.Location = new Point(left, S(140));
        Controls.Add(_chkFixed);

        _lblUrl = new Label();
        _lblUrl.ForeColor = CAccent;
        _lblUrl.AutoSize = true;
        _lblUrl.Location = new Point(left, S(172));
        Controls.Add(_lblUrl);

        var lblHint = new Label();
        lblHint.ForeColor = CDim;
        lblHint.Bounds = new Rectangle(left, S(202), S(360), S(44));
        lblHint.Text = I18n.L("同一个 Wi-Fi 下的手机/平板可直接打开这个地址；\n固定端口被占用时不会再自动换端口，需要放行防火墙。",
                               "Phones/tablets on the same Wi-Fi can open this address directly;\na fixed port is never auto-changed, so allow it through the firewall.");
        Controls.Add(lblHint);

        var btnOk = new Button();
        btnOk.Text = I18n.L("确定", "OK");
        btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(20) - S(82) - S(10) - S(82), S(250));
        btnOk.FlatStyle = FlatStyle.Flat;
        btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText;
        btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = I18n.L("取消", "Cancel");
        btnCancel.Size = new Size(S(82), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(20) - S(82), S(250));
        btnCancel.FlatStyle = FlatStyle.Flat;
        btnCancel.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnCancel.ForeColor = CText;
        btnCancel.DialogResult = DialogResult.Cancel;
        Controls.Add(btnCancel);

        AcceptButton = btnOk;
        CancelButton = btnCancel;
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

        UpdateUrl();
    }

    private void UpdateUrl()
    {
        try
        {
            string ip = "192.168.x.x";
            foreach (System.Net.IPAddress a in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
            {
                if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a))
                { ip = a.ToString(); break; }
            }
            _lblUrl.Text = _chkEnable.Checked
                ? I18n.L("访问地址： ", "Address: ") + "http://" + ip + ":" + (int)_numPort.Value + "/"
                : I18n.L("（未启用，不会监听端口）", "(disabled, no port is listened on)");
        }
        catch { }
    }

    private void OnOk(object sender, EventArgs e)
    {
        ResultEnabled = _chkEnable.Checked;
        ResultPort = (int)_numPort.Value;
        ResultFixed = _chkFixed.Checked;
        DialogResult = DialogResult.OK;
        Close();
    }
}
