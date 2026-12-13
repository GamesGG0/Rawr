namespace Rawr.Core.Settings;

public enum CustomAudioKind
{
    Application,
    Output,
    Input,
}

public sealed class CustomAudioSource
{
    public const int MaxSources = 8;

    public CustomAudioKind Kind { get; set; }

    public string Target { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public double Volume { get; set; } = 1.0;

    public bool Enabled { get; set; } = true;

    public CustomAudioSource Clone() => (CustomAudioSource)MemberwiseClone();

    public bool SameCapture(CustomAudioSource other) =>
        Enabled == other.Enabled && Kind == other.Kind && string.Equals(Target, other.Target, StringComparison.OrdinalIgnoreCase);

    public static bool SameCaptures(IReadOnlyList<CustomAudioSource> a, IReadOnlyList<CustomAudioSource> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.SameCapture(p.Second));

    public static bool IsUsable(CustomAudioSource source) => source.Enabled && !string.IsNullOrWhiteSpace(source.Target);
}
