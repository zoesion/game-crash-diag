using System;
using System.Collections.Generic;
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
    private readonly Button _btnRec;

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
        Text = I18n.L("CPU 功耗限制", "CPU power limit");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        BackColor = CBg; ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(460), S(510));

        int left = S(18);

        var lblTitle = new Label();
        lblTitle.Text = I18n.L("游戏时限制 CPU 功耗（PL1 / PL2）", "Cap CPU power while gaming (PL1 / PL2)");
        lblTitle.Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
        lblTitle.ForeColor = CText; lblTitle.AutoSize = true;
        lblTitle.Location = new Point(left, S(14));
        Controls.Add(lblTitle);

        _chkEnable = new CheckBox();
        _chkEnable.Text = I18n.L("启用（游戏开始降低功耗，退出后恢复）", "Enable (lower on game start, restore on exit)");
        _chkEnable.ForeColor = CText; _chkEnable.AutoSize = true;
        _chkEnable.Checked = enabled;
        _chkEnable.Location = new Point(left, S(46));
        Controls.Add(_chkEnable);

        var lblGame = new Label();
        lblGame.Text = I18n.L("游戏时（瓦特）：PL1 持续 / PL2 短时", "In game (watts): PL1 sustained / PL2 burst");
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
        lblIdle.Text = I18n.L("退出游戏后恢复成（瓦特）：", "Restore after exit (watts):");
        lblIdle.ForeColor = CDim; lblIdle.AutoSize = true;
        lblIdle.Location = new Point(left, S(140));
        Controls.Add(lblIdle);

        _numIdle1 = MakeNum(left, S(162), idle1);
        _numIdle2 = MakeNum(left + S(140), S(162), idle2);

        // 选择游戏（扫描本机）按钮在上，名单输入框在下 —— 与显卡控制对话框一致
        var btnPick = new Button();
        btnPick.Text = I18n.L("选择游戏（扫描本机）...", "Pick games (scan this PC)...");
        btnPick.Size = new Size(S(200), S(28));
        btnPick.Location = new Point(left, S(200));
        btnPick.FlatStyle = FlatStyle.Flat;
        btnPick.FlatAppearance.BorderColor = CAccent;
        btnPick.ForeColor = CText;
        btnPick.Click += OnPickGames;
        Controls.Add(btnPick);

        _btnRec = new Button();
        _btnRec.Text = I18n.L("推荐值（按游戏统计）", "Recommend (per game)");
        _btnRec.Size = new Size(S(200), S(28));
        _btnRec.Location = new Point(left + S(212), S(200));
        _btnRec.FlatStyle = FlatStyle.Flat;
        _btnRec.FlatAppearance.BorderColor = CDim;
        _btnRec.ForeColor = CText;
        _btnRec.Click += OnRecommendPl;
        Controls.Add(_btnRec);

        var lblData = new Label();
        lblData.ForeColor = Color.FromArgb(120, 120, 134);
        lblData.AutoSize = false;
        lblData.Size = new Size(S(424), S(34));
        lblData.Location = new Point(left, S(232));
        lblData.Text = I18n.L("推荐值由本机多组对局数据分析推算：数据越多越准，且按游戏分开统计",
                               "Recommendations use this machine's own sessions - more data, better numbers, per game");
        Controls.Add(lblData);

        var lblScope = new Label();
        lblScope.Text = I18n.L("只对这些游戏生效（逗号或竖线分隔；留空 = 所有游戏）", "Only for these games (comma or pipe separated; empty = all games)");
        lblScope.ForeColor = CDim; lblScope.AutoSize = true;
        lblScope.Location = new Point(left, S(270));
        Controls.Add(lblScope);

        _txtGames = new TextBox();
        _txtGames.Location = new Point(left, S(292));
        _txtGames.Size = new Size(S(424), S(26));
        _txtGames.Text = games ?? "";
        _txtGames.BackColor = Color.FromArgb(38, 38, 46);
        _txtGames.ForeColor = CText;
        _txtGames.BorderStyle = BorderStyle.FixedSingle;
        Controls.Add(_txtGames);

        _lblBackend = new Label();
        _lblBackend.ForeColor = CAccent;
        _lblBackend.AutoSize = true;
        _lblBackend.Location = new Point(left, S(324));
        _lblBackend.Text = I18n.L("当前后端：", "Backend: ") + CpuPower.BackendName;
        Controls.Add(_lblBackend);

        var lblHint = new Label();
        lblHint.ForeColor = CDim;
        lblHint.Bounds = new Rectangle(left, S(348), S(424), S(96));
        lblHint.Text = I18n.L("原理：借用本机已安装的 ThrottleStop 写入 CPU 的 PL 寄存器，写完立即关闭它（不常驻、不自启）。\n" +
                       "时间窗已设为 1 秒，进游戏即刻生效（原厂约 28 秒才开始压）。\n建议：55 / 75 → 78~82°C；50 / 65 → 74~76°C。",
                       "Principle: uses the installed ThrottleStop to write the CPU PL registers, then closes it right away (no resident process, no auto-start).\n" +
                       "The time window is set to 1 s, so it applies as the game starts (stock firmware takes about 28 s).\nSuggested: 55 / 75 → 78-82°C; 50 / 65 → 74-76°C.");
        Controls.Add(lblHint);

        _btnGetTs = new Button();
        _btnGetTs.Text = I18n.L("下载 ThrottleStop", "Download ThrottleStop");
        _btnGetTs.Size = new Size(S(160), S(30));
        _btnGetTs.Location = new Point(left, S(462));
        _btnGetTs.FlatStyle = FlatStyle.Flat;
        _btnGetTs.FlatAppearance.BorderColor = CDim;
        _btnGetTs.ForeColor = CText;
        _btnGetTs.Click += OnGetThrottleStop;
        Controls.Add(_btnGetTs);

        var btnOk = new Button();
        btnOk.Text = I18n.L("确定", "OK"); btnOk.Size = new Size(S(82), S(30));
        btnOk.Location = new Point(ClientSize.Width - S(18) - S(82) - S(10) - S(82), S(462));
        btnOk.FlatStyle = FlatStyle.Flat; btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText; btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = I18n.L("取消", "Cancel"); btnCancel.Size = new Size(S(82), S(30));
        btnCancel.Location = new Point(ClientSize.Width - S(18) - S(82), S(462));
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

    private string _appliedSummary = "";

    /// <summary>刚写入的按游戏推荐值（一行一个），供外层合并到同一次提示里。</summary>
    public string AppliedSummary { get { return _appliedSummary; } }

    private void OnRecommendPl(object sender, EventArgs e)
    {
        try
        {
            var scope = new List<string>();
            foreach (string part in _txtGames.Text.Split(new char[] { ',', '，', '|', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = part.Trim().ToLowerInvariant();
                if (p.EndsWith(".exe")) p = p.Substring(0, p.Length - 4);
                if (p.Length > 0) scope.Add(p);
            }
            string root = AppDomain.CurrentDomain.BaseDirectory;
            using (var dlg = new RecommendForm(root, scope))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (dlg.Selected.Count == 0)
                {
                    UiBox.Show(this, I18n.L("没有勾选任何游戏。", "Nothing selected."), I18n.L("推荐值", "Recommendation"));
                    return;
                }

                var sb = new System.Text.StringBuilder();
                foreach (Recommender.GameRec r in dlg.Selected)
                {
                    CpuPower.SetPerGamePl(r.Game, r.Pl1, r.Pl2);
                    sb.AppendLine("· " + r.Game + " → " + r.Pl1 + "/" + r.Pl2 + "W");
                }
                // 把推荐的游戏并入"生效名单"，避免保存后变成"所有游戏"
                var merged = new List<string>();
                foreach (string part in _txtGames.Text.Split(new char[] { ',', '，', '|', ' ', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string g = part.Trim().ToLowerInvariant();
                    if (g.EndsWith(".exe")) g = g.Substring(0, g.Length - 4);
                    if (g.Length > 0 && !merged.Contains(g)) merged.Add(g);
                }
                foreach (Recommender.GameRec r in dlg.Selected)
                {
                    string g = (r.Game ?? "").Trim().ToLowerInvariant();
                    if (g.Length > 0 && !merged.Contains(g)) merged.Add(g);
                }
                _txtGames.Text = string.Join(", ", merged.ToArray());

                // 点了推荐值就默认启用（否则保存后"未启用"，看起来没生效）
                _chkEnable.Checked = true;

                // 输入框显示第一个（或名单内第一个）的值，方便立刻看到
                Recommender.GameRec first = dlg.Selected[0];
                foreach (Recommender.GameRec r in dlg.Selected)
                    if (scope.Contains(r.Game.ToLowerInvariant())) { first = r; break; }
                _numPl1.Value = Math.Max(_numPl1.Minimum, Math.Min(_numPl1.Maximum, first.Pl1));
                _numPl2.Value = Math.Max(_numPl2.Minimum, Math.Min(_numPl2.Maximum, first.Pl2));

                // 立刻落盘（按游戏的值写在 game_pl 行里）
                CpuPower.Save(_chkEnable.Checked, (int)_numPl1.Value, (int)_numPl2.Value,
                              (int)_numIdle1.Value, (int)_numIdle2.Value, _txtGames.Text.Trim());

                _appliedSummary = sb.ToString().Trim();
                _lblBackend.Text = I18n.L("已写入并启用推荐值，点「确定」保存", "Recommendations applied and enabled - press OK to save");
            }
        }
        catch (Exception ex)
        {
            UiBox.Show(this, ex.Message, I18n.L("推荐值", "Recommendation"));
        }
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
        catch (Exception ex) { UiBox.Show(this, I18n.L("扫描游戏失败：", "Scan failed: ") + ex.Message, I18n.L("选择游戏", "Pick games")); }
    }

    private void OnGetThrottleStop(object sender, EventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start("https://www.techpowerup.com/download/techpowerup-throttlestop/");
        }
        catch (Exception ex)
        {
            UiBox.Show(this, I18n.L("打不开浏览器：", "Could not open browser: ") + ex.Message, "ThrottleStop");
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
