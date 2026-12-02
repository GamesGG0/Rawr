using System.IO;
using System.IO.Pipes;
using System.Text;
using Rawr.Core.Diagnostics;

namespace Rawr.Services;

public sealed class SingleInstance : IDisposable
{
    private const string MutexName = "Kiisum.Rawr";

    private static readonly string Name = $"Kiisum.Rawr-{Environment.UserName}";
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();

    private SingleInstance(Mutex mutex)
    {
        _mutex = mutex;
    }

    public event Action<string[]>? ArgumentsReceived;

    public static SingleInstance? TryAcquire(string[] args)
    {
        var mutex = new Mutex(initiallyOwned: true, $@"Local\{MutexName}", out var createdNew);
        if (createdNew) return new SingleInstance(mutex);

        mutex.Dispose();
        Forward(args);
        return null;
    }

    public void StartListening() => _ = Task.Run(ListenAsync);

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }

        _mutex.Dispose();
    }

    private static void Forward(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            client.Connect(3000);
            var payload = Encoding.UTF8.GetBytes(string.Join('\n', args));
            client.Write(payload, 0, payload.Length);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException)
        {
            Log.Warn($"Could not reach the running Rawr: {ex.Message}");
        }
    }

    private async Task ListenAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(_cts.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8);
                var text = await reader.ReadToEndAsync(_cts.Token).ConfigureAwait(false);
                ArgumentsReceived?.Invoke(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException ex)
            {
                Log.Warn($"Single-instance pipe error: {ex.Message}");
            }
        }
    }
}

public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Rawr";

    public static void RemoveLegacy(bool enabled)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(Core.Settings.LegacyMigration.OldName) is null) return;
            key.DeleteValue(Core.Settings.LegacyMigration.OldName, throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Log.Warn($"Could not remove the old autostart entry: {ex.Message}");
            return;
        }

        Apply(enabled);
    }

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled && Environment.ProcessPath is { } exe)
            {
                key.SetValue(ValueName, $"\"{exe}\" --tray");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Log.Warn($"Could not update the autostart entry: {ex.Message}");
        }
    }
}
