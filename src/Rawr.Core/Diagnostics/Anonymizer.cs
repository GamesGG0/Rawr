using System.Text.RegularExpressions;

namespace Rawr.Core.Diagnostics;

public static partial class Anonymizer
{
    public static string Clean(string text) => Clean(text,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        [Environment.UserName, Environment.MachineName, Environment.UserDomainName]);

    public static string Clean(string text, string userProfile, IEnumerable<string> names)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (userProfile.Length > 3) text = text.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        text = UserFolder().Replace(text, "$1<user>");
        text = Email().Replace(text, "<email>");
        text = Sid().Replace(text, "<sid>");
        foreach (var name in names)
        {
            if (name.Length >= 3) text = Regex.Replace(text, $@"(?<![A-Za-z0-9]){Regex.Escape(name)}(?![A-Za-z0-9])", "<redacted>", RegexOptions.IgnoreCase);
        }

        return MediaFile().Replace(text, "$1<file>.$2");
    }

    [GeneratedRegex(@"([A-Za-z]:\\Users\\)[^\\/""'\s]+", RegexOptions.IgnoreCase)]
    private static partial Regex UserFolder();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex(@"S-1-5-21-[0-9-]+")]
    private static partial Regex Sid();

    [GeneratedRegex(@"((?:^|[\\/'""]|:\s))[^\\/:""'*?<>|\r\n]+\.(mp4|mkv|mov|webm|png|jpe?g|gif|bmp|webp|wav|mp3|flac|ogg)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MediaFile();
}
