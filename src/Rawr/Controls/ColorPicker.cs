using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Rawr.Controls;

public sealed class ColorButton : Button
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color), typeof(Color), typeof(ColorButton),
        new FrameworkPropertyMetadata(Colors.White, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((ColorButton)d).UpdateSwatch()));

    private readonly Border _swatch;
    private readonly Popup _popup;
    private ColorPickerPanel? _panel;
    private bool _changedWhileOpen;

    public ColorButton()
    {
        Padding = new Thickness(4);
        MinWidth = 34;
        MinHeight = 30;
        _swatch = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(90, 128, 128, 128)), MinWidth = 20, MinHeight = 18 };
        var host = new Grid();
        host.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = Checker() });
        host.Children.Add(_swatch);
        Content = host;
        _popup = new Popup
        {
            PlacementTarget = this,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            VerticalOffset = 4,
        };
        _popup.Closed += (_, _) =>
        {
            if (_changedWhileOpen) ColorCommitted?.Invoke(Color);
            _changedWhileOpen = false;
        };
        UpdateSwatch();
    }

    public Color Color
    {
        get => (Color)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    public bool ShowAlpha { get; set; } = true;

    public event Action<Color>? ColorChanged;

    public event Action<Color>? ColorCommitted;

    protected override void OnClick()
    {
        base.OnClick();
        _panel = new ColorPickerPanel(Color, ShowAlpha);
        _panel.ColorChanged += color =>
        {
            Color = color;
            _changedWhileOpen = true;
            ColorChanged?.Invoke(color);
        };
        _panel.Picked += () => _popup.IsOpen = false;
        _popup.Child = _panel;
        _popup.IsOpen = true;
    }

    private void UpdateSwatch() => _swatch.Background = new SolidColorBrush(Color);

    internal static Brush Checker()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 10, 10))));
        group.Children.Add(new GeometryDrawing(Brushes.LightGray, null, new RectangleGeometry(new Rect(0, 0, 5, 5))));
        group.Children.Add(new GeometryDrawing(Brushes.LightGray, null, new RectangleGeometry(new Rect(5, 5, 5, 5))));
        var brush = new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 10, 10), ViewportUnits = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }
}

public sealed class ColorPickerPanel : Border
{
    private static readonly string[] Presets =
    [
        "#FFFFFF", "#D9D9D9", "#8C8C8C", "#3B3B3B", "#000000", "#FF4F8B", "#FF5A5A", "#FF9F43",
        "#FFD43B", "#7BE495", "#2ED3B7", "#4DABF7", "#5C7CFA", "#9775FA", "#E599F7", "#FFB3C7",
    ];

    private const double PadWidth = 216;
    private const double PadHeight = 140;

    private double _hue;
    private double _saturation;
    private double _value;
    private byte _alpha;
    private readonly bool _showAlpha;
    private readonly Rectangle _hueFill = new();
    private readonly Ellipse _padThumb = new() { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Border _hueThumb = new() { Width = 6, Height = 18, CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), IsHitTestVisible = false };
    private readonly Border _alphaThumb = new() { Width = 6, Height = 18, CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), IsHitTestVisible = false };
    private readonly Rectangle _alphaFill = new();
    private readonly TextBox _hex = new() { Width = 96, FontFamily = new FontFamily("Consolas"), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Border _preview = new() { Width = 28, Height = 28, CornerRadius = new CornerRadius(6) };
    private bool _updatingHex;

    public ColorPickerPanel(Color color, bool showAlpha)
    {
        _showAlpha = showAlpha;
        SetColor(color);

        SetResourceReference(BackgroundProperty, "SurfaceBrush");
        SetResourceReference(BorderBrushProperty, "StrokeBrush");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(12);
        Padding = new Thickness(12);
        Margin = new Thickness(6);
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = 0.35 };

        var stack = new StackPanel { Width = PadWidth };

        var pad = new Grid { Width = PadWidth, Height = PadHeight, Cursor = Cursors.Cross, ClipToBounds = true };
        pad.Children.Add(_hueFill);
        pad.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
        pad.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
        var padCanvas = new Canvas();
        padCanvas.Children.Add(_padThumb);
        pad.Children.Add(padCanvas);
        var padBorder = new Border { CornerRadius = new CornerRadius(8), Child = pad, ClipToBounds = true };
        Drag(pad, p =>
        {
            _saturation = Math.Clamp(p.X / PadWidth, 0, 1);
            _value = 1 - Math.Clamp(p.Y / PadHeight, 0, 1);
            Changed();
        });
        stack.Children.Add(padBorder);

        var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (var i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(FromHsv(i * 60, 1, 1, 255), i / 6.0));
        stack.Children.Add(Bar(new Rectangle { Fill = rainbow, RadiusX = 6, RadiusY = 6 }, _hueThumb, x =>
        {
            _hue = Math.Clamp(x, 0, 1) * 360;
            Changed();
        }));

        if (showAlpha)
        {
            var alphaGrid = new Grid();
            alphaGrid.Children.Add(new Rectangle { Fill = ColorButton.Checker(), RadiusX = 6, RadiusY = 6 });
            _alphaFill.RadiusX = _alphaFill.RadiusY = 6;
            alphaGrid.Children.Add(_alphaFill);
            stack.Children.Add(Bar(alphaGrid, _alphaThumb, x =>
            {
                _alpha = (byte)Math.Round(Math.Clamp(x, 0, 1) * 255);
                Changed();
            }));
        }

        var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var previewHost = new Grid { Width = 28, Height = 28 };
        previewHost.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = ColorButton.Checker() });
        previewHost.Children.Add(_preview);
        row.Children.Add(previewHost);
        _hex.Margin = new Thickness(8, 0, 0, 0);
        _hex.SetResourceReference(StyleProperty, "InputBox");
        _hex.TextChanged += (_, _) =>
        {
            if (_updatingHex) return;
            if (Scenes.TextLayerRenderer.Parse(Normalize(_hex.Text)) is { } parsed)
            {
                SetColor(parsed);
                Changed(updateHex: false);
            }
        };
        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Picked?.Invoke();
        };
        row.Children.Add(_hex);
        stack.Children.Add(row);

        var swatches = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var preset in Presets)
        {
            var presetColor = (Color)ColorConverter.ConvertFromString(preset);
            var swatch = new Border
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(0, 0, 5, 5),
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(presetColor),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 128, 128, 128)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = preset,
            };
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                SetColor(Color.FromArgb(_alpha == 0 ? (byte)255 : _alpha, presetColor.R, presetColor.G, presetColor.B));
                Changed();
            };
            swatches.Children.Add(swatch);
        }

        stack.Children.Add(swatches);
        Child = stack;
        Loaded += (_, _) => Changed(raise: false);
    }

    public event Action<Color>? ColorChanged;

    public event Action? Picked;

    public Color Color => FromHsv(_hue, _saturation, _value, _showAlpha ? _alpha : (byte)255);

    private void SetColor(Color color)
    {
        var (h, s, v) = ToHsv(color);
        if (s > 0.001 && v > 0.001) _hue = h;
        _saturation = s;
        _value = v;
        _alpha = color.A;
    }

    private void Changed(bool updateHex = true, bool raise = true)
    {
        var color = Color;
        _hueFill.Fill = new SolidColorBrush(FromHsv(_hue, 1, 1, 255));
        Canvas.SetLeft(_padThumb, _saturation * PadWidth - 7);
        Canvas.SetTop(_padThumb, (1 - _value) * PadHeight - 7);
        _padThumb.Stroke = _value > 0.6 && _saturation < 0.4 ? Brushes.Black : Brushes.White;
        Canvas.SetLeft(_hueThumb, _hue / 360 * PadWidth - 3);
        Canvas.SetLeft(_alphaThumb, _alpha / 255.0 * PadWidth - 3);
        var opaque = Color.FromRgb(color.R, color.G, color.B);
        _alphaFill.Fill = new LinearGradientBrush(Color.FromArgb(0, color.R, color.G, color.B), opaque, 0);
        _preview.Background = new SolidColorBrush(color);
        if (updateHex)
        {
            _updatingHex = true;
            _hex.Text = _showAlpha && color.A < 255 ? $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}" : $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            _updatingHex = false;
        }

        if (raise) ColorChanged?.Invoke(color);
    }

    private static string Normalize(string text)
    {
        text = text.Trim();
        if (!text.StartsWith('#')) text = "#" + text;
        return text.Length is 7 or 9 ? text : string.Empty;
    }

    private static Grid Bar(UIElement fill, Border thumb, Action<double> set)
    {
        var grid = new Grid { Height = 18, Margin = new Thickness(0, 10, 0, 0), Cursor = Cursors.Hand };
        var track = new Grid { Height = 12, VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(fill);
        grid.Children.Add(track);
        var canvas = new Canvas();
        canvas.Children.Add(thumb);
        grid.Children.Add(canvas);
        Drag(grid, p => set(p.X / PadWidth));
        return grid;
    }

    private static void Drag(Panel element, Action<Point> moved)
    {
        element.Background ??= Brushes.Transparent;
        element.MouseLeftButtonDown += (_, e) =>
        {
            element.CaptureMouse();
            moved(e.GetPosition(element));
            e.Handled = true;
        };
        element.MouseMove += (_, e) =>
        {
            if (element.IsMouseCaptured) moved(e.GetPosition(element));
        };
        element.MouseLeftButtonUp += (_, _) => element.ReleaseMouseCapture();
    }

    public static Color FromHsv(double h, double s, double v, byte a)
    {
        h = ((h % 360) + 360) % 360;
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        return Color.FromArgb(a, (byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static (double H, double S, double V) ToHsv(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }

        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }
}

internal static class SceneNumber
{
    public static string Format(double value, int decimals = 0) =>
        Math.Round(value, decimals).ToString(decimals == 0 ? "0" : "0." + new string('#', decimals), CultureInfo.CurrentCulture);

    public static bool TryParse(string text, out double value) =>
        double.TryParse(text.Replace('%', ' ').Replace('°', ' ').Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value)
        || double.TryParse(text.Replace('%', ' ').Replace('°', ' ').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
