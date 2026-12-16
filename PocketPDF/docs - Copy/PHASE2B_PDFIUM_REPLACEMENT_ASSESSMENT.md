# PDFium replacement assessment (2026-12-04)

Nothing was replaced. The pinned binary (`pdfium.dll` SHA-256 `42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29`) remains the only permitted one.

## Recommendation: **Option C, keep the current binary blocked for controlled development only. Pursue Option B as the route to release.**
No option could be verified in this session, so none is made the default.

## Can the current binary be retained?
For development and trusted test PDFs only, yes (existing rule, unchanged). For any distribution, no: the CVE is INCONCLUSIVE, the source revision is unknown, and the DLL is Authenticode `NotSigned` (RECORDED from your Windows run).

## Option A: a verified newer upstream binary: **not available**
| Candidate | Finding |
|---|---|
| Newer pypdfium2 | None: PyPI's newest is 5.15.2 (uploaded 2026-11-09), the pinned one. |
| bblanchon/pdfium-binaries | Tags exist for newer branches (`chromium/8152` 2026-11-09, `8165` 2026-11-16, `8179` and `8193` 2026-11-22) (VERIFIED from its git history). But its build also syncs the branch by name (`origin/<branch>`, no commit recorded), its `build.yml` and `build-one.yml` show no build-provenance attestation (other workflows not checked), and release assets and notes need the GitHub API or release pages that are not reachable here. A higher number is not evidence of the fix. |
| Verify fix by ancestry for any candidate | Impossible for the same reason as for the current binary: no fixing commit, no reachable PDFium history. |
| Licensing and configuration | PDFium's license text is BSD-style (`pdfium.txt`), with Apache-2.0 for some build components; pdfium-binaries is MIT (notices already in `third-party/pdfium-159.0.8149/`); a different build would need its own notices review. Non-V8 variants are the default offering of both sources. Not assessed further. |
Conclusion: **no verified replacement exists.**

## Option B: controlled rebuild: **feasible later, not possible in this session**
Needs access that this session lacks: `pdfium.googlesource.com` and `chromium.googlesource.com` (depot_tools, DEPS dependencies) answer HTTP 403, and the reachable GitHub mirror ends in 2025.
Procedure that would satisfy the requirements (for a Windows runner or your own machine):
1. Choose an immutable PDFium commit after the fix is confirmed in public records (Chromium bug 574302978 or the PDFium history), and verify the ancestry with `git merge-base --is-ancestor`.
2. `gclient sync -r pdfium@<that 40-hex commit>` (a commit, not a branch), recording `gclient revinfo` for every dependency into a provenance manifest.
3. Record compiler, linker, Windows SDK and depot_tools revisions; GN args with `pdf_enable_v8=false`, `pdf_enable_xfa=false`, `is_component_build=false`, release flags.
4. Build with `/Brepro` for a reproducible check (build twice and compare SHA-256) or document why not.
5. Emit SHA-256 of the DLL, the manifest and the license set; sign the DLL with a project certificate if one exists (this signs our build, not upstream's).
6. Update `third-party/pdfium-pin.json` and `docs/PDFIUM_PROVENANCE.md` first, then run the full Windows validation.
Compatibility: the worker binds six stable C API functions (`FPDF_InitLibraryWithConfig`, `FPDF_DestroyLibrary`, `FPDF_LoadMemDocument64`, `FPDF_CloseDocument`, `FPDF_GetLastError`, `FPDF_GetPageCount`); a rebuild with the same flags is expected to be compatible (INFERRED). Risk: changed memory use against the unmeasured 2.0 overhead factor, new PDFium behaviour in S2 matrix results, and the hash/job tests are unaffected.

## Regression plan if the binary ever changes (as required, not executed now)
Verify SHA-256, PDFium probe, S2 on Windows, worker integration tests, full Windows Stage 1 validation, Linux regression, compare against 162 / 38 / 70 / 68+2 baselines.

## Evidence limits
Windows validation figures (162/162, 38/38, 70/70) are RECORDED from your message; the logs were not supplied and no Windows test was run here.
