using System.Diagnostics;
using System.Text;

namespace Rawr.Core.Tools;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

public delegate void BytesHandler(ReadOnlySpan<byte> data);

public static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(
        string exe,
        IEnumerable<string> args,
        Action<string>? onStdOutLine = null,
        CancellationToken ct = default)
    {
        using var process = new Process { StartInfo = CreateStartInfo(exe, args) };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var outClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var errClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                outClosed.TrySetResult();
                return;
            }

            lock (stdout) stdout.AppendLine(e.Data);
            onStdOutLine?.Invoke(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                errClosed.TrySetResult();
                return;
            }

            lock (stderr) stderr.AppendLine(e.Data);
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using (ct.Register(() => TryKill(process)))
        {
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await Task.WhenAll(outClosed.Task, errClosed.Task).ConfigureAwait(false);
        }

        ct.ThrowIfCancellationRequested();
        return new ProcessResult(process.ExitCode, stdout.ToString(), stderr.ToString());
    }

    public static async Task<ProcessResult> RunBinaryAsync(
        string exe,
        IEnumerable<string> args,
        BytesHandler onData,
        CancellationToken ct = default)
    {
        using var process = new Process { StartInfo = CreateStartInfo(exe, args) };
        var stderr = new StringBuilder();
        var errClosed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                errClosed.TrySetResult();
                return;
            }

            lock (stderr) stderr.AppendLine(e.Data);
        };

        process.Start();
        process.BeginErrorReadLine();

        using (ct.Register(() => TryKill(process)))
        {
            var stream = process.StandardOutput.BaseStream;
            var buffer = new byte[64 * 1024];
            while (true)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false);
                if (read <= 0) break;
                onData(buffer.AsSpan(0, read));
            }

            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await errClosed.Task.ConfigureAwait(false);
        }

        ct.ThrowIfCancellationRequested();
        return new ProcessResult(process.ExitCode, string.Empty, stderr.ToString());
    }

    private static ProcessStartInfo CreateStartInfo(string exe, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        return psi;
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch
        {
        }
    }
}
