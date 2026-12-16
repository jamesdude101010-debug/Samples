using SwiftFetch.Engine.Model;
using SwiftFetch.Engine.Persistence;
using SwiftFetch.Storage.Sqlite;

namespace SwiftFetch.Engine.Tests;

public class StoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "swiftfetch-tests", Guid.NewGuid().ToString("N"));
    private string Db => Path.Combine(_dir, "t.db");
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class ReversingProtector : ISecretProtector
    {
        public string Protect(string p) => "enc:" + new string(p.Reverse().ToArray());
        public string Unprotect(string p) => new string(p[4..].Reverse().ToArray());
    }

    private static DownloadRecord Sample() => new()
    {
        Url = "https://example.com/a%20b/файл.zip?x=1", Referrer = "https://example.com/", UserAgent = "UA", Cookies = "a=b",
        Headers = new() { ["X-Test"] = "1", ["Accept-Language"] = "de" }, Username = "u", Password = "p@ss",
        Directory = "/tmp/d", FileName = "файл 😀.zip", FinalPath = "/tmp/d/файл 😀.zip", TotalSize = 5L * 1024 * 1024 * 1024 + 7,
        AcceptsRanges = true, ETag = "\"abc\"", LastModified = "Wed, 21 Oct 2015 07:28:00 GMT", ContentType = "application/zip",
        State = DownloadState.Paused, RetryCount = 3, MaxConnections = 6, SpeedLimit = 12345, DuplicatePolicy = DuplicatePolicy.Overwrite,
        ExpectedSha256 = "AB", Description = "desc", Priority = 2, BytesDownloaded = 99,
        Segments = { new SegmentInfo(0, 0, 99, 50), new SegmentInfo(1, 100, -1, 0) }
    };

    [Fact] public void Schema_is_created_and_seeded()
    {
        using var s = new SqliteDownloadStore(Db);
        Assert.Equal(1, s.SchemaVersion);
        Assert.Equal(5L, s.Db.Scalar("SELECT COUNT(*) FROM categories", r => r.GetInt64(0)), "built-in categories");
        Assert.Equal(2L, s.Db.Scalar("SELECT COUNT(*) FROM queues", r => r.GetInt64(0)), "main + sync queue");
        foreach (var t in new[] { "downloads", "segments", "settings", "site_logins", "site_rules", "schedules", "grabber_projects", "download_log" })
            Assert.Equal(1L, s.Db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", r => r.GetInt64(0), t), "table " + t);
    }

    [Fact] public void Roundtrip_preserves_every_field_including_unicode_and_64bit_sizes()
    {
        using var s = new SqliteDownloadStore(Db);
        var rec = Sample();
        rec.Id = s.Insert(rec);
        var back = s.LoadAll().Single();
        Assert.Equal(rec.Id, back.Id);
        Assert.Equal(rec.Url, back.Url); Assert.Equal(rec.FileName, back.FileName); Assert.Equal(rec.TotalSize, back.TotalSize);
        Assert.Equal(rec.Referrer, back.Referrer); Assert.Equal(rec.Cookies, back.Cookies); Assert.Equal("de", back.Headers!["Accept-Language"]);
        Assert.Equal("p@ss", back.Password); Assert.True(back.AcceptsRanges); Assert.Equal(DownloadState.Paused, back.State);
        Assert.Equal(DuplicatePolicy.Overwrite, back.DuplicatePolicy); Assert.Equal(6, back.MaxConnections); Assert.Equal(12345L, back.SpeedLimit);
        Assert.Equal(2, back.Segments.Count); Assert.Equal(new SegmentInfo(1, 100, -1, 0), back.Segments[1]);
        Assert.Equal(rec.CreatedUtc, back.CreatedUtc, "UTC timestamp round trip");
        Assert.Null(back.StartedUtc);
    }

    [Fact] public void Passwords_are_protected_at_rest()
    {
        using var s = new SqliteDownloadStore(Db, new ReversingProtector());
        var rec = Sample(); rec.Id = s.Insert(rec);
        Assert.Equal("enc:ss@p", s.Db.Scalar("SELECT password_enc FROM downloads", r => r.GetString(0)));
        Assert.Equal("p@ss", s.LoadAll().Single().Password);
    }

    [Fact] public void Update_progress_and_cascade_delete()
    {
        using var s = new SqliteDownloadStore(Db);
        var rec = Sample(); rec.Id = s.Insert(rec);
        s.SaveProgress(rec.Id, new[] { new SegmentInfo(0, 0, 49, 49), new SegmentInfo(1, 50, 99, 10), new SegmentInfo(2, 100, -1, 5) }, 64);
        var b = s.LoadAll().Single();
        Assert.Equal(64L, b.BytesDownloaded); Assert.Equal(3, b.Segments.Count); Assert.Equal(49L, b.Segments[0].End);
        rec.State = DownloadState.Completed; rec.Segments.Clear(); s.Update(rec);
        b = s.LoadAll().Single();
        Assert.Equal(DownloadState.Completed, b.State); Assert.Equal(0, b.Segments.Count);
        s.Update(Sample().with0(rec.Id)); // re-add segments
        s.Delete(rec.Id);
        Assert.Equal(0L, s.Db.Scalar("SELECT COUNT(*) FROM segments", r => r.GetInt64(0)), "segments cascade-deleted");
        Assert.Equal(0, s.LoadAll().Count);
    }

    [Fact] public void Data_survives_reopen()
    {
        long id;
        using (var s = new SqliteDownloadStore(Db)) { var r = Sample(); id = s.Insert(r); s.SetSetting("connections", "16"); }
        using var s2 = new SqliteDownloadStore(Db);
        Assert.Equal(id, s2.LoadAll().Single().Id); Assert.Equal("16", s2.GetSetting("connections"));
        Assert.Equal(1, s2.SchemaVersion);
    }

    [Fact] public void Settings_crud()
    {
        using var s = new SqliteDownloadStore(Db);
        Assert.Null(s.GetSetting("k")); s.SetSetting("k", "v1"); s.SetSetting("k", "v2");
        Assert.Equal("v2", s.GetSetting("k")); s.DeleteSetting("k"); Assert.Null(s.GetSetting("k"));
    }

    [Fact] public void Newer_schema_is_refused()
    {
        using (var s = new SqliteDownloadStore(Db)) s.Db.ExecuteScript("PRAGMA user_version=99");
        Assert.Throws<InvalidOperationException>(() => new SqliteDownloadStore(Db));
    }

    [Fact] public void Transaction_rolls_back_on_error()
    {
        using var s = new SqliteDownloadStore(Db);
        Assert.Throws<InvalidOperationException>(() => s.Db.InTransaction(() =>
        {
            s.Db.Execute("INSERT INTO settings(key,value) VALUES ('a','1')");
            throw new InvalidOperationException("boom");
        }));
        Assert.Null(s.GetSetting("a"));
    }

    [Fact] public void Constraint_violations_surface_as_exceptions()
    {
        using var s = new SqliteDownloadStore(Db);
        Assert.Throws<SqliteException>(() => s.Db.Execute("INSERT INTO queues(name, kind) VALUES ('x','bogus')"));
    }

    [Fact] public async Task Concurrent_writers_do_not_lose_rows()
    {
        using var s = new SqliteDownloadStore(Db);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        { for (int i = 0; i < 25; i++) { var r = Sample(); r.Url = $"http://x/{t}/{i}"; s.Insert(r); } })));
        Assert.Equal(200, s.LoadAll().Count);
    }
}

internal static class RecExt
{
    public static DownloadRecord with0(this DownloadRecord r, long id) { r.Id = id; return r; }
}
