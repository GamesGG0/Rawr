using Rawr.Core.Export;
using Rawr.Core.Localization;
using Rawr.Core.Media;

namespace Rawr.ViewModels;

public sealed class TrackViewModel : ObservableObject
{
    public const double MaxVolume = 2.0;

    private double _volume = 1.0;
    private float[]? _peaks;

    public TrackViewModel(AudioStreamInfo info)
    {
        Info = info;
    }

    public AudioStreamInfo Info { get; }

    public int AudioIndex => Info.Index;

    public string Name => Info.Title ?? Loc.F("track.number", Info.Index + 1);

    public string Detail
    {
        get
        {
            var channels = Info.Channels switch
            {
                1 => Loc.T("track.mono"),
                2 => Loc.T("track.stereo"),
                > 2 => Loc.F("track.channels", Info.Channels),
                _ => null,
            };
            var parts = new List<string> { Loc.F("track.number", Info.Index + 1) };
            if (!string.IsNullOrEmpty(Info.Codec)) parts.Add(Info.Codec.ToUpperInvariant());
            if (channels is not null) parts.Add(channels);
            if (Info.SampleRate > 0) parts.Add(string.Create(Loc.Instance.Culture, $"{Info.SampleRate / 1000.0:0.#} kHz"));
            return string.Join(" · ", parts);
        }
    }

    public bool Enabled
    {
        get => Volume > 0;
        set
        {
            if (value == Enabled) return;
            Volume = value ? 1.0 : 0;
        }
    }

    public bool IsHidden { get; init; }

    public double Volume
    {
        get => _volume;
        set
        {
            var wasEnabled = Enabled;
            if (!Set(ref _volume, Math.Round(Math.Clamp(value, 0, MaxVolume), 2))) return;
            OnPropertyChanged(nameof(VolumeText));
            if (wasEnabled != Enabled) OnPropertyChanged(nameof(Enabled));
        }
    }

    public string VolumeText => Volume <= 0 ? Loc.T("track.off") : string.Create(Loc.Instance.Culture, $"{Volume * 100:0} %");

    public float[]? Peaks
    {
        get => _peaks;
        set => Set(ref _peaks, value);
    }

    public TrackSetting ToSetting() => new(AudioIndex, Enabled, Volume, Name);

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(VolumeText));
    }
}
