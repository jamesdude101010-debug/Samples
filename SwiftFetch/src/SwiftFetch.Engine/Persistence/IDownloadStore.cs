using SwiftFetch.Engine.Model;

namespace SwiftFetch.Engine.Persistence;

/// <summary>
/// Persistence boundary of the engine. Implementations must be thread-safe.
/// Records passed in or returned are copies; callers may mutate them freely.
/// </summary>
public interface IDownloadStore
{
    /// <summary>Inserts the record (and its segments) and returns the new id.</summary>
    long Insert(DownloadRecord record);
    /// <summary>Replaces all columns of the record and its segment list.</summary>
    void Update(DownloadRecord record);
    /// <summary>Cheap checkpoint: byte count + per-segment progress only.</summary>
    void SaveProgress(long id, IReadOnlyList<SegmentInfo> segments, long bytesDownloaded);
    void Delete(long id);
    IReadOnlyList<DownloadRecord> LoadAll();
}

/// <summary>Protects stored secrets (site passwords). The desktop app supplies a DPAPI implementation.</summary>
public interface ISecretProtector
{
    string Protect(string plain);
    string Unprotect(string protectedValue);
}

public sealed class NullSecretProtector : ISecretProtector
{
    public string Protect(string plain) => plain;
    public string Unprotect(string protectedValue) => protectedValue;
}

public sealed class InMemoryDownloadStore : IDownloadStore
{
    private readonly object _lock = new();
    private readonly Dictionary<long, DownloadRecord> _rows = new();
    private long _nextId = 1;

    public long Insert(DownloadRecord record)
    {
        lock (_lock)
        {
            var c = record.Clone();
            c.Id = _nextId++;
            _rows[c.Id] = c;
            return c.Id;
        }
    }

    public void Update(DownloadRecord record)
    {
        lock (_lock)
        {
            if (_rows.ContainsKey(record.Id)) _rows[record.Id] = record.Clone();
        }
    }

    public void SaveProgress(long id, IReadOnlyList<SegmentInfo> segments, long bytesDownloaded)
    {
        lock (_lock)
        {
            if (!_rows.TryGetValue(id, out var r)) return;
            r.Segments = new List<SegmentInfo>(segments);
            r.BytesDownloaded = bytesDownloaded;
        }
    }

    public void Delete(long id) { lock (_lock) _rows.Remove(id); }

    public IReadOnlyList<DownloadRecord> LoadAll()
    {
        lock (_lock) return _rows.Values.OrderBy(r => r.Id).Select(r => r.Clone()).ToList();
    }
}
