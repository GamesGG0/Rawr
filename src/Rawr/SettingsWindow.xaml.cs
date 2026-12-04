using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Rawr.Core.Localization;
using Rawr.Services;
using Rawr.Utils;
using Rawr.ViewModels;
using Microsoft.Win32;

namespace Rawr;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;
    private bool _saved;

    public SettingsWindow()
    {
        InitializeComponent();
        var app = App.Instance;
        _vm = new SettingsViewModel(app.Settings, app.HotkeyText);
        DataContext = _vm;
        RefreshLinkedFolders();

        var recorder = app.Recorder;
        _vm.DesktopDevices = SettingsViewModel.WithDefault(
            recorder?.ListDesktopDevices().Select(d => new DeviceOption(d.Id, d.Name)) ?? [], _vm.DesktopAudioDevice);
        _vm.Microphones = SettingsViewModel.WithDefault(
            recorder?.ListMicrophones().Select(d => new DeviceOption(d.Id, d.Name)) ?? [], _vm.MicrophoneDevice);
        _vm.EncoderInfo = string.IsNullOrEmpty(recorder?.EncoderDescription) ? string.Empty : Loc.F("encoder.using", recorder.EncoderDescription);

        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.ApplyDarkTitleBar(this);
    }

    private void OnHotkeyClick(object sender, RoutedEventArgs e)
    {
        _vm.CapturingTimelapseHotkey = false;
        _vm.CapturingHotkey = true;
        App.Instance.SuspendHotkey();
        Keyboard.Focus(HotkeyButton);
    }

    private void OnTimelapseHotkeyClick(object sender, RoutedEventArgs e)
    {
        _vm.CapturingHotkey = false;
        _vm.CapturingTimelapseHotkey = true;
        App.Instance.SuspendHotkey();
        Keyboard.Focus(TimelapseHotkeyButton);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_vm.CapturingHotkey && !_vm.CapturingTimelapseHotkey) return;
        e.Handled = true;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            EndHotkeyCapture();
            return;
        }

        if (HotkeyGesture.IsModifierKey(key)) return;
        var gesture = new HotkeyGesture(Keyboard.Modifiers, key).ToString();
        if (_vm.CapturingTimelapseHotkey) _vm.TimelapseHotkey = gesture;
        else _vm.Hotkey = gesture;
        EndHotkeyCapture();
    }

    private void EndHotkeyCapture()
    {
        _vm.CapturingHotkey = false;
        _vm.CapturingTimelapseHotkey = false;
        App.Instance.ResumeHotkey();
    }

    private void OnBrowseFolderClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Loc.T("settings.dialog.folder"), InitialDirectory = _vm.ClipsFolder };
        if (dialog.ShowDialog(this) == true) _vm.ClipsFolder = dialog.FolderName;
    }

    private async void OnBrowseSoundClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = Loc.T("settings.dialog.sound"), Filter = Loc.T("settings.dialog.sound.filter") };
        if (dialog.ShowDialog(this) != true) return;

        var kind = Kind(sender);
        var error = await Sounds.PrepareAsync(dialog.FileName);
        if (error is not null)
        {
            _vm.SoundError = Loc.F("settings.soundFailed", Path.GetFileName(dialog.FileName), error);
            return;
        }

        _vm.SoundError = null;
        SetSound(kind, dialog.FileName);
    }

    private static SoundService Sounds => App.Instance.Sounds ?? (_fallbackSounds ??= new SoundService());

    private static SoundService? _fallbackSounds;

    private void OnResetSoundClick(object sender, RoutedEventArgs e)
    {
        SetSound(Kind(sender), null);
    }

    private void OnTestSoundClick(object sender, RoutedEventArgs e)
    {
        var kind = Kind(sender);
        var path = kind switch
        {
            ClipSound.Start => _vm.Recorder.StartSoundPath,
            ClipSound.Saved => _vm.Recorder.SavedSoundPath,
            _ => _vm.Recorder.StartupSoundPath,
        };
        Sounds.Play(kind, path, _vm.SoundVolume);
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        _saved = true;
        _vm.ApplyTo(App.Instance.Settings);
        Close();
        await App.Instance.ApplySettingsAsync();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        _vm.UpdateStatus = Loc.T("settings.updates.checking");
        var update = await App.Instance.Updates.CheckAsync();
        _vm.UpdateStatus = update is null
            ? Loc.T(App.Instance.Updates.LastChecked is null ? "settings.updates.failed" : "settings.updates.none")
            : Loc.F("settings.updates.found", update.Version.ToString(3));
        if (update is not null) await App.Instance.InstallUpdateAsync();
    }

    private void RefreshLinkedFolders() => LinkedFolders.ItemsSource = App.Instance.Settings.LinkedClipFolders.ToList();

    private void OnImportClick(object sender, RoutedEventArgs e)
    {
        new ImportWindow { Owner = this }.ShowDialog();
        RefreshLinkedFolders();
    }

    private async void OnUnlinkClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string folder) return;
        var settings = App.Instance.Settings;
        settings.LinkedClipFolders.RemoveAll(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));
        settings.Save();
        RefreshLinkedFolders();
        await App.Instance.Clips.RefreshAsync();
    }

    private void OnOpenReportsClick(object sender, RoutedEventArgs e)
    {
        var folder = App.Instance.Reporter?.Folder;
        if (folder is null) return;
        Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_vm.CapturingHotkey || _vm.CapturingTimelapseHotkey) EndHotkeyCapture();
        if (!_saved) _vm.Cancel();
    }

    private void SetSound(ClipSound kind, string? path)
    {
        switch (kind)
        {
            case ClipSound.Start:
                _vm.SetStartSound(path);
                break;
            case ClipSound.Saved:
                _vm.SetSavedSound(path);
                break;
            default:
                _vm.SetStartupSound(path);
                break;
        }
    }

    private static ClipSound Kind(object sender) => ((sender as FrameworkElement)?.Tag as string) switch
    {
        "start" => ClipSound.Start,
        "saved" => ClipSound.Saved,
        _ => ClipSound.Startup,
    };
}
