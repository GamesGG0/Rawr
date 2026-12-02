using Rawr.Core.Clips;
using Rawr.Core.Media;
using Rawr.Core.Tools;

namespace Rawr.Core.Tests;

public class TimelapseTests
{
    [Theory]
    [InlineData(60, 30, 60u)]
    [InlineData(60, 10, 20u)]
    [InlineData(30, 120, 120u)]
    [InlineData(60, 1, 2u)]
    public void DivisorGivesAbout30FpsAfterSpeedingUp(double canvasFps, int speed, uint expected) =>
        Assert.Equal(expected, TimelapseFile.Divisor(canvasFps, speed));

    [Fact]
    public void RawFileIsHiddenFromTheGallery_AndTheFinalNameIsClean()
    {
        var raw = TimelapseFile.NewRawPath(@"C:\Clips", new DateTime(2026, 12, 1, 3, 4, 5));
        Assert.Equal(@"C:\Clips\.Rawr Timelapse 2026-12-01 03-04-05.rawr-raw.mp4", raw);
        Assert.True(ClipLibrary.IsTemporary(Path.GetFileName(raw)));
        Assert.Equal(@"C:\Clips\Rawr Timelapse 2026-12-01 03-04-05.mp4", TimelapseFile.FinalPathFor(raw));
    }

    [Fact]
    public async Task SpeedUp_TurnsAMinuteAtOneFpsIntoTwoSecondsAt30Fps()
    {
        var ffmpeg = ToolLocator.FindFfmpeg();
        var ffprobe = ToolLocator.FindFfprobe();
        if (ffmpeg is null || ffprobe is null) return;

        var folder = Directory.CreateTempSubdirectory("rawr-timelapse-").FullName;
        try
        {
            var raw = TimelapseFile.NewRawPath(folder, DateTime.Now);
            var make = await ProcessRunner.RunAsync(ffmpeg,
            [
                "-hide_banner", "-nostdin", "-v", "error", "-y",
                "-f", "lavfi", "-i", "testsrc2=s=320x180:r=1:d=60",
                "-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo",
                "-map", "0:v", "-map", "1:a", "-t", "60",
                "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-c:a", "aac", raw,
            ]);
            Assert.Equal(0, make.ExitCode);

            var final = TimelapseFile.FinalPathFor(raw);
            await TimelapseFile.SpeedUpAsync(ffmpeg, raw, final, speed: 30);

            var info = await MediaProbe.ProbeAsync(ffprobe, final);
            Assert.Equal(2.0, info.Duration, 1);
            Assert.Equal(30, info.Video!.FrameRate, 0);
            Assert.Empty(info.AudioTracks);
            Assert.False(File.Exists(raw));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
