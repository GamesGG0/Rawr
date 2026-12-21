namespace Rawr.Core.Diagnostics;

// Notes in the log when the window stops answering, so a hang that ends with the app being killed still leaves a trace.
public sealed class UiWatchdog(Action<string> log, Func<string> context)
{
    public const long ThresholdMs = 3000;
    private const long ReportEveryMs = 30_000;
    private const long SuspendGapMs = 5000;

    private long _beat;
    private long _lastCheck;
    private long _hangStart = -1;
    private long _nextReport;

    public void Beat(long now) => Volatile.Write(ref _beat, now);

    public void Check(long now)
    {
        var gap = _lastCheck == 0 ? 0 : now - _lastCheck;
        _lastCheck = now;
        if (Volatile.Read(ref _beat) == 0 || gap > SuspendGapMs)
        {
            // Nothing to compare with yet, or the PC was asleep and every clock jumped.
            Beat(now);
            _hangStart = -1;
            return;
        }

        var silent = now - Volatile.Read(ref _beat);
        if (silent < ThresholdMs)
        {
            if (_hangStart >= 0)
            {
                log($"The window answers again after {(now - _hangStart) / 1000.0:0.#} s");
                _hangStart = -1;
            }

            return;
        }

        if (_hangStart < 0)
        {
            _hangStart = Volatile.Read(ref _beat);
            _nextReport = now + ReportEveryMs;
            log($"The window stopped answering ({Describe()})");
        }
        else if (now >= _nextReport)
        {
            _nextReport = now + ReportEveryMs;
            log($"The window has not answered for {(now - _hangStart) / 1000} s ({Describe()})");
        }
    }

    private string Describe()
    {
        try
        {
            var memory = GC.GetGCMemoryInfo();
            var free = (memory.TotalAvailableMemoryBytes - memory.MemoryLoadBytes) / (1024 * 1024);
            return $"{context()}, free memory {free} MB, Rawr uses {Environment.WorkingSet / (1024 * 1024)} MB";
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }
}
