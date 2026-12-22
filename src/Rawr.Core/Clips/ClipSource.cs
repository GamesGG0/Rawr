using System.Text.Json;
using Rawr.Core.Diagnostics;

namespace Rawr.Core.Clips;

public enum ClipSourceKind
{
    Screen,
    Game,
    Window,
}

public sealed record ClipSource(ClipSourceKind Kind, string Name, string? ExePath = null, string? Title = null);

public static class ClipSourceStore
{
    private const string Stream = ":Rawr.Source";
    private const string EditedStream = ":Rawr.Edited";

    public static void MarkEdited(string clipPath)
    {
        try
        {
            File.WriteAllText(clipPath + EditedStream, "1");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            Log.Warn($"Could not mark {Path.GetFileName(clipPath)} as edited: {ex.Message}");
        }
    }

    public static bool IsEdited(string clipPath)
    {
        try
        {
            return File.Exists(clipPath + EditedStream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }

    private static readonly JsonSerializerOptions Json = new() { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    public static void Write(string clipPath, ClipSource source)
    {
        try
        {
            File.WriteAllText(clipPath + Stream, JsonSerializer.Serialize(source, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            Log.Warn($"Could not tag {Path.GetFileName(clipPath)} with its source: {ex.Message}");
        }
    }

    public static ClipSource? Read(string clipPath)
    {
        try
        {
            var stream = clipPath + Stream;
            return File.Exists(stream) ? JsonSerializer.Deserialize<ClipSource>(File.ReadAllText(stream), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or JsonException)
        {
            return null;
        }
    }

    public static void Copy(string fromClip, string toClip)
    {
        if (Read(fromClip) is { } source) Write(toClip, source);
    }
}
