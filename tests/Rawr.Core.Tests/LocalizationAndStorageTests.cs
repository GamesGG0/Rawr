using System.Text.RegularExpressions;
using Rawr.Core.Clips;
using Rawr.Core.Export;
using Rawr.Core.Localization;

namespace Rawr.Core.Tests;

public partial class LocalizationTests
{
    [Fact]
    public void BothLanguagesHaveTheSameKeys()
    {
        var missingInEnglish = Strings.Spanish.Keys.Except(Strings.English.Keys).ToList();
        var missingInSpanish = Strings.English.Keys.Except(Strings.Spanish.Keys).ToList();
        Assert.True(missingInEnglish.Count == 0, "Missing in English: " + string.Join(", ", missingInEnglish));
        Assert.True(missingInSpanish.Count == 0, "Missing in Spanish: " + string.Join(", ", missingInSpanish));
    }

    [Fact]
    public void TranslationsUseTheSamePlaceholders()
    {
        foreach (var (key, spanish) in Strings.Spanish)
        {
            var english = Strings.English[key];
            Assert.True(Placeholders(spanish).SetEquals(Placeholders(english)), $"Placeholders differ for '{key}'");
            _ = string.Format(spanish, new object[10]);
            _ = string.Format(english, new object[10]);
        }
    }

    [Fact]
    public void MixTrackIsRecognizedInBothLanguages()
    {
        Assert.True(FfmpegArgsBuilder.IsMixTrackTitle("Mezcla"));
        Assert.True(FfmpegArgsBuilder.IsMixTrackTitle("mix"));
        Assert.False(FfmpegArgsBuilder.IsMixTrackTitle("Micro"));
        Assert.False(FfmpegArgsBuilder.IsMixTrackTitle(null));
    }

    [Fact]
    public void RecorderTrackNamesAreRecognizedInBothLanguages()
    {
        Assert.True(TrackNames.IsDesktop("Escritorio"));
        Assert.True(TrackNames.IsDesktop("Desktop"));
        Assert.False(TrackNames.IsDesktop("Juego"));
        Assert.True(TrackNames.IsDiscord("discord"));
        Assert.False(TrackNames.IsDiscord("Desktop"));
    }

    private static HashSet<string> Placeholders(string text) =>
        PlaceholderRegex().Matches(text).Select(m => m.Groups[1].Value).ToHashSet();

    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex PlaceholderRegex();
}

public class ClipStorageTests
{
    [Fact]
    public void DeletesOldestClipsUntilUnderTheLimit_AndNeverTheNewOne()
    {
        var dir = Directory.CreateTempSubdirectory("rawr-storage-").FullName;
        try
        {
            string Make(string name, int sizeKb, int daysAgo)
            {
                var path = Path.Combine(dir, name);
                File.WriteAllBytes(path, new byte[sizeKb * 1024]);
                File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-daysAgo));
                return path;
            }

            var oldest = Make("a.mp4", 100, 3);
            var middle = Make("b.mkv", 100, 2);
            var newest = Make("c.mp4", 100, 0);
            var notAClip = Make("notes.txt", 500, 10);

            var deleted = ClipStorage.Enforce(dir, limitBytes: 250 * 1024, keep: newest);

            Assert.Equal([oldest], deleted);
            Assert.False(File.Exists(oldest));
            Assert.True(File.Exists(middle));
            Assert.True(File.Exists(newest));
            Assert.True(File.Exists(notAClip));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ZeroLimitMeansNoLimit()
    {
        Assert.Empty(ClipStorage.Enforce(Path.GetTempPath(), 0));
    }
}
