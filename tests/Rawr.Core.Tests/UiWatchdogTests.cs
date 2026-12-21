using Rawr.Core.Diagnostics;
using Xunit;

namespace Rawr.Core.Tests;

public sealed class UiWatchdogTests
{
    private static (UiWatchdog Dog, List<string> Lines) Create()
    {
        var lines = new List<string>();
        return (new UiWatchdog(lines.Add, () => "recording"), lines);
    }

    [Fact]
    public void ReportsAHang_OnlyOnceUntilItEnds_AndWhenItEnds()
    {
        var (dog, lines) = Create();
        dog.Beat(1000);
        dog.Check(2000);
        dog.Check(3000);
        Assert.Empty(lines);

        dog.Check(4500);
        dog.Check(5500);
        dog.Check(6500);
        Assert.Single(lines);
        Assert.Contains("stopped answering", lines[0]);
        Assert.Contains("recording", lines[0]);

        dog.Beat(7000);
        dog.Check(7500);
        Assert.Equal(2, lines.Count);
        Assert.Contains("answers again after 6.5 s", lines[1]);
    }

    [Fact]
    public void KeepsReportingALongHang()
    {
        var (dog, lines) = Create();
        dog.Beat(1000);
        for (long now = 2000; now <= 70_000; now += 1000) dog.Check(now);

        Assert.Contains(lines, line => line.Contains("has not answered for"));
        Assert.True(lines.Count >= 3);
    }

    [Fact]
    public void IgnoresASuspendedPc()
    {
        var (dog, lines) = Create();
        dog.Beat(1000);
        dog.Check(2000);
        dog.Check(600_000);
        dog.Check(601_000);

        Assert.Empty(lines);
    }
}
