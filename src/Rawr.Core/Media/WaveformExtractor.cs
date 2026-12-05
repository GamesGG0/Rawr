using System.Globalization;
using System.Text;
using Rawr.Core.Diagnostics;
using Rawr.Core.Tools;

namespace Rawr.Core.Media;

public static class WaveformExtractor
{
    public const int SampleRate = 2000;

    private const double SecondsPerSegment = 90;

    public static async Task<float[][]> ExtractAsync(
        string ffmpegPath, MediaInfo media, int buckets = 2400, CancellationToken ct = default, Action<float[][]>? started = null)
    {
        var trackCount = media.AudioTracks.Count;
        if (trackCount == 0 || media.Duration <= 0 || buckets <= 0) return [];

        var peaks = new float[trackCount][];
        for (var i = 0; i < trackCount; i++) peaks[i] = new float[buckets];
        started?.Invoke(peaks);

        var segments = SegmentCount(media.Duration);
        var length = media.Duration / segments;
        var results = await Task.WhenAll(Enumerable.Range(0, segments)
                .Select(s => ExtractSegmentAsync(ffmpegPath, media, peaks, s * length, s == segments - 1 ? null : length, ct)))
            .ConfigureAwait(false);
        return results.Any(ok => ok) ? peaks : [];
    }

    public static int SegmentCount(double duration) =>
        Math.Clamp((int)Math.Ceiling(duration / SecondsPerSegment), 1, Math.Clamp(Environment.ProcessorCount / 2, 1, 6));

    private static async Task<bool> ExtractSegmentAsync(
        string ffmpegPath, MediaInfo media, float[][] peaks, double start, double? length, CancellationToken ct)
    {
        var trackCount = peaks.Length;
        var buckets = peaks[0].Length;
        var graph = new StringBuilder();
        for (var i = 0; i < trackCount; i++)
        {
            graph.Append(CultureInfo.InvariantCulture,
                $"[0:a:{i}]aresample={SampleRate},aformat=sample_fmts=flt:sample_rates={SampleRate}:channel_layouts=mono[w{i}];");
        }

        string outLabel;
        if (trackCount == 1)
        {
            graph.Length--;
            outLabel = "w0";
        }
        else
        {
            for (var i = 0; i < trackCount; i++) graph.Append(CultureInfo.InvariantCulture, $"[w{i}]");
            graph.Append(CultureInfo.InvariantCulture, $"amerge=inputs={trackCount},aformat=sample_fmts=flt[wav]");
            outLabel = "wav";
        }

        var args = new List<string> { "-hide_banner", "-nostdin", "-v", "error" };
        if (start > 0) args.AddRange(["-ss", start.ToString("0.###", CultureInfo.InvariantCulture)]);
        if (length is { } seconds) args.AddRange(["-t", seconds.ToString("0.###", CultureInfo.InvariantCulture)]);
        args.AddRange(["-vn", "-sn", "-dn", "-i", media.FilePath, "-filter_complex", graph.ToString(), "-map", $"[{outLabel}]",
            "-f", "f32le", "-acodec", "pcm_f32le", "-"]);

        var samplesPerBucket = Math.Max(1.0, media.Duration * SampleRate / buckets);
        var frameBytes = 4 * trackCount;
        var leftover = new byte[frameBytes];
        var leftoverCount = 0;
        var frameIndex = (long)Math.Round(start * SampleRate);

        void ProcessFrame(ReadOnlySpan<byte> frame)
        {
            var bucket = (int)(frameIndex / samplesPerBucket);
            if (bucket >= buckets) bucket = buckets - 1;
            for (var ch = 0; ch < trackCount; ch++)
            {
                var v = Math.Abs(BitConverter.ToSingle(frame.Slice(ch * 4, 4)));
                if (v > 1f) v = 1f;
                if (v > peaks[ch][bucket]) peaks[ch][bucket] = v;
            }

            frameIndex++;
        }

        void OnData(ReadOnlySpan<byte> data)
        {
            var offset = 0;
            if (leftoverCount > 0)
            {
                var need = frameBytes - leftoverCount;
                if (data.Length < need)
                {
                    data.CopyTo(leftover.AsSpan(leftoverCount));
                    leftoverCount += data.Length;
                    return;
                }

                data[..need].CopyTo(leftover.AsSpan(leftoverCount));
                ProcessFrame(leftover);
                offset = need;
                leftoverCount = 0;
            }

            while (data.Length - offset >= frameBytes)
            {
                ProcessFrame(data.Slice(offset, frameBytes));
                offset += frameBytes;
            }

            var rest = data.Length - offset;
            if (rest > 0)
            {
                data[offset..].CopyTo(leftover);
                leftoverCount = rest;
            }
        }

        var result = await ProcessRunner.RunBinaryAsync(ffmpegPath, args, OnData, ct).ConfigureAwait(false);
        if (result.ExitCode == 0) return true;
        Log.Warn($"Waveform extraction failed at {start:0.#}s ({result.ExitCode}): {result.StdErr.Trim()}");
        return false;
    }
}
