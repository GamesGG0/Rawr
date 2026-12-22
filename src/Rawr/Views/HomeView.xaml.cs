using System.IO;
using System.Windows;
using System.Windows.Controls;
using Rawr.Core.Localization;
using Rawr.Services;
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
            Loc.Instance.LanguageChanged += Update;
            Update();
        };
        Unloaded += (_, _) =>
        {
            var app = App.Instance;
            app.Clips.Changed -= Update;
            app.RecorderStatusChanged -= Update;
            Loc.Instance.LanguageChanged -= Update;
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

        var recent = clips.Gallery.Take(RecentCount).ToList();
        RecentList.ItemsSource = recent;
        RecentEmpty.Text = Loc.F("home.recent.empty", app.HotkeyText);
        RecentEmpty.Visibility = recent.Count == 0 && clips.IsLoaded ? Visibility.Visible : Visibility.Collapsed;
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
