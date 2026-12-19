# Feature implementation & testing matrix (updated 2026-12-19, third delivery — Windows UI repair; see WINDOWS_UI_FIX_REPORT.md)

Legend — Researched: ✔ docs read / ◐ partial / ✘ none · Implemented: ✔ / ◐ partial / ✘ · Tested: ✔ executed & passing here / ✘ not executed. "Tested" means a test
actually ran in this sandbox (Ubuntu 24.04, .NET 8.0.134, SQLite 3.45.1). **Nothing has been run on Windows yet.**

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
| Concurrency limit + priority | ◐ | ✔ | ✔ | per-queue limits ⬜ |
| Auth: Basic, Referer, Cookie | ✔ | ✔ | ✔ | NTLM/Digest ⬜ |
| SHA-256 integrity check | – | ✔ | ✔ | |
| Persistence (SQLite) + restart recovery | ✔ | ✔ | ✔ | graceful restart + simulated-crash state |
| True power-loss / process-kill durability | – | ◐ | ✘ | design is checkpoint-after-flush; not yet killed mid-write |
| Password encryption at rest | ✔ | ◐ | ✔ (hook) | interface tested with a fake; DPAPI implementation ⬜ |
| SQLite on Windows (`winsqlite3.dll`) | ✔ | ✔ | ✘ | **needs Windows run** |
| Categories / queues / scheduler services | ✔ | ✘ | ✘ | schema + seed only |
| Clipboard monitor | ◐ | ✘ | ✘ | |
| Site Grabber | ◐ | ✘ | ✘ | |
| FTP, batch patterns, import/export, quick update | ◐ | ✘ | ✘ | |
| Native messaging host + protocol | ◐ | ✘ | ✘ | design in NATIVE_MESSAGING.md |
| Chrome extension | ◐ | ✘ | ✘ | |
| Edge extension | ◐ | ✘ | ✘ | |
| Media detection | ◐ | ✘ | ✘ | |
| Desktop UI logic (menus, toolbar, enable rules, formatting, view-models, find, delete flows) | ✔ | ✔ | ✔ | `SwiftFetch.App.Core`, 22 tests incl. real-engine view-model tests |
| App settings model (all 8 Options tabs' values, JSON in SQLite) | ✔ | ✔ | ✔ | defaults match screenshots; **Options window UI ✘** |
| Auto-start file-type / excluded-site filter | ✔ | ✔ | ✔ | wildcard semantics (`R0*`, `*.host`) |
| Category classification + per-category folder (`Downloads\Programs`) | ◐ | ✔ | ✔ | IDM's per-category extension lists unverified (ours are defaults) |
| WPF windows: main, Add URL, download status (3 tabs), delete choice, find, complete | ✔ | ✔ (written) | ✘ | **never compiled or run** — XAML well-formedness only checked; needs your Windows build |
| WPF: Options window, Scheduler, Download File Info, queue UI, grabber UI, tray | ◐ | ✘ | ✘ | Options tabs are fully specified; not yet written |
| Installer / uninstaller | ✘ | ✘ | ✘ | |
| Visual comparison vs IDM | ✘ | ✘ | ✘ | needs screenshots |

## Test totals (see `TestResults/results.txt`) — updated at the end of this file
129 tests · 129 passed · 0 failed · 0 skipped (incl. the 2.5 GiB test, Release, Linux). Engine/logic only — **none of these tests exercise WPF**. The WPF layer has: XAML lint ✔, C# compile against real WPF references ✔, MSBuild/XAML compile ✘ (not possible here), runtime ✘ (UI smoke test written, awaiting a Windows run).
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
