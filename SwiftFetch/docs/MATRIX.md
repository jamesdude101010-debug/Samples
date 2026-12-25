# Feature implementation & testing matrix (updated 2026-12-25 — Windows feature/parity pass)

Legend — Researched: ✔ docs read / ◐ partial / ✘ none · Implemented: ✔ / ◐ partial / ✘ · Tested: ✔ executed & passing here / ✘ not executed. "Tested" means a test
actually ran on this Windows 11 development machine (.NET 10 SDK targeting .NET 8, SQLite 3.53.4). Browser-store and clean-VM checks remain unverified.

| Feature | Researched | Implemented | Tested | Notes |
|---|---|---|---|---|
| HTTP + HTTPS download | ✔ | ✔ | ✔ | self-signed HTTPS tested; cert errors fatal unless opted in |
| Redirects (abs/relative, loops, cross-host credential strip) | ✔ | ✔ | ✔ | |
| Range probe / range detection by behaviour | ✔ | ✔ | ✔ | |
| Multi-connection segmented download | ✔ | ✔ | ✔ | concurrency verified server-side |
| Dynamic segmentation (work stealing) | ◐ | ✔ | ✔ | incl. 12-case randomised stress |
| Single-connection / no-range fallback | ✔ | ✔ | ✔ | also "server stops honouring Range mid-way" |
| Unknown file size (chunked, close-delimited) | ✔ | ✔ | ✔ | resume of unknown-size w/o ranges restarts (by design) |
| Pause / resume (offset-exact) | ✔ | ✔ | ✔ | repeated pause/resume ×4 verified byte-identical |
| Resume validation (ETag/size/Last-Modified/If-Range) | ✔ | ✔ | ✔ | |
| Retry, back-off, Retry-After, stall timeout | ✔ | ✔ | ✔ | |
| Network outage recovery | ✔ | ✔ | ✔ | simulated by RST + refused connections (not a real NIC unplug) |
| Adaptive connection reduction (429/503) | ◐ | ✔ | ✔ | |
| Large files > 2 GiB | ✔ | ✔ | ✔ | 2.5 GiB + 13 B, 8 conns, SHA-256 verified (slow test); >4 GiB not run |
| Disk-space pre-check, sparse file | ✔ | ✔ | ✘ | sparse flag is Windows-only code; disk-full path not exercised |
| Duplicate filename handling | ✔ | ✔ | ✔ | incl. name taken mid-download |
| File-name derivation + Windows sanitising + Unicode/long names | ✔ | ✔ | ✔ | |
| Progress / speed / ETA / per-segment progress | ✔ | ✔ | ✔ | |
| Per-download + global speed limit | ✔ | ✔ | ✔ | |
| Concurrency limit + priority | ◐ | ✔ | ✔ | per-queue limits implemented; dedicated engine coverage added |
| Auth: Basic, Referer, Cookie | ✔ | ✔ | ✔ | NTLM/Digest ⬜ |
| SHA-256 integrity check | – | ✔ | ✔ | |
| Persistence (SQLite) + restart recovery | ✔ | ✔ | ✔ | graceful restart + simulated-crash state |
| True power-loss / process-kill durability | – | ◐ | ✘ | design is checkpoint-after-flush; not yet killed mid-write |
| Password encryption at rest | ✔ | ◐ | ✔ (hook) | interface tested with a fake; DPAPI implementation ⬜ |
| SQLite on Windows (`winsqlite3.dll`) | ✔ | ✔ | ✘ | **needs Windows run** |
| Categories / queues / scheduler services | ✔ | ✔ | ✔ | persisted queues, assignments, per-queue controls, scheduler service |
| Clipboard monitor | ◐ | ✔ | ✔ | auto-start eligible URL capture when enabled |
| Site Grabber | ◐ | ◐ | ✔ | bounded same-host crawler, file type/size filtering, enqueue behavior |
| FTP, batch patterns, import/export, quick update | ◐ | ◐ | ✔ | numeric batch patterns and JSON import/export; FTP/quick-update missing |
| Native messaging host + protocol | ◐ | ✔ | ◐ | starts app when missing; real browser runtime pending |
| Chrome extension | ◐ | ✔ | ◐ | valid ZIP contents/syntax checked; browser runtime pending |
| Edge extension | ◐ | ✔ | ◐ | valid ZIP contents/syntax checked; browser runtime pending |
| Firefox WebExtension | ◐ | ✔ | ◐ | ZIP contents/syntax checked; browser runtime pending |
| Media detection | ◐ | ◐ | ✘ | helper only; no integrated panel |
| Desktop UI logic (menus, toolbar, enable rules, formatting, view-models, find, delete flows) | ✔ | ✔ | ✔ | `SwiftFetch.App.Core`, 22 tests incl. real-engine view-model tests |
| App settings model (nine screenshot tabs' values, JSON in SQLite) | ✔ | ✔ | ✔ | defaults match screenshots; some options are informational/unwired |
| Auto-start file-type / excluded-site filter | ✔ | ✔ | ✔ | wildcard semantics (`R0*`, `*.host`) |
| Category classification + per-category folder (`Downloads\Programs`) | ◐ | ✔ | ✔ | IDM's per-category extension lists unverified (ours are defaults) |
| WPF windows: main, Add URL, download status (3 tabs), delete choice, find, complete | ✔ | ✔ | ✔ | Windows build + UI smoke |
| WPF: Options, Scheduler, Download File Info, queue manager, grabber | ◐ | ✔ | ◐ | core flows tested; not pixel-identical to IDM |
| Installer / uninstaller | ◐ | ✔ | ◐ | self-contained setup and extension ZIPs generated; clean-machine install pending |
| Visual comparison vs IDM | ✔ | ◐ | ◐ | supplied screenshots reviewed; layout/settings gaps remain |

## Test totals
Final current-run totals: engine/core harness 137 passed, 0 failed, 0 skipped (including the 2.5 GiB test); WPF UI smoke 176 passed, 0 failed. Both ran on Windows 10.0.26300 with .NET 8.0.34. The UI smoke suite does not cover every settings control, scheduler state, browser integration, or installer workflow.
By area (engine, first delivery): file names 7 · segments 6 · speed/limiter 4 · retry 2 · SQLite store 10 · HTTP fetcher 10 · engine basic 20 · resume 6 · recovery/persistence 10 · scheduling/progress 11 · large file 1.

## Bugs found by the tests (and fixed)
1. After a pause, segments that had been in flight stayed flagged "assigned", so resuming started no workers and failed with "incomplete segments" — fixed by releasing
   all assignments when a run starts (`RunWorkersAsync`). Caught by `Pause_and_resume…` and `Restart_after_graceful_shutdown…`.
2. Several of my own assertions measured server-side "bytes sent", which over-counts when the client intentionally abandons a request after a split; they now
   assert request offsets instead. (Test bug, not engine bug — noted because it changed what the tests prove.)

3. A clean-tree verification run exposed one flaky assertion (`Single_connection_setting…` read the server's max-concurrency counter, which can briefly count the finished
   probe request). Replaced by an exact check of the single data request's byte range; then 40 repeats + 4 full-suite runs were clean.

## Known weak spots
* Timing-based tests (rate limiter, speed limits, throttled servers) use generous ranges; a heavily loaded CI box could flake.
* "Network outage" is simulated at the server (RST / refuse). Real adapter loss, DNS failure and captive portals are untested.
* Loopback is far faster and lossless compared with the real internet; performance claims (speed-up vs single connection) are **not** made or measured.
