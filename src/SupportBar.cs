using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

// 底部一条很窄的「支持开发」栏：捐赠入口 + 项目主页 + 隐藏。
// 不做第三方广告、不弹窗、不自动跳转；用户点「隐藏」后就写进 data\ui.ini，之后不再出现。
public sealed class SupportBar : Panel
{
    private const string DefaultSiteUrl = "https://github.com/zoesion/game-crash-diag";

    public SupportBar(string root, Action donate)
    {
        int s = 1;
        try { s = Math.Max(1, (int)Math.Round(DeviceDpi / 96.0)); } catch { }

        BackColor = Color.FromArgb(24, 24, 30);
        Height = 24 * s;

        // ui.ini 可选：support_url=...  support_text=...（以后换成自己的主页或广告位不用改代码）
        string siteUrl = DefaultSiteUrl;
        string customText = "";
        string action = "donate";      // donate = 弹赞赏码；url = 打开 support_url
        try
        {
            string ini = Path.Combine(root, "data", "ui.ini");
            if (File.Exists(ini))
            {
                foreach (string raw in File.ReadAllLines(ini, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("support_url=") && line.Length > 12) siteUrl = line.Substring(12).Trim();
                    if (line.StartsWith("support_text=") && line.Length > 13) customText = line.Substring(13).Trim();
                    if (line.StartsWith("support_action=") && line.Length > 15) action = line.Substring(15).Trim().ToLowerInvariant();
                }
            }
        }
        catch { }

        var lbl = new LinkLabel();
        lbl.AutoSize = true;
        lbl.ForeColor = Color.FromArgb(120, 120, 134);
        lbl.LinkColor = Color.FromArgb(120, 120, 134);
        lbl.ActiveLinkColor = Color.FromArgb(86, 214, 178);
        lbl.LinkBehavior = LinkBehavior.HoverUnderline;
        lbl.Font = new Font("Microsoft YaHei UI", 8f);
        lbl.Text = customText.Length > 0
            ? customText
            : I18n.L("您觉得 GameCrashDiag 有用吗？欢迎捐赠支持开发",
                     "Useful? A donation keeps GameCrashDiag going");
        lbl.Location = new Point(8 * s, 4 * s);
        lbl.Click += (a, b) =>
        {
            try
            {
                if (action == "url" && siteUrl != DefaultSiteUrl) Process.Start(siteUrl);
                else if (donate != null) donate();
            }
            catch { }
        };
        Controls.Add(lbl);

        int x = lbl.Right + 8 * s;
        var lnkDonate = new LinkLabel();
        lnkDonate.AutoSize = true;
        lnkDonate.Font = new Font("Microsoft YaHei UI", 8f);
        lnkDonate.LinkColor = Color.FromArgb(86, 214, 178);
        lnkDonate.ActiveLinkColor = Color.FromArgb(140, 230, 200);
        lnkDonate.LinkBehavior = LinkBehavior.HoverUnderline;
        lnkDonate.Text = I18n.L("捐赠", "Donate");
        lnkDonate.Location = new Point(x, 4 * s);
        lnkDonate.Click += (a, b) => { try { if (donate != null) donate(); } catch { } };
        Controls.Add(lnkDonate);

        var sep = new Label();
        sep.AutoSize = true;
        sep.ForeColor = Color.FromArgb(70, 70, 84);
        sep.Font = new Font("Microsoft YaHei UI", 8f);
        sep.Text = "·";
        sep.Location = new Point(lnkDonate.Right + 6 * s, 4 * s);
        Controls.Add(sep);

        var lnkSite = new LinkLabel();
        lnkSite.AutoSize = true;
        lnkSite.Font = new Font("Microsoft YaHei UI", 8f);
        lnkSite.LinkColor = Color.FromArgb(150, 150, 165);
        lnkSite.ActiveLinkColor = Color.FromArgb(200, 200, 215);
        lnkSite.LinkBehavior = LinkBehavior.HoverUnderline;
        lnkSite.Text = I18n.L("项目主页", "Project page");
        lnkSite.Location = new Point(sep.Right + 6 * s, 4 * s);
        lnkSite.Click += (a, b) => { try { Process.Start(siteUrl); } catch { } };
        Controls.Add(lnkSite);

        var lnkHide = new LinkLabel();
        lnkHide.AutoSize = true;
        lnkHide.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        lnkHide.Font = new Font("Microsoft YaHei UI", 8f);
        lnkHide.LinkColor = Color.FromArgb(90, 90, 104);
        lnkHide.ActiveLinkColor = Color.FromArgb(150, 150, 165);
        lnkHide.LinkBehavior = LinkBehavior.HoverUnderline;
        lnkHide.Text = I18n.L("隐藏", "Hide");
        lnkHide.Click += (a, b) =>
        {
            try
            {
                string ini = Path.Combine(root, "data", "ui.ini");
                Directory.CreateDirectory(Path.GetDirectoryName(ini));
                File.WriteAllText(ini, "support_bar=0" + Environment.NewLine, new UTF8Encoding(false));
                Visible = false;
            }
            catch { Visible = false; }
        };
        Controls.Add(lnkHide);
        Paint += (a, e) =>
        {
            try { using (var pen = new Pen(Color.FromArgb(48, 48, 60))) e.Graphics.DrawLine(pen, 0, 0, Width, 0); } catch { }
        };
        lnkHide.Left = Width - lnkHide.Width - 8 * s;   // 由父容器锚定后再校正一次
        Resize += (a, b) => { try { lnkHide.Left = Width - lnkHide.Width - 8 * s; } catch { } };
    }

    /// <summary>用户隐藏过就返回 null。</summary>
    public static SupportBar Create(string root, Action donate)
    {
        try
        {
            string ini = Path.Combine(root, "data", "ui.ini");
            if (File.Exists(ini))
            {
                foreach (string raw in File.ReadAllLines(ini, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("support_bar=") && line.Substring(12).Trim() == "0") return null;
                }
            }
        }
        catch { }
        return new SupportBar(root, donate);
    }
}
