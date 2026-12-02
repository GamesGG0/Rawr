using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Rawr.Core.Scenes;

namespace Rawr.Scenes;

public static class TextLayerRenderer
{
    public static Size Measure(SceneLayer layer)
    {
        var text = Build(layer, 1);
        var pad = Padding(layer, 1);
        return new Size(Math.Ceiling(text.Width + pad.Left + pad.Right), Math.Ceiling(text.Height + pad.Top + pad.Bottom));
    }

    public static string Render(SceneLayer layer, double scale, string folder)
    {
        scale = Math.Clamp(scale, 0.25, 4);
        var path = Path.Combine(folder, $"text-{Hash(layer, scale)}.png");
        if (File.Exists(path)) return path;

        var bitmap = RenderBitmap(layer, scale);
        Directory.CreateDirectory(folder);
        var temp = path + ".tmp";
        using (var stream = File.Create(temp))
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(stream);
        }

        File.Move(temp, path, overwrite: true);
        return path;
    }

    public static BitmapSource RenderBitmap(SceneLayer layer, double scale)
    {
        var text = Build(layer, scale);
        var pad = Padding(layer, scale);
        var width = Math.Clamp((int)Math.Ceiling(text.Width + pad.Left + pad.Right), 1, 8192);
        var height = Math.Clamp((int)Math.Ceiling(text.Height + pad.Top + pad.Bottom), 1, 8192);
        var origin = new Point(pad.Left, pad.Top);
        var size = layer.FontSize * scale;

        var root = new ContainerVisual();
        if (layer.BackgroundColor is { } background && Parse(background) is { A: > 0 } fill)
        {
            var box = new DrawingVisual();
            using (var dc = box.RenderOpen())
            {
                var radius = size * 0.22;
                dc.DrawRoundedRectangle(Frozen(fill), null, new Rect(0, 0, width, height), radius, radius);
            }

            root.Children.Add(box);
        }

        var geometry = text.BuildGeometry(origin);
        var outline = layer.OutlineWidth * scale;
        if (layer.Shadow)
        {
            var offset = Math.Max(1, size * 0.05);
            var shadow = new DrawingVisual { Effect = new BlurEffect { Radius = Math.Max(1, size * 0.08), KernelType = KernelType.Gaussian } };
            using (var dc = shadow.RenderOpen())
            {
                dc.PushTransform(new TranslateTransform(offset, offset));
                var brush = Frozen(Color.FromArgb(170, 0, 0, 0));
                dc.DrawGeometry(brush, outline > 0 ? Pen(brush, outline) : null, geometry);
                dc.Pop();
            }

            root.Children.Add(shadow);
        }

        var main = new DrawingVisual();
        using (var dc = main.RenderOpen())
        {
            if (outline > 0) dc.DrawGeometry(null, Pen(Frozen(Parse(layer.OutlineColor) ?? Colors.Black), outline), geometry);
            dc.DrawText(text, origin);
        }

        root.Children.Add(main);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        bitmap.Freeze();
        return bitmap;
    }

    public static FormattedText Build(SceneLayer layer, double scale)
    {
        var content = layer.PlainText;
        if (content.Length == 0) content = " ";
        var typeface = new Typeface(new FontFamily(string.IsNullOrWhiteSpace(layer.FontFamily) ? "Segoe UI" : layer.FontFamily),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var size = Math.Clamp(layer.FontSize * scale, 1, 2000);
        FormattedText Make() => new(content, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, Brushes.White, 1.0);

        void Style(FormattedText text)
        {
            var at = 0;
            foreach (var span in layer.Spans)
            {
                var length = Math.Min(span.Text.Length, content.Length - at);
                if (length <= 0) continue;
                text.SetForegroundBrush(Frozen(Parse(span.Color) ?? Colors.White), at, length);
                if (span.Bold) text.SetFontWeight(FontWeights.Bold, at, length);
                if (span.Italic) text.SetFontStyle(FontStyles.Italic, at, length);
                if (span.Underline) text.SetTextDecorations(TextDecorations.Underline, at, length);
                at += length;
            }
        }

        var measured = Make();
        Style(measured);
        if (layer.Align == TextAlign.Left) return measured;

        var aligned = Make();
        Style(aligned);
        aligned.MaxTextWidth = Math.Max(1, measured.WidthIncludingTrailingWhitespace + 0.5);
        aligned.TextAlignment = layer.Align == TextAlign.Right ? TextAlignment.Right : TextAlignment.Center;
        return aligned;
    }

    private static Thickness Padding(SceneLayer layer, double scale)
    {
        var size = layer.FontSize * scale;
        var outline = layer.OutlineWidth * scale;
        var side = outline + size * 0.08;
        var top = outline + size * 0.02;
        if (layer.Shadow)
        {
            side += size * 0.2;
            top += size * 0.12;
        }

        if (layer.BackgroundColor is not null)
        {
            side += size * 0.3;
            top += size * 0.15;
        }

        return new Thickness(side, top, side, top);
    }

    private static Pen Pen(Brush brush, double outline)
    {
        var pen = new Pen(brush, outline * 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static Color? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            return (Color)ColorConverter.ConvertFromString(value.Trim());
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static string ToHex(Color color) => $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    public static string Hash(SceneLayer layer, double scale)
    {
        var key = new StringBuilder()
            .Append(layer.FontFamily).Append('|').Append(layer.FontSize.ToString("R", CultureInfo.InvariantCulture)).Append('|')
            .Append(layer.Align).Append('|').Append(layer.OutlineColor).Append('|')
            .Append(layer.OutlineWidth.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(layer.Shadow).Append('|')
            .Append(layer.BackgroundColor).Append('|').Append(scale.ToString("R", CultureInfo.InvariantCulture));
        foreach (var span in layer.Spans)
        {
            key.Append('\u0001').Append(span.Text).Append('\u0002').Append(span.Color).Append(span.Bold ? 'B' : '-')
                .Append(span.Italic ? 'I' : '-').Append(span.Underline ? 'U' : '-');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.ToString())))[..20].ToLowerInvariant();
    }
}
