# Phase 2B Windows validation matrix

"Windows" columns: baseline figures as reported on 2026-12-03 (logs not supplied); NOT RUN means not executed after the repair.

## 1. Suites
| Suite | Windows baseline | Windows after repair | Linux after repair |
|---|---|---|---|
| Main | 145/148 | NOT RUN | 162/162 (4 runs incl. one under CPU load) |
| Native (N01–N19) | included below | NOT RUN | 19/19 |
| Windows-only (19) | included below | NOT RUN | NOT RUN (stated in output) |
| Native + Windows-only | 24/27 | NOT RUN (38 tests now) | 19/19 |
| S2 spike | 70/0/0 | not re-run | 68 passed, 0 failed, 2 skips |
| Build | not supplied | NOT RUN | 0 warnings, 0 errors (App excluded: WPF) |
| CI script | not supplied | NOT RUN | script-test mode only: wheel and DLL hashes verified; native stage fails as expected on Linux (Windows DLL cannot load) |

## 2. The six failures
| Failure | Test(s) | Linux | Windows |
|---|---|---|---|
| W12 | W12, R01–R07 | PASS | NOT RUN |
| W18 | W18, R08, R09, R12 | PASS | NOT RUN |
| W31 | W31, R10, R11, R13, R14 | PASS | NOT RUN |
| N17 | N17, WIN15–17 | N17 PASS; process monitoring NOT VERIFIED on Linux | NOT RUN |
| WIN01 | WIN01, WIN10, WIN11 | NOT RUN | NOT RUN |
| WIN02 | WIN02, WIN02b, WIN03 | NOT RUN | NOT RUN |

## 3. Other requirements
| Requirement | Evidence | Status |
|---|---|---|
| Restart window monotonic, deterministic, boundary tested | R10, R11, R13, R14 | PASS on Linux |
| Crash and timeout distinct | R03, R04, R05, R06 | PASS on Linux |
| No orphan after failure/exhaustion | R01–R08 (pids checked dead) | PASS on Linux |
| Kill-on-close | WIN13, WIN14 | NOT RUN |
| Job membership exact | WIN01, WIN11 | NOT RUN |
| Job memory limit with positive/negative controls | WIN02, WIN02b | NOT RUN |
| Worker refuses PDFs without verified job | L13–L15 (Linux), WIN12 | Linux PASS, Windows NOT RUN |
| Hash mandatory; Job mandatory; no V8; offline | unchanged; source scans pass | PASS on Linux |
| Network / file monitoring (dynamic) | not built | NOT VERIFIED |

## 4. JavaScript trigger reconciliation (fixture `javascript-triggers.pdf`, S2 matrix, Linux binary; Windows S2 passed 70/70 as reported, per-marker output not supplied)
Environment A = no form environment (recommended product setup; no trigger is invoked). B = form environment, no JavaScript platform. C = form environment with a platform.
"Delivered" = an independent signal showed the trigger reached its script-carrying action (a harmless named action chained after it was reported to the host). "Host callback" = that named-action callback happened (the only callback installed). "Script executed" = the marker field changed to EXECUTED.

| # | Marker | Trigger | Required signal? | Delivered (B, C) | Host callback | Script executed (A, B, C) | Evidence |
|---|---|---|---|---|---|---|---|
| 1 | Names | document JavaScript name tree | no | no signal | none observable | no | 20/20 unchanged |
| 2 | Open | document open action | yes | yes | yes | no | D_Open |
| 3 | WC | document will-close | yes | yes | yes | no | D_WC |
| 4 | WS | document will-save | yes | yes | yes | no | D_WS |
| 5 | DS | document did-save | yes | yes | yes | no | D_DS |
| 6 | WP | document will-print | yes | yes | yes | no | D_WP |
| 7 | DP | document did-print | yes | yes | yes | no | D_DP |
| 8 | PageO | page open | yes | yes | yes | no | D_PageO |
| 9 | PageC | page close | yes | yes | yes | no | D_PageC |
| 10 | E | field mouse enter | yes | yes | yes | no | D_E |
| 11 | X | field mouse exit | yes | yes | yes | no | D_X |
| 12 | D | field mouse down | yes | yes | yes | no | D_D |
| 13 | U | field mouse up | yes | yes | yes | no | D_U |
| 14 | Fo | field focus | yes | yes | yes | no | D_Fo |
| 15 | Bl | field blur | yes | yes | yes | no | D_Bl |
| 16 | K | field keystroke | no | yes | yes | no | D_K; typed text reached the field (`probe='ab'`) |
| 17 | V | field validate | no | yes | yes | no | D_V |
| 18 | F | field format | no | no signal | none observable | no | unchanged |
| 19 | C | field calculate | no | no signal | none observable | no | unchanged |
| 20 | A | push-button action | yes | yes | yes | no | D_A |

Counts: 20 markers; 15 required (rows 2–15 and 20); 17 delivered (the 15 plus K and V); 3 without signal (Names, F, C). Environment A delivers nothing by design. Source: `test-results/windows-repair/s2-linux.txt` lines for environments A, B, C.
Not covered: the 3 undelivered markers show only "unchanged", not "fired and blocked".

## 5. Build discrepancy
Platform.Windows compiles on Linux (`dotnet build ... --no-incremental -c Release`, Ubuntu 24.04.5, SDK 10.0.115, exit 0). The WPF App does not (NETSDK1100). Log: `test-results/windows-repair/build-log.txt`.
