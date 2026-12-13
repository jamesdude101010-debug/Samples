# Phase 1 report: desktop shell

> Historical report. For the later user-reported Windows results see PHASE1_WINDOWS_VERIFICATION.md.
> Historical report. For the current state see ../TEST_REPORT.md, ../BUG_REPORT.md and KNOWN_ISSUES.md.

**Phase 1 is not complete.** Its gate requires the app to compile, launch and work on Windows. None of that has
happened. What follows describes code that has been written.

## Completion criteria
| Criterion | State |
|---|---|
| Solution compiles | Not verified: libraries compile; the WPF app has not been compiled |
| Application launches | Not verified |
| Navigation, themes, tabs, Open File, drag and drop | Written; view-model logic tested where it exists; UI not verified |
| Settings and recent files persist | Storage and simulated restarts pass tests; real app not verified |
| Every visible button has a valid action | Markup checks pass; runtime audit not yet run |
| No critical errors remain | Unknown until the app runs |

## Implemented in code
- Window with main menu, toolbar, sidebar, tab strip, workspace, context panel, status bar and notification bar.
- Resizable, hideable panels; sidebar left or right; window and panel layout saved.
- All requested sidebar entries plus Settings. Unfinished tools show a planned phase and no fake controls.
- Home page: Open File, quick actions, recent documents. "Create PDF" is disabled with the reason shown.
- Open by picker, drag and drop or recent list; multi-select. Checks the path, access and `%PDF-` header only.
- Document tabs with file information and a notice that viewing arrives in Phase 2. No pages are drawn.
- Recent files: pin, remove, clear, open location, missing-file marking, size limit.
- Settings: theme, landing page, startup behaviour, recent limit, clear history, layout and panel visibility.
- Light, Dark and Windows high-contrast colour sets; follows the Windows theme.
- Atomic JSON saving with backup and corrupt-file recovery; local logs with file paths redacted by default.
- Error handling for file and settings failures and unhandled UI errors; one instance per data folder.
- Windows self-test, build scripts, CI workflow, solution file.

## Not implemented
PDF rendering and every PDF feature: viewing, editing, organizing, combining, export, OCR, fill and sign,
comments, protection, redaction, comparison, batch tools, creation and printing. Also thumbnails, opening files
from the command line or Explorer, file association, configurable shortcuts and an installer.

## Dependencies
Third-party NuGet packages: **none**. Needed: .NET 10 SDK to build; .NET 10 Desktop Runtime to run a
framework-dependent build. Uses the Windows "Segoe MDL2 Assets" font and `dwmapi.dll`, neither redistributed.
The application icon was made for this project. CI would use GitHub's checkout, setup-dotnet and upload-artifact actions.

## Deviations from Phase 0
These supersede the matching Phase 0 statements. Layer boundaries and module projects are unchanged.

| Planned | Used | Reason and follow-up |
|---|---|---|
| SQLite | Atomic JSON files | The brief allows suitable local files; revisit when thumbnails or history need a database |
| CommunityToolkit.Mvvm | Small own base classes | Packages unavailable here; little code needed |
| DI container | Manual composition in `App.xaml.cs` | Few services; revisit with the worker process |
| xUnit | Small own test runner | Packages unavailable; can migrate later |
| WPF-UI, Fluent icons | Own styles, Segoe MDL2 Assets | No dependency needed for the shell |
| Warnings as errors everywhere | On everywhere since Phase 1.2 | WPF build not yet proven clean |

A custom title bar was not built: the native one keeps Windows snap layouts and accessibility, and follows dark mode.

## Known bugs and limitations
No bug has been confirmed by running the app, because it has not run. Expect compile or runtime defects in the
WPF layer on the first Windows build. Known limitations:
- File checking reads only the header. A damaged or encrypted PDF with a valid header opens as a file-information tab.
- Windows blocks dragging from Explorer into an app running as administrator.
- Message boxes follow Windows, not the app theme.
- A second launch is refused; it does not pass files to the open window.
- Recent entries on network shares make Windows access the share when PocketPDF checks that the file exists.
- In portable mode the app folder must be writable.

## Next step
See PHASE2_READINESS.md.

## Starting Phase 2 (do not start yet)
Preconditions:
1. The Windows build and both self-test runs pass, and the manual checklist has no critical failure.
2. Failures found are fixed, warnings-as-errors is restored for the app, and shell rows in FEATURE_STATUS.md are updated with evidence.
3. There is a build environment that can obtain PDFium (PDFiumCore and a pinned non-V8 binary). The Linux workspace used so far cannot reach nuget.org.

Then send this message:

> Phase 1 has passed the Windows gate (results attached). Begin Phase 2 only, following docs/ROADMAP.md and
> docs/ARCHITECTURE.md. Start with spike S2 (PDFium bindings, non-V8 verification, shared-memory transfer, timing)
> and report its result before building the viewer. Pin and licence-check every new dependency, never execute PDF
> JavaScript, keep everything offline, and do not start Phase 3.
