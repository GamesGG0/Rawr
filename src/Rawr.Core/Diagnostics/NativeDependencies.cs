using System.Reflection.PortableExecutable;
using System.Text;

namespace Rawr.Core.Diagnostics;

public static class NativeDependencies
{
    private const int MaxDepth = 4;

    public static IReadOnlyList<string> FindMissing(string libraryPath, IEnumerable<string>? searchDirectories = null)
    {
        var directories = new List<string>();
        if (Path.GetDirectoryName(Path.GetFullPath(libraryPath)) is { } own) directories.Add(own);
        if (searchDirectories is not null) directories.AddRange(searchDirectories);
        directories.Add(Environment.SystemDirectory);
        directories.Add(Environment.GetFolderPath(Environment.SpecialFolder.Windows));

        var missing = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Walk(libraryPath, 0);
        return missing;

        void Walk(string path, int depth)
        {
            if (!visited.Add(Path.GetFileName(path)) || depth > MaxDepth) return;
            foreach (var name in ReadImports(path))
            {
                if (IsApiSet(name) || visited.Contains(name)) continue;
                var found = Locate(name, directories);
                if (found is null)
                {
                    if (!missing.Contains(name, StringComparer.OrdinalIgnoreCase)) missing.Add(name);
                    visited.Add(name);
                    continue;
                }

                if (!IsUnder(found, Environment.GetFolderPath(Environment.SpecialFolder.Windows))) Walk(found, depth + 1);
                else visited.Add(name);
            }
        }
    }

    public static IReadOnlyList<string> ReadImports(string path)
    {
        var names = new List<string>();
        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new PEReader(stream);
            var header = reader.PEHeaders.PEHeader;
            if (header is null) return names;
            var table = header.ImportTableDirectory;
            if (table.RelativeVirtualAddress == 0 || table.Size == 0) return names;

            var descriptors = reader.GetSectionData(table.RelativeVirtualAddress).GetReader();
            while (descriptors.RemainingBytes >= 20)
            {
                var originalThunk = descriptors.ReadInt32();
                descriptors.ReadInt32();
                descriptors.ReadInt32();
                var nameRva = descriptors.ReadInt32();
                var firstThunk = descriptors.ReadInt32();
                if (originalThunk == 0 && nameRva == 0 && firstThunk == 0) break;
                if (nameRva == 0) continue;
                var name = ReadAsciiZ(reader, nameRva);
                if (!string.IsNullOrEmpty(name)) names.Add(name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException)
        {
            Log.Warn($"Could not read the imports of {path}: {ex.Message}");
        }

        return names;
    }

    private static string ReadAsciiZ(PEReader reader, int rva)
    {
        var block = reader.GetSectionData(rva).GetReader();
        var bytes = new List<byte>();
        while (block.RemainingBytes > 0 && bytes.Count < 260)
        {
            var b = block.ReadByte();
            if (b == 0) break;
            bytes.Add(b);
        }

        return Encoding.ASCII.GetString(bytes.ToArray());
    }

    private static bool IsApiSet(string name) =>
        name.StartsWith("api-ms-win-", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("ext-ms-", StringComparison.OrdinalIgnoreCase);

    private static string? Locate(string name, IEnumerable<string> directories)
    {
        foreach (var directory in directories)
        {
            var candidate = Path.Combine(directory, name);
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }

    private static bool IsUnder(string path, string folder) =>
        Path.GetFullPath(path).StartsWith(Path.GetFullPath(folder).TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase);
}
