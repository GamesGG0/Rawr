using Rawr.Core.Clips;

namespace Rawr.Core.Tests;

public class ClipSyncTests
{
    [Fact]
    public void Remux_ShiftsVideoAndPadsAudioByTheSameAmount()
    {
        var args = ClipSync.RemuxArgs("in.mp4", "out.mp4", 933, ["Mix", null, "Mic"]);

        Assert.Equal("0.933", args[args.ToList().IndexOf("-itsoffset") + 1]);
        Assert.Contains("adelay=933:all=1", args);
        Assert.Equal("copy", args[args.ToList().IndexOf("-c:v") + 1]);
        Assert.Contains("title=Mix", args);
        Assert.Contains("-metadata:s:a:2", args);
        Assert.DoesNotContain("-metadata:s:a:1", args);
        Assert.Equal("out.mp4", args[^1]);
    }
}
