using System.Globalization;
using Rawr.Core.Diagnostics;
using Rawr.Core.Export;
using Rawr.Core.Media;
using Rawr.Core.Tools;

namespace Rawr.Core.Clips;

public static class BufferRescue
{
    public const double WorthAdding = 1;

    public static bool CanJoin(MediaInfo older, MediaInfo newer) =>
        older.Video is { } a && newer.Video is { } b
        && a.Width == b.Width && a.Height == b.Height && Math.Abs(a.FrameRate - b.FrameRate) < 0.5
        && older.AudioTracks.Count == newer.AudioTracks.Count;

    public static IReadOnlyList<string> TailArgs(string input, string output, double startSeconds, IReadOnlyList<string?> titles)
    {
        var args = Start();
        args.AddRange(["-ss", Math.Max(0, startSeconds).ToString("0.###", CultureInfo.InvariantCulture), "-i", input]);
        args.AddRange(["-map", "0", "-c", "copy", "-avoid_negative_ts", "make_zero", "-use_editlist", "0"]);
        return Finish(args, output, titles);
    }

    public static IReadOnlyList<string> JoinArgs(string list, string output, IReadOnlyList<string?> titles)
    {
        var args = Start();
        args.AddRange(["-f", "concat", "-safe", "0", "-i", list, "-map", "0", "-c", "copy", "-use_editlist", "0"]);
        return Finish(args, output, titles);
    }

    public static string ListText(params string[] paths) =>
        string.Concat(paths.Select(p => $"file '{p.Replace('\\', '/').Replace("'", "'\\''")}'\n"));

    public static async Task<bool> PrependAsync(string ffmpeg, string older, string clip, double olderStart, IReadOnlyList<string?> titles, CancellationToken ct = default)
    {
        var tail = OutputPaths.TempPathFor(clip);
        var joined = OutputPaths.TempPathFor(clip);
        var list = tail + ".txt";
        try
        {
            if (!await RunAsync(ffmpeg, TailArgs(older, tail, olderStart, titles), tail, ct).ConfigureAwait(false)) return false;
            await File.WriteAllTextAsync(list, ListText(tail, clip), ct).ConfigureAwait(false);
            if (!await RunAsync(ffmpeg, JoinArgs(list, joined, titles), joined, ct).ConfigureAwait(false)) return false;

            var source = ClipSourceStore.Read(clip);
            var created = File.GetCreationTime(clip);
            File.Move(joined, clip, overwrite: true);
            File.SetCreationTime(clip, created);
            if (source is not null) ClipSourceStore.Write(clip, source);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Warn($"Could not add the earlier video to {Path.GetFileName(clip)}: {ex.Message}");
            return false;
        }
        finally
        {
            Delete(tail);
            Delete(joined);
            Delete(list);
        }
    }

    public static async Task<bool> RunAsync(string ffmpeg, IReadOnlyList<string> args, string output, CancellationToken ct = default)
    {
        var result = await ProcessRunner.RunAsync(ffmpeg, args, ct: ct).ConfigureAwait(false);
        if (result.ExitCode == 0 && File.Exists(output)) return true;
        Log.Warn($"Could not write {Path.GetFileName(output)}: {result.StdErr.Trim()}");
        return false;
    }

    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static List<string> Start() => ["-hide_banner", "-nostdin", "-y", "-v", "error"];

    private static List<string> Finish(List<string> args, string output, IReadOnlyList<string?> titles)
    {
        for (var i = 0; i < titles.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(titles[i])) continue;
            args.Add($"-metadata:s:a:{i}");
            args.Add($"title={titles[i]}");
        }

        args.AddRange(["-movflags", "+faststart", output]);
        return args;
    }
}
