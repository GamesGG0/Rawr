using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rawr.Core.Localization;
using Rawr.Core.Tools;

namespace Rawr.Core.Media;

public sealed class MediaProbeException(string message) : Exception(message);

public static partial class MediaProbe
{
    public static async Task<MediaInfo> ProbeAsync(string ffprobePath, string filePath, CancellationToken ct = default)
    {
        var result = await ProcessRunner.RunAsync(
            ffprobePath,
            ["-v", "error", "-print_format", "json", "-show_format", "-show_streams", filePath],
            ct: ct).ConfigureAwait(false);

        if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StdOut))
        {
            throw new MediaProbeException(Loc.F("core.probeFailed", result.StdErr.Trim()).Trim());
        }

        return Parse(filePath, result.StdOut);
    }

    internal static MediaInfo Parse(string filePath, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        double duration = 0;
        var formatName = string.Empty;
        if (root.TryGetProperty("format", out var format))
        {
            duration = ParseDouble(GetString(format, "duration"));
            formatName = GetString(format, "format_name") ?? string.Empty;
        }

        VideoStreamInfo? video = null;
        var audio = new List<AudioStreamInfo>();

        if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
        {
            foreach (var s in streams.EnumerateArray())
            {
                var type = GetString(s, "codec_type");
                s.TryGetProperty("tags", out var tags);

                if (type == "video" && video is null)
                {
                    if (IsAttachedPicture(s)) continue;

                    var fps = ParseRate(GetString(s, "avg_frame_rate"));
                    if (fps <= 0 || fps > 1000) fps = ParseRate(GetString(s, "r_frame_rate"));

                    video = new VideoStreamInfo(
                        GetInt(s, "width"),
                        GetInt(s, "height"),
                        fps,
                        GetString(s, "codec_name") ?? string.Empty,
                        GetString(s, "pix_fmt"),
                        ParseLong(GetString(s, "bit_rate")));

                    if (duration <= 0) duration = ParseDouble(GetString(s, "duration"));
                }
                else if (type == "audio")
                {
                    var title = GetTag(tags, "title");
                    if (string.IsNullOrWhiteSpace(title)) title = GetTag(tags, "name");
                    if (string.IsNullOrWhiteSpace(title))
                    {
                        var handler = GetTag(tags, "handler_name");
                        if (!IsGenericHandlerName(handler)) title = handler;
                    }

                    var language = GetTag(tags, "language");
                    if (language is "und" or "") language = null;

                    audio.Add(new AudioStreamInfo(
                        audio.Count,
                        GetInt(s, "index"),
                        GetString(s, "codec_name") ?? string.Empty,
                        GetInt(s, "channels"),
                        (int)ParseDouble(GetString(s, "sample_rate")),
                        string.IsNullOrWhiteSpace(title) ? null : title.Trim(),
                        language));

                    if (duration <= 0) duration = ParseDouble(GetString(s, "duration"));
                }
            }
        }

        long size = 0;
        try
        {
            size = new FileInfo(filePath).Length;
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return new MediaInfo
        {
            FilePath = filePath,
            Duration = duration,
            Video = video,
            AudioTracks = audio,
            SizeBytes = size,
            FormatName = formatName,
        };
    }

    internal static bool IsGenericHandlerName(string? handler) =>
        string.IsNullOrWhiteSpace(handler) || GenericHandlerRegex().IsMatch(handler);

    [GeneratedRegex(@"handler|core media|sound media|mainconcept|gpac|^\s*(sound|audio)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex GenericHandlerRegex();

    private static bool IsAttachedPicture(JsonElement stream) =>
        stream.TryGetProperty("disposition", out var disposition)
        && disposition.TryGetProperty("attached_pic", out var attached)
        && attached.ValueKind == JsonValueKind.Number
        && attached.GetInt32() == 1;

    private static string? GetString(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    private static int GetInt(JsonElement element, string name) =>
        (int)ParseDouble(GetString(element, name));

    private static string? GetTag(JsonElement tags, string name)
    {
        if (tags.ValueKind != JsonValueKind.Object) return null;
        foreach (var property in tags.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
            }
        }

        return null;
    }

    private static double ParseDouble(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : 0;

    private static long? ParseLong(string? value) =>
        long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : null;

    private static double ParseRate(string? value)
    {
        if (string.IsNullOrEmpty(value)) return 0;
        var slash = value.IndexOf('/');
        if (slash < 0) return ParseDouble(value);
        var num = ParseDouble(value[..slash]);
        var den = ParseDouble(value[(slash + 1)..]);
        return den > 0 ? num / den : 0;
    }
}
