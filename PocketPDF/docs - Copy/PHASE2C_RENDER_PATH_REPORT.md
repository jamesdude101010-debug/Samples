# Phase 2C: render path (2026-12-13)

**Scope (owner-approved, development and testing only):** the worker render operation, shared-memory bitmap return, strict validation, and tests. **Not in this step:** any WPF viewer UI, thumbnails, search, printing, or any later phase. The PDFium binary and its SHA-256 pin are unchanged (`42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29`). **CVE-2026-130976 remains INCONCLUSIVE and release-blocking.** Trusted, locally created fixtures only. No distribution.

## Result
| Item | Status |
|---|---|
| Implementation (Core, Pdfium, Worker, Application) | Written; builds on Linux with 0 warnings, 0 errors |
| Linux main suite | **192/192 PASSED** (172 before + 20 new `RenderTests` R01-R20); `test-results/phase2c/main-linux.txt` |
| Linux native suite (real worker process, real PDFium `libpdfium.so`, SHA-256 `c76dc0f7...27f9`) | **28/28 PASSED** (19 earlier + 9 new N20-N28); 19 Windows-only tests **NOT RUN** (excluded by the runner); `test-results/phase2c/native-linux.txt` |
| Windows: build, unit tests, native tests, Windows-only tests, self-test, package stage | **NOT VERIFIED** (not run; no Windows in this environment) |
| WPF application build | **NOT VERIFIED.** The App project cannot be compiled here and was not touched in this step |
| Shared memory on Windows (named section) | **Written but never executed on Windows: NOT VERIFIED.** On Linux a user-only file in `/dev/shm` stands in |

## Design
1. The host asks the worker for the page size (`pagesize`, points).
2. The host decides the bitmap with `RenderLimits.TryPlan` (width, height, stride, bytes), refusing before anything is allocated.
3. The host creates a shared buffer of exactly that size (`SharedBitmapBuffer`, random name `pocketpdf-<32 hex>`).
4. The host sends `render` with the name, scale, quarter turns, and the planned width, height, stride and byte limit.
5. The worker trusts none of it: it reads the page size itself, makes the same plan, requires an **exact** match, opens the buffer at exactly that size, and PDFium draws straight into it (`FPDFBitmap_CreateEx` on the shared memory; no second copy in the worker).
6. The worker answers with dimensions only. The host re-validates the answer against its plan, copies the pixels out, and disposes (and on Linux deletes) the buffer.
Both round trips run under one hold of the worker gate, so the document cannot be closed or the worker replaced between them. A stale handle or a worker that is not running gives `UnknownDocument` without starting a process.

## Validation rules (`RenderLimits`, `PdfBitmap`, `SharedBitmapBuffer`)
- Page size must be finite and in (0, 1,000,000] points; scale in [0.01, 64]; quarter turns normalised to 0-3 (negatives wrap).
- Output at most 64,000,000 pixels, 32,767 per side, and at most the byte limit (`WorkerLimits.RenderReserveBytes`, capped at 256 MiB). The multiplication is done in floating point first, then in `long`, so nothing overflows.
- Stride must equal width x 4 exactly (rows are never padded); `stride x height` must fit both the byte limit and the buffer. `PdfBitmap` cannot be constructed from an inconsistent description.
- Shared-memory names are matched against `^pocketpdf-[0-9a-f]{32}$` before use, so a name taken from a message can never be a path; the Linux file is created with mode 0600, never reused (`CreateNew`), and opened only at its exact size.
- Pixels never use the pipe: no message field can hold bytes, and the 64 KiB frame limit is unchanged (tested).
- Memory: the shared view is mapped inside the worker, so it counts against the job's process limit. `WorkerLimits.RenderReserveBytes` (default 256 MiB, one bitmap at the pixel limit) is already part of the validated worst case; test R20 asserts the default budget still holds it. The host holds one managed copy of the bitmap while the caller uses it.

## Files changed
**New:** `src/PocketPDF.Core/Pdf/SharedBitmapBuffer.cs`, `tests/PocketPDF.Tests/RenderTests.cs`, this report.
**Modified:** `Core/Pdf/{IPdfDocumentService,WorkerProtocol,PdfErrorCode,RenderLimits}.cs` (new ops `pagesize`/`render`, request/response fields, error codes `InvalidPage`, `RenderTooLarge`, `SharedMemoryFailed`, `RenderFailed`, `PdfPageSize`, `PdfBitmap`, `IPdfEngine.GetPageSize/RenderInto`); `Pdf.Pdfium/{PdfiumNative,PdfiumEngine}.cs` (eight added imports and required exports); `Worker/WorkerHost.cs`; `Application/PdfWorkerClient.cs` (`GetPageSizeAsync`, `RenderPageAsync`); `tests/PocketPDF.Worker.IntegrationTests/NativeTests.cs` (N20-N28); `tests/PocketPDF.Tests/WorkerTests.cs` (see next); docs listed at the end.

## Two existing security guard tests were changed, deliberately
- **W32** pinned the PDFium imports to exactly the six Stage 1 functions. It now pins exactly 14: the six plus `FPDF_LoadPage`, `FPDF_ClosePage`, `FPDF_GetPageWidthF`, `FPDF_GetPageHeightF`, `FPDFBitmap_CreateEx`, `FPDFBitmap_FillRect`, `FPDFBitmap_Destroy`, `FPDF_RenderPageBitmap` (the render functions the Phase 2A spike exercised). It stays an exact list, and the ban list (form, action, annotation-editing, JavaScript and XFA APIs, `Isolate =`, `Platform =`) is unchanged and still enforced.
- **W33** pinned the non-test protocol operations to `close,init,open,ping,shutdown`. It now also lists `pagesize` and `render`. Its other checks are unchanged: no string field in a response, no process launch from the host.
No test was removed or loosened beyond this explicit list. Older reports that say "six functions" or "nothing renders" describe Stage 1 and are superseded by this one for those points.

## Security limitations (unchanged in kind, restated)
- The worker is crash isolation plus a Job Object resource limit. **It is not an OS sandbox.** Files, network, registry and handles are not restricted for it.
- Rendering parses hostile-capable content with PDFium inside the worker. A memory-safety bug (the class of CVE-2026-130976) can still occur there; the worker limits its blast radius, it does not prevent it. The CVE stays INCONCLUSIVE, so this binary is for **trusted local fixtures only** and must not be distributed.
- Annotation appearance streams are drawn (`FPDF_ANNOT`), but there is no form environment, no JavaScript platform and no action or link callback; N26 renders the `actions.pdf` fixture and the worker stays alive with generation unchanged. This is not proof that no hostile PDF can do harm.
- Shared memory is a same-user mechanism with an unguessable name, not a security boundary. On Windows the section uses default security, not a hardened ACL: **NOT VERIFIED**.
- A render in progress cannot be interrupted inside PDFium (same rule as Open): the caller's cancellation waits `CancelGrace`, then the worker is killed and its documents are lost (N27 exercises a cancellation but is non-deterministic about which path it takes; both leave no buffer and a usable client).
- A worker that answers with a description different from the plan is treated as a protocol violation and killed. That host-side branch is validated by `RenderLimits.ValidateBitmap` tests (R04) but is **not exercised end to end**, because there is no test hook that makes a real worker lie. Adding one was out of scope.
- Timing and memory were not measured. Numbers in the tests (for example about 30 megapixels in N24, about 1 s on this Linux machine) are test evidence, not performance baselines.

## Tests: executed (Linux) versus not verified (Windows)
| Suite | Result |
|---|---|
| `PocketPDF.Tests` (main) | 192 total, 192 passed, 0 failed, 0 skipped. New: R01-R20 (plans, bitmap validation, shared buffer incl. names, sizes, duplicates, cleanup; protocol round trip with no pixel field; required exports; the worker host with a fake engine for success, mismatch, bad name, limits, missing or short buffer and engine errors; client stale handle, bad page, disposed client; budget) |
| `PocketPDF.Worker.IntegrationTests` (Linux, real PDFium) | 28 total, 28 passed. New: N20 size and content, N21 scale/rotation/determinism, N22 all pages and bad pages without restart, N23 oversized scales refused with no buffer created, N24 ~30 MPx via shared memory, N25 closed/unknown/stale documents, N26 every trusted fixture incl. actions and encrypted, N27 cancellation, N28 accounting. Source PDFs are hash-checked unchanged after each test (existing mechanism) |
| Windows-only worker tests (19) | NOT RUN |
| Windows main / native / S2, `verify-windows.ps1`, self-test, package, WPF compile | NOT VERIFIED |
| Not executed here | N27's exact cancellation path is not forced. One mutation was run: removing the worker's plan-match check makes R13 fail (`test-results/phase2c/mutation-no-plan-match.txt`); source restored, suite back to 192/192 |

## Next steps (not started, need approval)
Windows verification of this step (`build\verify-windows.ps1`, native suite with the pinned DLL, the 19 Windows-only tests), then the viewer UI as a separate approved step.
