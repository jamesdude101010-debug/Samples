# Tallygrid Test Results Report

Date: 24 December 2026

## Summary

Tallygrid passed the dependency, typecheck, unit-test, and production-build checks on Windows.

Final verdict: **READY FOR NEXT DEVELOPMENT PHASE**

## Environment

| Item | Result |
|---|---|
| Windows | Windows 11 Pro, build 26300 |
| Node.js | 26.13.1 |
| npm | 11.20.0 |
| PostgreSQL | 18.4 |
| PowerShell | 5.1.26100.10248 |
| PowerShell 7 | Not installed |
| Chrome | 159.0.8154.113 |
| Edge | 159.0.4402.78 |
| Free disk space | Approximately 42.8 GB |

## Test Results

| Test | Result | Evidence |
|---|---|---|
| `npm ci` | PASS | Clean lockfile installation; no vulnerabilities |
| `npm audit` | PASS | 0 vulnerabilities |
| `npm outdated` | PASS | No outdated direct packages found |
| `npm run typecheck` | PASS | No TypeScript errors |
| `npm test` | PASS | 111 tests passed |
| `npm run build:web` | PASS | 2267 modules transformed |
| XLSX round trip | PASS | Value, formula, merge, and fill-color regression coverage |
| Host server health | PASS | HTTP 200 from `http://localhost:8000/api/health` |
| LAN-IP server health | PASS | HTTP 200 from `http://10.10.1.34:8000/api/health` |
| Windows browser login page | PASS | Rendered in Chrome and Edge |
| Browser feature suite | PASS | 27/27 checks passed against a disposable PostgreSQL database |
| Custom format browser workflow | PASS | Pattern application, decimal adjustment, date rejection and reload persistence |
| Edge browser smoke | PASS | Login, document editing and format-menu rendering |
| XLSX import browser workflow | PASS | Valid, invalid, corrupt, oversized, repeated, formula, style, merge and custom-format cases |
| One-PC LAN simulation | PASS | Two isolated browser sessions passed live edit, share, permission, reconnect, export, and refresh checks |
| Supervisor crash recovery | PASS | Killed server process; supervisor restarted it and health returned |
| PostgreSQL network isolation | PASS | Listening only on `127.0.0.1:5432` and `::1:5432` |
| Physical two-computer LAN test | NOT REQUIRED | Scope is limited to one-PC operation |
| PowerShell 7 testing | NOT RUN | PowerShell 7 is not installed |

## Dependency Cleanup

The vulnerable `xlsx-js-style@1.2.0` package was removed. ExcelJS 4.4.0 is used with tested transitive overrides for unzipper, uuid, archiver, glob and minimatch. `npm audit` reports 0 vulnerabilities.

## Database and Data Safety

- The existing `.env` was preserved.
- The existing PostgreSQL database was preserved.
- The existing administrator account was preserved.
- Existing user data was not recreated or deleted.
- PostgreSQL data files and backups were not modified by destructive testing.
- PostgreSQL is no longer exposed on LAN interfaces.

## Remaining Issues

1. PowerShell 7 is not installed.
2. The build retains large-bundle and Lucide module-directive warnings.
3. Setup and management scripts require additional testing in disposable environments.

## Final Verdict

**READY FOR NEXT DEVELOPMENT PHASE**

The Windows dependency, unit-test, build, host server, LAN-IP HTTP, database isolation, browser rendering, and crash-recovery checks passed. A second physical computer is outside the requested one-PC acceptance scope.
