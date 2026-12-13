using System.Windows;
using System.Windows.Media;

namespace Rawr.Controls;

public sealed class LevelMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Fill = Create();

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        var radius = height / 2;
        var track = (Brush?)TryFindResource("SurfaceHoverBrush") ?? Brushes.DimGray;
        drawing.DrawRoundedRectangle(track, null, new Rect(0, 0, width, height), radius, radius);

        var filled = Math.Clamp(Level, 0, 1) * width;
        if (filled < 1) return;
        drawing.PushClip(new RectangleGeometry(new Rect(0, 0, filled, height), radius, radius));
        drawing.DrawRectangle(Fill, null, new Rect(0, 0, width, height));
        drawing.Pop();
    }

    private static Brush Create()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x3B, 0xD6, 0x7F), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x3B, 0xD6, 0x7F), 0.7));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xF2, 0xC9, 0x4C), 0.88));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xEB, 0x57, 0x57), 1));
        brush.Freeze();
        return brush;
    }
}
