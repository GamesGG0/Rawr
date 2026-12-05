using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;

namespace Rawr.Services;

public sealed class HoldWatcher
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(40);

    private readonly DispatcherTimer _timer;
    private DateTime _pressedAt;
    private int _virtualKey;
    private TimeSpan _hold;
    private Action? _onTap;
    private Action? _onHold;

    public HoldWatcher(Dispatcher dispatcher)
    {
        _timer = new DispatcherTimer(PollInterval, DispatcherPriority.Input, (_, _) => Poll(), dispatcher);
        _timer.Stop();
    }

    public bool IsWatching => _timer.IsEnabled;

    public void Watch(Key key, TimeSpan hold, Action onTap, Action onHold)
    {
        if (_timer.IsEnabled) return;
        _virtualKey = KeyInterop.VirtualKeyFromKey(key);
        _hold = hold;
        _onTap = onTap;
        _onHold = onHold;
        _pressedAt = DateTime.UtcNow;
        _timer.Start();
    }

    private void Poll()
    {
        var down = (GetAsyncKeyState(_virtualKey) & 0x8000) != 0;
        if (!down)
        {
            _timer.Stop();
            _onTap?.Invoke();
            return;
        }

        if (DateTime.UtcNow - _pressedAt < _hold) return;
        _timer.Stop();
        _onHold?.Invoke();
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
