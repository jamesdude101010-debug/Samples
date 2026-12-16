# UI screen inventory (matched against your IDM screenshots — see `UI_REFERENCE_SPEC.md` for what each one shows)

For every screen below, once a screenshot arrives I will record: window size & resize behaviour · control positions · fonts/sizes · colours ·
spacing · icons (re-drawn as original assets with the same *role/position*) · default selections · hover/click/keyboard behaviour · enable/disable rules ·
validation messages · the state change caused by each action. The matching WPF window then gets a screenshot-diff check.

## Desktop (WPF)
| # | Screen | Engine hooks already available | Screenshot received |
|---|---|---|---|
| D1 | Main window: menu bar, toolbar, categories pane, download list, status area | `Jobs`, `JobStateChanged`, `JobProgress` | ✔ |
| D2 | Menus: Tasks, File, Downloads, View, Options, Help (+ every submenu) | commands map 1:1 to engine API | ✔ (menus D2–D6) |
| D3 | List context menu; category context menu; queue context menu; column-header menu | | ☐ (context menus missing) |
| D4 | Add URL | `AddAsync` (+ auth fields) | ✔ (Add URL) |
| D5 | Download File Info | `PreviewPath`, category lookup | ☐ (File Info dialog missing) |
| D6 | Download progress (info + segment chart + options) | `GetProgress().Segments` | ✔ (status window, 3 tabs) |
| D7 | Download complete | `StateChanged → Completed` | ☐ |
| D8 | File Properties | `Snapshot()`, editable URL/path/login/referer | ☐ |
| D9 | Options — one screenshot per tab | `EngineOptions`, `settings` table | ✔ (8 tabs) |
| D10 | Scheduler (queue list, start/stop, days, limits, on-finish) | queue service ⬜ | ☐ |
| D11 | Queue editor / "Add to queue" flows | | ☐ |
| D12 | Site Grabber wizard (each page) + project list | grabber ⬜ | ☐ |
| D13 | Batch / pattern download | | ☐ |
| D14 | Clipboard monitor prompt | | ☐ |
| D15 | Site-login prompt / auth-required prompt | `AuthenticationRequiredException` surfaced as Failed message | ☐ |
| D16 | Delete confirmations, error dialogs, "file exists" prompt | | ☐ |
| D17 | Tray icon + menu; balloon/toast notifications | | ☐ |
| D18 | File-type / category editor | | ☐ |
| D19 | Import / export | | ☐ |
| D20 | About; update dialog | | ☐ |

## Browser extension (Chrome + Edge)
| # | Screen | Screenshot received |
|---|---|---|
| E1 | Toolbar icon states (connected / disconnected / disabled) and badge | ☐ |
| E2 | Popup (header, buttons, connection indicator, settings link) | ☐ |
| E3 | In-page video download panel (floating button, quality list, positions) | ☐ |
| E4 | Context-menu entries (link, media, page, selection) | ☐ |
| E5 | Options page (interception, file types, exclusions, confirmation) | ☐ |
| E6 | Download-capture confirmation / fallback notice | ☐ |
| E7 | Native-host-missing / app-not-running states | ☐ |
