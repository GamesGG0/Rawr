using Rawr.Core.Diagnostics;

namespace Rawr.Core.Settings;

public static class LegacyMigration
{
    public const string OldName = "MeowClipper";
    public const string NewName = "Rawr";

    public static IReadOnlyList<string> MoveAppData()
    {
        var notes = new List<string>();
        foreach (var root in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData })
        {
            var parent = Environment.GetFolderPath(root);
            if (MoveFolder(Path.Combine(parent, OldName), Path.Combine(parent, NewName)) is { } note) notes.Add(note);
        }

        var logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), NewName, "logs");
        TryMoveFile(Path.Combine(logs, "meowclipper.log"), Path.Combine(logs, "rawr.log"));
        return notes;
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
