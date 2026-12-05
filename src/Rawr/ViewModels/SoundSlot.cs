using System.IO;
using Rawr.Core.Localization;
using Rawr.Core.Settings;
using Rawr.Services;

namespace Rawr.ViewModels;

public sealed class Choice<T> : ObservableObject
{
    private readonly Func<string> _name;

    public Choice(T value, Func<string> name)
    {
        Value = value;
        _name = name;
    }

    public T Value { get; }

    public string Name => _name();

    public void Refresh() => OnPropertyChanged(nameof(Name));

    public override string ToString() => Name;
}

public sealed class SoundSlot : ObservableObject
{
    private readonly Choice<SoundPreset> _custom;
    private Choice<SoundPreset> _selected;

    public SoundSlot(ClipSound kind, SoundPreset preset, string? customPath)
    {
        Kind = kind;
        CustomPath = string.IsNullOrWhiteSpace(customPath) ? null : customPath;
        _custom = new Choice<SoundPreset>(SoundPreset.Custom, () => CustomPath is null
            ? Loc.T("settings.sound.custom")
            : Loc.F("settings.sound.customFile", Path.GetFileName(CustomPath)));
        Options =
        [
            new Choice<SoundPreset>(SoundPreset.Chime, () => Loc.T("settings.sound.chime")),
            new Choice<SoundPreset>(SoundPreset.None, () => Loc.T("settings.sound.none")),
            _custom,
        ];
        _selected = Options.First(o => o.Value == preset);
    }

    public event Action<SoundSlot>? BrowseRequested;

    public ClipSound Kind { get; }

    public IReadOnlyList<Choice<SoundPreset>> Options { get; }

    public string? CustomPath { get; private set; }

    public SoundPreset Preset => _selected.Value;

    public Choice<SoundPreset> Selected
    {
        get => _selected;
        set
        {
            if (value is null || value == _selected) return;
            if (value.Value == SoundPreset.Custom && CustomPath is null)
            {
                BrowseRequested?.Invoke(this);
                return;
            }

            _selected = value;
            OnPropertyChanged();
        }
    }

    public void UseFile(string path)
    {
        CustomPath = path;
        _custom.Refresh();
        _selected = _custom;
        OnPropertyChanged(nameof(Selected));
    }

    public void ResyncSelection() => OnPropertyChanged(nameof(Selected));

    public void RefreshNames()
    {
        foreach (var option in Options) option.Refresh();
    }
}
