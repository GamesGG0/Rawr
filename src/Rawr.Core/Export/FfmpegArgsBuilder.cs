using System.Globalization;
using System.Text;
using Rawr.Core.Editing;
using Rawr.Core.Localization;

namespace Rawr.Core.Export;

public static class FfmpegArgsBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string MixTrackTitle => Loc.T("track.mix");

    public static bool IsMixTrackTitle(string? title) => TrackNames.IsMix(title);

    public static List<string> Build(ExportRequest r, double? keyframe = null)
    {
        if (r.IsEdited) return BuildEdited(r);
        var src = r.Source;
        var start = Math.Max(0, keyframe ?? r.Start);
        var end = r.End > 0 ? r.End : src.Duration;
        if (src.Duration > 0) end = Math.Min(end, src.Duration);
        var duration = Math.Max(0.05, end - start);

        var enabled = r.Tracks
            .Where(t => t.Enabled && t.AudioIndex >= 0 && t.AudioIndex < src.AudioTracks.Count)
            .ToList();
        var hasVideo = src.Video is not null;
        if (!hasVideo && enabled.Count == 0)
        {
            throw new ExportException(Loc.T("core.nothingToExport"));
        }

        var args = new List<string>
        {
            "-hide_banner", "-nostdin", "-y", "-v", "error", "-progress", "pipe:1", "-nostats",
            "-ss", Seconds(start),
            "-i", src.FilePath,
            "-t", Seconds(duration),
        };

        if (hasVideo) args.AddRange(["-map", "0:v:0"]);

        var audioOutputs = new List<(string Label, string Title)>();
        if (enabled.Count > 0)
        {
            string graph;
            if (r.AudioMode == AudioExportMode.MixPlusSeparateTracks && enabled.Count > 1)
            {
                var sb = new StringBuilder();
                foreach (var t in enabled)
                {
                    sb.Append(Inv, $"[0:a:{t.AudioIndex}]volume={AudioMixGraph.FormatVolume(t.Volume)},asplit=2[m{t.AudioIndex}][s{t.AudioIndex}];");
                }

                foreach (var t in enabled) sb.Append(Inv, $"[m{t.AudioIndex}]");
                sb.Append(Inv, $"amix=inputs={enabled.Count}:duration=longest:normalize=0[aout]");
                graph = sb.ToString();

                audioOutputs.Add(("aout", MixTrackTitle));
                foreach (var t in enabled) audioOutputs.Add(($"s{t.AudioIndex}", t.Title));
            }
            else
            {
                graph = AudioMixGraph.BuildMix(enabled, i => string.Create(Inv, $"0:a:{i}"), "aout")!;
                audioOutputs.Add(("aout", enabled.Count == 1 ? enabled[0].Title : MixTrackTitle));
            }

            args.AddRange(["-filter_complex", graph]);
            foreach (var output in audioOutputs) args.AddRange(["-map", $"[{output.Label}]"]);
        }

        if (hasVideo)
        {
            if (r.VideoMode == VideoExportMode.FastCopy)
            {
                args.AddRange(["-c:v", "copy"]);
            }
            else
            {
                args.AddRange(VideoEncoderArgs(r));
            }
        }

        AppendOutput(args, r, audioOutputs);
        return args;
    }

    private static List<string> BuildEdited(ExportRequest r)
    {
        var src = r.Source;
        var segments = r.Segments!.Where(s => s.End - s.Start > 0.001).ToList();
        if (segments.Count == 0) throw new ExportException(Loc.T("core.nothingToExport"));

        var enabled = r.Tracks
            .Where(t => t.Enabled && t.AudioIndex >= 0 && t.AudioIndex < src.AudioTracks.Count)
            .ToList();
        var hasVideo = src.Video is not null;
        if (!hasVideo && enabled.Count == 0) throw new ExportException(Loc.T("core.nothingToExport"));

        var origin = segments[0].Start;
        var span = segments[^1].End - origin;
        var args = new List<string>
        {
            "-hide_banner", "-nostdin", "-y", "-v", "error", "-progress", "pipe:1", "-nostats",
            "-ss", Seconds(origin), "-i", src.FilePath, "-t", Seconds(span),
        };

        var n = segments.Count;
        var retimed = segments.Any(s => Math.Abs(s.Speed - 1) > 1e-9);
        var graph = new StringBuilder();

        if (hasVideo)
        {
            AppendSplit(graph, "0:v:0", "split", "v", n);
            for (var i = 0; i < n; i++)
            {
                var (a, b, speed) = Relative(segments[i], origin);
                var from = n == 1 ? "0:v:0" : string.Create(Inv, $"v{i}");
                graph.Append(Inv, $"[{from}]trim=start={Seconds(a)}:end={Seconds(b)},setpts={Pts(speed)}[vs{i}];");
            }

            for (var i = 0; i < n; i++) graph.Append(Inv, $"[vs{i}]");
            graph.Append(Inv, $"concat=n={n}:v=1:a=0");
            if (retimed) graph.Append(Inv, $",fps={FrameRate(src)}");
            graph.Append("[vout];");
        }

        foreach (var t in enabled)
        {
            var input = string.Create(Inv, $"0:a:{t.AudioIndex}");
            AppendSplit(graph, input, "asplit", string.Create(Inv, $"a{t.AudioIndex}_"), n);
            for (var i = 0; i < n; i++)
            {
                var (a, b, speed) = Relative(segments[i], origin);
                var from = n == 1 ? input : string.Create(Inv, $"a{t.AudioIndex}_{i}");
                graph.Append(Inv, $"[{from}]atrim=start={Seconds(a)}:end={Seconds(b)},asetpts=PTS-STARTPTS{Atempo(speed)}[as{t.AudioIndex}_{i}];");
            }

            for (var i = 0; i < n; i++) graph.Append(Inv, $"[as{t.AudioIndex}_{i}]");
            graph.Append(Inv, $"concat=n={n}:v=0:a=1[e{t.AudioIndex}];");
        }

        var audioOutputs = new List<(string Label, string Title)>();
        if (enabled.Count > 0)
        {
            if (r.AudioMode == AudioExportMode.MixPlusSeparateTracks && enabled.Count > 1)
            {
                foreach (var t in enabled)
                {
                    graph.Append(Inv, $"[e{t.AudioIndex}]volume={AudioMixGraph.FormatVolume(t.Volume)},asplit=2[m{t.AudioIndex}][s{t.AudioIndex}];");
                }

                foreach (var t in enabled) graph.Append(Inv, $"[m{t.AudioIndex}]");
                graph.Append(Inv, $"amix=inputs={enabled.Count}:duration=longest:normalize=0[aout]");
                audioOutputs.Add(("aout", MixTrackTitle));
                foreach (var t in enabled) audioOutputs.Add((string.Create(Inv, $"s{t.AudioIndex}"), t.Title));
            }
            else
            {
                graph.Append(AudioMixGraph.BuildMix(enabled, i => string.Create(Inv, $"e{i}"), "aout"));
                audioOutputs.Add(("aout", enabled.Count == 1 ? enabled[0].Title : MixTrackTitle));
            }
        }

        args.AddRange(["-filter_complex", graph.ToString().TrimEnd(';')]);
        if (hasVideo) args.AddRange(["-map", "[vout]"]);
        foreach (var output in audioOutputs) args.AddRange(["-map", $"[{output.Label}]"]);
        if (hasVideo) args.AddRange(VideoEncoderArgs(r));
        AppendOutput(args, r, audioOutputs);
        return args;
    }

    private static (double Start, double End, double Speed) Relative(EditSegment s, double origin) =>
        (Math.Max(0, s.Start - origin), Math.Max(0, s.End - origin), Math.Clamp(s.Speed, EditList.MinSpeed, EditList.MaxSpeed));

    private static void AppendSplit(StringBuilder graph, string input, string filter, string prefix, int count)
    {
        if (count < 2) return;
        graph.Append(Inv, $"[{input}]{filter}={count}");
        for (var i = 0; i < count; i++) graph.Append(Inv, $"[{prefix}{i}]");
        graph.Append(';');
    }

    private static string Pts(double speed) =>
        Math.Abs(speed - 1) < 1e-9 ? "PTS-STARTPTS" : string.Create(Inv, $"(PTS-STARTPTS)/{speed:0.####}");

    internal static string Atempo(double speed)
    {
        if (Math.Abs(speed - 1) < 1e-9) return string.Empty;
        var sb = new StringBuilder();
        var left = speed;
        while (left < 0.5)
        {
            sb.Append(",atempo=0.5");
            left /= 0.5;
        }

        while (left > 100)
        {
            sb.Append(",atempo=100");
            left /= 100;
        }

        sb.Append(Inv, $",atempo={left:0.######}");
        return sb.ToString();
    }

    private static string FrameRate(Media.MediaInfo src)
    {
        var fps = src.Video is { FrameRate: > 1 and < 1000 } video ? video.FrameRate : 30;
        return fps.ToString("0.###", Inv);
    }

    private static void AppendOutput(List<string> args, ExportRequest r, List<(string Label, string Title)> audioOutputs)
    {
        if (audioOutputs.Count > 0)
        {
            args.AddRange(["-c:a", "aac", "-b:a", string.Create(Inv, $"{r.AudioBitrateKbps}k")]);
            for (var i = 0; i < audioOutputs.Count; i++)
            {
                args.AddRange([string.Create(Inv, $"-metadata:s:a:{i}"), $"title={audioOutputs[i].Title}"]);
                args.AddRange([string.Create(Inv, $"-disposition:a:{i}"), i == 0 ? "default" : "0"]);
            }
        }
        else
        {
            args.Add("-an");
        }

        args.AddRange(["-map_metadata", "0", "-map_chapters", "-1", "-sn", "-dn", "-max_muxing_queue_size", "4096"]);

        var ext = Path.GetExtension(r.OutputPath).ToLowerInvariant();
        if (ext is ".mp4" or ".mov" or ".m4v") args.AddRange(["-movflags", "+faststart"]);

        args.Add(r.OutputPath);
    }

    public static string Seconds(double seconds) => seconds.ToString("0.000", Inv);

    internal static int QualityValue(VideoEncoder encoder, ExportQuality quality)
    {
        var q = quality switch
        {
            ExportQuality.High => 18,
            ExportQuality.Normal => 23,
            _ => 28,
        };

        return encoder.Vendor switch
        {
            EncoderVendor.Nvidia => q + 1,
            EncoderVendor.Intel => q + 2,
            _ => q,
        };
    }

    public static List<string> EncoderTuningArgs(VideoEncoder encoder, int q)
    {
        string Q(int value) => value.ToString(Inv);

        switch (encoder.Vendor)
        {
            case EncoderVendor.Amd when encoder.Family == VideoCodecFamily.H264:
                return
                [
                    "-usage", "transcoding", "-profile", "high", "-coder", "cabac", "-quality", "speed",
                    "-bf", "0", "-preanalysis", "0", "-rc", "cqp", "-qp_i", Q(q), "-qp_p", Q(q),
                ];
            case EncoderVendor.Amd:
                var amfQp = encoder.Family == VideoCodecFamily.Av1 ? q * 4 + 10 : q;
                return ["-quality", "quality", "-rc", "cqp", "-qp_i", Q(amfQp), "-qp_p", Q(amfQp)];
            case EncoderVendor.Nvidia:
                return ["-preset", "p5", "-tune", "hq", "-rc", "vbr", "-cq", Q(q), "-b:v", "0"];
            case EncoderVendor.Intel:
                return ["-preset", "slower", "-global_quality", Q(q)];
        }

        return encoder.Name switch
        {
            "libx265" => ["-preset", "fast", "-crf", Q(q + 2), "-x265-params", "log-level=error"],
            "libsvtav1" => ["-preset", "8", "-crf", Q(q + 12)],
            _ => ["-preset", "veryfast", "-crf", Q(q)],
        };
    }

    public static string PixelFormat8Bit(VideoEncoder encoder) =>
        encoder.Vendor == EncoderVendor.Amd ? "nv12" : "yuv420p";

    private static List<string> VideoEncoderArgs(ExportRequest r)
    {
        var encoder = r.Encoder
            ?? throw new ExportException(Loc.T("core.noPreciseEncoder"));
        var q = QualityValue(encoder, r.Quality);

        var list = new List<string> { "-c:v", encoder.Name };
        list.AddRange(EncoderTuningArgs(encoder, q));

        var fps = r.Source.Video?.FrameRate ?? 30;
        var gop = (int)Math.Clamp(Math.Round(fps * 2), 10, 600);
        list.AddRange(["-g", gop.ToString(Inv)]);

        var tenBit = r.Source.Video?.PixelFormat?.Contains("10", StringComparison.Ordinal) == true;
        if (tenBit && encoder.Family != VideoCodecFamily.H264)
        {
            list.AddRange(["-pix_fmt", encoder.IsHardware ? "p010le" : "yuv420p10le"]);
        }
        else
        {
            list.AddRange(["-pix_fmt", PixelFormat8Bit(encoder)]);
        }

        return list;
    }
}
