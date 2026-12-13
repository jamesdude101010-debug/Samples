# Phase 2B PDFium provenance report (2026-12-04)

Labels: **VERIFIED** reproducible here; **RECORDED** in project reports or logs, not reproduced; **INFERRED** plausible, not established; **NOT VERIFIED** evidence unavailable.

## Result
The exact PDFium source commit of the bundled binary **could not be recovered**. No commit, branch head or revision identifier was manufactured. Provenance confidence: **LOW** for the source revision; **HIGH** for "this is the file the pypdfium2 release workflow published". Nothing was replaced or changed: the pinned DLL and pin file are as they were.

## 1. Identity of every PDFium binary used (all VERIFIED, `test-results/security-gate/identity-and-evidence.txt`)
| Role | File | Size (B) | SHA-256 | Package (SHA-256) |
|---|---|---|---|---|
| **Pinned Windows DLL** (the only one the project may use) | `pypdfium2_raw/pdfium.dll` | 7,835,648 | `42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29` | `pypdfium2-5.15.2-py3-none-win_amd64.whl` (`74d1bace34fb01c660d0b64344d5a4b7d276942b7c6623c88ab59ea21c5acfbd`) |
| Linux library (all Linux native tests; not a shipping artefact) | `pypdfium2_raw/libpdfium.so` | 8,271,176 | `c76dc0f7839644bfa7c3e3107a6068df714e339c861bb7d4519907b821d427f9` | `...manylinux_2_17_x86_64...whl` (`dc31aea5b0fb9fefc9b537a65f4113980b2c40798445736a7e6565bc85161e37`) |
| Older DLL kept in scratch only, **not used by the project** | `pdfium.dll` of pypdfium2 5.14.0 (PDFium 156.0.8076, origin `pdfium-binaries`) | 7,381,504 | `69f1e860f6742fbaafcc4db80e785eec9a4ee0da36ea6d1dc0867ea0f18baea6` | wheel `149fd5c6397b8df8bf7911a93506eff0be874f877afe7ac936cf5d37d21a6a06` |

Each DLL/SO hash equals the entry in its wheel's own `RECORD` (VERIFIED). No PDFium binary is inside the project ZIP (VERIFIED, zip listing).
Repository revision: the project is **not a Git repository**; its identity is the ZIP (`PocketPDF-phase2b-windows-repair.zip`, SHA-256 `31810b1d242ad8ad9ebde61a5d29485911c8e06da3c442e6efd59c29d345e202`) (VERIFIED).

## 2. Where PDFium is selected, obtained, verified, loaded, packaged (VERIFIED by search of the tree)
| Concern | Location |
|---|---|
| Version/binary selection and download | `third-party/pdfium-pin.json` (wheel URL, wheel hash, DLL entry, DLL hash); consumed by `build/ci-native.ps1`, `tools/s2-spike/run-s2-windows.ps1`, `tools/stage1-windows/run-stage1-windows.ps1` |
| Build | none: the project never builds PDFium |
| Loading | `src/PocketPDF.Pdf.Pdfium/PdfiumNative.cs` (`NativeLibrary.TryLoad`, six imports); used only by `PocketPDF.Worker` (the only project referencing `PocketPDF.Pdf.Pdfium`) |
| SHA-256 check before load | `src/PocketPDF.Pdf.Pdfium/PdfiumEngine.cs` with `Core/Pdf/Sha256Pin.cs`; hash passed by the host in `WorkerStartOptions` |
| Feature configuration | not controlled by the project: it is baked into the binary (see 4); the project binds six functions only and creates no form environment |
| Packaging | none: no installer exists (`installer/README.md` only); notices are in `third-party/pdfium-159.0.8149/` but nothing yet copies them into a package |

## 3. Source-revision recovery
| Step | Result |
|---|---|
| Wheel identity and metadata | VERIFIED. `pypdfium2_raw/version.json`: `major 159, build 8149, hash null, n_commits 0, origin "sourcebuild-toolchained", flags []`. Identical in the Windows and Linux wheels. `hash null` means no commit is recorded. |
| Publish attestation | VERIFIED (decoded here; signature chain verified earlier with `tools/s2-security/verify_attestation.py`, RECORDED). Both wheels carry attestations from the same run: repository `pypdfium2-team/pypdfium2`, workflow `main.yaml`, trigger `workflow_dispatch`, certified commit **`03134b8716ca8791cefedb3ed7e3db12bbe865dd`** (this is the **pypdfium2** commit, not PDFium), run `https://github.com/pypdfium2-team/pypdfium2/actions/runs/42640517128`, certificate valid 2026-11-09 15:32 to 15:42 UTC. The attestation predicate is "publish/v1" with no build-provenance content: it says who published the wheel, not what source it was built from. |
| Does the build pin an immutable PDFium commit? | VERIFIED from the pypdfium2 source (earlier review at the certified commit): it derives the ref `chromium/<number>` and runs `gclient sync` by branch; no commit is stored. Same in bblanchon/pdfium-binaries (`steps/02-checkout.sh`: `gclient sync -r "origin/${PDFium_BRANCH:-main}" --no-history --shallow`). So the commit was whatever the branch head was at build time (INFERRED: 2026-11-09). |
| Actions logs / artifacts / manifest | NOT VERIFIED. Logs require a signed-in GitHub session; the REST API answers HTTP 403 for this session (not enabled). `add_repo` offers read-only anonymous git only; credentialed access (`push`) was not requested because it was not authorised and the task is read-only. |
| PDFium upstream history | NOT VERIFIED. `pdfium.googlesource.com` and `chromium.googlesource.com`: HTTP 403 from the proxy. The GitHub mirror `chromium/pdfium` is reachable but **stale**: `main` head `a8432342` dated 2025-11-19, no `chromium/8149` branch, so it contains nothing from 2026. |
| Strings in the binaries | VERIFIED search of both binaries: no `chromium/NNNN`, no `159.0.x`, no PDB path, no PDFium commit hash (the 40-hex strings found are table constants). The Linux library records its compiler: `clang version 24.0.0git (...llvm-project e063be79adf127cce301fe5948273102a33012b6)` and `GCC: (Debian 10.2.1-6)` (VERIFIED). |
| PE timestamp of the DLL | VERIFIED value `1791090000` = 2026-10-04 05:00:00 UTC. **No meaning established.** Calibration: the 5.14.0 DLL has `2026-08-02 05:00:00 UTC` but was uploaded 2026-10-04, and the 5.15.2 DLL was built on 2026-11-09. So it is a day-rounded build-system date, not link time, upload time or PDFium commit time. It is **not** used as evidence in either direction. |
| Autorelease record | `autorelease/record.json` at tag 5.15.2 says `"pdfium": 8138` while the wheel says 8149 (VERIFIED; unexplained). It is another reason not to trust a version label as a source identifier. |
| Same revision for Windows and Linux? | **NOT VERIFIED.** Same workflow run, same build number, same configuration flags (all VERIFIED), but they come from separate matrix build jobs that each fetched the branch head at its own time. Linux test results therefore say nothing proven about the Windows DLL's source. |

## 4. Build configuration evidence
RECORDED/INFERRED, not independently reproducible: pypdfium2 sets `pdf_enable_v8=False`, `pdf_enable_xfa=False` in `setupsrc/build_toolchained.py` at the certified commit (read earlier). VERIFIED on the actual binaries (S2 audit, rerun on Linux this session): the V8-only exports `FPDF_GetRecommendedV8Flags` and `FPDF_GetArrayBufferAllocatorSharedInstance` are absent; the Windows equivalent was RECORDED by your 70/70 run. Toolchain for the Windows DLL: not recorded in the binary or the metadata (NOT VERIFIED); `origin: sourcebuild-toolchained` means PDFium's own bundled toolchain.

## 5. Limitations and what would close them
(Item 1 below was partly answered on 2026-12-13: the job log was retrieved by the owner and shows the branch-name sync but no commit; see the evidence update at the end of this file.)
1. A signed-in view of the job `sbuild / windows-latest` of run 42640517128: the `gclient sync` step prints the checked-out revision. This is the only source known that could name the commit.
2. The `release_info` and `sbuild windows-latest` run artifacts (need GitHub access).
3. Authoritative PDFium history (a clone of `pdfium.googlesource.com` or an up-to-date mirror) to compare against a fix commit.
4. Or a different route: Option B of the replacement assessment (a build from a commit we choose and record).

Confidence: source revision **NOT VERIFIED (LOW)**; publishing workflow identity **VERIFIED (HIGH)**.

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
