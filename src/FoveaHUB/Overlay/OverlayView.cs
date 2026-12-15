using System.Globalization;
using System.Windows;
using System.Windows.Media;
using FoveaHub.Detection;
using FoveaHub.Infrastructure;
using FoveaHub.Settings;

namespace FoveaHub.Overlay;

/// <summary>
/// Draws the overlay. Two looks share one layout engine:
///  - card: a rounded dark panel with big FPS numbers, a framed frametime graph, icon rows and a footer;
///  - bare: outlined text straight on the game (no panel), as in v1.
/// Every part is a switch in AppearanceSettings. Values sit right-aligned in fixed-width cells sized to a
/// template, so the numbers never make the layout jump. Used by the overlay window and the settings preview.
/// </summary>
public sealed class OverlayView : FrameworkElement
{
    private OverlayModel? _model;
    private AppSettings? _settings;

    private readonly Dictionary<(string, double), double> _widthCache = [];
    private string _cacheKey = "";
    private Typeface _typeface = new("Segoe UI");
    private Typeface _heroTypeface = new("Segoe UI");
    private double _em = 16;
    private double _pixelsPerDip = 1;

    private List<Row> _rows = [];
    private List<Hero> _heroes = [];
    private string? _heroNotice;
    private bool _graph;
    private Size _size;

    /// <param name="Left">Left-aligned even when numeric (AI rows: one value per row, aligned under each other).</param>
    private sealed record Cell(string Label, string Value, double ValueWidth, Brush? Color, bool Left = false);
    private sealed record Row(string GroupId, string Title, List<Cell> Cells);
    private sealed record Hero(string Caption, string Number, string Unit, double NumberWidth, Brush Color);

    public bool IsEmpty => _rows.Count == 0 && _heroes.Count == 0 && _heroNotice is null && !_graph;

    public void SetModel(OverlayModel model, AppSettings settings)
    {
        settings = settings.ForState(model.State); // the AI card has its own look and fields
        _model = model;
        _settings = settings;
        _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        PrepareFont(settings.Appearance);
        Build(model, settings);
        Opacity = Math.Clamp(model.State != OverlayState.Idle ? settings.Appearance.ActiveOpacity : settings.Appearance.IdleOpacity, 0.05, 1);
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
        catch { weight = FontWeights.Normal; }
        var family = new FontFamily(a.FontFamily);
        _typeface = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
        _heroTypeface = new Typeface(family, FontStyles.Normal, weight.ToOpenTypeWeight() < 600 ? FontWeights.SemiBold : weight, FontStretches.Normal);
        _em = Math.Clamp(a.FontSizePt, 6, 96) * 96.0 / 72.0;
    }

    // ---- model → rows -------------------------------------------------------------------------------------

    private bool Card => _settings?.Appearance.ShowBackground == true;
    private bool Single => _settings?.Appearance.Layout == OverlayLayout.SingleLine;
    private bool UseHeroes => _settings is { } s && s.Appearance.HeroNumbers && !Single;

    private void Build(OverlayModel m, AppSettings s)
    {
        var a = s.Appearance;
        bool active = m.State == OverlayState.Active;
        bool ai = m.State == OverlayState.Ai;
        _rows = [];
        _heroes = [];
        _heroNotice = null;
        _graph = false;

        foreach (var g in s.Groups)
        {
            if (g.Id == "graph")
            {
                _graph = (active || ai) && g.Fields.Any(f => f.Id == F.Graph && f.Enabled);
                continue;
            }

            if (g.Id == "fps" && ai)
            {
                if (UseHeroes) BuildAiHeroes(m, a);
                continue;
            }

            if (g.Id == "ai")
            {
                // One row per field, its label as the row title: model names and process lists are long.
                if (!ai) continue;
                foreach (var f in g.Fields)
                {
                    if (!f.Enabled || !m.Values.TryGetValue(f.Id, out var value)) continue;
                    var tpl = FieldCatalog.Get(f.Id)?.Template ?? "";
                    var w = Math.Max(Width(value), tpl.Length > 0 ? Width(tpl) : 0);
                    _rows.Add(new Row(g.Id, f.Label ?? "", [new Cell("", value, w, Brush(f.Color), Left: true)]));
                }
                continue;
            }

            if (g.Id == "fps" && active && m.FpsNotice is not null)
            {
                if (UseHeroes) _heroNotice = m.FpsNotice;
                else _rows.Add(new Row(g.Id, g.Title ?? "", [new Cell("", m.FpsNotice, Width(m.FpsNotice), null)]));
                continue;
            }

            if (g.Id == "fps" && UseHeroes)
            {
                if (active) BuildHeroes(g, m, a);
                continue;
            }

            var cells = new List<Cell>();
            foreach (var f in g.Fields)
            {
                if (!f.Enabled) continue;
                var info = FieldCatalog.Get(f.Id);
                if (info is null || (info.NeedsGame && !active) || (info.NeedsAi && !ai)) continue;
                if (!m.Values.TryGetValue(f.Id, out var value)) continue;
                var template = info.Template;
                if (a.ShowMemoryTotal && TotalKey(f.Id) is { } tk)
                {
                    if (m.Values.TryGetValue(tk, out var total)) value = $"{value} / {total}";
                    template = $"{template} / {template}";
                }
                var w = Math.Max(Width(value), template.Length > 0 ? Width(template) : 0);
                cells.Add(new Cell(f.Label ?? "", value, w, Brush(f.Color)));
            }
            if (cells.Count > 0) _rows.Add(new Row(g.Id, g.Title ?? "", cells));
        }
    }

    /// <summary>AI card top row: GPU load, video memory, power.</summary>
    private void BuildAiHeroes(OverlayModel m, AppearanceSettings a)
    {
        foreach (var (id, caption) in new[] { (F.GpuLoad, "GPU"), (F.Vram, "VRAM"), (F.GpuPower, "POWER") })
        {
            if (!m.Values.TryGetValue(id, out var value)) continue;
            string number = value, unit = "";
            var sp = value.IndexOf(' ');
            if (sp > 0) { number = value[..sp]; unit = value[(sp + 1)..]; }
            else if (value.EndsWith('%')) { number = value[..^1]; unit = "%"; }
            var tpl = id switch { F.GpuLoad => "100", F.Vram => "88.8", _ => "888" };
            _heroes.Add(new Hero(caption, number, unit, Math.Max(HeroWidth(number), HeroWidth(tpl)), ValueBrush(a)));
        }
    }

    private static string? TotalKey(string id) => id switch { F.Vram => F.VramTotal, F.RamUsed => F.RamTotal, _ => null };

    private void BuildHeroes(GroupSetting g, OverlayModel m, AppearanceSettings a)
    {
        foreach (var f in g.Fields)
        {
            if (!f.Enabled || !m.Values.TryGetValue(f.Id, out var value)) continue;
            var info = FieldCatalog.Get(f.Id);
            if (info is null) continue;
            // "6.9 ms" → big "6.9" + small "ms"
            string number = value, unit = "";
            var sp = value.IndexOf(' ');
            if (sp > 0) { number = value[..sp]; unit = value[(sp + 1)..]; }
            var tpl = info.Template;
            var tsp = tpl.IndexOf(' ');
            if (tsp > 0) tpl = tpl[..tsp];
            var nw = Math.Max(HeroWidth(number), HeroWidth(tpl));
            var caption = string.IsNullOrWhiteSpace(f.Label) || f.Id is F.Low1 or F.Low01 or F.P99 or F.AvgFps
                ? FieldCatalog.HeroLabel(f.Id)
                : f.Label.ToUpperInvariant();
            var color = Brush(f.Color) ?? (f.Id is F.Low1 or F.Low01 ? Brush(a.WarnColor) : null) ?? ValueBrush(a);
            _heroes.Add(new Hero(caption, number, unit, nw, color));
        }
    }

    // ---- metrics (DIP) ------------------------------------------------------------------------------------

    private double HeroEm => _em * 2.15;
    private double SmallEm => _em * 0.78;
    private double Pad => Card ? _em * 0.95 : (_settings?.Appearance.OutlineWidthPx ?? 1.5) + 2;
    private double LineHeight => _em * (Card ? 1.5 : 1.22);
    private double CellGap => Card ? Width(Sep) : _em * 0.6;
    private double GroupGap => _em * 1.2;
    private double LabelGap => _em * 0.25;
    private double SectionGap => _em * 0.75;
    private double IconSize => _em * 1.05;
    private bool Icons => Card && _settings!.Appearance.ShowIcons;
    private const string Sep = " · ";
    private double HeroGap => _em * 1.4;
    private double HeroHeight => HeroEm * 1.08 + SmallEm * 1.35;
    private double FooterHeight => SmallEm * 1.3 + SectionGap;

    private string RowTitle(Row r) => Card && r.Title.Length > 0 ? r.Title + ":" : r.Title;

    private double TitleColumn()
    {
        double w = 0;
        foreach (var r in _rows) if (r.Title.Length > 0) w = Math.Max(w, Width(RowTitle(r)));
        if (Icons && _rows.Any(r => HasIcon(r.GroupId))) w += IconSize + _em * 0.5;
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

    private double HeroesWidth()
    {
        double w = 0;
        for (int i = 0; i < _heroes.Count; i++)
        {
            if (i > 0) w += HeroGap;
            w += HeroCellWidth(_heroes[i]);
        }
        return w;
    }

    private double HeroCellWidth(Hero h) =>
        Math.Max(h.NumberWidth + (h.Unit.Length > 0 ? Width(" " + h.Unit, _em * 1.05) : 0), Width(h.Caption, SmallEm));

    private Size ComputeSize()
    {
        if (_settings is null || IsEmpty) return new Size(0, 0);
        var a = _settings.Appearance;
        double width = 0, height = 0;

        void Section(double w, double h)
        {
            if (height > 0) height += SectionGap;
            width = Math.Max(width, w);
            height += h;
        }

        if (_heroes.Count > 0) Section(HeroesWidth(), HeroHeight);
        else if (_heroNotice is not null) Section(Width(_heroNotice), LineHeight);

        if (_graph && !Single) Section(a.GraphWidthPx, a.GraphHeightPx);

        if (Single && _rows.Count > 0)
        {
            double w = 0;
            foreach (var r in _rows)
            {
                if (w > 0) w += GroupGap;
                if (r.Title.Length > 0) w += Width(RowTitle(r)) + _em * 0.5;
                w += CellsWidth(r);
            }
            Section(w, LineHeight);
        }
        else if (_rows.Count > 0)
        {
            double titleCol = TitleColumn(), w = 0;
            foreach (var r in _rows) w = Math.Max(w, (titleCol > 0 ? titleCol + _em * 0.6 : 0) + CellsWidth(r));
            Section(w, _rows.Count * LineHeight);
        }

        if (_graph && Single) Section(a.GraphWidthPx, a.GraphHeightPx);
        if (Card && a.ShowFooter && height > 0) height += FooterHeight;

        return new Size(Math.Ceiling(width + 2 * Pad), Math.Ceiling(height + 2 * Pad));
    }

    protected override Size MeasureOverride(Size availableSize) => _size;

    // ---- rendering ----------------------------------------------------------------------------------------

    protected override void OnRender(DrawingContext dc)
    {
        if (_settings is null || _model is null || IsEmpty) return;
        var a = _settings.Appearance;
        var valueBrush = ValueBrush(a);
        var accent = Brush(a.AccentColor) ?? valueBrush;
        var labelBrush = Card ? Dim(accent, a.LabelOpacity) : Dim(valueBrush, a.LabelOpacity);
        Pen? outline = null;
        if (!Card && a.OutlineWidthPx > 0)
        {
            outline = new Pen(Brush(a.OutlineColor) ?? Brushes.Black, a.OutlineWidthPx * 2) { LineJoin = PenLineJoin.Round };
            outline.Freeze();
        }

        double contentW = _size.Width - 2 * Pad;
        if (Card)
        {
            var bg = Brush(a.BackgroundColor) ?? Brushes.Black;
            var r = new Rect(0.5, 0.5, _size.Width - 1, _size.Height - 1);
            Pen? border = a.ShowBorder ? new Pen(Dim(accent, 0.35), 1) : null;
            dc.DrawRoundedRectangle(Dim(bg, a.BackgroundOpacity), border, r, _em * 0.7, _em * 0.7);
        }

        double x0 = Pad, y = Pad;
        bool first = true;
        void Gap() { if (!first) y += SectionGap; first = false; }

        if (_heroes.Count > 0)
        {
            Gap();
            DrawHeroes(dc, x0, y, accent, a, outline);
            y += HeroHeight;
        }
        else if (_heroNotice is not null)
        {
            Gap();
            DrawText(dc, _heroNotice, x0, y, Brush(a.WarnColor) ?? valueBrush, outline);
            y += LineHeight;
        }

        if (_graph && !Single)
        {
            Gap();
            DrawGraph(dc, new Rect(x0, y, Card ? contentW : a.GraphWidthPx, a.GraphHeightPx), accent, a);
            y += a.GraphHeightPx;
        }

        if (_rows.Count > 0)
        {
            Gap();
            if (Single)
            {
                double x = x0;
                foreach (var r in _rows)
                {
                    if (x > x0) x += GroupGap;
                    if (r.Title.Length > 0)
                    {
                        DrawText(dc, RowTitle(r), x, y, labelBrush, outline);
                        x += Width(RowTitle(r)) + _em * 0.5;
                    }
                    x = DrawCells(dc, r, x, y, valueBrush, labelBrush, a, outline);
                }
                y += LineHeight;
            }
            else
            {
                double titleCol = TitleColumn();
                foreach (var r in _rows)
                {
                    double x = x0;
                    if (titleCol > 0)
                    {
                        double tx = x;
                        if (Icons && HasIcon(r.GroupId))
                        {
                            DrawIcon(dc, r.GroupId, new Rect(x, y + (LineHeight - IconSize) / 2, IconSize, IconSize), Dim(accent, 0.9));
                        }
                        if (Icons && _rows.Any(q => HasIcon(q.GroupId))) tx += IconSize + _em * 0.5;
                        if (r.Title.Length > 0) DrawText(dc, RowTitle(r), tx, y, labelBrush, outline);
                        x += titleCol + _em * 0.6;
                    }
                    DrawCells(dc, r, x, y, valueBrush, labelBrush, a, outline);
                    y += LineHeight;
                }
            }
        }

        if (_graph && Single)
        {
            Gap();
            DrawGraph(dc, new Rect(x0, y, a.GraphWidthPx, a.GraphHeightPx), accent, a);
            y += a.GraphHeightPx;
        }

        if (Card && a.ShowFooter)
        {
            y += SectionGap * 0.6;
            dc.DrawLine(new Pen(Dim(accent, 0.18), 1), new Point(x0, y), new Point(x0 + contentW, y));
            y += SectionGap * 0.4;
            DrawText(dc, $"FoveaHUB v{AppPaths.Version}", x0, y, Dim(valueBrush, 0.4), null, SmallEm, SmallEm * 1.3);
        }
    }

    private void DrawHeroes(DrawingContext dc, double x, double y, Brush accent, AppearanceSettings a, Pen? outline)
    {
        var divider = new Pen(Dim(accent, 0.25), 1);
        for (int i = 0; i < _heroes.Count; i++)
        {
            var h = _heroes[i];
            if (i > 0)
            {
                dc.DrawLine(divider, new Point(x - HeroGap / 2, y + HeroEm * 0.1), new Point(x - HeroGap / 2, y + HeroHeight - SmallEm * 0.2));
            }
            double cellW = HeroCellWidth(h);
            DrawText(dc, h.Number, x, y, h.Color, outline, HeroEm, HeroEm * 1.08, _heroTypeface);
            if (h.Unit.Length > 0)
            {
                // unit sits on the number's baseline
                var unitEm = _em * 1.05;
                var num = Format(h.Number, h.Color, HeroEm, _heroTypeface);
                var u = Format(" " + h.Unit, h.Color, unitEm, _typeface);
                double baseY = y + (HeroEm * 1.08 - num.Height) / 2 + num.Baseline;
                DrawFormatted(dc, u, x + HeroWidth(h.Number), baseY - u.Baseline, Dim(h.Color, 0.75), outline);
            }
            var capBrush = h.Color == ValueBrush(a) ? Dim(accent, a.LabelOpacity) : Dim(h.Color, a.LabelOpacity);
            DrawText(dc, h.Caption, x, y + HeroEm * 1.08, capBrush, outline, SmallEm, SmallEm * 1.35);
            x += cellW + HeroGap;
        }
    }

    private double DrawCells(DrawingContext dc, Row r, double x, double y, Brush valueBrush, Brush labelBrush, AppearanceSettings a, Pen? outline)
    {
        bool first = true;
        var sepBrush = Dim(valueBrush, 0.35);
        foreach (var c in r.Cells)
        {
            if (!first)
            {
                if (Card) DrawText(dc, Sep, x, y, sepBrush, null);
                x += CellGap;
            }
            first = false;
            var brush = c.Color ?? valueBrush;
            if (c.Label.Length > 0)
            {
                DrawText(dc, c.Label, x, y, c.Color is null ? labelBrush : Dim(brush, a.LabelOpacity), outline);
                x += Width(c.Label) + LabelGap;
            }
            // Right-align numbers in their fixed cell; text (game name, notices) stays left-aligned.
            var vw = Width(c.Value);
            bool numeric = !c.Left && c.Value.Length > 0 && (char.IsDigit(c.Value[0]) || c.Value == OverlayModelBuilder.Missing);
            DrawText(dc, c.Value, numeric ? x + c.ValueWidth - vw : x, y, brush, outline);
            x += c.ValueWidth;
        }
        return x;
    }

    private void DrawGraph(DrawingContext dc, Rect r, Brush accent, AppearanceSettings a)
    {
        // Game: frametimes, x by time, auto scale. AI mode: GPU load samples, evenly spaced, 0..100 %.
        bool load = _model?.State == OverlayState.Ai;
        var ft = load ? _model!.LoadHistory : _model?.Frametimes ?? [];
        bool frame = Card && a.GraphFrame;
        Rect plot = r;
        if (frame)
        {
            dc.DrawRoundedRectangle(Dim(accent, 0.05), new Pen(Dim(accent, 0.28), 1), r, _em * 0.4, _em * 0.4);
            plot = new Rect(r.Left + 4, r.Top + 5, Math.Max(1, r.Width - 8), Math.Max(1, r.Height - 10));
            var grid = new Pen(Dim(accent, 0.10), 1) { DashStyle = new DashStyle([2, 3], 0) };
            for (int i = 1; i <= 2; i++)
            {
                var gy = Math.Round(plot.Top + plot.Height * i / 3) + 0.5;
                dc.DrawLine(grid, new Point(plot.Left, gy), new Point(plot.Right, gy));
            }
        }
        else
        {
            var basePen = new Pen(Dim(accent, a.LabelOpacity * 0.6), 1);
            dc.DrawLine(basePen, new Point(r.Left, r.Bottom), new Point(r.Right, r.Bottom));
        }
        if (ft.Length < 2) return;

        double total = 0, max = 0;
        foreach (var v in ft) { total += v; if (v > max) max = v; }
        double avg = total / ft.Length;
        double top = load ? 100 : Math.Max(max * 1.1, avg * 2); // stable scale: spikes stand out, steady frames sit in the lower half
        int index = 0;

        var line = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var lc = line.Open())
        using (var fc = fill.Open())
        {
            double t = 0;
            bool started = false;
            Point last = default;
            foreach (var v in ft)
            {
                t += v;
                double xf = load ? (double)index++ / (ft.Length - 1) : t / total;
                var p = new Point(plot.Left + xf * plot.Width, plot.Bottom - Math.Clamp(v / top, 0, 1) * plot.Height);
                if (!started)
                {
                    lc.BeginFigure(p, false, false);
                    fc.BeginFigure(new Point(p.X, plot.Bottom), true, true);
                    fc.LineTo(p, false, false);
                    started = true;
                }
                else
                {
                    lc.LineTo(p, true, true);
                    fc.LineTo(p, false, false);
                }
                last = p;
            }
            fc.LineTo(new Point(last.X, plot.Bottom), false, false);
        }
        line.Freeze();
        fill.Freeze();

        if (Card)
        {
            var c = accent is SolidColorBrush sb ? sb.Color : Colors.White;
            var grad = new LinearGradientBrush(Color.FromArgb(70, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90);
            grad.Freeze();
            dc.DrawGeometry(grad, null, fill);
            dc.DrawGeometry(null, new Pen(Dim(accent, 0.25), 4) { LineJoin = PenLineJoin.Round }, line); // soft glow
        }
        else if (a.OutlineWidthPx > 0)
        {
            dc.DrawGeometry(null, new Pen(Brush(a.OutlineColor) ?? Brushes.Black, 1.5 + a.OutlineWidthPx * 2) { LineJoin = PenLineJoin.Round }, line);
        }
        dc.DrawGeometry(null, new Pen(accent, 1.5) { LineJoin = PenLineJoin.Round }, line);

        // Current frametime tag on the right edge.
        if (frame && _model!.Values.TryGetValue(load ? F.GpuLoad : F.Frametime, out var cur) && cur != OverlayModelBuilder.Missing)
        {
            var ftText = Format(cur, ValueBrush(a), SmallEm, _typeface);
            double tw = ftText.WidthIncludingTrailingWhitespace + 10, th = ftText.Height + 4;
            var tag = new Rect(plot.Right - tw - 2, r.Top + 4, tw, th);
            dc.DrawRoundedRectangle(Dim(Brush(a.BackgroundColor) ?? Brushes.Black, 0.85), new Pen(Dim(accent, 0.45), 1), tag, 3, 3);
            dc.DrawText(ftText, new Point(tag.Left + 5, tag.Top + 2));
        }
    }

    // ---- icons --------------------------------------------------------------------------------------------

    private static bool HasIcon(string groupId) => groupId is "gpu" or "cpu" or "vram" or "ram";

    private static void DrawIcon(DrawingContext dc, string groupId, Rect b, Brush brush)
    {
        double s = b.Width, w = Math.Max(1, s * 0.09);
        var pen = new Pen(brush, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        Point P(double x, double y) => new(b.Left + x * s, b.Top + y * s);
        switch (groupId)
        {
            case "gpu":
            case "cpu":
                dc.DrawRoundedRectangle(null, pen, new Rect(P(0.22, 0.22), P(0.78, 0.78)), s * 0.06, s * 0.06);
                dc.DrawRectangle(brush, null, new Rect(P(0.38, 0.38), P(0.62, 0.62)));
                foreach (var k in new[] { 0.36, 0.5, 0.64 })
                {
                    dc.DrawLine(pen, P(k, 0.06), P(k, 0.2));
                    dc.DrawLine(pen, P(k, 0.8), P(k, 0.94));
                    dc.DrawLine(pen, P(0.06, k), P(0.2, k));
                    dc.DrawLine(pen, P(0.8, k), P(0.94, k));
                }
                break;
            case "vram":
                dc.DrawRoundedRectangle(null, pen, new Rect(P(0.06, 0.24), P(0.94, 0.7)), s * 0.05, s * 0.05);
                foreach (var k in new[] { 0.2, 0.42, 0.64 }) dc.DrawRectangle(brush, null, new Rect(P(k, 0.36), P(k + 0.14, 0.58)));
                foreach (var k in new[] { 0.22, 0.38, 0.54, 0.7 }) dc.DrawLine(pen, P(k, 0.7), P(k, 0.84));
                break;
            case "ram":
                dc.DrawRoundedRectangle(Dim(brush, 0.25), pen, new Rect(P(0.04, 0.3), P(0.96, 0.66)), s * 0.04, s * 0.04);
                foreach (var k in new[] { 0.14, 0.3, 0.46, 0.62, 0.78 }) dc.DrawRectangle(brush, null, new Rect(P(k, 0.39), P(k + 0.1, 0.57)));
                dc.DrawLine(pen, P(0.04, 0.78), P(0.96, 0.78));
                break;
        }
    }

    // ---- text ---------------------------------------------------------------------------------------------

    private void DrawText(DrawingContext dc, string text, double x, double y, Brush brush, Pen? outline,
        double? em = null, double? lineHeight = null, Typeface? typeface = null)
    {
        var ft = Format(text, brush, em ?? _em, typeface ?? _typeface);
        DrawFormatted(dc, ft, x, y + ((lineHeight ?? LineHeight) - ft.Height) / 2, brush, outline);
    }

    private static void DrawFormatted(DrawingContext dc, FormattedText ft, double x, double y, Brush brush, Pen? outline)
    {
        if (outline is null)
        {
            ft.SetForegroundBrush(brush);
            dc.DrawText(ft, new Point(x, y));
            return;
        }
        var geo = ft.BuildGeometry(new Point(x, y));
        dc.DrawGeometry(null, outline, geo); // outline first, so it never eats into the glyph
        dc.DrawGeometry(brush, null, geo);
    }

    private FormattedText Format(string text, Brush brush, double em, Typeface tf) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, em, brush, _pixelsPerDip);

    private double Width(string text) => Width(text, _em);
    private double HeroWidth(string text) => Width(text, HeroEm, _heroTypeface);

    private double Width(string text, double em, Typeface? tf = null)
    {
        if (text.Length == 0) return 0;
        var key = (text + (tf is null ? "" : "\u0001h"), em);
        if (_widthCache.TryGetValue(key, out var w)) return w;
        w = Format(text, Brushes.White, em, tf ?? _typeface).WidthIncludingTrailingWhitespace;
        if (_widthCache.Count > 4000) _widthCache.Clear();
        _widthCache[key] = w;
        return w;
    }

    // ---- colours ------------------------------------------------------------------------------------------

    private Brush ValueBrush(AppearanceSettings a) =>
        Brush(_model?.State is OverlayState.Active or OverlayState.Ai ? a.ActiveColor : a.IdleColor) ?? Brushes.White;

    private static Brush? Brush(string? hex) => ParseBrush(hex);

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
