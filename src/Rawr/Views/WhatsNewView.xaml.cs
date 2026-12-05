using System.Windows;
using System.Windows.Controls;

namespace Rawr.Views;

public partial class WhatsNewView : UserControl
{
    public WhatsNewView()
    {
        InitializeComponent();
    }

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e) => App.Instance.ShowSettings();
}
