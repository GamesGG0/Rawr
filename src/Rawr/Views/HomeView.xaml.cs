using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Rawr.Core.Clips;
using Rawr.Core.Localization;
using Rawr.Core.Streak;
using Rawr.Services;
using Rawr.ViewModels;
using Microsoft.Win32;

namespace Rawr.Views;

public partial class HomeView : UserControl
{
    private const int RecentCount = 6;

    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var app = App.Instance;
            app.Clips.Changed += Update;
            app.RecorderStatusChanged += Update;
            app.StreakChanged += Update;
            Loc.Instance.LanguageChanged += Update;
            Themes.ThemeManager.Changed += Update;
            Update();
        };
        Unloaded += (_, _) =>
        {
            var app = App.Instance;
            app.Clips.Changed -= Update;
            app.RecorderStatusChanged -= Update;
            app.StreakChanged -= Update;
            Loc.Instance.LanguageChanged -= Update;
            Themes.ThemeManager.Changed -= Update;
        };
    }

    private void Update()
    {
        var app = App.Instance;
        var settings = app.Settings;
        var clips = app.Clips;

        var seconds = settings.Recorder.SecondsBefore + settings.Recorder.SecondsAfter;
        SaveNowSub.Text = Loc.F("home.quick.save.sub", app.HotkeyText, seconds);
        SaveNowButton.IsEnabled = app.Recorder?.State == RecorderState.Recording;

        var recent = clips.All.Take(RecentCount).ToList();
        RecentList.ItemsSource = recent;
        RecentEmpty.Text = Loc.F("home.recent.empty", app.HotkeyText);
        RecentEmpty.Visibility = recent.Count == 0 && clips.IsLoaded ? Visibility.Visible : Visibility.Collapsed;

        var culture = Loc.Instance.Culture;
        ClipCount.Text = clips.All.Count.ToString(culture);
        var (number, unit) = SplitSize(clips.TotalBytes, culture);
        SpaceUsed.Text = number;
        SpaceUnit.Text = $"{unit} {Loc.T("home.stat.space")}";
        FavoriteCount.Text = clips.All.Count(c => c.IsFavorite).ToString(culture);

        UpdateStreak();
        UpdateStorage();
    }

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
                Height = 30,
                Margin = new Thickness(0, 0, index < 6 ? 5 : 0, 0),
                CornerRadius = new CornerRadius(7),
                ToolTip = day.ToString("D", Loc.Instance.Culture),
            };
            var label = new TextBlock
            {
                Text = status == StreakDay.Siesta ? "Zz" : letters.ElementAtOrDefault(index) ?? string.Empty,
                FontSize = 11.5,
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
    }

    private static (string Number, string Unit) SplitSize(long bytes, CultureInfo culture)
    {
        var text = EditorViewModel.FormatSize(bytes);
        var space = text.LastIndexOf(' ');
        return space > 0 ? (text[..space], text[(space + 1)..]) : (text, string.Empty);
    }

    private void OnSaveNowClick(object sender, RoutedEventArgs e) => App.Instance.SaveClipNow();

    private void OnOpenClipClick(object sender, RoutedEventArgs e)
    {
        var folder = App.Instance.Clips.Folder;
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("dialog.open.title"),
            Filter = Loc.T("dialog.open.filter"),
            InitialDirectory = Directory.Exists(folder) ? folder : null,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) App.Instance.ShowEditor(dialog.FileName);
    }

    private void OnFolderClick(object sender, RoutedEventArgs e) => App.Instance.OpenClipsFolder();

    private void OnSeeAllClick(object sender, RoutedEventArgs e) => App.Instance.ShowShell(ShellPage.Clips);
}
