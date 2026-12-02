using System.Security;
using System.Text.Json;
using Rawr.Core.Diagnostics;
using Rawr.Core.Tools;
using Microsoft.Win32;

namespace Rawr.Core.Export;

public enum VideoCodecFamily
{
    H264,
    Hevc,
    Av1,
}

public enum EncoderVendor
{
    Nvidia,
    Amd,
    Intel,
    Software,
}

public sealed record VideoEncoder(string Name, VideoCodecFamily Family, EncoderVendor Vendor)
{
    public bool IsHardware => Vendor != EncoderVendor.Software;

    public string VendorName => Vendor switch
    {
        EncoderVendor.Nvidia => "NVIDIA NVENC",
        EncoderVendor.Amd => "AMD AMF",
        EncoderVendor.Intel => "Intel Quick Sync",
        _ => "CPU",
    };

    public string FamilyName => Family switch
    {
        VideoCodecFamily.H264 => "H.264",
        VideoCodecFamily.Hevc => "HEVC",
        VideoCodecFamily.Av1 => "AV1",
        _ => "?",
    };

    public string DisplayName => $"{VendorName} · {FamilyName}";
}

public static class EncoderDetector
{
    private const int ProbeVersion = 2;

    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan CooldownAfterHang = TimeSpan.FromSeconds(5);

    public static readonly VideoEncoder Libx264 = new("libx264", VideoCodecFamily.H264, EncoderVendor.Software);
    public static readonly VideoEncoder Libx265 = new("libx265", VideoCodecFamily.Hevc, EncoderVendor.Software);
    public static readonly VideoEncoder SvtAv1 = new("libsvtav1", VideoCodecFamily.Av1, EncoderVendor.Software);

    public static IReadOnlyList<VideoEncoder> Candidates { get; } =
    [
        new("h264_nvenc", VideoCodecFamily.H264, EncoderVendor.Nvidia),
        new("hevc_nvenc", VideoCodecFamily.Hevc, EncoderVendor.Nvidia),
        new("av1_nvenc", VideoCodecFamily.Av1, EncoderVendor.Nvidia),
        new("h264_amf", VideoCodecFamily.H264, EncoderVendor.Amd),
        new("hevc_amf", VideoCodecFamily.Hevc, EncoderVendor.Amd),
        new("av1_amf", VideoCodecFamily.Av1, EncoderVendor.Amd),
        new("h264_qsv", VideoCodecFamily.H264, EncoderVendor.Intel),
        new("hevc_qsv", VideoCodecFamily.Hevc, EncoderVendor.Intel),
        new("av1_qsv", VideoCodecFamily.Av1, EncoderVendor.Intel),
        Libx264,
        Libx265,
        SvtAv1,
    ];

    public static string CachePath { get; } = Path.Combine(AppPaths.Local, "encoders.json");

    public static async Task<IReadOnlyList<VideoEncoder>> DetectAsync(
        string ffmpegPath, bool useCache = true, CancellationToken ct = default)
    {
        var ffmpegStamp = File.GetLastWriteTimeUtc(ffmpegPath);
        var gpus = ReadInstalledGpus();
        var previous = ReadCache();
        if (previous is not null && previous.ProbeVersion != ProbeVersion) previous = null;
        var hung = new HashSet<string>(previous?.Hung ?? [], StringComparer.Ordinal);

        if (useCache
            && previous is not null
            && string.Equals(previous.FfmpegPath, ffmpegPath, StringComparison.OrdinalIgnoreCase)
            && previous.FfmpegWriteTimeUtc == ffmpegStamp
            && previous.DriverKey == gpus.DriverKey)
        {
            return Candidates.Where(c => previous.Encoders.Contains(c.Name)).ToList();
        }

        var listing = await ProcessRunner.RunAsync(ffmpegPath, ["-hide_banner", "-encoders"], ct: ct).ConfigureAwait(false);
        var names = ParseEncoderNames(listing.StdOut);

        var working = new List<VideoEncoder>();
        foreach (var candidate in Candidates)
        {
            if (!names.Contains(candidate.Name)) continue;
            if (!candidate.IsHardware)
            {
                working.Add(candidate);
                continue;
            }

            if (!gpus.Vendors.Contains(candidate.Vendor)) continue;
            if (hung.Contains(candidate.Name))
            {
                Log.Info($"Skipping {candidate.Name}: it hung the GPU driver before.");
                continue;
            }

            switch (await ProbeAsync(ffmpegPath, candidate, ct).ConfigureAwait(false))
            {
                case ProbeOutcome.Works:
                    working.Add(candidate);
                    break;
                case ProbeOutcome.Hung:
                    hung.Add(candidate.Name);
                    WriteCache(new CacheFile(ffmpegPath, ffmpegStamp, gpus.DriverKey, DateTime.UtcNow, [], [.. hung], ProbeVersion));
                    await Task.Delay(CooldownAfterHang, ct).ConfigureAwait(false);
                    break;
            }
        }

        Log.Info("Working video encoders: " + string.Join(", ", working.Select(e => e.Name))
                 + (hung.Count > 0 ? $" (never probed again: {string.Join(", ", hung)})" : string.Empty));
        WriteCache(new CacheFile(ffmpegPath, ffmpegStamp, gpus.DriverKey, DateTime.UtcNow, [.. working.Select(e => e.Name)], [.. hung], ProbeVersion));
        return working;
    }

    public static VideoCodecFamily FamilyFromCodec(string? codec) => codec?.ToLowerInvariant() switch
    {
        "hevc" or "h265" => VideoCodecFamily.Hevc,
        "av1" => VideoCodecFamily.Av1,
        _ => VideoCodecFamily.H264,
    };

    public static VideoEncoder? Choose(IReadOnlyList<VideoEncoder> available, VideoCodecFamily preferred) =>
        available.FirstOrDefault(e => e.Family == preferred && e.IsHardware)
        ?? available.FirstOrDefault(e => e.Family == VideoCodecFamily.H264 && e.IsHardware)
        ?? available.FirstOrDefault(e => e.Family == preferred && !e.IsHardware)
        ?? available.FirstOrDefault(e => e.Family == VideoCodecFamily.H264)
        ?? available.FirstOrDefault();

    public static VideoEncoder? SoftwareFallback(IReadOnlyList<VideoEncoder> available, VideoEncoder failed) =>
        available.FirstOrDefault(e => !e.IsHardware && e.Family == failed.Family && e.Family != VideoCodecFamily.Av1)
        ?? available.FirstOrDefault(e => !e.IsHardware && e.Family == VideoCodecFamily.H264);

    public static IReadOnlyCollection<EncoderVendor> InstalledGpuVendors() => ReadInstalledGpus().Vendors;

    public static void MarkHung(string encoderName)
    {
        var cache = ReadCache();
        if (cache is null || cache.ProbeVersion != ProbeVersion)
        {
            WriteCache(new CacheFile(string.Empty, default, null, DateTime.UtcNow, [], [encoderName], ProbeVersion));
            return;
        }

        WriteCache(cache with
        {
            Encoders = cache.Encoders.Where(e => e != encoderName).ToArray(),
            Hung = (cache.Hung ?? []).Append(encoderName).Distinct().ToArray(),
        });
    }

    internal static HashSet<string> ParseEncoderNames(string listing)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in listing.Split('\n'))
        {
            var tokens = line.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length >= 2 && tokens[0].Length == 6 && tokens[0][0] is 'V' or 'A' or 'S')
            {
                names.Add(tokens[1]);
            }
        }

        return names;
    }

    internal static EncoderVendor? VendorFromDeviceId(string? deviceId)
    {
        if (string.IsNullOrEmpty(deviceId)) return null;
        var id = deviceId.ToLowerInvariant();
        if (id.Contains("ven_10de", StringComparison.Ordinal)) return EncoderVendor.Nvidia;
        if (id.Contains("ven_1002", StringComparison.Ordinal) || id.Contains("ven_1022", StringComparison.Ordinal)) return EncoderVendor.Amd;
        if (id.Contains("ven_8086", StringComparison.Ordinal)) return EncoderVendor.Intel;
        return null;
    }

    internal sealed record GpuInventory(HashSet<EncoderVendor> Vendors, string DriverKey);

    public static IReadOnlyList<string> GpuNames()
    {
        var names = new List<string>();
        try
        {
            using var displayClass = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (displayClass is null) return names;
            foreach (var name in displayClass.GetSubKeyNames().Where(n => n.All(char.IsDigit)).Order(StringComparer.Ordinal))
            {
                using var adapter = displayClass.OpenSubKey(name);
                if (VendorFromDeviceId(adapter?.GetValue("MatchingDeviceId") as string) is null) continue;
                if (adapter?.GetValue("DriverDesc") is string description && !names.Contains(description)) names.Add(description);
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        return names;
    }

    internal static GpuInventory ReadInstalledGpus()
    {
        var vendors = new HashSet<EncoderVendor>();
        var drivers = new List<string>();
        try
        {
            using var displayClass = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (displayClass is not null)
            {
                foreach (var name in displayClass.GetSubKeyNames().Where(n => n.All(char.IsDigit)).Order(StringComparer.Ordinal))
                {
                    using var adapter = displayClass.OpenSubKey(name);
                    var deviceId = adapter?.GetValue("MatchingDeviceId") as string;
                    if (VendorFromDeviceId(deviceId) is { } vendor)
                    {
                        vendors.Add(vendor);
                        drivers.Add($"{deviceId}={adapter?.GetValue("DriverVersion")}");
                    }
                }
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Warn($"Could not read the display adapters from the registry: {ex.Message}");
        }

        return new GpuInventory(vendors, string.Join(";", drivers));
    }

    private enum ProbeOutcome
    {
        Works,
        Fails,
        Hung,
    }

    private static async Task<ProbeOutcome> ProbeAsync(string ffmpegPath, VideoEncoder encoder, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ProbeTimeout);
        try
        {
            List<string> args =
            [
                "-hide_banner", "-nostdin", "-v", "error",
                "-f", "lavfi", "-i", "testsrc2=s=1280x720:r=30:d=1",
                "-pix_fmt", FfmpegArgsBuilder.PixelFormat8Bit(encoder), "-c:v", encoder.Name,
                .. FfmpegArgsBuilder.EncoderTuningArgs(encoder, 23),
                "-f", "null", "-",
            ];
            var result = await ProcessRunner.RunAsync(ffmpegPath, args, ct: timeout.Token).ConfigureAwait(false);
            if (result.ExitCode == 0) return ProbeOutcome.Works;

            Log.Info($"Encoder {encoder.Name} unavailable: {result.StdErr.Trim().Split('\n').FirstOrDefault()}");
            return ProbeOutcome.Fails;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Log.Warn($"Encoder {encoder.Name} did not respond within {ProbeTimeout.TotalSeconds:0} s; it will never be probed again.");
            return ProbeOutcome.Hung;
        }
    }

    private sealed record CacheFile(
        string FfmpegPath,
        DateTime FfmpegWriteTimeUtc,
        string? DriverKey,
        DateTime DetectedAtUtc,
        string[] Encoders,
        string[]? Hung,
        int ProbeVersion = 0);

    private static CacheFile? ReadCache()
    {
        try
        {
            return File.Exists(CachePath) ? JsonSerializer.Deserialize<CacheFile>(File.ReadAllText(CachePath)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void WriteCache(CacheFile cache)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
            File.WriteAllText(CachePath, JsonSerializer.Serialize(cache, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not write encoder cache: {ex.Message}");
        }
    }
}
