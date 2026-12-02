using System.Windows;
using System.Windows.Media;
using Rawr.Core.Settings;
using Rawr.Utils;

namespace Rawr.Themes;

public static class ThemeManager
{
    private static ResourceDictionary? _palette;

    public static AppTheme Theme { get; private set; } = AppTheme.Dark;

    public static AccentColor Accent { get; private set; } = AccentColor.Pink;

    public static event Action? Changed;

    public static Color Get(string key) => _palette?[key] is SolidColorBrush brush ? brush.Color : Colors.Magenta;

    public static void Apply(AppTheme theme, AccentColor accent)
    {
        Theme = theme;
        Accent = accent;

        var palette = new ResourceDictionary();
        foreach (var (key, color) in Neutrals(theme, accent).Concat(Accents(theme, accent))) palette[key] = Frozen(color);
        palette["AppLogo"] = AppIcon.Tinted(AppIcon.AccentOf(accent), 128);

        var resources = Application.Current.Resources.MergedDictionaries;
        if (_palette is not null) resources.Remove(_palette);
        resources.Insert(0, palette);
        _palette = palette;

        foreach (Window window in Application.Current.Windows) WindowTheme.Apply(window);
        Changed?.Invoke();
    }

    public static Color Swatch(AccentColor accent) => accent switch
    {
        AccentColor.Purple => Hex("#B69CFF"),
        AccentColor.Green => Hex("#4ADE80"),
        AccentColor.SkyBlue => Hex("#5CC8FF"),
        _ => Hex("#FF7EB6"),
    };

    private static IEnumerable<(string, Color)> Neutrals(AppTheme theme, AccentColor accent)
    {
        if (theme == AppTheme.Light)
        {
            var tint = Swatch(accent);
            Color T(string hex, double amount) => Mix(Hex(hex), tint, amount);
            return
            [
                ("BgBrush", T("#F3F4F7", 0.08)), ("SurfaceBrush", T("#FFFFFF", 0.035)), ("SurfaceAltBrush", T("#ECEEF2", 0.09)),
                ("SurfaceHoverBrush", T("#E2E5EB", 0.12)), ("SurfacePressedBrush", T("#D6DAE2", 0.15)), ("StrokeBrush", T("#D9DDE4", 0.14)),
                ("TextBrush", Hex("#161A22")), ("TextMutedBrush", Hex("#5B6272")),
            ("DangerBrush", Hex("#D93A3A")), ("DangerHoverBrush", Hex("#E25252")), ("DangerPressedBrush", Hex("#BF2F2F")),
            ("OnDangerBrush", Hex("#FFFFFF")), ("SuccessBrush", Hex("#1E9E5A")), ("WarningBrush", Hex("#C98A12")),
                ("LaneBrush", T("#EDEFF3", 0.08)), ("WaveformDimBrush", T("#C5CAD4", 0.12)), ("WaveformMutedBrush", Hex("#A9AFBB")),
            ("TickBrush", Hex("#BCC2CC")), ("OverlayBrush", Hex("#990E1014")), ("PlayheadBrush", Hex("#161A22")),
            ];
        }

        return
        [
            ("BgBrush", Hex("#0E1014")), ("SurfaceBrush", Hex("#15181F")), ("SurfaceAltBrush", Hex("#1C2028")),
            ("SurfaceHoverBrush", Hex("#262B35")), ("SurfacePressedBrush", Hex("#2F3542")), ("StrokeBrush", Hex("#272C37")),
            ("TextBrush", Hex("#ECEEF3")), ("TextMutedBrush", Hex("#8B92A3")),
            ("DangerBrush", Hex("#FF6B6B")), ("DangerHoverBrush", Hex("#FF8A8A")), ("DangerPressedBrush", Hex("#E85C5C")),
            ("OnDangerBrush", Hex("#2A0B0B")), ("SuccessBrush", Hex("#4ADE9B")), ("WarningBrush", Hex("#F5B74A")),
            ("LaneBrush", Hex("#101318")), ("WaveformDimBrush", Hex("#343A47")), ("WaveformMutedBrush", Hex("#4B5262")),
            ("TickBrush", Hex("#3A404D")), ("OverlayBrush", Hex("#C00A0B0E")), ("PlayheadBrush", Hex("#FFFFFF")),
        ];
    }

    private static IEnumerable<(string, Color)> Accents(AppTheme theme, AccentColor accent)
    {
        var (fill, hover, pressed, on, text) = (accent, theme) switch
        {
            (AccentColor.Purple, AppTheme.Light) => ("#C4B1FF", "#D1C2FF", "#B39CF5", "#24164A", "#6B46E0"),
            (AccentColor.Purple, _) => ("#B69CFF", "#C7B3FF", "#9F82F0", "#1E1236", "#B69CFF"),
            (AccentColor.Green, AppTheme.Light) => ("#8EE6AE", "#A3EDBE", "#78D99B", "#0B3A1E", "#178A45"),
            (AccentColor.Green, _) => ("#4ADE80", "#6EE79A", "#34C56B", "#062A15", "#4ADE80"),
            (AccentColor.SkyBlue, AppTheme.Light) => ("#98D9FF", "#AEE2FF", "#80CDF7", "#0A3047", "#0A7FB8"),
            (AccentColor.SkyBlue, _) => ("#5CC8FF", "#7DD4FF", "#3FB4EE", "#062436", "#5CC8FF"),
            (_, AppTheme.Light) => ("#FFAFD0", "#FFC0DA", "#F79BC2", "#4A1029", "#D63F84"),
            _ => ("#FF7EB6", "#FF99C6", "#E96AA3", "#2A0F1D", "#FF7EB6"),
        };

        var accentColor = Hex(fill);
        var selection = Color.FromArgb(theme == AppTheme.Light ? (byte)0x55 : (byte)0x26, accentColor.R, accentColor.G, accentColor.B);
        return
        [
            ("AccentBrush", accentColor), ("AccentHoverBrush", Hex(hover)), ("AccentPressedBrush", Hex(pressed)),
            ("OnAccentBrush", Hex(on)), ("AccentTextBrush", Hex(text)), ("SelectionFillBrush", selection),
        ];
    }

    private static Color Mix(Color baseColor, Color tint, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Channel(baseColor.R, tint.R), Channel(baseColor.G, tint.G), Channel(baseColor.B, tint.B));
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
