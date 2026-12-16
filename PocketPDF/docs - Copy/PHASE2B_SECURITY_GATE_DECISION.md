# Phase 2B security gate decision (2026-12-04)

## Decision: **GATE NOT PASSED. Distribution BLOCKED. Phase 2C is not approved by this gate.**
Phase 2C may begin only if you explicitly decide to proceed on the development-only basis described below. I have not started it.

| Area | Status | Label |
|---|---|---|
| Phase 2B Stage 1 tests | Windows: main 162/162, native + Windows-only 38/38, S2 70/70 | RECORDED (your message; logs not supplied; not re-run here). Linux: unchanged, last run main 162/162, native 19/19, S2 68 + 2 Windows-only skips (this session) VERIFIED |
| PDFium provenance | Source commit not recovered; publisher workflow and artefact identity known | NOT VERIFIED (source) / VERIFIED (publisher) |
| CVE-2026-130976 | **INCONCLUSIVE, release blocker** | see audit |
| Security configuration | Matches the stated design, see below | VERIFIED code / RECORDED Windows runs |
| Licensing | Notices for PDFium and its build dependencies exist in `third-party/pdfium-159.0.8149/` (pdfium, pdfium-binaries, abseil, freetype, icu, libpng, zlib, etc.); no package yet copies them; pypdfium2's own notices are not needed unless its code ships (only the binary is used) | VERIFIED present; packaging NOT VERIFIED (no installer exists) |
| Signing | PDFium DLL: Authenticode `NotSigned` (RECORDED from the Windows run). Application: not signed (no installer, no signing step in `build/` or `.github/`). A hash match proves it is the pinned file only | VERIFIED (absence of signing config) |
| Distribution | **BLOCKED**: CVE, provenance, signing, packaging of notices | |
| Replacement | none verified; Option C now, Option B as the route (see assessment) | |

## Security configuration checks (distinguishing code from dynamic evidence)
| Requirement | Code | Dynamic |
|---|---|---|
| PDFium only in the worker; WPF host never loads it | Only `PocketPDF.Worker` references `PocketPDF.Pdf.Pdfium`; the only `NativeLibrary.TryLoad` is in `PdfiumNative.cs` | N16 (module lists), Linux VERIFIED; Windows RECORDED |
| V8 disabled | Build flag only in the binary | V8-only exports absent: Linux VERIFIED, Windows RECORDED |
| PDF JavaScript not executed | No form environment, no JS platform created; six functions bound | S2 matrix: 0 of 20 markers executed in environments A, B, C (Linux VERIFIED; Windows RECORDED) |
| Job Object mandatory; memory and process limits | Client refuses a start without a limiter (test-only flag is internal); worker verifies its own job (flags, memory, active-process limit 1) before loading anything | Windows 38/38 RECORDED, incl. WIN01, WIN02, WIN12 |
| Pipe restricted to the current user | `PipeOptions.CurrentUserOnly` (`PdfWorkerClient.cs:239`) | No test inspects the pipe's access list: **NOT VERIFIED dynamically** |
| SHA-256 mandatory before load | `Sha256Pin`, `PdfiumEngine` | I01 to I10, Linux VERIFIED; Windows RECORDED |
| URI/Launch/SubmitForm/other callbacks inert; no process, network or arbitrary file access | No action, form or callback API is bound; none is registered | Process creation: WIN15 to WIN17 with positive control (RECORDED). **Network and file-access monitoring: NOT VERIFIED dynamically** |
| Crash vs timeout distinct; restart limits | `PdfWorkerClient` classification and monotonic window | R01 to R14: Linux VERIFIED; Windows RECORDED |
Not claimed: that the worker is an OS sandbox (it is crash isolation plus job limits), or that the absence of V8 removes every PDF-action or callback risk. A memory-safety bug in PDFium's parsing of a hostile file, which is the class of CVE-2026-130976, can still occur inside the worker; the worker limits its damage to that process but does not prevent it.

## What I did and did not do in this task
Done: recorded identities and hashes; decoded the attestations; searched the binaries and upstream sources; re-checked the public CVE sources; assessed replacements; wrote the four reports; corrected stale statements.
Not done: no binary or pin changed; no tests were re-run because no code or dependency changed (the identity check re-verified the hashes only); no Windows execution.

## Remaining blockers
1. Source commit of the bundled binary (needs the Actions log line or a build whose commit we choose).
2. Fixing commit and ancestry proof for CVE-2026-130976.
3. Unsigned DLL and no signing/packaging of notices for any release.
4. Dynamic evidence for network, file access, and pipe access control (not built).

## How Phase 2C could be allowed
Only by your explicit instruction, on the stated basis: development builds, trusted test PDFs, no distribution, binary unchanged and hash-pinned. The gate itself stays closed for release until blockers 1 to 3 are resolved.

## Update 2026-12-13 (build-log evidence)
Decision unchanged: **GATE NOT PASSED; distribution BLOCKED; Phase 2C not approved.** The owner-supplied upstream log (run 42640517128, Windows x64 job 129240809321, success, `gclient sync --revision origin/chromium/8149 --no-history --shallow`, 1,252/1,252 Ninja steps) confirms a moving-branch source build but names no PDFium commit. Blocker 1 (source commit) is therefore still open, blocker 2 (fixing commit and ancestry) is untouched, and CVE-2026-130976 stays **INCONCLUSIVE, release blocker**. Details and the evidence still needed: `docs/PHASE2B_PDFIUM_PROVENANCE_REPORT.md`, section "Evidence update 2026-12-13". No Windows tests were rerun.
