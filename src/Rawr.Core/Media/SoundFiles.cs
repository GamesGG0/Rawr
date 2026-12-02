using System.Security.Cryptography;
using System.Text;
using Rawr.Core.Diagnostics;
using Rawr.Core.Tools;

namespace Rawr.Core.Media;

public static class SoundFiles
{
    public static readonly TimeSpan MaxLength = TimeSpan.FromSeconds(15);

    private static readonly HashSet<string> NativelyPlayable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".wav", ".mp3", ".wma", ".m4a", ".aac",
    };

    private static readonly HashSet<string> Convertible = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ogg", ".oga", ".opus", ".flac",
    };

    public static bool IsSupported(string path) =>
        NativelyPlayable.Contains(Path.GetExtension(path)) || Convertible.Contains(Path.GetExtension(path));

    public static bool NeedsConversion(string path) => !NativelyPlayable.Contains(Path.GetExtension(path));

    public static string CachePathFor(string path, string cacheDirectory)
    {
        var info = new FileInfo(path);
        var stamp = info.Exists ? $"{info.Length}|{info.LastWriteTimeUtc.Ticks}" : "missing";
        var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{Path.GetFullPath(path).ToLowerInvariant()}|{stamp}")));
        return Path.Combine(cacheDirectory, key[..20].ToLowerInvariant() + ".wav");
    }

    public static async Task<string> ToPlayableAsync(string ffmpeg, string path, string cacheDirectory, CancellationToken ct = default)
    {
        if (!File.Exists(path)) throw new FileNotFoundException(null, path);
        if (!NeedsConversion(path)) return path;

        var target = CachePathFor(path, cacheDirectory);
        if (File.Exists(target) && new FileInfo(target).Length > 44) return target;

        Directory.CreateDirectory(cacheDirectory);
        var temp = target + ".tmp.wav";
        var result = await ProcessRunner.RunAsync(ffmpeg,
        [
            "-hide_banner", "-nostdin", "-v", "error", "-y",
            "-i", path, "-vn", "-t", MaxLength.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-ac", "2", "-ar", "48000", "-c:a", "pcm_s16le", temp,
        ], ct: ct).ConfigureAwait(false);

        if (result.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length <= 44)
        {
            TryDelete(temp);
            var reason = result.StdErr.Trim().Split('\n').LastOrDefault()?.Trim();
            throw new InvalidDataException(string.IsNullOrEmpty(reason) ? "no audio" : reason);
        }

        File.Move(temp, target, overwrite: true);
        Log.Info($"Converted sound {path} -> {target}");
        return target;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
    }
}
