using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace BankManagement.UI.Components;

/// <summary>GDI+ ile çizilen basit sütun grafik (harici grafik kütüphanesi gerektirmez).</summary>
public sealed class BarChart : Control
{
    private readonly ToolTip _toolTip = new();
    private IReadOnlyList<(string Label, decimal Value)> _data = Array.Empty<(string, decimal)>();
    private RectangleF[] _bars = Array.Empty<RectangleF>();
    private int _hovered = -1;

    public BarChart()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 8.5f);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = string.Empty;

    public void SetData(IEnumerable<(string Label, decimal Value)> data)
    {
        _data = data.ToList();
        _hovered = -1;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using var textBrush = new SolidBrush(Color.FromArgb(70, 70, 70));
        using var titleFont = new Font("Segoe UI Semibold", 10f);
        g.DrawString(Title, titleFont, textBrush, 10, 8);

        if (_data.Count == 0)
        {
            TextRenderer.DrawText(g, "Gösterilecek veri yok", Font, ClientRectangle, Theme.Muted,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var plot = new Rectangle(90, 40, Width - 110, Height - 80);
        if (plot.Width <= 20 || plot.Height <= 20) return;

        var max = _data.Max(d => d.Value);
        if (max <= 0) max = 1;

        using var gridPen = new Pen(Color.FromArgb(232, 234, 238));
        using var axisPen = new Pen(Color.FromArgb(160, 160, 160));
        var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        var center = new StringFormat { Alignment = StringAlignment.Center };

        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Bottom - plot.Height * i / 4f;
            g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
            g.DrawString((max * i / 4).ToString("N0"), Font, textBrush, new RectangleF(0, y - 10, plot.Left - 6, 20), right);
        }

        var slot = plot.Width / (float)_data.Count;
        var barWidth = Math.Max(2f, slot * 0.65f);
        var labelStep = Math.Max(1, (int)Math.Ceiling(_data.Count * 48f / plot.Width));
        _bars = new RectangleF[_data.Count];

        for (var i = 0; i < _data.Count; i++)
        {
            var (label, value) = _data[i];
            var height = (float)(value / max) * plot.Height;
            var x = plot.Left + i * slot + (slot - barWidth) / 2;
            var bar = new RectangleF(x, plot.Bottom - height, barWidth, height);
            _bars[i] = new RectangleF(x, plot.Top, barWidth, plot.Height);

            using var brush = new SolidBrush(i == _hovered ? Theme.Warning : Theme.Primary);
            g.FillRectangle(brush, bar);

            if (i % labelStep == 0)
                g.DrawString(label, Font, textBrush, new RectangleF(plot.Left + i * slot - 20, plot.Bottom + 6, slot + 40, 20), center);
        }

        g.DrawLine(axisPen, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
        g.DrawLine(axisPen, plot.Left, plot.Top, plot.Left, plot.Bottom);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = Array.FindIndex(_bars, b => b.Contains(e.Location));
        if (index == _hovered) return;

        _hovered = index;
        Invalidate();
        if (index >= 0 && index < _data.Count)
            _toolTip.SetToolTip(this, $"{_data[index].Label}: {_data[index].Value:N2} TL");
        else
            _toolTip.SetToolTip(this, null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _toolTip.Dispose();
        base.Dispose(disposing);
    }
}
