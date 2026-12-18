using Rawr.Core.Clips;

namespace Rawr.Core.Tests;

public class BufferRescueTests
{
    [Fact]
    public void TailCutsBeforeTheInputAndKeepsTrackNames()
    {
        var args = BufferRescue.TailArgs("old.mp4", "tail.mp4", 12.5, ["Mix", null]).ToList();

        Assert.True(args.IndexOf("-ss") < args.IndexOf("-i"));
        Assert.Equal("12.5", args[args.IndexOf("-ss") + 1]);
        Assert.Contains("title=Mix", args);
        Assert.Equal("tail.mp4", args[^1]);
    }

    [Fact]
    public void ListEscapesQuotesInPaths()
    {
        Assert.Equal("file 'C:/it'\\''s/a.mp4'\n", BufferRescue.ListText(@"C:\it's\a.mp4"));
    }
}