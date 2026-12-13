using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Rawr.Utils;

namespace Rawr;

public sealed record TrayMenuItem(string? Text, Action? Click = null, bool Enabled = true, bool Bold = false)
{
    public bool IsSeparator => Text is null;

    public static TrayMenuItem Separator { get; } = new((string?)null);
}

public partial class TrayMenuWindow : Window
{
    private readonly Action<Action> _run;
    private bool _closing;

    public TrayMenuWindow(IEnumerable<TrayMenuItem> items, Action<Action>? run = null)
    {
        InitializeComponent();
        _run = run ?? (action => Dispatcher.BeginInvoke(action));
        foreach (var item in items) Items.Children.Add(Build(item));
        Deactivated += (_, _) => CloseMenu();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            CloseMenu();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowTheme.Apply(this);
    }

    public void ShowAt(System.Drawing.Point cursor)
    {
        Left = -32000;
        Top = -32000;
        Show();
        var screen = System.Windows.Forms.Screen.FromPoint(cursor);
        var dpi = MonitorDpi(cursor) / 96.0;
        var frame = (FrameworkElement)Content;
        frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = (int)Math.Ceiling(frame.DesiredSize.Width * dpi);
        var height = (int)Math.Ceiling(frame.DesiredSize.Height * dpi);
        var work = screen.WorkingArea;
        var x = Math.Clamp(cursor.X - width / 2, work.Left, Math.Max(work.Left, work.Right - width));
        var y = cursor.Y > work.Top + work.Height / 2 ? cursor.Y - height : cursor.Y;
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - height));
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowPos(handle, new IntPtr(-1), x, y, width, height, 0x0040);
        Activate();
        SetForegroundWindow(handle);
    }

    private UIElement Build(TrayMenuItem item)
    {
        if (item.IsSeparator)
        {
            return new Border { Height = 1, Margin = new Thickness(8, 4, 8, 4), Background = (Brush)FindResource("StrokeBrush") };
        }

        var text = new TextBlock { Text = item.Text, VerticalAlignment = VerticalAlignment.Center, FontWeight = item.Bold ? FontWeights.SemiBold : FontWeights.Normal };
        var row = new Border
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12, 8, 12, 8),
            Background = Brushes.Transparent,
            Child = text,
            Opacity = item.Enabled ? 1 : 0.45,
            Cursor = item.Enabled ? Cursors.Hand : Cursors.Arrow,
        };
        if (!item.Enabled) return row;

        row.MouseEnter += (_, _) => row.Background = (Brush)FindResource("SurfaceHoverBrush");
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        row.MouseLeftButtonUp += (_, _) =>
        {
            CloseMenu();
            if (item.Click is { } click) _run(click);
        };
        return row;
    }

    private void CloseMenu()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    private static double MonitorDpi(System.Drawing.Point point)
    {
        var monitor = MonitorFromPoint(point, 2);
        return GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 ? dpiX : 96;
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(System.Drawing.Point point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
}
