using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Rawr.Utils;

namespace Rawr.Controls;

public sealed class TrimTimeline : TimelineElement
{
    public static readonly DependencyProperty CurrentPartProperty = DependencyProperty.Register(
        nameof(CurrentPart), typeof(int), typeof(TrimTimeline),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double RulerHeight = 20;
    private const double BarTop = 24;
    private const double HandleWidth = 10;
    private const double HitSlop = 7;
    private const double MinSelection = 0.1;

    private static readonly double[] TickSteps =
        [0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 1200, 1800, 3600, 7200];

    private static readonly Typeface LabelFace = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface BadgeFace = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private enum DragMode
    {
        None,
        In,
        Out,
        Scrub,
    }

    private DragMode _drag;

    public TrimTimeline()
    {
        Focusable = false;
        Cursor = Cursors.Hand;
    }

    public event Action<double>? SplitDoubleClicked;

    public int CurrentPart
    {
        get => (int)GetValue(CurrentPartProperty);
        set => SetValue(CurrentPartProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, 56);

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var barBrush = ThemeBrushes.Get(this, "SurfaceAltBrush", Color.FromRgb(0x1C, 0x20, 0x28));
        var tickBrush = ThemeBrushes.Get(this, "TickBrush", Color.FromRgb(0x3A, 0x40, 0x4D));
        var mutedBrush = ThemeBrushes.Get(this, "TextMutedBrush", Color.FromRgb(0x8B, 0x92, 0xA3));
        var textBrush = ThemeBrushes.Get(this, "TextBrush", Color.FromRgb(0xE8, 0xEA, 0xF0));
        var accent = ThemeBrushes.Get(this, "AccentBrush", Color.FromRgb(0xFF, 0x7E, 0xB6));
        var accentLine = ThemeBrushes.Get(this, "AccentTextBrush", Color.FromRgb(0xFF, 0x7E, 0xB6));
        var selectionFill = ThemeBrushes.Get(this, "SelectionFillBrush", Color.FromArgb(0x26, 0xFF, 0x7E, 0xB6));
        var onAccent = ThemeBrushes.Get(this, "OnAccentBrush", Color.FromRgb(0x2A, 0x0F, 0x1D));
        var danger = (ThemeBrushes.Get(this, "DangerBrush", Color.FromRgb(0xF0, 0x5A, 0x6A)) as SolidColorBrush)?.Color ?? Colors.IndianRed;

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));

        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var (viewStart, viewEnd) = View;
        var span = viewEnd - viewStart;
        if (Duration > 0 && span > 0)
        {
            var step = TickSteps.FirstOrDefault(s => s / span * w >= 80, TickSteps[^1]);
            var minor = step / 5;
            var first = (long)Math.Floor(viewStart / minor);
            var last = (long)Math.Ceiling(Math.Min(Duration, viewEnd) / minor);
            for (var i = first; i <= last; i++)
            {
                var t = Math.Round(i * minor, 6);
                if (t < 0 || t > Duration + 1e-6) continue;
                var x = Math.Round(TimeToX(t));
                var isMajor = i % 5 == 0;
                dc.DrawRectangle(tickBrush, null, new Rect(Math.Clamp(x, 0, w - 1), isMajor ? RulerHeight - 7 : RulerHeight - 3, 1, isMajor ? 7 : 3));
                if (!isMajor) continue;

                var label = new FormattedText(TimeFormat.Ruler(t, step), CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight, LabelFace, 10.5, mutedBrush, pixelsPerDip);
                var tx = Math.Clamp(x - label.Width / 2, 0, Math.Max(0, w - label.Width));
                dc.DrawText(label, new Point(tx, 0));
            }
        }

        var bar = new Rect(0, BarTop, w, Math.Max(0, h - BarTop));
        dc.DrawRoundedRectangle(barBrush, null, bar, 7, 7);
        if (Duration <= 0)
        {
            dc.Pop();
            return;
        }

        var xi = TimeToX(InPoint);
        var xo = TimeToX(OutPoint);
        var selection = new Rect(xi, BarTop, Math.Max(0, xo - xi), bar.Height);
        dc.DrawRoundedRectangle(selectionFill, new Pen(accentLine, 1.5), selection, 7, 7);

        DrawRemovedParts(dc, BarTop, bar.Height, Hatch(Color.FromArgb(0x90, danger.R, danger.G, danger.B)), textBrush);
        DrawPartDecorations(dc, bar, accent, accentLine, onAccent, pixelsPerDip);

        DrawHandle(dc, new Rect(xi, BarTop, HandleWidth, bar.Height), accent, onAccent);
        DrawHandle(dc, new Rect(Math.Max(xi, xo - HandleWidth), BarTop, HandleWidth, bar.Height), accent, onAccent);
        dc.Pop();
    }

    private void DrawPartDecorations(DrawingContext dc, Rect bar, Brush accent, Brush accentLine, Brush onAccent, double pixelsPerDip)
    {
        if (Parts is not { Count: > 0 } parts) return;
        var w = ActualWidth;

        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var x0 = TimeToX(part.Start);
            var x1 = TimeToX(part.End);
            if (x1 < 0 || x0 > w) continue;

            if (i == CurrentPart && parts.Count > 1)
            {
                var outline = new Rect(Math.Max(-2, x0) + 1.5, bar.Top + 1.5, Math.Max(0, Math.Min(w + 2, x1) - Math.Max(-2, x0) - 3), bar.Height - 3);
                dc.DrawRoundedRectangle(null, new Pen(accentLine, 2) { DashStyle = DashStyles.Dash }, outline, 5, 5);
            }

            if (Math.Abs(part.Speed - 1) < 1e-9) continue;
            var text = new FormattedText(SpeedLabel(part.Speed), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                BadgeFace, 10.5, onAccent, pixelsPerDip);
            var badge = new Rect(0, 0, text.Width + 10, text.Height + 2);
            var visible0 = Math.Max(0, x0);
            var visible1 = Math.Min(w, x1);
            if (visible1 - visible0 < badge.Width + 4) continue;
            badge.X = visible0 + 14;
            badge.Y = bar.Top + 4;
            dc.DrawRoundedRectangle(accent, null, badge, 6, 6);
            dc.DrawText(text, new Point(badge.X + 5, badge.Y + 1));
        }
    }

    public static string SpeedLabel(double speed) => speed.ToString("0.##", CultureInfo.InvariantCulture) + "×";

    private static void DrawHandle(DrawingContext dc, Rect rect, Brush fill, Brush grip)
    {
        dc.DrawRoundedRectangle(fill, null, rect, 4, 4);
        var cx = rect.X + rect.Width / 2;
        var cy = rect.Y + rect.Height / 2;
        dc.DrawRoundedRectangle(grip, null, new Rect(cx - 2.5, cy - 6, 1.5, 12), 0.75, 0.75);
        dc.DrawRoundedRectangle(grip, null, new Rect(cx + 1, cy - 6, 1.5, 12), 0.75, 0.75);
    }

    private DragMode HitTestHandles(double x)
    {
        if (Duration <= 0) return DragMode.None;
        var inCenter = TimeToX(InPoint) + HandleWidth / 2;
        var outCenter = TimeToX(OutPoint) - HandleWidth / 2;
        var dIn = Math.Abs(x - inCenter);
        var dOut = Math.Abs(x - outCenter);
        var reach = HandleWidth / 2 + HitSlop;
        if (dIn > reach && dOut > reach) return DragMode.None;
        if (Math.Abs(dIn - dOut) < 0.5) return x >= (inCenter + outCenter) / 2 ? DragMode.Out : DragMode.In;
        return dIn < dOut ? DragMode.In : DragMode.Out;
    }

    private double? SplitAt(double x)
    {
        if (Parts is not { Count: > 1 } parts) return null;
        for (var i = 0; i < parts.Count - 1; i++)
        {
            if (Math.Abs(TimeToX(parts[i].End) - x) <= 5) return parts[i].End;
        }

        return null;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Duration <= 0) return;

        var x = e.GetPosition(this).X;
        if (e.ClickCount == 2 && SplitAt(x) is { } split)
        {
            SplitDoubleClicked?.Invoke(split);
            e.Handled = true;
            return;
        }

        _drag = HitTestHandles(x);
        if (_drag == DragMode.None)
        {
            _drag = DragMode.Scrub;
            TimelineEvents.RaiseSeek(this, XToTime(x), exact: false);
        }

        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var x = e.GetPosition(this).X;

        if (_drag == DragMode.None)
        {
            Cursor = HitTestHandles(x) != DragMode.None || SplitAt(x) is not null ? Cursors.SizeWE : Cursors.Hand;
            return;
        }

        var t = XToTime(x);
        switch (_drag)
        {
            case DragMode.In:
                var newIn = Math.Clamp(t, 0, Math.Max(0, OutPoint - MinSelection));
                SetCurrentValue(InPointProperty, newIn);
                TimelineEvents.RaiseSeek(this, newIn, exact: false);
                break;
            case DragMode.Out:
                var newOut = Math.Clamp(t, Math.Min(Duration, InPoint + MinSelection), Duration);
                SetCurrentValue(OutPointProperty, newOut);
                TimelineEvents.RaiseSeek(this, newOut, exact: false);
                break;
            case DragMode.Scrub:
                TimelineEvents.RaiseSeek(this, t, exact: false);
                break;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_drag == DragMode.None) return;

        var final = _drag switch
        {
            DragMode.In => InPoint,
            DragMode.Out => OutPoint,
            _ => XToTime(e.GetPosition(this).X),
        };
        _drag = DragMode.None;
        ReleaseMouseCapture();
        TimelineEvents.RaiseSeek(this, final, exact: true);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = DragMode.None;
    }
}
