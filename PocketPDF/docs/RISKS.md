# Risk register
| ID | Risk | Likelihood | Impact | Response | Check |
|---|---|---|---|---|---|
| R1 | No Windows build/run path | Certain until resolved | Blocks Phase 1 verification | CI runner or your PC | S1 |
| R2 | Engine handoffs lose content | High | Data loss | One-writer revisions, preservation tests, backups | S4 |
| R3 | Text editing fidelity below expectations | High | Core expectation missed | Line-level scope, font notices | S6 |
| R4 | Redaction leaks data | Medium | Severe | Raster mode first, leak corpus, honest report | S8 |
| R5 | Signing without library incremental support | High | Broken signatures | Own writer; block unsafe cases; independent validation | S7 |
| R6 | Native parser vulnerability or crash | Medium | Severe | Worker, limits, sandbox work, patched releases. No auto-update means users can stay on old versions | S3 |
| R7 | PDF-to-Office quality | High | User dissatisfaction | Preview, stated limits, corpus | Phase 7 |
| R8 | LibreOffice size, security, fidelity | Medium | Large package or poor output | Optional add-on, hardened profile | Phase 7 |
| R9 | A dependency changes licence or stalls | Medium | Rework | Pin, adapters, build check | Every release |
| R10 | Large or complex files exhaust memory | Medium | Crash | Virtualisation, cache budget, job limits | Phases 2, 10 |
| R11 | Scope outruns capacity | High | Unfinished tools | Phase gates; hide unfinished work | Every phase |
| R12 | Trademark or look-and-feel complaint | Low-Medium | Rename/redesign | Own name, icons and visual design | Before release |
| R13 | Windows 10 ageing | Certain | Shrinking vendor support | Reassess at release | Phase 11 |
| R15 | Pinned PDFium misses security fixes | High over time | Severe | Re-check advisories and update before every release; confirm CVE-2026-130976 | 2B, every release |
| R16 | Wrong hand-written native signature | Medium | Crash or memory corruption | Small surface, CULong, tests on Windows | 2B |
| R17 | Native binary supply chain (unsigned DLL; attestation verified 2026-12-02) | Low-Medium | Severe | Pin hash, fail build on mismatch | 2B |
| R14 | Recovery data, thumbnails or index expose content | Medium | Privacy breach | Protection, opt-in, clearing | Phases 1-3 |

## Phase 2B Stage 1
Unexecuted Windows job-object path; unlimited start window; unresolved CVE-2026-130976 on the pinned binary (development use only).

## Stabilization (2026-12-02)
| Risk | State |
|---|---|
| CVE-2026-130976 in the pinned PDFium | Open, release blocker |
| Windows behaviour never observed | Open: job object, ACL, DLL load, kill-on-close |
| Budget factors are assumptions | Open until measured on Windows with real large PDFs |
| Cancellation kills the worker | Accepted for now; documented |
| Original 4 GiB vs 1 GiB inconsistency | Closed by `WorkerLimits.Validate` and tests W22-W24 |

## Corrective pass 2026-12-03
Open: Windows enforcement unexecuted; start-to-job window (guarded by worker-side verification); assumed budget factors; CVE. Closed on Linux: optional hash, optional limiter, incomplete cleanup, negative-reserve validation.


Security gate 2026-12-04: R15 and CVE-2026-130976 unchanged (INCONCLUSIVE, release blocker); see docs/PHASE2B_SECURITY_GATE_DECISION.md.
