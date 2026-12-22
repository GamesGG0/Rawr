using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Rawr.Core.Diagnostics;
using Rawr.Core.Localization;
using Rawr.ViewModels;

namespace Rawr.Views;

public partial class ClipCard : UserControl
{
    private static readonly TimeSpan PreviewDelay = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan PreviewLength = TimeSpan.FromSeconds(10);

    private readonly DispatcherTimer _hover = new() { Interval = PreviewDelay };
    private ClipItemViewModel? _observed;
    private MediaElement? _preview;
    private Window? _previewWindow;

    public ClipCard()
    {
        InitializeComponent();
        Loaded += (_, _) => Attach(DataContext as ClipItemViewModel);
        Unloaded += (_, _) => Attach(null);
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) StopPreview();
        };
        _hover.Tick += (_, _) => StartPreview();
        DataContextChanged += (_, e) =>
        {
            if (IsLoaded) Attach(e.NewValue as ClipItemViewModel);
        };
        Card.MouseEnter += (_, _) =>
        {
            UpdateChrome();
            _hover.Start();
        };
        Card.MouseLeave += (_, _) =>
        {
            UpdateChrome();
            StopPreview();
        };
        Card.PreviewMouseLeftButtonDown += (_, e) => _pressed = OnControl(e.OriginalSource) ? null : e.GetPosition(Card);
        Card.PreviewMouseLeftButtonUp += (_, _) => _pressed = null;
        Card.PreviewMouseMove += OnDragMove;
    }

    private Point? _pressed;

    // The buttons and the name box keep their own mouse gestures.
    private bool OnControl(object source)
    {
        for (var node = source as DependencyObject; node is not null && node != Card; node = VisualTreeHelper.GetParent(node))
        {
            if (node is System.Windows.Controls.Primitives.ButtonBase or TextBox) return true;
        }

        return false;
    }

    private void OnDragMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
        var moved = e.GetPosition(Card) - from;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        _pressed = null;
        if (Item is not { } item || !File.Exists(item.FilePath)) return;
        StopPreview();

        // Copy only: dropping on a folder must never move the clip out of the library.
        DragDrop.DoDragDrop(Card, new DataObject(DataFormats.FileDrop, new[] { item.FilePath }), DragDropEffects.Copy);
    }

    private void StartPreview()
    {
        _hover.Stop();
        if (Item?.IsImage == true || !App.Instance.Settings.HoverPreviews || _preview is not null || NameBox.IsVisible || Item is not { } item || !File.Exists(item.FilePath)) return;

        var preview = new MediaElement
        {
            LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Close,
            Stretch = Stretch.UniformToFill,
            Volume = Math.Clamp(App.Instance.Settings.EditorVolume / 100, 0, 1),
            Opacity = 0,
            Source = new Uri(item.FilePath),
        };
        var start = TimeSpan.Zero;
        preview.MediaOpened += (_, _) =>
        {
            if (preview.NaturalDuration.HasTimeSpan && preview.NaturalDuration.TimeSpan > PreviewLength)
            {
                start = preview.NaturalDuration.TimeSpan - PreviewLength;
            }

            preview.Position = start;
            preview.Opacity = 1;
        };
        preview.MediaEnded += (_, _) =>
        {
            preview.Position = start;
            preview.Play();
        };
        preview.MediaFailed += (_, e) =>
        {
            Log.Warn($"Could not preview {Path.GetFileName(item.FilePath)}: {e.ErrorException.Message}");
            StopPreview();
        };

        _preview = preview;
        PreviewHost.Children.Add(preview);
        _previewWindow = Window.GetWindow(this);
        if (_previewWindow is not null) _previewWindow.Deactivated += OnWindowDeactivated;
        preview.Play();
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => StopPreview();

    private void StopPreview()
    {
        _hover.Stop();
        if (_previewWindow is not null) _previewWindow.Deactivated -= OnWindowDeactivated;
        _previewWindow = null;
        if (_preview is not { } preview) return;
        _preview = null;
        preview.Close();
        PreviewHost.Children.Remove(preview);
    }

    private ClipItemViewModel? Item => DataContext as ClipItemViewModel;

    private void Attach(ClipItemViewModel? item)
    {
        StopPreview();
        if (_observed is not null) _observed.PropertyChanged -= OnItemChanged;
        _observed = item;
        if (item is not null) item.PropertyChanged += OnItemChanged;

        var clips = App.Instance.Clips;
        if (item is null) clips.Hide(this);
        else clips.Show(this, item);
        UpdateChrome();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ClipItemViewModel.IsFavorite)) UpdateChrome();
    }

    private void UpdateChrome()
    {
        var hover = Card.IsMouseOver;
        var favorite = Item?.IsFavorite == true;
        Card.BorderBrush = (System.Windows.Media.Brush)FindResource(hover ? "AccentBrush" : "StrokeBrush");
        Actions.Visibility = hover ? Visibility.Visible : Visibility.Hidden;
        FavoriteButton.Visibility = hover || favorite ? Visibility.Visible : Visibility.Hidden;
        Star.Text = favorite ? "" : "";
        Star.Foreground = favorite ? (System.Windows.Media.Brush)FindResource("AccentTextBrush") : System.Windows.Media.Brushes.White;
    }

    private void OnCardClick(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled || NameBox.IsVisible) return;
        StopPreview();
        if (Item is not { } item) return;
        if (item.IsImage) OpenImage(item.FilePath);
        else App.Instance.ShowEditor(item.FilePath);
    }

    private static void OpenImage(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            Log.Warn($"Could not open {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    private void OnNameClick(object sender, MouseButtonEventArgs e)
    {
        if (Item is not { } item) return;
        e.Handled = true;
        StopPreview();
        NameBox.Text = item.Name;
        NameText.Visibility = Visibility.Hidden;
        NameBox.Visibility = Visibility.Visible;
        NameBox.Focus();
        NameBox.SelectAll();
    }

#if DEBUG
    internal void DebugBeginRename() => OnNameClick(NameText, new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
#endif

    private async void OnNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await CommitRenameAsync();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            EndRename();
        }
    }

    private async void OnNameLostFocus(object sender, KeyboardFocusChangedEventArgs e) => await CommitRenameAsync();

    private async Task CommitRenameAsync()
    {
        if (!NameBox.IsVisible || Item is not { } item) return;
        var name = NameBox.Text;
        EndRename();
        await App.Instance.Clips.RenameAsync(item, name);
    }

    private void EndRename()
    {
        NameBox.Visibility = Visibility.Collapsed;
        NameText.Visibility = Visibility.Visible;
    }

    private void OnFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (Item is { } item) App.Instance.Clips.ToggleFavorite(item);
    }

    private void OnShowInFolderClick(object sender, RoutedEventArgs e)
    {
        if (Item is { } item) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.FilePath}\"") { UseShellExecute = true });
    }

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (Item is not { } item) return;
        StopPreview();

        var settings = App.Instance.Settings;
        if (settings.ConfirmClipDelete)
        {
            if (!ConfirmWindow.Ask(Window.GetWindow(this), Loc.T("confirm.delete.title"), Loc.F("confirm.delete.body", Path.GetFileName(item.FilePath)),
                    Loc.T("confirm.delete.accept"), out var dontAsk)) return;
            if (dontAsk)
            {
                settings.ConfirmClipDelete = false;
                settings.Save();
            }
        }

        await App.Instance.Clips.DeleteAsync(item);
    }
}
