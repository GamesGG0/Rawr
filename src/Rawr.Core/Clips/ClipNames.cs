using System.Globalization;
using System.Text;

namespace Rawr.Core.Clips;

public static class ClipNames
{
    public static string Stem(string? source, DateTime time) =>
        string.Create(CultureInfo.InvariantCulture, $"rawr-{Clean(source)}-{time:yyyyMMddHHmm}");

    public static string Clean(string? name)
    {
        var builder = new StringBuilder();
        foreach (var c in name ?? string.Empty)
        {
            if (char.IsLetterOrDigit(c)) builder.Append(c);
        }

        return builder.Length == 0 ? "Clip" : builder.ToString();
    }

    public static string Unique(string folder, string stem, string extension, string? current = null)
    {
        var path = Path.Combine(folder, stem + extension);
        for (var i = 2; File.Exists(path) && !string.Equals(path, current, StringComparison.OrdinalIgnoreCase); i++)
        {
            path = Path.Combine(folder, $"{stem}-{i}{extension}");
        }

        return path;
    }

    public static bool IsValidName(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !name.EndsWith('.')
        && !name.StartsWith('.');
}
