namespace Rawr.Core.Media;

public sealed class MediaInfo
{
    public required string FilePath { get; init; }

    public double Duration { get; init; }

    public VideoStreamInfo? Video { get; init; }

    public IReadOnlyList<AudioStreamInfo> AudioTracks { get; init; } = [];

    public long SizeBytes { get; init; }

    public string FormatName { get; init; } = string.Empty;

    public string FileName => Path.GetFileName(FilePath);
}

public sealed record VideoStreamInfo(
    int Width,
    int Height,
    double FrameRate,
    string Codec,
    string? PixelFormat,
    long? BitRate);

public sealed record AudioStreamInfo(
    int Index,
    int StreamIndex,
    string Codec,
    int Channels,
    int SampleRate,
    string? Title,
    string? Language);
