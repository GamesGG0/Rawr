using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Rawr.Core.Scenes;

namespace Rawr.Controls;

public sealed class SceneCanvas : FrameworkElement
{
    private const double HandleSize = 9;
    private const double RotateDistance = 26;
    private const double SnapPixels = 7;

    private enum DragMode
    {
        None,
        Move,
        Resize,
        Rotate,
    }

    private IReadOnlyList<SceneLayer> _layers = [];
    private SceneLayer? _selected;
    private SceneLayer? _hovered;
    private DragMode _drag;
    private Point _dragStart;
    private (double Cx, double Cy, double W, double H, double Rotation) _startBox;
    private int _handleX;
    private int _handleY;
    private bool _changed;
    private double? _guideX;
    private double? _guideY;

    public SceneCanvas()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
    }

    public ImageSource? Preview
    {
        get => _preview;
        set
        {
            _preview = value;
            InvalidateVisual();
        }
    }

    private ImageSource? _preview;

    public string? Message { get; set; }

    public Func<SceneLayer, ImageSource?>? LayerPicture { get; set; }

    public bool BrowserUnavailable { get; set; }

    public bool LayersDisabled { get; set; }

    public double CanvasWidth { get; set; } = 1920;

    public double CanvasHeight { get; set; } = 1080;

    public IReadOnlyList<SceneLayer> Layers
    {
        get => _layers;
        set
        {
            _layers = value;
            if (_selected is not null && !_layers.Contains(_selected)) _selected = null;
            InvalidateVisual();
        }
    }

    public SceneLayer? Selected
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            InvalidateVisual();
            SelectionChanged?.Invoke(value);
        }
    }

    public event Action<SceneLayer?>? SelectionChanged;

    public event Action<SceneLayer>? LayerChanging;

    public event Action<SceneLayer>? LayerChanged;

    public event Action<SceneLayer>? LayerDoubleClicked;

    private Rect View
    {
        get
        {
            var aspect = CanvasHeight <= 0 ? 16.0 / 9 : CanvasWidth / CanvasHeight;
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return Rect.Empty;
            var width = Math.Min(w, h * aspect);
            var height = width / aspect;
            return new Rect((w - width) / 2, (h - height) / 2, width, height);
        }
    }

    private double Unit => View.Height / SceneGeometry.ReferenceHeight;

    private Point CenterOf(SceneLayer layer)
    {
        var view = View;
        return new Point(view.X + layer.CenterX * view.Width, view.Y + layer.CenterY * view.Height);
    }

    private Size SizeOf(SceneLayer layer) => new(Math.Abs(layer.Width) * Unit, Math.Abs(layer.Height) * Unit);

    private static Vector Rotate(Vector v, double degrees)
    {
        var r = degrees * Math.PI / 180;
        var (cos, sin) = (Math.Cos(r), Math.Sin(r));
        return new Vector(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }

    private Point ToView(SceneLayer layer, Vector local) => CenterOf(layer) + Rotate(local, layer.Rotation);

    private Vector ToLocal(SceneLayer layer, Point point) => Rotate(point - CenterOf(layer), -layer.Rotation);

    private bool Contains(SceneLayer layer, Point point)
    {
        var local = ToLocal(layer, point);
        var size = SizeOf(layer);
        return Math.Abs(local.X) <= size.Width / 2 + 2 && Math.Abs(local.Y) <= size.Height / 2 + 2;
    }

    private static IEnumerable<(int X, int Y)> Handles(SceneLayer layer)
    {
        for (var y = -1; y <= 1; y++)
        {
            for (var x = -1; x <= 1; x++)
            {
                if (x == 0 && y == 0) continue;
                if (layer.Kind == LayerKind.Text && (x == 0 || y == 0)) continue;
                yield return (x, y);
            }
        }
    }

    private Point HandlePoint(SceneLayer layer, int x, int y)
    {
        var size = SizeOf(layer);
        return ToView(layer, new Vector(x * size.Width / 2, y * size.Height / 2));
    }

    private Point RotatePoint(SceneLayer layer)
    {
        var size = SizeOf(layer);
        return ToView(layer, new Vector(0, -size.Height / 2 - RotateDistance));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var view = View;
        if (view.IsEmpty) return;
        var accent = TryFindResource("AccentBrush") as Brush ?? Brushes.DeepPink;

        if (Preview is { } preview)
        {
            dc.DrawImage(preview, view);
        }
        else
        {
            dc.DrawRectangle(Checkerboard(), null, view);
        }

        dc.PushClip(new RectangleGeometry(view));
        foreach (var layer in _layers)
        {
            if (!layer.Visible) continue;
            var placeholder = Preview is null || (layer.Kind == LayerKind.Browser && BrowserUnavailable) || LayersDisabled;
            if (placeholder && Preview is null && !LayersDisabled && LayerPicture?.Invoke(layer) is { } picture) DrawPicture(dc, layer, picture);
            else if (placeholder) DrawPlaceholder(dc, layer);
            else if (ReferenceEquals(layer, _hovered) && !ReferenceEquals(layer, _selected)) DrawBox(dc, layer, new Pen(accent, 1) { DashStyle = DashStyles.Dash });
        }

        if (_guideX is { } gx) dc.DrawLine(new Pen(accent, 1), new Point(gx, view.Top), new Point(gx, view.Bottom));
        if (_guideY is { } gy) dc.DrawLine(new Pen(accent, 1), new Point(view.Left, gy), new Point(view.Right, gy));
        dc.Pop();

        if (Preview is null && !string.IsNullOrEmpty(Message))
        {
            var text = Text(Message, 13, Brushes.White, FontWeights.SemiBold);
            text.MaxTextWidth = Math.Max(50, view.Width - 40);
            text.TextAlignment = TextAlignment.Center;
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), null,
                new Rect(view.X, view.Bottom - text.Height - 16, view.Width, text.Height + 16));
            dc.DrawText(text, new Point(view.X + 20, view.Bottom - text.Height - 8));
        }

        if (_selected is { Visible: true } selected) DrawSelection(dc, selected, accent);
    }

    private void DrawPicture(DrawingContext dc, SceneLayer layer, ImageSource picture)
    {
        var size = SizeOf(layer);
        var center = CenterOf(layer);
        dc.PushTransform(new TranslateTransform(center.X, center.Y));
        dc.PushTransform(new RotateTransform(layer.Rotation));
        dc.PushTransform(new ScaleTransform(layer.FlipX ? -1 : 1, layer.FlipY ? -1 : 1));
        dc.PushOpacity(Math.Clamp(layer.Opacity, 0, 1));
        dc.DrawImage(picture, new Rect(-size.Width / 2, -size.Height / 2, size.Width, size.Height));
        dc.Pop();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private void DrawPlaceholder(DrawingContext dc, SceneLayer layer)
    {
        var size = SizeOf(layer);
        dc.PushTransform(new TranslateTransform(CenterOf(layer).X, CenterOf(layer).Y));
        dc.PushTransform(new RotateTransform(layer.Rotation));
        var rect = new Rect(-size.Width / 2, -size.Height / 2, size.Width, size.Height);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 1) { DashStyle = DashStyles.Dash }, rect);
        var glyph = Text(layer.Kind switch { LayerKind.Text => "", LayerKind.Browser => "", _ => "" }, 12, Brushes.White, FontWeights.Normal, icon: true);
        var label = Text(layer.Name, 12, Brushes.White, FontWeights.SemiBold);
        label.MaxTextWidth = Math.Max(10, size.Width - glyph.Width - 16);
        label.MaxLineCount = 1;
        label.Trimming = TextTrimming.CharacterEllipsis;
        if (size.Height > label.Height + 4 && size.Width > glyph.Width + 14)
        {
            dc.DrawText(glyph, new Point(rect.X + 6, rect.Y + 6));
            dc.DrawText(label, new Point(rect.X + glyph.Width + 12, rect.Y + 4));
        }
        dc.Pop();
        dc.Pop();
    }

    private void DrawBox(DrawingContext dc, SceneLayer layer, Pen pen)
    {
        var size = SizeOf(layer);
        dc.PushTransform(new TranslateTransform(CenterOf(layer).X, CenterOf(layer).Y));
        dc.PushTransform(new RotateTransform(layer.Rotation));
        dc.DrawRectangle(null, pen, new Rect(-size.Width / 2, -size.Height / 2, size.Width, size.Height));
        dc.Pop();
        dc.Pop();
    }

    private void DrawSelection(DrawingContext dc, SceneLayer layer, Brush accent)
    {
        var dark = new Pen(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), 3);
        DrawBox(dc, layer, dark);
        DrawBox(dc, layer, new Pen(accent, 1.5));
        if (layer.Locked) return;

        var top = HandlePoint(layer, 0, -1);
        var rotate = RotatePoint(layer);
        dc.DrawLine(new Pen(accent, 1.5), top, rotate);
        dc.DrawEllipse(Brushes.White, new Pen(accent, 2), rotate, 6, 6);

        foreach (var (x, y) in Handles(layer))
        {
            var p = HandlePoint(layer, x, y);
            dc.PushTransform(new RotateTransform(layer.Rotation, p.X, p.Y));
            dc.DrawRectangle(Brushes.White, new Pen(accent, 1.5), new Rect(p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize));
            dc.Pop();
        }
    }

    private static Brush? _checker;

    private static Brush Checkerboard()
    {
        if (_checker is not null) return _checker;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x29)), null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        var light = new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x35));
        group.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(new Rect(0, 0, 12, 12))));
        group.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(new Rect(12, 12, 12, 12))));
        var brush = new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute };
        brush.Freeze();
        return _checker = brush;
    }

    private FormattedText Text(string text, double size, Brush brush, FontWeight weight, bool icon = false)
    {
        var family = (icon ? TryFindResource("IconFont") : TryFindResource("UiFont")) as FontFamily
                     ?? new FontFamily(icon ? "Segoe Fluent Icons" : "Segoe UI");
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        var point = e.GetPosition(this);

        if (_selected is { Visible: true, Locked: false } selected)
        {
            if ((point - RotatePoint(selected)).Length <= 9)
            {
                StartDrag(DragMode.Rotate, selected, point);
                e.Handled = true;
                return;
            }

            foreach (var (x, y) in Handles(selected))
            {
                if ((point - HandlePoint(selected, x, y)).Length > HandleSize) continue;
                (_handleX, _handleY) = (x, y);
                StartDrag(DragMode.Resize, selected, point);
                e.Handled = true;
                return;
            }
        }

        var hit = HitTest(point);
        Selected = hit;
        if (hit is null) return;
        if (e.ClickCount == 2)
        {
            LayerDoubleClicked?.Invoke(hit);
            e.Handled = true;
            return;
        }

        if (!hit.Locked) StartDrag(DragMode.Move, hit, point);
        e.Handled = true;
    }

    private SceneLayer? HitTest(Point point)
    {
        if (_selected is { Visible: true } selected && Contains(selected, point)) return selected;
        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            if (_layers[i].Visible && Contains(_layers[i], point)) return _layers[i];
        }

        return null;
    }

    private void StartDrag(DragMode mode, SceneLayer layer, Point point)
    {
        _drag = mode;
        _dragStart = point;
        _startBox = (layer.CenterX, layer.CenterY, layer.Width, layer.Height, layer.Rotation);
        _changed = false;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var point = e.GetPosition(this);
        if (_drag == DragMode.None || _selected is not { } layer)
        {
            UpdateHover(point);
            return;
        }

        switch (_drag)
        {
            case DragMode.Move:
                DragMove(layer, point);
                break;
            case DragMode.Resize:
                DragResize(layer, point);
                break;
            case DragMode.Rotate:
                DragRotate(layer, point);
                break;
        }

        _changed = true;
        InvalidateVisual();
        LayerChanging?.Invoke(layer);
    }

    private void DragMove(SceneLayer layer, Point point)
    {
        var view = View;
        var delta = point - _dragStart;
        var cx = _startBox.Cx + delta.X / view.Width;
        var cy = _startBox.Cy + delta.Y / view.Height;
        _guideX = _guideY = null;

        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            var size = SizeOf(layer);
            var r = layer.Rotation * Math.PI / 180;
            var halfW = (Math.Abs(size.Width * Math.Cos(r)) + Math.Abs(size.Height * Math.Sin(r))) / 2;
            var halfH = (Math.Abs(size.Width * Math.Sin(r)) + Math.Abs(size.Height * Math.Cos(r))) / 2;
            var x = view.X + cx * view.Width;
            var y = view.Y + cy * view.Height;

            double? SnapX()
            {
                if (Math.Abs(x - view.X - view.Width / 2) < SnapPixels) return view.X + view.Width / 2;
                if (Math.Abs(x - halfW - view.Left) < SnapPixels) return view.Left + halfW;
                if (Math.Abs(x + halfW - view.Right) < SnapPixels) return view.Right - halfW;
                return null;
            }

            double? SnapY()
            {
                if (Math.Abs(y - view.Y - view.Height / 2) < SnapPixels) return view.Y + view.Height / 2;
                if (Math.Abs(y - halfH - view.Top) < SnapPixels) return view.Top + halfH;
                if (Math.Abs(y + halfH - view.Bottom) < SnapPixels) return view.Bottom - halfH;
                return null;
            }

            if (SnapX() is { } sx)
            {
                cx = (sx - view.X) / view.Width;
                _guideX = Math.Abs(sx - view.X - view.Width / 2) < 0.5 ? sx : sx < view.X + view.Width / 2 ? view.Left : view.Right;
            }

            if (SnapY() is { } sy)
            {
                cy = (sy - view.Y) / view.Height;
                _guideY = Math.Abs(sy - view.Y - view.Height / 2) < 0.5 ? sy : sy < view.Y + view.Height / 2 ? view.Top : view.Bottom;
            }
        }

        layer.CenterX = cx;
        layer.CenterY = cy;
    }

    private void DragResize(SceneLayer layer, Point point)
    {
        var view = View;
        var unit = Unit;
        var start = new Point(view.X + _startBox.Cx * view.Width, view.Y + _startBox.Cy * view.Height);
        var w0 = _startBox.W * unit;
        var h0 = _startBox.H * unit;
        var local = Rotate(point - start, -_startBox.Rotation);
        var anchor = new Vector(-_handleX * w0 / 2, -_handleY * h0 / 2);
        const double min = 8;
        var w = _handleX == 0 ? w0 : Math.Max(min, (local.X - anchor.X) * _handleX);
        var h = _handleY == 0 ? h0 : Math.Max(min, (local.Y - anchor.Y) * _handleY);

        var corner = _handleX != 0 && _handleY != 0;
        var keepShape = layer.Kind == LayerKind.Text || (corner && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        if (keepShape && w0 > 0 && h0 > 0)
        {
            var factor = Math.Max(w / w0, h / h0);
            w = Math.Max(min, w0 * factor);
            h = Math.Max(min, h0 * factor);
        }

        var center = anchor + new Vector(_handleX * w / 2, _handleY * h / 2);
        if (_handleX == 0) center.X = 0;
        if (_handleY == 0) center.Y = 0;
        var c = start + Rotate(center, _startBox.Rotation);
        layer.CenterX = (c.X - view.X) / view.Width;
        layer.CenterY = (c.Y - view.Y) / view.Height;
        layer.Width = w / unit;
        layer.Height = h / unit;
    }

    private void DragRotate(SceneLayer layer, Point point)
    {
        var v = point - CenterOf(layer);
        var angle = Math.Atan2(v.Y, v.X) * 180 / Math.PI + 90;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            angle = Math.Round(angle / 15) * 15;
        }
        else
        {
            var right = Math.Round(angle / 90) * 90;
            if (Math.Abs(angle - right) < 4) angle = right;
        }

        layer.Rotation = Math.Round(SceneGeometry.NormalizeAngle(angle), 1);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_drag == DragMode.None) return;
        _drag = DragMode.None;
        _guideX = _guideY = null;
        ReleaseMouseCapture();
        InvalidateVisual();
        if (_changed && _selected is { } layer) LayerChanged?.Invoke(layer);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_drag == DragMode.None) return;
        _drag = DragMode.None;
        _guideX = _guideY = null;
        InvalidateVisual();
        if (_changed && _selected is { } layer) LayerChanged?.Invoke(layer);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hovered is null) return;
        _hovered = null;
        InvalidateVisual();
    }

    private void UpdateHover(Point point)
    {
        Cursor cursor = Cursors.Arrow;
        if (_selected is { Visible: true, Locked: false } selected)
        {
            if ((point - RotatePoint(selected)).Length <= 9) cursor = Cursors.Hand;
            else
            {
                foreach (var (x, y) in Handles(selected))
                {
                    if ((point - HandlePoint(selected, x, y)).Length > HandleSize) continue;
                    cursor = ResizeCursor(x, y, selected.Rotation);
                    break;
                }
            }
        }

        var hovered = HitTest(point);
        if (cursor == Cursors.Arrow && hovered is { Locked: false }) cursor = Cursors.SizeAll;
        Cursor = cursor;
        if (ReferenceEquals(hovered, _hovered)) return;
        _hovered = hovered;
        InvalidateVisual();
    }

    private static Cursor ResizeCursor(int x, int y, double rotation)
    {
        var angle = Math.Atan2(y, x) * 180 / Math.PI + rotation;
        var step = (int)Math.Round(((angle % 180) + 180) % 180 / 45) % 4;
        return step switch
        {
            0 => Cursors.SizeWE,
            1 => Cursors.SizeNWSE,
            2 => Cursors.SizeNS,
            _ => Cursors.SizeNESW,
        };
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }
}
