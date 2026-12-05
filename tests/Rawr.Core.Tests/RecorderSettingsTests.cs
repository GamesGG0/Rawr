using System.Text.Json;
using System.Text.Json.Serialization;
using Rawr.Core.Settings;

namespace Rawr.Core.Tests;

public class RecorderSettingsTests
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public void OldSettingsWithoutPresets_KeepTheChime()
    {
        var settings = JsonSerializer.Deserialize<RecorderSettings>("""{ "SecondsBefore": 30 }""", Json)!;

        Assert.Equal(SoundPreset.Chime, settings.StartSoundPreset);
        Assert.Equal(SoundPreset.Chime, settings.SavedSoundPreset);
        Assert.Equal(SoundPreset.Chime, settings.StartupSoundPreset);
        Assert.Equal(30, settings.SecondsBefore);
    }

    [Fact]
    public void OldSettingsWithACustomFile_KeepThatFile()
    {
        var settings = JsonSerializer.Deserialize<RecorderSettings>("""{ "StartSoundPath": "C:\\sounds\\pop.ogg" }""", Json)!;

        Assert.Equal(SoundPreset.Custom, settings.StartSoundPreset);
    }

    [Fact]
    public void ChosenPresetWins_AndCustomWithoutAFileFallsBack()
    {
        Assert.Equal(SoundPreset.None, RecorderSettings.ResolveSound(SoundPreset.None, "C:\\a.wav", SoundPreset.Chime));
        Assert.Equal(SoundPreset.Chime, RecorderSettings.ResolveSound(SoundPreset.Custom, null, SoundPreset.Chime));
        Assert.Equal(SoundPreset.Custom, RecorderSettings.ResolveSound(SoundPreset.Custom, "C:\\a.wav", SoundPreset.Chime));
    }

    [Fact]
    public void PresetsRoundTripThroughJson()
    {
        var settings = new RecorderSettings { StartSound = SoundPreset.None, SavedSound = SoundPreset.Custom, SavedSoundPath = "C:\\b.wav" };
        var copy = JsonSerializer.Deserialize<RecorderSettings>(JsonSerializer.Serialize(settings, Json), Json)!;

        Assert.Equal(SoundPreset.None, copy.StartSoundPreset);
        Assert.Equal(SoundPreset.Custom, copy.SavedSoundPreset);
    }

    [Theory]
    [InlineData(1, RecorderSettings.MinClipSeconds)]
    [InlineData(90, 90)]
    [InlineData(99999, RecorderSettings.MaxClipSeconds)]
    public void ClipLengthIsClamped(int input, int expected) => Assert.Equal(expected, RecorderSettings.ClampClipSeconds(input));

    [Fact]
    public void ClipLengthPresetsMatchTheDropdown() => Assert.Equal([60, 120, 300, 600], RecorderSettings.ClipLengthPresets);

    [Fact]
    public void AdaptiveQualityStartsOff_AndCustomLengthStopsAtTenMinutes()
    {
        Assert.False(new RecorderSettings().AutoAdjustQuality);
        Assert.Equal(600, RecorderSettings.MaxClipSeconds);
    }
}

public class AdaptiveQualityTests
{
    private static readonly LoadSample Calm = new(0, 0, 0.3, 0.5, CpuEncoder: false);
    private static readonly LoadSample RenderLag = new(0.10, 0, 0.3, 0.5, CpuEncoder: false);

    [Fact]
    public void Ladder_GoesQualityThenResolutionThenFps()
    {
        var settings = new RecorderSettings { Quality = RecordingQuality.High, Resolution = RecordingResolution.P1080, Fps = 60 };

        var ladder = AdaptiveQuality.Ladder(settings, nativeHeight: 1440);

        Assert.Equal(
            [
                (RecordingQuality.High, 1080, 60),
                (RecordingQuality.Normal, 1080, 60),
                (RecordingQuality.Normal, 720, 60),
                (RecordingQuality.Normal, 720, 30),
                (RecordingQuality.Light, 720, 30),
            ],
            ladder.Select(s => (s.Quality, AdaptiveQuality.EffectiveHeight(s, 1440), s.Fps)));
        Assert.Same(settings, ladder[0]);
        Assert.Equal(RecordingQuality.High, settings.Quality);
    }

    [Fact]
    public void Ladder_NativeStepsDownFromTheScreenHeight()
    {
        var settings = new RecorderSettings { Quality = RecordingQuality.Light, Resolution = RecordingResolution.Native, Fps = 30 };

        var ladder = AdaptiveQuality.Ladder(settings, nativeHeight: 2160);

        Assert.Equal([2160, 1440, 1080], ladder.Select(s => AdaptiveQuality.EffectiveHeight(s, 2160)));
    }

    [Fact]
    public void Ladder_AlreadyAtTheBottomHasNothingToLower()
    {
        var settings = new RecorderSettings { Quality = RecordingQuality.Light, Resolution = RecordingResolution.P720, Fps = 30 };

        Assert.Single(AdaptiveQuality.Ladder(settings, nativeHeight: 1080));
    }

    [Fact]
    public void Strain_CpuOnlyCountsForTheCpuEncoder()
    {
        Assert.False(new LoadSample(0, 0, 0.99, 0.5, CpuEncoder: false).IsStrained);
        Assert.True(new LoadSample(0, 0, 0.99, 0.5, CpuEncoder: true).IsStrained);
        Assert.True(new LoadSample(0, 0, 0.2, 0.95, CpuEncoder: false).IsStrained);
        Assert.True(new LoadSample(0, 0.05, 0.2, 0.5, CpuEncoder: false).IsStrained);
    }

    [Fact]
    public void Governor_IgnoresShortSpikes()
    {
        var governor = new QualityGovernor { MaxLevel = 3 };
        long now = 0;
        for (var i = 0; i < 30; i++)
        {
            Assert.Equal(QualityChange.None, governor.Observe(i % 3 == 0 ? RenderLag : Calm, now += 2000));
        }

        Assert.Equal(0, governor.Level);
    }

    [Fact]
    public void Governor_LowersAfterSustainedStrain_ThenWaitsToSettle()
    {
        var governor = new QualityGovernor { MaxLevel = 3 };
        long now = 0;
        var changes = new List<(long At, QualityChange Change)>();
        for (var i = 0; i < 60; i++)
        {
            now += 2000;
            if (governor.Observe(RenderLag, now) is var change and not QualityChange.None) changes.Add((now, change));
        }

        Assert.Equal(QualityGovernor.Window * 2000, changes[0].At);
        Assert.All(changes, c => Assert.Equal(QualityChange.Lowered, c.Change));
        Assert.All(changes.Zip(changes.Skip(1)), pair => Assert.True(pair.Second.At - pair.First.At >= QualityGovernor.Settle.TotalMilliseconds));
        Assert.Equal(3, governor.Level);
    }

    [Fact]
    public void Governor_HoldsWhileBusy()
    {
        var governor = new QualityGovernor { MaxLevel = 3 };
        long now = 0;
        for (var i = 0; i < 20; i++) governor.Observe(RenderLag, now += 2000, canChange: false);

        Assert.Equal(0, governor.Level);
        Assert.Equal(QualityChange.Lowered, governor.Observe(RenderLag, now += 2000));
    }

    [Fact]
    public void Governor_RaisesAfterLongCalm_AndBacksOffIfStrainReturns()
    {
        var governor = new QualityGovernor { MaxLevel = 3 };
        long now = 0;
        for (var i = 0; i < QualityGovernor.Window; i++) governor.Observe(RenderLag, now += 2000);
        Assert.Equal(1, governor.Level);

        var calmUntil = now + (long)QualityGovernor.BaseCalm.TotalMilliseconds;
        while (now < calmUntil - 2000) Assert.Equal(QualityChange.None, governor.Observe(Calm, now += 2000));
        Assert.Equal(QualityChange.Raised, governor.Observe(Calm, now += 2000));
        Assert.Equal(0, governor.Level);

        now += (long)QualityGovernor.Settle.TotalMilliseconds;
        for (var i = 0; i < QualityGovernor.Window; i++) governor.Observe(RenderLag, now += 2000);
        Assert.Equal(1, governor.Level);
        Assert.Equal(QualityGovernor.BaseCalm * 2, governor.CalmNeeded);
    }

    [Fact]
    public void Governor_ResetGoesBackToFullQuality()
    {
        var governor = new QualityGovernor { MaxLevel = 3 };
        long now = 0;
        for (var i = 0; i < QualityGovernor.Window; i++) governor.Observe(RenderLag, now += 2000);
        Assert.Equal(1, governor.Level);

        governor.Reset();

        Assert.Equal(0, governor.Level);
        Assert.Equal(QualityGovernor.BaseCalm, governor.CalmNeeded);
    }
}
