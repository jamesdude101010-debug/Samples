# Phase 2G — PDF printing: implementation report

Status: **implemented; Linux-tested for the logic; Windows printing code NOT COMPILED and NOT RUN. No physical-printer or Microsoft Print to PDF test has been performed by anyone.** Nothing was committed or pushed.

## What the user gets
Print… in the File menu, a toolbar Print button and Ctrl+P (all disabled unless the selected tab's document has finished opening, and unless printing services exist in this build). A modal dialog with a preview.

| Area | Behaviour |
| --- | --- |
| Printers | All Windows printers (local and connections), default first, status (Ready, Busy, Offline, Error, paper problem, needs attention, unknown) with a warning for unavailable ones; Refresh; "no printers installed" message; the printer list and the capability query have a 20 s timeout. |
| Pages | All, Current, Range (`1-3, 7, 10-`, `-4`), Odd, Even. Invalid input disables Print and says why. |
| Settings | Copies (limit from the driver), Collate, Orientation (Automatic/Portrait/Landscape), Paper (A3, A4, A5, Letter, Legal, Tabloid — only those the driver lists), Color/Grayscale, One-sided/Two-sided long/short edge, Scaling (Fit, Actual size, Shrink oversized only), Center, "Turn pages to fit". Options the driver does not report are hidden, never offered. |
| Preview | One page at a time (the first selected, Previous/Next through the rest), drawn at 110 dpi after a 250 ms pause; an out-of-date render is dropped; shows paper, unprintable edge, placement, rotation and clipping. |
| Job | Own STA thread, one page requested at a time (~300 dpi, lowered to keep a page under 48 M pixels), progress, Cancel (stops page requests and removes the half-submitted job from the queue). |
| Errors | Plain messages: printer gone/offline/paper problem, driver refused duplex or color, worker crash, document closed, page too large. No paths, passwords or stack traces in messages; the log gets the exception type and HRESULT only. |

## Design
* **Presentation (no UI types, tested on Linux):** `PageRangeParser`/`PageSelector`, `PrintLayout` (sheet, printable area, scaling, centering, auto-rotate, render dpi), `PrintPlan` (copies and collation when the driver does not do them), `PdfPrintPageSource` (asks the worker for one page at a time through `IPdfDocumentService`), `PrintViewModel` (dialog state, validation, debounced preview with stale-result protection, job control), `MainViewModel.PrintCommand`/`ConfigurePrinting`.
* **App (Windows only):** `WindowsPrinterService` (System.Printing queues, status, capabilities), `WindowsPrintJobService` (STA thread, `PrintDialog.PrintDocument`, ticket validation, cancel clean-up), `PdfDocumentPaginator` (draws one bitmap per page), `PrintDialogWindow` and `WpfPrintDialogHost`.
* **No second PDF engine.** PDFium stays in the worker; printing reuses the existing `render` and `pagesize` operations. No worker protocol change, no PDFium import change, the PDFium binary and its SHA-256 pin are untouched.
* **No document contents written to disk by PocketPDF:** no temp files, no XPS files; the Windows spooler holds the job while it prints (a test scans the printing sources for temp-file and file-write APIs).
* **Tabs:** the dialog belongs to the selected tab's document handle; one dialog at a time (modal). Two tabs print their own documents (test G43).
* **Encrypted PDFs:** Print is available only once the tab is Ready (after the password was accepted). Printing never sees a password. Owner-password restrictions are **not** read, enforced or displayed.

## Verification actually performed (Linux, this session)
| Check | Result |
| --- | --- |
| `dotnet run --project tests/PocketPDF.Tests` | **317/317 passed** (270 before + 47 new `PrintingTests` G01–G47). Output: `test-results/phase2g/main-suite.txt` |
| `dotnet run --project tests/PocketPDF.Worker.IntegrationTests` with a real Linux `libpdfium.so` | **53/53 passed** (51 before + N58 real pages through the print page source, N59 encrypted document through it). Output: `test-results/phase2g/native-suite.txt` |
| Build of the projects the two test suites reference (Core, Application, Presentation, Storage, Worker, Pdf.Pdfium) | no errors (warnings-as-errors on). `PocketPDF.App` cannot be built on Linux (NETSDK1100). |

Test coverage (fakes for the printer, the job service and the PDF engine; **the fakes do not prove that a printer prints correctly**): page ranges, current/odd/even, copies and collation plans, orientation, paper sizes, scaling maths, centering and margins, auto-rotate, render-resolution cap, capability detection and fallback, missing/offline printers, printer list failure and hang, capability failure, validation, preview updates and stale results, job success/cancel/failure, worker crash, closed document, oversized pages, 20,000-page selection pulled lazily, resource disposal, multiple tabs, a password-protected document through the tab, XAML bindings (`XamlContractTests` extended for the new `pr:` view-model prefix and the new window), shortcut list (Ctrl+P added to the documented list on purpose).

## NOT VERIFIED (needs the manual checklist: `docs/PRINTING_MANUAL_CHECKLIST.md`)
* The WPF project (`PocketPDF.App`) has **not been compiled** with the new files; `System.Printing` API usage was written from the API's documentation and may need small fixes.
* Anything involving Windows: printer listing, status flags, capabilities, print ticket validation, the real job, cancel clean-up, Microsoft Print to PDF, physical printers, duplex, color, paper sizes, the dialog's look in the three themes, focus and keyboard behaviour.
* The page "unprintable margin" is a single value from the driver for its current paper, used for all papers (approximation).
* Cancelling: removal of the half-submitted job matches by document name and "job id not present before"; unverified against real spoolers.
* Microsoft Print to PDF opens its own Save window; if the user cancels it, PocketPDF cannot tell (the message says so).

## Limits and decisions
* Printing ignores the viewer's rotation (the viewer rotation is a view setting; page rotation stored in the file is honored).
* Copies: the driver does them when it reports a copy count above 1; otherwise PocketPDF repeats the pages (max 99 copies, max 100,000 sheets total).
* A page larger than the render limits at the chosen scaling is refused with a message (choose Fit or Shrink oversized).
* A hung printer query cannot be aborted; the dialog gives up after its timeout and the abandoned call ends in the background.
* Printing is raster (a rendered bitmap per page). Text printed this way is not selectable on paper and file sizes can be large for Print to PDF. Vector printing would need a different PDFium call set and is not part of this phase.
* Does not change: CVE-2026-130976 stays INCONCLUSIVE and release-blocking; PDFium pin unchanged; the worker is crash isolation, not a sandbox; no distribution; horizontal touchpad scrolling when zoomed in is still unresolved.

## Windows commands
```powershell
Set-Location C:\Projects\Samples\PocketPDF
git status --short --branch
git diff --stat
powershell -ExecutionPolicy Bypass -File .\build\verify-windows.ps1
powershell -ExecutionPolicy Bypass -File .\build\stage-viewer.ps1
```
If `verify-windows.ps1` fails to compile `PocketPDF.App`, send me the first errors from `Printing\*.cs` — that is the most likely place for a first-compile problem.
