using Rawr.Core.Diagnostics;

namespace Rawr.Core.Settings;

public static class LegacyMigration
{
    public const string OldName = "MeowClipper";
    public const string NewName = "Rawr";

    public static IReadOnlyList<string> MoveAppData()
    {
        var notes = new List<string>();
        foreach (var (root, target) in new[]
                 {
                     (Environment.SpecialFolder.ApplicationData, AppPaths.Roaming),
                     (Environment.SpecialFolder.LocalApplicationData, AppPaths.Local),
                 })
        {
            var parent = Environment.GetFolderPath(root);
            foreach (var name in new[] { NewName, OldName })
            {
                if (MergeFolder(Path.Combine(parent, name), target) is { } note) notes.Add(note);
            }
        }

        var logs = Path.Combine(AppPaths.Local, "logs");
        TryMoveFile(Path.Combine(logs, "meowclipper.log"), Path.Combine(logs, "rawr.log"));
        return notes;
    }

    public static string? MergeFolder(string from, string to)
    {
        if (!Directory.Exists(from)) return null;
        try
        {
            if (!Directory.Exists(to))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                Directory.Move(from, to);
                return $"Moved {from} -> {to}";
            }

            MoveContents(from, to);
            if (!Directory.EnumerateFileSystemEntries(from).Any()) Directory.Delete(from);
            return $"Merged {from} -> {to}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not move {from}: {ex.Message}";
        }
    }

    private static void MoveContents(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            TryMoveFile(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (var dir in Directory.GetDirectories(from))
        {
            var target = Path.Combine(to, Path.GetFileName(dir));
            if (!Directory.Exists(target))
            {
                try
                {
                    Directory.Move(dir, target);
                    continue;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }

            MoveContents(dir, target);
            try
            {
                if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public static void MigrateClipsFolder(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.Recorder.ClipsFolder)) return;
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        var oldFolder = Path.Combine(videos, OldName);
        if (!Directory.Exists(oldFolder)) return;

        var newFolder = Path.Combine(videos, NewName);
        if (MoveFolder(oldFolder, newFolder) is { } note)
        {
            Log.Info(note);
            return;
        }

        settings.Recorder.ClipsFolder = oldFolder;
        settings.Save();
        Log.Info($"Clips stay in {oldFolder}");
    }

    private static string? MoveFolder(string from, string to)
    {
        if (!Directory.Exists(from) || Directory.Exists(to)) return null;
        try
        {
            Directory.Move(from, to);
            return $"Moved {from} -> {to}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void TryMoveFile(string from, string to)
    {
        try
        {
            if (File.Exists(from) && !File.Exists(to)) File.Move(from, to);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
