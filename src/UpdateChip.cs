using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// 右上角的"有新版本"小圆角标签：比裸文字更像一个控件，不抢标题的视觉。
public sealed class UpdateChip : Control
{
    private readonly float _s;
    private bool _hover;

    private static readonly Color CBg = Color.FromArgb(54, 46, 28);
    private static readonly Color CBgHover = Color.FromArgb(74, 62, 34);
    private static readonly Color CBorder = Color.FromArgb(118, 94, 44);
    private static readonly Color CBorderHover = Color.FromArgb(176, 140, 62);
    private static readonly Color CText = Color.FromArgb(232, 176, 74);
    private static readonly Color CTextHover = Color.FromArgb(250, 205, 125);

    public UpdateChip(float scale)
    {
        _s = Math.Max(1f, scale);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = new Font("Microsoft YaHei UI", 8.5f);
        Height = S(24);
        Visible = false;
    }

    private int S(float v) { return (int)Math.Round(v * _s); }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true; Invalidate(); base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false; Invalidate(); base.OnMouseLeave(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        try
        {
            int w = TextRenderer.MeasureText(Text, Font).Width + S(26);
            Width = Math.Max(S(96), w);
        }
        catch { }
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            int r = Math.Max(4, Height / 2 - 1);
            using (var path = Round(rect, r))
            {
                using (var b = new SolidBrush(_hover ? CBgHover : CBg)) e.Graphics.FillPath(b, path);
                using (var p = new Pen(_hover ? CBorderHover : CBorder, 1f)) e.Graphics.DrawPath(p, path);
            }
            // 左侧小圆点
            int dot = S(5);
            using (var b = new SolidBrush(_hover ? CTextHover : CText))
                e.Graphics.FillEllipse(b, S(9), (Height - dot) / 2, dot, dot);

            var textRect = new Rectangle(S(18), 0, Width - S(24), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, textRect,
                _hover ? CTextHover : CText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
        catch { }
    }

    private static GraphicsPath Round(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
