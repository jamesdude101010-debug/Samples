using System.Globalization;
using System.Runtime.InteropServices;
using static SwiftFetch.Storage.Sqlite.SqliteNative;

namespace SwiftFetch.Storage.Sqlite;

public sealed class SqliteException : Exception
{
    public SqliteException(string message, int code) : base($"SQLite error {code}: {message}") { Code = code; }
    public int Code { get; }
}

/// <summary>A row positioned inside a query; valid only during the mapping callback.</summary>
public readonly struct SqliteRow
{
    private readonly IntPtr _stmt;
    internal SqliteRow(IntPtr stmt) { _stmt = stmt; }
    public bool IsNull(int i) => sqlite3_column_type(_stmt, i) == TYPE_NULL;
    public long GetInt64(int i) => sqlite3_column_int64(_stmt, i);
    public int GetInt32(int i) => (int)sqlite3_column_int64(_stmt, i);
    public bool GetBool(int i) => sqlite3_column_int64(_stmt, i) != 0;
    public string? GetString(int i) => IsNull(i) ? null : Marshal.PtrToStringUTF8(sqlite3_column_text(_stmt, i));
    public DateTime? GetDateTime(int i)
    {
        var s = GetString(i);
        return s == null ? null : DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
    }
}

/// <summary>Single-connection, thread-safe SQLite wrapper (all calls are serialised by one reentrant lock).</summary>
public sealed class SqliteDb : IDisposable
{
    private IntPtr _db;
    private readonly object _lock = new();

    public SqliteDb(string path)
    {
        int rc = sqlite3_open_v2(path, out _db, OPEN_READWRITE | OPEN_CREATE | OPEN_FULLMUTEX, IntPtr.Zero);
        if (rc != OK) { var msg = ErrMsg(); if (_db != IntPtr.Zero) sqlite3_close_v2(_db); _db = IntPtr.Zero; throw new SqliteException(msg, rc); }
        sqlite3_busy_timeout(_db, 5000);
        ExecuteScript("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON;");
    }

    public static string LibraryVersion => Marshal.PtrToStringUTF8(sqlite3_libversion()) ?? "?";
    public long LastInsertRowId { get { lock (_lock) return sqlite3_last_insert_rowid(_db); } }
    public int Changes { get { lock (_lock) return sqlite3_changes(_db); } }

    private string ErrMsg() => Marshal.PtrToStringUTF8(sqlite3_errmsg(_db)) ?? "unknown error";

    public void ExecuteScript(string sql)
    {
        lock (_lock)
        {
            int rc = sqlite3_exec(_db, sql, IntPtr.Zero, IntPtr.Zero, out var err);
            if (rc != OK)
            {
                var msg = err != IntPtr.Zero ? Marshal.PtrToStringUTF8(err) ?? "" : ErrMsg();
                if (err != IntPtr.Zero) sqlite3_free(err);
                throw new SqliteException(msg, rc);
            }
        }
    }

    public int Execute(string sql, params object?[] args)
    {
        lock (_lock)
        {
            var stmt = Prepare(sql, args);
            try
            {
                int rc = sqlite3_step(stmt);
                if (rc != DONE && rc != ROW) throw new SqliteException(ErrMsg(), rc);
                return sqlite3_changes(_db);
            }
            finally { sqlite3_finalize(stmt); }
        }
    }

    public List<T> Query<T>(string sql, Func<SqliteRow, T> map, params object?[] args)
    {
        lock (_lock)
        {
            var stmt = Prepare(sql, args);
            try
            {
                var rows = new List<T>();
                for (;;)
                {
                    int rc = sqlite3_step(stmt);
                    if (rc == ROW) rows.Add(map(new SqliteRow(stmt)));
                    else if (rc == DONE) return rows;
                    else throw new SqliteException(ErrMsg(), rc);
                }
            }
            finally { sqlite3_finalize(stmt); }
        }
    }

    public T? Scalar<T>(string sql, Func<SqliteRow, T> map, params object?[] args)
    {
        var rows = Query(sql, map, args);
        return rows.Count == 0 ? default : rows[0];
    }

    /// <summary>BEGIN IMMEDIATE … COMMIT; rolls back if <paramref name="work"/> throws.</summary>
    public void InTransaction(Action work)
    {
        lock (_lock)
        {
            ExecuteScript("BEGIN IMMEDIATE");
            try { work(); ExecuteScript("COMMIT"); }
            catch { try { ExecuteScript("ROLLBACK"); } catch (SqliteException) { } throw; }
        }
    }

    private IntPtr Prepare(string sql, object?[] args)
    {
        int rc = sqlite3_prepare_v2(_db, sql, -1, out var stmt, IntPtr.Zero);
        if (rc != OK) throw new SqliteException(ErrMsg() + " [" + sql + "]", rc);
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                int idx = i + 1;
                rc = args[i] switch
                {
                    null => sqlite3_bind_null(stmt, idx),
                    bool b => sqlite3_bind_int64(stmt, idx, b ? 1 : 0),
                    int n => sqlite3_bind_int64(stmt, idx, n),
                    long n => sqlite3_bind_int64(stmt, idx, n),
                    Enum e => sqlite3_bind_text(stmt, idx, e.ToString(), -1, Transient),
                    DateTime d => sqlite3_bind_text(stmt, idx, d.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), -1, Transient),
                    string s => sqlite3_bind_text(stmt, idx, s, -1, Transient),
                    var o => sqlite3_bind_text(stmt, idx, Convert.ToString(o, CultureInfo.InvariantCulture) ?? "", -1, Transient)
                };
                if (rc != OK) throw new SqliteException(ErrMsg(), rc);
            }
            return stmt;
        }
        catch { sqlite3_finalize(stmt); throw; }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_db != IntPtr.Zero) { sqlite3_close_v2(_db); _db = IntPtr.Zero; }
        }
    }
}
