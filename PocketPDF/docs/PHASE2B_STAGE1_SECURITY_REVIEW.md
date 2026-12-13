# Phase 2B Stage 1: security review of the corrective pass (2026-12-03)

The worker process and the job object are crash isolation and a resource limit. **They are not an operating-system security sandbox.**
PDFium stays in the worker only (N16 checks the host's loaded modules on Linux), in its no-V8 configuration. No network, telemetry or external service was added.

## What was reviewed and what was found

| Area | Finding | Action |
|---|---|---|
| Library loading | Hash was optional; check and load were separate file opens | Hash mandatory and validated; file held open with sharing denied across hash and load (Windows effect unverified) |
| Resource limiter | Optional; worker could run unlimited on Windows | Mandatory; worker verifies its own job before loading anything |
| Lifecycle | Disposal and start could leave pipe, process or job behind; unbounded gate wait | One tracked resource set, single release, bounded waits, tests L01-L13 |
| Memory budget | Negative reserves accepted; arithmetic could wrap | Strict validation with ceilings and overflow-safe sums |
| Request correlation / stale replies | Ids checked; pipe destroyed on failure | Unchanged, covered by W29, W30 |
| Framing | 64 KB cap checked before allocation; malformed JSON rejected | Unchanged, W01-W03 |
| Path validation | Worker requires absolute paths, no NUL | N11, N18 |
| Passwords | Never on the command line or in logs; not zeroed | W04, W21, N13; limitation recorded |
| PDF actions, URI, SubmitForm, Launch, JavaScript | No form environment, no action API, no host callbacks; protocol has five operations and answers carry no strings | W32, W33, N17 |
| Test hooks | Only with `--test-hooks`; flag is internal; all hook operations refused without it | W11, W34 |
| Child processes | Job limits active processes to one | Test WIN04 NOT RUN |
| Large render sizes | `RenderLimits` rejects NaN, infinity and overflow; nothing renders yet | W25 |

## Enforced versus intended

Enforced and executed on Linux: separate process; PDFium only in the worker; hash before load; mandatory limits in requests; bounded queues and waits; deterministic cleanup; refusal of unverified job state; refusal of test hooks in production.
Intended, not executed on Windows: memory limit, one-process limit, kill-on-close, die-on-unhandled-exception, pipe ACL, file-sharing hold.
Not restricted at all: file access, network access, registry, handle inheritance beyond .NET defaults (REVIEWED only), tokens. Proposals only: restricted token or AppContainer, UI restrictions.

## Residual risks
CVE-2026-130976 (INCONCLUSIVE, development use only); unexecuted Windows controls; assumed budget factors; passwords in managed memory; no fuzzing; a hostile same-user process is out of scope.


## Windows repair addendum
Hostile-PDF monitoring now uses per-worker job accounting with a positive control (WIN15-17); network and file access are not monitored dynamically (NOT VERIFIED). The worker is a Windows-subsystem executable (no console). Still not an OS sandbox; CVE-2026-130976 INCONCLUSIVE, release blocker.
