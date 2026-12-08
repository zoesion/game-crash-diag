using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// 支持开发者 / 打赏：显示收款码；没放图片时给出说明。
public sealed class DonateForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly float _s;
    private int S(float v) { return (int)Math.Round(v * _s); }

    public DonateForm(string root)
    {
        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = I18n.L("支持开发者", "Support the developer");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        BackColor = CBg; ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        bool needHint = !(I18n.Code ?? "zh-CN").StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        ClientSize = new Size(S(420), S(392) + (needHint ? S(46) : 0));

        int left = S(18);

        var lblTitle = new Label();
        lblTitle.Text = I18n.L("如果它帮你省下了一个通宵，可以请作者喝杯咖啡", "If this saved you a night of debugging, buy the author a coffee");
        lblTitle.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.AutoSize = false;
        lblTitle.Bounds = new Rectangle(left, S(10), S(384), S(46));
        lblTitle.Location = new Point(left, S(14));
        Controls.Add(lblTitle);

        var lblSub = new Label();
        lblSub.Text = I18n.L("完全自愿，不打赏也能用全部功能。", "Entirely optional - every feature stays free.");
        lblSub.ForeColor = CDim; lblSub.AutoSize = true;
        lblSub.Location = new Point(left, S(58));
        Controls.Add(lblSub);

        string wx = Path.Combine(root, "data", "donate", "wechat.png");
        string ali = Path.Combine(root, "data", "donate", "alipay.png");


        bool hasWx = File.Exists(wx);
        bool hasAli = File.Exists(ali);
        if (hasWx && hasAli)
        {
            AddQr(left, S(84), "WeChat", wx, S(180));
            AddQr(left + S(210), S(84), "Alipay", ali, S(180));
        }
        else if (hasWx || hasAli)
        {
            AddQr(left + S(102), S(80), hasWx ? I18n.L("微信赞赏码", "WeChat QR") : "Alipay", hasWx ? wx : ali, S(220));
        }
        else
        {
            AddQr(left, S(84), "WeChat", wx, S(180));
            AddQr(left + S(210), S(84), "Alipay", ali, S(180));
        }

        // 二维码图片里的中文是收款说明，非中文界面补一句解释
        if (needHint)
        {
            var hint = new Label();
            hint.Text = I18n.L("图片里的中文是收款说明，扫码效果一样",
                                "The Chinese text in the QR image is the payment note - scanning works the same");
            hint.Font = new Font("Microsoft YaHei UI", 8.5f);
            hint.ForeColor = CDim;
            hint.AutoSize = false;
            hint.TextAlign = ContentAlignment.MiddleCenter;
            hint.Bounds = new Rectangle(S(18), S(328), S(384), S(38));
            Controls.Add(hint);
        }

        var btnClose = new Button();
        btnClose.Text = I18n.L("关闭", "Close");
        btnClose.Size = new Size(S(82), S(30));
        btnClose.Location = new Point(ClientSize.Width - S(18) - S(82), S(344) + (needHint ? S(46) : 0));
        btnClose.FlatStyle = FlatStyle.Flat;
        btnClose.FlatAppearance.BorderColor = CAccent;
        btnClose.ForeColor = CText;
        btnClose.DialogResult = DialogResult.OK;
        Controls.Add(btnClose);
        AcceptButton = btnClose; CancelButton = btnClose;

        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    private void AddQr(int x, int y, string caption, string file, int size)
    {
        var lbl = new Label();
        lbl.Text = caption;
        lbl.ForeColor = CDim;
        lbl.AutoSize = true;
        lbl.Location = new Point(x, y);
        Controls.Add(lbl);

        var box = new PictureBox();
        box.Location = new Point(x, y + S(24));
        box.Size = new Size(size, size);
        box.BackColor = Color.FromArgb(38, 38, 46);
        box.BorderStyle = BorderStyle.FixedSingle;
        box.SizeMode = PictureBoxSizeMode.Zoom;
        try
        {
            if (File.Exists(file))
            {
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read))
                using (var img = Image.FromStream(fs))
                    box.Image = new Bitmap(img);
            }
            else
            {
                var lblNo = new Label();
                lblNo.Text = I18n.L("未放入\r\n", "not set\r\n") + Path.GetFileName(file);
                lblNo.ForeColor = Color.FromArgb(120, 120, 134);
                lblNo.TextAlign = ContentAlignment.MiddleCenter;
                lblNo.Dock = DockStyle.Fill;
                box.Controls.Add(lblNo);
            }
        }
        catch { }
        Controls.Add(box);
    }

    private static string SafeRead(string path)
    {
        try { return File.ReadAllText(path).Trim(); } catch { return ""; }
    }
}
