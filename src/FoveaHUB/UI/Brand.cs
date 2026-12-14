using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FoveaHub.UI;

/// <summary>
/// The FoveaHUB logo: Assets\symbol.png (cut from the brand sheet, transparent background).
/// Colours of the brand, the symbol for the UI, and --export-icons, which builds the .ico files from it.
/// </summary>
public static class Brand
{
    public static readonly Color Cyan = Color.FromRgb(0x22, 0xD3, 0xEE);
    public static readonly Color Amber = Color.FromRgb(0xF5, 0x9E, 0x0B);
    public static readonly Color Ink = Color.FromRgb(0x0B, 0x0F, 0x14);

    private static BitmapSource? _symbol;

    public static BitmapSource Symbol
    {
        get
        {
            if (_symbol is not null) return _symbol;
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri("pack://application:,,,/Assets/symbol.png");
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.EndInit();
            img.Freeze();
            return _symbol = img;
        }
    }

    /// <summary>The symbol scaled to size×size pixels with high-quality filtering; grey for the idle tray icon.</summary>
    public static BitmapSource Render(BitmapSource src, int size, bool grey = false)
    {
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen())
            dc.DrawImage(src, new Rect(0, 0, size, size));
        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        BitmapSource result = bmp;
        if (grey)
        {
            var px = new byte[size * size * 4];
            new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0).CopyPixels(px, size * 4, 0);
            for (int i = 0; i < px.Length; i += 4)
            {
                var l = (byte)Math.Min(255, (px[i] * 0.11 + px[i + 1] * 0.59 + px[i + 2] * 0.3) * 0.85);
                px[i] = px[i + 1] = px[i + 2] = l;
            }
            result = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4);
        }
        result.Freeze();
        return result;
    }

    /// <summary>
    /// --export-icons &lt;dir&gt;: app.ico / active.ico (colour) and idle.ico (grey) from Assets\symbol.png.
    /// The icons are committed as assets; this only needs to run when the logo changes.
    /// </summary>
    public static void Export(string dir)
    {
        Directory.CreateDirectory(dir);
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
        WriteIco(Path.Combine(dir, "app.ico"), sizes, false);
        WriteIco(Path.Combine(dir, "active.ico"), sizes, false);
        WriteIco(Path.Combine(dir, "idle.ico"), sizes, true);
    }

    private static byte[] PngBytes(BitmapSource src)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>BITMAPINFOHEADER + bottom-up BGRA pixels + an empty AND mask (alpha carries the transparency).</summary>
    private static byte[] DibBytes(BitmapSource src)
    {
        int s = src.PixelWidth;
        var px = new byte[s * s * 4];
        new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0).CopyPixels(px, s * 4, 0);
        int maskStride = ((s + 31) / 32) * 4;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(s * s * 4 + maskStride * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = s - 1; y >= 0; y--) w.Write(px, y * s * 4, s * 4);
        w.Write(new byte[maskStride * s]);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>ICO with DIB entries up to 48 px (System.Drawing misreads small PNG entries) and PNG entries above.</summary>
    private static void WriteIco(string path, int[] sizes, bool grey)
    {
        var images = sizes.Select(s =>
        {
            var bmp = Render(Symbol, s, grey);
            return (size: s, data: s > 48 ? PngBytes(bmp) : DibBytes(bmp));
        }).ToList();

        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)images.Count);
        int offset = 6 + 16 * images.Count;
        foreach (var (size, data) in images)
        {
            w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32);
            w.Write(data.Length); w.Write(offset);
            offset += data.Length;
        }
        foreach (var (_, data) in images) w.Write(data);
    }
}
