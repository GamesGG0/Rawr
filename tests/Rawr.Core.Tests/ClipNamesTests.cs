using Rawr.Core.Clips;

namespace Rawr.Core.Tests;

public class ClipNamesTests
{
    [Theory]
    [InlineData("Roblox", "rawr-Roblox-202612020236")]
    [InlineData("Counter-Strike 2", "rawr-CounterStrike2-202612020236")]
    [InlineData("", "rawr-Clip-202612020236")]
    [InlineData(null, "rawr-Clip-202612020236")]
    public void Stem_UsesSourceAndMinute(string? source, string expected)
    {
        Assert.Equal(expected, ClipNames.Stem(source, new DateTime(2026, 12, 2, 2, 36, 59)));
    }

    [Fact]
    public void Unique_AddsANumberWhenTheNameIsTaken()
    {
        var folder = Directory.CreateTempSubdirectory("rawr-names-").FullName;
        try
        {
            var first = ClipNames.Unique(folder, "rawr-Roblox-202612020236", ".mp4");
            Assert.EndsWith("rawr-Roblox-202612020236.mp4", first);
            File.WriteAllText(first, string.Empty);

            Assert.EndsWith("rawr-Roblox-202612020236-2.mp4", ClipNames.Unique(folder, "rawr-Roblox-202612020236", ".mp4"));
            Assert.Equal(first, ClipNames.Unique(folder, "rawr-Roblox-202612020236", ".mp4", current: first));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("my clip", true)]
    [InlineData("best play ever!", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("a/b", false)]
    [InlineData("what?", false)]
    [InlineData(".hidden", false)]
    [InlineData("dots.", false)]
    public void IsValidName_RejectsWhatWindowsCannotUse(string name, bool valid)
    {
        Assert.Equal(valid, ClipNames.IsValidName(name));
    }
}
