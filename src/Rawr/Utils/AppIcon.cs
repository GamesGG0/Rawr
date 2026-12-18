using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rawr.Services;

namespace Rawr.Utils;

public enum IconState
{
    Ready,

    Recording,

    Starting,

    Paused,

    Error,
}

public static class AppIcon
{
    private static byte[]? _pixels;
    private static int _width;
    private static int _height;
    private static double _baseSaturation;
    private static double _baseLightness;
    private static readonly Dictionary<(Color, int), BitmapSource> Cache = [];

    public static Color ColorOf(IconState state) => state switch
    {
        IconState.Ready => Color.FromRgb(0x4A, 0xDE, 0x80),
        IconState.Recording => Color.FromRgb(0xF4, 0x3F, 0x5E),
        IconState.Starting => Color.FromRgb(0xFB, 0xBF, 0x24),
        IconState.Error => Color.FromRgb(0xFB, 0x92, 0x3C),
        _ => Color.FromRgb(0x9C, 0xA3, 0xAF),
    };

    public static Color AccentOf(Rawr.Core.Settings.AccentColor accent) => accent switch
    {
        Rawr.Core.Settings.AccentColor.Purple => Color.FromRgb(0xB6, 0x9C, 0xFF),
        Rawr.Core.Settings.AccentColor.Green => Color.FromRgb(0x4A, 0xDE, 0x80),
        Rawr.Core.Settings.AccentColor.SkyBlue => Color.FromRgb(0x5C, 0xC8, 0xFF),
        _ => Color.FromRgb(0xFF, 0x7E, 0xB6),
    };

    public static IconState StateOf(RecorderService? recorder) => recorder switch
    {
        null => IconState.Paused,
        { IsSaving: true } or { IsTimelapseRunning: true } or { IsLongRecording: true } => IconState.Recording,
        { State: RecorderState.Recording } => IconState.Ready,
        { State: RecorderState.Starting } => IconState.Starting,
        { State: RecorderState.Error } => IconState.Error,
        _ => IconState.Paused,
    };

    public static BitmapSource Tinted(Color color, int size = 64)
    {
        color.A = 255;
        if (Cache.TryGetValue((color, size), out var cached)) return cached;
        Load();

        var (th, ts, tl) = ToHsl(color);
        var output = new byte[_pixels!.Length];
        for (var i = 0; i < _pixels.Length; i += 4)
        {
            var a = _pixels[i + 3];
            if (a == 0) continue;
            var (_, s, l) = ToHsl(Color.FromRgb(_pixels[i + 2], _pixels[i + 1], _pixels[i]));
            var s2 = Math.Clamp(_baseSaturation > 0 ? s * ts / _baseSaturation : ts, 0, 1);
            var l2 = Math.Clamp(l + (tl - _baseLightness), 0, 1);
            var c = FromHsl(th, s2, l2);
            output[i] = c.B;
            output[i + 1] = c.G;
            output[i + 2] = c.R;
            output[i + 3] = a;
        }

        var full = BitmapSource.Create(_width, _height, 96, 96, PixelFormats.Bgra32, null, output, _width * 4);
        BitmapSource result = full;
        if (size != _width)
        {
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen()) dc.DrawImage(full, new Rect(0, 0, size, size));
            var target = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            result = target;
        }

        result.Freeze();
        Cache[(color, size)] = result;
        return result;
    }

    public static Color Overload { get; } = Color.FromRgb(0xF5, 0x9E, 0x0B);

    public static BitmapSource Warning(int size = 64)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 64.0, size / 64.0));
            var fill = new SolidColorBrush(Overload);
            var ink = new SolidColorBrush(Color.FromRgb(0x1F, 0x13, 0x00));
            dc.DrawGeometry(fill, new Pen(fill, 8) { LineJoin = PenLineJoin.Round }, Geometry.Parse("M32,7 L60,56 L4,56 Z"));
            dc.DrawRoundedRectangle(ink, null, new Rect(28, 22, 8, 20), 4, 4);
            dc.DrawEllipse(ink, null, new Point(32, 50), 4.5, 4.5);
        }

        var target = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    private static int TraySize => Math.Max(16, System.Windows.Forms.SystemInformation.SmallIconSize.Width);

    public static System.Drawing.Icon TrayIcon(Color color) => ToIcon(Tinted(color, TraySize));

    public static System.Drawing.Icon TrayWarningIcon() => ToIcon(Warning(TraySize));

    private static System.Drawing.Icon ToIcon(BitmapSource image)
    {
        var size = image.PixelWidth;
        var source = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[size * size * 4];
        source.CopyPixels(pixels, size * 4, 0);
        using var bitmap = new System.Drawing.Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new System.Drawing.Rectangle(0, 0, size, size), System.Drawing.Imaging.ImageLockMode.WriteOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        bitmap.UnlockBits(data);
        var handle = bitmap.GetHicon();
        try
        {
            return (System.Drawing.Icon)System.Drawing.Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    private static void Load()
    {
        if (_pixels is not null) return;
        var image = new BitmapImage(new Uri("pack://application:,,,/Assets/star.png"));
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        _width = bgra.PixelWidth;
        _height = bgra.PixelHeight;
        _pixels = new byte[_width * _height * 4];
        bgra.CopyPixels(_pixels, _width * 4, 0);

        double s = 0, l = 0;
        var n = 0;
        for (var i = 0; i < _pixels.Length; i += 4)
        {
            if (_pixels[i + 3] <= 200) continue;
            var (_, ps, pl) = ToHsl(Color.FromRgb(_pixels[i + 2], _pixels[i + 1], _pixels[i]));
            s += ps;
            l += pl;
            n++;
        }

        _baseSaturation = n > 0 ? s / n : 0.6;
        _baseLightness = n > 0 ? l / n : 0.65;
    }

    private static (double H, double S, double L) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (max - min < 1e-9) return (0, 0, l);
        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h;
        if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
        else if (max == g) h = (b - r) / d + 2;
        else h = (r - g) / d + 4;
        return (h / 6, s, l);
    }

    private static Color FromHsl(double h, double s, double l)
    {
        if (s <= 0)
        {
            var v = (byte)Math.Round(l * 255);
            return Color.FromRgb(v, v, v);
        }

        var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
        var p = 2 * l - q;
        double Channel(double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }

        return Color.FromRgb((byte)Math.Round(Channel(h + 1.0 / 3) * 255), (byte)Math.Round(Channel(h) * 255), (byte)Math.Round(Channel(h - 1.0 / 3) * 255));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}
