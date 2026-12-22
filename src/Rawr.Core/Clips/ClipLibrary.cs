using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rawr.Core.Diagnostics;
using Rawr.Core.Tools;

namespace Rawr.Core.Clips;

public sealed record ClipFile(string FilePath, string Name, DateTime Created, long Size);

public sealed record ClipPreview(string? ThumbnailPath, double Duration);

public static class ClipLibrary
{
    private static readonly HashSet<string> ClipExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".mov", ".m4v",
    };

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
    };

    public static bool IsImage(string path) => ImageExtensions.Contains(Path.GetExtension(path));

    public static IReadOnlyList<ClipFile> ScanImages(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles()
                .Where(f => ImageExtensions.Contains(f.Extension) && !f.Name.StartsWith('.'))
                .Select(f => new ClipFile(f.FullName, Path.GetFileNameWithoutExtension(f.Name), f.CreationTime, f.Length))
                .OrderByDescending(c => c.Created)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not list screenshots in {folder}: {ex.Message}");
            return [];
        }
    }

    public static string DefaultThumbnailDirectory { get; } = Path.Combine(AppPaths.Local, "thumbs");

    public static string ThumbnailDirectory { get; set; } = DefaultThumbnailDirectory;

    public static IReadOnlyList<ClipFile> Scan(string folder, bool recursive = false)
    {
        if (!Directory.Exists(folder)) return [];
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles("*", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                .Where(f => ClipExtensions.Contains(f.Extension) && !IsTemporary(f.Name))
                .Select(f => new ClipFile(f.FullName, Path.GetFileNameWithoutExtension(f.Name), f.CreationTime, f.Length))
                .OrderByDescending(c => c.Created)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not list clips in {folder}: {ex.Message}");
            return [];
        }
    }

    internal static bool IsTemporary(string fileName) =>
        fileName.StartsWith('.') && (fileName.Contains(".rawr-", StringComparison.OrdinalIgnoreCase)
                                     || fileName.Contains(".meowclipper-", StringComparison.OrdinalIgnoreCase));

    public static async Task<ClipPreview> GetPreviewAsync(string ffmpeg, string ffprobe, ClipFile clip, CancellationToken ct = default)
    {
        Directory.CreateDirectory(ThumbnailDirectory);
        var key = CacheKey(clip);
        var thumbnail = Path.Combine(ThumbnailDirectory, key + ".jpg");
        var meta = Path.Combine(ThumbnailDirectory, key + ".json");

        if (File.Exists(thumbnail) && File.Exists(meta))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<CachedMeta>(await File.ReadAllTextAsync(meta, ct).ConfigureAwait(false));
                if (cached is not null) return new ClipPreview(thumbnail, cached.Duration);
            }
            catch (JsonException)
            {
            }
        }

        var duration = await ProbeDurationAsync(ffprobe, clip.FilePath, ct).ConfigureAwait(false);
        var seek = duration > 2 ? Math.Min(1.0, duration / 3) : 0;
        var result = await ProcessRunner.RunAsync(ffmpeg,
        [
            "-hide_banner", "-nostdin", "-v", "error", "-y",
            "-ss", seek.ToString("0.###", CultureInfo.InvariantCulture), "-i", clip.FilePath,
            "-frames:v", "1", "-vf", "scale=384:-2", "-q:v", "5", thumbnail,
        ], ct: ct).ConfigureAwait(false);

        if (result.ExitCode != 0 || !File.Exists(thumbnail))
        {
            Log.Warn($"No thumbnail for {clip.FilePath}: {result.StdErr.Trim()}");
            thumbnail = string.Empty;
        }

        await File.WriteAllTextAsync(meta, JsonSerializer.Serialize(new CachedMeta(duration)), ct).ConfigureAwait(false);
        return new ClipPreview(string.IsNullOrEmpty(thumbnail) ? null : thumbnail, duration);
    }

    internal static string CacheKey(ClipFile clip)
    {
        var lastWrite = File.Exists(clip.FilePath) ? File.GetLastWriteTimeUtc(clip.FilePath).Ticks : 0;
        var text = $"{clip.FilePath.ToLowerInvariant()}|{clip.Size}|{lastWrite}";
        return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text)))[..20].ToLowerInvariant();
    }

    private static async Task<double> ProbeDurationAsync(string ffprobe, string path, CancellationToken ct)
    {
        var result = await ProcessRunner.RunAsync(ffprobe,
            ["-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", path], ct: ct).ConfigureAwait(false);
        return double.TryParse(result.StdOut.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
    }

    private sealed record CachedMeta(double Duration);
}
