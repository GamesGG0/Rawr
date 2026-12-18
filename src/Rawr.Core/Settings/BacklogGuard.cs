namespace Rawr.Core.Settings;

public enum BacklogAction
{
    None,
    Warn,
    Lower,
}

public sealed class BacklogGuard
{
    public const double LimitSeconds = 4;

    public const int ChecksNeeded = 2;

    public const int MaxLevel = 2;

    public static readonly TimeSpan WarnAgain = TimeSpan.FromMinutes(30);

    private int _behind;
    private long? _lastWarning;

    public int Level { get; private set; }

    public bool Behind { get; private set; }

    public void Reset()
    {
        Level = 0;
        _behind = 0;
        _lastWarning = null;
        Behind = false;
    }

    public BacklogAction Observe(double seconds, long nowMs, bool canLower)
    {
        Behind = false;
        if (seconds < LimitSeconds)
        {
            _behind = 0;
            return BacklogAction.None;
        }

        if (++_behind < ChecksNeeded) return BacklogAction.None;
        _behind = 0;
        Behind = true;
        if (canLower && Level < MaxLevel)
        {
            Level++;
            return BacklogAction.Lower;
        }

        if (_lastWarning is { } last && nowMs - last < WarnAgain.TotalMilliseconds) return BacklogAction.None;
        _lastWarning = nowMs;
        return BacklogAction.Warn;
    }
}
