using Rawr.Core.Settings;
using Xunit;

namespace Rawr.Core.Tests;

public sealed class HotkeyDefaultsTests
{
    [Fact]
    public void NewSettings_UseF9ForScreenshotsAndF10ForTimelapse()
    {
        var settings = new RecorderSettings();
        settings.ApplyHotkeyDefaults();

        Assert.Equal("F9", settings.ScreenshotHotkey);
        Assert.Equal("F10", settings.TimelapseHotkey);
    }

    [Fact]
    public void ExistingTimelapseOnF9_MovesToF10()
    {
        var settings = new RecorderSettings { TimelapseHotkey = "F9" };
        settings.ApplyHotkeyDefaults();

        Assert.Equal("F10", settings.TimelapseHotkey);
        Assert.Equal("F9", settings.ScreenshotHotkey);
    }

    [Fact]
    public void ClipHotkeyOnF10_KeepsTimelapseOnF9AndLeavesScreenshotsUnset()
    {
        var settings = new RecorderSettings { Hotkey = "F10", TimelapseHotkey = "F9" };
        settings.ApplyHotkeyDefaults();

        Assert.Equal("F9", settings.TimelapseHotkey);
        Assert.Equal(string.Empty, settings.ScreenshotHotkey);
    }

    [Fact]
    public void CustomTimelapseKey_IsKept()
    {
        var settings = new RecorderSettings { TimelapseHotkey = "Ctrl+T" };
        settings.ApplyHotkeyDefaults();

        Assert.Equal("Ctrl+T", settings.TimelapseHotkey);
        Assert.Equal("F9", settings.ScreenshotHotkey);
    }

    [Fact]
    public void ChosenScreenshotKey_IsNeverReplaced()
    {
        var settings = new RecorderSettings { TimelapseHotkey = "F9", ScreenshotHotkey = "F11" };
        settings.ApplyHotkeyDefaults();

        Assert.Equal("F11", settings.ScreenshotHotkey);
        Assert.Equal("F9", settings.TimelapseHotkey);
    }
}
