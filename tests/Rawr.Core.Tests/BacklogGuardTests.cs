using Rawr.Core.Settings;

namespace Rawr.Core.Tests;

public class BacklogGuardTests
{
    private const long Minute = 60_000;

    private static BacklogAction Behind(BacklogGuard guard, long now, bool canLower)
    {
        Assert.Equal(BacklogAction.None, guard.Observe(10, now, canLower));
        return guard.Observe(10, now + 5_000, canLower);
    }

    [Fact]
    public void ASingleSpikeIsIgnored()
    {
        var guard = new BacklogGuard();

        Assert.Equal(BacklogAction.None, guard.Observe(10, 0, canLower: true));
        Assert.Equal(BacklogAction.None, guard.Observe(0.2, 5_000, canLower: true));
        Assert.Equal(BacklogAction.None, guard.Observe(10, 10_000, canLower: true));
    }

    [Fact]
    public void OnlyWarnsAndRarelyWhenItMayNotLower()
    {
        var guard = new BacklogGuard();

        Assert.Equal(BacklogAction.Warn, Behind(guard, 0, canLower: false));
        Assert.Equal(BacklogAction.None, Behind(guard, Minute, canLower: false));
        Assert.Equal(BacklogAction.Warn, Behind(guard, 40 * Minute, canLower: false));
        Assert.Equal(0, guard.Level);
    }

    [Fact]
    public void LowersStepByStepAndThenWarns()
    {
        var guard = new BacklogGuard();

        Assert.Equal(BacklogAction.Lower, Behind(guard, 0, canLower: true));
        Assert.Equal(BacklogAction.Lower, Behind(guard, Minute, canLower: true));
        Assert.Equal(BacklogAction.Warn, Behind(guard, 2 * Minute, canLower: true));
        Assert.Equal(BacklogAction.None, guard.Observe(0, 90 * Minute, canLower: true));
        Assert.Equal(BacklogGuard.MaxLevel, guard.Level);
    }
    [Fact]
    public void ReliefHalvesTheFrameRateBeforeTheResolution()
    {
        var settings = new RecorderSettings { Fps = 60, Resolution = RecordingResolution.P1080 };

        var first = AdaptiveQuality.Relief(settings, 1080, 1);
        var second = AdaptiveQuality.Relief(settings, 1080, 2);

        Assert.Equal((30, 1080), (first.Fps, AdaptiveQuality.EffectiveHeight(first, 1080)));
        Assert.Equal((30, 720), (second.Fps, AdaptiveQuality.EffectiveHeight(second, 1080)));
        Assert.Equal(60, settings.Fps);
    }
}
