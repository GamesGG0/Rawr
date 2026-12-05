using Rawr.Core.Diagnostics;
using ObsKit.NET;
using ObsKit.NET.Native.Types;
using ObsKit.NET.Outputs;
using ObsKit.NET.Sources;

namespace Rawr.Recorder;

public sealed partial class ReplayRecorder
{
    private string? _gameMonitorName;
    private MonitorCapture? _gameMonitor;
    private ObsKit.NET.Scenes.SceneItem? _gameMonitorItem;
    private string? _gameMonitorFor;
    private bool _usingGameMonitor;

    public void SetGameMonitor(string? deviceName)
    {
        _gameMonitorName = deviceName;
        ApplyGameMonitor();
    }

    private void ApplyGameMonitor()
    {
        if (_scene is null) return;
        var useMonitor = _windowMode && _gameMonitorName is not null;
        if (useMonitor && !string.Equals(_gameMonitorFor, _gameMonitorName, StringComparison.OrdinalIgnoreCase))
        {
            RemoveGameMonitor();
            CreateGameMonitor(_gameMonitorName!);
            if (_gameMonitorItem is null) useMonitor = false;
        }

        _gameMonitorItem?.SetVisible(useMonitor);
        _windowItem?.SetVisible(_windowMode && (!useMonitor || Options?.GameAudioOnly == true));
        if (useMonitor == _usingGameMonitor) return;
        _usingGameMonitor = useMonitor;
        if (useMonitor) CheckBorderlessCapture();
        Log.Info(useMonitor
            ? $"Fullscreen game in front: recording its screen {_gameMonitorName} (every frame, unlike window capture)"
            : _windowMode ? "Game windowed or in the background: recording its window" : "Game screen capture off");
    }

    private void CreateGameMonitor(string deviceName)
    {
        try
        {
            var info = MonitorCapture.AvailableMonitors.FirstOrDefault(m => string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
            if (info is null)
            {
                Log.Warn($"Screen {deviceName} not found for the fullscreen game");
                return;
            }

            var options = Options!;
            var capture = MonitorCapture.FromMonitor(info, true);
            _gameMonitorItem = _scene!.AddSource(capture, item =>
            {
                item.SetBounds(ScaleInner, options.BaseWidth, options.BaseHeight);
                item.SetVisible(false);
            });
            _gameMonitor = capture;
            PreferBorderlessCapture(capture, _gameMonitorItem);
            _gameMonitorFor = deviceName;
            RestackTop();
        }
        catch (Exception ex)
        {
            Log.Error($"Could not capture screen {deviceName} for the game", ex);
            RemoveGameMonitor();
        }
    }

    private void RemoveGameMonitor()
    {
        lock (_sessionLock) _borderless.RemoveAll(b => ReferenceEquals(b.Capture, _gameMonitor));
        try
        {
            _gameMonitorItem?.Remove();
            _gameMonitor?.Remove();
            _gameMonitorItem?.Dispose();
            _gameMonitor?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("Error while removing the game's screen capture", ex);
        }

        _gameMonitorItem = null;
        _gameMonitor = null;
        _gameMonitorFor = null;
        _usingGameMonitor = false;
    }

    private void RestackTop()
    {
        _focusItem?.MoveToTop();
        foreach (var id in _overlayOrder)
        {
            if (_overlays.TryGetValue(id, out var overlay)) overlay.Item.MoveToTop();
        }
    }

    private readonly object _snapshotGate = new();
    private Timer? _snapshotTimer;
    private IDisposable? _snapshotSubscription;
    private bool _sampling;
    private uint _snapshotWidth;
    private uint _snapshotHeight;
    private long _snapshotStartedAt;
    private long _lastSampleAt;
    private volatile bool _snapshotTaken;

    private void StartSnapshots(uint width, uint height)
    {
        lock (_snapshotGate)
        {
            _snapshotWidth = width;
            _snapshotHeight = height;
            _sampling = true;
            _lastSampleAt = 0;
            _snapshotTimer = new Timer(_ => SnapshotTick(), null, 500, 500);
        }
    }

    private void SnapshotTick()
    {
        lock (_snapshotGate)
        {
            if (!_sampling) return;
            var now = Environment.TickCount64;
            if (_snapshotSubscription is not null)
            {
                if (!_snapshotTaken && now - _snapshotStartedAt < 1500) return;
                DisposeSnapshotSubscription();
                _lastSampleAt = now;
                return;
            }

            if (_target is null || _outOfFocus || !IsGameHooked || now - _lastSampleAt < 2000) return;
            _snapshotTaken = false;
            _snapshotStartedAt = now;
            try
            {
                _snapshotSubscription = Obs.SubscribeRawVideo(VideoFormat.BGRA, _snapshotWidth, _snapshotHeight, OnSnapshot, 1);
            }
            catch (Exception ex)
            {
                Log.Warn($"Game snapshot failed: {ex.Message}");
                _lastSampleAt = now;
            }
        }
    }

    private void DisposeSnapshotSubscription()
    {
        try
        {
            _snapshotSubscription?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("Error while stopping a game snapshot", ex);
        }

        _snapshotSubscription = null;
    }

    private void StopSnapshots()
    {
        Timer? timer;
        lock (_snapshotGate)
        {
            _sampling = false;
            timer = _snapshotTimer;
            _snapshotTimer = null;
            DisposeSnapshotSubscription();
        }

        timer?.Dispose();
    }

    private TaskCompletionSource<string>? _pendingSave;

    private static readonly TimeSpan SaveStallLimit = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan SaveLimit = TimeSpan.FromMinutes(4);

    private void OnReplaySaved(object? sender, ReplaySavedEventArgs e) => Volatile.Read(ref _pendingSave)?.TrySetResult(e.Path ?? string.Empty);

    public Task<string> BeginSave(CancellationToken ct = default)
    {
        var replay = _replay ?? throw new InvalidOperationException("The recorder is not running.");
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _pendingSave, pending);
        replay.Save();
        ProcessPriority.BoostMuxer(Options?.RuntimeDirectory ?? AppContext.BaseDirectory);
        return WaitForSaveAsync(pending, ct);
    }

    private async Task<string> WaitForSaveAsync(TaskCompletionSource<string> pending, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        var lastProgress = started;
        var lastFrames = ReplayFrames;
        var slowLogged = false;
        while (true)
        {
            var finished = await Task.WhenAny(pending.Task, Task.Delay(1000, ct)).ConfigureAwait(false);
            if (finished == pending.Task) break;
            ct.ThrowIfCancellationRequested();

            var now = DateTime.UtcNow;
            var frames = ReplayFrames;
            if (frames > lastFrames)
            {
                lastFrames = frames;
                lastProgress = now;
            }

            if (!slowLogged && now - started > TimeSpan.FromSeconds(10))
            {
                slowLogged = true;
                Log.Warn("Saving is slow (the encoder is behind, the PC is busy); still waiting for the file");
            }

            if (now - lastProgress > SaveStallLimit || now - started > SaveLimit)
            {
                throw new TimeoutException(now - lastProgress > SaveStallLimit
                    ? $"The encoder produced no frames for {SaveStallLimit.TotalSeconds:0} s while saving."
                    : $"The clip wasn't written after {SaveLimit.TotalMinutes:0} minutes.");
            }
        }

        var path = await pending.Task.ConfigureAwait(false);
        if (string.IsNullOrEmpty(path)) throw new RecorderException(Core.Localization.Loc.T("rec.noPath"), RecorderFailure.NoPath);
        path = Path.GetFullPath(path);
        var seconds = (DateTime.UtcNow - started).TotalSeconds;
        Log.Info($"Replay saved in {seconds:0.0} s: {path}");
        return path;
    }
}
