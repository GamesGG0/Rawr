using System.Text.Json;
using System.Text.Json.Serialization;
using Rawr.Core.Diagnostics;

namespace Rawr.Core.Scenes;

public enum LayerKind
{
    Image,
    Text,
    Browser,
}

public enum TextAlign
{
    Left,
    Center,
    Right,
}

public sealed class TextSpan
{
    public string Text { get; set; } = string.Empty;

    public string Color { get; set; } = "#FFFFFFFF";

    public bool Bold { get; set; }

    public bool Italic { get; set; }

    public bool Underline { get; set; }

    public bool SameStyle(TextSpan other) =>
        string.Equals(Color, other.Color, StringComparison.OrdinalIgnoreCase) && Bold == other.Bold && Italic == other.Italic && Underline == other.Underline;
}

public sealed class SceneLayer
{
    public string Id { get; set; } = NewId();

    public LayerKind Kind { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool Visible { get; set; } = true;

    public bool Locked { get; set; }

    public double CenterX { get; set; } = 0.5;

    public double CenterY { get; set; } = 0.5;

    public double Width { get; set; } = 400;

    public double Height { get; set; } = 300;

    public double Rotation { get; set; }

    public double Opacity { get; set; } = 1;

    public bool FlipX { get; set; }

    public bool FlipY { get; set; }

    public string? ImagePath { get; set; }

    public string? Url { get; set; }

    public int PageWidth { get; set; } = 800;

    public int PageHeight { get; set; } = 600;

    public string? Css { get; set; }

    public List<TextSpan> Spans { get; set; } = [];

    public string FontFamily { get; set; } = "Segoe UI";

    public double FontSize { get; set; } = 72;

    public TextAlign Align { get; set; } = TextAlign.Center;

    public string OutlineColor { get; set; } = "#FF000000";

    public double OutlineWidth { get; set; }

    public bool Shadow { get; set; }

    public string? BackgroundColor { get; set; }

    [JsonIgnore]
    public string PlainText => string.Concat(Spans.Select(s => s.Text));

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    public SceneLayer Clone() => JsonSerializer.Deserialize<SceneLayer>(JsonSerializer.Serialize(this, SceneDocument.Json), SceneDocument.Json)!;
}

public sealed class SceneDocument
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public bool Enabled { get; set; } = true;

    public List<SceneLayer> Layers { get; set; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public static SceneDocument FromJson(string json) => JsonSerializer.Deserialize<SceneDocument>(json, Json) ?? new SceneDocument();

    public static SceneDocument Load(string path)
    {
        try
        {
            return File.Exists(path) ? FromJson(File.ReadAllText(path)) : new SceneDocument();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn($"Could not read the scene ({ex.Message}); starting with an empty one");
            return new SceneDocument();
        }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            File.WriteAllText(temp, ToJson());
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not save the scene: {ex.Message}");
        }
    }
}

public readonly record struct CanvasBox(double X, double Y, double Width, double Height)
{
    public double Left => X - Width / 2;

    public double Top => Y - Height / 2;
}

public static class SceneGeometry
{
    public const double ReferenceHeight = 1080;

    public static double ReferenceWidth(double canvasWidth, double canvasHeight) =>
        canvasHeight <= 0 ? ReferenceHeight * 16 / 9 : ReferenceHeight * canvasWidth / canvasHeight;

    public static CanvasBox ToCanvas(SceneLayer layer, double canvasWidth, double canvasHeight)
    {
        var k = canvasHeight / ReferenceHeight;
        return new CanvasBox(layer.CenterX * canvasWidth, layer.CenterY * canvasHeight, layer.Width * k, layer.Height * k);
    }

    public static void FromCanvas(SceneLayer layer, CanvasBox box, double canvasWidth, double canvasHeight)
    {
        var k = canvasHeight / ReferenceHeight;
        layer.CenterX = canvasWidth <= 0 ? 0.5 : box.X / canvasWidth;
        layer.CenterY = canvasHeight <= 0 ? 0.5 : box.Y / canvasHeight;
        layer.Width = Math.Max(1, box.Width / k);
        layer.Height = Math.Max(1, box.Height / k);
    }

    public static (double Width, double Height) Fit(double width, double height, double referenceWidth, double fraction)
    {
        if (width <= 0 || height <= 0) return (400, 300);
        var scale = Math.Min(1, Math.Min(referenceWidth * fraction / width, ReferenceHeight * fraction / height));
        return (width * scale, height * scale);
    }

    public static double NormalizeAngle(double degrees)
    {
        degrees %= 360;
        if (degrees > 180) degrees -= 360;
        if (degrees <= -180) degrees += 360;
        return degrees;
    }
}
