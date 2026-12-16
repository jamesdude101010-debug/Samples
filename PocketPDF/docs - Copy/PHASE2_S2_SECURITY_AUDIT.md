# Phase 2A: S2 security audit (2026-12-02)

## 1. Executive verdict
**CONDITIONAL PASS** for the JavaScript, V8 and provenance questions. **Not a SECURITY PASS**, because one high-severity PDFium advisory (CVE-2026-130976) is unconfirmed as fixed in the evaluated build.

| Question | Answer | Basis |
|---|---|---|
| Does the binary contain V8? | **ABSENT** | Section 4 |
| Can PDF JavaScript execute in it? | **No.** The binary contains PDFium's no-V8 stub, which returns an error and runs nothing | Sections 4 and 5 |
| Is it disabled by a setting? | **No.** It is absent at compile time. PDFium has no public runtime switch to turn JavaScript on or off | Section 5 |
| Was the earlier JavaScript test proof? | **No**, only supporting evidence | Section 3 |
| Safe to keep for Phase 2B development? | Yes, with the conditions in section 9 | |
| Safe to ship? | **Not yet**: CVE question, notices, manifest | `docs/PDFIUM_PROVENANCE.md` |

Everything here concerns exactly two files (SHA-256 in section 2). Results for any other build must be re-established with the same tools. Nothing was run on Windows in this audit; Windows conclusions rest on static analysis of the DLL and on your earlier report of a passing functional run, which I have not seen.

**Follow-up:** the CVE-2026-130976 question was investigated separately in `PHASE2_S2_CVE_AUDIT.md` (verdict INCONCLUSIVE). The "High" rating used below is the NVD/GitHub CVSS rating; Chromium itself rates it Medium.

## 2. Scope and binaries
Investigated only the five questions asked. No binary, hash, worker design or product code was changed.
| File | Size | SHA-256 |
|---|---|---|
| Windows `pdfium.dll` (static analysis only) | 7,835,648 | `42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29` |
| Linux `libpdfium.so` (executed) | 8,271,176 | `c76dc0f7839644bfa7c3e3107a6068df714e339c861bb7d4519907b821d427f9` |
The ZIP contains no binary; the paths exist after running the Windows script (`artifacts\s2\pdfium.dll`).

## 3. What the earlier JavaScript test proved
Source: `tools/s2-spike/S2Spike/JavaScriptProbe.cs`, fixture `javascript.pdf`.
- It opened a document with a document script, an open action and a page action; created a form environment **with** a JavaScript platform whose only useful callback was `app_alert`; triggered three entry points; counted `app_alert` calls: 0.
- It **did** show: the fixture contains scripts (PDFium reported at least one document-level action) and the calls did not crash.
- It did **not** show that scripts cannot run. Zero alerts is what you would also see if the script ran but never called `app.alert`, if a trigger never reached PDFium, or if the engine rejected the script. It had no marker that scripts could change, no check that triggers were delivered, no mention of field, mouse or keyboard events, and no inspection of the binary. Its "no V8 positive control" caveat stands.
These cases were not treated as proof, as you instructed. The test is kept unchanged.

## 4. Binary analysis (V8 status: ABSENT)
Tool: `tools/s2-security/inspect_binary.py`; output in `test-results/s2-security/`.
| Evidence | Windows DLL | Linux .so |
|---|---|---|
| V8 string markers (`v8::`, snapshot_blob, TurboFan, Maglev, Ignition, "SyntaxError: ", `--max-old-space-size`, ASCII and UTF-16) | all 0 | all 0 |
| **Positive control**: same scan on `node` (contains V8) | `v8::` 847, Maglev 1621, TurboFan 70, Ignition 30, snapshot_blob 9 | same |
| V8-only exports `FPDF_GetRecommendedV8Flags`, `FPDF_GetArrayBufferAllocatorSharedInstance` (public/fpdfview.h, only under `PDF_ENABLE_V8`) | absent | absent |
| Dependencies | KERNEL32, ADVAPI32, GDI32, USER32 | libc, libm, libpthread, libgcc_s |
| Imports for networking, process creation | none (it imports CreateFile, WriteFile, DeleteFile, LoadLibrary and GetProcAddress, the usual file and loader calls; no socket, WinHTTP, CreateProcess or ShellExecute) | none (no socket, fork, exec, system, popen) |
| Symbols (Linux has the full table, 14,377 lines) | stripped | script classes: only `CJS_RuntimeStub`, `CJS_EventContextStub`; **0** `v8::`, `FXJS_`, `cppgc::` symbols |
| `IJS_Runtime::Create` | see next row | disassembled: allocates 0x18 bytes and constructs `CJS_RuntimeStub`; no branch to any other runtime |
| Stub engine in the Windows DLL | Found by its message "JavaScript support not present": a function that builds that error and returns it (`RunScript`); the vtable holding it belongs to a class whose slot 5 (`ExecuteScript`) only zeroes its result; its constructor-and-allocator caller (0x1801b12c0) matches `IJS_Runtime::Create`. Names are inferred from structure because the DLL has no symbols | `CJS_RuntimeStub::ExecuteScript` zeroes the result and returns; `CJS_EventContextStub::RunScript` returns the error |
Reading: both binaries use PDFium's no-V8 runtime. The source says the same (`IJS_Runtime::Create` builds `CJS_Runtime` only under `PDF_ENABLE_V8`, otherwise the stub), and the pypdfium2 build config at the certified commit sets `pdf_enable_v8=False`. Limitations: the Windows conclusion relies on pattern matching in stripped code; PDFium source was read from a GitHub mirror at revision a8432342 (older than 8149) because the exact revision was unreachable, so the source argument is corroboration, not proof for 8149. The binary evidence is what decides. Other JavaScript engines: none found; the dependency list and imports show no scripting library. Confidence: high for ABSENT.

## 5. Can JavaScript run? Runtime findings
Mechanism, from source and binary: every script path ends in `CPDFSDK_FormFillEnvironment::RunScript` → `IJS_Runtime::ScopedEventContext` → the stub's `RunScript`, which returns an error without running anything (the source has a TODO that this error is not even reported). Actions that need no script (named actions, URI, submit, reset, go-to) are handled by PDFium separately and are handed to the **host** through callbacks.

Test: `tools/s2-spike/S2Spike/JavaScriptMatrix.cs`, fixture `javascript-triggers.pdf` (generator `make_js_matrix_fixture.py`, deterministic, SHA-256 abca6478…bb1e). It has 20 harmless scripts; each only sets its own text field `m_<name>` to `EXECUTED` (initial `UNCHANGED`). Its script syntax was checked separately with a mock in Node (20 of 20 markers change under a mock, so a real engine would change them). Triggers: document JavaScript name tree, document open action, document actions WC/WS/DS/WP/DP, page open and close, field mouse enter/exit/down/up, focus, blur, keystroke, validate, format, calculate and a push-button action. Controls: typed characters reach the field (`probe='ab'`), and each trigger's script has a following harmless named action that PDFium reports to the host, which shows the trigger reached the script-carrying action. Environments: **A** no form environment (the recommended product setup), **B** form environment with no JavaScript platform, **C** hostile: form environment with a platform.
Result on Linux, all three environments: **0 of 20 markers changed**; controls passed; delivery observed for 17 of the 20 triggers. For `Names`, `F` and `C` (document name tree, format, calculate) no delivery signal exists, so for those the test shows only that the marker stayed unchanged, not that the trigger fired. They run through the same stub call.
In environment C a platform was given; no script-only callback (alert, beep, response, mail, print, goto-page, browse) fired. The two platform callbacks that did fire (`Doc_submitForm` once, `Doc_getFilePath` once) came from the **non-script** submit-form action, because a platform was installed. That shows the real risk: with a platform installed, a PDF's non-script submit action calls the host; with none installed it has no route (environment B). Whether the callback performs any I/O depends on the host, and ours does nothing.

Proven for the Linux build by behaviour, and for both builds by code structure: scripts cannot execute. Not proven by behaviour: the Windows DLL (not executed; the new test is in the Windows run script). The test has no positive control in a real JavaScript engine (none is available here), so the marker result alone would be equally consistent with "never delivered"; that is why the delivery signals and the binary analysis carry the conclusion.

PDFium API: there is no public function to disable JavaScript at run time. Absence is controlled only by the build and by whether the host installs a JavaScript platform. The binary also exposes read-only functions that return script text (`FPDFDoc_GetJavaScriptAction*`); reading text is not executing it.

## 6. Runtime configuration to use
The spike initialises PDFium with `FPDF_InitLibraryWithConfig` version 2, no isolate (no V8), no extra font paths. For the product: **do not create a form environment at all** unless a feature needs it, and never install a JavaScript platform (`m_pJsPlatform` stays null). Rendering with annotations (`FPDF_ANNOT`) needs no form environment, and environment A shows that rendering, text extraction and field values load without one.

## 7. Security limitations
- The stub is a safety property of a build, not a switch; a different binary must be re-audited.
- Scripts being absent does not remove other risks: memory-safety bugs in parsing (see CVE below), decompression bombs, hangs. The worker process limits damage; it is **not a sandbox**.
- Non-script actions (URI, submit, launch-like) remain host callbacks. The host must keep them unimplemented or refuse them. A viewer that opens `https://` links on click needs an explicit user action and a visible target.
- The DLL is unsigned and loads from our folder; the loader must use an explicit absolute path (the spike does).
- Not tested: Windows behaviour of the new matrix; fuzzing; resource exhaustion in PDFium itself.

## 8. Licensing and provenance
Full record: `docs/PDFIUM_PROVENANCE.md`. Summary: wheel and DLL hashes verified; the publish attestation is now **cryptographically verified** for both wheels (identity pinned, negative control rejected); redistribution is permitted by the shipped licence texts if notices and the FreeType and IJG credits are included (FreeType ships under the FTL only, correcting my earlier statement about electing it). UNVERIFIED: the PDFium commit inside the binary, a from-source reproduction, and whether every listed third-party component is linked.

## 9. Recommended production configuration and options
| Option | Evidence | Trade-off |
|---|---|---|
| Keep this non-V8 build; no form environment; no JS platform; re-audit each update (**recommended**) | This audit | Needs a CVE decision, notices and a hash manifest before release |
| Another verified non-V8 build (bblanchon, newer pypdfium2) | Its build defaults V8 off; I could not download it here | Same audit steps; may carry newer security fixes. Preferred if it has them and passes the tools |
| Rebuild from source | pypdfium2 build scripts are available | Heavy toolchain, long builds, ongoing maintenance; reproducibility unproven |
| Neutralise scripts in the file | Not needed: no engine exists | Would also change the user's file or require parsing it; reject |
This is a recommendation; you decide.
Required before release: (1) CVE-2026-130976 resolved or newer build; (2) pin the hash and fail on mismatch; (3) ship notices; (4) run `run-s2-windows.ps1` on Windows and keep the results; (5) keep the host free of PDFium (already tested), and keep the worker's callbacks inert.

## 10. Outstanding risks
| Risk | Rating |
|---|---|
| CVE-2026-130976 not confirmed fixed (use-after-free, High) | **High until resolved** |
| Windows behavioural result of the matrix not yet obtained | Medium |
| Three triggers lack a delivery signal | Low |
| Windows stub identification is structural | Low |
| Unsigned DLL; build not reproduced | Low to medium |
| Third-party component list not derived from the binary | Low |

## 11. Evidence table
| Item | File |
|---|---|
| Binary inspection, both files, with positive control | `test-results/s2-security/inspect-windows-dll.txt`, `inspect-linux-so.txt` |
| Attestation verification | `test-results/s2-security/attestation.txt` |
| Full Linux run (68 passed, 0 failed, 2 Windows-only skips; includes the matrix) | `test-results/s2-linux/s2-run.txt` |
| Test source | `tools/s2-spike/S2Spike/JavaScriptMatrix.cs`, `JavaScriptProbe.cs` |
| Fixtures | `tools/s2-spike/fixtures/javascript.pdf`, `javascript-triggers.pdf` |

## 12. Commands
From the project root (Linux; `<lib>` is the extracted Linux library, not shipped):
    dotnet build tools/s2-spike/S2Spike -c Release
    tools/s2-spike/S2Spike/bin/Release/net10.0/S2Spike run <lib> tests/fixtures/pdf tools/s2-spike/fixtures <outDir>
    python3 -I tools/s2-security/inspect_binary.py <pdfium.dll|libpdfium.so> --v8-control <binary containing V8, e.g. node>
    python3 -m venv v && v/bin/pip install pypi-attestations==0.0.32
    v/bin/python -I tools/s2-security/verify_attestation.py <wheel> <wheel>.provenance.json
    node tools/s2-security/check_fixture_scripts.js tools/s2-spike/fixtures/javascript-triggers.pdf
The provenance JSON comes from PyPI's integrity endpoint for the file (developer-time network use only). Windows: `powershell -ExecutionPolicy Bypass -File tools\s2-spike\run-s2-windows.ps1` (needs binutils and Python only for the Linux-side inspection script, not for the run).

## 13. Final gate decision
**CONDITIONAL PASS.** JavaScript execution is not possible in either evaluated binary (no engine; stub confirmed by code and, on Linux, by behaviour), V8 is absent, and provenance is cryptographically anchored to the publishing workflow. It cannot be SECURITY PASS while CVE-2026-130976 is unresolved, the Windows run of the new test is outstanding, and notices are unshipped. Phase 2B is **not started**; it still needs your approval.

## Addendum 2026-12-03
The PDFium load path now requires a validated SHA-256 and verifies it before loading, and the worker refuses to load or open anything unless its job limits are verified. Findings of this audit are otherwise unchanged. See PHASE2B_STAGE1_SECURITY_REVIEW.md.
