using System.IO;
using Rawr.Core;
using Rawr.Core.Clips;
using Rawr.Core.Diagnostics;
using Rawr.Core.Media;
using Rawr.Core.Tools;

namespace Rawr.Services;

public sealed partial class RecorderService
{
    private static readonly TimeSpan RescueLimit = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan StalledRescueLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan NewBufferHead = TimeSpan.FromSeconds(3);

    private static string RescueFolder => Path.Combine(AppPaths.Local, "rescue");

    private readonly List<string> _rescued = [];
    private long _bufferStarted;
    private bool _restarting;
    private bool _stalled;
    private bool _clipAfterRestart;

    public event Action<string>? EarlierPartSaved;

    private int BufferSeconds => _recorder.Options?.BufferSeconds ?? 0;

    private void DiscardRescued()
    {
        foreach (var path in _rescued) BufferRescue.Delete(path);
        _rescued.Clear();
    }

    private static void ClearRescueFolder()
    {
        if (!Directory.Exists(RescueFolder)) return;
        foreach (var path in Directory.GetFiles(RescueFolder, "*.mp4")) BufferRescue.Delete(path);
    }

    private void ExpireRescued()
    {
        if (_rescued.Count == 0 || _saving || _restarting || State != RecorderState.Recording) return;
        if (Environment.TickCount64 - _bufferStarted > BufferSeconds * 1000L) DiscardRescued();
    }

    private async Task RescueBufferAsync()
    {
        try
        {
            using var limit = new CancellationTokenSource(_stalled ? StalledRescueLimit : RescueLimit);
            var saving = await RunGatedAsync(() => Task.FromResult(_recorder.BeginSave(limit.Token)));
            var path = await saving;
            Directory.CreateDirectory(RescueFolder);
            var kept = Path.Combine(RescueFolder, $"{Guid.NewGuid():N}.mp4");
            await Task.Run(() => File.Move(path, kept));
            _rescued.Add(kept);
            Log.Info("Kept the replay buffer before restarting the recorder");
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not keep the replay buffer before restarting: {ex.Message}");
        }
    }

    private async Task SaveAfterRestartAsync()
    {
        await Task.Delay(NewBufferHead);
        await SaveClipAsync();
    }

    private async Task AddRescuedAsync(string clip)
    {
        if (_rescued.Count == 0 || ToolLocator.FindFfmpeg() is not { } ffmpeg || ToolLocator.FindFfprobe() is not { } ffprobe) return;

        var wanted = BufferSeconds;
        foreach (var older in Enumerable.Reverse(_rescued).ToList())
        {
            try
            {
                await ClipSync.FixAsync(ffmpeg, ffprobe, older);
                var newer = await MediaProbe.ProbeAsync(ffprobe, clip);
                var missing = wanted - newer.Duration;
                if (missing < BufferRescue.WorthAdding) return;

                var info = await MediaProbe.ProbeAsync(ffprobe, older);
                var start = Math.Max(0, info.Duration - missing);
                var titles = info.AudioTracks.Select(t => t.Title).ToList();
                if (BufferRescue.CanJoin(info, newer))
                {
                    if (!await BufferRescue.PrependAsync(ffmpeg, older, clip, start, titles)) return;
                    Log.Info($"Added the video from before the restart to {Path.GetFileName(clip)}");
                    continue;
                }

                var part = Path.Combine(Path.GetDirectoryName(clip)!, $"{Path.GetFileNameWithoutExtension(clip)}-before.mp4");
                if (await BufferRescue.RunAsync(ffmpeg, BufferRescue.TailArgs(older, part, start, titles), part)) EarlierPartSaved?.Invoke(part);
                return;
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not use the video from before the restart: {ex.Message}");
                return;
            }
        }
    }
}
