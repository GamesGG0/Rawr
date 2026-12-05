using System.IO;
using System.Windows.Media;
using Rawr.Core.Diagnostics;
using Rawr.Core.Localization;
using Rawr.Core.Media;
using Rawr.Core.Settings;
using Rawr.Core.Tools;

namespace Rawr.Services;

public enum ClipSound
{
    Start,

    Saved,

    Startup,
}

public sealed class SoundService
{
    private static readonly string SoundDirectory = Path.Combine(Core.AppPaths.Local, "sounds");

    private static readonly string ConvertedDirectory = Path.Combine(SoundDirectory, "converted");

    private readonly string? _ffmpeg = ToolLocator.FindFfmpeg();

    private readonly List<MediaPlayer> _playing = [];

    public SoundService()
    {
        try
        {
            Directory.CreateDirectory(SoundDirectory);
            File.WriteAllBytes(DefaultPath(ClipSound.Start), Synthesize([(880, 0.06), (1320, 0.09)]));
            File.WriteAllBytes(DefaultPath(ClipSound.Saved), Synthesize([(660, 0.07), (880, 0.07), (1320, 0.16)]));
            File.WriteAllBytes(DefaultPath(ClipSound.Startup), Synthesize([(587.33, 0.11), (880, 0.11), (1174.66, 0.34)], 0.14));
            foreach (var name in BundledSounds)
            {
                using var bundled = typeof(SoundService).Assembly.GetManifestResourceStream($"Rawr.Sounds.{name}");
                if (bundled is null) continue;
                using var file = File.Create(Path.Combine(SoundDirectory, name));
                bundled.CopyTo(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not write the built-in sounds: {ex.Message}");
        }
    }

    public static string DefaultPath(ClipSound sound) => Path.Combine(SoundDirectory, sound switch
    {
        ClipSound.Start => "start.wav",
        ClipSound.Saved => "saved.wav",
        _ => "startup.wav",
    });

    public async Task<string?> PrepareAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (!SoundFiles.IsSupported(path)) return Loc.T("settings.soundUnsupported");
        if (!SoundFiles.NeedsConversion(path)) return null;
        if (_ffmpeg is null) return Loc.T("settings.soundNeedsFfmpeg");

        try
        {
            await SoundFiles.ToPlayableAsync(_ffmpeg, path, ConvertedDirectory);
            return null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Sound {path} is not usable: {ex.Message}");
            return ex.Message;
        }
    }

    public async void Play(ClipSound sound, SoundPreset preset, string? customPath, double volume)
    {
        if (preset == SoundPreset.None) return;
        var path = PathOf(preset, sound);
        if (preset == SoundPreset.Custom && !string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            try
            {
                if (!SoundFiles.NeedsConversion(customPath)) path = customPath;
                else if (_ffmpeg is not null) path = await SoundFiles.ToPlayableAsync(_ffmpeg, customPath, ConvertedDirectory);
            }
            catch (Exception ex)
            {
                Log.Warn($"Custom sound {customPath} unavailable, using the built-in one: {ex.Message}");
            }
        }

        if (!File.Exists(path)) return;

        try
        {
            var player = new MediaPlayer { Volume = Math.Clamp(volume, 0, 1) };
            player.MediaOpened += (_, _) => Log.Info($"Playing sound {path} ({player.NaturalDuration})");
            player.MediaEnded += async (_, _) =>
            {
                await Task.Delay(TailDrain);
                Release(player);
            };
            player.MediaFailed += (_, e) =>
            {
                Log.Warn($"Could not play {path}: {e.ErrorException?.Message}");
                Release(player);
            };
            _playing.Add(player);
            player.Open(new Uri(path, UriKind.Absolute));
            player.Play();
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not play {path}: {ex.Message}");
        }
    }

    private static readonly TimeSpan TailDrain = TimeSpan.FromMilliseconds(600);

    private void Release(MediaPlayer player)
    {
        player.Close();
        _playing.Remove(player);
    }

    private static readonly string[] BundledSounds = ["devs-pick-clip.wav", "devs-pick-saved.wav", "devs-pick-startup.wav"];

    public static string PathOf(SoundPreset preset, ClipSound slot) => preset switch
    {
        SoundPreset.ChimeClip => DefaultPath(ClipSound.Start),
        SoundPreset.ChimeSaved => DefaultPath(ClipSound.Saved),
        SoundPreset.ChimeStartup => DefaultPath(ClipSound.Startup),
        SoundPreset.DevsPickClip => Path.Combine(SoundDirectory, "devs-pick-clip.wav"),
        SoundPreset.DevsPickSaved => Path.Combine(SoundDirectory, "devs-pick-saved.wav"),
        SoundPreset.DevsPickStartup => Path.Combine(SoundDirectory, "devs-pick-startup.wav"),
        _ => DefaultPath(slot),
    };

    private static byte[] Synthesize((double Frequency, double Seconds)[] notes, double amplitude = 0.32)
    {
        const int rate = 48000;
        var samples = new List<short>();
        foreach (var (frequency, seconds) in notes)
        {
            var count = (int)(rate * seconds);
            var attack = (int)(rate * 0.006);
            var release = (int)(rate * Math.Min(0.05, seconds * 0.6));
            for (var i = 0; i < count; i++)
            {
                var envelope = Math.Min(1.0, Math.Min(i / (double)attack, (count - i) / (double)release));
                var value = Math.Sin(2 * Math.PI * frequency * i / rate) * amplitude * envelope;
                samples.Add((short)(value * short.MaxValue));
            }
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var dataBytes = samples.Count * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataBytes);
        foreach (var sample in samples) writer.Write(sample);
        writer.Flush();
        return stream.ToArray();
    }
}
