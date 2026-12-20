using System.Runtime.InteropServices;

namespace Rawr.Core.Diagnostics;

// How busy the graphics card's video encoder is, counting every program, as Task Manager does.
public sealed class EncoderLoad : IDisposable
{
    private const uint FormatDouble = 0x200;
    private const uint MoreData = 0x800007D2;

    private readonly object _lock = new();
    private IntPtr _query;
    private IntPtr _counter;
    private bool _disposed;

    // Percentage since the previous call, or null on the first one and where Windows has no such counter.
    public double? Read()
    {
        lock (_lock)
        {
            if (_disposed) return null;
            if (_query == IntPtr.Zero)
            {
                if (PdhOpenQueryW(null, IntPtr.Zero, out _query) != 0) return null;
                if (PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _counter) != 0) return null;
                PdhCollectQueryData(_query);
                return null;
            }

            if (_counter == IntPtr.Zero || PdhCollectQueryData(_query) != 0) return null;

            uint size = 0;
            if (PdhGetFormattedCounterArrayW(_counter, FormatDouble, ref size, out _, IntPtr.Zero) != MoreData) return null;

            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(_counter, FormatDouble, ref size, out var count, buffer) != 0) return null;

                var width = Marshal.SizeOf<Item>();
                var samples = new List<(string, double)>((int)count);
                for (var i = 0; i < count; i++)
                {
                    var item = Marshal.PtrToStructure<Item>(buffer + i * width);
                    if (item.Status <= 1) samples.Add((Marshal.PtrToStringUni(item.Name) ?? string.Empty, item.Value));
                }

                return Busiest(samples);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    // Names look like "pid_12_luid_0x0_0x1_phys_0_eng_4_engtype_VideoEncode": one per process and engine.
    internal static double? Busiest(IEnumerable<(string Name, double Value)> samples)
    {
        var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in samples)
        {
            var type = name.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
            var engine = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            if (type < 0 || engine < 0) continue;

            var kind = name[(type + "engtype_".Length)..];
            var encodes = kind.Contains("encode", StringComparison.OrdinalIgnoreCase) || kind.Contains("codec", StringComparison.OrdinalIgnoreCase);
            if (!encodes || kind.Contains("decode", StringComparison.OrdinalIgnoreCase)) continue;

            var key = name[engine..];
            engines[key] = engines.GetValueOrDefault(key) + value;
        }

        return engines.Count == 0 ? null : Math.Clamp(engines.Values.Max(), 0, 100);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            if (_query != IntPtr.Zero) PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public IntPtr Name;
        public uint Status;
        public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? source, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}
