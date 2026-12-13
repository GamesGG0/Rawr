using System.Globalization;
using Rawr.Core.Diagnostics;
using Rawr.Core.Export;
using Rawr.Core.Media;
using Rawr.Core.Tools;

namespace Rawr.Core.Clips;

public static class ClipSync
{
    public const double Tolerance = 0.04;
    public const long MaxBytes = 800L * 1024 * 1024;

    public static async Task<double> LeadSecondsAsync(string ffprobe, string path, CancellationToken ct = default)
    {
        var result = await ProcessRunner.RunAsync(ffprobe,
            ["-v", "error", "-select_streams", "v:0", "-read_intervals", "%+#1", "-show_entries", "packet=pts_time", "-of", "csv=p=0", path],
            ct: ct).ConfigureAwait(false);
        var line = result.StdOut.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return result.ExitCode == 0 && double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var pts) && pts < -Tolerance
            ? -pts
            : 0;
    }

    public static IReadOnlyList<string> RemuxArgs(string input, string output, int leadMilliseconds, IReadOnlyList<string?> titles)
    {
        var offset = (leadMilliseconds / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
        var args = new List<string>
        {
            "-hide_banner", "-nostdin", "-y", "-v", "error",
            "-i", input,
            "-itsoffset", offset, "-i", input,
            "-map", "1:v:0", "-map", "0:a",
            "-c:v", "copy", "-c:a", "aac", "-b:a", "192k",
            "-af", $"adelay={leadMilliseconds}:all=1",
            "-use_editlist", "0", "-movflags", "+faststart",
        };
        for (var i = 0; i < titles.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(titles[i])) continue;
            args.Add($"-metadata:s:a:{i}");
            args.Add($"title={titles[i]}");
        }

        args.Add(output);
        return args;
    }

    public static async Task<bool> FixAsync(string ffmpeg, string ffprobe, string path, CancellationToken ct = default)
    {
        string? temp = null;
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > MaxBytes) return false;
            var lead = await LeadSecondsAsync(ffprobe, path, ct).ConfigureAwait(false);
            if (lead <= 0) return false;

            var info = await MediaProbe.ProbeAsync(ffprobe, path).ConfigureAwait(false);
            if (info.Video is null || info.AudioTracks.Count == 0) return false;

            var milliseconds = (int)Math.Ceiling(lead * 1000);
            temp = OutputPaths.TempPathFor(path);
            var result = await ProcessRunner.RunAsync(ffmpeg, RemuxArgs(path, temp, milliseconds, info.AudioTracks.Select(t => t.Title).ToList()), ct: ct)
                .ConfigureAwait(false);
            if (result.ExitCode != 0 || !File.Exists(temp))
            {
                Log.Warn($"Could not align audio and video of {Path.GetFileName(path)}: {result.StdErr.Trim()}");
                return false;
            }

            var source = ClipSourceStore.Read(path);
            var created = File.GetCreationTime(path);
            File.Move(temp, path, overwrite: true);
            temp = null;
            File.SetCreationTime(path, created);
            if (source is not null) ClipSourceStore.Write(path, source);
            Log.Info($"Aligned audio and video of {Path.GetFileName(path)} ({milliseconds} ms)");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Warn($"Could not align audio and video of {Path.GetFileName(path)}: {ex.Message}");
            return false;
        }
        finally
        {
            if (temp is not null)
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
