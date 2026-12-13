using System.Windows;
using Rawr.Core.Localization;
using Rawr.Utils;

namespace Rawr;

public enum UpdateChoice
{
    Later,
    Install,
    Skip,
}

public partial class UpdatePromptWindow : Window
{
    public UpdatePromptWindow(string newVersion, string currentVersion)
    {
        InitializeComponent();
        TitleText.Text = Loc.F("update.prompt.title", newVersion);
        CurrentText.Text = Loc.F("update.prompt.current", currentVersion);
    }

    public UpdateChoice Choice { get; private set; } = UpdateChoice.Later;

    public static UpdateChoice Ask(string newVersion, string currentVersion, Window? owner)
    {
        var window = new UpdatePromptWindow(newVersion, currentVersion);
        if (owner is not null)
        {
            window.Owner = owner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.ShowInTaskbar = true;
        }

        window.ShowDialog();
        return window.Choice;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    private void OnInstallClick(object sender, RoutedEventArgs e) => Finish(UpdateChoice.Install);

    private void OnLaterClick(object sender, RoutedEventArgs e) => Finish(UpdateChoice.Later);

    private void OnSkipClick(object sender, RoutedEventArgs e) => Finish(UpdateChoice.Skip);

    private void Finish(UpdateChoice choice)
    {
        Choice = choice;
        Close();
    }
}
