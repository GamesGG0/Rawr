using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rawr.Core.Diagnostics;

namespace Rawr.Recorder;

internal static unsafe partial class ObsNative
{
    private static readonly BlockingCollection<(IntPtr Task, IntPtr Param, ManualResetEventSlim? Done)> Tasks = new();
    private static Thread? _taskThread;

    [LibraryImport("obs")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool obs_wait_for_destroy_queue();

    [LibraryImport("obs", StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool obs_set_audio_monitoring_device(string name, string id);

    public static bool DisableAudioMonitoring() => obs_set_audio_monitoring_device("None", "rawr-no-monitoring");

    [LibraryImport("RTWorkQ")]
    private static partial int RtwqStartup();

    private static bool _workQueuesStarted;

    public static void StartAudioWorkQueues()
    {
        if (_workQueuesStarted) return;
        try
        {
            var result = RtwqStartup();
            _workQueuesStarted = result >= 0;
            if (!_workQueuesStarted) Log.Warn($"Could not start the audio work queues: 0x{result:X8}");
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            Log.Warn($"Could not start the audio work queues: {ex.Message}");
        }
    }

    [LibraryImport("obs")]
    private static partial void obs_set_ui_task_handler(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte, void> handler);

    public static void WaitForDestroyQueue()
    {
        try
        {
            obs_wait_for_destroy_queue();
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            Log.Warn($"Could not wait for OBS to release its sources: {ex.Message}");
        }
    }

    public static void InstallUiTaskHandler()
    {
        if (_taskThread is not null) return;
        _taskThread = new Thread(RunTasks) { IsBackground = true, Name = "OBS UI tasks" };
        _taskThread.Start();
        try
        {
            obs_set_ui_task_handler(&QueueTask);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            Log.Warn($"Could not give OBS a UI task handler: {ex.Message}");
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void QueueTask(IntPtr task, IntPtr param, byte wait)
    {
        try
        {
            if (Thread.CurrentThread == _taskThread)
            {
                Run(task, param);
                return;
            }

            if (wait == 0)
            {
                Tasks.Add((task, param, null));
                return;
            }

            using var done = new ManualResetEventSlim();
            Tasks.Add((task, param, done));
            done.Wait();
        }
        catch (Exception ex)
        {
            Log.Error("OBS UI task failed", ex);
        }
    }

    private static void RunTasks()
    {
        foreach (var (task, param, done) in Tasks.GetConsumingEnumerable())
        {
            try
            {
                Run(task, param);
            }
            catch (Exception ex)
            {
                Log.Error("OBS UI task failed", ex);
            }
            finally
            {
                done?.Set();
            }
        }
    }

    private static void Run(IntPtr task, IntPtr param) => ((delegate* unmanaged[Cdecl]<IntPtr, void>)task)(param);
}
