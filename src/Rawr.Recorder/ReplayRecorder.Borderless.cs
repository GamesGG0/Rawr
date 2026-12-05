using Rawr.Core.Diagnostics;
using ObsKit.NET.Scenes;
using ObsKit.NET.Sources;

namespace Rawr.Recorder;

public sealed partial class ReplayRecorder
{
    private const long MonitorMethodAuto = 0;
    private const long MonitorMethodDxgi = 1;

    private static readonly bool CaptureBorderIsForced = !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348);

    private readonly List<(MonitorCapture Capture, SceneItem Item)> _borderless = [];

    private void PreferBorderlessCapture(MonitorCapture capture, SceneItem item)
    {
        if (!CaptureBorderIsForced) return;
        capture.Update(settings => settings.Set("method", MonitorMethodDxgi));
        lock (_sessionLock) _borderless.Add((capture, item));
    }

    private async void CheckBorderlessCapture()
    {
        if (!CaptureBorderIsForced) return;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            lock (_sessionLock)
            {
                for (var i = _borderless.Count - 1; i >= 0; i--)
                {
                    var (capture, item) = _borderless[i];
                    if (!item.IsVisible || capture.Width > 0) continue;
                    capture.Update(settings => settings.Set("method", MonitorMethodAuto));
                    _borderless.RemoveAt(i);
                    Log.Warn("Borderless screen capture returned no picture; using the automatic capture method");
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not check the borderless screen capture", ex);
        }
    }
}
