using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GameOverlay.Detection;
using GameOverlay.Settings;

namespace GameOverlay.Overlay;

/// <summary>
/// Draws the overlay: outlined text without background, one row per group (or everything in one line),
/// values right-aligned in fixed-width cells so the numbers never make the layout jump, and an optional
/// frametime graph. Used by the overlay window and by the live preview in the settings window.
/// </summary>
public sealed class OverlayView : FrameworkElement
{
    private OverlayModel? _model;
    private AppSettings? _settings;

    private readonly Dictionary<string, double> _widthCache = [];
    private string _cacheKey = "";
    private Typeface _typeface = new("Segoe UI");
    private double _emSize = 16;
    private double _pixelsPerDip = 1;

    private List<Row> _rows = [];
    private Size _size;

    private sealed record Cell(string Label, string Value, double ValueWidth, Brush? Color);
    private sealed record Row(string Title, List<Cell> Cells, bool IsGraph, bool IsNotice = false);

    public bool IsEmpty => _rows.Count == 0;

    public void SetModel(OverlayModel model, AppSettings settings)
    {
        _model = model;
        _settings = settings;
        _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        PrepareFont(settings.Appearance);
        _rows = BuildRows(model, settings);
        Opacity = Math.Clamp(model.State == OverlayState.Active ? settings.Appearance.ActiveOpacity : settings.Appearance.IdleOpacity, 0.05, 1);
        var newSize = ComputeSize();
        if (newSize != _size)
        {
            _size = newSize;
            InvalidateMeasure();
        }
        InvalidateVisual();
    }

    private void PrepareFont(AppearanceSettings a)
    {
        var key = $"{a.FontFamily}|{a.FontWeight}|{a.FontSizePt}|{_pixelsPerDip}";
        if (key == _cacheKey) return;
        _cacheKey = key;
        _widthCache.Clear();
        FontWeight weight;
        try { weight = (FontWeight)new FontWeightConverter().ConvertFromInvariantString(a.FontWeight)!; }
        catch { weight = FontWeights.SemiBold; }
        _typeface = new Typeface(new FontFamily(a.FontFamily), FontStyles.Normal, weight, FontStretches.Normal);
        _emSize = Math.Clamp(a.FontSizePt, 6, 96) * 96.0 / 72.0;
    }

    private List<Row> BuildRows(OverlayModel m, AppSettings s)
    {
        var rows = new List<Row>();
        bool active = m.State == OverlayState.Active;

        foreach (var g in s.Groups)
        {
            if (g.Id == "graph")
            {
                if (active && g.Fields.Any(f => f.Id == F.Graph && f.Enabled)) rows.Add(new Row("", [], IsGraph: true));
                continue;
            }

            if (g.Id == "fps" && active && m.FpsNotice is not null)
            {
                rows.Add(new Row(g.Title, [new Cell("", m.FpsNotice, Width(m.FpsNotice), null)], false, IsNotice: true));
                continue;
            }

            var cells = new List<Cell>();
            foreach (var f in g.Fields)
            {
                if (!f.Enabled) continue;
                var info = FieldCatalog.Get(f.Id);
                if (info is null) continue;
                if (info.NeedsGame && !active) continue;
                if (!m.Values.TryGetValue(f.Id, out var value)) continue;
                var w = Math.Max(Width(value), info.Template.Length > 0 ? Width(info.Template) : 0);
                cells.Add(new Cell(f.Label ?? "", value, w, ParseBrush(f.Color)));
            }
            if (cells.Count > 0) rows.Add(new Row(g.Title ?? "", cells, false));
        }
        return rows;
    }

    // Layout metrics, all in DIPs.
    private double Pad => (_settings?.Appearance.OutlineWidthPx ?? 1.5) + 2;
    private double LineHeight => _emSize * 1.22;
    private double CellGap => _emSize * 0.6;
    private double GroupGap => _emSize * 1.2;
    private double LabelGap => _emSize * 0.25;

    private double TitleColumn()
    {
        double w = 0;
        foreach (var r in _rows) if (!r.IsGraph && r.Title.Length > 0) w = Math.Max(w, Width(r.Title));
        return w;
    }

    private double CellsWidth(Row r)
    {
        double w = 0;
        foreach (var c in r.Cells)
        {
            if (w > 0) w += CellGap;
            if (c.Label.Length > 0) w += Width(c.Label) + LabelGap;
            w += c.ValueWidth;
        }
        return w;
    }

    private Size ComputeSize()
    {
        if (_settings is null || _rows.Count == 0) return new Size(0, 0);
        var a = _settings.Appearance;
        double titleCol = TitleColumn();
        double width = 0, height = 0;

        var textRows = _rows.Where(r => !r.IsGraph).ToList();
        if (a.Layout == OverlayLayout.SingleLine && textRows.Count > 0)
        {
            double w = 0;
            foreach (var r in textRows)
            {
                if (w > 0) w += GroupGap;
                if (r.Title.Length > 0) w += Width(r.Title) + CellGap;
                w += CellsWidth(r);
            }
            width = w;
            height = LineHeight;
        }
        else
        {
            foreach (var r in textRows)
            {
                width = Math.Max(width, (titleCol > 0 ? titleCol + CellGap : 0) + CellsWidth(r));
                height += LineHeight;
            }
        }

        if (_rows.Any(r => r.IsGraph))
        {
            if (height > 0) height += _emSize * 0.3;
            height += a.GraphHeightPx;
            width = Math.Max(width, a.GraphWidthPx);
        }
        return new Size(Math.Ceiling(width + 2 * Pad), Math.Ceiling(height + 2 * Pad));
    }

    protected override Size MeasureOverride(Size availableSize) => _size;

    protected override void OnRender(DrawingContext dc)
    {
        if (_settings is null || _model is null || _rows.Count == 0) return;
        var a = _settings.Appearance;
        bool active = _model.State == OverlayState.Active;
        var baseBrush = ParseBrush(active ? a.ActiveColor : a.IdleColor) ?? Brushes.White;
        var outline = a.OutlineWidthPx > 0
            ? new Pen(ParseBrush(a.OutlineColor) ?? Brushes.Black, a.OutlineWidthPx * 2) { LineJoin = PenLineJoin.Round }
            : null;
        outline?.Freeze();

        double x0 = Pad, y = Pad;
        double titleCol = TitleColumn();
        var textRows = _rows.Where(r => !r.IsGraph).ToList();

        if (a.Layout == OverlayLayout.SingleLine && textRows.Count > 0)
        {
            double x = x0;
            foreach (var r in textRows)
            {
                if (x > x0) x += GroupGap;
                if (r.Title.Length > 0)
                {
                    DrawText(dc, r.Title, x, y, Dim(baseBrush, a.LabelOpacity), outline);
                    x += Width(r.Title) + CellGap;
                }
                x = DrawCells(dc, r, x, y, baseBrush, a, outline);
            }
            y += LineHeight;
        }
        else
        {
            foreach (var r in textRows)
            {
                double x = x0;
                if (titleCol > 0)
                {
                    if (r.Title.Length > 0) DrawText(dc, r.Title, x, y, Dim(baseBrush, a.LabelOpacity), outline);
                    x += titleCol + CellGap;
                }
                DrawCells(dc, r, x, y, baseBrush, a, outline);
                y += LineHeight;
            }
        }

        if (_rows.Any(r => r.IsGraph))
        {
            if (y > Pad) y += _emSize * 0.3;
            DrawGraph(dc, new Rect(x0, y, a.GraphWidthPx, a.GraphHeightPx), baseBrush, a);
        }
    }

    private double DrawCells(DrawingContext dc, Row r, double x, double y, Brush baseBrush, AppearanceSettings a, Pen? outline)
    {
        bool first = true;
        foreach (var c in r.Cells)
        {
            if (!first) x += CellGap;
            first = false;
            var brush = c.Color ?? baseBrush;
            if (c.Label.Length > 0)
            {
                DrawText(dc, c.Label, x, y, Dim(brush, a.LabelOpacity), outline);
                x += Width(c.Label) + LabelGap;
            }
            // right-align the value in its fixed cell (left-align text like the game name or a notice)
            var vw = Width(c.Value);
            bool numeric = c.Value.Length > 0 && (char.IsDigit(c.Value[0]) || c.Value == OverlayModelBuilder.Missing);
            DrawText(dc, c.Value, numeric ? x + c.ValueWidth - vw : x, y, brush, outline);
            x += c.ValueWidth;
        }
        return x;
    }

    private void DrawText(DrawingContext dc, string text, double x, double y, Brush brush, Pen? outline)
    {
        var ft = Format(text, brush);
        var geo = ft.BuildGeometry(new Point(x, y + (LineHeight - ft.Height) / 2));
        if (outline is not null) dc.DrawGeometry(null, outline, geo); // outline first, so it never eats into the glyph
        dc.DrawGeometry(brush, null, geo);
    }

    private void DrawGraph(DrawingContext dc, Rect r, Brush brush, AppearanceSettings a)
    {
        var ft = _model?.Frametimes ?? [];
        var outlineBrush = ParseBrush(a.OutlineColor) ?? Brushes.Black;

        // baseline
        var basePen = new Pen(Dim(brush, a.LabelOpacity * 0.6), 1);
        dc.DrawLine(basePen, new Point(r.Left, r.Bottom), new Point(r.Right, r.Bottom));
        if (ft.Length < 2) return;

        double total = 0, max = 0, sum = 0;
        foreach (var v in ft) { total += v; sum += v; if (v > max) max = v; }
        double avg = sum / ft.Length;
        double top = Math.Max(max * 1.1, avg * 2);  // stable scale: spikes stand out, steady frames sit in the lower half

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            double t = 0;
            bool started = false;
            foreach (var v in ft)
            {
                t += v;
                var p = new Point(r.Left + t / total * r.Width, r.Bottom - Math.Min(v / top, 1) * r.Height);
                if (!started) { ctx.BeginFigure(p, false, false); started = true; }
                else ctx.LineTo(p, true, false);
            }
        }
        geo.Freeze();
        if (a.OutlineWidthPx > 0) dc.DrawGeometry(null, new Pen(outlineBrush, 1.5 + a.OutlineWidthPx * 2) { LineJoin = PenLineJoin.Round }, geo);
        dc.DrawGeometry(null, new Pen(brush, 1.5) { LineJoin = PenLineJoin.Round }, geo);
    }

    private FormattedText Format(string text, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, _emSize, brush, _pixelsPerDip);

    private double Width(string text)
    {
        if (text.Length == 0) return 0;
        if (_widthCache.TryGetValue(text, out var w)) return w;
        w = Format(text, Brushes.White).WidthIncludingTrailingWhitespace;
        if (_widthCache.Count > 2000) _widthCache.Clear();
        _widthCache[text] = w;
        return w;
    }

    private static Brush Dim(Brush b, double opacity)
    {
        if (b is not SolidColorBrush s || opacity >= 1) return b;
        var c = s.Color;
        var d = new SolidColorBrush(Color.FromArgb((byte)(c.A * Math.Clamp(opacity, 0, 1)), c.R, c.G, c.B));
        d.Freeze();
        return d;
    }

    private static readonly Dictionary<string, SolidColorBrush?> BrushCache = [];

    public static SolidColorBrush? ParseBrush(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        if (BrushCache.TryGetValue(hex, out var cached)) return cached;
        SolidColorBrush? b = null;
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            b = new SolidColorBrush(c);
            b.Freeze();
        }
        catch { /* invalid colour: fall back to the state colour */ }
        BrushCache[hex] = b;
        return b;
    }
}
