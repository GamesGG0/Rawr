namespace Rawr.Core;

public static class AppPaths
{
    public const string Publisher = "Kiisum!";
    public const string AppName = "Rawr";

    public static string Roaming { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Publisher, AppName);

    public static string Local { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Publisher, AppName);
}
