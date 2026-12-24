# Tallygrid Windows QA Final Report

## Executive summary

The dependency and unit-test baseline is clean on Windows. PostgreSQL 18.4, the Tallygrid application server, host/LAN HTTP access, XLSX round-trip behavior, supervised crash recovery, 106 unit tests, 27 browser feature checks, custom-format browser checks, and a one-PC two-browser LAN simulation were verified against disposable PostgreSQL data. The physical two-computer LAN test is outside the requested one-PC scope.

## Dependency cleanup

| Package | Previous | Current | Reason | Status |
|---|---:|---:|---|---|
| xlsx-js-style / SheetJS 0.18.5 | 1.2.0 / 0.18.5 | Removed | Reported prototype-pollution and ReDoS CVEs | Replaced by ExcelJS |
| exceljs with patched transitives | 4.4.0 | 4.4.0 with overrides | Maintained XLSX implementation with patched unzipper, uuid, archiver and glob chain | PASS |
| vite | 8.4.5 | 8.4.6 | Latest patch update | PASS |
| esbuild | 0.28.2 | 0.28.2 | Postinstall script verified and approved | PASS |

`npm ci`: PASS, 232 packages, 0 vulnerabilities. `npm audit`: PASS, 0 vulnerabilities. `npm outdated`: no outdated direct packages found. The old `xlsx-js-style`, `inflight`, `lodash.isequal`, `rimraf`, `fstream` and old `uuid` packages are absent.

## Windows environment

- Windows: Windows 11 Pro 10.0.26300.10248
- Node.js: 26.13.1
- npm: 11.20.0
- PostgreSQL: 18.4
- PowerShell: 5.1.26100.10248
- PowerShell 7: NOT INSTALLED
- Chrome: 159.0.8154.113
- Edge: 159.0.4402.78
- C: 42.8 GB free

## Test results

| Test | Result | Environment | Evidence |
|---|---|---|---|
| npm ci | PASS | Windows | Clean lockfile installation |
| npm audit | PASS | Windows | 0 vulnerabilities |
| npm run typecheck | PASS | Windows | TypeScript 7 no errors |
| npm test | PASS | Windows | 106/106 Vitest tests |
| npm run build:web | PASS | Windows | 2267 modules transformed |
| XLSX round trip | PASS | Windows | Formula, merge and fill color regression test |
| Host server health | PASS | Windows | HTTP 200 at localhost:8000 |
| LAN-IP server health | PASS | Windows | HTTP 200 at 10.10.1.34:8000 |
| Windows browser login page | PASS | Chrome and Edge | Tallygrid login and controls rendered |
| Crash recovery | PASS | Windows supervisor | Killed server PID; supervisor restarted and health recovered |
| Browser feature suite | PASS | Windows + disposable PostgreSQL | 27/27 feature checks |
| Custom number-format browser workflow | PASS | Windows + disposable PostgreSQL | Pattern, decimal adjustment, date rejection and reload |
| One-PC LAN simulation | PASS | Windows + two browser sessions | Live edit, sharing, permissions, reconnect, refresh and exports |
| Physical two-computer LAN | NOT REQUIRED | Windows | Outside requested one-PC scope |
| PowerShell 7 setup testing | NOT RUN | Windows | PowerShell 7 is not installed |

## Database and data safety

- Existing `.env` preserved.
- Existing database preserved.
- Existing administrator account preserved.
- Existing user data was not recreated or deleted.
- PostgreSQL data files and backups were not modified by destructive testing.
- PostgreSQL now listens only on 127.0.0.1 and ::1.
- Tallygrid application traffic remains on 0.0.0.0:8000 behind the existing Private/Domain firewall rule.

## Remaining issues

- PowerShell 7 is not installed.
- Physical two-computer LAN testing is outside the requested one-PC scope.
- The build reports only existing large-chunk and Lucide `"use client"` warnings.

## Final verdict

**READY FOR NEXT DEVELOPMENT PHASE**

## Git

- Starting branch: main
- Starting commit: 837c462
- Unrelated `tallygrid/google_sheets_preview/` directory remains untracked and untouched.
