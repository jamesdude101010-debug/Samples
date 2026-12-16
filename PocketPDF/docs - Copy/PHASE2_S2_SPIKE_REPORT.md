# Phase 2A: S2 PDFium spike report (2026-12-01)

**Status: NEEDS APPROVAL.** Security follow-up (2026-12-02): V8 ABSENT, JavaScript cannot execute in the evaluated binaries, attestation signature verified; verdict CONDITIONAL PASS. See PHASE2_S2_SECURITY_AUDIT.md and PDFIUM_PROVENANCE.md, which supersede sections 3, 4 and the provenance and JavaScript rows of section 12 below where they differ. The spike passes on Linux. It has **not** been run on Windows, so DLL loading, the pipe access list, named shared memory, the job-object limit and Windows timings are unverified. No viewer or product code was written. The application does not contain or load PDFium.

## 1. Candidate bindings
| Candidate | Version / licence | Tested | Assessment |
|---|---|---|---|
| Own `LibraryImport` P/Invoke | none; project code | Yes: 51 `LibraryImport` declarations (corrected 2026-12-02; this table said 40, which was wrong: `tools/s2-spike/S2Spike/Native.cs` declares 51; the production adapter in `PocketPDF.Pdf.Pdfium` imports 6) | No package or transitive dependency; we own signatures and correctness |
| PDFiumCore | 157.0.8100 listed, 2026-10-15; Apache-2.0; depends on bblanchon.PDFium.* >= 157.0.8100 | No (nuget.org blocked) | Broad generated API. Its binary version would need the security check in section 6 |
| PDFtoImage | 5.4.0 seen in a search result; licence and dependencies not verified | No | Higher-level rendering wrapper; text, outline and forms coverage not verified |

**Recommendation: hand-written bindings** in `PocketPDF.Pdf.Pdfium`. Reasons: small API surface, no extra supply chain, native version chosen independently of a wrapper, tested here. Risk: a wrong signature corrupts memory. C `unsigned long` is 32-bit on Windows and 64-bit on Linux, so the spike uses `CULong`; this is only proven for Linux until the Windows run. Every imported function is both found in the library and referenced by the spike code; that does not prove every argument path.

## 2. Native binary
| Item | Value |
|---|---|
| Source | PyPI `pypdfium2` **5.15.2** (uploaded 2026-11-09, not yanked); only the PDFium library inside is used |
| Why not bblanchon/pdfium-binaries | Its release downloads were refused in this workspace. Its build scripts (commit 02feff9f) were read, and they default `ENABLE_V8` to false |
| Origin recorded in wheel | PDFium 159.0.8149, "sourcebuild-toolchained" (built by the pypdfium2 team), flags [] |
| Windows wheel SHA-256 | 74d1bace34fb01c660d0b64344d5a4b7d276942b7c6623c88ab59ea21c5acfbd |
| **Windows pdfium.dll** SHA-256 (7,835,648 B) | **42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29** |
| Linux wheel SHA-256 | dc31aea5b0fb9fefc9b537a65f4113980b2c40798445736a7e6565bc85161e37 |
| Linux libpdfium.so SHA-256 (8,271,176 B), used for all runs | c76dc0f7839644bfa7c3e3107a6068df714e339c861bb7d4519907b821d427f9 |
| URL (Windows) | https://files.pythonhosted.org/packages/fe/7f/8aa446529fa14523e5c18f89e823afc95526689f76a75efe68a82a10d850/pypdfium2-5.15.2-py3-none-win_amd64.whl |
| Provenance | Wheel hashes match the PyPI index. A PyPI publish attestation names GitHub `pypdfium2-team/pypdfium2`, workflow `main.yaml`, environment `release`, and its subject digest matches. Signature **verified** on 2026-12-02 (audit) |
| Signing | The DLL has **no Authenticode signature** |
| Rebuilt by us | No |

The Linux and Windows libraries are separate builds of one version. Linux results do not prove the Windows DLL works.

Static inspection of the Windows DLL (parsed, not executed): x64; ASLR, high-entropy ASLR, DEP and CFG flags set; imports only KERNEL32, ADVAPI32, GDI32, USER32; no delay loads; 471 exports, all `FPDF*`, `FORM_*`, `FSDK_*` or `EPDF*`; all checked required entry points present. Linux `ldd`: libc, libm, libpthread, libgcc_s only.

**DLL loading:** the spike calls `NativeLibrary.Load` with an explicit absolute path and a DLL import resolver, so it never searches PATH. No loading issue on Linux. **Windows loading: not run.**

## 3. V8 and PDF JavaScript
| Evidence | Result | Strength |
|---|---|---|
| Build configuration at pypdfium2 tag 5.15.2 (commit a618c900), `setupsrc/build_toolchained.py` | `pdf_enable_v8=False`, `pdf_enable_xfa=False` | Source says what should have been built |
| Wheel metadata | flags [] (no V8, no XFA) | Publisher's claim |
| Markers in both Windows DLLs inspected (5.14.0 and 5.15.2): `v8::`, `snapshot_blob`, `Maglev`, `TurboFan`, `Ignition`, `SyntaxError: `, `Uncaught `, `CJS_Runtime`, `app.alert` | 0 hits. "Isolate" hits are Unicode bidi and transparency terms; "XFA" hits are widget and export names | Strong indication. No V8 build was available to prove the markers would appear in one |
| Exports | JavaScript-named functions only read scripts or actions; XFA exports exist as API entry points | Consistent with non-V8 |
| Size | 7.8 MB | Weak indication only |
| Behaviour (Linux library), original test, supporting only | `javascript.pdf` has a document script, an open action and a page action. With a form environment and a JavaScript platform installed, and all three triggered: **0 `app.alert` calls** | **No V8 positive control**, so a mis-wired callback would also give 0. The struct offset was checked against pypdfium2's generated bindings |

Assessment (updated): V8 is ABSENT (marker scan with a positive control, V8-only exports absent, no V8 symbols, stub runtime disassembled) and JavaScript cannot execute; the 0-callback test above is supporting evidence only. The new 20-trigger marker test (JavaScriptMatrix) passes: 0 of 20 markers changed. The product must in addition never create a form environment with a JavaScript platform (the spike does so only to test), and should fail its build if the pinned hash changes.

`FPDFDoc_GetJavaScriptAction*` can still return script text. The app does not need it.

## 4. Licence assessment (engineering view, not legal advice)
PDFium is under a BSD-style licence (its LICENSE also covers Apache-2.0 parts; see the copied text). Bundled components, with texts copied to `third-party/pdfium-159.0.8149/`: abseil, AGG 2.3, brotli, dragonbox, fast_float, FreeType, HarfBuzz, highway, ICU, lcms, libjpeg-turbo, OpenJPEG, libpng, libtiff, libyuv, llvm-libc, simdutf, zlib. The list is the wheel's `BUILD_LICENSES` for non-Android, non-musl, non-V8 builds; it was not derived independently from the binary.

- No AGPL, GPL or commercial terms found among those files. The only GPL text in the wheel belongs to the musl build, which we do not use.
- **FreeType:** the wheel ships only the FreeType License (FTL) text, no GPL alternative, so nothing needs electing. It requires a credit in the product documentation.
- **libjpeg-turbo (IJG):** documentation must state "this software is based in part on the work of the Independent JPEG Group".
- pypdfium2's own Python code (BSD-3-Clause / Apache-2.0) is not used or shipped.

## 5. Dependencies added
No NuGet package. Nothing added to the application. The spike needs the native library at run time, which is **not** included in the source ZIP.

## 6. Known vulnerabilities
| Advisory | Finding |
|---|---|
| CVE-2026-110155, PDFium heap overflow (High) | Reported fixed in chromium/8100. **pypdfium2 5.14.0 (PDFium 8076), including the copy preinstalled in this workspace, is affected: rejected.** Source: https://github.com/pypa/advisory-database/issues/401 (a proposed entry, not a published one) |
| CVE-2026-130976, PDFium use-after-free (High) | Reported fixed in Chrome 158.0.8127.36, published 2026-11-17, after the 5.15.2 upload. 8149 has a higher branch number, but **I could not confirm that it contains the fix**. Source: https://fixlane.poparecon.com/incidents/3767 |
| Package databases | PyPI lists no advisory for 5.15.2; that covers the package, not necessarily PDFium. OSV and pdfium.googlesource.com were unreachable |

This is not a complete vulnerability review. **Before any binary ships:** take the newest reviewed non-V8 build at that time (a bblanchon release with its GitHub attestation verified, or a newer pypdfium2), confirm these and later fixes against PDFium's history, pin the hash, and repeat this check before every release. The app has no auto-update.

## 7. Test results (Linux, no network)
Raw output: `test-results/s2-linux/s2-run.txt`. Run inside a network namespace with only a loopback interface that showed zero traffic.

**68 checks passed, 0 failed, 2 skipped** (pipe access list; job object) after the security audit added 17 checks: engine 35, JavaScript 3, JavaScript matrix 17, host/worker 13 (including three child-run results). Existing application tests: 75/75 passed. Spike Release build: 0 warnings, 0 errors, warnings as errors.

| Requested item | Result |
|---|---|
| Open | All existing one-page, multi-page, text, image and large fixtures; 500-page fixture |
| Render one / many pages | Yes; 25 distinct pages; all 500 pages |
| Visual check | Six renders viewed. Eight compared with Poppler after a 2 px blur: mean difference 0.04 to 4.75 of 255, no pixel differing by more than 48. A4 width is 595 px here and 596 px in Poppler (rounding) |
| Page sizes | A4, 600x200, 14400x14400 |
| Rotation | /Rotate 0/90/180/270 and temporary view rotation, checked by a red marker's corner |
| Text | Extraction, character boxes, native find (case, whole word, partial) with rectangles |
| Image-only, scanned | 0 characters; renders |
| Unicode | Metadata and two-level outline including accented and Japanese text. **Not tested:** RTL or CJK page text, embedded-font fixtures |
| Passwords | None and wrong give error 4; correct opens |
| Damaged | Corrupt header, renamed image, truncated and empty are rejected (code 3). 200 mutated inputs: no crash (smoke test, not fuzzing) |
| Source files | SHA-256 unchanged for all 14 fixtures (also checked outside the program) |
| Offline | Run completed without network; the Linux library imports no socket functions; the Windows DLL imports no networking DLL (static) |

**Failed tests:** none in the recorded runs.

## 8. Ownership, threading, memory
| Resource | Rule |
|---|---|
| File bytes for `FPDF_LoadMemDocument64` | Native copy owned by the document; freed **after** `FPDF_CloseDocument` |
| Page, text page, search handle, bitmap, form | Closed in `finally`, before the document |
| Bitmap pixels | Caller-owned buffer via `FPDFBitmap_CreateEx`; `FPDFBitmap_Destroy` does not free it |
| Outline | Handles belong to the document; walk capped (10,000 items, depth 32, cycle set) |
| Oversized pages | Refused before allocation above 64 million pixels or 32,767 px per side |

Observed: working set after 200/400/600 open-render-close cycles 69/70/67 MB; 500 pages at 96 DPI one at a time, sampled peak 87 MB; wrapper document and page counters returned to zero (these count our wrapper objects, not PDFium internals). No native leak tool was run.

**Thread safety:** PDFium is not thread-safe (https://pypdfium2.readthedocs.io/en/stable/python_api.html#incompatibility-with-threading). The spike worker handles one request at a time on one thread. Concurrency was deliberately not tested.

**2B change needed:** loading reads the whole file into a managed array and then a native copy. Use `FPDF_LoadCustomDocument` with a read-only stream (not tested here).

**Limits not covered:** decompression size, parse time and recursion inside PDFium are not bounded by the spike except through the request timeout and, on Windows, the job memory limit.

## 9. Performance (measured, Linux)
Environment: Ubuntu 24.04.5 virtual machine, kernel 6.18, Intel Xeon 2.10 GHz, 2 logical CPUs, 7.8 GiB RAM, .NET 10.0.15, Release. **Not the reference PC and not Windows.** Small synthetic fixtures; real scanned, vector-heavy or font-heavy files may be much slower. Warm in-process medians of 7 runs:

| Fixture | Open+close | Render p1 96 DPI | Render p1 192 DPI | Text p1 |
|---|---|---|---|---|
| one-page | 0.01 ms | 0.72 | 5.15 | 0.01 |
| text | 0.01 | 2.15 | 9.51 | 0.74 |
| images | 0.01 | 1.54 | 4.78 | 0.01 |
| large (7 MB, images) | 0.54 | 5.88 | 14.02 | 0.01 |
| 500-page text | 0.20 | 3.60 | 8.77 | 1.06 |

Open excludes reading the file from disk. Text of all 500 pages: 475 ms (3 runs). Render of all 500 pages at 96 DPI: 1.8 s.

| Worker path | Median |
|---|---|
| New process -> open 500-page file -> page 1 at 96 DPI in shared memory (5 runs, warm OS cache) | 120 ms (114 to 173) |
| Pipe ping (25) | 0.08 ms (0.17 to 0.19 ms in other runs) |
| Render 96 DPI including IPC (25) | 3.26 ms |
| Render 192 DPI including IPC (25) | 9.04 ms |

This suggests room under the 2 s first-page target, but excludes the UI. The 100 ms UI target and the 256 MB cache were not measured.

## 10. Worker, IPC and shared memory
| Item | Linux result | Windows |
|---|---|---|
| Child process hosts PDFium; host never loads it (module check with positive control on the worker) | Pass | Not run |
| Named pipe, `CurrentUserOnly`, length-prefixed JSON (4 MB cap), request IDs | Pass (a Unix socket underneath) | Not run |
| Pipe access list | n/a | Code present, **never executed**. It reads the list; it does not try a second user |
| Shared memory, rendered straight into it | Pass using a user-only file in /dev/shm | Named map code **never executed** |
| Password over pipe, not command line | Pass | Not run |
| Damaged file leaves worker serving | Pass | Not run |
| Crash detected; replacement worker works | Pass (one restart; **restart limit not implemented**) | Not run |
| Timeout kills hung worker | 1.5 s timeout, 1.50 s | Not run |
| Job object memory limit (512 MB) | Skipped | Code present, **never executed** |

Verdict: the worker design is **feasible on Linux and expected, but unproven, on Windows**. It is crash isolation, **not a sandbox**. Not covered: cancelling a running render without killing the worker (`FPDF_RenderPageBitmap_Start` with a pause callback is the candidate, untested); a hung worker outliving a crashed host (a kill-on-close job object should cover it); sandbox restrictions (S3); peer identity beyond the current-user restriction.

## 11. Windows run (one command)
On your Windows PC, from the extracted project folder:

    powershell -ExecutionPolicy Bypass -File tools\s2-spike\run-s2-windows.ps1

It downloads the pinned wheel (or use `-WheelPath`), checks both hashes, extracts only the DLL, builds and runs the spike, and writes `artifacts\s2\results`. No Python. The script was parse-checked with PowerShell 7.4 on Linux; its Windows steps have **never run**, including under Windows PowerShell 5.1. Expected: no FAIL and no SKIP. Fixtures are included; `make_fixtures.py` is only for regeneration.

## 12. S2 gate
| Gate item | Linux | Windows |
|---|---|---|
| Binding tested | Yes | Open |
| Native binary verified | Hash and index match; static inspection; attestation signature not verified **[superseded 2026-12-02: the signature was verified, see section 2 and PHASE2_S2_SECURITY_AUDIT.md]** | DLL not executed |
| Non-V8 verified | Evidence in section 3 | Same static evidence for the DLL |
| No JavaScript execution | 0 callbacks, no positive control **[superseded 2026-12-02: the binary contains the PDFium no-V8 stub, so JavaScript cannot execute; see section 3]** | Windows run still open |
| Real PDF opened, rendered, text extracted | Yes | Open |
| Performance measured | Yes | Open |
| Licence checked | Yes, limits in section 4 | Same texts |
| Native ownership documented | Yes | |
| Worker approach recommended | Yes | Unproven |

**Decision: NEEDS APPROVAL. S2 is not a full PASS.** Recommended: run the Windows command first and send back the results.

## 13. Proposed Phase 2B integration plan (not started)
1. Choose the production binary and complete the section 6 check. Pin file name, size and SHA-256 in a manifest; the build fails on a mismatch; copy it only beside the worker, never into the UI's load path. Obtain it at development time; commit no unreviewed binary.
2. `PocketPDF.Pdf.Pdfium`: bindings, safe handles, document class using `FPDF_LoadCustomDocument`, limits. Never open a form environment with a JavaScript platform.
3. `PocketPDF.Worker`: executable with one PDFium dispatcher thread and a priority queue; the pipe reader runs separately so cancel messages arrive.
4. Core/Application: an engine-neutral document-session interface and worker client: request IDs, generation IDs, cancellation, timeouts, bounded restart (proposal: 3 in 5 minutes, then show an error), deterministic disposal.
5. Shared memory: fixed pool of buffers per worker with explicit ownership hand-back, so a buffer is never overwritten while the UI copies it; validate width, height and stride on the host.
6. Hardening: kill-on-close job object with a memory limit; redacted logging; no passwords or document text in logs.
7. Packaging: add notices to all three package types.
8. Tests: port spike checks into integration tests, add the missing fixtures (RTL, CJK text, embedded fonts, extreme images, no-outline variants), crash and timeout tests, source-hash checks, then the full section 22 gate on Windows.

Phase 2C (viewer) and later stay unstarted until their own approval.
