using Screen = System.Windows.Forms.Screen;

namespace Rawr.Utils;

public static class ScreenNumber
{
    public static int Primary => Of(Screen.PrimaryScreen?.DeviceName);

    public static int Of(string? deviceName)
    {
        var ordered = Screen.AllScreens
            .OrderByDescending(s => s.Primary)
            .ThenBy(s => s.Bounds.Left)
            .ThenBy(s => s.Bounds.Top)
            .ToList();
        var index = ordered.FindIndex(s => string.Equals(s.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? 1 : index + 1;
    }
}
