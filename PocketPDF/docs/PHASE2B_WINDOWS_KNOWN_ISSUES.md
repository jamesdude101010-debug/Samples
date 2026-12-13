# Phase 2B Windows known issues (after the repair pass)

| # | Issue | Severity | State |
|---|---|---|---|
| 1 | No Windows run since the repair; all six fixes are unexecuted on Windows | High | Open: run `tools\stage1-windows\run-stage1-windows.ps1` or the CI workflow |
| 2 | Root causes of W12/W18/W31 rest on a reproduced mechanism and the reported timing, not on Windows logs; FailFast latency unmeasured | Medium | WIN18 and R06 will measure it |
| 3 | WIN01: the identity of the second job member is a hypothesis (console host); `WinExe` is the response | Medium | Open until executed |
| 4 | WIN02: the control may sit in a job inherited from the launcher; the test reports it | Low | Open until executed |
| 5 | Network and file-access activity of the worker cannot be monitored dynamically here | Medium | NOT VERIFIED; structural evidence only |
| 6 | Linux has no reliable per-worker process monitoring; N17 reports it NOT VERIFIED there | Low | By design; Windows tests carry the claim |
| 7 | A crash through `Environment.FailFast` may be reported as `Timeout` if the process is still alive when the timer fires | Low | Correct by the stated rule (alive and silent); timing measured by WIN18 |
| 8 | Window between process start and job assignment remains; no untrusted input reaches it (worker verifies its job first) | Medium | Unchanged, proven only by refusal tests |
| 9 | Windows test counts changed (38 tests, not 27): see the mapping | Info | Documented |
| 10 | PDFium DLL is Authenticode `NotSigned`; hash pin only | High for distribution | Open |
| 11 | CVE-2026-130976 | **INCONCLUSIVE, release blocker** | Open |
| 12 | Native in-flight PDFium cancellation | NOT SUPPORTED | Unchanged |
| 13 | Process-memory overhead factor 2.0 is an assumption | Low | Unchanged |
| 14 | The WPF App is not built here | Info | Windows CI |
| 15 | Windows logs of the first validation were not supplied with this request | Info | Figures taken from the request |
