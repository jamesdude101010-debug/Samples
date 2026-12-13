# PDFium provenance record (2026-12-02)

Status: **the evaluated binary is documented and verified to the limits below. It is NOT approved for release.** The application contains no PDFium binary today. Anything marked UNVERIFIED must be resolved first.

## 1. Binary under evaluation
| Item | Windows x64 | Linux x64 (used for all executed tests) |
|---|---|---|
| File | `pdfium.dll`, 7,835,648 B | `libpdfium.so`, 8,271,176 B |
| SHA-256 | `42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29` | `c76dc0f7839644bfa7c3e3107a6068df714e339c861bb7d4519907b821d427f9` |
| Package | PyPI `pypdfium2` 5.15.2 `py3-none-win_amd64.whl` | same version, `manylinux_2_17_x86_64` wheel |
| Package SHA-256 | `74d1bace34fb01c660d0b64344d5a4b7d276942b7c6623c88ab59ea21c5acfbd` | `dc31aea5b0fb9fefc9b537a65f4113980b2c40798445736a7e6565bc85161e37` |
| PDFium version (wheel `version.json`) | 159.0.8149, origin `sourcebuild-toolchained`, flags [] | same |
| Source URL | https://files.pythonhosted.org/packages/fe/7f/8aa446529fa14523e5c18f89e823afc95526689f76a75efe68a82a10d850/pypdfium2-5.15.2-py3-none-win_amd64.whl | via PyPI index |
| Authenticode | **Unsigned** | n/a |

Path: in the project, the Windows DLL exists only after `tools\s2-spike\run-s2-windows.ps1` extracts it to `artifacts\s2\pdfium.dll`. It is not in any ZIP.

## 2. Verification performed
| Claim | Evidence | Result |
|---|---|---|
| Wheel is the file PyPI lists | SHA-256 equals the PyPI index digest (both wheels) | Verified |
| DLL belongs to that wheel | The wheel's own RECORD lists the DLL with SHA-256 `Qth_aJV9dFzpN337HY1jaR4ZCCp-wp_0IdInedMUKyk` (base64url) and size 7,835,648; recomputed value matches | Verified (the RECORD sits inside the wheel, so this alone proves consistency, not origin) |
| Wheel was published from the stated GitHub workflow | `tools/s2-security/verify_attestation.py` (pypi-attestations 0.0.32, sigstore 4.6.0, bundled trust root, offline): signature, certificate identity pinned to `pypdfium2-team/pypdfium2`, workflow `main.yaml`, environment `release`, and subject digest all verified for **both** wheels. A negative control with a different repository was rejected. Output: `test-results/s2-security/attestation.txt` | **Verified** (replaces the earlier "not verified") |
| Certified commit | Certificate names commit `03134b8716ca8791cefedb3ed7e3db12bbe865dd`, run https://github.com/pypdfium2-team/pypdfium2/actions/runs/42640517128, branch main. Tag 5.15.2 (`a618c900…`) differs from it only in `autorelease/*` and changelog files | Verified |
| Build settings | At that commit `setupsrc/build_toolchained.py` sets `pdf_enable_v8=False`, `pdf_enable_xfa=False`; its Windows patches touch only `BUILD.gn` (resources) and `toolchain/win/toolchain.gni`; no patch mentions fxjs or the JavaScript runtime | Verified from source; **that the CI run used exactly these inputs is not independently reproducible here** |
| Binary matches the claimed configuration | `docs/PHASE2_S2_SECURITY_AUDIT.md` sections 4 to 5 | Consistent with a non-V8 build |
| PDFium source revision inside the binary | Only "159.0.8149" from metadata. The underlying PDFium commit hash is **UNVERIFIED** (pdfium.googlesource.com was unreachable; the GitHub mirror stops at an older branch) |
| Reproducible rebuild | Not attempted: needs a Windows toolchain and network | **UNVERIFIED** |

What the attestation does and does not mean: it proves the wheel was uploaded by that GitHub workflow at that commit. It does not prove the PDFium it built is free of vulnerabilities, nor that the workflow is trustworthy beyond its public source.

## 3. Licences (engineering reading, not legal advice)
Texts: `third-party/pdfium-159.0.8149/`, copied from the wheel's `BUILD_LICENSES`. The wheel's licence set is generic across all its platforms, so it was **not derived from this binary's link map**; whether every listed component is actually linked is UNVERIFIED.
| Component | Licence | Obligation when redistributing in binary form |
|---|---|---|
| PDFium | BSD-3-style (Chromium Authors) | Reproduce notice and disclaimer |
| FreeType | **FreeType Project LICENSE (FTL) only** is what ships; no GPL text accompanies it, so no election is needed (this corrects an earlier statement) | Credit in documentation: "Portions of this software are copyright The FreeType Project (www.freetype.org). All rights reserved."; the licence must not be used to endorse |
| libjpeg-turbo | IJG + BSD-3 + zlib | Documentation must state "based in part on the work of the Independent JPEG Group" |
| ICU | Unicode licence | Reproduce notice |
| abseil, highway, OpenJPEG, libtiff, libpng, zlib, lcms, brotli, libyuv, HarfBuzz, AGG 2.3, simdutf, fast_float, dragonbox, llvm-libc | permissive (MIT, BSD, Apache-2.0, Boost, zlib or similar) | Reproduce notices; Apache-2.0 components also need the licence text |
No copyleft, commercial or revenue-restricted text was found among them. GPL text appears in the wheel only under the musl and Android sets, which this build does not use. **Redistribution inside PocketPDF is permitted by these texts if the notices are shipped.** The packaging does not yet ship them. pypdfium2's own code (BSD-3-Clause / Apache-2.0) is not used.

## 4. Known vulnerabilities
| Advisory | Status |
|---|---|
| CVE-2026-110155 (heap overflow) | Reported fixed in chromium/8100; 159.0.8149 is later. Source: https://github.com/pypa/advisory-database/issues/401 (a proposed entry) |
| CVE-2026-130976 (use-after-free) | Reported fixed in Chrome 158.0.8127.36 (https://fixlane.poparecon.com/incidents/3767). **UNVERIFIED that 159.0.8149 contains the fix**; investigated 2026-12-02, verdict INCONCLUSIVE (`docs/PHASE2_S2_CVE_AUDIT.md`). The exact PDFium commit of the binary is not recorded (`hash` null in the wheel) |
| pypdfium2 5.14.0 (8076) | **Rejected**, affected by the first one |
Not a complete vulnerability review; OSV and the PDFium bug tracker were unreachable.

## 5. Before any binary ships
1. Close the CVE-2026-130976 question or pick a newer build, and repeat sections 2, 4 and the audit's binary inspection on that build (`tools/s2-security/inspect_binary.py`, `verify_attestation.py`).
2. Pin file name, size and SHA-256 in a manifest; fail the build on mismatch.
3. Ship the notices and credits above in every package and in the product documentation.
4. Decide whether an unsigned DLL is acceptable; Authenticode-sign the whole product at release if possible.
5. Optionally reproduce the build from source.

## Addendum 2026-12-02: build pin evidence (does not change the verdict)
From a shallow clone of `pypdfium2-team/pypdfium2` (public git read): at tag 5.15.2 (commit a618c90, 2026-11-09) `setupsrc/base.py` sets `SBUILD_NATIVE_PIN` and `SBUILD_TOOLCHAINED_PIN` to 8149 (commit b829293 "updating PDFium to 8149 when we're making a new release", 2026-11-07). `autorelease/record.json` at the same tag still says `"pdfium": 8138`; why it differs from the 8149 inside the binary is **not established**. The pin is a branch number, not a commit, so the exact PDFium commit built is still unknown. pdfium.googlesource.com refused the connection (403) and was not worked around.


## Update 2026-12-04 (security gate)
See `docs/PHASE2B_PDFIUM_PROVENANCE_REPORT.md`, `docs/PHASE2B_CVE_2026_130976_AUDIT.md`, `docs/PHASE2B_PDFIUM_REPLACEMENT_ASSESSMENT.md`, `docs/PHASE2B_SECURITY_GATE_DECISION.md`. The source commit is still not recovered; the CVE is still INCONCLUSIVE and release-blocking; the binary is unchanged.

## Evidence update 2026-12-13: upstream Windows x64 build log (does not change the verdict)
**Source of this evidence:** supplied by the project owner, who retrieved the log while signed in to GitHub. It was **not** re-fetched in this workspace (the log still needs a signed-in session here). Status: RECORDED (user-supplied), not independently reproduced by me. The log file itself is not in the repository.

| Item | Value |
|---|---|
| Upstream workflow run | https://github.com/pypdfium2-team/pypdfium2/actions/runs/42640517128 |
| Windows x64 job | job ID `129240809321` (URL form `.../actions/runs/42640517128/job/129240809321`, built from the two IDs) |
| Job result | Success |
| Sync command in the log | `gclient sync --revision origin/chromium/8149 --no-history --shallow` |
| Build | PDFium compiled to completion, 1,252 of 1,252 Ninja steps |

**What the log proves (RECORDED):** the Windows x64 PDFium was built by that job, from a checkout requested by the **branch name** `origin/chromium/8149`, shallow and without history. This confirms the earlier source-code reading (a moving branch, no commit pinned) with run evidence, and it settles that the Windows build was a source build that completed.
**What the log does not prove:**
- It does not state the resolved PDFium source commit SHA. No PDFium commit is recorded anywhere; none is stated here.
- `--no-history --shallow` means a later `git log` of the build tree could not show ancestry either; the checkout is a single commit.
- The `03134b87...` commit is the **pypdfium2** repository commit that triggered the workflow. It is not a PDFium commit and must not be used as one.
- It does not show that the DLL in the published wheel is the output of that job (no hash of the DLL appears in the evidence supplied). Binary identity is still only "the file the workflow published", with the artefact-to-wheel link unverified.
- It says nothing about CVE-2026-130976: the build number 159 and branch 8149 are **not** proof that the vulnerability is fixed, and the log contains no fixing commit.

**Still unknown, and the exact evidence that would close it:**
1. The resolved commit: the same job log may print the checked-out revision elsewhere (a gclient `Syncing projects` line, a `git rev-parse HEAD`, a `pdfium@<sha>` or DEPS-related line); search it for 40-hex strings and report whether any belongs to `src/pdfium`. Otherwise the job's `sbuild windows-latest` artefact or the `release_info` artefact of the run, if either records it. If none of these name it, the commit is unrecoverable from this run and a rebuild from a commit we choose and record is the only route.
2. The fixing commit(s) for Chromium bug 574302978 (public after rollout), plus any backport to `chromium/8149`.
3. Ancestry: an authoritative PDFium clone containing both commits, then `git merge-base --is-ancestor <fix> <build>`. Both hashes are required; an up-to-date mirror is acceptable only if it contains them.
4. Whether the Windows DLL hash `42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29` equals the DLL in the job's artefact (a hash of the artefact's `pdfium.dll`).

Verdict after this update: **INCONCLUSIVE. CVE-2026-130976 remains a release blocker.** No Windows tests were rerun for this update; the Windows results quoted elsewhere remain those recorded earlier.
