using Rawr.Core.Localization;

namespace Rawr.Core.Export;

public static class TrackNames
{
    public const string Discord = "Discord";

    public static bool IsMix(string? title) => Matches(title, "track.mix");

    public static bool IsDesktop(string? title) => Matches(title, "track.desktop");

    public static bool IsDiscord(string? title) => string.Equals(title, Discord, StringComparison.OrdinalIgnoreCase);

    private static bool Matches(string? title, string key) =>
        title is not null
        && (string.Equals(title, Strings.Spanish[key], StringComparison.OrdinalIgnoreCase)
            || string.Equals(title, Strings.English[key], StringComparison.OrdinalIgnoreCase));
}
