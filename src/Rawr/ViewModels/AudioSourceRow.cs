using Rawr.Core.Localization;
using Rawr.Core.Settings;

namespace Rawr.ViewModels;

public sealed class AudioSourceRow : ObservableObject
{
    private readonly Func<double> _get;
    private readonly Action<double> _set;
    private double _level;

    public AudioSourceRow(string key, string name, string detail, string glyph, Func<double> get, Action<double> set, CustomAudioSource? custom = null)
    {
        Key = key;
        _name = name;
        Detail = detail;
        Glyph = glyph;
        _get = get;
        _set = set;
        Custom = custom;
    }

    private string _name;

    public string Key { get; }

    public string Detail { get; }

    public string Glyph { get; }

    public CustomAudioSource? Custom { get; }

    public bool IsCustom => Custom is not null;

    public string Name
    {
        get => _name;
        set
        {
            if (Custom is null || !Set(ref _name, value ?? string.Empty)) return;
            Custom.Name = _name;
            NameChanged?.Invoke();
        }
    }

    public event Action? NameChanged;

    public bool Enabled
    {
        get => Custom?.Enabled ?? true;
        set
        {
            if (Custom is null || Custom.Enabled == value) return;
            Custom.Enabled = value;
            OnPropertyChanged();
            EnabledChanged?.Invoke();
        }
    }

    public event Action? EnabledChanged;

    public double Volume
    {
        get => _get();
        set
        {
            var rounded = Math.Round(Math.Clamp(value, 0, 3), 2);
            if (Math.Abs(rounded - _get()) < 0.0001) return;
            _set(rounded);
            OnPropertyChanged();
            OnPropertyChanged(nameof(VolumeText));
        }
    }

    public string VolumeText => string.Create(Loc.Instance.Culture, $"{_get() * 100:0} %");

    public double Level
    {
        get => _level;
        set => Set(ref _level, value);
    }

    public void RefreshVolume()
    {
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(VolumeText));
    }
}
