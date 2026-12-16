# Database design (SQLite, schema v1 — `src/SwiftFetch.Storage.Sqlite/Schema.cs`)

`PRAGMA journal_mode=WAL; synchronous=NORMAL; foreign_keys=ON`. Versioned with `PRAGMA user_version`; a database newer than the build is refused.
Migrations run inside one `BEGIN IMMEDIATE … COMMIT`.

| Table | Purpose | Status |
|---|---|---|
| `downloads` | one row per download: url, resolved_url, headers/cookies/credentials, directory, file_name, part_path, final_path, total_size (-1 unknown), accepts_ranges, etag, last_modified, state, error_message, retry_count, max_connections, speed_limit, duplicate_policy, expected_sha256, category_id, queue_id, priority, bytes_downloaded, timestamps | **used + tested** |
| `segments` | `(download_id, idx)` → start_offset, end_offset (inclusive, -1 = to EOF), written; cascade-deleted with the download | **used + tested** |
| `settings` | key/value (Options dialog values, window state, interception rules) | **used + tested** (accessors) |
| `categories` | name, default_directory, extensions; seeded: Compressed, Documents, Music, Programs, Video | schema + seed tested; no service code yet |
| `queues` | name, kind (`download`/`sync`), is_main, max_concurrent; seeded: Main download queue, Synchronization queue | schema + seed tested; no service code yet |
| `schedules` | per-queue start/stop time, day mask, one-off date, concurrency, speed limit, on-complete action (exit app / hang up / sleep / hibernate / shutdown) | schema only |
| `site_logins` | host pattern → username + encrypted password | schema only |
| `site_rules` | never/always-intercept patterns for browser integration | schema only |
| `grabber_projects` | Site Grabber projects (JSON config), optional schedule | schema only |
| `download_log` | per-download diagnostic lines | schema only |

**Write patterns.** `Insert/Update` = one transaction (row + segments). `SaveProgress` (every 2 s per active download) = one transaction updating
`bytes_downloaded` and upserting segment rows via `INSERT OR REPLACE` (works on every SQLite version, incl. older `winsqlite3`).
Passwords go through `ISecretProtector` before they touch the file.
