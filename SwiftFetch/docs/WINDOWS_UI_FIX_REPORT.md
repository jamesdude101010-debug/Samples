# Windows desktop app — fix report (round 3)

**Read this first.** I could not run the WPF application in my sandbox (Linux). I tried hard — a Windows .NET 8 runtime + WPF desktop runtime + the full Windows SDK
from conda-forge, Wine 9.0 (Ubuntu) and Wine 9.20 (vanilla) on a virtual X display. Wine could start `dotnet.exe` but no build could load managed assemblies
(`System.Runtime.dll … Module not found`), so no WPF window was ever rendered here. **Therefore nothing in this report is "tested on Windows".**
What I did instead is listed under *Evidence*. The Windows checks are packaged as one command you run on your PC (`scripts\ui-smoke.ps1`); its report and
screenshots are the proof, and they are still missing.

## 1. Root causes (inferred from the code; not reproduced — marked with confidence)

| # | Symptom you saw | Root cause | Confidence |
|---|---|---|---|
| R1 | Buttons/boxes/tabs/headers hard to read, dialogs "do not work", layout looks wrong | The previous theme recoloured the *system* brushes (`SystemColors.*`) to dark values but kept WPF's default Aero2 templates. Those templates hard-code light backgrounds (Button, editable ComboBox, TabItem, GridViewColumnHeader …) → light text on light surfaces, so typed URLs, OK/Cancel and tab captions were effectively invisible. | High (known WPF behaviour; consistent with all three symptoms) |
| R2 | "Menu options do nothing" | (a) Most menu items are not implemented and were deliberately disabled — but an implicit `TextBlock` style forced one foreground colour, so disabled items looked identical to enabled ones; they appeared clickable and did nothing. (b) Combined with R1 the few working items (Add new download, Find, About, Exit) opened dialogs you could not read. | High for (a); medium for the whole symptom |
| R3 | "Add URL does not work" | Besides R1: the dialog was a fixed 520×128 px, smaller than its own content (login/password group clipped); the flow went straight from the address box to an engine call with **no file-info step** (no probe, no editable name/folder, no error display), and invalid input raised a blocking MessageBox. | High (for the design gaps), medium for "did not work" |
| R4 | Messy layout | Fixed 1512×803 window (overflows 1366×768 or scaled displays), fixed pixel guesses for dialog heights, no status bar, implicit styles overriding template colours (R1/R2). | High |
| R5 | (latent) | The XAML-to-code wiring was never checked: one dialog referenced a brush that my own theme rewrite removed (`ChoiceWindow` → `DisabledTextBrush`), which would have thrown a `XamlParseException` the first time Delete was pressed. Found by the new static XAML check. | Certain (caught by tooling) |
| R6 | (latent, engine) | Engine called UI event subscribers without protection: an exception in a UI handler propagated into the download job and **failed the download**. Found because a thread-safety race in a test dispatcher produced it. | Certain (reproduced in tests) |
| R7 | (latent) | `SwiftFetch.Windows.sln` did not contain the WPF project (silent `dotnet sln add` failure). | Certain (fixed, verified) |

## 2. What changed
**Engine** (`src/SwiftFetch.Engine`): `DownloadEngine.ProbeAsync` + `RemoteFileInfo` + `ProbeErrors.Describe` (new); UI-subscriber exceptions are now contained (R6).
**Logic** (`src/SwiftFetch.App.Core`): `DownloadInfoViewModel` (new: probe, editable name/folder/category/connections/description, Windows-rule validation, duplicate-name preview,
duplicate-URL warning, auth retry, Start / Download Later); `MainViewModel` (Add URL → File Info → Start → progress window; status-bar text); `IDialogService.ShowDownloadInfoAsync`;
`AppSettings.DarkMode` default off; thread-serialising test dispatcher.
**WPF** (`src/SwiftFetch.App`): `Theme.xaml` rewritten (light, original palette, no system-brush overrides, no implicit control styles); `MainWindow` rewritten (screen-relative size,
status bar, category pane with close button, empty-list hint, context menu, Ctrl+F / F3 / Delete, disabled-item tooltips "Not available yet", automation IDs, command logging);
new `DownloadInfoWindow`; `AddUrlWindow` (auto height, inline errors); `DownloadStatusWindow` (auto height); `ChoiceWindow`/`InputWindow` (IDs, brush fix); `App.xaml.cs`
(global error logging to `%LOCALAPPDATA%\SwiftFetch\logs\swiftfetch.log`, test start-up hook); `Services/Log.cs` (new); `AppHost.Create(dataDir, downloadsDir)`.
**Tests/tools:** `tests/SwiftFetch.App.UiSmoke` (new, Windows UI test); `tools/check_wpf.py|sh` + `tools/wpfcheck` (new static checks); `scripts/ui-smoke.ps1`; 11 new logic tests.

## 3. Evidence actually obtained here
| Check | Result |
|---|---|
| Cross-platform solution build (Linux) | 0 errors, 0 warnings |
| Automated tests (Linux, Release, incl. 2.5 GiB download) | **129 / 129 passed** (was 118; +11 for the Add-URL workflow, probe errors, validation, duplicates, Download Later, auth, cancel, status bar) |
| XAML lint (`tools/check_wpf.py`): well-formed XML, every event handler exists, every `StaticResource` resolves, no duplicate names | passes (and found R5) |
| WPF C# compiled against the real WPF reference assemblies (`tools/check_wpf.sh`) incl. the UI test project | 0 errors |
| WPF project built by MSBuild with the XAML compiler | **not possible here** |
| Application launched / any window rendered / any click | **never — not possible here** |
| Release build on Windows | **not run by me** |

## 4. Menu and toolbar status
"Logic-tested" = the view-model/command rules are covered by automated tests that ran. "UI smoke" = the check that `scripts\ui-smoke.ps1` performs on Windows (pending your run).

| Item | Implemented | Enabled when | Logic-tested | UI smoke check |
|---|---|---|---|---|
| Tasks ▸ Add new download / toolbar Add URL | yes | always | yes (workflow) | opens, validates input, full download |
| Tasks ▸ Exit | yes | always | yes | closes the app |
| File ▸ Stop Download / toolbar Stop | yes | selection is active or queued | yes | stop, resume |
| File ▸ Remove / toolbar Delete (+ Delete key) | yes | any selection | yes | removes list-only and list+file |
| File ▸ Download Now / toolbar Resume | yes | selection is paused or failed | yes | Download Later → Download Now; Resume |
| File ▸ Redownload | yes | selection is completed or failed | yes | re-download replaces entry |
| Downloads ▸ Pause All, Stop All / toolbar Stop All | yes | a download is active | yes | Stop All |
| Downloads ▸ Delete All Completed / toolbar Delete Completed | yes | ≥1 completed | yes | removes all completed |
| Downloads ▸ Find (Ctrl+F), Find Next (F3) | yes | always | yes | selects matches |
| View ▸ Hide/Show categories (+ pane ✕ button) | yes | always | yes | pane hides and returns |
| Help ▸ About | yes | always | yes | opens |
| Tasks ▸ Add batch / batch from clipboard / Run site grabber / Show drop target / Export / Import | **no** | never (disabled, tooltip "Not available yet") | yes (disabled rule) | checked disabled |
| Downloads ▸ Scheduler / Start queue / Stop queue / Speed Limiter / **Options** | **no** | never | yes | checked disabled |
| View ▸ Arrange files / Toolbar / tray icon / Customize URL List / Dark Mode / Font / Language | **no** | never | yes | checked disabled |
| Help ▸ Help contents, Tutorials, Scheduler and queues, Grabber Help, Tip of the Day, Home Page, Contact Support, Check for updates, Tell a friend | **no** | never | yes | checked disabled |
| Toolbar Options / Scheduler / Start Queue / Stop Queue / Grabber / Tell a Friend | **no** | never | yes | checked disabled |

Note: **Options is not implemented yet** (it is the biggest visible gap). The Options *model* exists; the window does not.

## 5. Add URL — workflow coverage
| Step you specified | Implemented | Logic/engine tests (ran, passed) | Windows UI smoke |
|---|---|---|---|
| 1–2 click Add URL, dialog opens | yes | — | yes |
| 3 enter valid http/https URL; invalid/ftp/empty login rejected inline | yes | partly | yes |
| 4 retrieve and show file info (size, resume support, type, real name) | yes | yes (CD name, size, ranges, unknown size) | yes |
| 5 edit file name and destination (+ Browse, category) | yes | yes (category/folder rules, validation) | yes |
| 6 options: connections, description, authorization | yes | yes | yes |
| 7–8 confirm → real download created through the engine (or Download Later) | yes | yes — **real HTTP downloads, SHA-256 verified** | yes |
| 9 row appears in the main list | yes | yes | yes |
| 10 progress window opens | yes | yes (view-model level) | yes |
| 11 live progress, speed, time left, status | yes | yes (strings match the reference screenshots) | yes |
| 12 completes into the category folder | yes | yes (`Programs`, `Documents`, `Video`, `Compressed`) | yes |
| Invalid URL / unreachable server / 404 / auth required / cancel / duplicate name | yes | yes (each has a test) | yes |

Remaining Add-URL gaps: "start downloading while the info dialog is open" (a reference option) is not implemented; the duplicate-**URL** action in Options (ask / rename / overwrite / skip) is only a warning
line; no address history in the drop-down; queue-selection panel for Download Later is not built.

## 6. How to produce the missing proof (≈ 3 minutes)
```powershell
.\scripts\ui-smoke.ps1        # builds Release, runs the real window through ~90 checks, saves PNGs + report.md, zips them
```
Do not touch the mouse/keyboard while it runs and keep the screen unlocked. Send me `ui-smoke-results\<timestamp>.zip` (report.md + ~25 screenshots). Any FAIL row in
report.md names the exact step, and failures also save a `failure-*.png`.

## 7. Known remaining problems
* Everything in §3's "not possible here" rows is unverified. The theme and layout are written blind; expect small visual issues that only screenshots reveal.
* Options window, scheduler/queues, grabber, batch download, tray, dark theme: not implemented (disabled in the UI).
* The progress window shows the reference's fields, but the segment bar styling and the completion dialog layout are guesses (no reference screenshot for the latter).
* Wine/headless rendering was not achieved; if you want, I can keep trying other routes (e.g. a Windows VM image is not reachable from my network).
