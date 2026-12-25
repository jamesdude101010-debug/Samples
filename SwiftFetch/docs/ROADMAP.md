# Development roadmap

| Phase | Deliverable | Exit criteria |
|---|---|---|
| **0 (done)** | Architecture, inventory, schema | docs in this folder |
| **1 (done)** | Engine + SQLite + test server + tests + CLI | Release tests include Windows execution and >2 GiB coverage (see `MATRIX.md`) |
| 1b (partial) | **Windows verification pass**: build, run suite, run CLI, NTFS sparse path, `winsqlite3` | Windows solution and UI smoke pass; browser and clean-VM installer tests remain |
| 2 (implemented) | Core services: categories, persisted queues, scheduler, settings, clipboard capture, logging | core and engine tests |
| 3 (implemented) | Native host + named-pipe bridge + protocol support | browser runtime tests pending |
| 4 (partial) | Chrome/Edge/Firefox adapters and extension packaging | download capture packaged; media panel and browser runtime matrix pending |
| 5 (implemented/build verified) | WPF shell: main window, menus, toolbar, list, categories | Windows build green; screenshot diff pending |
| 6 (partial) | Options, Scheduler, queue manager, Download File Info, and Grabber dialogs | screenshot-specific subdialogs and settings enforcement remain |
| 7 (partial) | Batch expansion, JSON import/export, bounded site crawler | FTP, quick-update and integrated media feature remain |
| 8 (implemented) | Self-contained per-user setup executable and extension archives | clean-VM install test pending |
| 9 | Full regression, performance runs on real internet servers, polish | acceptance criteria in the master prompt |

Browser-store/runtime and clean-machine installation still need external verification. The supplied IDM screenshots have been reviewed; remaining gaps are listed in `FEATURE_INVENTORY.md`.
