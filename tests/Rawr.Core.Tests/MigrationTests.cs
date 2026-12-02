using Rawr.Core.Settings;

namespace Rawr.Core.Tests;

public class MigrationTests
{
    [Fact]
    public void MergeFolder_MovesWholeFolderWhenTargetIsMissing()
    {
        var root = Directory.CreateTempSubdirectory("rawr-migrate-").FullName;
        try
        {
            var from = Path.Combine(root, "Rawr");
            var to = Path.Combine(root, "Kiisum!", "Rawr");
            Directory.CreateDirectory(Path.Combine(from, "scene"));
            File.WriteAllText(Path.Combine(from, "settings.json"), "{}");
            File.WriteAllText(Path.Combine(from, "scene", "a.png"), "x");

            Assert.NotNull(LegacyMigration.MergeFolder(from, to));

            Assert.False(Directory.Exists(from));
            Assert.True(File.Exists(Path.Combine(to, "settings.json")));
            Assert.True(File.Exists(Path.Combine(to, "scene", "a.png")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void MergeFolder_KeepsNewerFilesWhenTargetExists()
    {
        var root = Directory.CreateTempSubdirectory("rawr-migrate-").FullName;
        try
        {
            var from = Path.Combine(root, "Rawr");
            var to = Path.Combine(root, "Kiisum!", "Rawr");
            Directory.CreateDirectory(Path.Combine(from, "logs"));
            Directory.CreateDirectory(Path.Combine(to, "logs"));
            File.WriteAllText(Path.Combine(from, "logs", "rawr.log"), "old");
            File.WriteAllText(Path.Combine(from, "encoders.json"), "old");
            File.WriteAllText(Path.Combine(to, "logs", "rawr.log"), "new");

            LegacyMigration.MergeFolder(from, to);

            Assert.Equal("new", File.ReadAllText(Path.Combine(to, "logs", "rawr.log")));
            Assert.Equal("old", File.ReadAllText(Path.Combine(to, "encoders.json")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
