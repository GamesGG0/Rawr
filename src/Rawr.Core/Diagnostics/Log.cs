using System.Text;

namespace Rawr.Core.Diagnostics;

public static class Log
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly object Gate = new();

    public static string LogDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rawr", "logs");

    public static string LogFile => Path.Combine(LogDirectory, "rawr.log");

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null)
    {
        Write("ERROR", ex is null ? message : $"{message}: {ex}");
        try
        {
            Errored?.Invoke(message, ex);
        }
        catch
        {
        }
    }

    public static event Action<string, Exception?>? Errored;

    public static IReadOnlyList<string> Tail(int lines)
    {
        try
        {
            lock (Gate)
            {
                if (!File.Exists(LogFile)) return [];
                using var stream = new FileStream(LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                var queue = new Queue<string>();
                while (reader.ReadLine() is { } line)
                {
                    queue.Enqueue(line);
                    if (queue.Count > lines) queue.Dequeue();
                }

                return queue.ToList();
            }
        }
        catch
        {
            return [];
        }
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                var file = LogFile;
                var info = new FileInfo(file);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Copy(file, file + ".old", overwrite: true);
                    File.Delete(file);
                }

                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch
        {
        }
    }
}
