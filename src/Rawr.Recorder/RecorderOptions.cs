namespace Rawr.Recorder;

public enum RecorderEncoder
{
    AmdH264,
    AmdHevc,
    NvencH264,
    QsvH264,

    X264,
}

public sealed record RecorderOptions
{
    public string RuntimeDirectory { get; init; } = AppContext.BaseDirectory;

    public string OutputDirectory { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Rawr");

    public string FilenameFormat { get; init; } = "rawr-Clip-%CCYY%MM%DD%hh%mm%ss";

    public GameTarget? Window { get; init; }

    public IReadOnlyList<Rawr.Core.Settings.ScreenPlacement> Screens { get; init; } = [];

    public IReadOnlyList<OverlaySpec> Overlays { get; init; } = [];

    public uint BaseWidth { get; init; } = 1920;

    public uint BaseHeight { get; init; } = 1080;

    public uint Width { get; init; } = 1920;

    public uint Height { get; init; } = 1080;

    public uint Fps { get; init; } = 60;

    public int BufferSeconds { get; init; } = 30;

    public int BufferMaxMegabytes { get; init; } = 2048;

    public RecorderEncoder Encoder { get; init; } = RecorderEncoder.AmdH264;

    public int Quality { get; init; } = 23;

    public int KeyframeSeconds { get; init; } = 1;

    public bool AutoGameFocus { get; init; } = true;

    public bool GameAudioOnly { get; init; }

    public bool CaptureDiscord { get; init; } = true;

    public string DiscordExecutable { get; init; } = "Discord.exe";

    public double DiscordVolume { get; init; } = 1.0;

    public bool CaptureDesktopAudio { get; init; } = true;

    public string DesktopAudioDevice { get; init; } = "default";

    public double DesktopVolume { get; init; } = 1.0;

    public bool CaptureMicrophone { get; init; } = true;

    public string MicrophoneDevice { get; init; } = "default";

    public double MicrophoneVolume { get; init; } = 1.0;

    public IReadOnlyList<Rawr.Core.Settings.CustomAudioSource> CustomAudio { get; init; } = [];

    public int AudioBitrateKbps { get; init; } = 192;

    public string[] TrackTitles { get; init; } = ["Mix", "Desktop", "Mic", "Discord", "Extra"];

    internal bool SameVideo(RecorderOptions other) =>
        BaseWidth == other.BaseWidth && BaseHeight == other.BaseHeight
        && Width == other.Width && Height == other.Height && Fps == other.Fps;
}
