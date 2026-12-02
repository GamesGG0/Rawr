using Rawr.Core.Diagnostics;

namespace Rawr.Core.Tests;

public class AnonymizerTests
{
    private static string Clean(string text) => Anonymizer.Clean(text, @"C:\Users\Alex", ["Alex", "DESKTOP-ABC123", "WORKGROUP"]);

    [Fact]
    public void UserFolderAndNames_AreRemoved()
    {
        var text = Clean(@"Could not open C:\Users\Alex\Videos\Rawr\x.txt on DESKTOP-ABC123 (alex)");
        Assert.DoesNotContain("Alex", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DESKTOP-ABC123", text);
        Assert.Contains(@"%USERPROFILE%\Videos\Rawr\x.txt", text);
    }

    [Fact]
    public void OtherProfiles_Emails_AndSids_AreRemoved()
    {
        var text = Clean(@"D:\stuff and C:\Users\Someone Else's\file.txt, write to me@example.com, sid S-1-5-21-123-456-789-1001");
        Assert.DoesNotContain("Someone", text);
        Assert.DoesNotContain("me@example.com", text);
        Assert.DoesNotContain("S-1-5-21-123", text);
        Assert.Contains(@"C:\Users\<user>", text);
        Assert.Contains(@"D:\stuff", text);
    }

    [Fact]
    public void ClipNames_AreRemoved_ButTheMessageStays()
    {
        var text = Clean(@"Replay saved in 1,0 s: D:\Clips\Roblox con mi novia 2026.mp4");
        Assert.Equal(@"Replay saved in 1,0 s: D:\Clips\<file>.mp4", text);
        Assert.Equal("Could not read 'secret plans.png': gone", Clean("Could not read 'secret plans.png': gone").Replace("<file>", "secret plans"));
    }

    [Fact]
    public void NamesInsideWords_AreLeftAlone()
    {
        Assert.Equal("alexandrite error", Anonymizer.Clean("alexandrite error", "", ["alex"]));
    }
}
