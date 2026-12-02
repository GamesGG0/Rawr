using System.Globalization;
using System.Text;
using Rawr.Core.Diagnostics;
using Rawr.Core.Tools;

namespace Rawr.Core.Media;

public static class WaveformExtractor
{
    public const int SampleRate = 2000;

    public static async Task<float[][]> ExtractAsync(
        string ffmpegPath, MediaInfo media, int buckets = 2400, CancellationToken ct = default)
    {
        var trackCount = media.AudioTracks.Count;
        if (trackCount == 0 || media.Duration <= 0 || buckets <= 0) return [];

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

        string[] args =
        [
            "-hide_banner", "-nostdin", "-v", "error",
            "-i", media.FilePath,
            "-filter_complex", graph.ToString(),
            "-map", $"[{outLabel}]",
            "-f", "f32le", "-acodec", "pcm_f32le", "-",
        ];

        var peaks = new float[trackCount][];
        for (var i = 0; i < trackCount; i++) peaks[i] = new float[buckets];

        var samplesPerBucket = Math.Max(1.0, media.Duration * SampleRate / buckets);
        var frameBytes = 4 * trackCount;
        var leftover = new byte[frameBytes];
        var leftoverCount = 0;
        long frameIndex = 0;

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
        if (result.ExitCode != 0)
        {
            Log.Warn($"Waveform extraction failed ({result.ExitCode}): {result.StdErr.Trim()}");
            return [];
        }

        return peaks;
    }
}
