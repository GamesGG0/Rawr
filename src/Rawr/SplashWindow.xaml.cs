using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Rawr.Core.Localization;

namespace Rawr;

public partial class SplashWindow : Window
{
    private readonly TaskCompletionSource _answered = new();
    private double _progress;

    public SplashWindow(string? userName)
    {
        InitializeComponent();
        if (userName is null)
        {
            GreetingPanel.Visibility = Visibility.Collapsed;
            AskPanel.Visibility = Visibility.Visible;
            Loaded += (_, _) => NameBox.Focus();
        }
        else
        {
            GreetingText.Text = string.IsNullOrWhiteSpace(userName) ? Loc.T("splash.greeting") : Loc.F("splash.greeting.named", userName.Trim());
            _answered.TrySetResult();
        }

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is not System.Windows.Controls.TextBox) DragMove();
        };
    }

    public string? EnteredName { get; private set; }

    public Task Answered => _answered.Task;

    public void Report(string step, double progress)
    {
        StepText.Text = step;
        _progress = Math.Max(_progress, Math.Clamp(progress, 0, 1));
        var target = _progress * (ProgressFill.Parent is FrameworkElement track ? track.ActualWidth : 380);
        ProgressFill.BeginAnimation(WidthProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    public async Task FadeOutAsync()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        var done = new TaskCompletionSource();
        fade.Completed += (_, _) => done.TrySetResult();
        BeginAnimation(OpacityProperty, fade);
        await done.Task;
        Close();
    }

    private void Answer(string name)
    {
        EnteredName = name.Trim();
        AskPanel.IsEnabled = false;
        GreetingText.Text = string.IsNullOrEmpty(EnteredName) ? Loc.T("splash.greeting") : Loc.F("splash.greeting.named", EnteredName);
        AskPanel.Visibility = Visibility.Collapsed;
        GreetingPanel.Visibility = Visibility.Visible;
        _answered.TrySetResult();
    }

#if DEBUG
    internal void AnswerForDebug(string name)
    {
        if (!_answered.Task.IsCompleted) Answer(name);
    }
#endif

    private void OnContinueClick(object sender, RoutedEventArgs e) => Answer(NameBox.Text);

    private void OnSkipClick(object sender, RoutedEventArgs e) => Answer(string.Empty);

    private void OnNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Answer(NameBox.Text);
    }
}
