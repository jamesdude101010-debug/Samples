namespace SwiftFetch.Storage.Sqlite;

/// <summary>Versioned schema (PRAGMA user_version). Each migration runs in one transaction.</summary>
internal static class Schema
{
    public const int CurrentVersion = 1;

    public const string V1 = """
        CREATE TABLE categories (
            id                INTEGER PRIMARY KEY AUTOINCREMENT,
            name              TEXT NOT NULL UNIQUE,
            default_directory TEXT,
            extensions        TEXT NOT NULL DEFAULT '',   -- space separated, lower case, no dot
            is_builtin        INTEGER NOT NULL DEFAULT 0,
            sort_order        INTEGER NOT NULL DEFAULT 0
        );

        CREATE TABLE queues (
            id             INTEGER PRIMARY KEY AUTOINCREMENT,
            name           TEXT NOT NULL UNIQUE,
            kind           TEXT NOT NULL DEFAULT 'download' CHECK (kind IN ('download','sync')),
            is_main        INTEGER NOT NULL DEFAULT 0,
            max_concurrent INTEGER NOT NULL DEFAULT 0,    -- 0 = engine default
            sort_order     INTEGER NOT NULL DEFAULT 0
        );

        CREATE TABLE downloads (
            id               INTEGER PRIMARY KEY AUTOINCREMENT,
            url              TEXT NOT NULL,
            resolved_url     TEXT,
            referrer         TEXT,
            user_agent       TEXT,
            cookies          TEXT,
            headers_json     TEXT,
            username         TEXT,
            password_enc     TEXT,
            directory        TEXT NOT NULL,
            file_name        TEXT NOT NULL,
            file_name_locked INTEGER NOT NULL DEFAULT 0,
            name_resolved    INTEGER NOT NULL DEFAULT 0,
            part_path        TEXT,
            final_path       TEXT,
            total_size       INTEGER NOT NULL DEFAULT -1,
            accepts_ranges   INTEGER NOT NULL DEFAULT 0,
            etag             TEXT,
            last_modified    TEXT,
            content_type     TEXT,
            state            TEXT NOT NULL,
            error_message    TEXT,
            retry_count      INTEGER NOT NULL DEFAULT 0,
            max_connections  INTEGER NOT NULL DEFAULT 0,
            speed_limit      INTEGER NOT NULL DEFAULT 0,
            duplicate_policy TEXT NOT NULL DEFAULT 'AutoRename',
            expected_sha256  TEXT,
            description      TEXT,
            category_id      INTEGER REFERENCES categories(id) ON DELETE SET NULL,
            queue_id         INTEGER REFERENCES queues(id) ON DELETE SET NULL,
            priority         INTEGER NOT NULL DEFAULT 0,
            bytes_downloaded INTEGER NOT NULL DEFAULT 0,
            created_utc      TEXT NOT NULL,
            started_utc      TEXT,
            completed_utc    TEXT
        );
        CREATE INDEX ix_downloads_state    ON downloads(state);
        CREATE INDEX ix_downloads_queue    ON downloads(queue_id);
        CREATE INDEX ix_downloads_category ON downloads(category_id);

        CREATE TABLE segments (
            download_id  INTEGER NOT NULL REFERENCES downloads(id) ON DELETE CASCADE,
            idx          INTEGER NOT NULL,
            start_offset INTEGER NOT NULL,
            end_offset   INTEGER NOT NULL,              -- inclusive; -1 = until EOF (unknown size)
            written      INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY (download_id, idx)
        ) WITHOUT ROWID;

        CREATE TABLE settings (
            key   TEXT PRIMARY KEY,
            value TEXT NOT NULL
        );

        CREATE TABLE site_logins (
            id           INTEGER PRIMARY KEY AUTOINCREMENT,
            host_pattern TEXT NOT NULL UNIQUE,
            username     TEXT NOT NULL,
            password_enc TEXT NOT NULL,
            created_utc  TEXT NOT NULL
        );

        CREATE TABLE site_rules (            -- browser-integration exclusions / always-intercept lists
            id      INTEGER PRIMARY KEY AUTOINCREMENT,
            pattern TEXT NOT NULL,
            action  TEXT NOT NULL CHECK (action IN ('never_intercept','always_intercept'))
        );

        CREATE TABLE schedules (
            id              INTEGER PRIMARY KEY AUTOINCREMENT,
            name            TEXT NOT NULL,
            enabled         INTEGER NOT NULL DEFAULT 1,
            queue_id        INTEGER REFERENCES queues(id) ON DELETE CASCADE,
            start_time      TEXT,                          -- local HH:mm
            stop_time       TEXT,
            days_mask       INTEGER NOT NULL DEFAULT 127,  -- bit0 = Monday … bit6 = Sunday
            run_once_date   TEXT,
            max_concurrent  INTEGER NOT NULL DEFAULT 0,
            speed_limit     INTEGER NOT NULL DEFAULT 0,
            on_complete     TEXT NOT NULL DEFAULT 'none' CHECK (on_complete IN ('none','exit_app','hang_up','sleep','hibernate','shutdown')),
            on_complete_force INTEGER NOT NULL DEFAULT 0,
            retry_attempts  INTEGER NOT NULL DEFAULT 0,
            created_utc     TEXT NOT NULL
        );

        CREATE TABLE grabber_projects (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            name        TEXT NOT NULL,
            start_url   TEXT NOT NULL,
            config_json TEXT NOT NULL,
            state       TEXT NOT NULL DEFAULT 'idle',
            schedule_id INTEGER REFERENCES schedules(id) ON DELETE SET NULL,
            created_utc TEXT NOT NULL
        );

        CREATE TABLE download_log (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            download_id INTEGER REFERENCES downloads(id) ON DELETE CASCADE,
            ts_utc      TEXT NOT NULL,
            level       TEXT NOT NULL,
            message     TEXT NOT NULL
        );
        CREATE INDEX ix_log_download ON download_log(download_id);

        INSERT INTO categories(name, extensions, is_builtin, sort_order) VALUES
            ('Compressed', '7z arj bz2 gz gzip lzh rar sit sitx tar tgz xz z zip zst', 1, 1),
            ('Documents',  'doc docx epub mobi odt pdf ppt pptx rtf txt xls xlsx csv', 1, 2),
            ('Music',      'aac aif flac m4a mid mp3 ogg opus wav wma', 1, 3),
            ('Programs',   'apk appx bat deb dmg exe iso msi msix pkg rpm', 1, 4),
            ('Video',      '3gp avi flv m4v mkv mov mp4 mpeg mpg webm wmv', 1, 5);

        INSERT INTO queues(name, kind, is_main, sort_order) VALUES
            ('Main download queue', 'download', 1, 1),
            ('Synchronization queue', 'sync', 1, 2);
        """;
}
