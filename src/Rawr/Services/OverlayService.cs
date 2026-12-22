using System.Windows.Media;
using Rawr.Core.Localization;

namespace Rawr.Services;

public sealed class OverlayService
{
    private static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan WarningHoldTime = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan QuickFade = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan CountdownFade = TimeSpan.FromMilliseconds(1200);

    private OverlayWindow? _window;
    private int _generation;

    public bool Enabled { get; set; } = true;

    public bool VisibleInCaptures
    {
        get => !OverlayWindow.ExcludeFromCapture;
        set
        {
            OverlayWindow.ExcludeFromCapture = !value;
            _window?.ApplyCaptureMode();
        }
    }

    public void ShowReady() => Show(Loc.T("overlay.ready.title"), Loc.T("overlay.ready.sub"), OverlayIcon.Cat);

    public void ShowWarning(string title, string subtitle) => Show(title, subtitle, OverlayIcon.Warning, hold: WarningHoldTime);

    public void ShowGame(ImageSource? icon) => Show(Loc.T("overlay.game.title"), Loc.T("overlay.game.sub"), OverlayIcon.Game, icon);

    public void ShowScreen() => Show(Loc.T("overlay.screen.title"), Loc.T("overlay.screen.sub"), OverlayIcon.Screen);

    public void ShowLongRecordingStarted(string hotkey, double seconds) =>
        Show(Loc.T("long.started.title"), Loc.F("long.started.sub", hotkey, seconds), OverlayIcon.Timelapse);

    public void ShowLongRecordingSaved(TimeSpan length) =>
        Show(Loc.T("long.saved.title"), Utils.TimeFormat.Spoken(length), OverlayIcon.Check);

    public void ShowTimelapseStarted(string hotkey) =>
        Show(Loc.T("timelapse.started.title"), Loc.F("timelapse.started.sub", hotkey), OverlayIcon.Timelapse);

    public void ShowTimelapseSaved(TimeSpan real, TimeSpan result) =>
        Show(Loc.T("timelapse.saved.title"), Loc.F("timelapse.saved.sub", Utils.TimeFormat.Spoken(real), Utils.TimeFormat.Spoken(result)), OverlayIcon.Timelapse);

    public void ShowScreenshotSaved() =>
        Show(Loc.T("screenshot.saved.title"), Loc.T("screenshot.saved.sub"), OverlayIcon.Screen);

    public void ShowSaved(uint height)
    {
        var subtitle = height >= 2160 ? Loc.T("overlay.saved.real4k") : Loc.F("overlay.saved.sub", $"{height}p");
        Show(Loc.T("overlay.saved.title"), subtitle, OverlayIcon.Check);
    }

    public async void ShowCountdown(int seconds)
    {
        if (!Enabled) return;
        var generation = ++_generation;
        var window = EnsureWindow();
        window.SetContent(Loc.T("overlay.gotcha.title"), string.Empty, OverlayIcon.Cat);
        window.FadeIn();

        await Task.Delay(1000);
        for (var i = 0; i < 3; i++)
        {
            if (generation != _generation) return;
            window.SetSubtitle(Loc.F("overlay.countdown", seconds - i));
            await Task.Delay(1000);
        }

        if (generation == _generation) await window.FadeOutAsync(CountdownFade);
    }

    private async void Show(string title, string subtitle, OverlayIcon icon, ImageSource? gameIcon = null, TimeSpan? hold = null)
    {
        if (!Enabled) return;
        var generation = ++_generation;
        var window = EnsureWindow();
        window.SetContent(title, subtitle, icon, gameIcon);
        window.FadeIn();

        await Task.Delay(hold ?? HoldTime);
        if (generation == _generation) await window.FadeOutAsync(QuickFade);
    }

    private OverlayWindow EnsureWindow() => _window ??= new OverlayWindow();
}
