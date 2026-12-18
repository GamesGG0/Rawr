using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Rawr.Core.Diagnostics;

namespace Rawr.Services;

public enum VcRuntimeResult
{
    Installed,
    RestartNeeded,
    Cancelled,
    Failed,
}

public static class VcRuntimeInstaller
{
    public const string DownloadUrl = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(60);

    private static Task<(VcRuntimeResult Result, string? Error)>? _running;
    private static IProgress<double>? _listener;

    public static Task<(VcRuntimeResult Result, string? Error)> InstallAsync(IProgress<double>? progress)
    {
        _listener = progress;
        if (_running is { IsCompleted: false }) return _running;
        return _running = RunAsync();
    }

    private static async Task<(VcRuntimeResult Result, string? Error)> RunAsync()
    {
        using var stall = new CancellationTokenSource(StallLimit);
        var ct = stall.Token;
        var folder = Path.Combine(Path.GetTempPath(), "Rawr");
        var file = Path.Combine(folder, "vc_redist.x64.exe");
        try
        {
            Directory.CreateDirectory(folder);
            Log.Info($"Downloading the Visual C++ runtime: {DownloadUrl}");
            using (var response = await Http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? 0;
                await using var input = await response.Content.ReadAsStreamAsync(ct);
                await using var output = File.Create(file);
                var buffer = new byte[1 << 16];
                long done = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, ct)) > 0)
                {
                    stall.CancelAfter(StallLimit);
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if (total > 0) _listener?.Report((double)done / total);
                }
            }

            if (!IsSignedByMicrosoft(file))
            {
                Log.Warn("The downloaded Visual C++ runtime is not signed by Microsoft; not running it");
                return (VcRuntimeResult.Failed, "The downloaded file is not signed by Microsoft.");
            }

            using var setup = Process.Start(new ProcessStartInfo(file, "/install /passive /norestart") { UseShellExecute = true, Verb = "runas" });
            if (setup is null) return (VcRuntimeResult.Failed, "The installer did not start.");
            await setup.WaitForExitAsync();
            Log.Info($"Visual C++ runtime installer exited with {setup.ExitCode}");
            return setup.ExitCode switch
            {
                0 or 1638 => (VcRuntimeResult.Installed, null),
                3010 or 1641 => (VcRuntimeResult.RestartNeeded, null),
                1602 => (VcRuntimeResult.Cancelled, null),
                _ => (VcRuntimeResult.Failed, $"The installer exited with error {setup.ExitCode}."),
            };
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (VcRuntimeResult.Cancelled, null);
        }
        catch (OperationCanceledException)
        {
            Log.Warn("The Visual C++ runtime download stopped responding");
            return (VcRuntimeResult.Failed, "The download stopped responding.");
        }
        catch (Exception ex)
        {
            Log.Error("Could not install the Visual C++ runtime", ex);
            return (VcRuntimeResult.Failed, ex.Message);
        }
        finally
        {
            try
            {
                if (File.Exists(file)) File.Delete(file);
            }
            catch (Exception)
            {
            }
        }
    }

    public static bool IsSignedByMicrosoft(string path)
    {
        if (!VerifyTrust(path)) return false;
        try
        {
#pragma warning disable SYSLIB0057
            using var certificate = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            return certificate.Subject.Contains("O=Microsoft Corporation", StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool VerifyTrust(string path)
    {
        var pathPtr = Marshal.StringToCoTaskMemUni(path);
        var fileInfo = new WintrustFileInfo { Size = (uint)Marshal.SizeOf<WintrustFileInfo>(), FilePath = pathPtr };
        var filePtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WintrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(fileInfo, filePtr, false);
            var data = new WintrustData
            {
                Size = (uint)Marshal.SizeOf<WintrustData>(),
                UiChoice = 2,
                RevocationChecks = 0,
                UnionChoice = 1,
                File = filePtr,
                StateAction = 0,
                ProviderFlags = 0,
            };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            return WinVerifyTrust(IntPtr.Zero, ref action, ref data) == 0;
        }
        finally
        {
            Marshal.FreeCoTaskMem(filePtr);
            Marshal.FreeCoTaskMem(pathPtr);
        }
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WintrustData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustFileInfo
    {
        public uint Size;
        public IntPtr FilePath;
        public IntPtr File;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }
}
