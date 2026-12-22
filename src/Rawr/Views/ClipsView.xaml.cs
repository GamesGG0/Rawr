using System.Windows;
using System.Windows.Controls;
using Rawr.Core.Clips;
using Rawr.Core.Localization;
using Rawr.ViewModels;

namespace Rawr.Views;

public partial class ClipsView : UserControl
{
    private const double CardSlotWidth = 276 + 12;
    private const double CardGap = 12;
    private const double ScrollBarWidth = 10;

    private readonly GalleryViewModel _vm = new();

    public ClipsView(bool favoritesOnly)
    {
        FavoritesOnly = favoritesOnly;
        InitializeComponent();
        DataContext = _vm;
        if (favoritesOnly) EmptyIcon.Text = "";

        Loaded += (_, _) =>
        {
            var clips = App.Instance.Clips;
            clips.Changed += Update;
            clips.Notice += OnNotice;
            Loc.Instance.LanguageChanged += Update;
            Update();
        };
        Unloaded += (_, _) =>
        {
            var clips = App.Instance.Clips;
            clips.Changed -= Update;
            clips.Notice -= OnNotice;
            Loc.Instance.LanguageChanged -= Update;
        };
    }

    public bool FavoritesOnly { get; }

    internal GalleryViewModel ViewModel => _vm;

    internal ScrollViewer? Scroller => ClipList.Template.FindName("Scroller", ClipList) as ScrollViewer;

    private void Update()
    {
        var clips = App.Instance.Clips;
        var list = FavoritesOnly ? clips.Favorites : clips.Gallery;
        var scroller = Scroller;
        var offset = scroller?.VerticalOffset ?? 0;
        _vm.SetClips(list);
        if (scroller is not null && offset > 0)
        {
            Dispatcher.BeginInvoke(() => scroller.ScrollToVerticalOffset(offset), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        var settings = App.Instance.Settings.Recorder;
        var limit = ClipStorage.GigabytesToBytes(settings.StorageLimitGb);
        var size = EditorViewModel.FormatSize(list.Sum(c => c.File.Size));
        _vm.Summary = limit > 0 && !FavoritesOnly
            ? Loc.F("gallery.summary.limit", list.Count, size, EditorViewModel.FormatSize(limit))
            : Loc.F("gallery.summary", list.Count, size);
        _vm.EmptyTitle = Loc.T(FavoritesOnly ? "fav.empty.title" : "gallery.empty.title");
        _vm.EmptyBody = FavoritesOnly ? Loc.T("fav.empty.body") : Loc.F("gallery.empty.body", App.Instance.HotkeyText, clips.Folder);
    }

    private void OnNotice(string text, bool isError)
    {
        if (IsVisible) _vm.ShowToast(text, isError);
    }

    private void OnClipListSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var available = ClipList.ActualWidth - ScrollBarWidth;
        _vm.Columns = Math.Max(1, (int)((available + CardGap) / CardSlotWidth));
    }

    private void OnToastCloseClick(object sender, RoutedEventArgs e) => _vm.ShowToast(null);
}
