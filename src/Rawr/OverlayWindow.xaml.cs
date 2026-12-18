using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Rawr.Core.Diagnostics;

namespace Rawr;

public enum OverlayIcon
{
    Cat,
    Screen,
    Check,
    Game,
    Timelapse,
    Warning,
}

public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20;
    private const int WsExToolWindow = 0x80;
    private const int WsExNoActivate = 0x08000000;
    private const uint WdaNone = 0;
    private const uint WdaExcludeFromCapture = 0x11;

    public OverlayWindow()
    {
        InitializeComponent();
    }

    public static bool ExcludeFromCapture { get; set; } = true;

    public void SetContent(string title, string subtitle, OverlayIcon icon, ImageSource? gameIcon = null)
    {
        TitleText.Text = title;
        SubtitleText.Text = subtitle;
        SubtitleText.Visibility = string.IsNullOrEmpty(subtitle) ? Visibility.Collapsed : Visibility.Visible;

        var showGame = icon == OverlayIcon.Game && gameIcon is not null;
        GameIcon.Source = showGame ? gameIcon : null;
        GameIconHost.Visibility = showGame ? Visibility.Visible : Visibility.Collapsed;
        CatIcon.Visibility = icon == OverlayIcon.Cat || (icon == OverlayIcon.Game && !showGame) ? Visibility.Visible : Visibility.Collapsed;
        GlyphIcon.Visibility = icon is OverlayIcon.Screen or OverlayIcon.Check or OverlayIcon.Timelapse or OverlayIcon.Warning ? Visibility.Visible : Visibility.Collapsed;
        if (CatIcon.Visibility == Visibility.Visible) IconBox.Background = System.Windows.Media.Brushes.Transparent;
        else if (icon == OverlayIcon.Warning) IconBox.Background = new SolidColorBrush(Utils.AppIcon.Overload);
        else IconBox.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "AccentBrush");
        if (icon == OverlayIcon.Warning) GlyphIcon.Foreground = System.Windows.Media.Brushes.Black;
        else GlyphIcon.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "OnAccentBrush");
        GlyphIcon.Text = icon switch
        {
            OverlayIcon.Screen => "",
            OverlayIcon.Timelapse => "\uE916",
            OverlayIcon.Warning => "\uE7BA",
            _ => "",
        };
    }

    public void SetSubtitle(string subtitle)
    {
        SubtitleText.Text = subtitle;
        SubtitleText.Visibility = Visibility.Visible;
    }

    public void FadeIn()
    {
        PlaceTopLeft();
        if (!IsVisible) Show();
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    public Task FadeOutAsync(TimeSpan duration)
    {
        var done = new TaskCompletionSource();
        var fade = new DoubleAnimation(0, duration) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        fade.Completed += (_, _) =>
        {
            if (Opacity <= 0.01) Hide();
            done.TrySetResult();
        };
        BeginAnimation(OpacityProperty, fade);
        return done.Task;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GwlExStyle, GetWindowLong(hwnd, GwlExStyle) | WsExTransparent | WsExToolWindow | WsExNoActivate);
        ApplyCaptureMode();
    }

    public void ApplyCaptureMode()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (!SetWindowDisplayAffinity(hwnd, ExcludeFromCapture ? WdaExcludeFromCapture : WdaNone))
        {
            Log.Warn("Could not change the on-screen notice's capture mode (Windows 10 2004+ required).");
        }
    }

    private void PlaceTopLeft()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + 18;
        Top = area.Top + 18;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
}
