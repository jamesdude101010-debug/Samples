# SwiftFetch — Architecture

SwiftFetch is an original-branded recreation of the *functionality and workflow* of Internet Download Manager (IDM).
No IDM code, logos or assets are used. Visual fidelity work waits for the reference screenshots (see `UI_SCREEN_INVENTORY.md`).

## 1. Stack decisions (and the two deviations)

| Area | Choice | Why |
|---|---|---|
| Desktop | C# / .NET 8 + WPF | As requested; best Windows shell integration, Native AOT not needed |
| Engine | .NET 8 class library, **BCL only** | Zero dependencies: UI-independent, testable, can later be hosted in a service |
| Persistence | SQLite, WAL mode | As requested |
| Extensions | TypeScript + Manifest V3 (Chrome, Edge) | As requested |
| Native host | Separate .NET 8 console exe | Native Messaging requires a stdio process launched by the browser |

**Deviation 1 – SQLite access.** `Microsoft.Data.Sqlite` cannot be restored in the build sandbox (NuGet is unreachable), so
`SwiftFetch.Storage.Sqlite` binds the system SQLite directly via P/Invoke (`winsqlite3.dll` ships with Windows 10+;
`libsqlite3` on Linux/macOS; `SWIFTFETCH_SQLITE_PATH` overrides). It sits behind `IDownloadStore`, so swapping in
`Microsoft.Data.Sqlite` later is a one-file change. The SQL and schema are standard and identical either way.

**Deviation 2 – tests.** xunit cannot be restored offline, so `SwiftFetch.Engine.Tests` ships a ~100-line xUnit-shaped
harness (`[Fact]`, `Assert.*`, JUnit XML output). Migrating = swap the `using`s. Nothing else changes.

## 2. Solution layout

```
SwiftFetch/
  SwiftFetch.sln  nuget.config  Directory.Build.props
  src/
    SwiftFetch.Engine/            DONE  download engine (no dependencies)
    SwiftFetch.Storage.Sqlite/    DONE  SQLite binding, schema v1, SqliteDownloadStore
    SwiftFetch.TestServer/        DONE  real HTTP/HTTPS fault-injecting server (library + stand-alone exe)
    SwiftFetch.Cli/               DONE  developer front-end: get / list / resume
    SwiftFetch.App/               DONE  WPF shell (see §4)
    SwiftFetch.NativeHost/        DONE  native-messaging host (see NATIVE_MESSAGING.md)
    SwiftFetch.Installer/         DONE  per-user PowerShell packaging/registration
  extensions/                     DONE  Chrome/Edge MV3 sources (see §5)
  tests/SwiftFetch.Engine.Tests/  DONE  87 tests
  docs/  scripts/
```

## 3. Download engine (implemented)

```
                    ┌────────────────────── DownloadEngine ──────────────────────┐
 UI / host ───────▶ │ AddAsync · Resume · PauseAsync · RemoveAsync · ShutdownAsync│
                    │ slot scheduler (MaxConcurrentDownloads, priority, FIFO)     │
                    │ name reservation (unique final paths) · GlobalLimiter       │
                    └───────┬───────────────────────────────┬────────────────────┘
                            │ owns                          │ persists via
                   ┌────────▼────────┐               ┌──────▼───────┐
                   │  DownloadJob    │               │IDownloadStore│ ← InMemory | Sqlite
                   │ state machine   │               └──────────────┘
                   └──┬───────────┬──┘
        probe/GET     │           │ N workers
   ┌──────────────────▼─┐   ┌─────▼────────────┐   ┌──────────────┐
   │    HttpFetcher     │   │ LiveSegment[]    │──▶│ part file    │ RandomAccess.WriteAsync at offset
   │ manual redirects,  │   │ reserve/commit,  │   │ (sparse,     │ + periodic FlushToDisk → checkpoint
   │ Range/If-Range,    │   │ work-stealing    │   │  preallocated)│
   │ per-host creds     │   │ split            │   └──────┬───────┘
   └────────────────────┘   └──────────────────┘          │ on completion
                                                          ▼  verify size/SHA-256, move to unique final name
```

**State machine:** `Paused → Queued → Connecting → Downloading → Finalizing → Completed`; any active state → `Paused` (user /
shutdown) or `Failed` (retries exhausted / fatal). `Failed` and `Paused` are both resumable ("Retry" == `Resume`).

**Key design decisions**

1. *Probe by behaviour.* `GET Range: bytes=0-0`: 206 ⇒ ranges work and total size comes from `Content-Range`; 200 ⇒ single stream
   (size from `Content-Length` if any); 416 ⇒ empty file. `Accept-Ranges` is never trusted on its own.
2. *One preallocated part file, positional writes* (`<name>.<id>.sfpart`) instead of per-segment temp files + merge. No end-of-download
   concatenation pass; segments are independent. On NTFS the file is marked sparse first (avoids zero-filling below each segment's offset).
3. *Crash-safe progress.* A segment's `Written` counter advances only **after** the disk write completes. A checkpoint flushes the file
   first and then stores the counters, so the store never claims bytes that are not on disk. Unwritten reservations are discarded on retry.
4. *Dynamic segmentation (work stealing).* When a worker finishes and nothing is unassigned, the segment with the most unclaimed bytes is
   split; the split point is always beyond the owner's reserved bytes, under a per-segment lock.
5. *Retry model.* Per-segment exponential back-off with jitter; counter resets whenever a failed attempt made progress; honours
   `Retry-After`; permanent errors (4xx except 408/429, TLS, disk, integrity) are not retried. Stalls are cut by a per-read timeout.
6. *Adaptive connections.* 429/503 on an extra connection releases that connection and lowers the cap for the rest of the download.
7. *Safety nets.* `ResourceChanged` (size/ETag/Last-Modified differ, `If-Range` answered with 200) ⇒ discard partial data and restart once or
   twice; `RangeNotHonored` ⇒ fall back to single stream; part file missing or wrong length ⇒ restart.
8. *Names.* User name > `Content-Disposition` (RFC 6266/5987/2047) > final URL after redirects > `download`. Sanitised for Windows
   (reserved characters, device names, trailing dots, ≤200 chars, surrogate-safe). Unique across disk **and** other unfinished downloads;
   re-checked at the final move.
9. *Credentials never leave the original host* (auth header and `Cookie` dropped on cross-host redirects).

**Engine API surface used by the UI:** `AddAsync`, `Resume/ResumeAll`, `PauseAsync/PauseAllAsync`, `RemoveAsync/RemoveCompletedAsync`,
`Jobs`, `PreviewPath` (for the "Download File Info" dialog), `SetGlobalSpeedLimit`, events `JobAdded/JobRemoved/JobStateChanged/JobProgress`,
`DownloadJob.GetProgress()` (fraction, speed, ETA, active connections, **per-segment progress** for IDM-style segment bars).

## 4. Desktop application module structure (planned: `SwiftFetch.App`)

MVVM, one project per concern so the engine/host can be reused by a future tray service.

```
SwiftFetch.App/
  Shell/            MainWindow, MenuBar (Tasks/File/Downloads/View/Options/Help), Toolbar, StatusBar, TrayIcon
  Views/            DownloadListView, CategoryTreeView (categories + Queues node), SearchBox
  Dialogs/          AddUrl, DownloadFileInfo, DownloadProgress (with segment chart), FileProperties, DownloadComplete,
                    Options (tabs), Scheduler, QueueEditor, SiteGrabber (wizard + project list), Batch/Pattern download,
                    ClipboardPrompt, LoginPrompt, About, FileTypeEditor, ExportImport
  ViewModels/       one per view/dialog; DownloadItemViewModel wraps DownloadJob + progress events (UI-thread marshalling)
  Services/         CategoryService, QueueService, SchedulerService, ClipboardMonitor, NotificationService, SoundService,
                    BrowserBridgeServer (named pipe), SettingsService (SQLite `settings`), ShutdownActionService, DpapiSecretProtector
  Resources/        original icons/styles (IDM-reference layout once screenshots arrive)
```

## 5. Browser extensions (planned) — shared codebase, two thin adapters

```
extensions/
  shared/src/   background/ (service worker: downloads.onCreated interception, webRequest observer,
                             contextMenus, native-port manager with reconnect/backoff, message validation)
                content/    (link/media detection, page-context probes; no browsing-history collection)
                popup/      (connection state, current-page media list, quick settings)
                options/    (interception rules, file-type list, site exclusions, confirmation behaviour)
                protocol/   (typed request/response schemas, version negotiation — mirrors NativeHost)
  chrome/       manifest.json (MV3) + build script → .zip / .crx
  edge/         manifest.json (MV3, Edge-specific fields/store metadata) → .zip
```
Both are built from `shared/` with an esbuild script; the adapters only differ in manifest keys and store packaging. Edge is **not** assumed to
behave like Chrome: it gets its own install/native-host-registration test pass.

## 6. Native messaging architecture

See `NATIVE_MESSAGING.md`.

## 7. Cross-cutting

* **Logging:** `Microsoft.Extensions.Logging`-style abstraction (not yet added: needs NuGet) → rolling file in `%LOCALAPPDATA%\SwiftFetch\logs`,
  per-download log rows in `download_log`.
* **Secrets:** `ISecretProtector`; WPF app supplies DPAPI (`ProtectedData`). Engine default is a no-op (documented limitation).
* **Single instance:** named mutex + named pipe; second launch forwards its args to the first.
* **Updates / install:** per-user MSIX or WiX MSI; registers native-messaging host keys under HKCU.
