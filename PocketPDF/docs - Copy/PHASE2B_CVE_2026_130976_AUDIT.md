# CVE-2026-130976 audit (2026-12-04)

## Final verdict: INCONCLUSIVE (release blocker)

The exact bundled source revision is unknown, and no fixing commit could be identified. No ancestry comparison was possible. The verdict is not FIXED — VERIFIED and not AFFECTED — VERIFIED. No runtime test was used to decide it.

## 1. The vulnerability (what is public)
| Item | Evidence |
|---|---|
| Description | "Use after free in PDFium in Google Chrome prior to 158.0.8127.36 allowed a remote attacker to execute arbitrary code inside the sandbox via a crafted PDF file." CWE-416. Chromium severity Medium; CVSS 3.1 score 8.8 listed on the advisory. (GHSA-2qc3-hv99-chvx, fetched this session; VERIFIED as what the page says) |
| Published | 2026-11-17 (NVD and GitHub advisory); advisory updated 2026-11-18 |
| Chromium bug | 574302978, "Reported by Google on 2026-10-16" (Chrome Releases post of 2026-11-17: stable 158.0.8127.36 for Linux, 158.0.8127.36/.37 for Windows and Mac) |
| Affected code and vulnerable condition | **NOT VERIFIED.** No public source names the function, the file or the trigger. The Chromium bug page is not retrievable (not on this session's fetch allowlist; usually restricted until most users are updated). |
| Fixing commit(s) | **NOT VERIFIED.** The advisory, the Chrome Releases post (it links only a generic changelog range 157.0.8103.80 to 158.0.8127.36), a third-party tracker page (FixLane) and a triage issue (AurielSolaris/Cobalt #1237) all name no PDFium commit. A search of the bug id in the PDFium history that is reachable found nothing, because that mirror ends on 2025-11-19. |
| Branch-specific backports or cherry-picks | **NOT VERIFIED.** No source lists any. |
| Distro trackers | The Debian tracker (read earlier) lists fixed packages 156.0.8078.114 and 156.0.8078.108, a version line that does not match the 158.0.8127.36 wording. Not relied on; unexplained. |

## 2. The exact bundled revision
Not recovered. See `docs/PHASE2B_PDFIUM_PROVENANCE_REPORT.md`: the build fetched the branch `chromium/8149` by name (no pinned commit), the logs that could print it are not readable from here, and the upstream history is unreachable or stale.

## 3. Ancestry
Both ends are missing, so `git merge-base --is-ancestor <fix> <build>` cannot be run. **No ancestry claim is made.**

## 4. Timeline context (INFERRED; not evidence, not used for the verdict)
- The bug was reported on 2026-10-16; the fix shipped in Chrome 158.0.8127.36 on 2026-11-17; the bundled binary was built on 2026-11-09 from branch 8149 (RECORDED).
- A fix can have landed before or after the 8149 branch was cut, and before or after 2026-11-09. A branch numbered 159 contains the fix only if the fix was on main before the branch point or was merged into branch 8149 afterwards; neither fact is known.
- Therefore the information does not support "fixed" and does not support "affected". It means only that the window of exposure cannot be excluded: the binary **might** be affected. This is why it is treated as possibly affected.
- The Chrome version number (158 fix point, 159 build) is not used as a substitute for commit ancestry, as required.

## 5. Not-a-reason items (explicitly rejected as proof)
- A build numbered 159 against a fix numbered 158; the wheel date; the DLL hash; the DLL's PE timestamp (see provenance report: no established meaning); the fact that the S2 and Stage 1 tests pass; the fact that the worker loads only six functions and creates no form environment (this reduces the reachable surface but the vulnerable component is unknown, so it is not an argument that the binary is unaffected); inability to reproduce the bug (no proof of concept exists here).

## 6. Reasoning for the verdict
FIXED — VERIFIED needs the bundled revision and a reliable source showing the fix in its history: neither exists. AFFECTED — VERIFIED needs the bundled revision and evidence that the fix is absent: neither exists. Everything else is INCONCLUSIVE.

## 7. What would change the verdict
1. The `gclient sync` revision line from the Actions log of run 42640517128 (job `sbuild / windows-latest`), **and** the fixing commit(s) from the then-public Chromium bug 574302978 (or from PDFium history), **and** a Git ancestry check against an authoritative PDFium clone.
2. Or a replacement binary built from a commit that is recorded and already known to follow the fix (replacement assessment, Option B).

CVE-2026-130976: **INCONCLUSIVE — release blocker.** The binary is for controlled development and trusted test PDFs only.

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
