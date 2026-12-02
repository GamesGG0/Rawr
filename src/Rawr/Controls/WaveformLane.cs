using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Rawr.Controls;

public sealed class WaveformLane : TimelineElement
{
    public static readonly DependencyProperty PeaksProperty = DependencyProperty.Register(
        nameof(Peaks), typeof(IReadOnlyList<float>), typeof(WaveformLane),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty VolumeProperty = DependencyProperty.Register(
        nameof(Volume), typeof(double), typeof(WaveformLane),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsTrackEnabledProperty = DependencyProperty.Register(
        nameof(IsTrackEnabled), typeof(bool), typeof(WaveformLane),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    private bool _scrubbing;

    public WaveformLane()
    {
        Cursor = Cursors.Hand;
    }

    public IReadOnlyList<float>? Peaks
    {
        get => (IReadOnlyList<float>?)GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public double Volume
    {
        get => (double)GetValue(VolumeProperty);
        set => SetValue(VolumeProperty, value);
    }

    public bool IsTrackEnabled
    {
        get => (bool)GetValue(IsTrackEnabledProperty);
        set => SetValue(IsTrackEnabledProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var lane = ThemeBrushes.Get(this, "LaneBrush", Color.FromRgb(0x10, 0x13, 0x18));
        var accent = ThemeBrushes.Get(this, "AccentBrush", Color.FromRgb(0xFF, 0x7E, 0xB6));
        var dim = ThemeBrushes.Get(this, "WaveformDimBrush", Color.FromRgb(0x34, 0x3A, 0x47));
        var muted = ThemeBrushes.Get(this, "WaveformMutedBrush", Color.FromRgb(0x4B, 0x52, 0x62));
        var tick = ThemeBrushes.Get(this, "TickBrush", Color.FromRgb(0x3A, 0x40, 0x4D));

        dc.DrawRoundedRectangle(lane, null, new Rect(0, 0, w, h), 7, 7);

        var peaks = Peaks;
        var mid = h / 2;
        if (peaks is not { Count: > 0 } || Duration <= 0)
        {
            dc.DrawRectangle(tick, null, new Rect(6, Math.Round(mid), Math.Max(0, w - 12), 1));
            return;
        }

        var (viewStart, viewEnd) = View;
        var geometry = BuildWaveform(peaks, Duration, viewStart, viewEnd, w, h, Volume);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawGeometry(dim, null, geometry);

        var xi = Math.Max(0, TimeToX(InPoint));
        var xo = Math.Min(w, TimeToX(OutPoint));
        if (xo > xi)
        {
            dc.PushClip(new RectangleGeometry(new Rect(xi, 0, xo - xi, h)));
            dc.DrawGeometry(IsTrackEnabled ? accent : muted, null, geometry);
            dc.Pop();
        }

        var laneColor = (lane as SolidColorBrush)?.Color ?? Color.FromRgb(0x10, 0x13, 0x18);
        DrawRemovedParts(dc, 0, h, new SolidColorBrush(Color.FromArgb(0xC8, laneColor.R, laneColor.G, laneColor.B)), null);
        dc.Pop();
    }

    private static StreamGeometry BuildWaveform(IReadOnlyList<float> peaks, double duration, double viewStart, double viewEnd,
        double width, double height, double volume)
    {
        var columns = Math.Max(2, (int)Math.Ceiling(width));
        var mid = height / 2;
        var maxAmplitude = Math.Max(1, mid - 4);
        var tops = new Point[columns];
        var perSecond = peaks.Count / Math.Max(1e-9, duration);
        var secondsPerColumn = (viewEnd - viewStart) / columns;

        for (var c = 0; c < columns; c++)
        {
            var t0 = viewStart + c * secondsPerColumn;
            var b0 = (int)Math.Floor(t0 * perSecond);
            var b1 = Math.Max(b0 + 1, (int)Math.Floor((t0 + secondsPerColumn) * perSecond));
            b0 = Math.Max(0, b0);
            float peak = 0;
            for (var b = b0; b < b1 && b < peaks.Count; b++)
            {
                if (peaks[b] > peak) peak = peaks[b];
            }

            var amplitude = Math.Min(1.0, Math.Sqrt(peak) * volume) * maxAmplitude;
            tops[c] = new Point(c * width / (columns - 1), mid - Math.Max(0.75, amplitude));
        }

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(tops[0], isFilled: true, isClosed: true);
            ctx.PolyLineTo(tops.Skip(1).ToList(), isStroked: false, isSmoothJoin: false);
            var bottoms = new List<Point>(columns);
            for (var c = columns - 1; c >= 0; c--) bottoms.Add(new Point(tops[c].X, mid + (mid - tops[c].Y)));
            ctx.PolyLineTo(bottoms, isStroked: false, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Duration <= 0) return;
        _scrubbing = true;
        CaptureMouse();
        TimelineEvents.RaiseSeek(this, XToTime(e.GetPosition(this).X), exact: false);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_scrubbing) TimelineEvents.RaiseSeek(this, XToTime(e.GetPosition(this).X), exact: false);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_scrubbing) return;
        _scrubbing = false;
        ReleaseMouseCapture();
        TimelineEvents.RaiseSeek(this, XToTime(e.GetPosition(this).X), exact: true);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _scrubbing = false;
    }
}
