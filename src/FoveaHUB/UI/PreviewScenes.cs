using System.Windows;
using System.Windows.Media;

namespace FoveaHub.UI;

/// <summary>
/// Backgrounds for the live preview, drawn in code (no game screenshots in the repo):
/// a neon-lit night street, a bright daylight scene (worst case for readability) and a plain dark one.
/// </summary>
public static class PreviewScenes
{
    private static readonly Dictionary<string, Brush> Cache = [];

    public static Brush Get(string id)
    {
        if (Cache.TryGetValue(id, out var b)) return b;
        b = id switch
        {
            "bright" => Bright(),
            "dark" => Dark(),
            _ => Neon(),
        };
        b.Freeze();
        return Cache[id] = b;
    }

    private static Brush Neon()
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            var r = new Rect(0, 0, 640, 360);
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x10, 0x18, 0x24), Color.FromRgb(0x05, 0x07, 0x0B), 90), null, r);
            // street with perspective
            var street = Geometry.Parse("M 0,360 L 260,190 L 380,190 L 640,360 Z");
            dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(0x1C, 0x24, 0x2C), Color.FromRgb(0x0A, 0x0D, 0x11), 90), null, street);
            // buildings
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x1C)), null, new Rect(0, 40, 250, 200));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x0C, 0x11, 0x18)), null, new Rect(390, 20, 250, 220));
            // neon glows
            Glow(dc, new Point(120, 120), 110, Color.FromRgb(0xFF, 0x3D, 0x7F), 0.45);
            Glow(dc, new Point(520, 90), 120, Color.FromRgb(0x22, 0xD3, 0xEE), 0.40);
            Glow(dc, new Point(330, 175), 70, Color.FromRgb(0xF5, 0x9E, 0x0B), 0.35);
            Glow(dc, new Point(450, 300), 140, Color.FromRgb(0x7C, 0x3A, 0xED), 0.20);
            // windows
            var win = new SolidColorBrush(Color.FromArgb(120, 0xF5, 0xC8, 0x6B));
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 3; j++)
                    if ((i * 7 + j * 3) % 4 != 0) dc.DrawRectangle(win, null, new Rect(20 + i * 36, 70 + j * 40, 14, 18));
            // lane markings
            var lane = new SolidColorBrush(Color.FromArgb(150, 0xE8, 0xC5, 0x4A));
            for (int k = 0; k < 5; k++)
            {
                double t = k / 5.0, y = 200 + t * t * 160, w = 3 + t * 10, h = 6 + t * 20;
                dc.DrawRectangle(lane, null, new Rect(320 - w / 2, y, w, h));
            }
        }
        return new DrawingBrush(g) { Stretch = Stretch.UniformToFill };
    }

    private static Brush Bright()
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x9B, 0xC4, 0xE2), Color.FromRgb(0xEE, 0xE8, 0xD2), 90), null, new Rect(0, 0, 640, 220));
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x6E, 0x8A, 0x3C), Color.FromRgb(0x3E, 0x5A, 0x2E), 90), null, new Rect(0, 220, 640, 140));
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x8C, 0x9A, 0xA8)), null, Geometry.Parse("M 0,220 L 120,140 L 220,200 L 330,110 L 470,210 L 560,160 L 640,220 Z"));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(230, 0xFF, 0xF8, 0xE0)), null, new Point(520, 60), 34, 34);
        }
        return new DrawingBrush(g) { Stretch = Stretch.UniformToFill };
    }

    private static Brush Dark()
    {
        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x14, 0x18, 0x1E), Color.FromRgb(0x05, 0x06, 0x08), 90), null, new Rect(0, 0, 640, 360));
            Glow(dc, new Point(320, 260), 260, Color.FromRgb(0x30, 0x3A, 0x48), 0.35);
        }
        return new DrawingBrush(g) { Stretch = Stretch.UniformToFill };
    }

    private static void Glow(DrawingContext dc, Point c, double r, Color col, double a)
    {
        var brush = new RadialGradientBrush(Color.FromArgb((byte)(255 * a), col.R, col.G, col.B), Color.FromArgb(0, col.R, col.G, col.B));
        dc.DrawEllipse(brush, null, c, r, r);
    }
}
