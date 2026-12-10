using System;
using System.Drawing;
using System.Windows.Forms;

// v8 的自绘页签：实时监控 / 调参实验。
// 不用系统 TabControl（默认样式和深色主题冲突），两个标签 + 底部指示线即可。
public sealed class TabHeader : Panel
{
    private readonly string[] _names;
    private readonly Label[] _labels;
    private int _index;
    private float _dpi = 1f;

    public event Action<int> Selected;

    public TabHeader(string[] names, float dpi)
    {
        _names = names;
        _dpi = dpi < 1f ? 1f : dpi;
        BackColor = Color.Transparent;
        Height = S(26);

        _labels = new Label[names.Length];
        int x = 0;
        for (int i = 0; i < names.Length; i++)
        {
            var l = new Label();
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.Text = names[i];
            l.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            l.ForeColor = Color.FromArgb(139, 139, 156);
            l.BackColor = Color.Transparent;
            l.Bounds = new Rectangle(x, 0, S(76), S(24));
            int idx = i;
            l.Click += (a, b) => SetIndex(idx);
            Controls.Add(l);
            _labels[i] = l;
            x += S(80);
        }
        Width = x;
    }

    private int S(float v) { return (int)Math.Round(v * _dpi); }

    public int Index { get { return _index; } }

    public void SetIndex(int i)
    {
        if (i < 0 || i >= _names.Length) return;
        _index = i;
        for (int k = 0; k < _labels.Length; k++)
        {
            bool on = k == i;
            _labels[k].ForeColor = on ? Color.FromArgb(86, 214, 178) : Color.FromArgb(139, 139, 156);
            _labels[k].Font = new Font("Microsoft YaHei UI", 9.5f, on ? FontStyle.Bold : FontStyle.Regular);
        }
        Invalidate();
        if (Selected != null) Selected(i);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        try
        {
            using (var pen = new Pen(Color.FromArgb(86, 214, 178), Math.Max(1, S(1))))
            {
                int x = _index * S(80);
                e.Graphics.DrawLine(pen, x + S(12), Height - S(1), x + S(64), Height - S(1));
            }
        }
        catch { }
    }
}
