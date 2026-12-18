using System.Collections.ObjectModel;
using System.Globalization;
using Rawr.Core.Editing;
using Rawr.Core.Export;
using Rawr.Core.Localization;
using Rawr.Core.Media;
using Rawr.Utils;

namespace Rawr.ViewModels;

public enum OverlayMode
{
    None,
    ConfirmOverwrite,
    Exporting,
    Error,
}

public sealed record SpeedOption(double Value, string Label)
{
    public override string ToString() => Label;
}

public sealed class EditorViewModel : ObservableObject
{
    public const double MinSelection = 0.1;

    public const double MinViewSpan = 0.2;

    private string _fileName = string.Empty;
    private string _filePath = string.Empty;
    private string _fileDetails = string.Empty;
    private bool _hasFile;
    private double _duration;
    private double _position;
    private double _inPoint;
    private double _outPoint;
    private bool _isPlaying;
    private AudioExportMode _audioMode;
    private VideoExportMode _videoMode;
    private ExportQuality _quality;
    private string _encoderText = string.Empty;
    private bool _sendToRecycleBin = true;
    private string? _playerError;
    private bool _isLoadingClip;
    private string? _statusText;
    private bool _statusIsError;
    private string? _statusPath;
    private OverlayMode _overlay;
    private string _overlayTitle = string.Empty;
    private string _overlayMessage = string.Empty;
    private string? _overlayDetails;
    private double _progress;
    private string _progressText = string.Empty;
    private bool _canCancel;
    private MediaInfo? _media;
    private IReadOnlyList<EditPart> _parts = [];
    private int _currentPart = -1;
    private double _viewStart;
    private double _viewEnd;

    public EditorViewModel()
    {
        Edits.Changed += OnEditsChanged;
    }

    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    public ObservableCollection<TrackViewModel> VisibleTracks { get; } = [];

    public EditList Edits { get; } = new();

    public IReadOnlyList<EditPart> Parts { get => _parts; private set => Set(ref _parts, value); }

    private static readonly IReadOnlyList<SpeedOption> AllSpeedOptions =
        EditList.Speeds.Select(v => new SpeedOption(v, Controls.TrimTimeline.SpeedLabel(v))).ToList();

    public IReadOnlyList<SpeedOption> SpeedOptions => AllSpeedOptions;

    public int CurrentPart
    {
        get => _currentPart;
        private set
        {
            if (!Set(ref _currentPart, value)) return;
            OnPropertyChanged(nameof(CurrentSpeed));
            OnPropertyChanged(nameof(CurrentPartRemoved));
            OnPropertyChanged(nameof(PartText));
        }
    }

    public bool CurrentPartRemoved => CurrentPart >= 0 && CurrentPart < Parts.Count && Parts[CurrentPart].Removed;

    public SpeedOption? CurrentSpeed
    {
        get
        {
            if (CurrentPart < 0 || CurrentPart >= Parts.Count) return null;
            var speed = Parts[CurrentPart].Speed;
            return SpeedOptions.FirstOrDefault(o => Math.Abs(o.Value - speed) < 1e-9) ?? new SpeedOption(speed, Controls.TrimTimeline.SpeedLabel(speed));
        }
        set
        {
            if (value is not null && CurrentPart >= 0) Edits.SetSpeed(CurrentPart, value.Value);
        }
    }

    public string PartText => Parts.Count > 1 && CurrentPart >= 0 ? Loc.F("editor.part", CurrentPart + 1, Parts.Count) : Loc.T("editor.part.whole");

    public bool HasEdits => Edits.HasEdits;

    public bool CanUndo => Edits.CanUndo;

    public bool CanRedo => Edits.CanRedo;

    public VideoExportMode EffectiveVideoMode => HasEdits ? VideoExportMode.Precise : VideoMode;

    public bool CanUseFastCut => !HasEdits;

    private void OnEditsChanged()
    {
        Parts = Edits.Parts;
        _currentPart = -2;
        UpdateCurrentPart();
        OnPropertyChanged(nameof(HasEdits));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(EffectiveVideoMode));
        OnPropertyChanged(nameof(CanUseFastCut));
        OnPropertyChanged(nameof(IsPrecise));
        RaiseSelectionChanged();
    }

    private void UpdateCurrentPart() => CurrentPart = Parts.Count == 0 ? -1 : Edits.IndexAt(Position);

    public double ViewStart { get => _viewStart; private set => Set(ref _viewStart, value); }

    public double ViewEnd { get => _viewEnd; private set => Set(ref _viewEnd, value); }

    public double ViewSpan => Math.Max(0, ViewEnd - ViewStart);

    public bool IsZoomed => Duration > 0 && ViewSpan < Duration - 1e-6;

    public double ScrollMaximum => Math.Max(0, Duration - ViewSpan);

    public double ScrollValue
    {
        get => ViewStart;
        set => SetView(value, value + ViewSpan);
    }

    public string ZoomText => Duration > 0 && ViewSpan > 0
        ? string.Create(Loc.Instance.Culture, $"{Duration / ViewSpan:0.#}×")
        : "1×";

    public void SetView(double start, double end)
    {
        if (Duration <= 0)
        {
            ViewStart = ViewEnd = 0;
        }
        else
        {
            var span = Math.Clamp(end - start, Math.Min(MinViewSpan, Duration), Duration);
            start = Math.Clamp(start, 0, Duration - span);
            ViewStart = start;
            ViewEnd = start + span;
        }

        OnPropertyChanged(nameof(ViewSpan));
        OnPropertyChanged(nameof(IsZoomed));
        OnPropertyChanged(nameof(ScrollMaximum));
        OnPropertyChanged(nameof(ScrollValue));
        OnPropertyChanged(nameof(ZoomText));
    }

    public void Zoom(double factor, double anchor)
    {
        if (Duration <= 0 || ViewSpan <= 0) return;
        var newSpan = Math.Clamp(ViewSpan / factor, Math.Min(MinViewSpan, Duration), Duration);
        var ratio = (anchor - ViewStart) / ViewSpan;
        var start = anchor - ratio * newSpan;
        SetView(start, start + newSpan);
    }

    public void ZoomToFit() => SetView(0, Duration);

    public void KeepVisible(double time)
    {
        if (!IsZoomed) return;
        if (time < ViewStart) SetView(time - ViewSpan * 0.1, time + ViewSpan * 0.9);
        else if (time > ViewEnd) SetView(time - ViewSpan * 0.1, time + ViewSpan * 0.9);
    }

    public string FileName { get => _fileName; private set => Set(ref _fileName, value); }

    public string FilePath { get => _filePath; private set => Set(ref _filePath, value); }

    public string FileDetails { get => _fileDetails; private set => Set(ref _fileDetails, value); }

    public bool HasFile
    {
        get => _hasFile;
        private set
        {
            if (!Set(ref _hasFile, value)) return;
            OnPropertyChanged(nameof(CanExport));
            OnPropertyChanged(nameof(NoAudio));
        }
    }

    public bool NoAudio => HasFile && VisibleTracks.Count == 0;

    public double Duration
    {
        get => _duration;
        private set
        {
            if (Set(ref _duration, value)) OnPropertyChanged(nameof(DurationText));
        }
    }

    public double Position
    {
        get => _position;
        set
        {
            if (!Set(ref _position, value)) return;
            OnPropertyChanged(nameof(PositionText));
            UpdateCurrentPart();
        }
    }

    public double InPoint
    {
        get => _inPoint;
        set
        {
            if (Set(ref _inPoint, value)) RaiseSelectionChanged();
        }
    }

    public double OutPoint
    {
        get => _outPoint;
        set
        {
            if (Set(ref _outPoint, value)) RaiseSelectionChanged();
        }
    }

    public string PositionText => TimeFormat.Format(Position);

    public string DurationText => TimeFormat.Format(Duration);

    public string InText => TimeFormat.Format(InPoint);

    public string OutText => TimeFormat.Format(OutPoint);

    public string SelectionText => TimeFormat.Format(HasEdits ? Edits.OutputDuration(InPoint, OutPoint) : Math.Max(0, OutPoint - InPoint));

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (Set(ref _isPlaying, value)) OnPropertyChanged(nameof(PlayGlyph));
        }
    }

    public string PlayGlyph => IsPlaying ? "" : "";

    public AudioExportMode AudioMode { get => _audioMode; set => Set(ref _audioMode, value); }

    public VideoExportMode VideoMode
    {
        get => _videoMode;
        set
        {
            if (!Set(ref _videoMode, value)) return;
            OnPropertyChanged(nameof(IsPrecise));
            OnPropertyChanged(nameof(EffectiveVideoMode));
        }
    }

    public bool IsPrecise => EffectiveVideoMode == VideoExportMode.Precise;

    public ExportQuality Quality { get => _quality; set => Set(ref _quality, value); }

    public string EncoderText { get => _encoderText; set => Set(ref _encoderText, value); }

    public bool SendToRecycleBin { get => _sendToRecycleBin; set => Set(ref _sendToRecycleBin, value); }

    public string? PlayerError { get => _playerError; set => Set(ref _playerError, value); }

    public bool IsLoadingClip { get => _isLoadingClip; set => Set(ref _isLoadingClip, value); }

    public bool CanExport => HasFile && Overlay == OverlayMode.None && OutPoint - InPoint >= MinSelection - 1e-9
                             && (!HasEdits || Edits.Segments(InPoint, OutPoint).Count > 0);

    public string? StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    public bool StatusIsError { get => _statusIsError; private set => Set(ref _statusIsError, value); }

    public string? StatusPath { get => _statusPath; private set => Set(ref _statusPath, value); }

    public void ShowStatus(string? text, string? path = null, bool isError = false)
    {
        StatusText = text;
        StatusPath = path;
        StatusIsError = isError;
    }

    public OverlayMode Overlay
    {
        get => _overlay;
        private set
        {
            if (!Set(ref _overlay, value)) return;
            OnPropertyChanged(nameof(IsOverlayVisible));
            OnPropertyChanged(nameof(IsConfirming));
            OnPropertyChanged(nameof(IsExporting));
            OnPropertyChanged(nameof(IsError));
            OnPropertyChanged(nameof(CanExport));
        }
    }

    public bool IsOverlayVisible => Overlay != OverlayMode.None;

    public bool IsConfirming => Overlay == OverlayMode.ConfirmOverwrite;

    public bool IsExporting => Overlay == OverlayMode.Exporting;

    public bool IsError => Overlay == OverlayMode.Error;

    public string OverlayTitle { get => _overlayTitle; private set => Set(ref _overlayTitle, value); }

    public string OverlayMessage { get => _overlayMessage; set => Set(ref _overlayMessage, value); }

    public string? OverlayDetails { get => _overlayDetails; private set => Set(ref _overlayDetails, value); }

    public double Progress { get => _progress; set => Set(ref _progress, value); }

    public string ProgressText { get => _progressText; set => Set(ref _progressText, value); }

    public bool CanCancel { get => _canCancel; set => Set(ref _canCancel, value); }

    public void ShowConfirmOverwrite()
    {
        OverlayTitle = Loc.T("confirm.overwrite.title");
        OverlayMessage = Loc.F("confirm.overwrite.body", FileName, SelectionText);
        OverlayDetails = null;
        Overlay = OverlayMode.ConfirmOverwrite;
    }

    public void BeginExport(string title)
    {
        OverlayTitle = title;
        OverlayMessage = string.Empty;
        OverlayDetails = null;
        Progress = 0;
        ProgressText = Loc.T("export.preparing");
        CanCancel = true;
        Overlay = OverlayMode.Exporting;
    }

    public void ShowError(string title, string message, string? details = null)
    {
        OverlayTitle = title;
        OverlayMessage = message;
        OverlayDetails = details;
        Overlay = OverlayMode.Error;
    }

    public void CloseOverlay() => Overlay = OverlayMode.None;

    public void RefreshLocalizedText()
    {
        if (_media is not null) FileDetails = Describe(_media);
        foreach (var track in Tracks) track.RefreshText();
        OnPropertyChanged(nameof(PartText));
        OnPropertyChanged(nameof(ZoomText));
    }

    public void LoadMedia(MediaInfo info)
    {
        Tracks.Clear();
        VisibleTracks.Clear();

        var hasMix = info.AudioTracks.Count > 1 && TrackNames.IsMix(info.AudioTracks[0].Title);
        for (var i = 0; i < info.AudioTracks.Count; i++)
        {
            var track = new TrackViewModel(info.AudioTracks[i]) { IsHidden = hasMix && i == 0 };
            if (track.IsHidden) track.Volume = 0;
            Tracks.Add(track);
            if (!track.IsHidden) VisibleTracks.Add(track);
        }

        if (Tracks.Any(t => TrackNames.IsDesktop(t.Info.Title)))
        {
            foreach (var discord in Tracks.Where(t => TrackNames.IsDiscord(t.Info.Title))) discord.Volume = 0;
        }

        _media = info;
        FilePath = info.FilePath;
        FileName = info.FileName;
        FileDetails = Describe(info);
        Duration = info.Duration;
        Edits.Reset(info.Duration);
        SetView(0, info.Duration);
        _inPoint = 0;
        _outPoint = info.Duration;
        OnPropertyChanged(nameof(InPoint));
        OnPropertyChanged(nameof(OutPoint));
        RaiseSelectionChanged();
        Position = 0;
        IsPlaying = false;
        HasFile = true;
        OnPropertyChanged(nameof(NoAudio));
    }

    public void Renamed(MediaInfo info)
    {
        _media = info;
        FilePath = info.FilePath;
        FileName = info.FileName;
    }

    public void Unload()
    {
        Tracks.Clear();
        VisibleTracks.Clear();
        _media = null;
        FilePath = string.Empty;
        FileName = string.Empty;
        FileDetails = string.Empty;
        IsPlaying = false;
        HasFile = false;
        OnPropertyChanged(nameof(NoAudio));
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        >= 1L << 30 => string.Create(Loc.Instance.Culture, $"{bytes / (double)(1L << 30):0.0} GB"),
        >= 1L << 20 => string.Create(Loc.Instance.Culture, $"{bytes / (double)(1L << 20):0.0} MB"),
        _ => string.Create(Loc.Instance.Culture, $"{bytes / 1024.0:0} KB"),
    };

    private static string Describe(MediaInfo info)
    {
        var parts = new List<string>();
        if (info.Video is { } v)
        {
            parts.Add($"{v.Width}×{v.Height}");
            if (v.FrameRate > 0) parts.Add(string.Create(Loc.Instance.Culture, $"{v.FrameRate:0.##} fps"));
            if (!string.IsNullOrEmpty(v.Codec)) parts.Add(v.Codec.ToUpperInvariant());
        }

        parts.Add(TimeFormat.Format(info.Duration, centiseconds: false));
        parts.Add(FormatSize(info.SizeBytes));
        return string.Join("  ·  ", parts);
    }

    private void RaiseSelectionChanged()
    {
        OnPropertyChanged(nameof(InText));
        OnPropertyChanged(nameof(OutText));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(CanExport));
    }
}
