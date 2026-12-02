using Rawr.Core.Editing;
using Rawr.Core.Media;

namespace Rawr.Core.Export;

public enum AudioExportMode
{
    MixToSingleTrack,

    MixPlusSeparateTracks,
}

public enum VideoExportMode
{
    Precise,

    FastCopy,
}

public enum ExportQuality
{
    High,
    Normal,
    Light,
}

public sealed record TrackSetting(int AudioIndex, bool Enabled, double Volume, string Title);

public sealed class ExportRequest
{
    public required MediaInfo Source { get; init; }

    public required string OutputPath { get; init; }

    public double Start { get; init; }

    public double End { get; init; }

    public IReadOnlyList<EditSegment>? Segments { get; init; }

    public bool IsEdited => Segments is { Count: > 0 } s && (s.Count > 1 || Math.Abs(s[0].Speed - 1) > 1e-9);

    public double OutputDuration => IsEdited ? Segments!.Sum(s => s.OutputLength) : Math.Max(0, End - Start);

    public required IReadOnlyList<TrackSetting> Tracks { get; init; }

    public AudioExportMode AudioMode { get; init; } = AudioExportMode.MixToSingleTrack;

    public VideoExportMode VideoMode { get; init; } = VideoExportMode.Precise;

    public ExportQuality Quality { get; init; } = ExportQuality.High;

    public VideoEncoder? Encoder { get; init; }

    public int AudioBitrateKbps { get; init; } = 192;

    public ExportRequest With(VideoEncoder encoder) => new()
    {
        Source = Source,
        OutputPath = OutputPath,
        Start = Start,
        End = End,
        Segments = Segments,
        Tracks = Tracks,
        AudioMode = AudioMode,
        VideoMode = VideoMode,
        Quality = Quality,
        Encoder = encoder,
        AudioBitrateKbps = AudioBitrateKbps,
    };
}

public sealed class ExportException(string message, string? details = null, bool encoderFailure = false) : Exception(message)
{
    public string? Details { get; } = details;

    public bool EncoderFailure { get; } = encoderFailure;
}
