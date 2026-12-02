using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Rawr.Controls;
using Rawr.Core.Localization;
using Rawr.Core.Scenes;
using Rawr.Scenes;
using Rawr.Services;
using Rawr.ViewModels;

namespace Rawr.Views;

public partial class SceneView : UserControl
{
    private readonly SceneService _scene;
    private readonly ObservableCollection<LayerRow> _rows = [];
    private readonly List<Action> _numberViews = [];
    private readonly DispatcherTimer _textTimer;
    private readonly DispatcherTimer _commitTimer;
    private readonly PreviewSink _preview;

    private static readonly ObservableCollection<string> _fonts =
        new(Fonts.SystemFontFamilies.Select(f => f.Source).Distinct().OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase));
    private SceneLayer? _layer;
    private bool _loading;
    private bool _selecting;
    private bool _textDirty;

    public SceneView()
    {
        InitializeComponent();
        _scene = App.Instance.Scene;
        _preview = new PreviewSink(Dispatcher, bitmap =>
        {
            if (App.Instance.Recorder?.State == RecorderState.Recording) Canvas.Preview = bitmap;
        });
        LayerList.ItemsSource = _rows;
        _textTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(140), DispatcherPriority.Background, (_, _) => ApplyRichText(commit: false), Dispatcher) { IsEnabled = false };
        _commitTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(700), DispatcherPriority.Background, (_, _) => CommitPending(), Dispatcher) { IsEnabled = false };

        FontBox.ItemsSource = _fonts;

        Canvas.SelectionChanged += layer => Select(layer);
        Canvas.LayerChanging += layer =>
        {
            _scene.Edited(layer, commit: false);
            ShowGeometry();
        };
        Canvas.LayerChanged += layer =>
        {
            _scene.Edited(layer, commit: true);
            Canvas.InvalidateVisual();
            ShowProps();
        };
        Canvas.LayerDoubleClicked += layer =>
        {
            if (layer.Kind != LayerKind.Text) return;
            TextEditor.Focus();
            TextEditor.SelectAll();
        };

        Canvas.LayerPicture = PictureOf;
        SetUpNumbers();
        SetUpColors();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _scene.StructureChanged += OnStructureChanged;
        _scene.HistoryChanged += UpdateHistory;
        App.Instance.RecorderStatusChanged += UpdateRecorder;
        _loading = true;
        EnabledSwitch.IsChecked = _scene.Enabled;
        _loading = false;
        OnStructureChanged();
        UpdateHistory();
        UpdateRecorder();
        if (App.Instance.Recorder is { } recorder) _ = recorder.SetPreviewAsync(_preview.OnFrame, 960);
        Canvas.Focus();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CommitPending();
        _scene.StructureChanged -= OnStructureChanged;
        _scene.HistoryChanged -= UpdateHistory;
        App.Instance.RecorderStatusChanged -= UpdateRecorder;
        if (App.Instance.Recorder is { } recorder) _ = recorder.SetPreviewAsync(null, 0);
        _scene.SaveNow();
    }

    private void UpdateRecorder()
    {
        var (w, h) = _scene.Canvas;
        Canvas.CanvasWidth = w;
        Canvas.CanvasHeight = h;
        CanvasSizeText.Text = Loc.F("scene.canvas", (int)w, (int)h);
        var recorder = App.Instance.Recorder;
        var recording = recorder?.State == RecorderState.Recording;
        Canvas.BrowserUnavailable = recording && !recorder!.BrowserAvailable;
        Canvas.LayersDisabled = !_scene.Enabled;
        Canvas.Message = _scene.Enabled ? Loc.T("scene.preview.off") : Loc.T("scene.preview.disabled");
        Canvas.Preview = recording ? _preview.Bitmap : null;
        Canvas.InvalidateVisual();
        if (_layer?.Kind == LayerKind.Browser) BrowserUnavailable.Visibility = Canvas.BrowserUnavailable ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateHistory()
    {
        UndoButton.IsEnabled = _scene.CanUndo;
        RedoButton.IsEnabled = _scene.CanRedo;
    }

    private void OnStructureChanged()
    {
        var selectedId = _layer?.Id;
        _rows.Clear();
        for (var i = _scene.Layers.Count - 1; i >= 0; i--) _rows.Add(new LayerRow(_scene.Layers[i], this));
        Canvas.Layers = _scene.Layers;
        EmptyState.Visibility = _scene.Layers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Select(_scene.Layers.FirstOrDefault(l => l.Id == selectedId));
        UpdateRecorder();
    }

    private readonly Dictionary<string, (string Key, ImageSource? Picture)> _pictures = [];

    private ImageSource? PictureOf(SceneLayer layer)
    {
        string key;
        switch (layer.Kind)
        {
            case LayerKind.Image when layer.ImagePath is { } path:
                key = path;
                break;
            case LayerKind.Text:
                key = TextLayerRenderer.Hash(layer, 0.5);
                break;
            default:
                return null;
        }

        if (_pictures.TryGetValue(layer.Id, out var cached) && cached.Key == key) return cached.Picture;
        ImageSource? picture = null;
        try
        {
            if (layer.Kind == LayerKind.Text)
            {
                picture = TextLayerRenderer.RenderBitmap(layer, 0.5);
            }
            else if (File.Exists(key))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(key);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = 1280;
                image.EndInit();
                image.Freeze();
                picture = image;
            }
        }
        catch (Exception ex)
        {
            Core.Diagnostics.Log.Warn($"Could not draw scene layer {layer.Name} in the editor: {ex.Message}");
        }

        _pictures[layer.Id] = (key, picture);
        return picture;
    }

    private void Select(SceneLayer? layer)
    {
        if (_selecting) return;
        if (!ReferenceEquals(layer, _layer)) CommitPending();
        _selecting = true;
        try
        {
            _layer = layer;
            Canvas.Selected = layer;
            LayerList.SelectedItem = _rows.FirstOrDefault(r => ReferenceEquals(r.Layer, layer));
            if (LayerList.SelectedItem is not null) LayerList.ScrollIntoView(LayerList.SelectedItem);
        }
        finally
        {
            _selecting = false;
        }

        ShowProps(reloadText: true);
    }

    private void OnLayerListSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_selecting) return;
        Select((LayerList.SelectedItem as LayerRow)?.Layer);
    }

    private void ShowProps(bool reloadText = false)
    {
        var layer = _layer;
        NoSelection.Visibility = layer is null ? Visibility.Visible : Visibility.Collapsed;
        Props.Visibility = layer is null ? Visibility.Collapsed : Visibility.Visible;
        var hasLayer = layer is not null;
        UpButton.IsEnabled = DownButton.IsEnabled = DuplicateButton.IsEnabled = DeleteButton.IsEnabled = hasLayer;
        if (layer is null) return;

        _loading = true;
        try
        {
            if (!NameBox.IsKeyboardFocusWithin) NameBox.Text = layer.Name;
            ShowGeometry();
            OpacitySlider.Value = layer.Opacity * 100;
            FlipXButton.IsChecked = layer.FlipX;
            FlipYButton.IsChecked = layer.FlipY;
            FillButton.Visibility = layer.Kind == LayerKind.Text ? Visibility.Collapsed : Visibility.Visible;

            TextPanel.Visibility = layer.Kind == LayerKind.Text ? Visibility.Visible : Visibility.Collapsed;
            ImagePanel.Visibility = layer.Kind == LayerKind.Image ? Visibility.Visible : Visibility.Collapsed;
            BrowserPanel.Visibility = layer.Kind == LayerKind.Browser ? Visibility.Visible : Visibility.Collapsed;

            switch (layer.Kind)
            {
                case LayerKind.Text:
                    if (reloadText) LoadRichText(layer);
                    if (!_fonts.Contains(layer.FontFamily)) _fonts.Insert(0, layer.FontFamily);
                    FontBox.SelectedItem = layer.FontFamily;
                    AlignLeft.IsChecked = layer.Align == TextAlign.Left;
                    AlignCenter.IsChecked = layer.Align == TextAlign.Center;
                    AlignRight.IsChecked = layer.Align == TextAlign.Right;
                    OutlineColorButton.Color = TextLayerRenderer.Parse(layer.OutlineColor) ?? Colors.Black;
                    OutlineSlider.Value = layer.OutlineWidth;
                    ShadowSwitch.IsChecked = layer.Shadow;
                    BackgroundSwitch.IsChecked = layer.BackgroundColor is not null;
                    BackgroundColorButton.Color = TextLayerRenderer.Parse(layer.BackgroundColor) ?? _lastBackground;
                    UpdateSelectionTools();
                    break;
                case LayerKind.Image:
                    ImageMissing.Visibility = layer.ImagePath is { } path && File.Exists(path) ? Visibility.Collapsed : Visibility.Visible;
                    break;
                case LayerKind.Browser:
                    if (!UrlBox.IsKeyboardFocusWithin) UrlBox.Text = layer.Url ?? string.Empty;
                    if (!CssBox.IsKeyboardFocusWithin) CssBox.Text = layer.Css ?? string.Empty;
                    BrowserUnavailable.Visibility = Canvas.BrowserUnavailable ? Visibility.Visible : Visibility.Collapsed;
                    break;
            }

            foreach (var view in _numberViews) view();
        }
        finally
        {
            _loading = false;
        }
    }

    private void ShowGeometry()
    {
        if (_layer is null) return;
        var was = _loading;
        _loading = true;
        foreach (var view in _numberViews) view();
        RotationSlider.Value = _layer.Rotation;
        _loading = was;
    }

    private CanvasBox Box(SceneLayer layer)
    {
        var (w, h) = _scene.Canvas;
        return SceneGeometry.ToCanvas(layer, w, h);
    }

    private double CanvasScale => _scene.Canvas.Height / SceneGeometry.ReferenceHeight;

    private void SetUpNumbers()
    {
        Number(XBox, l => Box(l).Left, (l, v) =>
        {
            var (w, _) = _scene.Canvas;
            l.CenterX = (v + Box(l).Width / 2) / w;
        }, 1);
        Number(YBox, l => Box(l).Top, (l, v) =>
        {
            var (_, h) = _scene.Canvas;
            l.CenterY = (v + Box(l).Height / 2) / h;
        }, 1);
        Number(WBox, l => Box(l).Width, (l, v) => Resize(l, Math.Max(1, v) / CanvasScale, null), 1);
        Number(HBox, l => Box(l).Height, (l, v) => Resize(l, null, Math.Max(1, v) / CanvasScale), 1);
        Number(RotationBox, l => l.Rotation, (l, v) => l.Rotation = SceneGeometry.NormalizeAngle(v), 1, 1, "°");
        Number(OpacityBox, l => l.Opacity * 100, (l, v) => l.Opacity = Math.Clamp(v, 0, 100) / 100, 1, 0, "%");
        Number(FontSizeBox, l => l.FontSize * CanvasScale, (l, v) =>
        {
            var size = Math.Clamp(v / CanvasScale, 4, 1000);
            l.OutlineWidth *= size / l.FontSize;
            l.FontSize = size;
        }, 1, 0, string.Empty, text: true);
        Number(OutlineBox, l => l.OutlineWidth, (l, v) => l.OutlineWidth = Math.Clamp(v, 0, 200), 1, 0, string.Empty, text: true);
        Number(PageWBox, l => l.PageWidth, (l, v) => l.PageWidth = (int)Math.Clamp(Math.Round(v), 16, 4096), 10);
        Number(PageHBox, l => l.PageHeight, (l, v) => l.PageHeight = (int)Math.Clamp(Math.Round(v), 16, 4096), 10);
    }

    private static void Resize(SceneLayer layer, double? width, double? height)
    {
        var keep = layer.Kind == LayerKind.Text;
        if (width is { } w)
        {
            if (keep && layer.Width > 0) layer.Height *= w / layer.Width;
            layer.Width = w;
        }

        if (height is { } h)
        {
            if (keep && layer.Height > 0) layer.Width *= h / layer.Height;
            layer.Height = h;
        }
    }

    private void Number(TextBox box, Func<SceneLayer, double> get, Action<SceneLayer, double> set, double step, int decimals = 0,
        string suffix = "", bool text = false)
    {
        void Show()
        {
            if (_layer is not null && !box.IsKeyboardFocusWithin) box.Text = SceneNumber.Format(get(_layer), decimals) + suffix;
        }

        void Done(SceneLayer layer)
        {
            if (text) _scene.TextEdited(layer, commit: true);
            else _scene.Edited(layer, commit: true);
            Canvas.InvalidateVisual();
            ShowProps();
        }

        void Apply()
        {
            if (_layer is not { } layer || _loading) return;
            if (SceneNumber.TryParse(box.Text, out var value) && Math.Abs(value - get(layer)) > 0.0001)
            {
                set(layer, value);
                Done(layer);
            }

            box.Text = SceneNumber.Format(get(layer), decimals) + suffix;
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Apply();
                box.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _layer is not null)
            {
                box.Text = SceneNumber.Format(get(_layer), decimals) + suffix;
                box.SelectAll();
                e.Handled = true;
            }
        };
        box.LostKeyboardFocus += (_, _) => Apply();
        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        box.PreviewMouseWheel += (_, e) =>
        {
            if (_layer is not { } layer || !box.IsKeyboardFocusWithin) return;
            var amount = Math.Sign(e.Delta) * step * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1);
            set(layer, get(layer) + amount);
            box.Text = SceneNumber.Format(get(layer), decimals) + suffix;
            Done(layer);
            box.SelectAll();
            e.Handled = true;
        };
        _numberViews.Add(Show);
    }

    private void OnNameCommit(object sender, RoutedEventArgs e)
    {
        if (_layer is not { } layer || _loading) return;
        var name = NameBox.Text.Trim();
        if (name.Length == 0 || name == layer.Name)
        {
            NameBox.Text = layer.Name;
            return;
        }

        layer.Name = name;
        _rows.FirstOrDefault(r => ReferenceEquals(r.Layer, layer))?.Refresh();
        _scene.Edited(layer, commit: true);
    }

    private void OnNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        OnNameCommit(sender, e);
        Canvas.Focus();
    }

    private void OnRotationSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _layer is not { } layer) return;
        layer.Rotation = Math.Round(e.NewValue);
        _scene.Edited(layer, commit: false);
        ShowGeometry();
        Canvas.InvalidateVisual();
        CommitSoon();
    }

    private void OnOpacitySlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _layer is not { } layer) return;
        layer.Opacity = Math.Round(e.NewValue) / 100;
        _scene.Edited(layer, commit: false);
        foreach (var view in _numberViews) view();
        CommitSoon();
    }

    private void OnOutlineSlider(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || _layer is not { } layer) return;
        layer.OutlineWidth = Math.Round(e.NewValue, 1);
        _scene.TextEdited(layer, commit: false);
        foreach (var view in _numberViews) view();
        Canvas.InvalidateVisual();
        CommitSoon();
    }

    private void OnSliderCommit(object sender, DragCompletedEventArgs e) => CommitSoon();

    private void OnSliderMouseUp(object sender, MouseButtonEventArgs e) => CommitSoon();

    private void CommitSoon()
    {
        _commitTimer.Stop();
        _commitTimer.Start();
    }

    private void CommitPending()
    {
        _commitTimer.Stop();
        if (_textDirty) ApplyRichText(commit: true);
        else _scene.Commit();
    }

    private void OnFlipClick(object sender, RoutedEventArgs e)
    {
        if (_loading || _layer is not { } layer) return;
        layer.FlipX = FlipXButton.IsChecked == true;
        layer.FlipY = FlipYButton.IsChecked == true;
        _scene.Edited(layer, commit: true);
    }

    private void OnCenterClick(object sender, RoutedEventArgs e)
    {
        if (_layer is not { } layer) return;
        _scene.Center(layer);
        Canvas.InvalidateVisual();
        ShowProps();
    }

    private void OnFillClick(object sender, RoutedEventArgs e)
    {
        if (_layer is not { } layer) return;
        _scene.Fill(layer);
        Canvas.InvalidateVisual();
        ShowProps();
    }

    private void OnEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _scene.Enabled = EnabledSwitch.IsChecked == true;
        UpdateRecorder();
    }

    private void OnAddImageClick(object sender, RoutedEventArgs e)
    {
        var file = PickImage();
        if (file is null) return;
        var layer = _scene.AddImage(file);
        if (layer is not null) Select(layer);
    }

    private void OnAddTextClick(object sender, RoutedEventArgs e)
    {
        Select(_scene.AddText());
        Dispatcher.BeginInvoke(() =>
        {
            TextEditor.Focus();
            TextEditor.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void OnAddBrowserClick(object sender, RoutedEventArgs e)
    {
        Select(_scene.AddBrowser());
        Dispatcher.BeginInvoke(() => UrlBox.Focus(), DispatcherPriority.Input);
    }

    private string? PickImage()
    {
        var dialog = new OpenFileDialog { Title = Loc.T("scene.dialog.image"), Filter = Loc.T("scene.dialog.filter") };
        return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FileName : null;
    }

    private void OnUpClick(object sender, RoutedEventArgs e)
    {
        if (_layer is { } layer) _scene.Move(layer, +1);
    }

    private void OnDownClick(object sender, RoutedEventArgs e)
    {
        if (_layer is { } layer) _scene.Move(layer, -1);
    }

    private void OnDuplicateClick(object sender, RoutedEventArgs e)
    {
        if (_layer is { } layer) Select(_scene.Duplicate(layer));
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e) => DeleteSelected();

    private void DeleteSelected()
    {
        if (_layer is not { } layer) return;
        var index = _scene.Layers.ToList().IndexOf(layer);
        _layer = null;
        _scene.Remove(layer);
        if (_scene.Layers.Count > 0) Select(_scene.Layers[Math.Clamp(index - 1, 0, _scene.Layers.Count - 1)]);
        Canvas.Focus();
    }

    private void OnUndoClick(object sender, RoutedEventArgs e)
    {
        CommitPending();
        _scene.Undo();
        ShowProps(reloadText: true);
    }

    private void OnRedoClick(object sender, RoutedEventArgs e)
    {
        CommitPending();
        _scene.Redo();
        ShowProps(reloadText: true);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var typing = Keyboard.FocusedElement is TextBoxBase or ComboBox;
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (typing) return;

        switch (e.Key)
        {
            case Key.Z when ctrl && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift):
            case Key.Y when ctrl:
                OnRedoClick(this, e);
                e.Handled = true;
                return;
            case Key.Z when ctrl:
                OnUndoClick(this, e);
                e.Handled = true;
                return;
            case Key.D when ctrl:
                OnDuplicateClick(this, e);
                e.Handled = true;
                return;
            case Key.Delete:
                DeleteSelected();
                e.Handled = true;
                return;
            case Key.Escape:
                Select(null);
                e.Handled = true;
                return;
        }

        if (_layer is not { Locked: false } layer || Keyboard.FocusedElement is not (SceneCanvas or SceneView)) return;
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        var (w, h) = _scene.Canvas;
        switch (e.Key)
        {
            case Key.Left: layer.CenterX -= step / w; break;
            case Key.Right: layer.CenterX += step / w; break;
            case Key.Up: layer.CenterY -= step / h; break;
            case Key.Down: layer.CenterY += step / h; break;
            default: return;
        }

        _scene.Edited(layer, commit: false);
        CommitSoon();
        Canvas.InvalidateVisual();
        ShowGeometry();
        e.Handled = true;
    }

    private void OnChangeImageClick(object sender, RoutedEventArgs e)
    {
        if (_layer is not { } layer || PickImage() is not { } file) return;
        _scene.ReplaceImage(layer, file);
        Canvas.InvalidateVisual();
        ShowProps();
    }

    private void OnOriginalSizeClick(object sender, RoutedEventArgs e)
    {
        if (_layer is not { } layer) return;
        _scene.SizeToImage(layer);
        _scene.Edited(layer, commit: true);
        Canvas.InvalidateVisual();
        ShowProps();
    }

    private void OnUrlCommit(object sender, RoutedEventArgs e)
    {
        if (_loading || _layer is not { Kind: LayerKind.Browser } layer) return;
        var url = UrlBox.Text.Trim();
        if (url == (layer.Url ?? string.Empty)) return;
        layer.Url = url;
        if (url.Contains("streamkit.discord.com", StringComparison.OrdinalIgnoreCase) && layer.PageWidth == 800 && layer.PageHeight == 600)
        {
            layer.PageWidth = 312;
            layer.PageHeight = 600;
            layer.Width = 312;
            layer.Height = 600;
            if (layer.Name == Loc.T("scene.layer.browser")) layer.Name = "Discord";
            _rows.FirstOrDefault(r => ReferenceEquals(r.Layer, layer))?.Refresh();
        }

        _scene.Edited(layer, commit: true);
        Canvas.InvalidateVisual();
        ShowProps();
    }

    private void OnUrlKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        OnUrlCommit(sender, e);
        e.Handled = true;
    }

    private void OnCssCommit(object sender, RoutedEventArgs e)
    {
        if (_loading || _layer is not { Kind: LayerKind.Browser } layer) return;
        var css = string.IsNullOrWhiteSpace(CssBox.Text) ? null : CssBox.Text;
        if (css == layer.Css) return;
        layer.Css = css;
        _scene.Edited(layer, commit: true);
    }

    private void OnReloadClick(object sender, RoutedEventArgs e)
    {
        if (_layer is { Kind: LayerKind.Browser } layer) _scene.RefreshBrowser(layer);
    }

    private void OnStreamKitClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://streamkit.discord.com/overlay") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Core.Diagnostics.Log.Warn($"Could not open Discord StreamKit: {ex.Message}");
        }
    }

    private Color _lastBackground = Color.FromArgb(0xB4, 0x10, 0x10, 0x14);

    private void SetUpColors()
    {
        TextColorButton.ShowAlpha = false;
        TextColorButton.ColorChanged += color => FormatSelection(TextElement.ForegroundProperty, new SolidColorBrush(color));
        OutlineColorButton.ColorChanged += color =>
        {
            if (_layer is not { Kind: LayerKind.Text } layer) return;
            layer.OutlineColor = TextLayerRenderer.ToHex(color);
            if (layer.OutlineWidth <= 0)
            {
                layer.OutlineWidth = 3;
                OutlineSlider.Value = 3;
            }

            _scene.TextEdited(layer, commit: false);
            Canvas.InvalidateVisual();
        };
        OutlineColorButton.ColorCommitted += _ => CommitPending();
        BackgroundColorButton.ColorChanged += color =>
        {
            if (_layer is not { Kind: LayerKind.Text } layer) return;
            _lastBackground = color;
            layer.BackgroundColor = TextLayerRenderer.ToHex(color);
            _loading = true;
            BackgroundSwitch.IsChecked = true;
            _loading = false;
            _scene.TextEdited(layer, commit: false);
            Canvas.InvalidateVisual();
        };
        BackgroundColorButton.ColorCommitted += _ => CommitPending();
    }

    private void OnShadowChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || _layer is not { Kind: LayerKind.Text } layer) return;
        layer.Shadow = ShadowSwitch.IsChecked == true;
        _scene.TextEdited(layer, commit: true);
        Canvas.InvalidateVisual();
    }

    private void OnBackgroundChanged(object sender, RoutedEventArgs e)
    {
        if (_loading || _layer is not { Kind: LayerKind.Text } layer) return;
        layer.BackgroundColor = BackgroundSwitch.IsChecked == true ? TextLayerRenderer.ToHex(BackgroundColorButton.Color) : null;
        _scene.TextEdited(layer, commit: true);
        Canvas.InvalidateVisual();
    }

    private void OnFontChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _layer is not { Kind: LayerKind.Text } layer || FontBox.SelectedItem is not string font) return;
        layer.FontFamily = font;
        TextEditor.Document.FontFamily = new FontFamily(font);
        _scene.TextEdited(layer, commit: true);
        Canvas.InvalidateVisual();
        ShowGeometry();
    }

    private void OnAlignChecked(object sender, RoutedEventArgs e)
    {
        if (_loading || _layer is not { Kind: LayerKind.Text } layer) return;
        layer.Align = AlignLeft.IsChecked == true ? TextAlign.Left : AlignRight.IsChecked == true ? TextAlign.Right : TextAlign.Center;
        TextEditor.Document.TextAlignment = ToAlignment(layer.Align);
        foreach (var block in TextEditor.Document.Blocks) block.TextAlignment = ToAlignment(layer.Align);
        _scene.TextEdited(layer, commit: true);
        Canvas.InvalidateVisual();
    }

    private void OnBoldClick(object sender, RoutedEventArgs e) =>
        FormatSelection(TextElement.FontWeightProperty, BoldButton.IsChecked == true ? FontWeights.Bold : FontWeights.Normal);

    private void OnItalicClick(object sender, RoutedEventArgs e) =>
        FormatSelection(TextElement.FontStyleProperty, ItalicButton.IsChecked == true ? FontStyles.Italic : FontStyles.Normal);

    private void OnUnderlineClick(object sender, RoutedEventArgs e) =>
        FormatSelection(Inline.TextDecorationsProperty, UnderlineButton.IsChecked == true ? TextDecorations.Underline : new TextDecorationCollection());

    private void FormatSelection(DependencyProperty property, object value)
    {
        if (_layer is not { Kind: LayerKind.Text }) return;
        var range = TextEditor.Selection.IsEmpty
            ? new TextRange(TextEditor.Document.ContentStart, TextEditor.Document.ContentEnd)
            : new TextRange(TextEditor.Selection.Start, TextEditor.Selection.End);
        range.ApplyPropertyValue(property, value);
        if (property == TextElement.ForegroundProperty) UpdateEditorBackground();
        ApplyRichText(commit: false);
        CommitSoon();
    }

    private void LoadRichText(SceneLayer layer)
    {
        var was = _loading;
        _loading = true;
        TextEditor.Document = ToDocument(layer);
        UpdateEditorBackground();
        _textDirty = false;
        _loading = was;
    }

    private void OnRichTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || _layer is not { Kind: LayerKind.Text }) return;
        _textDirty = true;
        _textTimer.Stop();
        _textTimer.Start();
        CommitSoon();
    }

    private void OnRichSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        UpdateSelectionTools();
    }

    private void OnRichLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_textDirty && e.NewFocus is not (ColorButton or ToggleButton)) CommitPending();
    }

    private void UpdateSelectionTools()
    {
        var selection = TextEditor.Selection;
        var was = _loading;
        _loading = true;
        BoldButton.IsChecked = selection.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight weight && weight.ToOpenTypeWeight() >= 600;
        ItalicButton.IsChecked = selection.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle style && style != FontStyles.Normal;
        UnderlineButton.IsChecked = selection.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection { Count: > 0 };
        if (selection.GetPropertyValue(TextElement.ForegroundProperty) is SolidColorBrush brush) TextColorButton.Color = brush.Color;
        _loading = was;
    }

    private void ApplyRichText(bool commit)
    {
        _textTimer.Stop();
        if (_layer is not { Kind: LayerKind.Text } layer) return;
        var oldText = layer.PlainText;
        layer.Spans = FromDocument(TextEditor.Document);
        if (layer.Name == Loc.T("scene.layer.text") || layer.Name == ShortName(oldText))
        {
            var name = ShortName(layer.PlainText);
            if (name.Length > 0 && name != layer.Name)
            {
                layer.Name = name;
                _rows.FirstOrDefault(r => ReferenceEquals(r.Layer, layer))?.Refresh();
                if (!NameBox.IsKeyboardFocusWithin) NameBox.Text = name;
            }
        }

        _scene.TextEdited(layer, commit);
        if (commit) _textDirty = false;
        Canvas.InvalidateVisual();
        ShowGeometry();
    }

    private static string ShortName(string text)
    {
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? string.Empty;
        return line.Length > 28 ? line[..28] + "…" : line;
    }

    private void UpdateEditorBackground()
    {
        var spans = FromDocument(TextEditor.Document);
        double total = 0, weight = 0;
        foreach (var span in spans)
        {
            if (TextLayerRenderer.Parse(span.Color) is not { } c || span.Text.Trim().Length == 0) continue;
            total += (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255 * span.Text.Length;
            weight += span.Text.Length;
        }

        var light = weight == 0 || total / weight > 0.5;
        TextEditor.Background = new SolidColorBrush(light ? Color.FromRgb(0x24, 0x24, 0x2A) : Color.FromRgb(0xF4, 0xF4, 0xF6));
        TextEditor.CaretBrush = light ? Brushes.White : Brushes.Black;
        TextEditor.Foreground = new SolidColorBrush(TextLayerRenderer.Parse(spans.FirstOrDefault()?.Color) ?? Colors.White);
    }

    private static TextAlignment ToAlignment(TextAlign align) => align switch
    {
        TextAlign.Left => TextAlignment.Left,
        TextAlign.Right => TextAlignment.Right,
        _ => TextAlignment.Center,
    };

    private static FlowDocument ToDocument(SceneLayer layer)
    {
        var alignment = ToAlignment(layer.Align);
        var document = new FlowDocument
        {
            PagePadding = new Thickness(0),
            FontFamily = new FontFamily(layer.FontFamily),
            FontSize = 17,
            TextAlignment = alignment,
        };
        Paragraph NewParagraph()
        {
            var paragraph = new Paragraph { Margin = new Thickness(0), TextAlignment = alignment };
            document.Blocks.Add(paragraph);
            return paragraph;
        }

        var current = NewParagraph();
        foreach (var span in layer.Spans)
        {
            var parts = span.Text.Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0) current = NewParagraph();
                if (parts[i].Length == 0) continue;
                var run = new Run(parts[i])
                {
                    Foreground = new SolidColorBrush(TextLayerRenderer.Parse(span.Color) ?? Colors.White),
                    FontWeight = span.Bold ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = span.Italic ? FontStyles.Italic : FontStyles.Normal,
                };
                if (span.Underline) run.TextDecorations = TextDecorations.Underline;
                current.Inlines.Add(run);
            }
        }

        return document;
    }

    private static List<TextSpan> FromDocument(FlowDocument document)
    {
        var spans = new List<TextSpan>();
        void Add(string text, TextSpan? style)
        {
            if (text.Length == 0) return;
            style ??= spans.LastOrDefault() ?? new TextSpan();
            if (spans.Count > 0 && (spans[^1].SameStyle(style) || text == "\n"))
            {
                spans[^1].Text += text;
                return;
            }

            spans.Add(new TextSpan { Text = text, Color = style.Color, Bold = style.Bold, Italic = style.Italic, Underline = style.Underline });
        }

        void Walk(Inline inline)
        {
            switch (inline)
            {
                case Run run:
                    Add(run.Text, StyleOf(run));
                    break;
                case Span span:
                    foreach (var child in span.Inlines) Walk(child);
                    break;
                case LineBreak:
                    Add("\n", null);
                    break;
            }
        }

        var first = true;
        foreach (var block in document.Blocks)
        {
            if (block is not Paragraph paragraph) continue;
            if (!first) Add("\n", null);
            first = false;
            foreach (var inline in paragraph.Inlines) Walk(inline);
        }

        while (spans.Count > 0 && spans[^1].Text.EndsWith('\n'))
        {
            spans[^1].Text = spans[^1].Text.TrimEnd('\n');
            if (spans[^1].Text.Length == 0) spans.RemoveAt(spans.Count - 1);
        }

        return spans;
    }

    private static TextSpan StyleOf(Run run)
    {
        var underline = false;
        for (DependencyObject? element = run; element is TextElement text; element = text.Parent)
        {
            var decorations = text switch
            {
                Inline inline => inline.TextDecorations,
                Paragraph paragraph => paragraph.TextDecorations,
                _ => null,
            };
            if (decorations?.Any(d => d.Location == TextDecorationLocation.Underline) == true) underline = true;
        }

        return new TextSpan
        {
            Color = TextLayerRenderer.ToHex((run.Foreground as SolidColorBrush)?.Color ?? Colors.White),
            Bold = run.FontWeight.ToOpenTypeWeight() >= 600,
            Italic = run.FontStyle != FontStyles.Normal,
            Underline = underline,
        };
    }

#if DEBUG
    internal void DebugSelect(int index)
    {
        if (index >= 0 && index < _scene.Layers.Count) Select(_scene.Layers[index]);
    }

    internal void DebugScrollProps(double offset) => PropsScroll.ScrollToVerticalOffset(offset);
#endif

    private sealed class LayerRow(SceneLayer layer, SceneView owner) : ObservableObject
    {
        public SceneLayer Layer { get; } = layer;

        public string Name => Layer.Name;

        public string Glyph => Layer.Kind switch
        {
            LayerKind.Text => "",
            LayerKind.Browser => "",
            _ => "",
        };

        public bool Visible
        {
            get => Layer.Visible;
            set
            {
                if (Layer.Visible == value) return;
                Layer.Visible = value;
                owner._scene.Edited(Layer, commit: true);
                owner.Canvas.InvalidateVisual();
                Refresh();
            }
        }

        public bool Locked
        {
            get => Layer.Locked;
            set
            {
                if (Layer.Locked == value) return;
                Layer.Locked = value;
                owner._scene.Edited(Layer, commit: true);
                owner.Canvas.InvalidateVisual();
                Refresh();
            }
        }

        public string VisibleGlyph => Layer.Visible ? "" : "";

        public string LockGlyph => Layer.Locked ? "" : "";

        public double RowOpacity => Layer.Visible ? 1 : 0.5;

        public void Refresh()
        {
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(Visible));
            OnPropertyChanged(nameof(Locked));
            OnPropertyChanged(nameof(VisibleGlyph));
            OnPropertyChanged(nameof(LockGlyph));
            OnPropertyChanged(nameof(RowOpacity));
        }
    }

    private sealed class PreviewSink(Dispatcher ui, Action<WriteableBitmap> created)
    {
        private readonly object _lock = new();
        private byte[] _buffer = [];
        private int _width;
        private int _height;
        private int _stride;
        private bool _queued;

        public WriteableBitmap? Bitmap { get; private set; }

        public void OnFrame(ReadOnlySpan<byte> bgra, int width, int height, int stride)
        {
            lock (_lock)
            {
                var size = stride * height;
                if (bgra.Length < size) return;
                if (_buffer.Length != size) _buffer = new byte[size];
                bgra[..size].CopyTo(_buffer);
                (_width, _height, _stride) = (width, height, stride);
                if (_queued) return;
                _queued = true;
            }

            ui.BeginInvoke(Present, DispatcherPriority.Render);
        }

        private void Present()
        {
            WriteableBitmap? fresh = null;
            lock (_lock)
            {
                _queued = false;
                if (_width <= 0) return;
                if (Bitmap is null || Bitmap.PixelWidth != _width || Bitmap.PixelHeight != _height)
                {
                    Bitmap = fresh = new WriteableBitmap(_width, _height, 96, 96, PixelFormats.Bgr32, null);
                }

                Bitmap.WritePixels(new Int32Rect(0, 0, _width, _height), _buffer, _stride, 0);
            }

            if (fresh is not null) created(fresh);
        }
    }
}
