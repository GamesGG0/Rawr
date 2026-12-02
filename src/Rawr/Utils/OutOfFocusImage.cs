using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rawr.Core.Localization;
using Rawr.Recorder;
using Rawr.Themes;

namespace Rawr.Utils;

public static class OutOfFocusImage
{
    private static int _flip;

    public static string Render(GameFrame? frame, int width, int height)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var full = new Rect(0, 0, width, height);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x10, 0x11, 0x16)), null, full);

            if (frame is not null)
            {
                var pixels = BoxBlur(frame.Bgra, frame.Width, frame.Height, frame.Stride, radius: 2, passes: 2);
                var picture = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null, pixels, frame.Stride);
                picture.Freeze();
                dc.DrawImage(picture, full);
            }

            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), null, full);
            DrawCard(dc, width, height);
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        bitmap.Render(visual);

        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rawr");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"out-of-focus-{_flip++ % 2}.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(path)) encoder.Save(stream);
        return path;
    }

    private static void DrawCard(DrawingContext dc, int width, int height)
    {
        var scale = height / 1080.0;
        var typeface = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var title = new FormattedText(Loc.T("focus.out"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            typeface, 46 * scale, Brushes.White, 1.0);

        var icon = 84 * scale;
        var pad = 26 * scale;
        var gap = 24 * scale;
        var cardWidth = pad + icon + gap + title.Width + pad * 1.4;
        var cardHeight = icon + pad * 2;
        var card = new Rect((width - cardWidth) / 2, (height - cardHeight) / 2, cardWidth, cardHeight);

        var shadow = new DrawingGroup();
        using (var sc = shadow.Open())
        {
            sc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x90, 0, 0, 0)), null, card, 28 * scale, 28 * scale);
        }

        dc.PushOpacity(0.6);
        dc.PushTransform(new TranslateTransform(0, 8 * scale));
        dc.DrawDrawing(shadow);
        dc.Pop();
        dc.Pop();
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0xE6, 0x17, 0x18, 0x20)),
            new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 1.5 * scale), card, 28 * scale, 28 * scale);

        var iconRect = new Rect(card.Left + pad, card.Top + pad, icon, icon);
        dc.DrawImage(AppIcon.Tinted(AppIcon.AccentOf(ThemeManager.Accent), 256), iconRect);

        dc.DrawText(title, new Point(iconRect.Right + gap, card.Top + (cardHeight - title.Height) / 2));
    }

    private static byte[] BoxBlur(byte[] source, int width, int height, int stride, int radius, int passes)
    {
        var a = (byte[])source.Clone();
        var b = new byte[a.Length];
        for (var p = 0; p < passes; p++)
        {
            BlurLine(a, b, width, height, stride, horizontal: true, radius);
            BlurLine(b, a, width, height, stride, horizontal: false, radius);
        }

        return a;
    }

    private static void BlurLine(byte[] src, byte[] dst, int width, int height, int stride, bool horizontal, int radius)
    {
        var lines = horizontal ? height : width;
        var length = horizontal ? width : height;
        var window = radius * 2 + 1;
        Parallel.For(0, lines, line =>
        {
            int Index(int i) => horizontal ? line * stride + i * 4 : i * stride + line * 4;
            for (var c = 0; c < 3; c++)
            {
                var sum = 0;
                for (var k = -radius; k <= radius; k++) sum += src[Index(Math.Clamp(k, 0, length - 1)) + c];
                for (var i = 0; i < length; i++)
                {
                    dst[Index(i) + c] = (byte)(sum / window);
                    sum += src[Index(Math.Min(i + radius + 1, length - 1)) + c] - src[Index(Math.Max(i - radius, 0)) + c];
                }
            }

            for (var i = 0; i < length; i++) dst[Index(i) + 3] = 255;
        });
    }
}
