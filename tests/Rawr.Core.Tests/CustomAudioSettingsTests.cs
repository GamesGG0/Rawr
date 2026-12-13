using Rawr.Core.Settings;

namespace Rawr.Core.Tests;

public class CustomAudioSettingsTests
{
    [Fact]
    public void Clone_CopiesSourcesInsteadOfSharingThem()
    {
        var settings = new RecorderSettings { CustomAudio = [new CustomAudioSource { Kind = CustomAudioKind.Application, Target = "Spotify.exe", Name = "Spotify" }] };

        var copy = settings.Clone();
        copy.CustomAudio[0].Volume = 2;
        copy.CustomAudio.Add(new CustomAudioSource());

        Assert.Equal(1.0, settings.CustomAudio[0].Volume);
        Assert.Single(settings.CustomAudio);
    }

    [Fact]
    public void RequiresRestart_WhenASourceIsAddedRemovedOrChangesTarget_ButNotForVolumeOrName()
    {
        var original = new RecorderSettings { CustomAudio = [new CustomAudioSource { Target = "a.exe" }] };

        var volume = original.Clone();
        volume.CustomAudio[0].Volume = 0.3;
        volume.CustomAudio[0].Name = "Renamed";
        Assert.False(original.RequiresRestart(volume));

        var added = original.Clone();
        added.CustomAudio.Add(new CustomAudioSource { Target = "b.exe" });
        Assert.True(original.RequiresRestart(added));

        var retargeted = original.Clone();
        retargeted.CustomAudio[0].Target = "c.exe";
        Assert.True(original.RequiresRestart(retargeted));

        var disabled = original.Clone();
        disabled.CustomAudio[0].Enabled = false;
        Assert.True(original.RequiresRestart(disabled));
    }

    [Fact]
    public void IsUsable_NeedsATargetAndToBeEnabled()
    {
        Assert.True(CustomAudioSource.IsUsable(new CustomAudioSource { Target = "x.exe" }));
        Assert.False(CustomAudioSource.IsUsable(new CustomAudioSource { Target = " " }));
        Assert.False(CustomAudioSource.IsUsable(new CustomAudioSource { Target = "x.exe", Enabled = false }));
    }
}
