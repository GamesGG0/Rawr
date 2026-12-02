namespace Rawr.Core.Settings;

public enum ScreenArrangement
{
    SideBySide,
    Stacked,
}

public sealed record ScreenSource(string DeviceName, int Width, int Height);

public sealed record ScreenPlacement(string DeviceName, int X, int Y, int Width, int Height);

public sealed record CanvasLayout(int Width, int Height, IReadOnlyList<ScreenPlacement> Screens, int OutputWidth, int OutputHeight)
{
    public bool LimitedByEncoder { get; init; }
}

public static class ScreenLayout
{
    public const int MaxSide = 4096;

    public const long MaxArea = 4096L * 2304;

    public static CanvasLayout Compute(IReadOnlyList<ScreenSource> screens, ScreenArrangement arrangement, int targetHeight)
    {
        if (screens.Count == 0) throw new ArgumentException("At least one screen is needed.", nameof(screens));

        var placements = new List<ScreenPlacement>();
        int x = 0, y = 0;
        foreach (var screen in screens)
        {
            placements.Add(new ScreenPlacement(screen.DeviceName, x, y, screen.Width, screen.Height));
            if (arrangement == ScreenArrangement.SideBySide) x += screen.Width;
            else y += screen.Height;
        }

        var width = Even(placements.Max(p => p.X + p.Width));
        var height = Even(placements.Max(p => p.Y + p.Height));

        var tallest = screens.Max(s => s.Height);
        var scale = targetHeight > 0 && targetHeight < tallest ? targetHeight / (double)tallest : 1.0;

        var limited = false;
        var sideLimit = MaxSide / (double)Math.Max(width, height);
        var areaLimit = Math.Sqrt(MaxArea / ((double)width * height));
        var encoderLimit = Math.Min(sideLimit, areaLimit);
        if (encoderLimit < scale)
        {
            scale = encoderLimit;
            limited = true;
        }

        return new CanvasLayout(width, height, placements, Even((int)Math.Floor(width * scale)), Even((int)Math.Floor(height * scale)))
        {
            LimitedByEncoder = limited,
        };
    }

    private static int Even(int value) => Math.Max(2, value & ~1);
}
