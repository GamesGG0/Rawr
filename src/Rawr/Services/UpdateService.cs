using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Rawr.Core.Diagnostics;

namespace Rawr.Services;

public sealed record UpdateInfo(Version Version, string Tag, string PageUrl, string? AppZipUrl, string? FullZipUrl, string? Runtime, string Notes);

public sealed class UpdateService
{
    private static HttpClient? _http;
    private UpdateInfo? _available;

    public static string Repository { get; } = Metadata("Repository");

    public static bool IsConfigured => Repository.Contains('/');

    public static Version CurrentVersion { get; } = Normalize(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 1, 0));

    public static string CurrentVersionText => CurrentVersion.ToString(3);

    private static HttpClient Http => _http ??= CreateClient();

    public UpdateInfo? Available
    {
        get => _available;
        private set
        {
            _available = value;
            AvailableChanged?.Invoke();
        }
    }

    public DateTime? LastChecked { get; private set; }

    public event Action? AvailableChanged;

    public async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await Http.SendAsync(request, ct);
            LastChecked = DateTime.Now;
            if (!response.IsSuccessStatusCode)
            {
                Log.Info($"Update check: GitHub answered {(int)response.StatusCode}");
                return Available = null;
            }

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = json.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? string.Empty;
            if (!TryParseVersion(tag, out var version) || version <= CurrentVersion) return Available = null;

            string? appZip = null, fullZip = null, manifest = null;
            foreach (var asset in root.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? string.Empty;
                var url = asset.GetProperty("browser_download_url").GetString();
                if (name.EndsWith("-app.zip", StringComparison.OrdinalIgnoreCase)) appZip = url;
                else if (name.EndsWith("-full.zip", StringComparison.OrdinalIgnoreCase)) fullZip = url;
                else if (name.Equals("rawr-release.json", StringComparison.OrdinalIgnoreCase)) manifest = url;
            }

            string? runtime = null;
            if (manifest is not null)
            {
                using var manifestJson = JsonDocument.Parse(await Http.GetStringAsync(manifest, ct));
                if (manifestJson.RootElement.TryGetProperty("runtime", out var r)) runtime = r.GetString();
            }

            var info = new UpdateInfo(version, tag, root.GetProperty("html_url").GetString() ?? $"https://github.com/{Repository}/releases",
                appZip, fullZip, runtime, root.TryGetProperty("body", out var body) ? body.GetString() ?? string.Empty : string.Empty);
            Log.Info($"Update available: {CurrentVersionText} -> {version.ToString(3)}");
            return Available = info;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Info($"Update check failed: {ex.Message}");
            return null;
        }
    }

    public async Task<bool> InstallAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct = default)
    {
        var appFolder = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var sameRuntime = info.Runtime is not null && string.Equals(info.Runtime, InstalledRuntime(), StringComparison.Ordinal);
        var url = sameRuntime && info.AppZipUrl is not null ? info.AppZipUrl : info.FullZipUrl ?? info.AppZipUrl;
        if (url is null || !CanWrite(appFolder))
        {
            OpenPage(info.PageUrl);
            return false;
        }

        var work = Path.Combine(Path.GetTempPath(), $"Rawr-update-{info.Version.ToString(3)}");
        if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        var files = Path.Combine(work, "files");
        Directory.CreateDirectory(files);
        var zip = Path.Combine(work, "update.zip");

        Log.Info($"Downloading update {info.Tag} ({(url == info.AppZipUrl ? "app only" : "full")}): {url}");
        using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? 0;
            await using var input = await response.Content.ReadAsStreamAsync(ct);
            await using var output = File.Create(zip);
            var buffer = new byte[1 << 16];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, ct)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        await Task.Run(() => ZipFile.ExtractToDirectory(zip, files, overwriteFiles: true), ct);
        var root = File.Exists(Path.Combine(files, "Rawr.exe"))
            ? files
            : Directory.GetDirectories(files).FirstOrDefault(d => File.Exists(Path.Combine(d, "Rawr.exe")));
        if (root is null) throw new InvalidDataException("The update doesn't contain Rawr.exe.");

        var script = Path.Combine(work, "apply-update.ps1");
        await File.WriteAllTextAsync(script, ApplyScript, ct);
        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in new[]
                 {
                     "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", script,
                     "-ProcessId", Environment.ProcessId.ToString(), "-Source", root, "-Target", appFolder, "-Work", work,
                 })
        {
            start.ArgumentList.Add(arg);
        }

        Process.Start(start);
        Log.Info($"Update {info.Tag} ready; Rawr closes so it can be copied in");
        return true;
    }

    public static void OpenPage(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not open {url}: {ex.Message}");
        }
    }

    private const string ApplyScript = """
        param([int]$ProcessId, [string]$Source, [string]$Target, [string]$Work)
        $ErrorActionPreference = 'SilentlyContinue'
        Wait-Process -Id $ProcessId -Timeout 90
        Start-Sleep -Milliseconds 800
        $ok = $false
        for ($i = 0; $i -lt 10 -and -not $ok; $i++) {
            robocopy $Source $Target /E /R:2 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
            $ok = $LASTEXITCODE -lt 8
            if (-not $ok) { Start-Sleep -Seconds 2 }
        }
        Start-Process (Join-Path $Target 'Rawr.exe') -ArgumentList '--updated'
        Start-Sleep -Seconds 2
        Remove-Item $Work -Recurse -Force
        """;

    private static string? InstalledRuntime()
    {
        try
        {
            var file = Path.Combine(AppContext.BaseDirectory, "runtime.id");
            return File.Exists(file) ? File.ReadAllText(file).Trim() : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, $".write-test-{Environment.ProcessId}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool TryParseVersion(string tag, out Version version)
    {
        var text = tag.Trim().TrimStart('v', 'V');
        var dash = text.IndexOfAny(['-', '+']);
        if (dash >= 0) text = text[..dash];
        if (Version.TryParse(text, out var parsed))
        {
            version = Normalize(parsed);
            return true;
        }

        version = new Version(0, 0, 0);
        return false;
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static string Metadata(string key) =>
        Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value?.Trim() ?? string.Empty;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Rawr-Updater/{CurrentVersionText}");
        return client;
    }
}
