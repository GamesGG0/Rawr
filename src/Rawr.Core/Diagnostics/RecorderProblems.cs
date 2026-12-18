using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Rawr.Core.Diagnostics;

public enum RecorderProblemKind
{
    VcRuntimeMissing,
    EngineFilesMissing,
    MediaFeaturesMissing,
    WindowsFileMissing,
    GraphicsFailed,
    EncoderFailed,
    FolderBlocked,
    DiskFull,
    Unknown,
}

public enum RecorderFailureHint
{
    None,
    EngineMissing,
    NoPath,
}

public sealed record RecorderProblem(RecorderProblemKind Kind, string Message, string Details, string? MissingFile);

public static partial class RecorderProblems
{
    public static readonly Version MinimumVcRuntime = new(14, 40);

    public static readonly string[] VcRuntimeFiles =
    [
        "msvcp140.dll", "msvcp140_1.dll", "msvcp140_2.dll", "msvcp140_atomic_wait.dll", "msvcp140_codecvt_ids.dll",
        "vcruntime140.dll", "vcruntime140_1.dll", "concrt140.dll", "vccorlib140.dll",
    ];

    private static readonly string[] MediaFeatureFiles =
    [
        "mf.dll", "mfplat.dll", "mfreadwrite.dll", "mfplay.dll", "mfcore.dll", "rtworkq.dll", "msmpeg2vdec.dll", "evr.dll", "wmvcore.dll",
    ];

    public static RecorderProblem Diagnose(Exception ex, string runtimeDirectory, RecorderFailureHint hint = RecorderFailureHint.None)
    {
        var details = ex.ToString();
        var message = ex.Message;

        if (hint == RecorderFailureHint.EngineMissing) return new(RecorderProblemKind.EngineFilesMissing, message, details, "obs.dll");
        if (hint == RecorderFailureHint.NoPath) return new(RecorderProblemKind.FolderBlocked, message, details, null);

        if (Find<DllNotFoundException>(ex) is { } dll) return DiagnoseLoad(dll, runtimeDirectory, details);
        if (Find<BadImageFormatException>(ex) is not null) return new(RecorderProblemKind.EngineFilesMissing, message, details, null);
        if (Find<EntryPointNotFoundException>(ex) is not null)
        {
            return VcRuntimeOutdated()
                ? new(RecorderProblemKind.VcRuntimeMissing, message, details, null)
                : new(RecorderProblemKind.EngineFilesMissing, message, details, null);
        }

        if (IsDiskFull(ex)) return new(RecorderProblemKind.DiskFull, message, details, null);
        if (Find<UnauthorizedAccessException>(ex) is not null || Find<DirectoryNotFoundException>(ex) is not null ||
            Find<PathTooLongException>(ex) is not null || IsFileAccess(ex))
        {
            return new(RecorderProblemKind.FolderBlocked, message, details, null);
        }

        return new(Classify(message), message, details, null);
    }

    public static RecorderProblemKind Classify(string message)
    {
        message = PathText().Replace(message, " ");

        if (ContainsAny(message, "nvenc", "amf", "quick sync", "qsv", "encoder", "codificador", "h264", "hevc", "av1"))
        {
            return RecorderProblemKind.EncoderFailed;
        }

        if (ContainsAny(message, "video", "vídeo", "d3d", "direct3d", "dxgi", "graphics", "gráfic", "gpu", "adapter", "device removed",
                "obs_reset_video", "opengl"))
        {
            return RecorderProblemKind.GraphicsFailed;
        }

        if (ContainsAny(message, "access is denied", "acceso denegado", "permission", "permiso", "read-only", "solo lectura"))
        {
            return RecorderProblemKind.FolderBlocked;
        }

        if (ContainsAny(message, "disk full", "not enough space", "suficiente espacio", "espacio suficiente", "espacio en disco",
                "espacio en el disco"))
        {
            return RecorderProblemKind.DiskFull;
        }

        return RecorderProblemKind.Unknown;
    }

    public static IReadOnlyList<string> MissingVcRuntimeFiles(string? systemDirectory = null)
    {
        var system = systemDirectory ?? Environment.SystemDirectory;
        return VcRuntimeFiles.Take(6).Where(f => !File.Exists(Path.Combine(system, f))).ToArray();
    }

    public static Version? InstalledVcRuntime(string? systemDirectory = null)
    {
        var path = Path.Combine(systemDirectory ?? Environment.SystemDirectory, "msvcp140.dll");
        if (!File.Exists(path)) return null;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static bool VcRuntimeOutdated(string? systemDirectory = null) =>
        InstalledVcRuntime(systemDirectory) is { } version && version < MinimumVcRuntime;

    public static RecorderProblemKind KindForMissingFile(string file)
    {
        if (VcRuntimeFiles.Contains(file, StringComparer.OrdinalIgnoreCase)) return RecorderProblemKind.VcRuntimeMissing;
        if (MediaFeatureFiles.Contains(file, StringComparer.OrdinalIgnoreCase)) return RecorderProblemKind.MediaFeaturesMissing;
        return RecorderProblemKind.EngineFilesMissing;
    }

    private static RecorderProblem DiagnoseLoad(DllNotFoundException ex, string runtimeDirectory, string details)
    {
        var obs = Path.Combine(runtimeDirectory, "obs.dll");
        if (!File.Exists(obs)) return new(RecorderProblemKind.EngineFilesMissing, ex.Message, details, "obs.dll");

        if (MissingVcRuntimeFiles() is { Count: > 0 } runtime)
        {
            return new(RecorderProblemKind.VcRuntimeMissing, ex.Message, details, runtime[0]);
        }

        if (VcRuntimeOutdated()) return new(RecorderProblemKind.VcRuntimeMissing, ex.Message, details, null);

        var missing = NativeDependencies.FindMissing(obs, [runtimeDirectory]);
        if (missing.Count == 0) return new(RecorderProblemKind.EngineFilesMissing, ex.Message, details, null);

        var first = missing.FirstOrDefault(m => KindForMissingFile(m) != RecorderProblemKind.EngineFilesMissing) ?? missing[0];
        var kind = KindForMissingFile(first);
        if (kind == RecorderProblemKind.EngineFilesMissing && LooksLikeWindowsFile(first))
        {
            kind = RecorderProblemKind.WindowsFileMissing;
        }

        Log.Warn($"obs.dll can't load because these files are missing: {string.Join(", ", missing)}");
        return new(kind, ex.Message, details + Environment.NewLine + "Missing: " + string.Join(", ", missing), first);
    }

    private static bool LooksLikeWindowsFile(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.Equals("d3d11", StringComparison.OrdinalIgnoreCase) || name.Equals("dxgi", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("d3dcompiler_47", StringComparison.OrdinalIgnoreCase) || name.Equals("dwmapi", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("winmm", StringComparison.OrdinalIgnoreCase) || name.Equals("avrt", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("opengl32", StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex("""'[^'\r\n]*\\[^'\r\n]*'|"[^"\r\n]*\\[^"\r\n]*"|«[^»\r\n]*\\[^»\r\n]*»|“[^”\r\n]*\\[^”\r\n]*”|\S*\\\S*""")]
    private static partial Regex PathText();

    private static bool IsFileAccess(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is IOException and not FileNotFoundException and not FileLoadException) return true;
        }

        return false;
    }

    private static bool IsDiskFull(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is IOException && (e.HResult & 0xFFFF) is 0x70 or 0x27) return true;
        }

        return false;
    }

    private static T? Find<T>(Exception ex) where T : Exception
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is T match) return match;
            if (e is AggregateException aggregate && aggregate.InnerExceptions.Select(Find<T>).FirstOrDefault(x => x is not null) is { } inner)
            {
                return inner;
            }
        }

        return null;
    }

    private static bool ContainsAny(string text, params string[] needles) =>
        needles.Any(n => text.Contains(n, StringComparison.OrdinalIgnoreCase));
}
