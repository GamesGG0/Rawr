using System.Windows;
using System.Windows.Media;
using Rawr.Core.Editing;

namespace Rawr.Controls;

public abstract class TimelineElement : FrameworkElement
{
    public static readonly DependencyProperty DurationProperty = DependencyProperty.Register(
        nameof(Duration), typeof(double), typeof(TimelineElement),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ViewStartProperty = DependencyProperty.Register(
        nameof(ViewStart), typeof(double), typeof(TimelineElement),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ViewEndProperty = DependencyProperty.Register(
        nameof(ViewEnd), typeof(double), typeof(TimelineElement),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty InPointProperty = DependencyProperty.Register(
        nameof(InPoint), typeof(double), typeof(TimelineElement),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty OutPointProperty = DependencyProperty.Register(
        nameof(OutPoint), typeof(double), typeof(TimelineElement),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty PartsProperty = DependencyProperty.Register(
        nameof(Parts), typeof(IReadOnlyList<EditPart>), typeof(TimelineElement),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    protected TimelineElement()
    {
        Loaded += (_, _) => Themes.ThemeManager.Changed += InvalidateVisual;
        Unloaded += (_, _) => Themes.ThemeManager.Changed -= InvalidateVisual;
    }

    public double Duration
    {
        get => (double)GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    public double ViewStart
    {
        get => (double)GetValue(ViewStartProperty);
        set => SetValue(ViewStartProperty, value);
    }

    public double ViewEnd
    {
        get => (double)GetValue(ViewEndProperty);
        set => SetValue(ViewEndProperty, value);
    }

    public double InPoint
    {
        get => (double)GetValue(InPointProperty);
        set => SetValue(InPointProperty, value);
    }

    public double OutPoint
    {
        get => (double)GetValue(OutPointProperty);
        set => SetValue(OutPointProperty, value);
    }

    public IReadOnlyList<EditPart>? Parts
    {
        get => (IReadOnlyList<EditPart>?)GetValue(PartsProperty);
        set => SetValue(PartsProperty, value);
    }

    protected (double Start, double End) View =>
        ViewEnd > ViewStart ? (ViewStart, ViewEnd) : (0, Duration);

    protected double TimeToX(double t)
    {
        var (start, end) = View;
        return end <= start ? 0 : (t - start) / (end - start) * ActualWidth;
    }

    protected double XToTime(double x)
    {
        var (start, end) = View;
        if (end <= start || ActualWidth <= 0) return 0;
        return Math.Clamp(start + x / ActualWidth * (end - start), 0, Duration);
    }

    protected void DrawRemovedParts(DrawingContext dc, double top, double height, Brush removedFill, Brush? splitBrush)
    {
        if (Parts is not { Count: > 0 } parts) return;
        var w = ActualWidth;
        foreach (var part in parts)
        {
            var x0 = Math.Max(0, TimeToX(part.Start));
            var x1 = Math.Min(w, TimeToX(part.End));
            if (x1 <= 0 || x0 >= w) continue;
            if (part.Removed) dc.DrawRectangle(removedFill, null, new Rect(x0, top, Math.Max(0, x1 - x0), height));
        }

        if (splitBrush is null) return;
        for (var i = 0; i < parts.Count - 1; i++)
        {
            var x = TimeToX(parts[i].End);
            if (x < 0 || x > w) continue;
            dc.DrawRectangle(splitBrush, null, new Rect(Math.Round(x) - 1, top, 2, height));
        }
    }

    protected static Brush Hatch(Color color)
    {
        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(0, 0),
            EndPoint = new Point(8, 8),
            SpreadMethod = GradientSpreadMethod.Repeat,
        };
        brush.GradientStops.Add(new GradientStop(color, 0));
        brush.GradientStops.Add(new GradientStop(color, 0.5));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(color.A / 3), color.R, color.G, color.B), 0.5));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(color.A / 3), color.R, color.G, color.B), 1));
        brush.Freeze();
        return brush;
    }
}
