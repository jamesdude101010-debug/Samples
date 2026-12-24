# Tallygrid Windows QA Final Report

Date: 25 December 2026

## Executive summary

The actual Windows pass completed clean installation, typecheck, 124 Vitest tests, production build, npm audit, PostgreSQL connection/migration verification, supervisor start/stop and host/LAN HTTP checks. Chrome registration/login, basic editing and folder behavior passed, and all eight templates created named documents. Most advanced browser workflows remain NOT RUN; no prior Linux/browser claim is counted as a Windows pass.

## 25 December Windows verification

| Check | Result |
|---|---|
| `npm ci` | PASS |
| `npm run typecheck` | PASS |
| `npm test` | PASS: 124/124 |
| `npm run build:web` | PASS |
| `npm audit` | PASS: 0 vulnerabilities |
| Real PostgreSQL migration state | PASS: 009_folders.sql applied |
| Start/restart scripts | PASS |
| Localhost and LAN-IP HTTP | PASS |
| Chrome account/login/editing | PASS |
| All eight templates created | PARTIAL: edit/reload/checkbox assertions pending |
| Folders | PASS |
| Edge, XLSX, charts, pivots, images, drawings, grouping, tools, sorting, filter views, collaboration | NOT RUN |

Status totals: PASS 5, FAIL 0, PARTIAL 3, NOT RUN 22, BLOCKED 0.

## Dependency cleanup

| Package | Previous | Current | Reason | Status |
|---|---:|---:|---|---|
| xlsx-js-style / SheetJS 0.18.5 | 1.2.0 / 0.18.5 | Removed | Reported prototype-pollution and ReDoS CVEs | Replaced by ExcelJS |
| exceljs with patched transitives | 4.4.0 | 4.4.0 with overrides | Maintained XLSX implementation with patched unzipper, uuid, archiver and glob chain | PASS |
| vite | 8.4.5 | 8.4.6 | Latest patch update | PASS |
| esbuild | 0.28.2 | 0.28.2 | Postinstall script verified and approved | PASS |

`npm ci`: PASS, 231 packages, 0 vulnerabilities. `npm audit`: PASS, 0 vulnerabilities. `npm outdated`: no outdated direct packages found. The old `xlsx-js-style`, `inflight`, `lodash.isequal`, `rimraf`, `fstream` and old `uuid` packages are absent.

## Windows environment

- Windows: Windows 10 Pro 10.0.26300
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
| npm test | PASS | Windows | 124/124 Vitest tests |
| npm run build:web | PASS | Windows | 2273 modules transformed |
| XLSX round trip | NOT RUN | Windows browser | No XLSX browser round trip was completed in this pass |
| Host server health | PASS | Windows | HTTP 200 at localhost:8000 |
| LAN-IP server health | PASS | Windows | HTTP 200 at 192.168.100.251:8000 |
| Windows browser login page | PASS | Chrome | Disposable account login and controls rendered |
| Edge browser workflow | NOT RUN | Edge | Installed, not exercised |
| Browser feature suite | PARTIAL | Windows + real PostgreSQL | Login, editing and folders exercised; advanced features not run |
| Custom number-format browser workflow | NOT RUN | Windows | Not repeated in this pass |
| One-PC LAN simulation | NOT RUN | Windows | No separate browser session was used |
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

**PARTIAL WINDOWS QA PASS**

The build, automated tests and exercised Chrome workflows passed. A final release verdict requires completion of the remaining Windows tracker items.

## Git

- Project commit: `63688f2`
