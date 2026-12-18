using System.Text;
using Rawr.Core.Diagnostics;

namespace Rawr.Core.Tests;

public sealed class RecorderProblemsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "rawr-problems-" + Guid.NewGuid().ToString("N"));

    public RecorderProblemsTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void MissingEngineIsReportedWithTheFileName()
    {
        var problem = RecorderProblems.Diagnose(new DllNotFoundException("Unable to load DLL 'obs'"), _folder);
        Assert.Equal(RecorderProblemKind.EngineFilesMissing, problem.Kind);
        Assert.Equal("obs.dll", problem.MissingFile);
    }

    [Fact]
    public void HintsFromTheRecorderWin()
    {
        Assert.Equal(RecorderProblemKind.EngineFilesMissing, RecorderProblems.Diagnose(new Exception("x"), _folder, RecorderFailureHint.EngineMissing).Kind);
        Assert.Equal(RecorderProblemKind.FolderBlocked, RecorderProblems.Diagnose(new Exception("x"), _folder, RecorderFailureHint.NoPath).Kind);
    }

    [Fact]
    public void FolderAndDiskErrorsAreRecognised()
    {
        Assert.Equal(RecorderProblemKind.FolderBlocked, RecorderProblems.Diagnose(new UnauthorizedAccessException("Access to the path is denied."), _folder).Kind);
        Assert.Equal(RecorderProblemKind.FolderBlocked,
            RecorderProblems.Diagnose(new AggregateException(new DirectoryNotFoundException("D:\\Clips")), _folder).Kind);
        var full = new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));
        Assert.Equal(RecorderProblemKind.DiskFull, RecorderProblems.Diagnose(full, _folder).Kind);
    }

    [Fact]
    public void FolderNamesDoNotLookLikeGraphicsProblems()
    {
        var exists = new IOException(@"Cannot create 'C:\Users\ana\Videos\Rawr' because a file or directory with the same name already exists.");
        Assert.Equal(RecorderProblemKind.FolderBlocked, RecorderProblems.Diagnose(exists, _folder).Kind);
        Assert.Equal(RecorderProblemKind.FolderBlocked,
            RecorderProblems.Diagnose(new Exception("x", new IOException(@"The network path was not found. : 'D:\My Videos\Rawr'")), _folder).Kind);
        Assert.Equal(RecorderProblemKind.Unknown, RecorderProblems.Classify(@"Something failed in C:\Users\ana\Videos\Rawr"));
        Assert.Equal(RecorderProblemKind.Unknown, RecorderProblems.Classify("No se puede encontrar el espacio de nombres"));
        Assert.Equal(RecorderProblemKind.DiskFull, RecorderProblems.Classify("No hay suficiente espacio en el disco."));
    }

    [Theory]
    [InlineData("Could not start the replay buffer: NVENC error: OpenEncodeSessionEx failed", RecorderProblemKind.EncoderFailed)]
    [InlineData("No se pudo iniciar el búfer de repetición: AMF failed", RecorderProblemKind.EncoderFailed)]
    [InlineData("Failed to initialize video: D3D11 device could not be created", RecorderProblemKind.GraphicsFailed)]
    [InlineData("Could not start the replay buffer: unknown error", RecorderProblemKind.Unknown)]
    public void StartFailuresAreClassifiedByTheirMessage(string message, RecorderProblemKind expected)
    {
        Assert.Equal(expected, RecorderProblems.Classify(message));
    }

    [Theory]
    [InlineData("MSVCP140.dll", RecorderProblemKind.VcRuntimeMissing)]
    [InlineData("vcruntime140_1.dll", RecorderProblemKind.VcRuntimeMissing)]
    [InlineData("MFPlat.DLL", RecorderProblemKind.MediaFeaturesMissing)]
    [InlineData("w32-pthreads.dll", RecorderProblemKind.EngineFilesMissing)]
    public void MissingFilesPointToTheirFix(string file, RecorderProblemKind expected)
    {
        Assert.Equal(expected, RecorderProblems.KindForMissingFile(file));
    }

    [Fact]
    public void AnEmptySystemFolderHasNoVcRuntime()
    {
        Assert.Equal(6, RecorderProblems.MissingVcRuntimeFiles(_folder).Count);
        Assert.Null(RecorderProblems.InstalledVcRuntime(_folder));
        Assert.False(RecorderProblems.VcRuntimeOutdated(_folder));
    }

    [Fact]
    public void ImportsOfANativeExecutableAreRead()
    {
        var imports = NativeDependencies.ReadImports(Environment.ProcessPath!);
        Assert.Contains(imports, name => name.Equals("kernel32.dll", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AMissingImportIsNamed()
    {
        var copy = Path.Combine(_folder, "host.exe");
        var bytes = File.ReadAllBytes(Environment.ProcessPath!);
        var index = IndexOfIgnoreCase(bytes, "kernel32.dll\0");
        Assert.True(index >= 0);
        Encoding.ASCII.GetBytes("NOTHERE1.dll").CopyTo(bytes, index);
        File.WriteAllBytes(copy, bytes);

        Assert.Empty(NativeDependencies.FindMissing(Environment.ProcessPath!));
        Assert.Equal(["NOTHERE1.dll"], NativeDependencies.FindMissing(copy));
    }

    private static int IndexOfIgnoreCase(byte[] haystack, string needle)
    {
        var target = Encoding.ASCII.GetBytes(needle.ToLowerInvariant());
        for (var i = 0; i <= haystack.Length - target.Length; i++)
        {
            var match = true;
            for (var j = 0; j < target.Length && match; j++)
            {
                var b = haystack[i + j];
                if (b is >= (byte)'A' and <= (byte)'Z') b = (byte)(b + 32);
                match = b == target[j];
            }

            if (match) return i;
        }

        return -1;
    }
}
