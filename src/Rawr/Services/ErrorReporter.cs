using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rawr.Core.Diagnostics;

namespace Rawr.Services;

public sealed partial class ErrorReporter
{
    private const int MaxPerSession = 10;
    private const int KeepSent = 30;

    private readonly string _folder;
    private readonly HashSet<string> _seen = [];
    private readonly object _gate = new();
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly Func<bool> _enabled;
    private readonly Dsn? _dsn;
    private int _sentThisSession;
    private int _sending;

    public ErrorReporter(Func<bool> enabled)
    {
        _enabled = enabled;
        _folder = Path.Combine(Core.AppPaths.Local, "reports");
        _dsn = Dsn.Parse(Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "ErrorReportDsn")?.Value);
        Log.Errored += (message, ex) => Report(message, ex, fatal: false);
    }

    public string Folder => _folder;

    private string SessionMarker => Path.Combine(Path.GetDirectoryName(_folder)!, "session.lock");

    public void BeginSession()
    {
        try
        {
            var marker = SessionMarker;
            if (File.Exists(marker))
            {
                var started = File.GetLastWriteTime(marker);
                var previous = Log.Tail(40);
                var windows = WindowsCrashRecord(started);
                if (windows is null && WindowsShutDownSince(started))
                {
                    Log.Info("Windows shut down while Rawr was running");
                }
                else
                {
                    Log.Warn($"Rawr closed unexpectedly last time{(windows is null ? string.Empty : $": {windows}")}");
                    Report("Rawr closed unexpectedly" + (windows is null ? string.Empty : $": {windows}"), null, fatal: false, previous);
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, Environment.ProcessId.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void EndSession()
    {
        try
        {
            File.Delete(SessionMarker);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static bool WindowsShutDownSince(DateTime since)
    {
        try
        {
            var from = since.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
            var query = new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName,
                $"*[System[(EventID=1074 or EventID=6006) and TimeCreated[@SystemTime>='{from}']]]");
            using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(query);
            using var record = reader.ReadEvent();
            return record is not null;
        }
        catch (Exception ex) when (ex is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }

    private static string? WindowsCrashRecord(DateTime since)
    {
        try
        {
            var query = new System.Diagnostics.Eventing.Reader.EventLogQuery("Application", System.Diagnostics.Eventing.Reader.PathType.LogName,
                "*[System[Provider[@Name='Application Error' or @Name='.NET Runtime'] and (EventID=1000 or EventID=1026)]]")
            {
                ReverseDirection = true,
            };
            using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(query);
            for (var i = 0; i < 50 && reader.ReadEvent() is { } record; i++)
            {
                using (record)
                {
                    if (record.TimeCreated is { } time && time < since) break;
                    var text = record.FormatDescription() ?? string.Join(" | ", record.Properties.Select(p => p.Value?.ToString()));
                    if (!text.Contains("Rawr.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    var props = record.Properties.Select(p => p.Value?.ToString() ?? string.Empty).ToList();
                    return record.Id == 1000 && props.Count > 6
                        ? $"faulting module {props[3]} {props[4]}, exception 0x{(uint.TryParse(props[6], out var code) ? code.ToString("x8") : props[6])}, offset {(props.Count > 7 ? props[7] : "?")}"
                        : Anonymizer.Clean(text.Length > 1500 ? text[..1500] : text);
                }
            }
        }
        catch (Exception ex) when (ex is System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException or InvalidOperationException)
        {
        }

        return null;
    }

    public bool CanSend => _dsn is not null;

    public void Report(string message, Exception? ex, bool fatal) => Report(message, ex, fatal, null);

    private void Report(string message, Exception? ex, bool fatal, IReadOnlyList<string>? log)
    {
        try
        {
            if (!_enabled()) return;
            var fingerprint = Fingerprint(message, ex);
            lock (_gate)
            {
                if (!_seen.Add(fingerprint) || _seen.Count > MaxPerSession) return;
            }

            var id = Guid.NewGuid().ToString("N");
            var report = Build(id, message, ex, fatal, fingerprint, log);
            var pending = Path.Combine(_folder, "pending");
            Directory.CreateDirectory(pending);
            File.WriteAllText(Path.Combine(pending, id + ".json"), report.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);

            if (fatal) Task.Run(SendPendingAsync).Wait(TimeSpan.FromSeconds(4));
            else _ = SendPendingAsync();
        }
        catch
        {
        }
    }

    public async Task SendPendingAsync()
    {
        if (_dsn is null || !_enabled() || Interlocked.Exchange(ref _sending, 1) == 1) return;
        try
        {
            var pending = Path.Combine(_folder, "pending");
            if (!Directory.Exists(pending)) return;
            var sent = Path.Combine(_folder, "sent");
            foreach (var file in Directory.GetFiles(pending, "*.json").OrderBy(File.GetCreationTimeUtc))
            {
                if (_sentThisSession >= MaxPerSession * 2) break;
                var json = await File.ReadAllTextAsync(file);
                if (!await PostAsync(json)) break;
                _sentThisSession++;
                Directory.CreateDirectory(sent);
                File.Move(file, Path.Combine(sent, Path.GetFileName(file)), overwrite: true);
            }

            if (Directory.Exists(sent))
            {
                foreach (var old in Directory.GetFiles(sent, "*.json").OrderByDescending(File.GetCreationTimeUtc).Skip(KeepSent)) File.Delete(old);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        finally
        {
            Interlocked.Exchange(ref _sending, 0);
        }
    }

    private async Task<bool> PostAsync(string eventJson)
    {
        try
        {
            var node = JsonNode.Parse(eventJson)!;
            var header = new JsonObject
            {
                ["event_id"] = node["event_id"]?.GetValue<string>(),
                ["sent_at"] = DateTime.UtcNow.ToString("o"),
            };
            var compact = node.ToJsonString();
            var body = $"{header.ToJsonString()}\n{{\"type\":\"event\",\"length\":{Encoding.UTF8.GetByteCount(compact)}}}\n{compact}\n";
            using var request = new HttpRequestMessage(HttpMethod.Post, _dsn!.EnvelopeUrl)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/x-sentry-envelope"),
            };
            request.Headers.TryAddWithoutValidation("X-Sentry-Auth", $"Sentry sentry_version=7, sentry_key={_dsn.Key}, sentry_client=rawr/{UpdateService.CurrentVersionText}");
            using var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode) Log.Warn($"Error report not accepted: {(int)response.StatusCode}");
            return response.IsSuccessStatusCode || ((int)response.StatusCode is >= 400 and < 500 and not 429);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return false;
        }
    }

    private static JsonObject Build(string id, string message, Exception? ex, bool fatal, string fingerprint, IReadOnlyList<string>? log = null)
    {
        var report = new JsonObject
        {
            ["event_id"] = id,
            ["timestamp"] = DateTime.UtcNow.ToString("o"),
            ["platform"] = "csharp",
            ["level"] = fatal ? "fatal" : "error",
            ["logger"] = "rawr",
            ["release"] = $"rawr@{UpdateService.CurrentVersionText}",
            ["environment"] = "production",
            ["message"] = new JsonObject { ["formatted"] = Anonymizer.Clean(message) },
            ["fingerprint"] = new JsonArray(fingerprint),
            ["contexts"] = new JsonObject
            {
                ["os"] = new JsonObject { ["name"] = "Windows", ["version"] = Environment.OSVersion.Version.ToString() },
                ["runtime"] = new JsonObject { ["name"] = ".NET", ["version"] = Environment.Version.ToString() },
                ["device"] = new JsonObject { ["arch"] = RuntimeInformation.OSArchitecture.ToString(), ["processor_count"] = Environment.ProcessorCount },
                ["gpu"] = new JsonObject { ["name"] = GpuName() },
            },
            ["extra"] = new JsonObject
            {
                ["recent_log"] = new JsonArray((log ?? Log.Tail(300)
                    .Where(l => l.Contains("[WARN]", StringComparison.Ordinal) || l.Contains("[ERROR]", StringComparison.Ordinal)
                                || l.Contains("obs [Error]", StringComparison.Ordinal) || l.Contains("obs [Warning]", StringComparison.Ordinal))
                    .TakeLast(25))
                    .Select(l => (JsonNode)JsonValue.Create(Anonymizer.Clean(l.Length > 400 ? l[..400] : l))!)
                    .ToArray()),
            },
            ["user"] = new JsonObject { ["ip_address"] = null },
        };

        if (ex is not null)
        {
            var values = new JsonArray();
            var chain = new List<Exception>();
            for (var e = ex; e is not null && chain.Count < 5; e = e.InnerException) chain.Add(e);
            chain.Reverse();
            foreach (var e in chain)
            {
                values.Add(new JsonObject
                {
                    ["type"] = e.GetType().FullName,
                    ["value"] = Anonymizer.Clean(e.Message),
                    ["stacktrace"] = new JsonObject { ["frames"] = Frames(e) },
                });
            }

            report["exception"] = new JsonObject { ["values"] = values };
        }

        return report;
    }

    private static JsonArray Frames(Exception e)
    {
        var frames = new JsonArray();
        var trace = new StackTrace(e, fNeedFileInfo: true);
        foreach (var frame in (trace.GetFrames() ?? []).Reverse())
        {
            var method = frame.GetMethod();
            var type = method?.DeclaringType;
            var node = new JsonObject
            {
                ["function"] = method?.Name ?? "?",
                ["module"] = type?.FullName ?? "?",
                ["in_app"] = type?.Namespace?.StartsWith("Rawr", StringComparison.Ordinal) == true,
            };
            if (frame.GetFileName() is { } file) node["filename"] = Path.GetFileName(file);
            if (frame.GetFileLineNumber() > 0) node["lineno"] = frame.GetFileLineNumber();
            frames.Add(node);
        }

        return frames;
    }

    private static string Fingerprint(string message, Exception? ex)
    {
        if (ex is null) return DigitsAndPaths().Replace(message, "#");
        var top = new StackTrace(ex).GetFrames()?.FirstOrDefault(f => f.GetMethod()?.DeclaringType?.Namespace?.StartsWith("Rawr", StringComparison.Ordinal) == true)
                  ?? new StackTrace(ex).GetFrame(0);
        var method = top?.GetMethod();
        return $"{ex.GetType().Name}@{method?.DeclaringType?.Name}.{method?.Name}";
    }

    private static string GpuName()
    {
        var names = Core.Export.EncoderDetector.GpuNames();
        return names.Count == 0 ? "unknown" : string.Join(" + ", names);
    }

    [GeneratedRegex(@"\d+|[A-Za-z]:\\[^\s'""]+")]
    private static partial Regex DigitsAndPaths();

    private sealed record Dsn(string Key, Uri EnvelopeUrl)
    {
        public static Dsn? Parse(string? value)
        {
            if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.UserInfo)) return null;
            var key = uri.UserInfo.Split(':')[0];
            var project = uri.AbsolutePath.Trim('/');
            if (project.Length == 0) return null;
            var prefix = project.Contains('/') ? project[..project.LastIndexOf('/')] + "/" : string.Empty;
            var id = project[(project.LastIndexOf('/') + 1)..];
            var port = uri.IsDefaultPort ? string.Empty : $":{uri.Port}";
            return new Dsn(key, new Uri($"{uri.Scheme}://{uri.Host}{port}/{prefix}api/{id}/envelope/"));
        }
    }
}
