using Rawr.Core.Clips;

namespace Rawr.Core.Tests;

public class ClipSourceTests
{
    [Fact]
    public void SourceTravelsWithTheFile_AndCopiesToEdits()
    {
        var folder = Directory.CreateTempSubdirectory("rawr-source-").FullName;
        try
        {
            var clip = Path.Combine(folder, "clip.mp4");
            File.WriteAllBytes(clip, [1, 2, 3]);
            Assert.Null(ClipSourceStore.Read(clip));

            var source = new ClipSource(ClipSourceKind.Game, "Roblox", @"C:\Games\RobloxPlayerBeta.exe");
            ClipSourceStore.Write(clip, source);
            Assert.Equal(source, ClipSourceStore.Read(clip));
            Assert.Equal(3, new FileInfo(clip).Length);

            var renamed = Path.Combine(folder, "renamed.mp4");
            File.Move(clip, renamed);
            Assert.Equal(source, ClipSourceStore.Read(renamed));

            var copy = Path.Combine(folder, "renamed (editado).mp4");
            File.WriteAllBytes(copy, [4]);
            ClipSourceStore.Copy(renamed, copy);
            Assert.Equal(source, ClipSourceStore.Read(copy));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
