# Tallygrid Windows QA Final Report

## Executive summary

The dependency and unit-test baseline is clean on Windows. PostgreSQL 18.4, the Tallygrid application server, host/LAN HTTP access, XLSX round-trip behavior, supervised crash recovery, 27 browser feature checks, and a one-PC two-browser LAN simulation were verified against disposable PostgreSQL data. The physical two-computer LAN test is outside the requested one-PC scope.

## Dependency cleanup

| Package | Previous | Current | Reason | Status |
|---|---:|---:|---|---|
| exceljs / unzipper / uuid chain | 4.4.0 / 0.10.14 / 8.3.2 | Removed | Zip-slip and uuid advisories plus deprecated transitive chain | Replaced by xlsx-js-style |
| xlsx-js-style | Not present | 1.2.0 | XLSX import/export with style support and no audited vulnerabilities | PASS |
| vite | 8.4.5 | 8.4.6 | Latest patch update | PASS |
| esbuild | 0.28.2 | 0.28.2 | Postinstall script verified and approved | PASS |

`npm ci`: PASS, 168 packages, 0 vulnerabilities. `npm audit`: PASS, 0 vulnerabilities. `npm outdated`: no outdated direct packages found. Deprecated `inflight`, `lodash.isequal`, `rimraf`, `fstream` and `uuid` packages are no longer in the dependency tree. A maintained `glob@14.0.9` remains transitive to `@fastify/static`.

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
| npm ci | PASS | Windows | 168 packages, zero vulnerabilities |
| npm audit | PASS | Windows | 0 vulnerabilities |
| npm run typecheck | PASS | Windows | TypeScript 7 no errors |
| npm test | PASS | Windows | 101/101 Vitest tests |
| npm run build:web | PASS | Windows | 2268 modules transformed |
| XLSX round trip | PASS | Windows | Formula, merge and fill color regression test |
| Host server health | PASS | Windows | HTTP 200 at localhost:8000 |
| LAN-IP server health | PASS | Windows | HTTP 200 at 10.10.1.34:8000 |
| Windows browser login page | PASS | Chrome and Edge | Tallygrid login and controls rendered |
| Crash recovery | PASS | Windows supervisor | Killed server PID; supervisor restarted and health recovered |
| Browser feature suite | PASS | Windows + disposable PostgreSQL | 27/27 feature checks |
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

**READY FOR ONE-PC WINDOWS ACCEPTANCE TESTING**

## Git

- Starting branch: main
- Starting commit: 837c462
- Unrelated `tallygrid/google_sheets_preview/` directory remains untracked and untouched.
