using Rawr.Core.Scenes;

namespace Rawr.Core.Tests;

public class SceneTests
{
    [Fact]
    public void Scene_RoundTripsThroughDisk_WithColouredTextPieces()
    {
        var folder = Directory.CreateTempSubdirectory("rawr-scene-").FullName;
        try
        {
            var path = Path.Combine(folder, "scene.json");
            var scene = new SceneDocument
            {
                Layers =
                {
                    new SceneLayer { Kind = LayerKind.Image, Name = "Marco", ImagePath = @"C:\frame.png", Rotation = 12, Opacity = 0.5, FlipX = true },
                    new SceneLayer
                    {
                        Kind = LayerKind.Text,
                        Name = "Título",
                        Spans =
                        [
                            new TextSpan { Text = "Hola ", Color = "#FFFFFFFF", Bold = true },
                            new TextSpan { Text = "Rawr", Color = "#FFFF4F8B", Italic = true, Underline = true },
                        ],
                        OutlineWidth = 4,
                        BackgroundColor = "#80000000",
                    },
                    new SceneLayer { Kind = LayerKind.Browser, Url = "https://streamkit.discord.com/overlay/voice/1/2", PageWidth = 312, PageHeight = 600 },
                },
            };
            scene.Save(path);
            Assert.Contains("\"Kind\": \"Text\"", File.ReadAllText(path));

            var loaded = SceneDocument.Load(path);
            Assert.Equal(scene.ToJson(), loaded.ToJson());
            Assert.Equal("Hola Rawr", loaded.Layers[1].PlainText);
            Assert.Equal("#FFFF4F8B", loaded.Layers[1].Spans[1].Color);
            Assert.True(loaded.Layers[1].Spans[1].Underline);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void BrokenOrMissingScene_LoadsEmpty()
    {
        var folder = Directory.CreateTempSubdirectory("rawr-scene-").FullName;
        try
        {
            var path = Path.Combine(folder, "scene.json");
            Assert.Empty(SceneDocument.Load(path).Layers);
            File.WriteAllText(path, "{ not json");
            Assert.Empty(SceneDocument.Load(path).Layers);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 720)]
    [InlineData(3840, 1080)]
    public void LayerKeepsItsPlaceAndShape_OnAnyCanvas(double width, double height)
    {
        var layer = new SceneLayer { CenterX = 0.75, CenterY = 0.25, Width = 400, Height = 300 };
        var box = SceneGeometry.ToCanvas(layer, width, height);

        Assert.Equal(width * 0.75, box.X, 3);
        Assert.Equal(height * 0.25, box.Y, 3);
        Assert.Equal(400.0 / 300, box.Width / box.Height, 6);
        Assert.Equal(300 * height / 1080, box.Height, 3);

        var copy = new SceneLayer();
        SceneGeometry.FromCanvas(copy, box, width, height);
        Assert.Equal(layer.CenterX, copy.CenterX, 6);
        Assert.Equal(layer.CenterY, copy.CenterY, 6);
        Assert.Equal(layer.Width, copy.Width, 6);
        Assert.Equal(layer.Height, copy.Height, 6);
    }

    [Fact]
    public void Fit_ShrinksBigPicturesButKeepsSmallOnes()
    {
        var referenceWidth = SceneGeometry.ReferenceWidth(1920, 1080);
        Assert.Equal(1920, referenceWidth, 6);
        Assert.Equal((200.0, 100.0), SceneGeometry.Fit(200, 100, referenceWidth, 0.8));

        var (w, h) = SceneGeometry.Fit(4000, 2000, referenceWidth, 0.8);
        Assert.Equal(2.0, w / h, 6);
        Assert.True(w <= referenceWidth * 0.8 + 0.001 && h <= 1080 * 0.8 + 0.001);
    }

    [Theory]
    [InlineData(190, -170)]
    [InlineData(-190, 170)]
    [InlineData(540, 180)]
    [InlineData(-180, 180)]
    [InlineData(45, 45)]
    public void Angles_StayBetweenMinus180And180(double input, double expected) =>
        Assert.Equal(expected, SceneGeometry.NormalizeAngle(input), 6);

    [Fact]
    public void ClonedLayer_IsIndependent()
    {
        var layer = new SceneLayer { Kind = LayerKind.Text, Spans = [new TextSpan { Text = "a" }] };
        var copy = layer.Clone();
        copy.Spans[0].Text = "b";
        Assert.Equal("a", layer.Spans[0].Text);
        Assert.Equal(layer.Id, copy.Id);
    }
}
