using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// 游戏时清理后台 GPU 占用：勾选要处理的进程，选"暂停"或"关闭"。
// 与 Windows 自带的"游戏模式"不同 —— 那个只是优先调度，不解决"别的程序占着显存"的问题。
public sealed class GpuHogsForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly float _s;
    private readonly CheckBox _chkEnable;
    private readonly RadioButton _rbSuspend;
    private readonly RadioButton _rbClose;
    private readonly CheckedListBox _list;
    private readonly TextBox _txtExtra;
    private readonly Label _lblScan;

    public bool ResultEnabled { get; private set; }
    public bool ResultCloseMode { get; private set; }
    public string[] ResultNames { get; private set; }

    private int S(float v) { return (int)Math.Round(v * _s); }

    private readonly List<GpuHogs.GpuProc> _scan;

    public GpuHogsForm(bool enabled, bool closeMode, string[] names, List<GpuHogs.GpuProc> scan)
    {
        _scan = scan;
        ResultEnabled = enabled;
        ResultCloseMode = closeMode;
        ResultNames = names ?? new string[0];

        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; }
        catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = "游戏时清理后台 GPU 占用";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = CBg;
        ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(460), S(500));

        int left = S(20);
        int width = S(420);

        var lblTitle = new Label();
        lblTitle.Text = "游戏时清理后台 GPU 占用";
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(16));
        Controls.Add(lblTitle);

        _chkEnable = new CheckBox();
        _chkEnable.Text = "启用（检测到游戏时自动处理下面勾选的程序）";
        _chkEnable.ForeColor = CText;
        _chkEnable.AutoSize = true;
        _chkEnable.Checked = enabled;
        _chkEnable.Location = new Point(left, S(50));
        Controls.Add(_chkEnable);

        _rbSuspend = new RadioButton();
        _rbSuspend.Text = "暂停（游戏结束后自动恢复，推荐）";
        _rbSuspend.ForeColor = CText;
        _rbSuspend.AutoSize = true;
        _rbSuspend.Checked = !closeMode;
        _rbSuspend.Location = new Point(left + S(16), S(80));
        Controls.Add(_rbSuspend);

        _rbClose = new RadioButton();
        _rbClose.Text = "关闭（直接结束进程，未保存的内容会丢）";
        _rbClose.ForeColor = CText;
        _rbClose.AutoSize = true;
        _rbClose.Checked = closeMode;
        _rbClose.Location = new Point(left + S(16), S(106));
        Controls.Add(_rbClose);

        var lblList = new Label();
        lblList.Text = "当前占用显存较多的程序（勾选 = 加入清理名单）";
        lblList.ForeColor = CDim;
        lblList.AutoSize = true;
        lblList.Location = new Point(left, S(140));
        Controls.Add(lblList);

        _list = new CheckedListBox();
        _list.Location = new Point(left, S(164));
        _list.Size = new Size(width, S(180));
        _list.BackColor = Color.FromArgb(38, 38, 46);
        _list.ForeColor = CText;
        _list.CheckOnClick = true;
        _list.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_list);

        _lblScan = new Label();
        _lblScan.Text = "正在扫描…";
        _lblScan.ForeColor = CDim;
        _lblScan.AutoSize = true;
        _lblScan.Location = new Point(left, S(352));
        Controls.Add(_lblScan);

        var lblExtra = new Label();
        lblExtra.Text = "手动添加（多个用逗号分隔，比如 rainmeter, memtest_vulkan）";
        lblExtra.ForeColor = CDim;
        lblExtra.AutoSize = true;
        lblExtra.Location = new Point(left, S(378));
        Controls.Add(lblExtra);

        _txtExtra = new TextBox();
        _txtExtra.Location = new Point(left, S(400));
        _txtExtra.Size = new Size(width, S(26));
        _txtExtra.BackColor = Color.FromArgb(38, 38, 46);
        _txtExtra.ForeColor = CText;
        _txtExtra.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtExtra);

        var btnOk = new Button();
        btnOk.Text = "确定";
        btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(20) - S(82) - S(10) - S(82), S(444));
        btnOk.FlatStyle = FlatStyle.Flat;
        btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText;
        btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = "取消";
        btnCancel.Size = new Size(S(82), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(20) - S(82), S(444));
        btnCancel.FlatStyle = FlatStyle.Flat;
        btnCancel.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnCancel.ForeColor = CText;
        btnCancel.DialogResult = DialogResult.Cancel;
        Controls.Add(btnCancel);

        AcceptButton = btnOk;
        CancelButton = btnCancel;

        Load += OnLoadForm;
    }

    private void OnLoadForm(object sender, EventArgs e)
    {
        FillList(_scan);
    }

    private void FillList(List<GpuHogs.GpuProc> procs)
    {
        string[] current = ResultNames;
        var set = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (string n in current) if (!string.IsNullOrEmpty(n)) set[n] = true;

        _list.Items.Clear();
        int found = 0;
        if (procs != null && procs.Count > 0)
        {
            foreach (GpuHogs.GpuProc p in procs)
            {
                string low = p.Name;
                bool isChecked = set.ContainsKey(low);
                string text = string.Format("{0}   ({1} MB 显存{2})", p.Name, p.VramMb,
                    p.GpuPct > 1 ? string.Format("，{0:0}% GPU", p.GpuPct) : "");
                _list.Items.Add(text, isChecked);
                found++;
            }
        }

        // 名单里已有、但当前没在跑的，也列出来（否则用户看不到自己配过什么）
        foreach (string n in current)
        {
            if (string.IsNullOrEmpty(n)) continue;
            bool listed = false;
            foreach (GpuHogs.GpuProc p in procs ?? new List<GpuHogs.GpuProc>())
                if (string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)) { listed = true; break; }
            if (!listed)
            {
                _list.Items.Add(n + "   （当前未运行）", true);
                found++;
            }
        }

        _lblScan.Text = found > 0
            ? string.Format("扫描完成：{0} 项。勾选后会处理同名进程。", found)
            : "当前没有检测到占用显存的第三方程序。";
    }

    private void OnOk(object sender, EventArgs e)
    {
        ResultEnabled = _chkEnable.Checked;
        ResultCloseMode = _rbClose.Checked;

        var names = new List<string>();
        foreach (object item in _list.CheckedItems)
        {
            string text = Convert.ToString(item);
            int cut = text.IndexOf("   ", StringComparison.Ordinal);
            if (cut > 0) text = text.Substring(0, cut);
            text = text.Trim();
            if (text.Length > 0 && !names.Contains(text)) names.Add(text);
        }

        string extra = _txtExtra.Text;
        if (!string.IsNullOrEmpty(extra))
        {
            foreach (string part in extra.Split(new char[] { ',', '，', ';', '；', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string x = part.Trim();
                if (x.Length > 0 && !names.Contains(x)) names.Add(x);
            }
        }

        ResultNames = names.ToArray();
        DialogResult = DialogResult.OK;
        Close();
    }
}
