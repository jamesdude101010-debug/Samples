# Known remaining issues


| Issue | Basis |
|---|---|
| Only the PDF header is checked: truncated and password-protected files open as information tabs | Tested; expected until Phase 2 |
| Changing "number of recent files" applies at once and cannot be undone; arrow keys on the closed list change it immediately | Code review |
| Keyboard focus may be lost after pinning or removing a recent entry because the list is rebuilt | Code review |
| "Open file location" checks the file on the UI thread and may stall on an unreachable network path | Code review |
| A timed-out file check cannot be cancelled and finishes or fails in the background | Design |
| With "Reopen documents", a file unavailable at one startup is dropped from the reopen list | Code review |
| If a data file stays unreadable and a setting is then changed, it is overwritten; one backup of it remains | Design |
| Two different path spellings of one file (such as a mapped drive and a network path) make two tabs | Code review |
| Up to eight daily log files are kept, although the design says seven | Code review |
| Recent entries on network shares cause Windows to access the share | Design |
| Dragging from Explorer into an app run as administrator is blocked by Windows | Windows behaviour |
| Message boxes are not themed; a second launch is refused and passes no files | Design |

Removed after the user-reported Windows verification: "never compiled or run on Windows", the unproven warnings-as-errors build and the never-run GUI smoke test. Manual visual checks remain open.

## PDFium spike (Phase 2A; not part of the app)
| Issue | Basis |
|---|---|
| Spike not run on Windows; pipe access list, named shared memory and job limit never executed | Not executed |
| CVE-2026-130976 fix not confirmed for PDFium 159.0.8149 (CVSS High, Chromium Medium; blocks SECURITY PASS; audit verdict INCONCLUSIVE, PHASE2_S2_CVE_AUDIT.md) | Research |
| New JavaScript matrix not yet run on Windows; 3 of 20 triggers have no delivery signal; DLL unsigned; PDFium commit inside the binary unverified | Method limit |
| Whole file is held in memory twice while loading | Design; use custom loading in 2B |
| A running render can only be stopped by killing the worker; no restart limit yet | Not implemented |
| No RTL, CJK page-text or embedded-font fixtures yet | Not tested |

## Phase 2B Stage 1
See "Known limitations" in `PHASE2B_STAGE1_REPORT.md`: Windows job object/pipe/DLL load unexecuted; unlimited window before job
assignment; no memory limit on Linux; in-flight Open cancel not independently proven; App not wired to the worker yet; CVE-2026-130976 unresolved (trusted PDFs only).

## Stabilization (2026-12-02), supersedes the Stage 1 list where they differ
1. **Windows: nothing in Stage 1 has run** (job object, pipe ACL, pdfium.dll load, WindowsOnlyTests, S2 spike, JavaScript matrix). NOT RUN, not PASS.
2. CVE-2026-130976 INCONCLUSIVE; binary development-only.
3. [superseded 2026-12-03: now 64 MiB, 4 documents] Default file limit is now 128 MiB (was 512 MiB) so the budget fits; `ParseOverheadFactor` 2.0 and the 96 MiB managed reserve are **assumptions, not measurements**.
4. Cancellation never interrupts PDFium: an in-flight request either answers within the grace period or the worker is killed (all its documents are lost). A separate pipe reader or a PDFium pause callback was evaluated and not built.
5. Passwords exist as managed strings (host and worker) during open; not zeroed.
6. Job object is not a sandbox. Files, network, registry, handles and tokens are not restricted. UI restrictions and a restricted token or AppContainer are proposals only.
7. The short window between process start and job assignment remains.
8. Pixel limits are enforced in `RenderLimits` (tested) and in the spike; nothing renders in production yet.
9. Shared memory does not exist in Stage 1; ownership and cleanup of shared memory are untested because there is nothing to test.
10. Kill-on-close (worker dies when the host is killed) has no automated test.
11. Worker tests use short timeouts (hundreds of ms to a few seconds); one unexplained single failure was seen once on a cold machine (see PHASE2B_STAGE1_STABILIZATION_REPORT.md H0).

## Corrective pass 2026-12-03
The current list is `PHASE2B_STAGE1_KNOWN_ISSUES.md`. Earlier numbered items about the 128 MiB limit, optional hash and optional limiter are superseded.

## Phase 2C render path (2026-12-13)
Supersedes items 8 and 9 above. Full list and limits: `docs/PHASE2C_RENDER_PATH_REPORT.md`.
1. Rendering and shared memory exist now but were executed on **Linux only**. The Windows named-section path, its default (non-hardened) access, and the Windows Job Object accounting of a mapped view are **NOT VERIFIED**.
2. No viewer UI uses the render path yet; the WPF project was not built or changed.
3. A worker that returns an inconsistent bitmap description is rejected by code, but no end-to-end test makes a real worker do so.
4. Render time and memory are unmeasured; the host keeps one managed copy of each returned bitmap.
5. CVE-2026-130976 remains INCONCLUSIVE; rendering parses untrusted-capable content inside a worker that is not an OS sandbox. Trusted local fixtures only; no distribution.

## Outline (bookmark) navigation — status and limits

- Read-only. Bookmarks are shown and clicked; there is no creating, editing or saving.
- Only bookmarks with a page destination navigate (a GoTo action resolves to its page). Bookmarks that are only headings, web links, launch actions or point at a page that does not exist are shown but do nothing. Actions are never read or run.
- Limits: 10,000 bookmarks, 32 levels, 200 characters per title (shortened with "…"). Beyond them the outline is cut off and the panel says so.
- Active-section highlight: the last bookmark whose page is not after the current page (ties go to the later one in document order). Bookmarks that jump around the document still give one answer, but not always the one a human reader would pick. The highlighted entry is not scrolled into view automatically in a long tree.
- Not verified on Windows: WPF compile, panel appearance/themes, real clicking. See docs/OUTLINE_NAVIGATION_REPORT.md.
- **Unchanged and unresolved:** horizontal touchpad gestures do not scroll a zoomed-in page horizontally (vertical touchpad scrolling and the horizontal scrollbar work). This phase did not touch scrolling.
- **Unchanged:** CVE-2026-130976 remains INCONCLUSIVE and release-blocking; the PDFium pin is untouched.

## Passwords and open errors (Phase 2F)

- The password is not stored, logged or shown, and the native copy PocketPDF makes for PDFium is wiped right after use. **It cannot be wiped everywhere:** .NET strings are immutable, so the typed password exists as a managed string (in the UI, the worker request and the worker) until the garbage collector removes it; the WPF PasswordBox also keeps its own copy while it is being edited. This shortens its lifetime, it does not guarantee its removal.
- The password prompt is inline in the tab, not a modal window, so other tabs stay usable. Escape or Cancel locks the tab ("Enter password" / "Close tab").
- PDFium has one "password" error for missing and wrong passwords; the engine tells them apart by whether a password was supplied. A document whose user password is empty opens without a prompt (owner-only restrictions are not enforced or shown by this read-only viewer).
- "File in use" detection relies on the OS sharing-violation error (Windows 32/33). Not verified on Windows.
- Documents claiming more than 50,000 pages are refused as probably damaged.
- Not verified on Windows: WPF compile of the new card, its appearance and focus behaviour, locked-file and permission errors with real Windows files. Horizontal touchpad scrolling is still unresolved. CVE-2026-130976 stays INCONCLUSIVE and release-blocking.

## Printing (Phase 2G)

- **Not compiled and not run on Windows.** The System.Printing code, the print dialog and the job thread were written without a Windows machine. No physical printer and no Microsoft Print to PDF test has been run. See docs/PHASE2G_PRINTING_REPORT.md and docs/PRINTING_MANUAL_CHECKLIST.md.
- Printing is raster: each page is rendered to a bitmap (about 300 dpi) and sent. Printed text is not selectable and Print to PDF files can be large.
- The unprintable margin is one value from the driver for its current paper, applied to every paper size.
- Owner-password restrictions (for example "printing not allowed") are not read or enforced; an encrypted document prints once the user password was accepted.
- A hung printer query cannot be aborted; the dialog stops waiting after 20 seconds.
- A cancelled job is removed from the Windows queue by matching its document name and id; unverified against real spoolers.
- Microsoft Print to PDF asks for a file name; cancelling that window is not visible to PocketPDF.
- Unchanged: CVE-2026-130976 INCONCLUSIVE and release-blocking; PDFium pin untouched; horizontal touchpad scrolling when zoomed in is unresolved.

## Command-line opening (Phase 2H)

- **Not run on Windows.** No real second process, Command Prompt or PowerShell launch, Explorer-style launch or window activation has been tested. The WPF startup changes in `App.xaml.cs` and `Services\ForegroundPermission.cs` have not been compiled by the assistant.
- A path ending in a backslash inside quotes (`"C:\Docs\"`) is read by Windows as an escaped quote; stray quotes at the ends of an argument are removed, but a folder path is not a PDF anyway.
- The launcher is told the request was **received and queued**, not that the file opened; problems with a file (not found, not a PDF, damaged, password) appear in the running PocketPDF, not in the launcher.
- The launcher waits up to 10 s for a starting instance and 5 s for its answer. If the answer is lost after the request was sent, the launcher says the files may not have opened and does not retry (to avoid opening twice).
- The window may only flash in the taskbar instead of coming forward if Windows refuses the focus change.
- A second launch **without** files still only shows "already running" (unchanged).
- Only the same Windows user can connect to the pipe; an elevated and a non-elevated PocketPDF of the same user share the data folder and mutex but may not be able to reach each other (the launcher then reports that the running instance did not accept the request).
- Unchanged: CVE-2026-130976 INCONCLUSIVE and release-blocking; PDFium pin untouched; horizontal touchpad scrolling when zoomed in unresolved.
