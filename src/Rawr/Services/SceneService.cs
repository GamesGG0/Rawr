using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rawr.Core.Diagnostics;
using Rawr.Core.Localization;
using Rawr.Core.Scenes;
using Rawr.Recorder;
using Rawr.Scenes;

namespace Rawr.Services;

public sealed class SceneService
{
    private readonly Dispatcher _ui;
    private readonly string _path;
    private readonly string _imagesFolder;
    private readonly string _cacheFolder;
    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];
    private readonly DispatcherTimer _saveTimer;
    private string _committed;
    private bool _pushPending;
    private bool _pushRunning;
    private HashSet<string> _usedRenders = new(StringComparer.OrdinalIgnoreCase);

    public SceneService(Dispatcher ui, string settingsFolder)
    {
        _ui = ui;
        var folder = Path.Combine(settingsFolder, "scene");
        _path = Path.Combine(settingsFolder, "scene.json");
        _imagesFolder = Path.Combine(folder, "images");
        _cacheFolder = Path.Combine(folder, "cache");
        Document = SceneDocument.Load(_path);
        foreach (var text in Document.Layers.Where(l => l.Kind == LayerKind.Text)) MeasureText(text);
        _committed = Document.ToJson();
        _saveTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Background, (_, _) => SaveNow(), ui) { IsEnabled = false };
        ClearCache();
        PruneImages();
    }

    public SceneDocument Document { get; private set; }

    public IReadOnlyList<SceneLayer> Layers => Document.Layers;

    public event Action? StructureChanged;

    public event Action? HistoryChanged;

    public RecorderService? Recorder { get; set; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public (double Width, double Height) Canvas
    {
        get
        {
            if (Recorder is { } recorder)
            {
                var (w, h) = recorder.CanvasSize;
                return (w, h);
            }

            var layout = RecorderService.Layout(App.Instance.Settings.Recorder);
            return (layout.Width, layout.Height);
        }
    }

    public double ReferenceWidth
    {
        get
        {
            var (w, h) = Canvas;
            return SceneGeometry.ReferenceWidth(w, h);
        }
    }

    public bool Enabled
    {
        get => Document.Enabled;
        set
        {
            if (Document.Enabled == value) return;
            Document.Enabled = value;
            Commit();
        }
    }

    public SceneLayer AddText()
    {
        var layer = new SceneLayer
        {
            Kind = LayerKind.Text,
            Name = Loc.T("scene.layer.text"),
            Spans = [new TextSpan { Text = Loc.T("scene.text.default"), Color = "#FFFFFFFF", Bold = true }],
            FontSize = 80,
            OutlineWidth = 4,
            Shadow = true,
        };
        FitText(layer);
        return Add(layer);
    }

    public SceneLayer AddBrowser()
    {
        var layer = new SceneLayer
        {
            Kind = LayerKind.Browser,
            Name = Loc.T("scene.layer.browser"),
            Url = string.Empty,
            PageWidth = 800,
            PageHeight = 600,
            Width = 800,
            Height = 600,
        };
        (layer.Width, layer.Height) = SceneGeometry.Fit(800, 600, ReferenceWidth, 0.8);
        return Add(layer);
    }

    public SceneLayer? AddImage(string file)
    {
        var copy = ImportImage(file);
        if (copy is null) return null;
        var layer = new SceneLayer { Kind = LayerKind.Image, Name = Path.GetFileNameWithoutExtension(file), ImagePath = copy };
        SizeToImage(layer, fillIfCanvasSized: true);
        return Add(layer);
    }

    public void ReplaceImage(SceneLayer layer, string file)
    {
        var copy = ImportImage(file);
        if (copy is null) return;
        layer.ImagePath = copy;
        if (ImageSize(copy) is { } size && size.Width > 0) layer.Height = layer.Width * size.Height / size.Width;
        Edited(layer, commit: true);
    }

    public void SizeToImage(SceneLayer layer, bool fillIfCanvasSized = false)
    {
        if (layer.ImagePath is null || ImageSize(layer.ImagePath) is not { } size) return;
        var referenceWidth = ReferenceWidth;
        var canvasLike = Math.Abs(size.Width / size.Height - referenceWidth / SceneGeometry.ReferenceHeight) < 0.02
                         && size.Height >= SceneGeometry.ReferenceHeight * 0.9;
        if (fillIfCanvasSized && canvasLike)
        {
            Fill(layer, commit: false);
            return;
        }

        (layer.Width, layer.Height) = SceneGeometry.Fit(size.Width, size.Height, referenceWidth, 0.8);
    }

    public void Fill(SceneLayer layer, bool commit = true)
    {
        layer.CenterX = layer.CenterY = 0.5;
        layer.Rotation = 0;
        layer.Width = ReferenceWidth;
        layer.Height = SceneGeometry.ReferenceHeight;
        if (commit) Edited(layer, commit: true);
    }

    public void Center(SceneLayer layer)
    {
        layer.CenterX = layer.CenterY = 0.5;
        Edited(layer, commit: true);
    }

    public SceneLayer Duplicate(SceneLayer layer)
    {
        var copy = layer.Clone();
        copy.Id = SceneLayer.NewId();
        copy.Name = Loc.F("scene.layer.copy", layer.Name);
        copy.CenterX = Math.Min(1, copy.CenterX + 0.02);
        copy.CenterY = Math.Min(1, copy.CenterY + 0.03);
        var index = Document.Layers.IndexOf(layer);
        Document.Layers.Insert(index < 0 ? Document.Layers.Count : index + 1, copy);
        StructureChanged?.Invoke();
        Commit();
        return copy;
    }

    public void Remove(SceneLayer layer)
    {
        if (!Document.Layers.Remove(layer)) return;
        StructureChanged?.Invoke();
        Commit();
    }

    public void Move(SceneLayer layer, int direction)
    {
        var layers = Document.Layers;
        var index = layers.IndexOf(layer);
        var target = index + direction;
        if (index < 0 || target < 0 || target >= layers.Count) return;
        layers.RemoveAt(index);
        layers.Insert(target, layer);
        StructureChanged?.Invoke();
        Commit();
    }

    public void MoveTo(SceneLayer layer, int index)
    {
        var layers = Document.Layers;
        var from = layers.IndexOf(layer);
        index = Math.Clamp(index, 0, layers.Count - 1);
        if (from < 0 || from == index) return;
        layers.RemoveAt(from);
        layers.Insert(index, layer);
        StructureChanged?.Invoke();
        Commit();
    }

    public void Edited(SceneLayer layer, bool commit)
    {
        if (commit && layer.Kind == LayerKind.Text) FitText(layer);
        SchedulePush();
        if (commit) Commit();
    }

    public static void FitText(SceneLayer layer)
    {
        var measured = TextLayerRenderer.Measure(layer);
        if (measured.Height > 0 && layer.Height > 0 && Math.Abs(layer.Height - measured.Height) > 1.5)
        {
            var factor = Math.Clamp(layer.Height / measured.Height, 0.05, 20);
            layer.FontSize = Math.Clamp(layer.FontSize * factor, 4, 1000);
            layer.OutlineWidth *= factor;
            measured = TextLayerRenderer.Measure(layer);
        }

        layer.Width = measured.Width;
        layer.Height = measured.Height;
    }

    public void TextEdited(SceneLayer layer, bool commit)
    {
        MeasureText(layer);
        SchedulePush();
        if (commit) Commit();
    }

    private static void MeasureText(SceneLayer layer)
    {
        var measured = TextLayerRenderer.Measure(layer);
        layer.Width = measured.Width;
        layer.Height = measured.Height;
    }

    public void RefreshBrowser(SceneLayer layer)
    {
        if (Recorder is { } recorder) _ = recorder.RefreshBrowserAsync(layer.Id);
    }

    private SceneLayer Add(SceneLayer layer)
    {
        Document.Layers.Add(layer);
        StructureChanged?.Invoke();
        Commit();
        return layer;
    }

    public void Commit()
    {
        var json = Document.ToJson();
        if (json == _committed) return;
        _undo.Add(_committed);
        if (_undo.Count > 100) _undo.RemoveAt(0);
        _redo.Clear();
        _committed = json;
        _saveTimer.Stop();
        _saveTimer.Start();
        SchedulePush();
        HistoryChanged?.Invoke();
    }

    public void Undo() => Step(_undo, _redo);

    public void Redo() => Step(_redo, _undo);

    private void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0) return;
        to.Add(Document.ToJson());
        var json = from[^1];
        from.RemoveAt(from.Count - 1);
        Document = SceneDocument.FromJson(json);
        _committed = json;
        _saveTimer.Stop();
        _saveTimer.Start();
        StructureChanged?.Invoke();
        HistoryChanged?.Invoke();
        SchedulePush();
    }

    public void SaveNow()
    {
        _saveTimer.Stop();
        Document.Save(_path);
    }

    public IReadOnlyList<OverlaySpec> BuildSpecs(uint canvasWidth, uint canvasHeight)
    {
        if (!_ui.CheckAccess()) return _ui.Invoke(() => BuildSpecs(canvasWidth, canvasHeight));
        if (!Document.Enabled) return [];

        var specs = new List<OverlaySpec>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scale = canvasHeight / SceneGeometry.ReferenceHeight;
        foreach (var layer in Document.Layers)
        {
            try
            {
                var box = SceneGeometry.ToCanvas(layer, canvasWidth, canvasHeight);
                if (layer.Kind == LayerKind.Text)
                {
                    var measured = TextLayerRenderer.Measure(layer);
                    if (measured.Height > 0) box = box with { Width = box.Height * measured.Width / measured.Height };
                }

                var spec = layer.Kind switch
                {
                    LayerKind.Browser => new OverlaySpec(layer.Id, OverlayKind.Browser)
                    {
                        Source = layer.Url ?? string.Empty,
                        PageWidth = Math.Clamp(layer.PageWidth, 1, 4096),
                        PageHeight = Math.Clamp(layer.PageHeight, 1, 4096),
                        Css = layer.Css,
                    },
                    LayerKind.Text => new OverlaySpec(layer.Id, OverlayKind.Image) { Source = TextLayerRenderer.Render(layer, scale, _cacheFolder) },
                    _ => new OverlaySpec(layer.Id, OverlayKind.Image) { Source = layer.ImagePath ?? string.Empty },
                };
                if (layer.Kind == LayerKind.Text) used.Add(spec.Source);
                specs.Add(spec with
                {
                    X = box.X,
                    Y = box.Y,
                    Width = box.Width,
                    Height = box.Height,
                    Rotation = layer.Rotation,
                    Opacity = layer.Opacity,
                    FlipX = layer.FlipX,
                    FlipY = layer.FlipY,
                    Visible = layer.Visible,
                });
            }
            catch (Exception ex)
            {
                Log.Error($"Could not prepare scene layer {layer.Name}", ex);
            }
        }

        _usedRenders = used;
        return specs;
    }

    public void SchedulePush()
    {
        _pushPending = true;
        if (!_pushRunning) _ = PushLoopAsync();
    }

    private async Task PushLoopAsync()
    {
        _pushRunning = true;
        try
        {
            while (_pushPending)
            {
                _pushPending = false;
                if (Recorder is not { } recorder) break;
                var (w, h) = recorder.CanvasSize;
                var specs = BuildSpecs(w, h);
                await recorder.SetOverlaysAsync(specs);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not update the scene in the recording", ex);
        }
        finally
        {
            _pushRunning = false;
        }

        PruneCache();
    }

    private string? ImportImage(string file)
    {
        try
        {
            Directory.CreateDirectory(_imagesFolder);
            var target = Path.Combine(_imagesFolder, $"{SceneLayer.NewId()}{Path.GetExtension(file).ToLowerInvariant()}");
            File.Copy(file, target);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not copy {file} into the scene: {ex.Message}");
            return null;
        }
    }

    public static (double Width, double Height)? ImageSize(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            return (frame.PixelWidth, frame.PixelHeight);
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not read the size of {path}: {ex.Message}");
            return null;
        }
    }

    private void ClearCache()
    {
        try
        {
            if (Directory.Exists(_cacheFolder))
            {
                foreach (var file in Directory.EnumerateFiles(_cacheFolder)) File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not clear the scene cache: {ex.Message}");
        }
    }

    private void PruneImages()
    {
        try
        {
            if (!Directory.Exists(_imagesFolder)) return;
            var used = Document.Layers.Select(l => l.ImagePath).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(_imagesFolder))
            {
                if (!used.Contains(file)) File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not tidy the scene's pictures: {ex.Message}");
        }
    }

    private void PruneCache()
    {
        try
        {
            if (!Directory.Exists(_cacheFolder)) return;
            var cutoff = DateTime.UtcNow.AddSeconds(-30);
            foreach (var file in Directory.EnumerateFiles(_cacheFolder))
            {
                if (_usedRenders.Contains(file) || File.GetLastWriteTimeUtc(file) > cutoff) continue;
                File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
