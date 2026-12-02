using System.Globalization;

namespace Rawr.Utils;

public static class TimeFormat
{
    public static string Format(double seconds, bool centiseconds = true)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
        var totalCs = (long)Math.Round(seconds * 100);
        if (!centiseconds) totalCs = (long)Math.Floor(seconds) * 100;

        var cs = totalCs % 100;
        var totalSeconds = totalCs / 100;
        var s = totalSeconds % 60;
        var totalMinutes = totalSeconds / 60;
        var m = totalMinutes % 60;
        var h = totalMinutes / 60;

        var core = h > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{h}:{m:00}:{s:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{m}:{s:00}");
        return centiseconds ? string.Create(CultureInfo.InvariantCulture, $"{core}.{cs:00}") : core;
    }

    public static string Spoken(TimeSpan time)
    {
        if (time.TotalHours >= 1) return string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours} h {time.Minutes} min");
        if (time.TotalMinutes >= 1) return string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalMinutes} min {time.Seconds} s");
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Max(0, (int)Math.Round(time.TotalSeconds))} s");
    }

    public static string Ruler(double seconds, double step) => step switch
    {
        < 0.1 => Format(seconds),
        < 1 => Format(seconds)[..^1],
        _ => Format(seconds, centiseconds: false),
    };
}
