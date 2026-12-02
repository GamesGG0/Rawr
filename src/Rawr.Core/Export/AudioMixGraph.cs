using System.Globalization;
using System.Text;

namespace Rawr.Core.Export;

public static class AudioMixGraph
{
    public static string FormatVolume(double volume) =>
        Math.Round(Math.Max(0, volume), 3).ToString("0.###", CultureInfo.InvariantCulture);

    public static string? BuildMix(IEnumerable<TrackSetting> tracks, Func<int, string> inputLabel, string outLabel)
    {
        var enabled = tracks.Where(t => t.Enabled).ToList();
        if (enabled.Count == 0) return null;

        if (enabled.Count == 1)
        {
            var only = enabled[0];
            return $"[{inputLabel(only.AudioIndex)}]volume={FormatVolume(only.Volume)}[{outLabel}]";
        }

        var sb = new StringBuilder();
        foreach (var t in enabled)
        {
            sb.Append(CultureInfo.InvariantCulture, $"[{inputLabel(t.AudioIndex)}]volume={FormatVolume(t.Volume)}[m{t.AudioIndex}];");
        }

        foreach (var t in enabled)
        {
            sb.Append(CultureInfo.InvariantCulture, $"[m{t.AudioIndex}]");
        }

        sb.Append(CultureInfo.InvariantCulture, $"amix=inputs={enabled.Count}:duration=longest:normalize=0[{outLabel}]");
        return sb.ToString();
    }

    public static string? BuildPreviewGraph(IEnumerable<TrackSetting> tracks) =>
        BuildMix(tracks, i => string.Create(CultureInfo.InvariantCulture, $"aid{i + 1}"), "ao");
}
