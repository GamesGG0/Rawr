using Rawr.Core.Diagnostics;
using ObsKit.NET.Encoders;
using ObsKit.NET.Outputs;

namespace Rawr.Recorder;

public sealed partial class ReplayRecorder
{
    private RecordingOutput? _timelapse;
    private string? _timelapsePath;

    public event Action<string>? TimelapseInterrupted;

    public bool IsTimelapseRunning => _timelapse?.IsActive == true;

    public void StartTimelapse(string rawPath, uint divisor)
    {
        if (_replay is null) throw new InvalidOperationException("The recorder is not running.");
        if (_timelapse is not null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(rawPath)!);

        var output = TryStart(rawPath, divisor, RecordingFormat.HybridMp4, out var error)
                     ?? TryStart(rawPath, divisor, RecordingFormat.Mp4, out error)
                     ?? throw new RecorderException(error ?? "unknown error", RecorderFailure.StartFailed);

        (_timelapse, _timelapsePath) = (output, rawPath);
        Log.Info($"Timelapse started: 1 of every {divisor} frames -> {rawPath}");
    }

    private static RecordingOutput? TryStart(string rawPath, uint divisor, RecordingFormat format, out string? error)
    {
        var video = VideoEncoder.CreateX264("Timelapse video", 4000, "veryfast", RateControl.CRF, 22);
        video.FrameRateDivisor = Math.Max(1, divisor);
        video.Update(settings => settings.Set("keyint_sec", 10L));

        var audio = AudioEncoder.CreateAac("Timelapse audio", 64, 5);

        var output = new RecordingOutput("Rawr Timelapse", rawPath, null);
        output.SetFormat(format);
        output.WithVideoEncoder(video, takeOwnership: true);
        output.WithAudioEncoder(audio, takeOwnership: true, track: 0);

        if (output.Start())
        {
            error = null;
            return output;
        }

        error = output.LastError;
        Log.Warn($"Timelapse output ({format}) didn't start: {error}");
        output.Dispose();
        return null;
    }

    public string? StopTimelapse()
    {
        if (_timelapse is not { } output) return null;
        var path = _timelapsePath;
        try
        {
            if (output.IsActive) output.Stop();
        }
        catch (Exception ex)
        {
            Log.Error("Error while stopping the timelapse", ex);
        }
        finally
        {
            try
            {
                output.Dispose();
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not release the timelapse output: {ex.Message}");
            }

            (_timelapse, _timelapsePath) = (null, null);
        }

        Log.Info($"Timelapse stopped: {path}");
        return path;
    }

    private void StopTimelapseForSession()
    {
        if (StopTimelapse() is { } path) TimelapseInterrupted?.Invoke(path);
    }
}
