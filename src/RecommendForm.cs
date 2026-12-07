using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// 推荐值结果：按游戏分别列出，勾选后应用（写入按游戏的 PL）。
public sealed class RecommendForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);
    private static readonly Color CWarn = Color.FromArgb(232, 176, 74);

    private readonly float _s;
    private readonly CheckedListBox _list;
    private readonly List<Recommender.GameRec> _recs = new List<Recommender.GameRec>();
    private int S(float v) { return (int)Math.Round(v * _s); }

    public List<Recommender.GameRec> Selected { get; private set; }

    public RecommendForm(string root, List<string> currentScope)
    {
        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = I18n.L("推荐值（按游戏统计）", "Recommended values (per game)");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        BackColor = CBg; ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(560), S(430));
        int left = S(18);

        var lblTitle = new Label();
        lblTitle.Text = I18n.L("由本机多组对局数据分析推算，数据越多越准", "Computed from this machine's own sessions - more data, better numbers");
        lblTitle.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
        lblTitle.ForeColor = CText; lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(14));
        Controls.Add(lblTitle);

        var lblSub = new Label();
        lblSub.ForeColor = CDim; lblSub.AutoSize = true;
        lblSub.Location = new Point(left, S(42));
        lblSub.Text = I18n.L("不同游戏负载不同，所以分开统计；勾选要应用的游戏后点确定",
                             "Each game loads the machine differently, so they are counted separately. Tick the ones to apply.");
        Controls.Add(lblSub);

        _list = new CheckedListBox();
        _list.Location = new Point(left, S(70));
        _list.Size = new Size(S(524), S(280));
        _list.BackColor = Color.FromArgb(38, 38, 46);
        _list.ForeColor = CText;
        _list.BorderStyle = BorderStyle.FixedSingle;
        _list.CheckOnClick = true;
        _list.HorizontalScrollbar = true;
        Controls.Add(_list);

        var lblNote = new Label();
        lblNote.ForeColor = CDim;
        lblNote.Bounds = new Rectangle(left, S(356), S(524), S(30));
        lblNote.Text = I18n.L("数据不足的游戏会显示原因；应用后只影响该游戏，其它游戏保持原值",
                             "Games without enough data show why; applying only changes that game.");
        Controls.Add(lblNote);

        var btnOk = new Button();
        btnOk.Text = I18n.L("应用", "Apply");
        btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(18) - S(82) - S(10) - S(82), S(392));
        btnOk.FlatStyle = FlatStyle.Flat; btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText; btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = I18n.L("取消", "Cancel");
        btnCancel.Size = new Size(S(82), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(18) - S(82), S(392));
        btnCancel.FlatStyle = FlatStyle.Flat; btnCancel.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnCancel.ForeColor = CText; btnCancel.DialogResult = DialogResult.Cancel;
        Controls.Add(btnCancel);

        AcceptButton = btnOk; CancelButton = btnCancel;
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        Selected = new List<Recommender.GameRec>();

        Load += delegate { Fill(root, currentScope); };
    }

    private void Fill(string root, List<string> scope)
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            _recs.Clear();
            _recs.AddRange(Recommender.PerGameResults(root, Recommender.TargetCpuTemp, Recommender.AmbientC));
            _list.Items.Clear();
            foreach (Recommender.GameRec r in _recs)
            {
                string sign = r.Ok ? (r.Pl1 + "/" + r.Pl2 + "W") : "—";
                string text = r.Game + "   ·   " + r.Sessions + I18n.L(" 局 / ", " sessions / ") + r.Samples + I18n.L(" 点   →   ", " samples   →   ") + sign;
                if (!r.Ok && !string.IsNullOrEmpty(r.Reason)) text += "   " + I18n.L("（", "(") + r.Reason + I18n.L("）", ")");
                int idx = _list.Items.Add(text);
                bool check = r.Ok;
                if (scope != null && scope.Count > 0 && !scope.Contains(r.Game.ToLowerInvariant())) check = false;
                _list.SetItemChecked(idx, check);
            }
            if (_list.Items.Count == 0)
                _list.Items.Add(I18n.L("还没有可用的对局数据（需要新的 CSV 带 CPU 功耗列）",
                                       "No usable sessions yet (needs CSVs that carry the CPU power column)"));
        }
        catch { }
        finally { Cursor = Cursors.Default; }
    }

    private void OnOk(object sender, EventArgs e)
    {
        Selected = new List<Recommender.GameRec>();
        for (int i = 0; i < _recs.Count && i < _list.Items.Count; i++)
            if (_list.GetItemChecked(i) && _recs[i].Ok) Selected.Add(_recs[i]);
        DialogResult = DialogResult.OK;
        Close();
    }
}
