# Windows smoke failure investigation: "Real test PDFs: 8 of 10 opened as information tabs"

## Summary
**No fixture file failed to open, and no product defect was found.** The failing assertion was a stale fixture-inventory pin in the self-test, caused by a file I added in Phase 2B Stage 1.

- The "two exact failing filenames" do not exist as failures. The two files that are *not* opened are `corrupted-header.pdf` and `renamed-image.pdf`, and they are supposed to be rejected. The verification run itself reports them rejected by name.
- Cause: `SelfTestRunner.TestRealFiles` asserted `files.Length == 9 && added.Count == files.Length - rejected.Length`. Stage 1 added `tests/fixtures/pdf/actions.pdf` (a 10th fixture, for the worker security tests). The folder now has 10 files, so `files.Length == 9` is false while `added.Count` (8) is exactly the correct `10 - 2`. The message "8 of 10" prints `added.Count` and `files.Length`; it reads like "2 failed" but 8 is the expected number.
- Fix: the self-test now compares file **names** against `tests/fixtures/pdf/manifest.json` (single source of truth, also used by the unit tests). The expectation was not changed from 10 to 8: the folder is expected to hold 10 listed files, 8 that must open and 2 that must be rejected, each by name.
- The mistake was mine: I added a fixture to a shared folder that the Windows-only self-test enumerates, and I could not build or run the WPF app here, so I did not look for that dependency.

## Evidence and its labels
| Claim | Evidence | Label |
|---|---|---|
| The folder has 10 `*.pdf` files | `ls tests/fixtures/pdf` (this repair) | VERIFIED |
| The old predicate is false for 10 files | evaluated: `10 == 9` is false; `10 - 2 = 8` | VERIFIED |
| Windows opened 8 and rejected 2 by name | your report of the run ("8 of 10", rejected-by-name check not failing) | RECORDED (log not supplied) |
| Which 8 opened on Windows | inferred from the count plus the deterministic header check below; the original log did not print names | INFERRED (strong) |
| Per-file actual result below | `DocumentInspector` run on every fixture on Linux (unit test S03); the check reads only the first 1 KB and is OS-independent apart from path handling | VERIFIED on Linux |
| Windows result after the repair | not executed | **NOT VERIFIED** |

The original Windows self-test log and exception details were not part of the request, so nothing about the Windows run beyond the reported lines is claimed.

## The 10 files
Phase 1 reads only the first 1 KB and does not parse the document (`DocumentInspector`). "Actual" is the Inspector's result on Linux.

| File | Valid PDF? | Expected | Actual | Result |
|---|---|---|---|---|
| one-page.pdf | Yes (1.3) | Opens | Ok | OK |
| multi-page.pdf | Yes (1.3) | Opens | Ok | OK |
| text.pdf | Yes (1.3) | Opens | Ok | OK |
| images.pdf | Yes (1.3), ~146 KB | Opens | Ok | OK |
| large.pdf | Yes (1.3), ~7 MB | Opens, not read fully | Ok | OK |
| actions.pdf | Yes (1.7), OpenAction/URI/Launch/SubmitForm; **the 10th file** | Opens; actions never executed | Ok | OK |
| password-protected.pdf | Yes, encrypted | Opens as information tab (no password handling in Phase 1) | Ok | OK, documented limit |
| corrupted-truncated.pdf | Header valid, body truncated | Opens as information tab (Phase 1 cannot see damage) | Ok | OK, documented limit; the worker engine reports damage when a document is really opened (native tests) |
| corrupted-header.pdf | No (no `%PDF-` in first 1 KB) | Rejected with a message | NotPdfContent: "The file has no PDF header. It may be damaged or a different file type." | OK |
| renamed-image.pdf | No (PNG with `.pdf` name) | Rejected with a message | NotPdfContent, same message | OK |

Counts: 10 files, 8 open, 2 rejected. `password-protected.pdf` and `corrupted-truncated.pdf` open as information tabs by design today. That is a limitation of Phase 1, not a regression, and the tests now state it instead of leaving it implicit.

## Cause classification (section 1 of the request)
File extension/type detection: no. Header validation: working as designed. Metadata parsing: none exists. Permissions/paths: no. Encrypted: opens (header only). Unusual structure: `actions.pdf` opens. Malformed: the two rejected are meant to be. Unsupported features: n/a. **Incorrect test fixture expectation: yes** (the pin to 9). Application defect: no.

## Code changes
- `tests/fixtures/pdf/manifest.json` (new): each fixture, expected result, kind and note.
- `src/PocketPDF.Application/Diagnostics/FixtureManifest.cs` (new, no UI types; first placed in the app project, moved by the build fix below): loads the manifest; `Verify` compares names (folder contents, opened tabs, rejected files named in the notification) and returns a sentence per problem naming the files.
- `src/PocketPDF.App/Diagnostics/SelfTestRunner.cs`: `TestRealFiles` uses the manifest instead of `files.Length == 9`; the log line still begins "Real test PDFs: X of Y opened as information tabs" and now appends the manifest's expectation and, on failure, the exact file names. A missing or unreadable manifest fails the check with a clear message.
- Unit tests reference the same production class (no linking).
- No change to `DocumentInspector`, the worker, PDFium, its pin or any security control.

## Regression tests (main suite 162 to 168; no existing test changed)
| Test | What it proves |
|---|---|
| S01 | every fixture file is in the manifest and every manifest file exists (10 = 8 + 2, written out) |
| S02 | the old 9-file pin would have failed; adding an unlisted fixture is reported by name; swapping a wrong file for a right one is reported by name even with a matching total; an unnamed rejection is reported |
| S03 | each fixture's exact Inspector status, rejected files give the "no PDF header" message and no document info, files are never modified |
| S04 | the whole folder through the view model: 8 tabs, an already-open document is untouched and not duplicated, rejected files do not enter Recent, the notification says why |
| S05 | actions.pdf (unusual structure), the encrypted file and the 7 MB file open with no notification |
| S06 | empty file, `%PDF` cut mid-signature, header-only file (opens; documented), a PNG renamed `.pdf`, a PDF named `.txt`, a folder, a missing file: exact status and message each |
Mutation check: removing `actions.pdf` from the manifest makes S01, S02 and S04 fail (`test-results/smoke-repair/mutation-unlisted-fixture.txt`).

## Before and after
| | Before | After |
|---|---|---|
| Main suite, Linux | 162/162 | **168/168** (`test-results/smoke-repair/main-linux.txt`) |
| Build, Linux, tests project | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `build\verify-windows.ps1` on Windows | exit 8 (self-test: 1 failure), packaging skipped; 17/17 projects, 162/162 | **NOT VERIFIED: not run** |
| Self-test line | FAIL `Real test PDFs: 8 of 10 ...` | expected PASS; **NOT VERIFIED** |
| Package stage | skipped | NOT VERIFIED |
| WPF App compile of the edit | | **NOT VERIFIED here** (WPF is not buildable on this system). `FixtureManifest.cs` is compiled by the unit-test project; the `SelfTestRunner` edit was reviewed by reading and uses only members that already exist (`Tab.FileName`, `Notification`, `Expect`) |

## What you should run
`build\verify-windows.ps1`, and expect the exit code 0 and the packaging stage to run. If the real-files line fails again it now names the files, for example `X should open ... but did not`, and that would be new evidence. Do not treat this as fixed until that run exists.

## Remaining issues
- Windows verification not executed by me; success is not claimed.
- Phase 1 cannot detect truncation or encryption (documented; the viewer phase must).
- Phase 2C not started. CVE-2026-130976 unchanged: INCONCLUSIVE, release blocker.


## Build-fix follow-up (Windows release build failed: CS0246 / CS0103 `FixtureManifest`)
Windows run of `build\verify-windows.ps1`: restore PASS, release build FAIL at `SelfTestRunner.cs(185,9)` and `(186,26)`.

**Cause (my error):** the app project's root namespace is `PocketPDF.Desktop` (its csproj says so, to avoid clashes with `PocketPDF.App` and `PocketPDF.Application`). I wrote `FixtureManifest.cs` in the app folder with the namespace `PocketPDF.App.Diagnostics`, and `SelfTestRunner` (namespace `PocketPDF.Desktop.Diagnostics`) never imported it. The unit-test project linked the file, so it compiled there and the unit tests passed; the WPF app could not be built on Linux, so nobody compiled the real consumer. This also means the earlier report's "reviewed by reading" statement was not enough, which I had flagged as NOT VERIFIED.

**Fix (smallest correct):**
- `FixtureManifest` moved to the existing production project `src/PocketPDF.Application/Diagnostics/FixtureManifest.cs`, namespace `PocketPDF.Application.Diagnostics`. Both the app (already references Application) and the tests (already reference it) use it; no new project, no linked source, no dependency of the app on tests.
- `SelfTestRunner.cs`: `using PocketPDF.Application.Diagnostics;`; the catch is now `IOException or InvalidDataException`.
- `Load` is stricter and never falls back: missing file gives `FileNotFoundException`; bad JSON, missing/mistyped field, unknown `expect` value (must be a `FileCheckStatus` name), duplicate name, empty name or an empty list give `InvalidDataException` with the reason. The self-test turns either into a failing check with the message.
- `tests/PocketPDF.Tests/PocketPDF.Tests.csproj`: link removed. `SmokeFixtureTests`: `using` updated.
- Manifest schema and expectations unchanged: 10 fixtures, 8 open, 2 rejected. `manifest.json` untouched.
- Manifest location at runtime: next to the fixtures, in the folder given with `--fixtures` (`build\ci-smoke.ps1` passes `tests\fixtures\pdf`). It is a test input, not copied to the app output, and the self-test does not depend on the unit-test output.

**Tests:** S01 to S06 unchanged and passing; added S07 (missing/malformed manifests, eight malformed variants plus a good one), S08 (production loader on the real folder; unlisted `surprise.pdf` detected by name), S09 (self-test uses `FixtureManifest.Load`, no hard-coded count, manifest not in the app folder, app csproj links nothing and references no tests, tests do not reference the app), S10 (every `.cs` in the app project declares `PocketPDF.Desktop.*`; fails if a file such as the broken one is placed there, `test-results/build-fix/mutation-wrong-namespace.txt`).

**Evidence here (Linux):** main suite 172/172 (162 + S01-S06 + S07-S10), 0 warnings, 0 errors (`test-results/build-fix/main-linux.txt`). The edited `TestRealFiles` body was compiled unchanged against the real Application and Core projects in a scratch library with stubs for the WPF-only members (0 warnings, 0 errors): this proves the names resolve, but it is **not** a build of the WPF project.
**Not verified:** the Windows release build, the 17-project build, the self-test, the package stage. `src/PocketPDF.App` cannot be built here (WPF targeting pack needs NuGet, blocked).
