# Feature status

Updated 2026-12-01 (Phase 2A). **Windows results below are user-reported** (docs/PHASE1_WINDOWS_VERIFICATION.md); the manual checklist is still open. No status is raised on that basis. The "Windows Build" and "Runtime Verified" columns predate the report except where marked; the reported solution build covers all 16 projects.

Phase 2A is a spike outside the application. **It adds no product feature:** every viewer, search, password, printing and JavaScript-safety row stays PLANNED.

**COMPLETE** implemented and successfully tested · **IMPLEMENTED** coded, not fully verified · **PARTIAL** only some parts · **PLANNED** not implemented · **BLOCKED** technically blocked

**No feature is COMPLETE.** A successful Windows compile alone will not make any row COMPLETE. No PDF feature exists.

## Phase 1 and 1.2 verification matrix
"Logic" means automated tests on Linux of the code behind the feature, not the interface. "Static" means markup or text checks.

| Feature | Implemented | Automated Tests | Windows Build | Runtime Verified | Status |
|---|---|---|---|---|---|
| Startup, shutdown, single instance | Yes | None | No | No | IMPLEMENTED |
| Window layout, menu, toolbar, status bar | Yes | Static | No | No | IMPLEMENTED |
| Window size and position restore | Yes | Logic (size, storage) | No | No | IMPLEMENTED |
| Sidebar and page navigation | Yes | Logic, static | No | No | IMPLEMENTED |
| Home and tool status pages | Yes | Logic, static | No | No | IMPLEMENTED |
| Open File (picker, multi-select) | Yes | Logic (not the picker) | No | No | IMPLEMENTED |
| File validation (header only) | Yes | Logic, real test files | No | No | IMPLEMENTED |
| Drag and drop | Yes | Logic (not the gesture) | No | No | IMPLEMENTED |
| Document tabs and file information | Yes | Logic, static | No | No | IMPLEMENTED |
| Recent files, pin, remove, clear | Yes | Logic, storage | No | No | IMPLEMENTED |
| Open file location, copy path | Yes | Logic (not Explorer or clipboard) | No | No | IMPLEMENTED |
| Settings and persistence | Yes | Logic, storage | No | No | IMPLEMENTED |
| Light, dark, system, high contrast | Yes | Preference logic, brush parity, contrast calculation | No | No | IMPLEMENTED |
| Panels: resize, hide, swap | Yes | Logic (not drawing or dragging) | No | No | IMPLEMENTED |
| Keyboard shortcuts | Yes | Static declarations | No | No | IMPLEMENTED |
| Tooltips, icons, context menus | Yes | Static | No | No | IMPLEMENTED |
| Error handling and logging | Yes | Logic, storage (not global handlers) | No | No | IMPLEMENTED |
| Windows verification scripts (replace the 1.1 self-test) | Yes | Stand-in script tests only | No | No | IMPLEMENTED |
| CI workflow (GitHub Actions) | Yes | Lint and text checks; never run on GitHub | No | No | IMPLEMENTED |
| GUI smoke test (UI Automation) | Yes | Parse and ID-consistency checks only; no step ever run | No | No | IMPLEMENTED |
| Distributable ZIPs (three kinds) | Scripts only; no Windows ZIP built | Stand-in script tests only | No | No | IMPLEMENTED |
| Version and build number stamping | Yes | Checked on a Linux library build | No | No | IMPLEMENTED |

## Full product list
Rows below describe the whole product, so a row can be PARTIAL even when its Phase 1 part is implemented.

## §1 Core objective

| Feature | Status | Evidence |
|---|---|---|
| Offline operation | IMPLEMENTED | Static test: no networking APIs or packages in source. Network traffic not observed at runtime |
| no accounts or telemetry | IMPLEMENTED | No such code; same static test. Not observed at runtime |
| no feature restrictions | PLANNED | |
| Windows 10/11 x64 | PLANNED | |

## §4 Application design

| Feature | Status | Evidence |
|---|---|---|
| Main window layout | PARTIAL | Not built or run on Windows. Shell XAML written; markup contract tests only |
| Resizable, hideable panels | IMPLEMENTED | Not built or run on Windows. State, widths and persistence unit-tested |
| Sidebar position | IMPLEMENTED | Not built or run on Windows. Setting and persistence unit-tested |
| Icons, tooltips, animations | PARTIAL | Not built or run on Windows. Font icons and tooltips written; glyphs not seen. No animations |
| Context menus | PARTIAL | Not built or run on Windows. Tabs and recent items only |
| Contextual toolbars | PLANNED | |
| Drag and drop | PARTIAL | Not built or run on Windows. Opening dropped files only; no drag reordering |

## §5 File management

| Feature | Status | Evidence |
|---|---|---|
| Open one or many | IMPLEMENTED | Not built or run on Windows. Open workflow and header check unit-tested; native picker untested. No PDF parsing or viewing |
| New and blank PDF | PLANNED | |
| Save, Save As, Save a copy | PLANNED | |
| Revert | PLANNED | |
| Close and Close all | IMPLEMENTED | Not built or run on Windows. Tab logic unit-tested. No unsaved-change handling because editing does not exist |
| Export | PLANNED | |
| Recent files with path, date, size | IMPLEMENTED | Not built or run on Windows. Service, storage and restart persistence unit-tested |
| Recent thumbnails | PLANNED | |
| Pin, remove, clear, open location | IMPLEMENTED | Not built or run on Windows. Logic unit-tested; Explorer launch untested |
| File history | PLANNED | |
| Drag-and-drop open | IMPLEMENTED | Not built or run on Windows. Shares the unit-tested open path; real drag gesture untested |
| File association and Explorer open | PLANNED | |
| Crash recovery | PLANNED | |

## §6 Viewer

| Feature | Status | Evidence |
|---|---|---|
| Single page and continuous | PLANNED | |
| Two-page, two-page scrolling, facing, cover | PLANNED | |
| Fit page, width, height | PLANNED | |
| Custom zoom and zoom steps | PLANNED | |
| View rotation | PLANNED | |
| Full screen and presentation | PLANNED | |
| Page navigation | PLANNED | |
| Thumbnails | PLANNED | |
| Outline and bookmarks view | PLANNED | |
| Search result navigation | PLANNED | |
| Progressive background rendering | PLANNED | |
| Large documents and memory limits | PLANNED | |
| Scanned, mixed, image, embedded-font and form PDFs | PLANNED | |

## §7 Editing

| Feature | Status | Evidence |
|---|---|---|
| Edit, add, delete, replace text | PLANNED | |
| Font, size, colour, bold, italic, underline | PLANNED | |
| Alignment and spacing | PLANNED | |
| Move and resize text blocks | PLANNED | |
| Missing-font notice and substitution | PLANNED | |
| Add, replace, delete image | PLANNED | |
| Move, resize, crop, rotate image | PLANNED | |
| Image transparency | PLANNED | |
| Select, move, resize, delete objects | PLANNED | |
| Align and z-order | PLANNED | |
| Page insert, delete, replace, extract, duplicate | PLANNED | |
| Page move and rotate | PLANNED | |
| Page crop, resize, dimensions | PLANNED | |

## §8 Organize pages

| Feature | Status | Evidence |
|---|---|---|
| Thumbnail grid and selection toolbar | PLANNED | |
| Multi-select and drag reorder | PLANNED | |
| Delete, duplicate, rotate selected | PLANNED | |
| Insert blank or external pages, replace | PLANNED | |
| Extract selected | PLANNED | |
| Reverse order | PLANNED | |
| Split, merge, combine | PLANNED | |
| Undo and redo | PLANNED | |

## §9 Merge and split

| Feature | Status | Evidence |
|---|---|---|
| Multi-file merge with drag, order and ranges | PLANNED | |
| Merge preview and destination | PLANNED | |
| Split by count, ranges, single pages, bookmarks, intervals | PLANNED | |
| Split preview and file names | PLANNED | |

## §10 Annotations

| Feature | Status | Evidence |
|---|---|---|
| Text selection | PLANNED | |
| Highlight, underline, strikethrough, squiggly | PLANNED | |
| Sticky notes and text comments | PLANNED | |
| Pencil, freehand, eraser | PLANNED | |
| Rectangle, circle, arrow, line, polygon | PLANNED | |
| Callout and text box | PLANNED | |
| Annotation properties, author, date | PLANNED | |
| Comment list, sort, search, jump | PLANNED | |
| Reply, edit, delete | PLANNED | |
| Export comments | PLANNED | |
| Undo and redo | PLANNED | |

## §11 Forms

| Feature | Status | Evidence |
|---|---|---|
| Text, multiline, checkbox, radio | PLANNED | |
| Dropdown, list, button | PLANNED | |
| Date and signature fields | PLANNED | |
| Add, move, resize, properties, names | PLANNED | |
| Required and default values | PLANNED | |
| Validation and formatting (PocketPDF-only) | PLANNED | |
| Tab order | PLANNED | |
| Fill, save, reset | PLANNED | |
| Export and import data | PLANNED | |

## §12 OCR

| Feature | Status | Evidence |
|---|---|---|
| Document, page and region OCR | PLANNED | |
| Language packs and selection | PLANNED | |
| Script detection with language suggestion | PLANNED | |
| Searchable PDF preserving appearance | PLANNED | |
| Quality settings | PLANNED | |

## §13 Convert

| Feature | Status | Evidence |
|---|---|---|
| PDF to DOCX | PLANNED | |
| PDF to XLSX | PLANNED | |
| PDF to PPTX | PLANNED | |
| PDF to TXT, HTML, RTF | PLANNED | |
| PDF to JPG, PNG, TIFF, BMP | PLANNED | |
| DOCX, XLSX, PPTX to PDF (optional add-on or installed Office) | PLANNED | |
| Images and multiple images to PDF | PLANNED | |
| HTML and TXT to PDF | PLANNED | |
| Batch conversion | PLANNED | |
| Quality, resolution, naming, destination, preview | PLANNED | |

## §14 Compression

| Feature | Status | Evidence |
|---|---|---|
| Image downsample and re-encode | PLANNED | |
| Font optimisation | PLANNED | |
| Remove unused resources and metadata | PLANNED | |
| Structure optimisation | PLANNED | |
| Presets and custom | PLANNED | |
| Estimated and actual size, tradeoffs | PLANNED | |

## §15 Protection

| Feature | Status | Evidence |
|---|---|---|
| Open and permissions passwords | PLANNED | |
| Permission restrictions | PLANNED | |
| Remove security when authorised | PLANNED | |
| Security status and reader warning | PLANNED | |

## §16 Signatures

| Feature | Status | Evidence |
|---|---|---|
| Draw, type, import signature | PLANNED | |
| Place, resize, rotate, multiple | PLANNED | |
| Saved signatures, initials, date stamps | PLANNED | |
| Certificate signing from Windows store or file | PLANNED | |
| Clear signature-type distinction | PLANNED | |
| Offline signature status | PLANNED | |

## §17 Redaction

| Feature | Status | Evidence |
|---|---|---|
| Mark text and rectangles, multi-page | PLANNED | |
| Search and redact | PLANNED | |
| Preview, colour, label | PLANNED | |
| Permanent removal, secure raster mode | PLANNED | |
| Permanent removal, content-preserving mode | PLANNED | |
| Post-apply checks and separate-copy warning | PLANNED | |

## §18 Search

| Feature | Status | Evidence |
|---|---|---|
| Current document search with highlights | PLANNED | |
| Case, whole word, phrase, regex | PLANNED | |
| Open documents and selected files | PLANNED | |
| Search OCR results | PLANNED | |
| Results with page, excerpt, count | PLANNED | |

## §19 Bookmarks

| Feature | Status | Evidence |
|---|---|---|
| View and navigate | PLANNED | |
| Create, rename, delete | PLANNED | |
| Reorder and nest | PLANNED | |
| Create from selected pages | PLANNED | |

## §20 Comparison

| Feature | Status | Evidence |
|---|---|---|
| Text insert, delete, change | PLANNED | |
| Image and layout changes | PLANNED | |
| Added, removed, reordered pages | PLANNED | |
| Side-by-side, overlay, summary | PLANNED | |

## §21 Batch

| Feature | Status | Evidence |
|---|---|---|
| Convert, compress, OCR | PLANNED | |
| Merge, split, rotate | PLANNED | |
| Watermark, page numbers, encrypt | PLANNED | |
| Rename, optimise, extract text and images | PLANNED | |
| Drag, queue, progress, pause, cancel, retry | PLANNED | |
| Errors, output folder, logs | PLANNED | |

## §22 Page elements

| Feature | Status | Evidence |
|---|---|---|
| Text, image and logo watermark | PLANNED | |
| Page numbers, headers, footers | PLANNED | |
| Bates numbering | PLANNED | |
| Placement and style options with preview | PLANNED | |

## §23 Creation

| Feature | Status | Evidence |
|---|---|---|
| Page sizes, orientation, custom size, multiple pages | PLANNED | |
| Text, images, shapes | PLANNED | |
| Tables and backgrounds | PLANNED | |

## §24 Printing

| Feature | Status | Evidence |
|---|---|---|
| All, selection, ranges, copies, collation | PLANNED | |
| Duplex, colour, grayscale, paper, orientation | PLANNED | |
| Scale, fit, actual size | PLANNED | |
| Print preview | PLANNED | |

## §25 Themes

| Feature | Status | Evidence |
|---|---|---|
| Light, dark, system, persisted | IMPLEMENTED | Not built or run on Windows. Setting persistence unit-tested; theme brush keys checked for parity |
| Document colours independent of theme | PLANNED | |

## §26 Settings

| Feature | Status | Evidence |
|---|---|---|
| General, appearance, viewing, editing | PARTIAL | Not built or run on Windows. General and appearance only; persistence unit-tested |
| OCR, conversion, saving, printing | PLANNED | |
| Security, performance, shortcuts, file associations | PLANNED | |
| Auto-save, recovery, default folders and formats | PLANNED | |
| Toolbar customisation | PLANNED | |

## §27 Shortcuts

| Feature | Status | Evidence |
|---|---|---|
| Default shortcuts | PARTIAL | Not built or run on Windows. Shell shortcuts only |
| Configurable shortcuts | PLANNED | |

## §28 Performance

| Feature | Status | Evidence |
|---|---|---|
| Async cancellable processing | PLANNED | |
| Virtualised thumbnails and lazy loading | PLANNED | |
| Caching, memory limits, disposal | PLANNED | |

## §29 Storage

| Feature | Status | Evidence |
|---|---|---|
| Local settings, recents, layout, signatures, preferences, search history, recovery | PARTIAL | Not built or run on Windows. Settings, recents and layout only (JSON files); storage unit-tested |
| Data location and clear data | PARTIAL | Not built or run on Windows. Data folder shown; recent history can be cleared. No clear-all-data |

## §30 Error handling

| Feature | Status | Evidence |
|---|---|---|
| Actionable errors for listed failure types | PARTIAL | Not built or run on Windows. File-open and corrupt-settings cases unit-tested |
| Crash logging and recovery | PARTIAL | Not built or run on Windows. Log writer unit-tested; unhandled-error hooks untested. No document recovery |

## §31 Security

| Feature | Status | Evidence |
|---|---|---|
| No PDF JavaScript | PLANNED | |
| Safe handling of hostile files | PLANNED | |
| Worker isolation | PLANNED | |
| Temporary file and password handling | PLANNED | |

## §32 Testing

| Feature | Status | Evidence |
|---|---|---|
| Automated tests for listed operations | PARTIAL | 75 tests pass on Linux for shell logic, storage, markup and pipeline contracts. No PDF operations exist |
| Sample PDF corpus | PLANNED | |

## §33 Installer

| Feature | Status | Evidence |
|---|---|---|
| Offline installer, shortcuts, uninstaller, version, icon | PLANNED | |
| PDF file association | PLANNED | |
| Portable mode | PARTIAL | Not built or run on Windows. Data-folder selection unit-tested; no portable package |
| Manual offline updates | PLANNED | |

## Blocked or excluded under current decisions

| Item | Status | Reason |
|---|---|---|
| Dynamic XFA forms | BLOCKED | Non-V8 engine, no PDF scripting |
| Running scripted form calculation, validation or formatting | BLOCKED | Excluded by the no-JavaScript rule |
| Guaranteed exact-layout PDF to editable Office | BLOCKED | Not technically achievable in general; approximate conversion stays PLANNED |
| Enforcing permission flags in other readers | BLOCKED | Outside the application's control |

## Phase 2B Stage 1 and stabilization (2026-12-02)
The duplicate `docs/FEATURE_STATUS.md` created by mistake during Stage 1 was merged into this file and removed.
- PDFium open/close through the worker process: **IMPLEMENTED**. Windows validation recorded 2026-12-04: main 162/162, native + Windows-only 38/38, S2 70/70 (logs not in the archive); Linux main 162, native 19.** No UI uses it; the app does not construct the worker client yet.
- Resource budget, bounded queue and waits: **IMPLEMENTED**, Linux-tested. Windows job-object enforcement: coded, **never executed**.
- Every viewer, rendering, search, thumbnail, password-prompt and printing row stays **PLANNED**. No row is COMPLETE.

## Corrective pass 2026-12-03
Worker lifecycle, mandatory hash and limiter, and budget validation: **IMPLEMENTED**, Linux-tested. Windows enforcement and CI: **NOT EXECUTED**. Viewer, rendering, search, thumbnails, printing: **PLANNED**. Not used by the app. No row is COMPLETE.

## Phase 2H — command-line opening (added 2026-12-20)
Only rows changed by Phase 2H are listed; the sections above are older and were not re-audited in this phase. Windows results: **none by the assistant**.

| Feature | Implemented | Automated Tests | Windows Build | Runtime Verified | Status |
|---|---|---|---|---|---|
| Open PDFs given on the command line (paths, spaces, Unicode, relative, repeats) | Yes | Linux: parser + real open pipeline (L01–L14) | Not yet run with these files | No | IMPLEMENTED |
| Forward files to the running instance (local named pipe, per user) | Yes | Linux: real pipe server and client (L19–L28) | Not yet run with these files | No (no real second process or window activation has been run) | IMPLEMENTED |
| Requests during startup queued, none lost | Yes | Linux (L15, L21, L22, L30) | Not yet run | No | IMPLEMENTED |
| Clear error when the running instance cannot be reached or is closing | Yes | Linux (L23–L26) | Not yet run | No | IMPLEMENTED |
| Bring the running window to the front | Yes (`AllowSetForegroundWindow` + `Activate`) | None possible on Linux | Not yet run | No | IMPLEMENTED, UNVERIFIED |
| File association, default-app registration, Explorer context menu | No (later phase, by design) | n/a | n/a | n/a | PLANNED |
