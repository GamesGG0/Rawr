using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Rawr.Services;

public readonly record struct HotkeyGesture(ModifierKeys Modifiers, Key Key)
{
    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var modifiers = ModifierKeys.None;
        Key? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "control":
                    modifiers |= ModifierKeys.Control;
                    break;
                case "alt":
                    modifiers |= ModifierKeys.Alt;
                    break;
                case "shift":
                    modifiers |= ModifierKeys.Shift;
                    break;
                case "win" or "windows":
                    modifiers |= ModifierKeys.Windows;
                    break;
                default:
                    if (!Enum.TryParse<Key>(raw, ignoreCase: true, out var parsed)) return false;
                    key = parsed;
                    break;
            }
        }

        if (key is null || IsModifierKey(key.Value)) return false;
        gesture = new HotkeyGesture(modifiers, key.Value);
        return true;
    }

    public static bool IsModifierKey(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System;

    public bool BlocksTyping =>
        (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0
        && Key is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9) or (>= Key.Oem1 and <= Key.Oem102)
            or Key.Space or Key.Enter or Key.Tab or Key.Back;

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(Key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)(Key - Key.D0)).ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => Key.ToString(),
        });
        return string.Join("+", parts);
    }
}

public sealed class HotkeyManager : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0xC11;
    private const uint MOD_ALT = 0x1;
    private const uint MOD_CONTROL = 0x2;
    private const uint MOD_SHIFT = 0x4;
    private const uint MOD_WIN = 0x8;
    private const uint MOD_NOREPEAT = 0x4000;

    private readonly HwndSource _window;
    private HotkeyGesture? _registered;

    public HotkeyManager()
    {
        var parameters = new HwndSourceParameters("RawrHotkeys")
        {
            ParentWindow = new IntPtr(-3),
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        };
        _window = new HwndSource(parameters);
        _window.AddHook(WndProc);
    }

    public event Action? Pressed;

    public HotkeyGesture? Current => _registered;

    public bool Register(HotkeyGesture gesture)
    {
        Unregister();
        if (!RegisterHotKey(_window.Handle, HotkeyId, NativeModifiers(gesture), NativeKey(gesture))) return false;
        _registered = gesture;
        return true;
    }

    public static bool IsAvailable(HotkeyGesture gesture)
    {
        const int probeId = 0xC12;
        if (!RegisterHotKey(IntPtr.Zero, probeId, NativeModifiers(gesture), NativeKey(gesture))) return false;
        UnregisterHotKey(IntPtr.Zero, probeId);
        return true;
    }

    private static uint NativeModifiers(HotkeyGesture gesture)
    {
        uint modifiers = MOD_NOREPEAT;
        if (gesture.Modifiers.HasFlag(ModifierKeys.Alt)) modifiers |= MOD_ALT;
        if (gesture.Modifiers.HasFlag(ModifierKeys.Control)) modifiers |= MOD_CONTROL;
        if (gesture.Modifiers.HasFlag(ModifierKeys.Shift)) modifiers |= MOD_SHIFT;
        if (gesture.Modifiers.HasFlag(ModifierKeys.Windows)) modifiers |= MOD_WIN;
        return modifiers;
    }

    private static uint NativeKey(HotkeyGesture gesture) => (uint)KeyInterop.VirtualKeyFromKey(gesture.Key);

    public void Unregister()
    {
        if (_registered is null) return;
        UnregisterHotKey(_window.Handle, HotkeyId);
        _registered = null;
    }

    public void Dispose()
    {
        Unregister();
        _window.RemoveHook(WndProc);
        _window.Dispose();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
