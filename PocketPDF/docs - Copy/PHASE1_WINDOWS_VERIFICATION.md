# Phase 1.2.1 Windows verification: user-reported

**Source:** results stated by the project owner in the Phase 2 instructions (2026-12-01). The author of this document did not run them and has not received logs, screenshots, checksums, the Windows edition or hardware details.

| Check | Reported result |
|---|---|
| Platform | Windows x64: PASS |
| .NET SDK | 10.0.404 (an earlier SDK PATH problem on the development machine is resolved) |
| Restore | PASS |
| Release build | PASS, 0 warnings, 0 errors |
| Solution projects | 16/16 |
| Tests | 75/75 passed |
| Startup, GUI smoke test | PASS |
| Navigation sections | 14 |
| Settings persistence, document tabs, theme switching | PASS |
| UI errors, binding errors | 0, 0 |
| Framework-dependent, self-contained and portable packages | PASS |
| Extracted-package launch and integrity | PASS |

## Not covered by these results
- **Manual visual checks (docs/MANUAL_CHECKLIST.md): not reported; still open.**
- Windows 10 specifically: not stated.
- GitHub Actions: no run reported.
- Screenshots: none received.
- Nothing here tests PDFium or Phase 2.

Earlier "not run on Windows" statements in dated reports describe what was known when they were written.
