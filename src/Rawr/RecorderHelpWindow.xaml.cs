using System.Diagnostics;
using System.IO;
using System.Windows;
using Rawr.Core;
using Rawr.Core.Diagnostics;
using Rawr.Core.Localization;
using Rawr.Services;
using Rawr.Utils;

namespace Rawr;

public partial class RecorderHelpWindow : Window
{
    private static readonly RecorderProblemKind[] Kinds = Enum.GetValues<RecorderProblemKind>();

    private readonly RecorderProblem _problem;
    private bool _busy;

    public RecorderHelpWindow(RecorderProblem problem)
    {
        InitializeComponent();
        _problem = problem;
        Show(problem);
        App.Instance.Recorder!.StateChanged += OnRecorderStateChanged;
        Closed += (_, _) => App.Instance.Recorder!.StateChanged -= OnRecorderStateChanged;
    }

    public static string Key(RecorderProblemKind kind) => kind switch
    {
        RecorderProblemKind.VcRuntimeMissing => "vc",
        RecorderProblemKind.EngineFilesMissing => "engine",
        RecorderProblemKind.MediaFeaturesMissing => "media",
        RecorderProblemKind.WindowsFileMissing => "winfile",
        RecorderProblemKind.GraphicsFailed => "gpu",
        RecorderProblemKind.EncoderFailed => "encoder",
        RecorderProblemKind.FolderBlocked => "folder",
        RecorderProblemKind.DiskFull => "disk",
        _ => "unknown",
    };

    public static string TitleOf(RecorderProblemKind kind) => Loc.T($"help.{Key(kind)}.title");

    private static RecorderHelpWindow? _open;

    public static void Open(Window? owner)
    {
        if (_open is not null)
        {
            _open.Activate();
            return;
        }

        var recorder = App.Instance.Recorder;
        if (recorder is null) return;
        var problem = recorder.Problem ?? new RecorderProblem(RecorderProblemKind.Unknown, recorder.Error ?? string.Empty, recorder.Error ?? string.Empty, null);
        var window = new RecorderHelpWindow(problem);
        _open = window;
        window.Closed += (_, _) => _open = null;
        if (owner is { IsVisible: true })
        {
            window.Owner = owner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.ShowInTaskbar = true;
        }

        window.Show();
        window.Activate();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    private void Show(RecorderProblem problem)
    {
        var key = Key(problem.Kind);
        TitleText.Text = Loc.T($"help.{key}.title");
        BodyText.Text = Loc.T($"help.{key}.body");
        if (problem.MissingFile is { } file)
        {
            MissingText.Text = Loc.F("help.missingFile", file);
            MissingText.Visibility = Visibility.Visible;
        }

        StepsList.ItemsSource = Loc.T($"help.{key}.steps")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select((text, i) => new Step($"{i + 1}.", text))
            .ToArray();
        FixButton.Content = Loc.T($"help.{key}.action");
        DetailsText.Text = string.IsNullOrWhiteSpace(problem.Details) ? problem.Message : problem.Details;
        OthersList.ItemsSource = Kinds.Where(k => k != problem.Kind && k != RecorderProblemKind.Unknown)
            .Select(k => new Other(TitleOf(k), Loc.T($"help.{Key(k)}.short")))
            .ToArray();
    }

    private async void OnFixClick(object sender, RoutedEventArgs e)
    {
        switch (_problem.Kind)
        {
            case RecorderProblemKind.VcRuntimeMissing:
                await InstallRuntimeAsync();
                break;
            case RecorderProblemKind.EngineFilesMissing:
                UpdateService.OpenPage($"https://github.com/{UpdateService.Repository}/releases/latest");
                break;
            case RecorderProblemKind.MediaFeaturesMissing:
                UpdateService.OpenPage("ms-settings:optionalfeatures");
                break;
            case RecorderProblemKind.WindowsFileMissing:
                UpdateService.OpenPage("ms-settings:windowsupdate");
                break;
            case RecorderProblemKind.GraphicsFailed:
                UpdateService.OpenPage("ms-settings:display-advancedgraphics");
                break;
            case RecorderProblemKind.EncoderFailed:
            case RecorderProblemKind.FolderBlocked:
                App.Instance.ShowSettings();
                break;
            case RecorderProblemKind.DiskFull:
                UpdateService.OpenPage("ms-settings:storagesense");
                break;
            default:
                UpdateService.OpenPage($"https://github.com/{UpdateService.Repository}/issues/new");
                break;
        }
    }

    private async Task InstallRuntimeAsync()
    {
        if (_busy) return;
        _busy = true;
        FixButton.IsEnabled = false;
        RetryButton.IsEnabled = false;
        SetStatus(Loc.F("help.vc.downloading", 0));
        var progress = new Progress<double>(p =>
        {
            var percent = (int)Math.Round(p * 100);
            SetStatus(percent >= 100 ? Loc.T("help.vc.running") : Loc.F("help.vc.downloading", percent));
        });

        var (result, error) = await VcRuntimeInstaller.InstallAsync(progress);
        _busy = false;
        FixButton.IsEnabled = true;
        RetryButton.IsEnabled = true;
        if (_open is not null && _open != this) return;
        switch (result)
        {
            case VcRuntimeResult.Installed:
                SetStatus(Loc.T("help.vc.done"));
                Retry();
                break;
            case VcRuntimeResult.RestartNeeded:
                SetStatus(Loc.T("help.vc.restart"));
                Retry();
                break;
            case VcRuntimeResult.Cancelled:
                SetStatus(Loc.T("help.vc.cancelled"));
                break;
            default:
                SetStatus(Loc.F("help.vc.failed", error ?? string.Empty));
                UpdateService.OpenPage(VcRuntimeInstaller.DownloadUrl);
                break;
        }
    }

    private void OnRetryClick(object sender, RoutedEventArgs e)
    {
        SetStatus(Loc.T("help.retrying"));
        Retry();
    }

    private static void Retry()
    {
        var recorder = App.Instance.Recorder;
        if (recorder is null || recorder.State is RecorderState.Starting or RecorderState.Recording) return;
        App.Instance.ToggleRecording();
    }

    private void OnRecorderStateChanged()
    {
        var recorder = App.Instance.Recorder;
        if (recorder is null) return;
        if (recorder.State == RecorderState.Recording)
        {
            SetStatus(Loc.T("help.fixed"));
        }
        else if (recorder.State == RecorderState.Error && StatusText.Visibility == Visibility.Visible && !_busy)
        {
            SetStatus(Loc.T("help.stillFailing"));
            if (recorder.Problem is { } problem)
            {
                DetailsText.Text = string.IsNullOrWhiteSpace(problem.Details) ? problem.Message : problem.Details;
            }
        }
    }

    private void SetStatus(string text)
    {
        StatusText.Text = text;
        StatusText.Visibility = Visibility.Visible;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText($"{TitleText.Text}{Environment.NewLine}{DetailsText.Text}");
            CopyButton.Content = Loc.T("help.copied");
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not copy the error: {ex.Message}");
        }
    }

    private void OnLogsClick(object sender, RoutedEventArgs e)
    {
        var folder = Path.Combine(AppPaths.Local, "logs");
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not open the logs folder: {ex.Message}");
        }
    }

    private void OnDetailsClick(object sender, RoutedEventArgs e)
    {
        var show = DetailsText.Visibility != Visibility.Visible;
        DetailsText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        DetailsToggle.Content = Loc.T(show ? "help.details.hide" : "help.details.show");
    }

    private void OnOthersClick(object sender, RoutedEventArgs e)
    {
        var show = OthersList.Visibility != Visibility.Visible;
        OthersList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        OthersToggle.Content = Loc.T(show ? "help.others.hide" : "help.others.show");
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

#if DEBUG
    internal static async Task DebugScreenshotAsync(string path, bool expand)
    {
        var recorder = App.Instance.Recorder;
        for (var i = 0; i < 300 && recorder is { State: not RecorderState.Error }; i++) await Task.Delay(100);
        Log.Info($"DEBUG recorder state: {recorder?.State} {recorder?.Problem?.Kind} {recorder?.Problem?.MissingFile}");
        App.Instance.ShowShell();
        await Task.Delay(1500);
        if (Application.Current.Windows.OfType<ShellWindow>().FirstOrDefault() is { } shell)
        {
            EditorView.CaptureWindow(shell, Path.ChangeExtension(path, ".shell.png"));
        }

        Open(null);
        if (_open is not { } window) return;
        if (expand)
        {
            window.OnDetailsClick(window, new RoutedEventArgs());
            window.OnOthersClick(window, new RoutedEventArgs());
        }

        await Task.Delay(1200);
        EditorView.CaptureWindow(window, path);
    }
#endif

    private sealed record Step(string Number, string Text);

    private sealed record Other(string Title, string Fix);
}
