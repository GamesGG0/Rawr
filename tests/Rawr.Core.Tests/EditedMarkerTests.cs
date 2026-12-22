using Rawr.Core.Clips;
using Xunit;

namespace Rawr.Core.Tests;

public sealed class EditedMarkerTests
{
    [Fact]
    public void MarkedClip_ReportsEdited_AndKeepsItWhenMoved()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rawr-marker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var clip = Path.Combine(folder, "clip.mp4");
            File.WriteAllText(clip, "x");
            Assert.False(ClipSourceStore.IsEdited(clip));

            ClipSourceStore.MarkEdited(clip);
            Assert.True(ClipSourceStore.IsEdited(clip));

            var renamed = Path.Combine(folder, "renamed.mp4");
            File.Move(clip, renamed);
            Assert.True(ClipSourceStore.IsEdited(renamed));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
