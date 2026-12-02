using System.Globalization;
using Rawr.Core.Diagnostics;
using Rawr.Core.Tools;

namespace Rawr.Core.Clips;

public static class TimelapseFile
{
    public const double OutputFps = 30;

    public static readonly int[] Speeds = [10, 20, 30, 60, 120, 240];

    public static uint Divisor(double canvasFps, int speed) =>
        (uint)Math.Max(1, Math.Round(canvasFps * speed / OutputFps));

    public static string NewRawPath(string folder, DateTime now) =>
        Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $".Rawr Timelapse {now:yyyy-MM-dd HH-mm-ss}.rawr-raw.mp4"));

    public static string FinalPathFor(string rawPath)
    {
        var folder = Path.GetDirectoryName(rawPath)!;
        var name = Path.GetFileName(rawPath).TrimStart('.').Replace(".rawr-raw", string.Empty, StringComparison.Ordinal);
        var stem = Path.GetFileNameWithoutExtension(name);
        var path = Path.Combine(folder, name);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{stem} ({i}).mp4");
        return path;
    }

    public static async Task SpeedUpAsync(string ffmpeg, string rawPath, string finalPath, int speed, CancellationToken ct = default)
    {
        var factor = Math.Max(1, speed).ToString(CultureInfo.InvariantCulture);
        string[] args =
        [
            "-hide_banner", "-nostdin", "-y", "-v", "error",
            "-i", rawPath,
            "-map", "0:v:0", "-c", "copy", "-bsf:v", $"setts=ts=TS/{factor}:duration=DURATION/{factor}",
            "-movflags", "+faststart",
            finalPath,
        ];

        var result = await ProcessRunner.RunAsync(ffmpeg, args, ct: ct).ConfigureAwait(false);
        if (result.ExitCode != 0 || !File.Exists(finalPath))
        {
            throw new IOException($"FFmpeg could not finish the timelapse: {result.StdErr.Trim()}");
        }

        try
        {
            File.Delete(rawPath);
        }
        catch (IOException ex)
        {
            Log.Warn($"Could not delete the raw timelapse {rawPath}: {ex.Message}");
        }
    }
}
