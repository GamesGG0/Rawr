using System.Globalization;
using Rawr.Core.Diagnostics;
using Rawr.Core.Localization;
using Rawr.Core.Tools;

namespace Rawr.Core.Export;

public sealed record ExportProgress(double Fraction, string? Stage = null);

public sealed class ClipExporter(string ffmpegPath)
{
    public TimeSpan StallTimeout { get; init; } = TimeSpan.FromSeconds(45);

    public async Task<VideoEncoder?> ExportAsync(
        ExportRequest request,
        IProgress<ExportProgress>? progress = null,
        VideoEncoder? softwareFallback = null,
        CancellationToken ct = default)
    {
        try
        {
            await RunOnceAsync(request, progress, ct).ConfigureAwait(false);
            return request.VideoMode == VideoExportMode.Precise ? request.Encoder : null;
        }
        catch (ExportException ex) when (ex.EncoderFailure
                                         && request.Encoder is { IsHardware: true }
                                         && softwareFallback is not null
                                         && !ct.IsCancellationRequested)
        {
            Log.Warn($"Hardware encoder {request.Encoder.Name} failed ({ex.Message}); retrying with {softwareFallback.Name}.");
            progress?.Report(new ExportProgress(0, Loc.F("core.gpuFallback", softwareFallback.FamilyName)));
            var retry = request.With(softwareFallback);
            await RunOnceAsync(retry, progress, ct).ConfigureAwait(false);
            return softwareFallback;
        }
    }

    // A copied video can only start on a keyframe. The audio has to start there too: otherwise the extra
    // video is hidden with an edit list, which Windows' player and Discord ignore, showing the picture late.
    private async Task<double?> CopyStartAsync(ExportRequest request, CancellationToken ct)
    {
        if (request.IsEdited || request.VideoMode != VideoExportMode.FastCopy || request.Source.Video is null || request.Start <= 0) return null;

        var beside = Path.Combine(Path.GetDirectoryName(ffmpegPath) ?? string.Empty, "ffprobe.exe");
        var ffprobe = File.Exists(beside) ? beside : ToolLocator.FindFfprobe();
        if (ffprobe is null) return null;

        var path = request.Source.FilePath;
        var offset = await FirstNumberAsync(ffprobe, ["-show_entries", "format=start_time", path], ct).ConfigureAwait(false) ?? 0;
        var interval = (request.Start + offset).ToString("0.###", CultureInfo.InvariantCulture) + "%+#1";
        var keyframe = await FirstNumberAsync(ffprobe,
            ["-select_streams", "v:0", "-read_intervals", interval, "-show_entries", "packet=pts_time", path], ct).ConfigureAwait(false);
        if (keyframe is null) return null;

        // Rounded up to the next millisecond, so that ffmpeg doesn't fall back to the keyframe before.
        return Math.Min(request.Start, Math.Ceiling((keyframe.Value - offset) * 1000 + 0.5) / 1000);
    }

    private static async Task<double?> FirstNumberAsync(string ffprobe, string[] query, CancellationToken ct)
    {
        var result = await ProcessRunner.RunAsync(ffprobe, ["-v", "error", "-of", "csv=p=0", .. query], ct: ct).ConfigureAwait(false);
        var line = result.StdOut.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return result.ExitCode == 0 && double.TryParse(line?.TrimEnd(','), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private async Task RunOnceAsync(ExportRequest request, IProgress<ExportProgress>? progress, CancellationToken ct)
    {
        var args = FfmpegArgsBuilder.Build(request, await CopyStartAsync(request, ct).ConfigureAwait(false));
        Log.Info("ffmpeg " + string.Join(' ', args.Select(QuoteForLog)));

        var outputDir = Path.GetDirectoryName(Path.GetFullPath(request.OutputPath));
        if (!string.IsNullOrEmpty(outputDir)) Directory.CreateDirectory(outputDir);

        var duration = Math.Max(0.001, request.OutputDuration);
        var lastActivity = Environment.TickCount64;
        var stalled = false;

        using var runCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var watchdog = new Timer(_ =>
        {
            if (Environment.TickCount64 - Interlocked.Read(ref lastActivity) > StallTimeout.TotalMilliseconds)
            {
                stalled = true;
                try
                {
                    runCts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

        ProcessResult result;
        try
        {
            result = await ProcessRunner.RunAsync(ffmpegPath, args, line =>
            {
                Interlocked.Exchange(ref lastActivity, Environment.TickCount64);
                if (progress is null) return;

                if (line.StartsWith("out_time_us=", StringComparison.Ordinal) || line.StartsWith("out_time_ms=", StringComparison.Ordinal))
                {
                    var value = line.AsSpan(line.IndexOf('=') + 1);
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var us) && us >= 0)
                    {
                        progress.Report(new ExportProgress(Math.Clamp(us / 1_000_000.0 / duration, 0, 1)));
                    }
                }
                else if (line == "progress=end")
                {
                    progress.Report(new ExportProgress(1));
                }
            }, runCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stalled && !ct.IsCancellationRequested)
        {
            TryDelete(request.OutputPath);
            if (request.Encoder is { IsHardware: true } hungEncoder) EncoderDetector.MarkHung(hungEncoder.Name);
            throw new ExportException(
                Loc.T("core.encoderStalled"),
                Loc.F("core.encoderStalled.details", StallTimeout.TotalSeconds),
                encoderFailure: true);
        }
        catch (OperationCanceledException)
        {
            TryDelete(request.OutputPath);
            throw;
        }

        if (result.ExitCode != 0)
        {
            TryDelete(request.OutputPath);
            var tail = Tail(result.StdErr, 14);
            Log.Error($"ffmpeg exited with {result.ExitCode}: {tail}");
            var encoderFailure = request.VideoMode == VideoExportMode.Precise
                                 && request.Encoder is { IsHardware: true }
                                 && LooksLikeEncoderError(result.StdErr, request.Encoder.Name);
            throw new ExportException(Loc.T("core.exportFailed"), tail, encoderFailure);
        }

        var output = new FileInfo(request.OutputPath);
        if (!output.Exists || output.Length == 0)
        {
            throw new ExportException(Loc.T("core.exportEmpty"));
        }
    }

    private static bool LooksLikeEncoderError(string stderr, string encoderName) =>
        stderr.Contains(encoderName, StringComparison.OrdinalIgnoreCase)
        || stderr.Contains("Error while opening encoder", StringComparison.OrdinalIgnoreCase)
        || stderr.Contains("Could not open encoder", StringComparison.OrdinalIgnoreCase)
        || stderr.Contains("encoder", StringComparison.OrdinalIgnoreCase);

    private static string Tail(string text, int lines)
    {
        var all = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(Environment.NewLine, all.Skip(Math.Max(0, all.Length - lines)));
    }

    private static string QuoteForLog(string arg) =>
        arg.Contains(' ', StringComparison.Ordinal) || arg.Contains(';', StringComparison.Ordinal) ? $"\"{arg}\"" : arg;

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
