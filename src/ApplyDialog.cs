using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// 通用提示/确认窗口：标题栏文字 + 标题行 + 正文 + 一个或两个按钮。
// 按钮文字由调用方传入（走 i18n），所以英文界面不会出现"确定/是/否"。
public sealed class ApplyDialog : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private readonly float _s;
    private int S(float v) { return (int)Math.Round(v * _s); }

    public ApplyDialog(string title, string headline, string body, string applyText, string cancelText)
        : this(title, headline, body, applyText, cancelText, false, DialogResult.Cancel)
    {
    }

    /// <param name="singleButton">只有一个按钮（信息提示）</param>
    /// <param name="cancelResult">取消按钮返回的 DialogResult（"否" 用 DialogResult.No）</param>
    public ApplyDialog(string title, string headline, string body, string applyText, string cancelText,
                       bool singleButton, DialogResult cancelResult)
    {
        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        BackColor = CBg; ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(470), S(300));
        int left = S(18);

        bool plain = string.IsNullOrEmpty(headline);
        var lblHead = new Label();
        lblHead.Text = headline ?? "";
        lblHead.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
        lblHead.ForeColor = CText;
        lblHead.AutoSize = true;
        lblHead.Location = new Point(left, S(18));
        lblHead.Visible = !plain;
        Controls.Add(lblHead);

        int bodyTop = plain ? S(52) : S(96);
        bool shortBody = body != null && body.IndexOf('\n') < 0 && body.Length <= 160;
        if (shortBody)
        {
            var lbl = new Label();
            lbl.Text = body ?? "";
            lbl.ForeColor = CDim;
            lbl.Font = new Font("Microsoft YaHei UI", 10f);
            lbl.AutoSize = false;
            lbl.Bounds = new Rectangle(left, bodyTop, S(434), S(60));
            Controls.Add(lbl);
        }
        else
        {
            var txt = new TextBox();
            txt.Multiline = true;
            txt.ReadOnly = true;
            txt.ScrollBars = ScrollBars.Vertical;
            txt.BackColor = Color.FromArgb(38, 38, 46);
            txt.ForeColor = CDim;
            txt.BorderStyle = BorderStyle.FixedSingle;
            txt.Font = new Font("Microsoft YaHei UI", 9.5f);
            txt.Text = body ?? "";
            txt.TabStop = false;
            txt.Select(0, 0);
            txt.Bounds = new Rectangle(left, plain ? S(30) : S(58), S(434), plain ? S(214) : S(186));
            Controls.Add(txt);
        }

        int buttonY = S(258);
        if (shortBody)
        {
            int h = plain ? S(150) : S(210);
            ClientSize = new Size(S(470), h);
            buttonY = h - S(42);
        }

        var btnApply = new Button();
        btnApply.Text = applyText;
        btnApply.Size = new Size(S(88), S(30));
        btnApply.Location = new Point(ClientSize.Width - S(18) - S(88) - (singleButton ? 0 : S(10) + S(88)), buttonY);
        btnApply.FlatStyle = FlatStyle.Flat;
        btnApply.FlatAppearance.BorderColor = CAccent;
        btnApply.ForeColor = CText;
        btnApply.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(btnApply);

        var btnCancel = new Button();
        btnCancel.Text = cancelText;
        btnCancel.Size = new Size(S(88), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(18) - S(88), buttonY);
        btnCancel.FlatStyle = FlatStyle.Flat;
        btnCancel.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnCancel.ForeColor = CText;
        btnCancel.DialogResult = cancelResult;
        btnCancel.Visible = !singleButton;
        Controls.Add(btnCancel);

        AcceptButton = btnApply;
        if (!singleButton) CancelButton = btnCancel;
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int on = 1;
            DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
        }
        catch { }
    }
}
