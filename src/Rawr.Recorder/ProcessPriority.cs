using System.Diagnostics;
using System.Runtime.InteropServices;
using Rawr.Core.Diagnostics;

namespace Rawr.Recorder;

internal static class ProcessPriority
{
    private const int High = 4;
    private const int Realtime = 5;

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTSetProcessSchedulingPriorityClass(IntPtr process, int priority);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTGetProcessSchedulingPriorityClass(IntPtr process, out int priority);

    public static void Raise()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            if (process.PriorityClass is ProcessPriorityClass.Normal) process.PriorityClass = ProcessPriorityClass.AboveNormal;
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not raise the CPU priority: {ex.Message}");
        }

        try
        {
            var self = Process.GetCurrentProcess().Handle;
            var status = D3DKMTSetProcessSchedulingPriorityClass(self, Realtime);
            if (status != 0) status = D3DKMTSetProcessSchedulingPriorityClass(self, High);
            var now = D3DKMTGetProcessSchedulingPriorityClass(self, out var current) == 0 ? current : -1;
            Log.Info(status == 0
                ? $"GPU scheduling priority raised ({(now == Realtime ? "realtime" : now == High ? "high" : now.ToString())}): games can't starve the recorder"
                : $"Could not raise the GPU scheduling priority (0x{status:X8}); a heavy game may slow the recording");
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Log.Warn($"GPU scheduling priority not available: {ex.Message}");
        }
    }

    public static void BoostMuxer(string runtimeDirectory)
    {
        _ = Task.Run(async () =>
        {
            var deadline = DateTime.UtcNow.AddSeconds(6);
            while (DateTime.UtcNow < deadline)
            {
                foreach (var mux in Process.GetProcessesByName("obs-ffmpeg-mux"))
                {
                    using (mux)
                    {
                        try
                        {
                            if (mux.PriorityClass != ProcessPriorityClass.Normal) continue;
                            if (mux.MainModule?.FileName is { } file && file.StartsWith(runtimeDirectory, StringComparison.OrdinalIgnoreCase))
                            {
                                mux.PriorityClass = ProcessPriorityClass.AboveNormal;
                            }
                        }
                        catch (Exception)
                        {
                        }
                    }
                }

                await Task.Delay(150).ConfigureAwait(false);
            }
        });
    }
}
