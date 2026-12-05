using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Rawr.Core.Clips;
using Rawr.Core.Localization;
using Rawr.Core.Settings;
using Rawr.Core.Streak;
using Rawr.ViewModels;

namespace Rawr.Views;

public partial class SummaryView : UserControl
{
    public SummaryView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var app = App.Instance;
            app.Clips.Changed += Update;
            app.StreakChanged += Update;
            app.RecorderStatusChanged += Update;
            Loc.Instance.LanguageChanged += Update;
            Themes.ThemeManager.Changed += Update;
            Update();
        };
        Unloaded += (_, _) =>
        {
            var app = App.Instance;
            app.Clips.Changed -= Update;
            app.StreakChanged -= Update;
            app.RecorderStatusChanged -= Update;
            Loc.Instance.LanguageChanged -= Update;
            Themes.ThemeManager.Changed -= Update;
        };
    }

    private const int ActivityDays = 14;
    private const int MaxSources = 5;
    private int _sourcesVersion;

    private void Update()
    {
        var clips = App.Instance.Clips;
        var culture = Loc.Instance.Culture;
        ClipCount.Text = clips.All.Count.ToString(culture);
        var weekStart = DateTime.Today.AddDays(-6);
        WeekCount.Text = clips.All.Count(c => c.File.Created >= weekStart).ToString(culture);
        var (number, unit) = SplitSize(clips.TotalBytes);
        SpaceUsed.Text = number;
        SpaceUnit.Text = $"{unit} {Loc.T("home.stat.space")}";
        FavoriteCount.Text = clips.All.Count(c => c.IsFavorite).ToString(culture);

        UpdateActivity();
        UpdateStreak();
        UpdateStorage();
        UpdateHighlights();
        UpdateSetup();
        _ = UpdateSourcesAsync();
    }

    private void UpdateActivity()
    {
        var culture = Loc.Instance.Culture;
        var today = DateTime.Today;
        var first = today.AddDays(-(ActivityDays - 1));
        var counts = Enumerable.Range(0, ActivityDays)
            .Select(i => first.AddDays(i))
            .Select(day => (Day: day, Count: App.Instance.Clips.All.Count(c => c.File.Created.Date == day)))
            .ToList();
        var max = Math.Max(1, counts.Max(c => c.Count));
        var total = counts.Sum(c => c.Count);
        ActivityTotal.Text = total == 1 ? Loc.T("summary.activity.total.one") : Loc.F("summary.activity.total", total);

        var accent = (Brush)FindResource("AccentBrush");
        var empty = (Brush)FindResource("SurfaceAltBrush");
        var muted = (Brush)FindResource("TextMutedBrush");
        var accentText = (Brush)FindResource("AccentTextBrush");
        ActivityChart.Children.Clear();
        foreach (var (day, count) in counts)
        {
            var isToday = day == today;
            var cell = new Grid
            {
                Margin = new Thickness(3, 0, 3, 0),
                Background = Brushes.Transparent,
                ToolTip = $"{day.ToString("D", culture)} · {(count == 1 ? Loc.T("summary.activity.day.one") : Loc.F("summary.activity.day", count))}",
            };
            cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            cell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            if (count > 0)
            {
                column.Children.Add(new TextBlock
                {
                    Text = count.ToString(culture),
                    FontSize = 11,
                    Foreground = muted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 3),
                });
            }

            column.Children.Add(new Border
            {
                Height = count == 0 ? 4 : 8 + 76.0 * count / max,
                CornerRadius = new CornerRadius(4),
                Background = count == 0 ? empty : accent,
            });
            cell.Children.Add(column);

            var label = new TextBlock
            {
                Text = day.Day.ToString(culture),
                FontSize = 11,
                FontWeight = isToday ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = isToday ? accentText : muted,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0),
            };
            Grid.SetRow(label, 1);
            cell.Children.Add(label);
            ActivityChart.Children.Add(cell);
        }
    }

    private async Task UpdateSourcesAsync()
    {
        var version = ++_sourcesVersion;
        var paths = App.Instance.Clips.All.Select(c => c.FilePath).ToList();
        var sources = await Task.Run(() => paths.Select(ClipSourceStore.Read).OfType<ClipSource>().ToList());
        if (version != _sourcesVersion) return;

        var groups = sources
            .GroupBy(s => (s.Kind, Name: s.Kind == ClipSourceKind.Screen ? Loc.F("summary.sources.screen", s.Name) : s.Name))
            .Select(g => (g.Key.Kind, g.Key.Name, Count: g.Count()))
            .OrderByDescending(g => g.Count)
            .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxSources)
            .ToList();

        SourceList.Children.Clear();
        SourceEmpty.Visibility = groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (groups.Count == 0) return;

        var max = groups[0].Count;
        var accent = (Brush)FindResource("AccentBrush");
        var track = (Brush)FindResource("SurfaceAltBrush");
        var muted = (Brush)FindResource("TextMutedBrush");
        foreach (var (kind, name, count) in groups)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition());
            row.RowDefinitions.Add(new RowDefinition());

            var glyph = new TextBlock
            {
                Text = kind switch
                {
                    ClipSourceKind.Game => "",
                    ClipSourceKind.Window => "",
                    _ => "",
                },
                FontFamily = (FontFamily)FindResource("IconFont"),
                Foreground = muted,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var title = new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis };
            var number = new TextBlock { Text = count.ToString(Loc.Instance.Culture), Foreground = muted, Margin = new Thickness(10, 0, 0, 0) };
            var bar = new Grid { Height = 4, Margin = new Thickness(0, 6, 0, 0) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(count, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(max - count, GridUnitType.Star) });
            var fill = new Border { Background = accent, CornerRadius = new CornerRadius(2) };
            var rest = new Border { Background = track, CornerRadius = new CornerRadius(2) };
            Grid.SetColumn(rest, 1);
            bar.Children.Add(fill);
            bar.Children.Add(rest);

            Grid.SetColumn(title, 1);
            Grid.SetColumn(number, 2);
            Grid.SetRow(bar, 1);
            Grid.SetColumn(bar, 1);
            Grid.SetColumnSpan(bar, 2);
            row.Children.Add(glyph);
            row.Children.Add(title);
            row.Children.Add(number);
            row.Children.Add(bar);
            SourceList.Children.Add(row);
        }
    }

    private void UpdateHighlights()
    {
        var all = App.Instance.Clips.All;
        HighlightList.Children.Clear();
        HighlightEmpty.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (all.Count == 0) return;

        var newest = all.MaxBy(c => c.File.Created)!;
        var biggest = all.MaxBy(c => c.File.Size)!;
        var oldest = all.MinBy(c => c.File.Created)!;
        AddHighlight("summary.newest", newest, ClipItemViewModel.RelativeDate(newest.File.Created));
        AddHighlight("summary.biggest", biggest, EditorViewModel.FormatSize(biggest.File.Size));
        AddHighlight("summary.oldest", oldest, ClipItemViewModel.RelativeDate(oldest.File.Created));
    }

    private void AddHighlight(string labelKey, ClipItemViewModel clip, string detail)
    {
        var muted = (Brush)FindResource("TextMutedBrush");
        var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var label = new TextBlock { Text = Loc.T(labelKey), Foreground = muted, VerticalAlignment = VerticalAlignment.Top };
        var link = new Button
        {
            Style = (Style)FindResource("LinkButton"),
            Content = clip.Name,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = Loc.T("gallery.edit.tip"),
        };
        var path = clip.FilePath;
        link.Click += (_, _) => App.Instance.ShowEditor(path);
        var info = new StackPanel();
        info.Children.Add(link);
        info.Children.Add(new TextBlock { Text = detail, Foreground = muted, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(info, 1);
        row.Children.Add(label);
        row.Children.Add(info);
        HighlightList.Children.Add(row);
    }

    private void UpdateSetup()
    {
        var app = App.Instance;
        var recorder = app.Settings.Recorder;
        var resolution = recorder.Resolution == RecordingResolution.Native
            ? Loc.T("settings.resolution.native")
            : $"{recorder.TargetHeight}p";
        var quality = Loc.T(recorder.Quality switch
        {
            RecordingQuality.High => "editor.quality.high",
            RecordingQuality.Normal => "editor.quality.normal",
            _ => "editor.quality.light",
        }).ToLower(Loc.Instance.Culture);
        var encoder = app.Recorder?.EncoderDescription is { Length: > 0 } description
            ? description
            : Loc.T(recorder.Encoder == RecordingEncoder.Cpu ? "settings.encoder.cpu" : "settings.encoder.auto");
        var sound = recorder.StartSoundPreset switch
        {
            SoundPreset.None => Loc.T("settings.sound.none"),
            SoundPreset.Custom => Path.GetFileName(recorder.StartSoundPath) ?? Loc.T("settings.sound.custom"),
            _ => new ViewModels.SoundSlot(Services.ClipSound.Start, recorder.StartSoundPreset, null).Selected.Name,
        };
        var autoQuality = !recorder.AutoAdjustQuality
            ? Loc.T("summary.off")
            : app.Recorder?.LoweredSummary is { } lowered ? Loc.F("summary.setup.lowered", lowered) : Loc.T("summary.on");

        SetupGrid.Children.Clear();
        AddSetup("summary.setup.hotkey", app.HotkeyText);
        AddSetup("settings.clipLength", Utils.TimeFormat.Spoken(TimeSpan.FromSeconds(recorder.SecondsBefore)));
        AddSetup("settings.video", Loc.F("summary.setup.videoValue", resolution, recorder.Fps, quality));
        AddSetup("settings.encoder", encoder);
        AddSetup("settings.soundStart", recorder.PlaySounds ? sound : Loc.T("summary.off"));
        AddSetup("summary.setup.autoQuality", autoQuality);
    }

    private void AddSetup(string labelKey, string value)
    {
        var cell = new StackPanel { Margin = new Thickness(0, 0, 16, 14) };
        cell.Children.Add(new TextBlock { Text = Loc.T(labelKey), Style = (Style)FindResource("StatLabel") });
        cell.Children.Add(new TextBlock
        {
            Text = value,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = value,
        });
        SetupGrid.Children.Add(cell);
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e) => App.Instance.ShowSettings();

    private void UpdateStreak()
    {
        var data = App.Instance.Settings.Streak;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var streak = StreakTracker.DisplayStreak(data, today);
        StreakCount.Text = streak.ToString(Loc.Instance.Culture);
        StreakLabel.Text = Loc.T(streak == 1 ? "home.streak.day" : "home.streak.days");
        StreakBest.Text = Loc.F("home.streak.best", Math.Max(data.Best, streak));
        SiestaText.Text = "Zz  " + Loc.F("home.siestas", StreakTracker.AvailableSiestas(data, today), StreakTracker.MaxSiestas);

        var letters = Loc.T("home.weekdays").Split(',');
        WeekGrid.Children.Clear();
        var accent = (Brush)FindResource("AccentBrush");
        var onAccent = (Brush)FindResource("OnAccentBrush");
        var muted = (Brush)FindResource("TextMutedBrush");
        var surface = (Brush)FindResource("SurfaceAltBrush");
        var stroke = (Brush)FindResource("StrokeBrush");
        var index = 0;
        foreach (var (day, status) in StreakTracker.Week(data, today))
        {
            var box = new Border
            {
                Height = 34,
                Margin = new Thickness(0, 0, index < 6 ? 6 : 0, 0),
                CornerRadius = new CornerRadius(8),
                ToolTip = day.ToString("D", Loc.Instance.Culture),
            };
            var label = new TextBlock
            {
                Text = status == StreakDay.Siesta ? "Zz" : letters.ElementAtOrDefault(index) ?? string.Empty,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            switch (status)
            {
                case StreakDay.Active:
                    box.Background = accent;
                    label.Foreground = onAccent;
                    break;
                case StreakDay.Siesta:
                    box.Background = surface;
                    label.Foreground = accent;
                    break;
                case StreakDay.Today:
                    box.BorderBrush = accent;
                    box.BorderThickness = new Thickness(1.5);
                    label.Foreground = accent;
                    break;
                case StreakDay.Missed:
                    box.Background = surface;
                    label.Foreground = muted;
                    label.Opacity = 0.6;
                    break;
                default:
                    box.BorderBrush = stroke;
                    box.BorderThickness = new Thickness(1);
                    label.Foreground = muted;
                    break;
            }

            box.Child = label;
            WeekGrid.Children.Add(box);
            index++;
        }
    }

    private void UpdateStorage()
    {
        var app = App.Instance;
        var used = app.Clips.TotalBytes;
        var limit = ClipStorage.GigabytesToBytes(app.Settings.Recorder.StorageLimitGb);
        var usedText = EditorViewModel.FormatSize(used);

        DriveInfo? drive = null;
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(app.Settings.Recorder.ResolvedClipsFolder));
            if (!string.IsNullOrEmpty(root)) drive = new DriveInfo(root);
            if (drive is { IsReady: false }) drive = null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            drive = null;
        }

        if (limit > 0)
        {
            StorageBar.Value = Math.Clamp(used / (double)limit, 0, 1);
            StorageText.Text = Loc.F("home.storage.limit", usedText, EditorViewModel.FormatSize(limit));
        }
        else
        {
            StorageBar.Value = drive is null ? 0 : Math.Clamp(used / (double)Math.Max(1, drive.TotalSize), 0, 1);
            StorageText.Text = Loc.F("home.storage.noLimit", usedText);
        }

        DiskText.Text = drive is null
            ? string.Empty
            : Loc.F("home.storage.disk", drive.Name.TrimEnd('\\').TrimEnd(':'), EditorViewModel.FormatSize(drive.AvailableFreeSpace));
        var count = app.Clips.All.Count;
        AverageText.Text = count == 0 ? string.Empty : Loc.F("summary.average", EditorViewModel.FormatSize(used / count));
    }

    private static (string Number, string Unit) SplitSize(long bytes)
    {
        var text = EditorViewModel.FormatSize(bytes);
        var space = text.LastIndexOf(' ');
        return space > 0 ? (text[..space], text[(space + 1)..]) : (text, string.Empty);
    }
}
