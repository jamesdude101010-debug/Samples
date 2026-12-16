# Development roadmap

| Phase | Deliverable | Exit criteria |
|---|---|---|
| **0 (done)** | Architecture, inventory, schema | docs in this folder |
| **1 (done)** | Engine + SQLite + test server + tests + CLI | 87/87 tests green on Linux (see `MATRIX.md`) |
| 1b | **Windows verification pass**: build, run suite, run CLI, NTFS sparse path, `winsqlite3` | suite green on Windows 10/11 |
| 2 | Core services: categories, queues, scheduler (time rules + on-finish actions), settings service, DPAPI protector, clipboard monitor, logging | unit tests + engine integration tests |
| 3 | Native host + named-pipe bridge + protocol tests with a fake extension | contract tests, reconnect tests |
| 4 | Extensions (shared TS core, Chrome adapter, Edge adapter), media detection, packaging | Playwright/Chrome + Edge manual matrix |
| 5 | WPF shell: main window, menus, toolbar, list, categories — **first slice written 2026-12-13** (logic tested in `App.Core`; XAML not yet compiled; screenshots D1–D9 received) | builds + side-by-side screenshot diff on Windows |
| 6 | All dialogs (D4–D20) | per-dialog diff + behaviour tests |
| 7 | Site Grabber, batch download, import/export, quick-update, FTP (if confirmed in scope) | |
| 8 | Installer/uninstaller (WiX/MSIX), host registration, auto-start, update | clean-VM install test |
| 9 | Full regression, performance runs on real internet servers, polish | acceptance criteria in the master prompt |

Phases 4–9 cannot be *verified* in the current sandbox (no Windows, no browsers, no IDM, no screenshots). Code can be written here; the
checks that need a real Windows/Chrome/Edge machine will be listed as "unverified" until you run them.
