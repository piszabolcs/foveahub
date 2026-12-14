using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace FoveaHub.UI;

/// <summary>Minimal line chart: one series of (x, y) points, a few y gridlines, x labels in m:ss, min/avg/max on hover-free legend.</summary>
public sealed class LineChart : FrameworkElement
{
    private (double X, double Y)[] _points = [];
    private string _unit = "";
    private bool _yFromZero = true;
    private double? _fixedMax;

    public Brush LineBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0x22, 0xD3, 0xEE));

    public void SetData((double X, double Y)[] points, string unit, bool yFromZero = true, double? fixedMax = null)
    {
        _points = points;
        _unit = unit;
        _yFromZero = yFromZero;
        _fixedMax = fixedMax;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth; var h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        const double left = 52, bottom = 22, top = 22, right = 10;
        var plot = new Rect(left, top, Math.Max(10, w - left - right), Math.Max(10, h - top - bottom));
        var grid = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
        var text = new SolidColorBrush(Color.FromRgb(0x8B, 0x97, 0xA6));
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var tf = new Typeface("Segoe UI");

        FormattedText T(string s) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 11, text, dpi);

        if (_points.Length < 2)
        {
            var ft = T(Infrastructure.Loc.T("chart.nodata"));
            dc.DrawText(ft, new Point(plot.Left + (plot.Width - ft.Width) / 2, plot.Top + (plot.Height - ft.Height) / 2));
            return;
        }

        double minX = _points[0].X, maxX = _points[^1].X;
        double minY = double.MaxValue, maxY = double.MinValue;
        foreach (var p in _points) { if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y; }
        if (_yFromZero) minY = 0;
        if (_fixedMax is { } fm) maxY = Math.Min(maxY, fm);
        var niceMax = NiceCeiling(maxY <= minY ? minY + 1 : maxY);
        if (maxX <= minX) maxX = minX + 1;

        // y gridlines
        for (int i = 0; i <= 4; i++)
        {
            var v = minY + (niceMax - minY) * i / 4;
            var y = plot.Bottom - (v - minY) / (niceMax - minY) * plot.Height;
            dc.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            var ft = T(v.ToString(niceMax < 10 ? "0.0" : "0", CultureInfo.InvariantCulture));
            dc.DrawText(ft, new Point(plot.Left - ft.Width - 6, y - ft.Height / 2));
        }
        var unit = T(_unit);
        dc.DrawText(unit, new Point(plot.Left - unit.Width - 6, 0)); // above the top gridline label

        // x labels
        for (int i = 0; i <= 5; i++)
        {
            var v = minX + (maxX - minX) * i / 5;
            var x = plot.Left + plot.Width * i / 5;
            var ts = TimeSpan.FromSeconds(v);
            var ft = T(ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"m\:ss"));
            dc.DrawText(ft, new Point(Math.Clamp(x - ft.Width / 2, plot.Left, plot.Right - ft.Width), plot.Bottom + 4));
        }

        // series: downsample to ~2 points per pixel column (min and max) so spikes survive
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            int cols = Math.Max(1, (int)plot.Width);
            int idx = 0;
            bool started = false;
            for (int c = 0; c < cols && idx < _points.Length; c++)
            {
                double colEnd = minX + (maxX - minX) * (c + 1) / cols;
                double lo = double.MaxValue, hi = double.MinValue;
                int n = 0;
                while (idx < _points.Length && (_points[idx].X <= colEnd || c == cols - 1))
                {
                    var yv = _points[idx].Y;
                    if (yv < lo) lo = yv;
                    if (yv > hi) hi = yv;
                    idx++; n++;
                }
                if (n == 0) continue;
                double x = plot.Left + c + 0.5;
                Point P(double yv) => new(x, plot.Bottom - Math.Clamp((yv - minY) / (niceMax - minY), 0, 1) * plot.Height);
                if (!started) { ctx.BeginFigure(P(lo), false, false); started = true; }
                else ctx.LineTo(P(lo), true, true);
                if (hi != lo) ctx.LineTo(P(hi), true, true);
            }
        }
        geo.Freeze();
        dc.PushClip(new RectangleGeometry(plot));
        dc.DrawGeometry(null, new Pen(LineBrush, 1.2) { LineJoin = PenLineJoin.Round }, geo);
        dc.Pop();
    }

    private static double NiceCeiling(double v)
    {
        var mag = Math.Pow(10, Math.Floor(Math.Log10(v)));
        foreach (var step in new[] { 1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 })
            if (step * mag >= v) return step * mag;
        return 10 * mag;
    }
}
