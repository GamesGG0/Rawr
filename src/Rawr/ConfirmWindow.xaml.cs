using System.Windows;
using System.Windows.Media;
using Rawr.Utils;

namespace Rawr;

public partial class ConfirmWindow : Window
{
    public ConfirmWindow(string title, string body, string accept, bool offerDontAsk)
    {
        InitializeComponent();
        TitleText.Text = title;
        BodyText.Text = body;
        AcceptButton.Content = accept;
        AcceptButton.SetResourceReference(ForegroundProperty, "DangerBrush");
        if (offerDontAsk) DontAskBox.Visibility = Visibility.Visible;
        Loaded += (_, _) => (offerDontAsk ? AcceptButton : CancelButton).Focus();
    }

    public bool DontAskAgain => DontAskBox.IsChecked == true;

    public static bool Ask(Window? owner, string title, string body, string accept) => Show(owner, new ConfirmWindow(title, body, accept, false));

    public static bool Ask(Window? owner, string title, string body, string accept, out bool dontAskAgain)
    {
        var window = new ConfirmWindow(title, body, accept, true);
        var accepted = Show(owner, window);
        dontAskAgain = accepted && window.DontAskAgain;
        return accepted;
    }

    private static bool Show(Window? owner, ConfirmWindow window)
    {
        if (owner is not null) window.Owner = owner;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return window.ShowDialog() == true;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    private void OnAcceptClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
