using System.Windows;
using System.Windows.Media;

namespace Rawr.Controls;

public delegate void SeekRequestedEventHandler(object sender, SeekRequestedEventArgs e);

public sealed class SeekRequestedEventArgs(RoutedEvent routedEvent, double time, bool exact) : RoutedEventArgs(routedEvent)
{
    public double Time { get; } = time;

    public bool Exact { get; } = exact;
}

public static class TimelineEvents
{
    public static readonly RoutedEvent SeekRequestedEvent = EventManager.RegisterRoutedEvent(
        "SeekRequested", RoutingStrategy.Bubble, typeof(SeekRequestedEventHandler), typeof(TimelineEvents));

    public static void RaiseSeek(UIElement source, double time, bool exact) =>
        source.RaiseEvent(new SeekRequestedEventArgs(SeekRequestedEvent, time, exact));
}

internal static class ThemeBrushes
{
    public static Brush Get(FrameworkElement element, string key, Color fallback) =>
        element.TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);
}
