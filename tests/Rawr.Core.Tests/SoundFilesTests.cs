using Rawr.Core.Media;
using Rawr.Core.Tools;

namespace Rawr.Core.Tests;

public sealed class SoundFilesTests(ClipFixture fixture) : IClassFixture<ClipFixture>
{
    [Theory]
    [InlineData("meow.wav", false)]
    [InlineData("meow.MP3", false)]
    [InlineData("meow.ogg", true)]
    [InlineData("meow.opus", true)]
    [InlineData("meow.flac", true)]
    public void OnlyFormatsWindowsCantPlayAreConverted(string file, bool converted)
    {
        Assert.True(SoundFiles.IsSupported(file));
        Assert.Equal(converted, SoundFiles.NeedsConversion(file));
    }

    [Fact]
    public void UnknownFormatsAreNotSupported()
    {
        Assert.False(SoundFiles.IsSupported("notes.txt"));
    }

    [Theory]
    [InlineData("libvorbis", "ogg")]
    [InlineData("libopus", "opus")]
    [InlineData("flac", "flac")]
    public async Task ConvertsToCachedWav_OnlyOnce(string codec, string extension)
    {
        if (!fixture.Available) return;
        var source = Path.Combine(fixture.Directory, $"meow-{codec}.{extension}");
        var made = await ProcessRunner.RunAsync(fixture.Ffmpeg!,
            ["-hide_banner", "-nostdin", "-v", "error", "-y", "-f", "lavfi", "-i", "sine=f=880:r=48000:d=0.4", "-c:a", codec, source]);
        Assert.Equal(0, made.ExitCode);

        var cache = Path.Combine(fixture.Directory, "sound-cache");
        var wav = await SoundFiles.ToPlayableAsync(fixture.Ffmpeg!, source, cache);
        Assert.EndsWith(".wav", wav);
        Assert.True(new FileInfo(wav).Length > 44);

        var stamp = File.GetLastWriteTimeUtc(wav);
        Assert.Equal(wav, await SoundFiles.ToPlayableAsync(fixture.Ffmpeg!, source, cache));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(wav));
    }

    [Fact]
    public async Task NativeFormatsArePlayedAsIs()
    {
        if (!fixture.Available) return;
        var wav = Path.Combine(fixture.Directory, "native.wav");
        await ProcessRunner.RunAsync(fixture.Ffmpeg!, ["-hide_banner", "-nostdin", "-v", "error", "-y", "-f", "lavfi", "-i", "sine=d=0.2", wav]);
        Assert.Equal(wav, await SoundFiles.ToPlayableAsync(fixture.Ffmpeg!, wav, Path.Combine(fixture.Directory, "sound-cache")));
    }

    [Fact]
    public async Task BrokenFileIsRejectedWithAReason()
    {
        if (!fixture.Available) return;
        var broken = Path.Combine(fixture.Directory, "broken.ogg");
        await File.WriteAllTextAsync(broken, "this is not audio");
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            SoundFiles.ToPlayableAsync(fixture.Ffmpeg!, broken, Path.Combine(fixture.Directory, "sound-cache")));
    }
}
