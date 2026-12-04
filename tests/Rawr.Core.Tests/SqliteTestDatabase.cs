using Rawr.Core.Import;

namespace Rawr.Core.Tests;

internal sealed class SqliteTestDatabase(string path) : IDisposable
{
    private readonly SqliteReader _db = new(path, create: true);

    public void Execute(string sql) => _db.Execute(sql);

    public void Insert(long created, string? video, byte[] metadata) =>
        _db.Execute("INSERT INTO contents (created_at, video_path, metadata) VALUES (?, ?, ?)", created, video, metadata);

    public void Dispose() => _db.Dispose();
}
