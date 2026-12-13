using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using Rawr.Core.Localization;
using Rawr.Core.Settings;
using Rawr.Recorder;
using Rawr.Services;
using Rawr.ViewModels;

namespace Rawr.Views;

public partial class AudioSourcesView : UserControl
{
    private readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private List<AudioSourceRow> _rows = [];
    private bool _active;

    public AudioSourcesView()
    {
        InitializeComponent();
        _meter.Tick += OnMeterTick;
        _save.Tick += (_, _) =>
        {
            _save.Stop();
            App.Instance.Settings.Save();
        };
    }

    private static RecorderSettings Recorder => App.Instance.Settings.Recorder;

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) Activate();
        else Deactivate();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => Deactivate();

    private void Activate()
    {
        if (_active) return;
        _active = true;
        App.Instance.AudioSettingsChanged += Rebuild;
        Rebuild();
        App.Instance.Recorder?.SetMetering(true);
        _meter.Start();
    }

    private void Deactivate()
    {
        if (!_active) return;
        _active = false;
        App.Instance.AudioSettingsChanged -= Rebuild;
        _meter.Stop();
        App.Instance.Recorder?.SetMetering(false);
        if (_save.IsEnabled)
        {
            _save.Stop();
            App.Instance.Settings.Save();
        }
    }

    private void Rebuild()
    {
        var r = Recorder;
        var rows = new List<AudioSourceRow>();
        if (r.UsesGameAudio || r.CaptureDesktopAudio)
        {
            rows.Add(new AudioSourceRow(AudioKeys.Pc, Loc.T(r.UsesGameAudio ? "track.game" : "track.desktop"),
                Loc.T(r.UsesGameAudio ? "settings.pcAudio.game" : "settings.pcAudio.desktop"), "",
                () => Recorder.DesktopVolume, v => SetVolume(AudioKeys.Pc, v, x => Recorder.DesktopVolume = x)));
        }

        if (r.CaptureMicrophone)
        {
            rows.Add(new AudioSourceRow(AudioKeys.Mic, Loc.T("track.mic"), Loc.T("settings.microphone"), "",
                () => Recorder.MicrophoneVolume, v => SetVolume(AudioKeys.Mic, v, x => Recorder.MicrophoneVolume = x)));
        }

        if (r.CaptureDiscord)
        {
            rows.Add(new AudioSourceRow(AudioKeys.Discord, TrackNames(), Loc.T("settings.discord"), "",
                () => Recorder.DiscordVolume, v => SetVolume(AudioKeys.Discord, v, x => Recorder.DiscordVolume = x)));
        }

        for (var i = 0; i < r.CustomAudio.Count; i++)
        {
            var source = r.CustomAudio[i];
            var key = AudioKeys.Custom(i);
            var row = new AudioSourceRow(key, source.Name, Detail(source), Glyph(source.Kind),
                () => source.Volume, v => SetVolume(key, v, x => source.Volume = x), source);
            row.NameChanged += ScheduleSave;
            row.EnabledChanged += () => _ = ApplyStructureAsync();
            rows.Add(row);
        }

        _rows = rows;
        Rows.ItemsSource = rows;
        AddButton.IsEnabled = r.CustomAudio.Count < CustomAudioSource.MaxSources;
    }

    private static string TrackNames() => Core.Export.TrackNames.Discord;

    private static string Detail(CustomAudioSource source) => source.Kind switch
    {
        CustomAudioKind.Application => source.Target,
        CustomAudioKind.Output => Loc.T("settings.custom.kind.output"),
        _ => Loc.T("settings.custom.kind.input"),
    };

    private static string Glyph(CustomAudioKind kind) => kind switch
    {
        CustomAudioKind.Application => "",
        CustomAudioKind.Output => "",
        _ => "",
    };

    private void SetVolume(string key, double volume, Action<double> store)
    {
        store(volume);
        App.Instance.Recorder?.SetAudioVolume(key, volume);
        ScheduleSave();
    }

    private void ScheduleSave()
    {
        _save.Stop();
        _save.Start();
    }

    private async Task ApplyStructureAsync()
    {
        await App.Instance.ApplySettingsAsync();
    }

    private void OnMeterTick(object? sender, EventArgs e)
    {
        var recorder = App.Instance.Recorder;
        foreach (var row in _rows)
        {
            var target = recorder is null ? 0 : Math.Clamp((recorder.AudioLevelDb(row.Key) + 60) / 60.0, 0, 1);
            if (double.IsNaN(target)) target = 0;
            row.Level = target > row.Level ? target : Math.Max(target, row.Level - 0.06);
        }
    }

    internal void DebugOpenAddMenu() => OnAddClick(AddButton, new RoutedEventArgs());

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        var app = App.Instance;
        var outputs = app.Recorder?.ListDesktopDevices().Select(d => new DeviceOption(d.Id, d.Name)).ToList() ?? [];
        var inputs = app.Recorder?.ListMicrophones().Select(d => new DeviceOption(d.Id, d.Name)).ToList() ?? [];
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };

        var apps = new MenuItem { Header = Loc.T("settings.custom.add.app") };
        var running = OpenWindows.List().GroupBy(w => w.ExeName, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        foreach (var window in running)
        {
            var item = new MenuItem { Header = window.AppName, Icon = window.Icon is null ? null : new Image { Source = window.Icon, Width = 16, Height = 16 } };
            item.Click += (_, _) => _ = AddAsync(CustomAudioKind.Application, window.ExeName, window.AppName);
            apps.Items.Add(item);
        }

        if (running.Count > 0) apps.Items.Add(new Separator());
        var browse = new MenuItem { Header = Loc.T("settings.custom.add.browse") };
        browse.Click += OnBrowseClick;
        apps.Items.Add(browse);
        menu.Items.Add(apps);
        menu.Items.Add(DeviceMenu("settings.custom.add.output", outputs, CustomAudioKind.Output));
        menu.Items.Add(DeviceMenu("settings.custom.add.input", inputs, CustomAudioKind.Input));
        menu.IsOpen = true;
    }

    private MenuItem DeviceMenu(string headerKey, IReadOnlyList<DeviceOption> devices, CustomAudioKind kind)
    {
        var root = new MenuItem { Header = Loc.T(headerKey) };
        foreach (var device in devices)
        {
            var item = new MenuItem { Header = device.Name };
            item.Click += (_, _) => _ = AddAsync(kind, device.Id, device.Name);
            root.Items.Add(item);
        }

        root.IsEnabled = devices.Count > 0;
        return root;
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "*.exe|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        _ = AddAsync(CustomAudioKind.Application, Path.GetFileName(dialog.FileName), OpenWindows.AppName(dialog.FileName));
    }

    private async Task AddAsync(CustomAudioKind kind, string target, string name)
    {
        if (Recorder.CustomAudio.Count >= CustomAudioSource.MaxSources) return;
        Recorder.CustomAudio.Add(new CustomAudioSource { Kind = kind, Target = target, Name = name });
        await ApplyStructureAsync();
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not AudioSourceRow { Custom: { } source }) return;
        Recorder.CustomAudio.Remove(source);
        _ = ApplyStructureAsync();
    }
}
