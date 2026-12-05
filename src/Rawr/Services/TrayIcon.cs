using System.Drawing;
using System.Windows.Forms;
using Rawr.Core.Localization;

namespace Rawr.Services;

public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private Icon _current;
    private Action? _balloonClick;

    public TrayIcon(Icon icon)
    {
        _current = icon;
        _icon = new NotifyIcon { Icon = icon, Text = "Rawr", Visible = true };
        _icon.DoubleClick += (_, _) => OpenHomeRequested?.Invoke();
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

        var menu = new ContextMenuStrip { ShowImageMargin = false };
        var save = menu.Items.Add($"{Loc.T("tray.saveNow")}  ({hotkey})", null, (_, _) => SaveRequested?.Invoke());
        save.Enabled = state == RecorderState.Recording;
        var lapse = menu.Items.Add($"{Loc.T(timelapse ? "tray.timelapse.stop" : "tray.timelapse.start")}  ({timelapseHotkey})", null,
            (_, _) => TimelapseRequested?.Invoke());
        lapse.Enabled = state == RecorderState.Recording || timelapse;
        if (longHotkey is not null || longRecording)
        {
            var longItem = menu.Items.Add($"{Loc.T(longRecording ? "tray.long.stop" : "tray.long.start")}  ({longHotkey})", null,
                (_, _) => LongRecordingRequested?.Invoke());
            longItem.Enabled = state == RecorderState.Recording || longRecording;
        }
        menu.Items.Add(new ToolStripSeparator());
        var gallery = menu.Items.Add(Loc.T("tray.openGallery"), null, (_, _) => OpenGalleryRequested?.Invoke());
        gallery.Font = new Font(gallery.Font, FontStyle.Bold);
        menu.Items.Add(Loc.T("tray.openEditor"), null, (_, _) => OpenEditorRequested?.Invoke());
        menu.Items.Add(Loc.T("tray.openFolder"), null, (_, _) => OpenFolderRequested?.Invoke());
        menu.Items.Add(Loc.T("tray.settings"), null, (_, _) => SettingsRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.T(state is RecorderState.Off or RecorderState.Error ? "tray.resume" : "tray.pause"), null,
            (_, _) => ToggleRecordingRequested?.Invoke());
        menu.Items.Add(Loc.T("tray.exit"), null, (_, _) => ExitRequested?.Invoke());

        var old = _icon.ContextMenuStrip;
        _icon.ContextMenuStrip = menu;
        old?.Dispose();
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
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _current.Dispose();
    }
}
