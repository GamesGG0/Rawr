using System.Runtime.InteropServices;
using System.Text;

namespace Rawr.Core.Import;

internal sealed partial class SqliteReader : IDisposable
{
    private const int Ok = 0;
    private const int Row = 100;
    private const int OpenReadWrite = 0x2;
    private const int OpenCreate = 0x4;
    private const int Done = 101;
    private const int TypeNull = 5;

    private IntPtr _db;

    public SqliteReader(string path, bool create = false)
    {
        if (sqlite3_open_v2(Encoding.UTF8.GetBytes(path + "\0"), out _db, OpenReadWrite | (create ? OpenCreate : 0), IntPtr.Zero) != Ok)
        {
            var message = _db == IntPtr.Zero ? "out of memory" : Marshal.PtrToStringUTF8(sqlite3_errmsg(_db));
            Dispose();
            throw new IOException($"Could not open the database: {message}");
        }
    }

    public IEnumerable<object?[]> Query(string sql)
    {
        if (sqlite3_prepare_v2(_db, Encoding.UTF8.GetBytes(sql + "\0"), -1, out var statement, IntPtr.Zero) != Ok)
        {
            throw new IOException($"Could not read the database: {Marshal.PtrToStringUTF8(sqlite3_errmsg(_db))}");
        }

        try
        {
            var columns = sqlite3_column_count(statement);
            while (sqlite3_step(statement) == Row)
            {
                var row = new object?[columns];
                for (var i = 0; i < columns; i++) row[i] = Read(statement, i);
                yield return row;
            }
        }
        finally
        {
            sqlite3_finalize(statement);
        }
    }

    internal void Execute(string sql, params object?[] args)
    {
        if (sqlite3_prepare_v2(_db, Encoding.UTF8.GetBytes(sql + "\0"), -1, out var statement, IntPtr.Zero) != Ok)
        {
            throw new IOException(Marshal.PtrToStringUTF8(sqlite3_errmsg(_db)));
        }

        try
        {
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case null:
                        sqlite3_bind_null(statement, i + 1);
                        break;
                    case long number:
                        sqlite3_bind_int64(statement, i + 1, number);
                        break;
                    case string text:
                        var utf8 = Encoding.UTF8.GetBytes(text);
                        sqlite3_bind_text(statement, i + 1, utf8, utf8.Length, new IntPtr(-1));
                        break;
                    case byte[] blob:
                        sqlite3_bind_blob(statement, i + 1, blob, blob.Length, new IntPtr(-1));
                        break;
                }
            }

            if (sqlite3_step(statement) != Done) throw new IOException(Marshal.PtrToStringUTF8(sqlite3_errmsg(_db)));
        }
        finally
        {
            sqlite3_finalize(statement);
        }
    }

    private static object? Read(IntPtr statement, int column)
    {
        switch (sqlite3_column_type(statement, column))
        {
            case TypeNull:
                return null;
            case 1:
                return sqlite3_column_int64(statement, column);
            case 3:
                return Marshal.PtrToStringUTF8(sqlite3_column_text(statement, column));
            default:
                var length = sqlite3_column_bytes(statement, column);
                var bytes = new byte[length];
                if (length > 0) Marshal.Copy(sqlite3_column_blob(statement, column), bytes, 0, length);
                return bytes;
        }
    }

    public void Dispose()
    {
        if (_db == IntPtr.Zero) return;
        sqlite3_close(_db);
        _db = IntPtr.Zero;
    }

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_close(IntPtr db);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_bind_null(IntPtr statement, int index);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_bind_int64(IntPtr statement, int index, long value);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_bind_text(IntPtr statement, int index, byte[] value, int length, IntPtr destructor);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_bind_blob(IntPtr statement, int index, byte[] value, int length, IntPtr destructor);

    [LibraryImport("winsqlite3")]
    private static partial IntPtr sqlite3_errmsg(IntPtr db);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr statement, IntPtr tail);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_step(IntPtr statement);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_finalize(IntPtr statement);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_column_count(IntPtr statement);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_column_type(IntPtr statement, int column);

    [LibraryImport("winsqlite3")]
    private static partial long sqlite3_column_int64(IntPtr statement, int column);

    [LibraryImport("winsqlite3")]
    private static partial IntPtr sqlite3_column_text(IntPtr statement, int column);

    [LibraryImport("winsqlite3")]
    private static partial IntPtr sqlite3_column_blob(IntPtr statement, int column);

    [LibraryImport("winsqlite3")]
    private static partial int sqlite3_column_bytes(IntPtr statement, int column);
}
