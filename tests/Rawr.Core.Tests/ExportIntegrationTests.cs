using Rawr.Core.Clips;
using System.Globalization;
using System.Text.RegularExpressions;
using Rawr.Core.Export;
using Rawr.Core.Media;
using Rawr.Core.Tools;

namespace Rawr.Core.Tests;

public sealed class ClipFixture : IAsyncLifetime
{
    public string? Ffmpeg { get; } = ToolLocator.FindFfmpeg();

    public string? Ffprobe { get; } = ToolLocator.FindFfprobe();

    public string Directory { get; } = System.IO.Directory.CreateTempSubdirectory("rawr-tests-").FullName;

    public string ClipPath => Path.Combine(Directory, "replay.mp4");

    public bool Available => Ffmpeg is not null && Ffprobe is not null;

    public async Task InitializeAsync()
    {
        if (!Available) return;
        var result = await ProcessRunner.RunAsync(Ffmpeg!,
        [
            "-hide_banner", "-nostdin", "-v", "error", "-y",
            "-f", "lavfi", "-i", "testsrc2=s=640x360:r=30:d=8",
            "-f", "lavfi", "-i", "sine=f=440:r=48000:d=8",
            "-f", "lavfi", "-i", "sine=f=880:r=48000:d=8",
            "-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo",
            "-map", "0:v", "-map", "1:a", "-map", "2:a", "-map", "3:a", "-t", "8",
            "-c:v", "libx264", "-preset", "ultrafast", "-g", "30", "-pix_fmt", "yuv420p", "-c:a", "aac",
            "-metadata:s:a:0", "title=Juego", "-metadata:s:a:1", "title=Micro",
            ClipPath,
        ]);
        Assert.Equal(0, result.ExitCode);
    }

    public Task DisposeAsync()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
        }

        return Task.CompletedTask;
    }
}

public sealed partial class ExportIntegrationTests(ClipFixture fixture) : IClassFixture<ClipFixture>
{
    [Fact]
    public async Task Probe_SeesThreeNamedTracks()
    {
        if (!fixture.Available) return;
        var info = await MediaProbe.ProbeAsync(fixture.Ffprobe!, fixture.ClipPath);
        Assert.Equal(8, info.Duration, 1);
        Assert.Equal(new string?[] { "Juego", "Micro", null }, info.AudioTracks.Select(t => t.Title));
    }

    [Fact]
    public async Task PreciseMix_TrimsExactlyAndMixesEnabledTracks()
    {
        if (!fixture.Available) return;
        var output = await ExportAsync("precise.mp4", AudioExportMode.MixToSingleTrack, VideoExportMode.Precise,
            [new(0, true, 1, "Juego"), new(1, false, 1, "Micro"), new(2, true, 1, "Pista 3")]);

        Assert.Equal(3.0, output.Duration, 1);
        Assert.Single(output.AudioTracks);
        Assert.NotNull(output.Video);
    }

    [Fact]
    public async Task SeparateTracks_KeepsMixFirstThenEachTrack()
    {
        if (!fixture.Available) return;
        var output = await ExportAsync("separate.mkv", AudioExportMode.MixPlusSeparateTracks, VideoExportMode.Precise,
            [new(0, true, 1, "Juego"), new(1, true, 0.5, "Micro"), new(2, false, 1, "Pista 3")]);

        Assert.Equal(new string?[] { "Mix", "Juego", "Micro" }, output.AudioTracks.Select(t => t.Title));
    }

    [Fact]
    public async Task VolumeZero_ProducesSilence_AndHalfVolumeIsAbout6dBQuieter()
    {
        if (!fixture.Available) return;
        var silent = await ExportAsync("silent.mp4", AudioExportMode.MixToSingleTrack, VideoExportMode.Precise,
            [new(0, true, 0, "Juego"), new(1, false, 1, "Micro"), new(2, false, 1, "Pista 3")]);
        var full = await ExportAsync("full.mp4", AudioExportMode.MixToSingleTrack, VideoExportMode.Precise,
            [new(0, true, 1, "Juego"), new(1, false, 1, "Micro"), new(2, false, 1, "Pista 3")]);
        var half = await ExportAsync("half.mp4", AudioExportMode.MixToSingleTrack, VideoExportMode.Precise,
            [new(0, true, 0.5, "Juego"), new(1, false, 1, "Micro"), new(2, false, 1, "Pista 3")]);

        Assert.True(await MaxVolumeDbAsync(silent.FilePath) < -60);
        var difference = await MaxVolumeDbAsync(full.FilePath) - await MaxVolumeDbAsync(half.FilePath);
        Assert.InRange(difference, 5, 7);
    }

    [Fact]
    public async Task FastCopy_IsCloseToRequestedLength()
    {
        if (!fixture.Available) return;
        var output = await ExportAsync("fast.mp4", AudioExportMode.MixToSingleTrack, VideoExportMode.FastCopy,
            [new(0, true, 1, "Juego"), new(1, true, 1, "Micro"), new(2, true, 1, "Pista 3")]);
        Assert.InRange(output.Duration, 2.9, 4.2);
    }

    [Fact]
    public async Task FastCopy_BetweenKeyframesHidesNoVideo()
    {
        if (!fixture.Available) return;
        var source = Path.Combine(fixture.Directory, "keyframes.mp4");
        var encoded = await ProcessRunner.RunAsync(fixture.Ffmpeg!,
        [
            "-y", "-v", "error", "-i", fixture.ClipPath, "-map", "0", "-c:v", "libx264", "-preset", "veryfast",
            "-bf", "0", "-force_key_frames", "expr:gte(t,n_forced)", "-c:a", "copy", source,
        ]);
        Assert.Equal(0, encoded.ExitCode);

        var output = Path.Combine(fixture.Directory, "between.mp4");
        await new ClipExporter(fixture.Ffmpeg!).ExportAsync(new ExportRequest
        {
            Source = await MediaProbe.ProbeAsync(fixture.Ffprobe!, source),
            OutputPath = output,
            Start = 2.65,
            End = 5,
            Tracks = [new(0, true, 1, "Juego")],
            VideoMode = VideoExportMode.FastCopy,
        });

        Assert.Equal(0, await ClipSync.LeadSecondsAsync(fixture.Ffprobe!, output));
        Assert.Equal(3, (await MediaProbe.ProbeAsync(fixture.Ffprobe!, output)).Duration, 1);
    }

    [Fact]
    public async Task Replace_SwapsFileAndKeepsCreationDate()
    {
        if (!fixture.Available) return;
        var original = Path.Combine(fixture.Directory, "to-overwrite.mp4");
        File.Copy(fixture.ClipPath, original, overwrite: true);
        var created = new DateTime(2026, 1, 2, 3, 4, 5);
        File.SetCreationTime(original, created);

        var info = await MediaProbe.ProbeAsync(fixture.Ffprobe!, original);
        var temp = OutputPaths.TempPathFor(original);
        await new ClipExporter(fixture.Ffmpeg!).ExportAsync(new ExportRequest
        {
            Source = info,
            OutputPath = temp,
            Start = 0,
            End = 2,
            Tracks = [new(0, true, 1, "Juego")],
            Encoder = EncoderDetector.Libx264,
        });

        var final = await FileReplacer.ReplaceAsync(original, temp, sendToRecycleBin: false);

        Assert.Equal(original, final);
        Assert.False(File.Exists(temp));
        Assert.Equal(created, File.GetCreationTime(final));
        Assert.Equal(2.0, (await MediaProbe.ProbeAsync(fixture.Ffprobe!, final)).Duration, 1);
    }

    private async Task<MediaInfo> ExportAsync(string name, AudioExportMode audio, VideoExportMode video, TrackSetting[] tracks)
    {
        var source = await MediaProbe.ProbeAsync(fixture.Ffprobe!, fixture.ClipPath);
        var output = Path.Combine(fixture.Directory, name);
        await new ClipExporter(fixture.Ffmpeg!).ExportAsync(new ExportRequest
        {
            Source = source,
            OutputPath = output,
            Start = 2,
            End = 5,
            Tracks = tracks,
            AudioMode = audio,
            VideoMode = video,
            Encoder = EncoderDetector.Libx264,
        });
        return await MediaProbe.ProbeAsync(fixture.Ffprobe!, output);
    }

    private async Task<double> MaxVolumeDbAsync(string path)
    {
        var result = await ProcessRunner.RunAsync(fixture.Ffmpeg!,
            ["-hide_banner", "-nostdin", "-i", path, "-map", "0:a:0", "-af", "volumedetect", "-f", "null", "-"]);
        var match = MaxVolumeRegex().Match(result.StdErr);
        Assert.True(match.Success, result.StdErr);
        return match.Groups[1].Value == "-inf" ? double.NegativeInfinity : double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"max_volume: (-inf|-?[\d.]+) dB")]
    private static partial Regex MaxVolumeRegex();
}
