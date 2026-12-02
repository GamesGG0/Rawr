using Rawr.Core.Editing;
using Rawr.Core.Export;
using Rawr.Core.Media;

namespace Rawr.Core.Tests;

public class EditListTests
{
    [Fact]
    public void SplitRemoveAndSpeed_GiveTheExportedSegments()
    {
        var edits = new EditList();
        edits.Reset(10);
        Assert.True(edits.Split(4));
        Assert.True(edits.Split(6));
        edits.ToggleRemoved(edits.IndexAt(5));
        edits.SetSpeed(edits.IndexAt(8), 2);

        var segments = edits.Segments(1, 9);
        Assert.Equal([new EditSegment(1, 4, 1), new EditSegment(6, 9, 2)], segments);
        Assert.Equal(3 + 1.5, edits.OutputDuration(1, 9), 6);
        Assert.True(edits.HasEdits);
    }

    [Fact]
    public void NeighbouringPartsAtTheSameSpeed_AreOneSegment()
    {
        var edits = new EditList();
        edits.Reset(10);
        edits.Split(3);
        edits.Split(7);
        Assert.Equal([new EditSegment(0, 10)], edits.Segments(0, 10));
        Assert.False(edits.HasEdits);
    }

    [Fact]
    public void PlaybackSkipsRemovedPartsAndStopsAtTheEnd()
    {
        var edits = new EditList();
        edits.Reset(10);
        edits.Split(2);
        edits.Split(5);
        edits.ToggleRemoved(1);

        Assert.Equal(1.5, edits.NextPlayable(1.5, 0, 10));
        Assert.Equal(5, edits.NextPlayable(2.1, 0, 10));
        Assert.Equal(5, edits.NextPlayable(0.2, 5, 10));
        Assert.Null(edits.NextPlayable(9.99, 0, 9));
    }

    [Fact]
    public void SplitsTooCloseToAnEdgeAreIgnored_AndJoinUndoesThem()
    {
        var edits = new EditList();
        edits.Reset(10);
        Assert.False(edits.Split(0.01));
        Assert.True(edits.Split(5));
        Assert.True(edits.JoinAt(5.02, tolerance: 0.1));
        Assert.Single(edits.Parts);
    }

    [Fact]
    public void UndoAndRedo()
    {
        var edits = new EditList();
        edits.Reset(10);
        edits.Split(5);
        edits.ToggleRemoved(0);
        Assert.True(edits.Undo());
        Assert.False(edits.Parts[0].Removed);
        Assert.True(edits.Undo());
        Assert.Single(edits.Parts);
        Assert.True(edits.Redo());
        Assert.Equal(2, edits.Parts.Count);
        Assert.True(edits.CanUndo);
    }

    [Theory]
    [InlineData(1, "")]
    [InlineData(2, ",atempo=2")]
    [InlineData(0.25, ",atempo=0.5,atempo=0.5")]
    [InlineData(200, ",atempo=100,atempo=2")]
    public void AtempoIsChainedOutsideItsRange(double speed, string expected) =>
        Assert.Equal(expected, FfmpegArgsBuilder.Atempo(speed));
}

public sealed class EditedExportTests(ClipFixture fixture) : IClassFixture<ClipFixture>
{
    [Fact]
    public async Task CutsAndSpeed_ProduceTheExpectedLength()
    {
        if (!fixture.Available) return;
        var source = await MediaProbe.ProbeAsync(fixture.Ffprobe!, fixture.ClipPath);
        var output = Path.Combine(fixture.Directory, "edited.mp4");

        await new ClipExporter(fixture.Ffmpeg!).ExportAsync(new ExportRequest
        {
            Source = source,
            OutputPath = output,
            Start = 0.5,
            End = 7.5,
            Segments = [new EditSegment(0.5, 1.5), new EditSegment(2, 4, 2), new EditSegment(5, 7, 0.5)],
            Tracks = [new(0, true, 1, "Juego"), new(1, true, 0.5, "Micro")],
            AudioMode = AudioExportMode.MixPlusSeparateTracks,
            Encoder = EncoderDetector.Libx264,
        });

        var info = await MediaProbe.ProbeAsync(fixture.Ffprobe!, output);
        Assert.Equal(6.0, info.Duration, 1);
        Assert.Equal(3, info.AudioTracks.Count);
        Assert.Equal(30, info.Video!.FrameRate, 0);
    }
}
