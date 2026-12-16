# Feature inventory

**Sources.** IDM's own help pages ("Main program window", features page, scheduler/queues pages) and public reviews, read in Phase 1.
Anything I could *not* confirm from a source or a screenshot is marked **[UNVERIFIED]** and listed again in §12. Nothing here was taken from
inspecting IDM's binaries. Exact pixel layouts, strings, fonts and colours are deliberately **not** inventoried until screenshots are supplied.

Legend: ✅ implemented and tested here · 🟡 partly · ⬜ not started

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
| Proxy (system / manual / auth) | Options → Proxy | 🟡 engine accepts `IWebProxy`; no settings UI/auth |
| Auto/manual update of download address ("Quick update") | features page | ⬜ |
| Import / export download jobs | Wikipedia feature list | ⬜ |
| Batch download (URL patterns, e.g. `file[001-100].jpg`) | Wikipedia ("Batch downloads") | ⬜ |
| Antivirus hook after download | features page | ⬜ |
| Integrity check (SHA-256) | engineering addition | ✅ |
| Duplicate-name handling | engineering requirement | ✅ auto-rename / overwrite; IDM's "ask" prompt is UI work ⬜ |

## 2. Main window (IDM help: columns & toolbar)
Toolbar buttons per IDM help: **Add URL, Start/Resume, Stop, Stop All, Delete, Delete All Completed, Options, Scheduler, Tell a Friend**,
plus (newer builds, **[UNVERIFIED]** exact set/order) Start Queue / Stop Queue with drop-down queue pickers, Grabber.
Buttons enable/disable by selection state. All controls also appear in the **File** menu and the list's right-click menu.
List columns documented: file name, size, status, time left, transfer rate, last-try date, description, **Q** (queue membership); sortable by header.
Left pane: **Categories** tree (All Downloads → Compressed, Documents, Music, Programs, Video, Unfinished, Finished) and a **Queues** node.
Delete is enabled for complete or paused items and asks for confirmation for incomplete ones. Status: ⬜ (engine ready, UI not started).

## 3. Dialogs (documented behaviour)
| Dialog | Documented behaviour | Status |
|---|---|---|
| Add URL | URL box with history, "Use authorization" (user/password) | ⬜ |
| Download File Info | description, save-to path/category, buttons **Start Download / Download Later / Cancel** | ⬜ (`PreviewPath` exists) |
| Download progress | progress, average speed, ETA, status, resume-capable flag, **per-segment chart**, Pause/Cancel, "Show Download Complete dialog" etc. | ⬜ (`DownloadProgress.Segments` exists) |
| Download complete | open / open folder / close | ⬜ |
| File Properties | location, description, URL, server login, referer | ⬜ |
| Options | tabs **[UNVERIFIED exact list]**: General, File Types, Save To, Connection, Proxy/Socks, Downloads, Site Logins, Sounds, Browser integration/Quick-update settings | ⬜ |
| Scheduler | queue list, start/stop time, days, one-time/periodic, download limits, on-finish actions (exit, hang up, shut down…), Start Now / Stop | ⬜ |
| Site Grabber | wizard: start page, depth, filters, file-type/size filters, save-to, schedule (once/periodic sync) | ⬜ |
| Clipboard monitor prompt | detect copied URLs of enabled file types | ⬜ |
| Video download panel | floating panel in browser over detected media with quality choices | ⬜ |

## 4. Categories · 5. Queues & scheduler
* Categories with extension lists and per-category save folders; user-defined categories. DB seeded ✅, services ⬜.
* **Two main queues** (download, synchronization) plus any number of extra queues (IDM help); queue start/stop manual or scheduled; scheduled queue
  shows a clock overlay; per-file "Add to Queue / Delete from Queue"; drag-and-drop file→queue. Concurrency limit per queue ✅ globally, ⬜ per queue.
* Scheduler on-complete actions need OS integration (exit app / hang up dial-up / sleep / hibernate / shutdown) ⬜ — only through explicit user configuration.

## 6. Site Grabber (spider) — ⬜ whole feature (filters, depth, offline relinking was *criticised* in a public review, so fidelity there is optional).

## 7. Browser integration (Chrome, Edge; IDM also Firefox/Opera — out of scope here)
* Capture downloads, context menu "Download with …", link/media detection, extension popup, file-type filter, "advanced browser integration" (IDM
  hooks the browser deeper than extensions can; **we will only use public MV3 APIs** — feature gap documented in §12). ⬜

## 8. Video / media detection — direct MP4/WebM/MP3 links, HLS (.m3u8) / DASH (.mpd) for non-DRM, authorised streams; quality list; ⬜.
**Never**: DRM circumvention, decrypting protected streams, bypassing access control.

## 9. Misc IDM items from public feature lists
Multilingual UI ⬜ · quick update ⬜ · auto antivirus ⬜ · tell-a-friend (skipped: marketing feature; will be a no-op-free "Share" menu item or omitted — decision pending) ·
registration/licensing (**not recreated**) · skins/toolbar customisation ⬜ · sound events ⬜.

## 10. Persistence, install, update — SQLite ✅ (downloads/segments/settings) · installer ⬜ · single-instance ⬜ · autostart ⬜ · uninstall (remove host keys) ⬜.

## 11. Dependencies on screenshots (needed from you)
Main window (with a few downloads in each state, categories expanded) · each menu opened · Add URL · Download File Info · Download progress (all tabs/states) ·
Download complete · File Properties · **every Options tab** · Scheduler (all tabs) · Queue context menus · Site Grabber wizard pages · clipboard prompt ·
browser popup / video panel / context menu · tray menu · notifications · About. Include window sizes (or state your DPI/scale).

## 12. Cannot yet be verified (explicit list)
**Resolved by the screenshots (2026-12-13):** toolbar order/captions · all six top-level menu contents (except submenu items) · Options tab list and the defaults visible on all 8 tabs ·
default auto-start file types and excluded sites · default connection count (16) · status-window layout/strings · Add URL dialog · category tree · list columns · colours.
**Still open:**
Exact toolbar order/icons in the current IDM version · full Options-tab and setting list · default values (connections, retry count, timeouts) ·
dynamic-segmentation heuristics · Download-File-Info / progress dialog layouts and strings · scheduler dialog fields · grabber wizard pages ·
video-panel behaviour per site · IDM's browser "advanced integration" internals · FTP behaviour · IDM's file-type default lists · keyboard shortcuts ·
context-menu contents · validation/error message texts · tray/notification behaviour.
