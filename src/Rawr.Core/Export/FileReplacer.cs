using System.Runtime.InteropServices;
using Rawr.Core.Diagnostics;
using Rawr.Core.Localization;

namespace Rawr.Core.Export;

public static class FileReplacer
{
    public static async Task<string> ReplaceAsync(
        string originalPath, string editedPath, bool sendToRecycleBin, CancellationToken ct = default)
    {
        if (!File.Exists(editedPath)) throw new FileNotFoundException(Loc.T("core.editedMissing"), editedPath);

        var created = File.Exists(originalPath) ? File.GetCreationTime(originalPath) : DateTime.Now;

        if (File.Exists(originalPath))
        {
            await RetryAsync(() =>
            {
                if (sendToRecycleBin) RecycleBin.Send(originalPath);
                else File.Delete(originalPath);
            }, ct).ConfigureAwait(false);
        }

        var target = OutputPaths.OverwriteTargetPath(originalPath);
        if (File.Exists(target)) target = OutputPaths.NewCopyPath(originalPath);

        try
        {
            await RetryAsync(() => File.Move(editedPath, target), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException(Loc.F("core.renameFailed", editedPath), ex);
        }

        try
        {
            File.SetCreationTime(target, created);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not restore creation time on {target}: {ex.Message}");
        }

        return target;
    }

    private static async Task RetryAsync(Action action, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 15)
            {
                await Task.Delay(200, ct).ConfigureAwait(false);
            }
        }
    }
}

public static class RecycleBin
{
    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    public static void Send(string path)
    {
        var full = Path.GetFullPath(path);
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = full + '\0' + '\0',
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
        };

        var result = SHFileOperationW(ref op);
        if (result != 0 || op.fAnyOperationsAborted || File.Exists(full))
        {
            throw new IOException(Loc.F("core.recycleFailed", Path.GetFileName(full), result));
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref SHFILEOPSTRUCT lpFileOp);
}
