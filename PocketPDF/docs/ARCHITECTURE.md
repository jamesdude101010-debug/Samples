# PocketPDF: Architecture (Phase 0)

> **Phase 1 note:** the shell uses JSON files instead of SQLite, own MVVM classes and manual composition. See PHASE1.md, "Deviations from Phase 0".


Status: proposed, awaiting approval. Date: 2026-11-29. No feature code exists yet.
"PocketPDF" is a working name taken from the brief. The product name must not contain "Acrobat" or "Adobe".

Claims marked **[verify]** come from engineering background knowledge or are untested. A spike (ROADMAP.md) must prove them before dependent work starts.

## 1. Requirements analysis

The brief asks for broad Acrobat-style coverage, offline, with permissively licensed parts. Parity with a mature commercial editor is a very large, long-running effort. The plan therefore delivers a stable product at every phase and states fidelity limits.

### Tensions in the brief

| Requirement | Conflict | Proposed resolution |
|---|---|---|
| .NET 8/10 | .NET 8 support ended 2026-11-10 | .NET 10 LTS, supported to 2028-11-14 |
| Windows 10 x64 | Consumer Windows 10 22H2 support ended 2025-10-14; ESU and some LTSC editions continue | Target 22H2 (build 19045) and Windows 11; test both; confirm .NET's supported-OS list in Phase 1 |
| Form validation and formatting, but never run PDF JavaScript | Other readers normally implement these with PDF JavaScript | Declarative rules (range, length, pattern, date, number) enforced by PocketPDF only. Write no JavaScript. Tell users other readers will not enforce the rules. Calculated or scripted fields in existing files do not run |
| Convert Office files without Microsoft Office | We have not identified a permissive in-process .NET engine with dependable fidelity | Optional offline LibreOffice add-on, run as a separate process |
| Edit existing text, preserving layout | PDF stores positioned glyphs, not paragraphs; subset fonts may lack glyphs | Edit text runs and lines; substitute fonts with notice; no promise of Word-like reflow |
| Detect OCR language | Tesseract's orientation/script detection identifies script, not language **[verify]** | Detect script, suggest installed packs, user confirms |
| Restrict page extraction and commenting | PDF permissions are a fixed set of flags, enforced by the reader | Map each UI option to the real flags; show which options share a flag; show the warning |
| Set as PDF app | Windows 10/11 reserve the default-app choice for the user **[verify]** | Register as a handler and link to Windows Default Apps |

## 2. Stack

C# on .NET 10, WPF, MVVM, self-contained win-x64 publish. We keep the preferred stack.

Alternatives considered: Avalonia would make Linux/macOS UI portable, at the cost of departing from the brief and redoing Windows integration. Electron or Qt would add a second language boundary or a different licensing burden. To keep a later port affordable, view models and all logic target plain `net10.0`; only the App and Platform.Windows projects are Windows-specific. A future port still means writing a new UI.

## 3. Layers

```
App (WPF views, controls, themes)       Platform.Windows (print, certificates, shell, DPAPI)
          |                                   |
Presentation (view models; no WPF types)      |
          |                                   |
Application (use cases, job queue, save pipeline, undo)
          |
Core (models, interfaces, commands; no third-party packages)
          ^
Adapters: Pdf.Pdfium, Pdf.Structure, Pdf.Qpdf, Ocr, Conversion, Security,
          Signing, Redaction, Storage
          |
Worker process: hosts the adapters that parse untrusted files
```

Dependencies point toward Core. No third-party type crosses an adapter boundary. The App project is the composition root. It references Storage and Platform.Windows, and talks to PDF adapters only through a Core interface implemented by a worker client. Business logic does not go in code-behind.

## 4. PDF engine strategy

No single permissive library covers the brief, so each job has one owner.

| Job | Owner | Notes |
|---|---|---|
| Render, text and character boxes, search input | PDFium | |
| Page insert, delete, move, rotate, import | PDFium | Outlines, form fields, links and named destinations need explicit preservation tests **[verify]** |
| Page objects (text, images, paths) | PDFium edit API | `FPDFPage_GenerateContent` is required before saving |
| Markup annotations, form filling | PDFium | Subtypes it cannot create go to Structure **[verify list: line, polygon, callout]** |
| Outline editing, form field creation, remaining annotations, metadata, watermarks, headers, Bates | PDFsharp 6 | Object-level work; appearance streams are ours to generate and test |
| Encryption, permissions, structural check and repair, stream optimisation | qpdf | |
| OCR | Tesseract | Invisible text added to the original page |
| Signature cryptography | .NET `System.Security.Cryptography.Pkcs` | PDF byte-range writing is described in section 8 |

### One writer at a time

Two libraries must never hold diverging copies of a document. A document session is a sequence of **revisions**:

1. PDFium owns the live in-memory document used by the viewer.
2. An operation owned by another engine first flushes PDFium to a temporary revision.
3. That engine reads it and writes the next revision.
4. PDFium reloads. Undo keeps the earlier revision or a reversible command.

Handoffs cost time on large files, so related changes are batched. If PDFsharp cannot parse a file PDFium opens, try a qpdf-normalised copy. If that also fails, disable the affected tool and explain why. Normalising rewrites the file, so it is never applied to a signed original.

Round trips can silently drop content. Every writer path gets preservation tests: outlines, links, forms, annotations, attachments, tags, layers, metadata and visual page comparison.

### Viewing versus modifying

| Rendering or reading only | Changes the PDF's native structure |
|---|---|
| View modes, zoom, view rotation, full screen, presentation | Page rotate (saved), crop, resize, reorder, merge, split |
| Thumbnails, outline display, navigation | Outline editing |
| Search and highlight, text selection and copy | Annotations, forms, text and image editing |
| Comparison overlays, print preview | OCR layer, watermark, page numbers, Bates |
| Redaction marks before Apply | Applying redaction, compression, encryption, signing |
| Export to images or text (writes new files) | PDF creation |

Cropping only changes the visible box; hidden content stays in the file. The UI must say that cropping is not redaction.

## 5. Processes and threading

> **S2 evidence (2026-12-01, Linux only):** worker process, current-user pipe, shared-memory rendering, crash detection and timeout kill worked in a spike. Windows is unproven. The numbered integration plan is in PHASE2_S2_SPIKE_REPORT.md section 13. Nothing here is in the application yet.

PDFium's header states that none of its APIs are thread-safe and that only one call may run at a time. Threads alone therefore give no parallel PDFium work.

- The UI process never loads a PDF parser.
- Each open document gets a worker process (idle workers can be released). Inside it, one dispatcher thread serialises all PDFium calls.
- Batch jobs use a small separate worker pool.
- Control messages use local named pipes restricted to the current user. Bitmaps use shared memory.
- Visible pages have highest priority, then neighbours, then thumbnails. Stale requests are cancelled.
- A hung or crashed worker is killed and restarted; unsaved work is replayed from the recovery journal.
- Windows Job Objects set memory limits and clean up child processes.

A separate process gives crash isolation. **It is not by itself a security sandbox.** Restricted tokens or AppContainer are a Phase 2 spike. Until one works, documentation must not claim sandboxing.

## 6. Rendering and large files

Virtualised page list and thumbnails; only visible and nearby pages are rendered. Low-resolution preview first, then sharp tiles at high zoom. Least-recently-used bitmap cache with a byte budget. Load through file-access callbacks where practical, so large files are not copied whole into memory. Document colours never follow the app theme.

Proposed targets (not measurements), on a defined reference PC in Phase 2: first page of a 500-page text PDF within 2 s; UI input never blocked over 100 ms; default bitmap cache 256 MB. Scanned and vector-heavy files get their own baselines.

## 7. Saving, undo and recovery

- Edits are commands with `Apply` and `Revert`. Operations that cannot be reversed cheaply snapshot affected pages or a revision.
- Save: write to a temporary file on the target volume, flush, reopen and validate, then replace atomically. Keep a backup for destructive operations. Check for external changes and locks first. Network and removable drives need fallback handling.
- Recovery stores a base-file fingerprint plus a journal. The journal can contain document text, so protect it with Windows DPAPI and delete it after a clean save or close. Revisions of password-protected files are never left in plaintext. Portable mode needs a separate design because DPAPI ties data to the Windows account or machine.
- Temporary files live in one per-session folder, cleaned on exit and at next start. Deletion does not guarantee erasure on modern disks.

## 8. Security-sensitive designs

### Redaction
- **Secure raster mode (first):** render each affected page, burn in the marks, and rebuild the page from that image. Vector content and original text on the page are lost. Optional OCR runs only on the redacted image.
- **Content-preserving mode (later, separately gated):** remove glyphs, image pixels and vectors, including inside reused form objects.

Both write a complete new file, never an incremental update, and drop unreferenced objects. Both also handle annotations, form values, bookmarks, metadata/XMP, attachments, page thumbnails, structure-tree alternate text and hidden layers. Where safe removal cannot be established, the item is removed or the operation fails. Verification re-extracts text, searches raw and decoded streams, and inspects remaining objects. It reports what was checked; it cannot prove that no sensitive information remains (for example, the same words elsewhere or encoded in an image). Output is always a separate file.

### Signatures
- The UI and data model separate **visual signature** (a picture), **digital signature** (cryptographic) and **certificate-based** identity and trust. A visual signature never gets a verified badge.
- Signing needs an incremental update. We found a 2024 PDFsharp maintainer statement that multiple signatures were not supported because incremental updates were missing; we saw nothing showing this has changed **[verify against the pinned release]**. qpdf is used here for full rewrites only. PDFium offers an incremental save flag, but not a complete signing workflow **[verify]**. Plan: a small, heavily tested incremental signature writer. Until it passes, refuse to add a second signature, and warn before any save that would invalidate one.
- Offline validation: integrity can be checked locally; revocation status and timestamps may be **unknown**. Show that state. Configure certificate-chain checks to disable certificate downloads and online revocation. No timestamp server.

### Untrusted files
No PDF JavaScript: use a non-V8 PDFium build and assert this in the build. This also rules out dynamic XFA. Do not follow launch, remote-go-to or submit actions. Open web links only after the user confirms. Do not auto-open attachments. Limit decompression, pixel counts, recursion and time. Office and HTML import blocks macros and external resources, including network paths. Fuzz and corrupted-file tests run against the worker. Passwords are never logged, stored or put on command lines; managed memory cannot guarantee they are wiped.

## 9. Offline guarantee

The application contains no networking features. Enforcement: a build check for forbidden networking namespaces and packages; review of each dependency; release testing with all outbound traffic monitored, including child processes and Windows certificate APIs. A source check alone cannot see native libraries. Installers bundle all runtimes. Updates are manual: run a newer installer.

## 10. Data storage

Installed: `%LOCALAPPDATA%\PocketPDF\` (database, thumbnails, signatures, recovery, logs, OCR packs). Portable: a `Data` folder beside the app when `portable.flag` exists. SQLite holds recent files, settings and layout. Saved signatures are DPAPI-protected. The search index is opt-in because it stores document text; ordinary search works in memory. Thumbnails also reveal content: they are disabled for encrypted files and cleared with history. Logs omit document text, passwords and, by default, full paths. "Clear application data" is built in.

## 11. Errors

Adapters return typed errors (corrupt, password needed, unsupported, locked, access denied, disk full, out of memory, engine crashed). The UI gives the cause and a next step. Global handlers log failures and start recovery. Nothing fails silently.

## 12. UI

Title and document tabs; command toolbar; left navigation (thumbnails, outline, search, comments); central viewer; right contextual tools; status bar. Panels resize, hide and, for the sidebar, switch sides. Light, dark and system themes through our own resource tokens. A command registry drives toolbar, menus and configurable shortcuts. A tool appears only when it works. Keyboard access, screen-reader names and high-DPI scaling are requirements from Phase 1.

## 13. Feature notes

- **Printing (2G):** Windows print APIs (System.Printing) behind `IPrinterService`/`IPrintJobService`; pages are rendered by the worker's existing render operation at print resolution, one at a time, and drawn by a WPF `DocumentPaginator`. The preview uses the same layout code (`PrintLayout`). See docs/PHASE2G_PRINTING_REPORT.md.
- **Compression:** works on a copy; estimates from sampled images and is labelled an estimate; reports actual size; refuses to present a larger result as a success.
- **OCR:** skip pages that already have text unless forced; map coordinates through rotation and crop; use a Unicode font for the invisible layer.
- **Conversion:** PDF to DOCX, XLSX, PPTX, RTF and HTML is layout reconstruction and will be imperfect, especially tables, columns and right-to-left text. PPTX offers "faithful picture" or "editable, approximate". HTML to PDF through LibreOffice has limited CSS support. WebView2 is not proposed because we have not established that it can meet the no-telemetry requirement.
- **Search:** regex runs with a time limit.
- **Comparison:** align pages by text and image similarity, then diff words and visuals. Reorder and layout results are heuristic.

## 14. Project structure

```
PocketPDF/
  (one .csproj per module)
  src/
    PocketPDF.Core/  PocketPDF.Application/  PocketPDF.Presentation/
    PocketPDF.Pdf.Pdfium/  PocketPDF.Pdf.Structure/  PocketPDF.Pdf.Qpdf/
    PocketPDF.Ocr/  PocketPDF.Conversion/  PocketPDF.Security/
    PocketPDF.Signing/  PocketPDF.Redaction/  PocketPDF.Storage/
    PocketPDF.Worker/  PocketPDF.Platform.Windows/  PocketPDF.App/
  tests/  (Core, Application, Pdf integration, UI automation, fixtures)
  installer/  third-party/  build/  docs/
```

Mapping from the brief: Views, Controls, Themes and Resources live in App; ViewModels in Presentation; Models in Core; Services in Application; Database in Storage; Forms and Annotations start as folders in Application and the PDF adapters and become projects only if they grow.

## Worker integration (Phase 2B Stage 1)
App → `IPdfDocumentService` (Core) → `PdfWorkerClient` (Application) → named pipe (current user only) → `PocketPDF.Worker` → `PdfiumEngine`.
The host never loads PDFium. The worker is crash isolation plus a Windows job-object memory limit, not a security sandbox.

### Worker client lifecycle (corrective pass)
States NotStarted, Starting, Running, Failed, Stopping, Stopped. A limiter is required; the worker verifies its own job limits, then the library SHA-256, then loads PDFium. Cancellation never interrupts PDFium. The app does not use the worker yet.

## Render path (Phase 2C, development only)
App -> `IPdfDocumentService.RenderPageAsync` -> `PdfWorkerClient` -> pipe (sizes and names only) -> `WorkerHost` -> `PdfiumEngine` -> **host-created shared buffer** -> host copies the pixels into a `PdfBitmap`. The host plans the bitmap with `RenderLimits.TryPlan` and the worker independently makes the same plan and requires an exact match; pixels never cross the pipe. See `docs/PHASE2C_RENDER_PATH_REPORT.md`. Still not a sandbox: the worker is crash isolation plus a Job Object memory limit. Verified on Linux only.

## Command-line opening and single instance (Phase 2H)
`PocketPDF.Application.Launch`: `LaunchParser` (arguments to full paths; no disk access), `InstanceServer`/`InstanceClient` (a per-user local named pipe, length-prefixed JSON, no network), `LaunchCoordinator` (queue until ready, one request at a time, through the existing `MainViewModel.OpenPathsAsync`). The App owns the Windows parts: the existing named mutex, starting the pipe early in `OnStartup`, `AllowSetForegroundWindow`, and activating the window. There is one open pipeline: `DocumentInspector` for file checks, the per-tab viewer for password and damaged-file handling. See docs/PHASE2H_COMMAND_LINE_REPORT.md.
