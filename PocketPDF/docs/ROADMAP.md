# Development plan

> **Phase 1 (2026-12-01):** user-reported Windows verification passed; manual visual checks open. See PHASE1_WINDOWS_VERIFICATION.md.
> **Phase 2:** split into 2A (S2 spike), 2B (worker and document sessions), 2C (viewer), 2D (thumbnails, outline), 2E (search), 2F (passwords, errors), 2G (printing — implemented, Windows NOT VERIFIED, docs/PHASE2G_PRINTING_REPORT.md), 2H (command-line open — implemented, Linux-tested, Windows NOT VERIFIED, docs/PHASE2H_COMMAND_LINE_REPORT.md). **2A: awaiting formal approval** (Linux pass; Windows not run; CVE-2026-130976 INCONCLUSIVE). **2B Stage 1: corrected 2026-12-03, CONDITIONAL PASS, Linux only** (docs/PHASE2B_STAGE1_CORRECTIVE_REPORT.md); Windows validation not run. 2B remaining stages and 2C onward not started; 2C needs your explicit approval.


A phase starts only after the previous one passes its gate. Phase 1 needs your approval.

## Build and verification environment
Tested on 2026-11-29 in the authoring workspace (Linux): the .NET 10.0.115 SDK installs and a plain console app builds. A WPF probe **failed at restore because api.nuget.org is blocked**. Linux also cannot run WPF.

Phase 1 therefore needs one of:
1. **Recommended:** a GitHub repository with a Windows CI runner that builds, runs tests and captures UI screenshots, plus your Windows PC for hands-on checks. Check Actions minutes and cost for your account; the repository must be accessible to this session. CI is a development tool only; the app stays offline.
2. You build and test on your Windows PC and return logs and screenshots. Slower.

Without a real Windows build and run, no UI feature may be marked above PARTIAL. Hosted runners are Windows Server, so Windows 10 and 11 need testing on real or virtual machines **[verify runner images at setup]**.

## Gaps in the brief's phase list, now assigned
The brief's phases did not clearly schedule these:

| Requirement | Assigned to |
|---|---|
| Safe save, backup, recovery journal | 3 (before any editing) |
| Native printing and preview | basic in 2, all options in 10 |
| Bookmark editing | 3 |
| Organizer extras: replace, reverse, split/merge options and preview | 3 |
| Comment export, replies | 4 |
| PDF creation (shapes, tables, backgrounds) | 5 |
| Office and HTML to PDF; RTF, HTML, TXT, TIFF, BMP output | 7 |
| Compression | 8 (batch use in 9) |
| Settings pages, configurable shortcuts | framework in 1, grows per phase, audit in 10 |
| File association, Explorer opening | command-line open in 2 (2H implemented, Windows NOT VERIFIED), registration in 11 (not started) |

## Phases and exit gates
Every gate also requires: clean build, passing tests, no dead controls, updated FEATURE_STATUS.md, licence check.

| Phase | Scope | Gate |
|---|---|---|
| 0 | Planning and skeleton | Your approval |
| 1 | Shell, themes, panels, tabs, MVVM, settings, SQLite, recent files, drag and drop, error handling, CI | Runs on Windows 10 and 11; settings and layout persist; only working controls shown. Until Phase 2, opening a file creates a tab with file details and says viewing is not yet available. Thumbnails in recent files arrive in 2 |
| 2 | Worker, rendering, view modes, navigation, thumbnails, outline view, search, passwords, basic print | 500-page, corrupt, encrypted and scanned fixtures pass; worker crash is survivable; performance baselines recorded |
| 3 | Save pipeline, undo, recovery, organizer, merge, split, bookmarks | Preservation tests pass; interrupted save leaves the original intact |
| 4 | Annotations and comment panel | Round-trip in PocketPDF and manual checks in at least two other readers |
| 5 | Text/image/object editing, crop/resize, authoring | Visual-diff tests show untouched content unchanged within set tolerance; limits shown in UI |
| 6 | OCR, searchable PDF, multi-document and folder search | Accuracy baseline per tested language; text alignment tests; works with network disabled |
| 7 | All conversions | Fixture corpus per format; fidelity limits shown before export |
| 8a | Protect, compression, watermarks, headers, Bates | Encryption checked in other readers |
| 8b | Forms | Fill/create round trips; no JavaScript |
| 8c | Signatures | Verified by an independent validator; tamper tests; earlier signatures stay valid |
| 8d | Redaction | Adversarial leak corpus passes; separate-file output |
| 8e | Comparison | Known-change corpus with recorded misses and false positives |
| 9 | Batch centre: queue, pause, cancel, retry, logs | One failed file does not stop a queue; cancel leaves no partial output. Pause takes effect between work units |
| 10 | Performance, accessibility, security, full audit | Targets met or exceptions documented; fuzz and long-run tests |
| 11 | Installer, portable ZIP, documentation | Clean-VM offline install and uninstall; no outbound traffic observed; notices included |

Phase 8 is split so each high-risk area has its own gate. Phases 5, 7 and 8 carry the most uncertainty. No calendar estimate is offered until Phase 2 spikes give evidence.

## Spikes (throwaway experiments with pass/fail results)
| Spike | When | Question |
|---|---|---|
| S1 | start of 1 | Does the Windows CI path build, run and screenshot WPF? |
| S2 | start of 2 | PDFium bindings: non-V8, render, shared-memory transfer, timing |
| S3 | 2 | How far can the worker be sandboxed? |
| S4 | start of 3 | What survives page operations in PDFium and qpdf? What survives PDFium/PDFsharp handoffs? |
| S5 | start of 4 | Which annotation types and appearances can each engine write? |
| S6 | before 5 | Text editing with embedded and subset fonts |
| S7 | before 8c | Incremental signing |
| S8 | before 8d | Redaction leak tests |

## Testing
Unit tests for Core, Application, Presentation; integration tests with real engines; golden-image comparisons; UI automation; manual checklist for printing, shell integration, scaling and other-reader compatibility. Fixtures are generated or openly licensed, never private documents: small, 500+ pages, scanned, encrypted, images, tables, forms, unusual fonts, right-to-left and CJK, signed, hostile and corrupted.
