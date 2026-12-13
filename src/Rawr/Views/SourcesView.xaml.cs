using System.Windows;
using System.Windows.Controls;

namespace Rawr.Views;

public partial class SourcesView : UserControl
{
    public SourcesView()
    {
        InitializeComponent();
    }

    public SceneView Scene => SceneEditor;

    public void ShowAudio() => AudioTab.IsChecked = true;

    internal void DebugOpenAddMenu() => AudioEditor.DebugOpenAddMenu();

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        if (SceneEditor is null || AudioEditor is null) return;
        var audio = AudioTab.IsChecked == true;
        SceneEditor.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        AudioEditor.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
    }
}
