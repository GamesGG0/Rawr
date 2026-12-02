using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Rawr.Core.Localization;
using Rawr.Core.Settings;
using Rawr.Services;
using Rawr.Themes;
using Rawr.Utils;
using Screen = System.Windows.Forms.Screen;

namespace Rawr;

public partial class CaptureSourceWindow : Window
{
    private const int MaxScreens = 2;

    private readonly RecorderSettings _settings;
    private readonly Screen[] _screens = Screen.AllScreens;
    private readonly List<string> _chosen;
    private OpenWindow? _window;
    private bool _ready;

    public CaptureSourceWindow(RecorderSettings settings)
    {
        InitializeComponent();
        _settings = settings.Clone();

        _chosen = RecorderService.ChosenScreens(_settings).Select(s => s.DeviceName).ToList();
        AutoGameFocus.IsChecked = _settings.AutoGameFocus;
        SideBySide.IsChecked = _settings.Arrangement == ScreenArrangement.SideBySide;
        Stacked.IsChecked = _settings.Arrangement == ScreenArrangement.Stacked;
        ModeWindow.IsChecked = _settings.UsesWindow;
        ModeScreens.IsChecked = !_settings.UsesWindow;
        LoadWindows();

        _ready = true;
        Refresh();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    public void ApplyTo(RecorderSettings target)
    {
        target.AutoGameFocus = AutoGameFocus.IsChecked == true;
        target.Arrangement = Stacked.IsChecked == true ? ScreenArrangement.Stacked : ScreenArrangement.SideBySide;

        var primary = Screen.PrimaryScreen?.DeviceName;
        target.Screens = _chosen.Count == 1 && string.Equals(_chosen[0], primary, StringComparison.OrdinalIgnoreCase) ? [] : [.. _chosen];

        target.RecordWindow = ModeWindow.IsChecked == true && _window is not null;
        if (_window is { } window)
        {
            target.WindowExecutable = window.ExePath;
            target.WindowTitle = window.Title;
            target.WindowClass = window.WindowClass;
        }
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void OnRefreshWindowsClick(object sender, RoutedEventArgs e) => LoadWindows();

    private void OnWindowSelected(object sender, SelectionChangedEventArgs e)
    {
        if (WindowList.SelectedItem is OpenWindow window) _window = window;
        if (_ready) Refresh();
    }

    private void LoadWindows()
    {
        var windows = OpenWindows.List().ToList();
        var current = _window ?? (_settings.WindowExecutable is { } exe
            ? new OpenWindow(_settings.WindowTitle ?? string.Empty, _settings.WindowClass ?? string.Empty, exe)
            {
                AppName = OpenWindows.AppName(exe),
                Icon = OpenWindows.IconOf(exe),
            }
            : null);

        var match = current is null
            ? null
            : windows.FirstOrDefault(w => string.Equals(w.ExePath, current.ExePath, StringComparison.OrdinalIgnoreCase) && w.Title == current.Title)
              ?? windows.FirstOrDefault(w => string.Equals(w.ExePath, current.ExePath, StringComparison.OrdinalIgnoreCase));
        if (current is not null && match is null)
        {
            windows.Insert(0, current);
            match = current;
        }

        WindowList.ItemsSource = windows;
        WindowList.SelectedItem = match;
        _window = match;
    }

    private void OnChanged(object sender, RoutedEventArgs e)
    {
        if (_ready) Refresh();
    }

    private void OnSwapClick(object sender, RoutedEventArgs e)
    {
        if (_chosen.Count < 2) return;
        _chosen.Reverse();
        Refresh();
    }

    private void OnApplyClick(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancelClick(object sender, RoutedEventArgs e) => DialogResult = false;

    private void SelectOnly(string device)
    {
        _chosen.Clear();
        _chosen.Add(device);
        Refresh();
    }

    private void Toggle(string device)
    {
        if (_chosen.Remove(device))
        {
            if (_chosen.Count == 0) _chosen.Add(device);
        }
        else
        {
            _chosen.Add(device);
            if (_chosen.Count > MaxScreens) _chosen.RemoveAt(0);

            var bounds = _screens.ToDictionary(s => s.DeviceName, s => s.Bounds, StringComparer.OrdinalIgnoreCase);
            _chosen.Sort((a, b) =>
            {
                var (ra, rb) = (bounds[a], bounds[b]);
                return ra.Left != rb.Left ? ra.Left.CompareTo(rb.Left) : ra.Top.CompareTo(rb.Top);
            });
        }

        Refresh();
    }

    private void Refresh()
    {
        var windowMode = ModeWindow.IsChecked == true;
        ScreensPanel.Visibility = windowMode ? Visibility.Collapsed : Visibility.Visible;
        WindowPanel.Visibility = windowMode ? Visibility.Visible : Visibility.Collapsed;
        ApplyButton.IsEnabled = !windowMode || _window is not null;
        ArrangementRow.Visibility = _chosen.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        DrawMonitors();
        DrawResult();
    }

    private void DrawMonitors()
    {
        MonitorCanvas.Children.Clear();
        var left = _screens.Min(s => s.Bounds.Left);
        var top = _screens.Min(s => s.Bounds.Top);
        MonitorCanvas.Width = _screens.Max(s => s.Bounds.Right) - left;
        MonitorCanvas.Height = _screens.Max(s => s.Bounds.Bottom) - top;
        var gap = Math.Max(MonitorCanvas.Width, MonitorCanvas.Height) / 90;

        foreach (var screen in _screens)
        {
            var order = _chosen.IndexOf(screen.DeviceName);
            var button = new ToggleButton
            {
                Width = screen.Bounds.Width - gap * 2,
                Height = screen.Bounds.Height - gap * 2,
                IsChecked = order >= 0,
                Cursor = System.Windows.Input.Cursors.Hand,
                Foreground = ThemeBrush(order >= 0 ? "TextBrush" : "TextMutedBrush"),
                Template = MonitorTemplate(),
                Content = MonitorLabel(screen, order),
                ToolTip = Loc.F("capture.screen.tip", ScreenNumber.Of(screen.DeviceName), screen.Bounds.Width, screen.Bounds.Height),
            };
            var device = screen.DeviceName;
            button.Click += (_, _) =>
            {
                if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0) Toggle(device);
                else SelectOnly(device);
            };
            button.MouseRightButtonUp += (_, args) =>
            {
                Toggle(device);
                args.Handled = true;
            };
            Canvas.SetLeft(button, screen.Bounds.Left - left + gap);
            Canvas.SetTop(button, screen.Bounds.Top - top + gap);
            MonitorCanvas.Children.Add(button);
        }
    }

    private FrameworkElement MonitorLabel(Screen screen, int order)
    {
        var scale = screen.Bounds.Height / 150.0;
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock
        {
            Text = ScreenNumber.Of(screen.DeviceName).ToString(Loc.Instance.Culture),
            FontSize = 46 * scale,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"{screen.Bounds.Width}×{screen.Bounds.Height}" + (screen.Primary ? "  ·  " + Loc.T("capture.main") : string.Empty),
            FontSize = 13 * scale,
            Opacity = 0.75,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        if (order >= 0 && _chosen.Count > 1)
        {
            panel.Children.Add(new TextBlock
            {
                Text = Loc.F(order == 0 ? "capture.first" : "capture.second"),
                FontSize = 13 * scale,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4 * scale, 0, 0),
            });
        }

        return panel;
    }

    private static ControlTemplate MonitorTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "Bd");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(28));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(10));
        border.SetValue(Border.BackgroundProperty, ThemeBrush("SurfaceBrush"));
        border.SetValue(Border.BorderBrushProperty, ThemeBrush("StrokeBrush"));
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

        var template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = border };
        var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BackgroundProperty, ThemeBrush("SelectionFillBrush"), "Bd"));
        on.Setters.Add(new Setter(Border.BorderBrushProperty, ThemeBrush("AccentBrush"), "Bd"));
        template.Triggers.Add(on);
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, ThemeBrush("AccentHoverBrush"), "Bd"));
        template.Triggers.Add(hover);
        return template;
    }

    private void DrawResult()
    {
        ApplyTo(_settings);
        var layout = RecorderService.Layout(_settings);

        ResultCanvas.Children.Clear();
        ResultCanvas.Width = layout.Width;
        ResultCanvas.Height = layout.Height;
        var stroke = Math.Max(layout.Width, layout.Height) / 60.0;
        foreach (var placement in layout.Screens)
        {
            var rect = new Border
            {
                Width = placement.Width,
                Height = placement.Height,
                Background = ThemeBrush("SelectionFillBrush"),
                BorderBrush = ThemeBrush("AccentBrush"),
                BorderThickness = new Thickness(stroke),
                Child = new TextBlock
                {
                    Text = _settings.UsesWindow ? "" : ScreenNumber.Of(placement.DeviceName).ToString(Loc.Instance.Culture),
                    FontFamily = _settings.UsesWindow ? (FontFamily)FindResource("IconFont") : FontFamily,
                    FontSize = placement.Height / 2.2,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ThemeBrush("TextBrush"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Canvas.SetLeft(rect, placement.X);
            Canvas.SetTop(rect, placement.Y);
            ResultCanvas.Children.Add(rect);
        }

        ResultText.Text = string.Create(Loc.Instance.Culture, $"{layout.OutputWidth} × {layout.OutputHeight}  ·  {_settings.Fps} fps");
        var notes = new List<string>();
        if (_settings.UsesWindow) notes.Add(Loc.T("capture.result.window"));
        if (layout.LimitedByEncoder) notes.Add(Loc.T("capture.result.limited"));
        if (AutoGameFocus.IsChecked == true) notes.Add(Loc.T("capture.result.game"));
        ResultNote.Text = string.Join(" ", notes);
        ResultNote.Visibility = notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static Brush ThemeBrush(string key) =>
        Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
}
