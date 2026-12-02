namespace Rawr.Core.Tools;

public static class ToolLocator
{
    public static string? FindFfmpeg() => Find("ffmpeg.exe");

    public static string? FindFfprobe() => Find("ffprobe.exe");

    public static string? Find(string exeName)
    {
        var baseDir = AppContext.BaseDirectory;
        string[] local =
        [
            Path.Combine(baseDir, exeName),
            Path.Combine(baseDir, "ffmpeg", exeName),
            Path.Combine(baseDir, "ffmpeg", "bin", exeName),
        ];
        foreach (var candidate in local)
        {
            if (File.Exists(candidate)) return candidate;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim().Trim('"'), exeName);
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
            }
        }

        var wingetLinks = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WinGet", "Links", exeName);
        return File.Exists(wingetLinks) ? wingetLinks : null;
    }
}
