# Feature inventory

**Sources.** IDM 6.43 screenshots supplied for the main window, menus, Add URL, all nine Configuration tabs, and download status. No IDM binaries were inspected.
Status below describes SwiftFetch as it currently exists; screenshot layout matching does not imply implementation of every underlying IDM service.

Legend: ✅ implemented and tested · 🟡 partial or not verified end-to-end · ⬜ missing

## 1. Download engine
| Feature | Source | Status |
|---|---|---|
| HTTP / HTTPS, redirects | public | ✅ |
| Multi-connection (segmented) download, up to 32 connections | features page ("divides downloads into multiple streams") | ✅ (1–64 configurable) |
| **Dynamic segmentation** (re-split as connections finish) | features page / "Dynamic Segmentation and Performance" page | ✅ own algorithm; IDM's exact heuristics **[UNVERIFIED]** |
| Resume from last position when server supports it | main-window help | ✅ |
| Single-stream fallback when no range support | engineering requirement | ✅ |
| Retry / reconnect / network-outage recovery | public | ✅ |
| Speed limit (per download + global) | features page ("download limits") | ✅ |
| Authentication (Basic) per download | Add-URL help ("Use authorization") | ✅ Basic only; NTLM/Digest/Negotiate ⬜ |
| FTP | IDM supports FTP **[UNVERIFIED in detail]** | ⬜ (explicitly rejected today) |
| Proxy (system / manual / auth) | Options → Proxy | 🟡 system/manual HTTP proxy and credentials; settings apply after restart; PAC/SOCKS/per-protocol rules unimplemented |
| Auto/manual update of download address ("Quick update") | features page | ⬜ |
| Import / export download jobs | menus | 🟡 JSON job lists; browser/IDM formats unsupported |
| Batch download (URL patterns, e.g. `file[001-100].jpg`) | Tasks menu | 🟡 numeric URL ranges; pattern parsing is intentionally limited |
| Antivirus hook after download | features page | ⬜ |
| Integrity check (SHA-256) | engineering addition | ✅ |
| Duplicate-name handling | Options → Downloads | 🟡 auto-rename/overwrite; the full IDM duplicate-choice dialog is missing |

## 2. Main window (IDM help: columns & toolbar)
Toolbar buttons per IDM help: **Add URL, Start/Resume, Stop, Stop All, Delete, Delete All Completed, Options, Scheduler, Tell a Friend**,
plus (newer builds, **[UNVERIFIED]** exact set/order) Start Queue / Stop Queue with drop-down queue pickers, Grabber.
Buttons enable/disable by selection state. Main actions appear in the **File** menu and the list's right-click menu.
List columns documented: file name, size, status, time left, transfer rate, last-try date, description, **Q** (queue membership); current columns are not sortable.
Left pane: **Categories** tree (All Downloads → Compressed, Documents, Music, Programs, Video, Unfinished, Finished) and a **Queues** node.
Delete confirmation and category filtering are implemented. Queue assignment, queue management, and queue-specific start/stop are implemented. Windows UI smoke suite: 176 checks passed.

## 3. Dialogs (documented behaviour)
| Dialog | Documented behaviour | Status |
|---|---|---|
| Add URL | URL, optional Basic auth, validation | ✅ |
| Download File Info | probe, description, save folder/category, **Start / Download Later / Cancel** | ✅ |
| Download status | status, progress, rate/ETA, resume support, segment rows, Pause/Cancel, limiter/completion tabs | ✅; chart and some IDM-specific completion actions differ |
| Download complete | completion notification/dialog | ✅ |
| File Properties | location, description, URL, credentials, referer | ⬜ |
| Options | all nine screenshot tabs; working settings editor with Cancel isolation | 🟡 several settings are informational or not enforced (see notes below) |
| Scheduler | persisted daily queue start/stop windows and day/time service | 🟡 basic editor; one-time scheduling and full IDM limits/finish-action controls are not exposed |
| Site Grabber | same-host HTTP(S) crawl, depth/type/size filters, queues matching downloads | 🟡 bounded crawl (500 pages/files); no full wizard, sync schedule, or offline relinking |
| Clipboard capture | auto-start eligible copied HTTP(S) URLs when enabled | ✅; no IDM-style prompt |
| Video download panel | floating browser panel with quality choices | ⬜; media helper code is not an integrated feature |

## 4. Categories · 5. Queues & scheduler
* Built-in categories and default folders ✅; user-created categories and category editor ⬜.
* Main/synchronization/extra queues persist. Downloads can be moved through the context menu; queue-specific concurrency and start/stop work. Drag/drop, scheduled clock overlay, and queue assignment in the Add dialog are missing.
* Scheduler starts/stops a selected queue in recurring daily windows. Several on-finish actions exist in the service, but the complete IDM scheduler UI and hang-up integration are not implemented.

## 6. Site Grabber
Bounded same-host crawler is implemented and unit/integration tested. It limits work to 500 pages and 500 queued files; file-size filtering uses HTTP HEAD and skips files without a known length. Offline site mirroring/relinking is not implemented.

## 7. Browser integration (Chrome, Edge; IDM also Firefox/Opera — out of scope here)
* Chrome/Edge MV3 and Firefox extension ZIPs, context-menu capture, file-type/site filters, native messaging, and download redirection are implemented in source. Package contents were validated; real browser installation/runtime tests are still required.
* Cookies are not captured from browser sessions. Advanced integration, browser media panels, and browser-store distribution are missing.

## 8. Video / media detection
Helpers can inspect media metadata, but the browser extension does not yet expose a media panel or quality picker. HLS/DASH downloads are not integrated.
**Never**: DRM circumvention, decrypting protected streams, bypassing access control.

## 9. Misc IDM items from public feature lists
Multilingual UI ⬜ · quick update ⬜ · auto antivirus ⬜ · tell-a-friend (mail action only) · registration/licensing (**not recreated**) · skins/toolbar customisation ⬜ · sound events (settings UI only; playback not wired) · dial-up/VPN control ⬜.

## 10. Persistence and installation
SQLite downloads/settings and JSON-backed queues/schedules/grabber projects persist. A self-contained Windows x64 setup executable and three extension ZIPs are generated under `final\`. Setup registration is implemented but clean-machine installation and real browser registration remain unverified; app single-instance and update support are missing.

## 11. Screenshot comparison and remaining gaps
The supplied D1–D9 references were rechecked against the current main window, Options pages, and download-status dialog. Main-window columns/actions, Add URL/download flow, and the nine Options tabs are represented; Options layout is a simplified single-row tabbed WPF dialog, not pixel-identical.

Features still missing or partial after that comparison: File Properties; sorting; category editing; duplicate-link prompt; full scheduler/queue dialogs and day selection; complete Options subdialogs (browser keys/context-menu/download-panel customization, sound browsing/playback, antivirus); temporary download folder and cumulative download-limit enforcement; dial-up; PAC/SOCKS/FTP; cookies/advanced browser capture; video panel; tray icon; single-instance/update flows. Browser runtime and clean-machine installer tests are not claimed.
