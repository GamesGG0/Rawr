using System.IO;
using System.Windows;
using Microsoft.Win32;
using Rawr.Core.Diagnostics;
using Rawr.Core.Import;
using Rawr.Core.Localization;
using Rawr.Utils;

namespace Rawr;

public partial class ImportWindow : Window
{
    private readonly CancellationTokenSource _cancel = new();
    private IReadOnlyList<string> _medalDatabases = [];
    private ImportScan? _scan;
    private string? _folder;
    private bool _running;
    private bool _finished;

    public ImportWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
    }

    public bool Imported { get; private set; }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    private async Task LoadAsync()
    {
        _medalDatabases = MedalImport.FindDatabases();
        ModeMove.IsChecked = true;
        if (_medalDatabases.Count > 0) FromMedal.IsChecked = true;
        else
        {
            FromMedal.IsEnabled = false;
            FromFolder.IsChecked = true;
        }

        await RescanAsync();
    }

    private async void OnSourceChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) await RescanAsync();
    }

    private void OnModeChanged(object sender, RoutedEventArgs e) => UpdateHints();

    private async void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Loc.T("import.pickFolder") };
        if (dialog.ShowDialog(this) != true) return;
        _folder = dialog.FolderName;
        FromFolder.IsChecked = true;
        await RescanAsync();
    }

    private async Task RescanAsync()
    {
        var medal = FromMedal.IsChecked == true;
        BrowseButton.Visibility = medal ? Visibility.Collapsed : Visibility.Visible;
        _scan = null;
        if (!medal && _folder is null)
        {
            SourceText.Text = Loc.T("import.pickFolder.hint");
            UpdateHints();
            return;
        }

        SourceText.Text = Loc.T("import.scanning");
        ImportButton.IsEnabled = false;
        var folder = _folder;
        var databases = _medalDatabases;
        _scan = await Task.Run(() => medal ? MedalImport.Scan(databases) : FolderImport.Scan(folder!));
        var bytes = await Task.Run(() => _scan.Clips.Sum(c => c.Size));
        SourceText.Text = _scan.Clips.Count == 0
            ? Loc.T("import.none")
            : Loc.F("import.found", _scan.Clips.Count, ClipImporter.Describe(bytes), string.Join(", ", _scan.Folders),
                _scan.Clips.Count(c => c.Title is not null));
        UpdateHints();
    }

    private void UpdateHints()
    {
        var move = ModeMove.IsChecked == true;
        var program = FromMedal.IsChecked == true ? "Medal" : Loc.T("import.oldProgram");
        ModeHint.Text = move
            ? Loc.F("import.move.hint", App.Instance.Settings.Recorder.ResolvedClipsFolder, program)
            : Loc.F("import.link.hint", program);
        RemoveLeftovers.Visibility = CleanupHint.Visibility = move ? Visibility.Visible : Visibility.Collapsed;
        ImportButton.IsEnabled = !_running && _scan is { Clips.Count: > 0 };
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        if (_finished)
        {
            Close();
            return;
        }

        if (_scan is not { Clips.Count: > 0 } scan) return;
        _running = true;
        ImportButton.IsEnabled = false;
        FromMedal.IsEnabled = FromFolder.IsEnabled = ModeMove.IsEnabled = ModeLink.IsEnabled = BrowseButton.IsEnabled = RemoveLeftovers.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        ProgressText.Text = Loc.T("import.working");
        var move = ModeMove.IsChecked == true;
        var cleanup = RemoveLeftovers.IsChecked == true;
        var target = App.Instance.Settings.Recorder.ResolvedClipsFolder;
        var progress = new Progress<double>(p =>
        {
            Progress.Value = p;
            ProgressText.Text = Loc.F("import.progress", (int)Math.Round(p * scan.Clips.Count), scan.Clips.Count);
        });

        try
        {
            var result = await Task.Run(() => move
                ? ClipImporter.Move(scan.Clips, target, cleanup, progress, _cancel.Token)
                : ClipImporter.Link(scan.Clips, progress, _cancel.Token));

            var settings = App.Instance.Settings;
            if (!move)
            {
                foreach (var folder in scan.Folders)
                {
                    if (!settings.LinkedClipFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) settings.LinkedClipFolders.Add(folder);
                }
            }

            App.Instance.Clips.AddFavorites(scan.Clips
                .Where(c => c.Favorite && result.Paths.ContainsKey(c.Path))
                .Select(c => result.Paths[c.Path]));
            settings.Save();
            await App.Instance.Clips.RefreshAsync();

            Imported = true;
            ProgressText.Text = result.Failed == 0
                ? Loc.F("import.done", result.Imported, ClipImporter.Describe(result.Bytes))
                : Loc.F("import.donePartly", result.Imported, result.Failed);
        }
        catch (OperationCanceledException)
        {
            ProgressText.Text = Loc.T("import.cancelled");
            Imported = true;
            await App.Instance.Clips.RefreshAsync();
        }
        catch (Exception ex)
        {
            Log.Error("Clip import failed", ex);
            ProgressText.Text = Loc.F("import.failed", ex.Message);
        }
        finally
        {
            _running = false;
            _finished = true;
            CancelButton.Visibility = Visibility.Collapsed;
            ImportButton.Content = Loc.T("common.close");
            ImportButton.IsEnabled = true;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            _cancel.Cancel();
            return;
        }

        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_running)
        {
            _cancel.Cancel();
            e.Cancel = true;
        }

        base.OnClosing(e);
    }
}
