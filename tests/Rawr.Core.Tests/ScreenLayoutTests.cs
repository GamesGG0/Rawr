using Rawr.Core.Settings;

namespace Rawr.Core.Tests;

public class ScreenLayoutTests
{
    private static readonly ScreenSource A = new(@"\\.\DISPLAY1", 1920, 1080);
    private static readonly ScreenSource B = new(@"\\.\DISPLAY2", 1920, 1080);

    [Fact]
    public void OneScreen_IsJustThatScreen()
    {
        var layout = ScreenLayout.Compute([A], ScreenArrangement.SideBySide, 1080);
        Assert.Equal((1920, 1080, 1920, 1080), (layout.Width, layout.Height, layout.OutputWidth, layout.OutputHeight));
        Assert.False(layout.LimitedByEncoder);
    }

    [Fact]
    public void SideBySide_DoublesTheWidth()
    {
        var layout = ScreenLayout.Compute([A, B], ScreenArrangement.SideBySide, 1080);
        Assert.Equal((3840, 1080), (layout.OutputWidth, layout.OutputHeight));
        Assert.Equal(1920, layout.Screens[1].X);
        Assert.Equal(0, layout.Screens[1].Y);
    }

    [Fact]
    public void Stacked_DoublesTheHeight_And720pScalesEachScreen()
    {
        var layout = ScreenLayout.Compute([A, B], ScreenArrangement.Stacked, 720);
        Assert.Equal((1920, 2160), (layout.Width, layout.Height));
        Assert.Equal((1280, 1440), (layout.OutputWidth, layout.OutputHeight));
        Assert.Equal(1080, layout.Screens[1].Y);
    }

    [Fact]
    public void DifferentSizes_AlignTopLeft_AndTheCanvasCoversBoth()
    {
        var big = new ScreenSource(@"\\.\DISPLAY3", 2560, 1440);
        var layout = ScreenLayout.Compute([big, A], ScreenArrangement.SideBySide, 0);
        Assert.Equal((4480, 1440), (layout.Width, layout.Height));
    }

    [Fact]
    public void TooBigForTheEncoder_IsScaledDown()
    {
        var big = new ScreenSource(@"\\.\DISPLAY3", 2560, 1440);
        var layout = ScreenLayout.Compute([big, big], ScreenArrangement.SideBySide, 0);
        Assert.True(layout.LimitedByEncoder);
        Assert.True(layout.OutputWidth <= ScreenLayout.MaxSide);
        Assert.True((long)layout.OutputWidth * layout.OutputHeight <= ScreenLayout.MaxArea);
        Assert.Equal(0, layout.OutputWidth % 2);
        Assert.Equal(0, layout.OutputHeight % 2);
    }
}
