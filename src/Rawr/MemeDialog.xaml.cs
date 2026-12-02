using System.Windows;
using Rawr.Controls;
using Rawr.Core.Diagnostics;
using Rawr.Utils;

namespace Rawr;

public enum MemeKind
{
    NoCodecs,

    NoVideoData,
}

public partial class MemeDialog : Window
{
    private MemeDialog(MemeKind kind, string title, string message, string? details)
    {
        InitializeComponent();
        Caption.Text = kind == MemeKind.NoCodecs
            ? "w-where are all the c-codecs?? i need codecs!"
            : "w-where is all the v-video data?? i need data!";
        TitleText.Text = title;
        MessageText.Text = message;
        if (!string.IsNullOrWhiteSpace(details))
        {
            DetailsText.Text = details;
            DetailsText.Visibility = Visibility.Visible;
        }

        try
        {
            var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/mauzymice.gif"));
            if (resource is not null)
            {
                using var stream = resource.Stream;
                GifAnimation.Play(Animation, stream);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not load the error animation: {ex.Message}");
        }
    }

    public static MemeDialog Present(MemeKind kind, string title, string message, string? details = null, Window? owner = null)
    {
        Log.Warn($"Meme popup ({kind}): {title} — {message} {details}");
        var dialog = new MemeDialog(kind, title, message, details);
        if (owner is { IsVisible: true })
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.Topmost = true;
        }

        dialog.Show();
        dialog.Activate();
        return dialog;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.ApplyDarkTitleBar(this);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
