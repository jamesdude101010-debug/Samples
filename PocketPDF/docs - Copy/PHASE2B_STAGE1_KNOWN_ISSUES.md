# Phase 2B Stage 1: known issues after the corrective pass (2026-12-03)

Supersedes the Stage 1 and stabilization lists where they differ; the older text is kept for the audit trail.

1. **Windows: nothing has run** (job object, pipe ACL, DLL load and file-sharing hold, WIN01-WIN08, CI workflow, S2 spike, JavaScript matrix). NOT RUN, not PASS.
2. **Start-to-job window still exists.** The worker runtime starts before it is assigned to the job. The worker verifies its limits and refuses to load PDFium or any document until they are in place, but this is proven only by Linux tests of the refusal; Windows tests are NOT RUN.
3. **No kill-on-close test**: whether the worker dies when the host is killed is unverified.
4. **No native in-flight cancellation.** A cancelled call returns; the worker answers within 1 s or is killed, losing all its documents.
5. **Budget factors are assumptions** (overhead 2.0, managed reserve 96 MiB). Not measured.
6. **Per-file limit is now 64 MiB with at most 4 documents** (was 128 MiB / 8, originally 512 MiB / 8). A stricter validator requires count x file size to fit the aggregate. Decision for you if larger files are needed.
7. Passwords are managed strings in host and worker during open; not zeroed.
8. The job object is not a sandbox. Files, network, registry, handles and tokens are not restricted.
9. On Linux there is no resource limiter, so the worker only runs there through an internal test flag. Production is Windows only.
10. The hash check holds the library open with write/delete sharing denied; this closes the check-to-load swap only where the OS enforces sharing (Windows). It is not executed on Windows. On Linux a swap between check and load is theoretically possible.
11. Worker tests use short timeouts; they passed 6 serial and 3 parallel-under-load runs, but one unexplained single failure was seen once earlier (see the stabilization report, H0).
12. The app does not use the worker yet. WPF projects cannot be built or tested here.
13. CVE-2026-130976: INCONCLUSIVE, release blocker. The binary is development-only.
14. State semantics changed: a start that fails now reports `Failed` (was `NotStarted`).


## Update after the first Windows validation (2026-12-03)
Six Windows failures were found and repaired in code; see `docs/PHASE2B_WINDOWS_KNOWN_ISSUES.md`, `docs/PHASE2B_WINDOWS_FAILURE_INVESTIGATION.md` and `docs/PHASE2B_WINDOWS_REPAIR_REPORT.md`. The repairs are not yet executed on Windows. CVE-2026-130976 remains INCONCLUSIVE and release-blocking.
