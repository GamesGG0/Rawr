using System.Reflection;
using System.Windows;
using Rawr.Core.Localization;
using Rawr.Utils;

namespace Rawr;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = Loc.F("about.version", version is null ? "?" : $"{version.Major}.{version.Minor}.{version.Build}");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    private void OnKofiClick(object sender, RoutedEventArgs e) => Services.UpdateService.OpenPage("https://ko-fi.com/panconkisu");

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
