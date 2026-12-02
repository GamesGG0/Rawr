using Rawr.Core.Clips;

namespace Rawr.Core.Tests;

public sealed class ClipLibraryTests(ClipFixture fixture) : IClassFixture<ClipFixture>
{
    [Fact]
    public void Scan_ListsVideosNewestFirst_AndSkipsWorkFiles()
    {
        var dir = Directory.CreateTempSubdirectory("rawr-library-").FullName;
        try
        {
            void Make(string name, int daysAgo)
            {
                var path = Path.Combine(dir, name);
                File.WriteAllBytes(path, [1, 2, 3]);
                File.SetCreationTime(path, DateTime.Now.AddDays(-daysAgo));
            }

            Make("old.mp4", 5);
            Make("new.mkv", 0);
            Make("middle.mov", 2);
            Make("notes.txt", 1);
            Make(".old.rawr-1a2b3c4d.mp4", 0);

            var clips = ClipLibrary.Scan(dir);

            Assert.Equal(["new", "middle", "old"], clips.Select(c => c.Name));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Scan_MissingFolder_IsEmpty()
    {
        Assert.Empty(ClipLibrary.Scan(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
    }

    [Fact]
    public async Task Preview_CreatesThumbnailAndDuration_ThenUsesTheCache()
    {
        if (!fixture.Available) return;
        ClipLibrary.ThumbnailDirectory = Path.Combine(fixture.Directory, "thumbs");
        var info = new FileInfo(fixture.ClipPath);
        var clip = new ClipFile(info.FullName, "replay", info.CreationTime, info.Length);

        var first = await ClipLibrary.GetPreviewAsync(fixture.Ffmpeg!, fixture.Ffprobe!, clip);
        Assert.NotNull(first.ThumbnailPath);
        Assert.True(File.Exists(first.ThumbnailPath));
        Assert.Equal(8, first.Duration, 0);

        var stamp = File.GetLastWriteTimeUtc(first.ThumbnailPath!);
        var second = await ClipLibrary.GetPreviewAsync(fixture.Ffmpeg!, fixture.Ffprobe!, clip);
        Assert.Equal(first.ThumbnailPath, second.ThumbnailPath);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(second.ThumbnailPath!));
    }
}
