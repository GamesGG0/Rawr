using System.Drawing;
using System.Windows.Forms;
using Rawr.Core.Localization;

namespace Rawr.Services;

public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private Icon _current;
    private Action? _balloonClick;
    private IReadOnlyList<TrayMenuItem> _items = [];
    private TrayMenuWindow? _menu;

    public TrayIcon(Icon icon)
    {
        _current = icon;
        _icon = new NotifyIcon { Icon = icon, Text = "Rawr", Visible = true };
        _icon.DoubleClick += (_, _) => OpenHomeRequested?.Invoke();
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right) ShowMenu();
        };
        _icon.BalloonTipClicked += (_, _) =>
        {
            var action = _balloonClick;
            _balloonClick = null;
            action?.Invoke();
        };
        _icon.BalloonTipClosed += (_, _) => _balloonClick = null;
    }

    public event Action? SaveRequested;

    public event Action? OpenHomeRequested;

    public event Action? OpenGalleryRequested;

    public event Action? OpenEditorRequested;

    public event Action? OpenFolderRequested;

    public event Action? SettingsRequested;

    public event Action? ToggleRecordingRequested;

    public event Action? ExitRequested;

    public event Action? TimelapseRequested;

    public event Action? LongRecordingRequested;

    public void Update(RecorderState state, string hotkey, int seconds, string? error, bool timelapse = false, string timelapseHotkey = "",
        bool longRecording = false, string? longHotkey = null)
    {
        var status = state switch
        {
            RecorderState.Recording => Loc.F("tray.recording", hotkey, seconds),
            RecorderState.Starting => Loc.T("tray.starting"),
            RecorderState.Error => Loc.F("tray.error", error ?? string.Empty),
            _ => Loc.T("tray.paused"),
        };
        var text = $"Rawr — {status}";
        _icon.Text = text.Length > 127 ? text[..127] : text;

        var items = new List<TrayMenuItem>
        {
            new($"{Loc.T("tray.saveNow")}  ({hotkey})", () => SaveRequested?.Invoke(), state == RecorderState.Recording),
            new($"{Loc.T(timelapse ? "tray.timelapse.stop" : "tray.timelapse.start")}  ({timelapseHotkey})", () => TimelapseRequested?.Invoke(),
                state == RecorderState.Recording || timelapse),
        };
        if (longHotkey is not null || longRecording)
        {
            items.Add(new($"{Loc.T(longRecording ? "tray.long.stop" : "tray.long.start")}  ({longHotkey})", () => LongRecordingRequested?.Invoke(),
                state == RecorderState.Recording || longRecording));
        }

        items.Add(TrayMenuItem.Separator);
        items.Add(new(Loc.T("tray.openGallery"), () => OpenGalleryRequested?.Invoke(), Bold: true));
        items.Add(new(Loc.T("tray.openEditor"), () => OpenEditorRequested?.Invoke()));
        items.Add(new(Loc.T("tray.openFolder"), () => OpenFolderRequested?.Invoke()));
        items.Add(new(Loc.T("tray.settings"), () => SettingsRequested?.Invoke()));
        items.Add(TrayMenuItem.Separator);
        items.Add(new(Loc.T(state is RecorderState.Off or RecorderState.Error ? "tray.resume" : "tray.pause"), () => ToggleRecordingRequested?.Invoke()));
        items.Add(new(Loc.T("tray.exit"), () => ExitRequested?.Invoke()));
        _items = items;
    }

    public void ShowMenu(System.Drawing.Point? at = null)
    {
        if (_menu is { IsLoaded: true }) _menu.Close();
        _menu = new TrayMenuWindow(_items);
        _menu.Closed += (_, _) => _menu = null;
        _menu.ShowAt(at ?? Control.MousePosition);
    }

    public void SetIcon(Icon icon)
    {
        var old = _current;
        _current = icon;
        _icon.Icon = icon;
        old.Dispose();
    }

    public void Notify(string title, string text, Action? onClick = null)
    {
        _balloonClick = onClick;
        _icon.ShowBalloonTip(4000, title, text, ToolTipIcon.None);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _menu?.Close();
        _icon.Dispose();
        _current.Dispose();
    }
}
