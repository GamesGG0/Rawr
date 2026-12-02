using System.Globalization;
using Rawr.Core.Export;
using Rawr.Core.Media;

namespace Rawr.Core.Tests;

public class AudioMixGraphTests
{
    [Fact]
    public void NoEnabledTracks_ReturnsNull()
    {
        var graph = AudioMixGraph.BuildPreviewGraph([new TrackSetting(0, false, 1, "A")]);
        Assert.Null(graph);
    }

    [Fact]
    public void SingleTrack_AppliesVolumeOnly()
    {
        var graph = AudioMixGraph.BuildPreviewGraph([new TrackSetting(0, true, 0.5, "A"), new TrackSetting(1, false, 1, "B")]);
        Assert.Equal("[aid1]volume=0.5[ao]", graph);
    }

    [Fact]
    public void SeveralTracks_SkipDisabledAndSumWithoutNormalizing()
    {
        var graph = AudioMixGraph.BuildMix(
            [new TrackSetting(0, true, 1, "A"), new TrackSetting(1, false, 1, "B"), new TrackSetting(2, true, 1.25, "C")],
            i => $"0:a:{i}",
            "aout");

        Assert.Equal("[0:a:0]volume=1[m0];[0:a:2]volume=1.25[m2];[m0][m2]amix=inputs=2:duration=longest:normalize=0[aout]", graph);
    }

    [Fact]
    public void Volumes_UseInvariantCulture_EvenOnSpanishSystems()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("es-ES");
            var graph = AudioMixGraph.BuildPreviewGraph([new TrackSetting(0, true, 0.75, "A")]);
            Assert.Contains("volume=0.75", graph);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}

public class FfmpegArgsBuilderTests
{
    private static MediaInfo Media(int audioTracks = 3, string path = @"C:\clips\clip.mp4") => new()
    {
        FilePath = path,
        Duration = 20,
        Video = new VideoStreamInfo(1920, 1080, 60, "h264", "yuv420p", null),
        AudioTracks = Enumerable.Range(0, audioTracks)
            .Select(i => new AudioStreamInfo(i, i + 1, "aac", 2, 48000, $"T{i + 1}", null))
            .ToList(),
    };

    private static ExportRequest Request(
        AudioExportMode audio = AudioExportMode.MixToSingleTrack,
        VideoExportMode video = VideoExportMode.Precise,
        params TrackSetting[] tracks) => new()
    {
        Source = Media(),
        OutputPath = @"C:\clips\out.mp4",
        Start = 2.5,
        End = 7.25,
        Tracks = tracks.Length > 0 ? tracks : [new(0, true, 1, "T1"), new(1, true, 0.5, "T2"), new(2, false, 1, "T3")],
        AudioMode = audio,
        VideoMode = video,
        Encoder = EncoderDetector.Libx264,
    };

    [Fact]
    public void Trims_WithInputSeekAndDuration()
    {
        var args = FfmpegArgsBuilder.Build(Request());
        Assert.Equal("2.500", args[args.IndexOf("-ss") + 1]);
        Assert.Equal("4.750", args[args.IndexOf("-t") + 1]);
        Assert.True(args.IndexOf("-ss") < args.IndexOf("-i"), "-ss must come before -i (input seeking)");
    }

    [Fact]
    public void MixMode_ProducesOneAudioTrack()
    {
        var args = FfmpegArgsBuilder.Build(Request());
        Assert.Single(args, a => a == "[aout]");
        Assert.DoesNotContain(args, a => a.Contains("0:a:2", StringComparison.Ordinal));
        Assert.Contains("libx264", args);
    }

    [Fact]
    public void SeparateMode_AddsMixPlusEachEnabledTrack()
    {
        var args = FfmpegArgsBuilder.Build(Request(AudioExportMode.MixPlusSeparateTracks));
        var maps = args.Where((a, i) => i > 0 && args[i - 1] == "-map").ToList();
        Assert.Equal(new[] { "0:v:0", "[aout]", "[s0]", "[s1]" }, maps);
        Assert.Contains("title=Mezcla", args);
        Assert.Contains("title=T2", args);
    }

    [Fact]
    public void FastMode_CopiesVideo()
    {
        var args = FfmpegArgsBuilder.Build(Request(video: VideoExportMode.FastCopy));
        Assert.Equal("copy", args[args.IndexOf("-c:v") + 1]);
    }

    [Fact]
    public void AllTracksDisabled_DropsAudio()
    {
        var args = FfmpegArgsBuilder.Build(Request(tracks: [new TrackSetting(0, false, 1, "T1")]));
        Assert.Contains("-an", args);
        Assert.DoesNotContain("-filter_complex", args);
    }

    [Fact]
    public void AmdH264_UsesTheObsConfigurationThatDoesNotHang()
    {
        var request = Request().With(new VideoEncoder("h264_amf", VideoCodecFamily.H264, EncoderVendor.Amd));
        var args = FfmpegArgsBuilder.Build(request);
        Assert.Equal("high", args[args.IndexOf("-profile") + 1]);
        Assert.Equal("cabac", args[args.IndexOf("-coder") + 1]);
        Assert.Equal("0", args[args.IndexOf("-bf") + 1]);
        Assert.Equal("nv12", args[args.IndexOf("-pix_fmt") + 1]);
    }

    [Fact]
    public void AmdEncoder_UsesConstantQp()
    {
        var request = Request().With(new VideoEncoder("hevc_amf", VideoCodecFamily.Hevc, EncoderVendor.Amd));
        var args = FfmpegArgsBuilder.Build(request);
        Assert.Equal("cqp", args[args.IndexOf("-rc") + 1]);
        Assert.Equal("18", args[args.IndexOf("-qp_i") + 1]);
    }
}

public class EncoderSelectionTests
{
    private static readonly VideoEncoder HevcAmf = new("hevc_amf", VideoCodecFamily.Hevc, EncoderVendor.Amd);
    private static readonly VideoEncoder H264Nvenc = new("h264_nvenc", VideoCodecFamily.H264, EncoderVendor.Nvidia);

    [Fact]
    public void PrefersSameCodecOnGpu()
    {
        Assert.Equal(H264Nvenc, EncoderDetector.Choose([EncoderDetector.Libx264, H264Nvenc], VideoCodecFamily.H264));
    }

    [Fact]
    public void H264Source_WithOnlyHevcOnGpu_StaysH264OnCpu()
    {
        var chosen = EncoderDetector.Choose([HevcAmf, EncoderDetector.Libx264, EncoderDetector.Libx265], VideoCodecFamily.H264);
        Assert.Equal(EncoderDetector.Libx264, chosen);
    }

    [Fact]
    public void SoftwareFallback_KeepsCodecFamily()
    {
        Assert.Equal(EncoderDetector.Libx265, EncoderDetector.SoftwareFallback([EncoderDetector.Libx264, EncoderDetector.Libx265], HevcAmf));
    }

    [Theory]
    [InlineData(@"pci\ven_1002&dev_67df", EncoderVendor.Amd)]
    [InlineData(@"PCI\VEN_10DE&DEV_2504", EncoderVendor.Nvidia)]
    [InlineData(@"pci\ven_8086&dev_9bc5", EncoderVendor.Intel)]
    public void RecognizesGpuVendorsFromDeviceIds(string deviceId, EncoderVendor expected)
    {
        Assert.Equal(expected, EncoderDetector.VendorFromDeviceId(deviceId));
    }

    [Theory]
    [InlineData(@"FL2000\IDDCX")]
    [InlineData(null)]
    public void IgnoresAdaptersWithoutEncoders(string? deviceId)
    {
        Assert.Null(EncoderDetector.VendorFromDeviceId(deviceId));
    }

    [Fact]
    public void ParsesFfmpegEncoderListing()
    {
        const string listing = """
            Encoders:
             V..... = Video
             ------
             V....D libx264              libx264 H.264 / AVC
             V....D hevc_amf             AMD AMF HEVC encoder (codec hevc)
             A....D aac                  AAC (Advanced Audio Coding)
            """;
        var names = EncoderDetector.ParseEncoderNames(listing);
        Assert.Contains("libx264", names);
        Assert.Contains("hevc_amf", names);
        Assert.Contains("aac", names);
    }
}

public class MediaProbeParseTests
{
    [Fact]
    public void ReadsTracksTitlesAndIgnoresGenericHandlers()
    {
        const string json = """
            {
              "streams": [
                { "index": 0, "codec_type": "video", "codec_name": "h264", "width": 1920, "height": 1080,
                  "avg_frame_rate": "60/1", "pix_fmt": "yuv420p" },
                { "index": 1, "codec_type": "audio", "codec_name": "aac", "channels": 2, "sample_rate": "48000",
                  "tags": { "handler_name": "SoundHandler", "name": "Juego" } },
                { "index": 2, "codec_type": "audio", "codec_name": "aac", "channels": 1, "sample_rate": "48000",
                  "tags": { "handler_name": "SoundHandler", "language": "und" } },
                { "index": 3, "codec_type": "audio", "codec_name": "opus", "channels": 2, "sample_rate": "48000",
                  "tags": { "title": "Discord" } }
              ],
              "format": { "duration": "20.016000", "format_name": "mov,mp4,m4a,3gp,3g2,mj2" }
            }
            """;

        var info = MediaProbe.Parse(@"C:\nope\clip.mp4", json);

        Assert.Equal(20.016, info.Duration, 3);
        Assert.Equal(60, info.Video!.FrameRate);
        Assert.Equal(3, info.AudioTracks.Count);
        Assert.Equal("Juego", info.AudioTracks[0].Title);
        Assert.Null(info.AudioTracks[1].Title);
        Assert.Null(info.AudioTracks[1].Language);
        Assert.Equal("Discord", info.AudioTracks[2].Title);
        Assert.Equal(2, info.AudioTracks[2].Index);
    }
}

public class OutputPathsTests
{
    [Fact]
    public void NewCopyPath_AddsSuffixAndAvoidsCollisions()
    {
        var dir = Directory.CreateTempSubdirectory("rawr-paths-").FullName;
        try
        {
            var source = Path.Combine(dir, "clip.mkv");
            var first = OutputPaths.NewCopyPath(source);
            Assert.Equal(Path.Combine(dir, "clip (editado).mkv"), first);

            File.WriteAllText(first, "x");
            Assert.Equal(Path.Combine(dir, "clip (editado 2).mkv"), OutputPaths.NewCopyPath(source));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void UnsupportedContainers_BecomeMp4()
    {
        Assert.Equal(".mp4", OutputPaths.OutputExtension("replay.flv"));
        Assert.Equal(".mov", OutputPaths.OutputExtension("replay.MOV"));
    }
}
