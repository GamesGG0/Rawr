using Rawr.Core.Diagnostics;
using ObsKit.NET.Encoders;
using ObsKit.NET.Outputs;

namespace Rawr.Recorder;

public sealed partial class ReplayRecorder
{
    private VideoEncoder? _videoEncoder;
    private readonly List<AudioEncoder> _audioEncoders = [];
    private RecordingOutput? _longRecording;
    private string? _longRecordingPath;

    public event Action<string>? LongRecordingInterrupted;

    public bool IsLongRecording => _longRecording?.IsActive == true;

    public void StartLongRecording(string rawPath)
    {
        if (_replay is null || _videoEncoder is null) throw new InvalidOperationException("The recorder is not running.");
        if (_longRecording is not null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(rawPath)!);

        var output = TryStartLong(rawPath, RecordingFormat.HybridMp4, out var error)
                     ?? TryStartLong(rawPath, RecordingFormat.Mp4, out error)
                     ?? throw new RecorderException(error ?? "unknown error", RecorderFailure.StartFailed);

        (_longRecording, _longRecordingPath) = (output, rawPath);
        Log.Info($"Long recording started: {rawPath}");
    }

    private RecordingOutput? TryStartLong(string rawPath, RecordingFormat format, out string? error)
    {
        var output = new RecordingOutput("Rawr Long Recording", rawPath, null);
        output.SetFormat(format);
        output.WithVideoEncoder(_videoEncoder!, takeOwnership: false);
        for (var i = 0; i < _audioEncoders.Count; i++) output.WithAudioEncoder(_audioEncoders[i], takeOwnership: false, track: i);

        if (output.Start())
        {
            error = null;
            return output;
        }

        error = output.LastError;
        Log.Warn($"Long recording output ({format}) didn't start: {error}");
        output.Dispose();
        return null;
    }

    public string? StopLongRecording()
    {
        if (_longRecording is not { } output) return null;
        var path = _longRecordingPath;
        try
        {
            if (output.IsActive) output.Stop();
        }
        catch (Exception ex)
        {
            Log.Error("Error while stopping the long recording", ex);
        }
        finally
        {
            try
            {
                output.Dispose();
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not release the long recording output: {ex.Message}");
            }

            (_longRecording, _longRecordingPath) = (null, null);
        }

        Log.Info($"Long recording stopped: {path}");
        return path;
    }

    private void StopLongRecordingForSession()
    {
        if (StopLongRecording() is { } path) LongRecordingInterrupted?.Invoke(path);
    }
}
