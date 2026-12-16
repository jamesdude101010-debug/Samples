using System.Text.Json;
using SwiftFetch.Engine.Model;
using SwiftFetch.Engine.Persistence;

namespace SwiftFetch.Storage.Sqlite;

/// <summary>SQLite-backed <see cref="IDownloadStore"/> plus settings access. Transactional; WAL mode for crash safety.</summary>
public sealed class SqliteDownloadStore : IDownloadStore, IDisposable
{
    private readonly SqliteDb _db;
    private readonly ISecretProtector _secrets;

    public SqliteDownloadStore(string databasePath, ISecretProtector? secrets = null)
    {
        _secrets = secrets ?? new NullSecretProtector();
        var dir = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _db = new SqliteDb(databasePath);
        Migrate();
    }

    public SqliteDb Db => _db;

    public int SchemaVersion => _db.Scalar("PRAGMA user_version", r => r.GetInt32(0));

    private void Migrate()
    {
        int v = SchemaVersion;
        if (v > Schema.CurrentVersion)
            throw new InvalidOperationException($"Database schema v{v} is newer than this build supports (v{Schema.CurrentVersion})");
        if (v < 1)
        {
            _db.InTransaction(() =>
            {
                _db.ExecuteScript(Schema.V1);
                _db.ExecuteScript("PRAGMA user_version=1");
            });
        }
    }

    private const string Cols =
        "url, resolved_url, referrer, user_agent, cookies, headers_json, username, password_enc, directory, file_name, " +
        "file_name_locked, name_resolved, part_path, final_path, total_size, accepts_ranges, etag, last_modified, content_type, " +
        "state, error_message, retry_count, max_connections, speed_limit, duplicate_policy, expected_sha256, description, " +
        "category_id, queue_id, priority, bytes_downloaded, created_utc, started_utc, completed_utc";

    private object?[] Args(DownloadRecord r) => new object?[]
    {
        r.Url, r.ResolvedUrl, r.Referrer, r.UserAgent, r.Cookies,
        r.Headers is { Count: > 0 } ? JsonSerializer.Serialize(r.Headers) : null,
        r.Username, r.Password is null ? null : _secrets.Protect(r.Password),
        r.Directory, r.FileName, r.FileNameLocked, r.NameResolved, r.PartPath, r.FinalPath, r.TotalSize, r.AcceptsRanges,
        r.ETag, r.LastModified, r.ContentType, r.State, r.ErrorMessage, r.RetryCount, r.MaxConnections, r.SpeedLimit,
        r.DuplicatePolicy, r.ExpectedSha256, r.Description, r.CategoryId, r.QueueId, r.Priority, r.BytesDownloaded,
        r.CreatedUtc, r.StartedUtc, r.CompletedUtc
    };

    public long Insert(DownloadRecord r)
    {
        long id = 0;
        _db.InTransaction(() =>
        {
            var marks = string.Join(",", Enumerable.Repeat("?", 34));
            _db.Execute($"INSERT INTO downloads ({Cols}) VALUES ({marks})", Args(r));
            id = _db.LastInsertRowId;
            WriteSegments(id, r.Segments);
        });
        return id;
    }

    public void Update(DownloadRecord r)
    {
        _db.InTransaction(() =>
        {
            var sets = string.Join(", ", Cols.Split(", ").Select(c => c + "=?"));
            var args = Args(r).Append(r.Id).ToArray();
            _db.Execute($"UPDATE downloads SET {sets} WHERE id=?", args);
            _db.Execute("DELETE FROM segments WHERE download_id=?", r.Id);
            WriteSegments(r.Id, r.Segments);
        });
    }

    private void WriteSegments(long id, IEnumerable<SegmentInfo> segments)
    {
        foreach (var s in segments)
            _db.Execute("INSERT OR REPLACE INTO segments(download_id, idx, start_offset, end_offset, written) VALUES (?,?,?,?,?)",
                id, s.Index, s.Start, s.End, s.Written);
    }

    public void SaveProgress(long id, IReadOnlyList<SegmentInfo> segments, long bytesDownloaded)
    {
        _db.InTransaction(() =>
        {
            _db.Execute("UPDATE downloads SET bytes_downloaded=? WHERE id=?", bytesDownloaded, id);
            WriteSegments(id, segments);
        });
    }

    public void Delete(long id) => _db.Execute("DELETE FROM downloads WHERE id=?", id);

    public IReadOnlyList<DownloadRecord> LoadAll()
    {
        var rows = _db.Query($"SELECT id, {Cols} FROM downloads ORDER BY id", r =>
        {
            var d = new DownloadRecord
            {
                Id = r.GetInt64(0),
                Url = r.GetString(1)!, ResolvedUrl = r.GetString(2), Referrer = r.GetString(3), UserAgent = r.GetString(4),
                Cookies = r.GetString(5),
                Headers = r.GetString(6) is { } hj ? JsonSerializer.Deserialize<Dictionary<string, string>>(hj) : null,
                Username = r.GetString(7), Password = r.GetString(8) is { } pw ? _secrets.Unprotect(pw) : null,
                Directory = r.GetString(9)!, FileName = r.GetString(10)!, FileNameLocked = r.GetBool(11), NameResolved = r.GetBool(12),
                PartPath = r.GetString(13), FinalPath = r.GetString(14), TotalSize = r.GetInt64(15), AcceptsRanges = r.GetBool(16),
                ETag = r.GetString(17), LastModified = r.GetString(18), ContentType = r.GetString(19),
                State = Enum.Parse<DownloadState>(r.GetString(20)!), ErrorMessage = r.GetString(21), RetryCount = r.GetInt32(22),
                MaxConnections = r.GetInt32(23), SpeedLimit = r.GetInt64(24),
                DuplicatePolicy = Enum.Parse<DuplicatePolicy>(r.GetString(25)!), ExpectedSha256 = r.GetString(26),
                Description = r.GetString(27), CategoryId = r.IsNull(28) ? null : r.GetInt64(28), QueueId = r.IsNull(29) ? null : r.GetInt64(29),
                Priority = r.GetInt32(30), BytesDownloaded = r.GetInt64(31), CreatedUtc = r.GetDateTime(32)!.Value,
                StartedUtc = r.GetDateTime(33), CompletedUtc = r.GetDateTime(34)
            };
            return d;
        });
        var segs = _db.Query("SELECT download_id, idx, start_offset, end_offset, written FROM segments ORDER BY download_id, idx",
            r => (Id: r.GetInt64(0), S: new SegmentInfo(r.GetInt32(1), r.GetInt64(2), r.GetInt64(3), r.GetInt64(4))));
        var byId = segs.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.Select(x => x.S).ToList());
        foreach (var d in rows) if (byId.TryGetValue(d.Id, out var l)) d.Segments = l;
        return rows;
    }

    // ---- settings (key/value) -------------------------------------------------------------------------------

    public string? GetSetting(string key) => _db.Scalar("SELECT value FROM settings WHERE key=?", r => r.GetString(0), key);
    public void SetSetting(string key, string value) =>
        _db.Execute("INSERT OR REPLACE INTO settings(key, value) VALUES (?,?)", key, value);
    public void DeleteSetting(string key) => _db.Execute("DELETE FROM settings WHERE key=?", key);

    public void Dispose() => _db.Dispose();
}
