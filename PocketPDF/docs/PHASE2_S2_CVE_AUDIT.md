# Phase 2A: CVE-2026-130976 audit (2026-12-02)

## Verdict: INCONCLUSIVE
Nobody, including me, can currently show that the bundled binary contains the fix. I also cannot show it does not. The authoritative sources that would settle it (the Chromium bug and the fixing commit) were not reachable or not public. Treat the binary as **possibly affected** until resolved.

## 1. CVE description
| Item | Finding | Source |
|---|---|---|
| Text | "Use after free in PDFium in Google Chrome prior to 158.0.8127.36 allowed a remote attacker to execute arbitrary code inside the sandbox via a crafted PDF file" | GitHub advisory GHSA-2qc3-hv99-chvx (copy of the NVD text) |
| Weakness | CWE-416 | same |
| Severity | **Two different ratings.** Chromium's own severity: **Medium**. NVD/GitHub CVSS 3.1: **8.8 High** (AV:N/AC:L/PR:N/UI:R). My earlier documents said only "High"; that was incomplete | same; Chromium bug listing via a downstream tracker |
| Published | 2026-11-17 | same |
| Chromium bug | 574302978 (https://issues.chromium.org/issues/574302978). **Not fetched**: the host is not reachable from this workspace, and such bugs are usually restricted for a period after release | GHSA, Cobalt issue #1237 |
| Component, files, root cause, vulnerable code path | **NOT ESTABLISHED.** No source I could read names a file, function or cause | |
| Impact | Memory corruption from a crafted PDF, code execution inside the browser's sandbox. For PocketPDF, inside the worker process, which is not a sandbox | advisory text; my reading |

## 2. Official advisory links
- Chrome Releases, stable desktop update with 158.0.8127.36 (named by every source above; **this workspace could not fetch it**, so I have not read its wording myself): https://chromereleases.googleblog.com/2026/11/stable-channel-update-for-desktop_01699533288.html
- GitHub advisory: https://github.com/advisories/GHSA-2qc3-hv99-chvx
- NVD: https://nvd.nist.gov/vuln/detail/CVE-2026-130976 (not fetched; not reachable)
- Chromium issue: https://issues.chromium.org/issues/574302978 (not fetched)
- Downstream tracker Cobalt #1237 (says "patched in Chromium upstream"): https://github.com/AurielSolaris/Cobalt/issues/1237
- FreeBSD VuXML (fixed in 158.0.8127.36): https://vuxml.freebsd.org/freebsd/1478d3a5-014e-422a-9c08-e742f6c87d4c.html
- Summary used earlier: https://fixlane.poparecon.com/incidents/3767
The only source stating a fix point is "Chrome 158.0.8127.36 (Windows, Mac and Linux), 2026-11-17". No source gave a PDFium commit.

## 3. Bundled binary
Hash re-checked today: `pdfium.dll` **42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29**, 7,835,648 B; wheel `pypdfium2-5.15.2-py3-none-win_amd64.whl` 74d1bace…acfbd. Both match `docs/PDFIUM_PROVENANCE.md`. Unchanged.

## 4. Upstream revision of the binary
| Source | What it says |
|---|---|
| `pypdfium2_raw/version.json` in the wheel | major 159, build **8149**, patch 0, `n_commits` 0, **`hash` null**, origin `sourcebuild-toolchained` |
| pypdfium2 build script at the certified commit | selects the PDFium branch `chromium/8149` and syncs it with gclient at build time. It checks out a **branch**, not a recorded commit |
| Wheel RECORD, attestation | prove the file is what the workflow published (provenance audit); they carry no PDFium commit |
| Build log / CI run | https://github.com/pypdfium2-team/pypdfium2/actions/runs/42640517128 (not read; would show the synced commit) |
| DLL | no revision string; PE timestamp 2026-10-04 05:00:00 UTC is an artificial round value and is not evidence of the source date |
Result: **the exact PDFium commit is NOT established.** The best statement is "the head of branch chromium/8149 when the workflow ran on or before 2026-11-09 (wheel uploaded 2026-11-09 15:32 UTC)". Version 8149 does not identify a commit.

## 5. Fix commit and comparison
- Fixing commit and its parent: **not found.** The upstream bug is not readable, and no downstream source lists a commit.
- Gitiles for chromium/8149 and for the fix: not reachable (not on this workspace's allowlist).
- The local PDFium mirror (a8432342, 2025-11-19) is a year older than the binary, so a source comparison would be meaningless.
- Binary comparison without a known vulnerable function is not possible, and I did not guess one.
Reasoning that does **not** work: "8149 > 8127, so it is fixed." Branch numbers rise with time, but a fix merged into branch 8127 after its cut says nothing about whether it was on main before branch 8149 was cut. Timeline observed: 8149 packaged on 2026-11-09; the fix shipped publicly on 2026-11-17; the fix was therefore made at some point up to eight days after that package, or earlier. Chrome usually fixes on main first and merges to release branches later, which favours "included", but the bug date and the main-line landing date are unknown. That is a plausibility argument, not evidence.

## 6. Regression test and proof of concept
None exists publicly: the bug is restricted and no commit or test was found. I therefore ran nothing, and did not write a proof of concept (a speculative exploit would prove nothing and could be unsafe). Existing S2 tests do not exercise this bug.

## 7. Remaining uncertainty
Everything specific to the vulnerability: affected code, fix, and whether the bundled binary contains it. Also the exact commit of the binary, and the Chrome Releases wording (second-hand).

**Follow-up (build revision recovery): `PHASE2_S2_CVE_BUILD_REVISION.md`; build logs need a signed-in GitHub session, so the verdict stays INCONCLUSIVE.**

## 8. Recommendation for PocketPDF
1. Keep this binary only for Phase 2B development with documents you trust. Do not ship it, and do not open untrusted documents with it in a build released to others.
2. Resolve properly, in this order of reliability:
   a. Read the pypdfium2 CI run log or its workflow artifacts for the synced PDFium commit, then find the fix in PDFium's history once the Chromium bug is public (usually after the fix has been released widely) or from the Chrome Releases text;
   b. Move to a build made from a PDFium revision **known** to be after the fix. Candidates: a bblanchon/pdfium-binaries release tagged later than the stable release of 2026-11-17 (its build repository has tags up to `chromium/8193`; I could read only the repository, not its releases, and have not downloaded or audited any), or a later pypdfium2 (none newer than 5.15.2 exists on PyPI today). Any replacement must repeat the provenance and JavaScript audits (`tools/s2-security`) and gets a new hash; that is a separate change.
   c. Rebuild from a pinned commit after the fix, if a maintainable build can be set up.
3. Treat it as a release blocker in the manifest process; check PDFium security fixes before every release.
4. Keep the worker isolation and add the planned job-object limits; a use-after-free in PDFium is exactly what the worker process is meant to contain, though it is not a sandbox.
This is a recommendation; I made no change.

## Addendum 2026-12-02
Rechecked for stabilization. No new evidence establishes that the binary contains the fix. **INCONCLUSIVE; release blocker.** Do not ship the binary. A newer binary or a reproducible pinned source build with recorded provenance is the path forward and needs your decision.
