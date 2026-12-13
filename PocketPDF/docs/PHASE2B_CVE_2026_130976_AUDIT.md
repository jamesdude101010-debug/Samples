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

## Evidence update 2026-12-13
The owner-supplied upstream log (run `42640517128`, Windows x64 job `129240809321`, success) shows `gclient sync --revision origin/chromium/8149 --no-history --shallow` and 1,252/1,252 Ninja steps, but not the resolved PDFium commit, which **remains unknown**. The pypdfium2 commit `03134b87...` is not a PDFium commit. No fixing commit was identified and no ancestry check was possible; the fix presence is still unshown. The complete record is in `docs/PHASE2B_PDFIUM_PROVENANCE_REPORT.md`, section "Evidence update 2026-12-13". Verdict **INCONCLUSIVE**; CVE-2026-130976 remains a **release blocker**; Phase 2C is not approved.
