using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rawr.Core.Diagnostics;

namespace Rawr.Services;

public sealed record DetectedGame(int ProcessId, string ExePath, string Title, string WindowClass)
{
    public string ExeName => Path.GetFileName(ExePath);

    public string DisplayName => string.IsNullOrWhiteSpace(Title) ? Path.GetFileNameWithoutExtension(ExePath) : Title;

    public ImageSource? Icon { get; init; }

    public IntPtr Window { get; init; }
}

public sealed class GameDetector : IDisposable
{
    private static readonly HashSet<string> NotGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "ApplicationFrameHost.exe", "ShellExperienceHost.exe", "StartMenuExperienceHost.exe",
        "SearchHost.exe", "SearchApp.exe", "TextInputHost.exe", "LockApp.exe", "dwm.exe", "Taskmgr.exe",
        "SystemSettings.exe", "SnippingTool.exe", "ScreenClippingHost.exe", "PhotosApp.exe", "Microsoft.Photos.exe",
        "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "opera_gx.exe", "brave.exe", "vivaldi.exe",
        "msedgewebview2.exe", "arc.exe", "zen.exe",
        "Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe", "Telegram.exe", "WhatsApp.exe", "slack.exe",
        "Teams.exe", "ms-teams.exe", "Zoom.exe", "obs64.exe", "obs32.exe", "Medal.exe", "Segra.exe", "Rawr.exe", "MeowClipper.exe",
        "Lightshot.exe", "ShareX.exe", "Greenshot.exe", "Snagit32.exe", "SnagitEditor.exe", "PicPick.exe", "Flameshot.exe",
        "ScreenToGif.exe", "PowerToys.ScreenRuler.exe", "PowerToys.ColorPickerUI.exe", "NVIDIA Overlay.exe", "GameBar.exe",
        "Lively.exe", "Wallpaper64.exe", "wallpaper32.exe",
        "vlc.exe", "mpv.exe", "mpc-hc64.exe", "mpc-be64.exe", "PotPlayerMini64.exe", "Spotify.exe", "wmplayer.exe",
        "Video.UI.exe", "Netflix.exe",
        "steam.exe", "steamwebhelper.exe", "EpicGamesLauncher.exe", "EpicWebHelper.exe", "Battle.net.exe",
        "RiotClientServices.exe", "RiotClientUx.exe", "GalaxyClient.exe", "EADesktop.exe", "upc.exe",
        "UbisoftConnect.exe", "XboxPcApp.exe", "XboxApp.exe", "itch.exe", "Playnite.DesktopApp.exe", "Playnite.FullscreenApp.exe",
        "Code.exe", "devenv.exe", "rider64.exe", "idea64.exe", "WindowsTerminal.exe", "powershell.exe", "pwsh.exe",
        "cmd.exe", "conhost.exe", "notepad.exe", "WINWORD.EXE", "EXCEL.EXE", "POWERPNT.EXE", "Acrobat.exe",
        "Photoshop.exe", "blender.exe", "Resolve.exe", "Claude.exe",
    };

    private static readonly HashSet<string> KnownGames = new(StringComparer.OrdinalIgnoreCase)
    {
        "RobloxPlayerBeta.exe", "Minecraft.Windows.exe", "osu!.exe", "League of Legends.exe",
        "VALORANT-Win64-Shipping.exe", "FortniteClient-Win64-Shipping.exe", "GTA5.exe", "GTA5_Enhanced.exe",
        "cs2.exe", "dota2.exe", "RocketLeague.exe", "r5apex.exe", "r5apex_dx12.exe", "Overwatch.exe",
        "FallGuys_client_game.exe", "Among Us.exe", "Terraria.exe", "StardewValley.exe", "GeometryDash.exe",
        "GenshinImpact.exe", "StarRail.exe", "ZenlessZoneZero.exe", "Client-Win64-Shipping.exe", "TslGame.exe",
        "RainbowSix.exe", "RainbowSix_Vulkan.exe", "cod.exe", "eldenring.exe", "Cyberpunk2077.exe", "witcher3.exe",
        "destiny2.exe", "Warframe.x64.exe", "PathOfExile.exe", "PathOfExile_x64Steam.exe", "Brawlhalla.exe",
        "MarvelRivals-Win64-Shipping.exe",
    };

    private static readonly string[] GameLibraries =
    [
        @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\GOG Galaxy\Games\", @"\GOG Games\",
        @"\XboxGames\", @"\EA Games\", @"\Ubisoft Game Launcher\games\", @"\itch\apps\", @"\Battle.net\Games\",
        @"\Roblox\Versions\", @"\Bloxstrap\Versions\", @"\Fishstrap\Versions\", @"\Voidstrap\Versions\",
        @"\HoYoPlay\games\", @"\osu!\",
    ];

    private readonly HashSet<string> _rejected = new(StringComparer.OrdinalIgnoreCase);

    private readonly DispatcherTimer _timer;
    private readonly int _ownProcessId = Environment.ProcessId;
    private DetectedGame? _current;
    private bool _checking;
    private bool _outOfFocus;
    private bool _pinned;
    private int _ticks;

    public GameDetector()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += async (_, _) =>
        {
            CheckFocus();
            if (_ticks++ % 8 == 0) await CheckAsync();
        };
    }

    public event Action<bool>? GameFocusChanged;

    public bool IsGameOutOfFocus => _outOfFocus;

    public event Action<string?>? GameScreenChanged;

    public string? FullscreenMonitor => _fullscreenMonitor;

    internal static bool DebugAnyForeground { get; set; }

    private string? _fullscreenMonitor;

    private void CheckFullscreen()
    {
        if (_outOfFocus) return;
        var monitor = _current is { } game ? FullscreenMonitorOf(game) : null;
        if (string.Equals(monitor, _fullscreenMonitor, StringComparison.OrdinalIgnoreCase)) return;
        _fullscreenMonitor = monitor;
        GameScreenChanged?.Invoke(monitor);
    }

    private static string? FullscreenMonitorOf(DetectedGame game)
    {
        var hwnd = game.Window;
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd, out var r)) return null;
        if (!DebugAnyForeground)
        {
            var foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return null;
            GetWindowThreadProcessId(foreground, out var owner);
            if (owner != game.ProcessId) return null;
        }

        var screen = System.Windows.Forms.Screen.FromHandle(hwnd);
        var b = screen.Bounds;
        const int slack = 2;
        var covers = r.Left <= b.Left + slack && r.Top <= b.Top + slack && r.Right >= b.Right - slack && r.Bottom >= b.Bottom - slack;
        return covers ? screen.DeviceName : null;
    }

    internal void Follow(DetectedGame game)
    {
        _current = game;
        _pinned = true;
        _outOfFocus = false;
        GameStarted?.Invoke(game);
    }

    private void CheckFocus()
    {
        if (_current is { Window: var window } followed && (window == IntPtr.Zero || !IsWindow(window))
            && MainWindowOf(followed.ProcessId) is { } replacement && replacement != window)
        {
            _current = followed with { Window = replacement };
            Log.Info($"Game window replaced: {followed.ExeName} ({WindowText(replacement)})");
        }

        var outOfFocus = _current is { } game && IsOutOfFocus(game);
        CheckFullscreen();
        if (outOfFocus == _outOfFocus) return;
        _outOfFocus = outOfFocus;
        Log.Info(outOfFocus ? $"Game minimized: {_current!.ExeName}" : "Game restored");
        GameFocusChanged?.Invoke(outOfFocus);
    }

    private static IntPtr MainWindowOf(int pid)
    {
        var best = IntPtr.Zero;
        long bestArea = -1;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var owner);
            if (owner != pid || !IsWindowVisible(hwnd) || GetWindow(hwnd, GwOwner) != IntPtr.Zero) return true;
            long area = 0;
            if (!IsIconic(hwnd) && GetWindowRect(hwnd, out var r)) area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (area > bestArea)
            {
                bestArea = area;
                best = hwnd;
            }

            return true;
        }, IntPtr.Zero);
        return best;
    }

    private static bool IsOutOfFocus(DetectedGame game)
    {
        var hwnd = game.Window;
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
        return IsIconic(hwnd) || !IsWindowVisible(hwnd);
    }

    public event Action<DetectedGame>? GameStarted;

    public event Action<DetectedGame>? GameEnded;

    public DetectedGame? Current => _current;

    public bool IsRunning => _timer.IsEnabled;

    public void Start() => _timer.Start();

    public void Stop()
    {
        _timer.Stop();
        _outOfFocus = false;
        if (_current is { } game)
        {
            _current = null;
            GameEnded?.Invoke(game);
        }
    }

    public void Dispose() => _timer.Stop();

    private async Task CheckAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            if (_current is { } followed)
            {
                if (!await Task.Run(() => IsAlive(followed.ProcessId)))
                {
                    _current = null;
                    _outOfFocus = false;
                    Log.Info($"Game ended: {followed.ExeName}");
                    GameEnded?.Invoke(followed);
                }
                else if (_pinned)
                {
                    return;
                }
            }

            var found = await Task.Run(FindForegroundGame);
            if (found is null || found.ProcessId == _current?.ProcessId) return;

            var previous = _current;
            if (previous is not null && _outOfFocus)
            {
                _outOfFocus = false;
                GameFocusChanged?.Invoke(false);
            }

            _current = found with { Icon = LoadIcon(found.ExePath) };
            Log.Info(previous is null
                ? $"Game detected: {found.ExeName} ({found.Title})"
                : $"Switched game: {previous.ExeName} -> {found.ExeName} ({found.Title})");
            GameStarted?.Invoke(_current);
        }
        catch (Exception ex)
        {
            Log.Warn($"Game detection failed: {ex.Message}");
        }
        finally
        {
            _checking = false;
        }
    }

    private DetectedGame? FindForegroundGame()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd)) return null;

        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == _ownProcessId) return null;

        var exe = ProcessPath((int)pid);
        if (exe is null || NotGames.Contains(Path.GetFileName(exe))) return null;
        if (exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return null;

        if (!IsKnownGame(exe) && !IsInGameLibrary(exe) && !CoversItsMonitor(hwnd))
        {
            if (_rejected.Add(exe)) Log.Info($"Not a game (windowed, not a known game or game library): {exe}");
            return null;
        }

        return new DetectedGame((int)pid, exe, WindowText(hwnd), ClassName(hwnd)) { Window = hwnd };
    }

    internal static bool IsKnownNonGame(string exeName) => NotGames.Contains(exeName);

    internal static DetectedGame? FromProcess(int pid)
    {
        using var process = Process.GetProcessById(pid);
        var hwnd = process.MainWindowHandle;
        var exe = ProcessPath(pid);
        if (hwnd == IntPtr.Zero || exe is null) return null;
        return new DetectedGame(pid, exe, WindowText(hwnd), ClassName(hwnd)) { Icon = LoadIcon(exe), Window = hwnd };
    }

    internal static bool IsInGameLibrary(string exePath) => GameLibraries.Any(dir => exePath.Contains(dir, StringComparison.OrdinalIgnoreCase));

    internal static bool IsKnownGame(string exePath) => KnownGames.Contains(Path.GetFileName(exePath));

    private static bool CoversItsMonitor(IntPtr hwnd)
    {
        var className = ClassName(hwnd);
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;

        var exStyle = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        if ((exStyle & (WsExToolWindow | WsExLayered | WsExTransparent)) != 0) return false;

        if (!GetWindowRect(hwnd, out var window)) return false;

        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return false;

        var m = info.rcMonitor;
        return window.Left <= m.Left && window.Top <= m.Top && window.Right >= m.Right && window.Bottom >= m.Bottom;
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }

    private static string? ProcessPath(int pid)
    {
        var handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static ImageSource? LoadIcon(string exePath)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            if (icon is null) return null;
            var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
            source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string WindowText(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        GetWindowText(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static string ClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        GetClassName(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x80;
    private const long WsExLayered = 0x80000;
    private const long WsExTransparent = 0x20;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    private const uint GwOwner = 4;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder className, int maxCount);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder exeName, ref int size);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
