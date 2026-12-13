# Phase 2A: build-revision recovery for CVE-2026-130976 (2026-12-02)

## Conclusion: INCONCLUSIVE (unchanged)
The exact PDFium commit used for the bundled DLL could not be recovered, and the fixing commit could not be found. No ancestry comparison was possible. Nothing in `docs/PHASE2_S2_CVE_AUDIT.md` changes. The DLL and its SHA-256 (`42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29`) were not touched.

## 1. Workflow evidence reachable from this workspace
Run: https://github.com/pypdfium2-team/pypdfium2/actions/runs/42640517128 ("Main packaging" #473, success, 40 min, triggered for pypdfium2 commit 03134b8716ca8791cefedb3ed7e3db12bbe865dd, as certified by the attestation).
| Task | Result |
|---|---|
| Run page (public summary) | Readable. Jobs include "Matrix sbuild" (28 jobs), which contains the `windows-latest` source build that produced the Windows DLL. Artifacts listed: 28, including `sbuild windows-latest` and `release_info` |
| Job logs | **Not readable from this workspace: "Sign in to view logs"** (superseded 2026-12-13: the owner retrieved the Windows job log; see the evidence update at the end of this file) |
| REST API for the run and artifacts | HTTP 403: this session has no GitHub access to the repository (only anonymous git reads). I did not try to work around the block, and I did not request credentialed access, which you have not authorised |
| Artifacts download | Needs the same access. Not attempted |
| gclient output / PDFium commit | **Not found.** The only hash visible on the page is the pypdfium2 commit, not a PDFium one |

## 2. Branch head or pinned revision? (from source, not logs)
From the pypdfium2 sources at the certified commit (read earlier, `setupsrc/build_toolchained.py` and helpers): the build is given a version number, derives the ref `chromium/<number>`, and syncs PDFium with `gclient config … --unmanaged <PDFium URL>` followed by `gclient sync`. Nothing records or pins a commit hash; the wheel's `version.json` has `"hash": null` and `"n_commits": 0`. So the build used **the head of the PDFium branch `chromium/8149` at the moment the workflow ran** (a moving branch). I have not seen the log line that would show which commit that was. That the branch name equals the version is by construction; the commit itself is not derivable from it.
Date bounds: the run happened on 2026-11-09 (wheel upload 15:32 UTC; the pypdfium2 certified commit 14:59 UTC). Full hash, parent and commit date of the PDFium commit: **NOT RECOVERED.** I am not stating any.

## 3. Fix search
| Source | Finding |
|---|---|
| Chromium bug 574302978 | Not readable from here (restricted or not allowed) |
| PDFium history (Gitiles) | Not reachable. My local PDFium copy is a shallow GitHub mirror at 2025-11-19, a year older than the build |
| NVD, GitHub advisory, FreeBSD VuXML | Name Chrome 158.0.8127.36 only; no commit |
| Debian tracker https://security-tracker.debian.org/tracker/CVE-2026-130976 | Same description; lists fixed Debian package versions **156.0.8078.114** (and 156.0.8078.108 for unstable), with no commit or bug link, and the page itself notes this does not match the 158.0.8127.36 wording. I cannot explain the mismatch (a mapping error, an earlier backport, or something else), and I do **not** rely on it. Were it correct, the fix would predate branch 8078 and so be in 8149; that is a data point from a third-party tracker, not evidence about our binary |
| Other searches | No fixing commit found |
Result: **no fixing commit identified.**

## 4. Ancestry
Not possible: both ends of the comparison are missing (build commit and fix commit). I make no ancestry claim.

## 5. Limitations
Logs need a signed-in GitHub session; API access is denied; upstream PDFium history and the Chromium bug are unreachable or restricted; third-party trackers disagree about the fixed version.

## 6. How to finish this (steps for you; nothing needed from me beyond comparing)
1. Signed in to GitHub, open the run above → job **sbuild / windows-latest** (the x64 job) → expand the build step and search the log for `gclient sync` or lines of the form `pdfium at <40-hex>` (gclient prints the checked-out revision). Send me that line, or the full log if you are comfortable it has nothing private (it is a public repository's log).
2. In parallel, the Chromium bug 574302978 usually becomes public after the fix has reached most users; its comments list the fixing commit(s).
3. With both hashes and PDFium history access, `git merge-base --is-ancestor <fix> <build>` gives a definitive answer. Alternatively, move to a build at a PDFium commit already known to be after the fix (see `PHASE2_S2_CVE_AUDIT.md`, section 8).
Until then: **INCONCLUSIVE; treat the binary as possibly affected, and keep it out of releases.**

## Addendum 2026-12-02: second attempt
`gh` still cannot read the Actions run (HTTP 403: not enabled for this session). The pypdfium2 source was read through anonymous git: the build pins branch number 8149 and fetches by branch, so the commit depends on build time; no commit hash is stored in the repository. **Verdict unchanged: INCONCLUSIVE.** See PDFIUM_PROVENANCE.md addendum.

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
