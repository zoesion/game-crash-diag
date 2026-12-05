using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// 本机游戏选择器：搜索 + 勾选，扫描 Steam/Epic 库与检测记录。
public sealed class GamePickerForm : Form
{
    private static readonly Color CBg = Color.FromArgb(28, 28, 34);
    private static readonly Color CText = Color.FromArgb(228, 228, 236);
    private static readonly Color CDim = Color.FromArgb(152, 152, 166);
    private static readonly Color CAccent = Color.FromArgb(86, 214, 178);

    private readonly float _s;
    private readonly TextBox _txtSearch;
    private readonly CheckedListBox _list;
    private readonly Label _lblCount;
    private List<GameEntry> _all = new List<GameEntry>();
    private readonly HashSet<string> _checked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public List<string> SelectedKeys { get; private set; }

    private int S(float v) { return (int)Math.Round(v * _s); }

    public GamePickerForm(IEnumerable<string> currentKeys)
    {
        if (currentKeys != null)
            foreach (string k in currentKeys)
                if (!string.IsNullOrEmpty(k)) _checked.Add(k.Trim().ToLowerInvariant());

        float dpi = 96f;
        try { using (Graphics g = CreateGraphics()) dpi = g.DpiX; } catch { }
        _s = Math.Max(1f, dpi / 96f);

        AutoScaleMode = AutoScaleMode.None;
        Text = "选择要降低频率的游戏";
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = CBg;
        ForeColor = CText;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(S(520), S(600));
        AllowDrop = true;
        DragEnter += HandleDragEnter;
        DragDrop += HandleDragDrop;

        var lblDrop = new Label();
        lblDrop.Text = "把游戏的快捷方式 / exe / Steam 链接（.url）拖到这里 → 自动识别并勾选";
        lblDrop.ForeColor = CAccent;
        lblDrop.AutoSize = true;
        lblDrop.Location = new Point(S(16), S(14));
        Controls.Add(lblDrop);

        var lblTop = new Label();
        lblTop.Text = "扫描本机已安装的游戏（Steam / Epic / 检测记录），勾选需要限制频率的：";
        lblTop.ForeColor = CDim;
        lblTop.AutoSize = true;
        lblTop.Location = new Point(S(16), S(40));
        Controls.Add(lblTop);

        _txtSearch = new TextBox();
        _txtSearch.Location = new Point(S(16), S(66));
        _txtSearch.Size = new Size(ClientSize.Width - S(32), S(26));
        _txtSearch.BackColor = Color.FromArgb(38, 38, 46);
        _txtSearch.ForeColor = CText;
        _txtSearch.BorderStyle = BorderStyle.FixedSingle;
        _txtSearch.TextChanged += (s, e) => Fill();
        Controls.Add(_txtSearch);

        _list = new CheckedListBox();
        _list.Location = new Point(S(16), S(102));
        _list.Size = new Size(ClientSize.Width - S(32), ClientSize.Height - S(190));
        _list.BackColor = Color.FromArgb(38, 38, 46);
        _list.ForeColor = CText;
        _list.BorderStyle = BorderStyle.FixedSingle;
        _list.CheckOnClick = true;
        _list.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
        _list.ItemCheck += OnItemCheck;
        Controls.Add(_list);

        _lblCount = new Label();
        _lblCount.ForeColor = CDim;
        _lblCount.AutoSize = true;
        _lblCount.Location = new Point(S(16), ClientSize.Height - S(70));
        _lblCount.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        Controls.Add(_lblCount);

        var btnClear = new Button();
        btnClear.Text = "全不选";
        btnClear.Size = new Size(S(70), S(28));
        btnClear.Location = new Point(S(16), ClientSize.Height - S(40));
        btnClear.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        btnClear.FlatStyle = FlatStyle.Flat;
        btnClear.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnClear.ForeColor = CText;
        btnClear.Click += (s, e) => { _checked.Clear(); Fill(); };
        Controls.Add(btnClear);

        var btnOk = new Button();
        btnOk.Text = "确定";
        btnOk.Size = new Size(S(82), S(28));
        btnOk.Location = new Point(ClientSize.Width - S(16) - S(82) - S(10) - S(82), ClientSize.Height - S(40));
        btnOk.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        btnOk.FlatStyle = FlatStyle.Flat;
        btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText;
        btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = "取消";
        btnCancel.Size = new Size(S(82), S(28));
        btnCancel.Location = new Point(ClientSize.Width - S(16) - S(82), ClientSize.Height - S(40));
        btnCancel.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        btnCancel.FlatStyle = FlatStyle.Flat;
        btnCancel.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnCancel.ForeColor = CText;
        btnCancel.DialogResult = DialogResult.Cancel;
        Controls.Add(btnCancel);

        AcceptButton = btnOk;
        CancelButton = btnCancel;
        SelectedKeys = new List<string>();
        KeyPreview = true;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

        Load += (s, e) => { ScanNow(); };
    }

    private void HandleDragEnter(object sender, DragEventArgs e)
    {
        try
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        }
        catch { }
    }

    private void HandleDragDrop(object sender, DragEventArgs e)
    {
        try
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            string lastError = null;
            int added = 0;
            foreach (string f in files)
            {
                var res = ShortcutResolver.Resolve(f);
                if (!res.Ok) { lastError = res.Error; continue; }
                GameEntry en = res.Entry;
                bool exists = false;
                foreach (GameEntry x in _all) if (string.Equals(x.Key, en.Key, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                if (!exists) _all.Insert(0, en);
                _checked.Add(en.Key);
                added++;
            }
            Fill();
            if (added == 0 && lastError != null)
                MessageBox.Show(this, "没能识别：\\r\\n" + lastError, "拖入游戏");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "拖入失败：" + ex.Message, "拖入游戏");
        }
    }

    private void ScanNow()
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            _all = GameScanner.Scan();
            Cursor = Cursors.Default;
        }
        catch { _all = new List<GameEntry>(); }
        Fill();
    }

    private void Fill()
    {
        try
        {
            string q = _txtSearch.Text.Trim();
            // 已勾选的排最前，其余按显示名
            var ordered = new List<GameEntry>(_all);
            ordered.Sort(delegate (GameEntry a, GameEntry b)
            {
                bool ca = _checked.Contains(a.Key), cb = _checked.Contains(b.Key);
                if (ca != cb) return ca ? -1 : 1;
                return string.Compare(a.Display, b.Display, StringComparison.CurrentCultureIgnoreCase);
            });
            // 勾选了但列表里没有的（例如拖入后又被过滤），补在最后
            foreach (string k in _checked)
            {
                bool found = false;
                foreach (GameEntry e2 in ordered) if (string.Equals(e2.Key, k, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                if (!found)
                {
                    var extra = new GameEntry();
                    extra.Key = k;
                    extra.Display = GameCatalog.Label(k, true);
                    extra.Source = "手动";
                    ordered.Insert(0, extra);
                }
            }
            _list.BeginUpdate();
            _list.Items.Clear();
            int shown = 0;
            foreach (GameEntry e in ordered)
            {
                string label = e.Display + "（" + e.Key + "）";
                if (q.Length > 0 && label.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                string src = string.IsNullOrEmpty(e.Source) ? "" : "  · " + e.Source;
                int idx = _list.Items.Add(label + src);
                _list.SetItemChecked(idx, _checked.Contains(e.Key));
                shown++;
            }
            _list.EndUpdate();
            _lblCount.Text = "共 " + shown + " 个，已勾选 " + _checked.Count + " 个";
        }
        catch { }
    }

    private void OnItemCheck(object sender, ItemCheckEventArgs e)
    {
        try
        {
            // 用文字回查 key（items 里是 "显示名（key）  · 来源"）
            string text = _list.Items[e.Index] as string;
            if (string.IsNullOrEmpty(text)) return;
            int open = text.IndexOf('（');
            int close = text.IndexOf('）');
            if (open < 0 || close <= open) return;
            string key = text.Substring(open + 1, close - open - 1).Trim().ToLowerInvariant();
            if (e.NewValue == CheckState.Checked) _checked.Add(key);
            else _checked.Remove(key);
            _lblCount.Text = "已勾选 " + _checked.Count + " 个";
        }
        catch { }
    }

    private void OnOk(object sender, EventArgs e)
    {
        SelectedKeys = new List<string>(_checked);
        SelectedKeys.Sort(StringComparer.OrdinalIgnoreCase);
        DialogResult = DialogResult.OK;
        Close();
    }
}
