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
    private readonly Button _btnHelp;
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
        Text = I18n.L("选择要降低频率的游戏", "Pick the games to cap");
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
        lblDrop.Text = I18n.L("把游戏的快捷方式 / exe / Steam 链接（.url）拖到这里 → 自动识别并勾选", "Drop a shortcut / exe / Steam .url here - it is detected and ticked automatically");
        lblDrop.ForeColor = CAccent;
        lblDrop.AutoSize = true;
        lblDrop.Location = new Point(S(16), S(14));
        Controls.Add(lblDrop);

        _btnHelp = new Button();
        _btnHelp.Text = I18n.L("怎么用？", "How to use");
        _btnHelp.Size = new Size(S(76), S(24));
        _btnHelp.Location = new Point(S(16) + S(70) + S(10), ClientSize.Height - S(40));
        _btnHelp.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        _btnHelp.FlatStyle = FlatStyle.Flat;
        _btnHelp.FlatAppearance.BorderColor = CDim;
        _btnHelp.ForeColor = CText;
        _btnHelp.Click += OnHelp;
        Controls.Add(_btnHelp);

        var lblTop = new Label();
        lblTop.Text = I18n.L("扫描本机已安装的游戏（Steam / Epic / 检测记录），勾选需要限制频率的：", "Games found on this PC (Steam / Epic / history) - tick the ones to cap:");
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
        btnClear.Text = I18n.L("全不选", "Clear all");
        btnClear.Size = new Size(S(70), S(28));
        btnClear.Location = new Point(S(16), ClientSize.Height - S(40));
        btnClear.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
        btnClear.FlatStyle = FlatStyle.Flat;
        btnClear.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 104);
        btnClear.ForeColor = CText;
        btnClear.Click += (s, e) => { _checked.Clear(); Fill(); };
        Controls.Add(btnClear);

        var btnOk = new Button();
        btnOk.Text = I18n.L("确定", "OK");
        btnOk.Size = new Size(S(82), S(28));
        btnOk.Location = new Point(ClientSize.Width - S(16) - S(82) - S(10) - S(82), ClientSize.Height - S(40));
        btnOk.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        btnOk.FlatStyle = FlatStyle.Flat;
        btnOk.FlatAppearance.BorderColor = CAccent;
        btnOk.ForeColor = CText;
        btnOk.Click += OnOk;
        Controls.Add(btnOk);

        var btnCancel = new Button();
        btnCancel.Text = I18n.L("取消", "Cancel");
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
                MessageBox.Show(this, I18n.L("没能识别：", "Not recognised: ") + lastError, I18n.L("拖入游戏", "Drop game"));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, I18n.L("拖入失败：", "Drop failed: ") + ex.Message, I18n.L("拖入游戏", "Drop game"));
        }
    }

    private void OnHelp(object sender, EventArgs e)
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(I18n.L("这个列表是干什么的", "What this list is for"));
            sb.AppendLine(I18n.L("  勾选的游戏在启动时会自动给显卡频率上硬上限（默认 1700MHz），", "  Ticked games get a hard clock cap when they start (1700 MHz by default),"));
            sb.AppendLine(I18n.L("  退出游戏时自动解除；不勾的游戏完全不受影响。", "  lifted automatically when the game exits; unticked games are unaffected."));
            sb.AppendLine();
            sb.AppendLine(I18n.L("怎么添加游戏（三种方式）", "How to add games (three ways)"));
            sb.AppendLine(I18n.L("  1. 直接勾选：列表来自本机已安装的 Steam / Epic 游戏，", "  1. Just tick: the list comes from Steam / Epic games installed on this PC,"));
            sb.AppendLine(I18n.L("     以及以前被检测到过的游戏，勾上即可。", "     plus games detected before - tick one and you are done."));
            sb.AppendLine(I18n.L("  2. 拖快捷方式：把桌面上的游戏快捷方式（.lnk）、游戏 exe、", "  2. Drag a shortcut: drag a desktop game shortcut (.lnk), a game exe,"));
            sb.AppendLine(I18n.L("     或 Steam 链接文件（.url）拖进这个窗口，自动识别并勾选。", "     or a Steam .url file into this window to detect and tick it."));
            sb.AppendLine(I18n.L("  3. 手动填进程名：回到“显卡控制”窗口，在“只对这些游戏生效”", "  3. Type a process name: back in “GPU Control”, under “Only applies to these games”"));
            sb.AppendLine(I18n.L("     输入框里写进程名（支持 bf* 通配符，用逗号或竖线分隔）。", "     write the process name (bf* wildcards work; separate with commas or pipes)."));
            sb.AppendLine();
            sb.AppendLine(I18n.L("不确定进程名怎么办", "Not sure of the process name?"));
            sb.AppendLine(I18n.L("  · 先开游戏，任务管理器 → 详细信息 → 找到游戏那一行，", "  · Start the game, Task Manager → Details → find the game's row;"));
            sb.AppendLine(I18n.L("    名称去掉 .exe 就是进程名", "    drop .exe from the name and that is the process name"));
            sb.AppendLine(I18n.L("  · Unreal 引擎的游戏通常叫 xxx-Win64-Shipping", "  · Unreal Engine games are usually named xxx-Win64-Shipping"));
            sb.AppendLine(I18n.L("  · 拿不准时优先选标注“已检测”的条目（本机真实抓到过的名字）", "  · When unsure, prefer entries marked “detected” (names really seen on this PC)"));
            sb.AppendLine();
            sb.AppendLine(I18n.L("怎么确认真的生效", "How to confirm it is working"));
            sb.AppendLine(I18n.L("  · 托盘菜单 → 性能与游戏：应显示“显卡控制：助手在线 · 上限 1700MHz", "  · Tray menu → Performance & games: it should show “GPU control: helper online · cap 1700MHz"));
            sb.AppendLine(I18n.L("    · 生效于 bf6 · 已应用”", "    · active for bf6 · applied”"));
            sb.AppendLine(I18n.L("  · 退出游戏后日志写 gpu control: queued 'rgc'（已解除）", "  · After the game exits the log writes gpu control: queued 'rgc' (released)"));
            sb.AppendLine(I18n.L("  · 网页 http://本机IP:8765/ 可看当前频率", "  · The web page http://<this PC's IP>:8765/ shows the current clock"));
            sb.AppendLine();
            sb.AppendLine(I18n.L("注意", "Notes"));
            sb.AppendLine(I18n.L("  · 启动器（Steam / EA / Epic 本身）不要勾，勾了没有意义", "  · Do not tick launchers (Steam / EA / Epic themselves) - it does nothing"));
            sb.AppendLine(I18n.L("  · 名单外的游戏默认不锁；想“除名单外都锁”，回“显卡控制”", "  · Games outside the list stay unlocked; to cap everything else, go back to “GPU Control”"));
            sb.AppendLine(I18n.L("    勾上“名单外的游戏也锁频”", "    and tick “also cap games outside the list”"));
            sb.AppendLine(I18n.L("  · 名单为空 = 所有游戏都锁", "  · Empty list = every game is capped"));
            var dlg = new TextDialog(I18n.L("游戏选择说明", "Game Selection Help"), sb.ToString(), false, null);
            dlg.ShowDialog(this);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, I18n.L("打开说明失败：", "Could not open help: ") + ex.Message, I18n.L("说明", "Help"));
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
                    extra.Source = I18n.L("手动", "manual");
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
            _lblCount.Text = I18n.L("共 " + shown + " 个，已勾选 " + _checked.Count + " 个", shown + " games, " + _checked.Count + " selected");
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
            _lblCount.Text = I18n.L("已勾选 ", "Selected ") + _checked.Count + I18n.L(" 个", "");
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
