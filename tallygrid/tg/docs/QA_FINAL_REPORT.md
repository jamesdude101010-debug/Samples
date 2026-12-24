# Tallygrid Independent QA Final Report

Date: 24 December 2026

## A. Environment

- Windows 11 Pro build 26300
- Node.js 26.13.1
- npm 11.20.0
- PostgreSQL 18.4
- PowerShell 5.1.26100.10248
- Chrome 159.0.8154.113
- Edge 159.0.4402.78

## B. Test Results

| Test | Result | Evidence |
|---|---|---|
| npm ci | PASS | 231 or 232 package clean install succeeded after lockfile cleanup |
| npm audit | PASS | 0 vulnerabilities |
| npm outdated | PASS | No outdated direct packages reported |
| npm run typecheck | PASS | No TypeScript errors |
| npm test | PASS | 111/111 Vitest tests |
| npm run build:web | PASS | 2267 modules transformed |
| XLSX focused round trip | PASS | ExcelJS values, formulas, merges and custom formats |
| Browser feature suite | PASS | 27/27 checks on disposable PostgreSQL |
| Custom number-format browser workflow | PASS | Pattern application, decimal adjustment, reload persistence and date-pattern rejection |
| Edge browser smoke | PASS | Login, document editing and format-menu rendering |
| XLSX import browser workflow | PASS | Invalid, corrupt, oversized, repeated, formula, style, merge and custom-format cases |
| One-PC collaboration simulation | PASS | Live edits, sharing, presence, reconnect, refresh, export and revocation |
| Localhost and LAN-IP health | PASS | HTTP 200 |
| Supervisor crash recovery | PASS | Killed server process; supervisor restarted it and health recovered |
| Physical second-PC LAN | NOT REQUIRED | Scope is one physical PC |

## C. Security Audit

The previous `xlsx-js-style@1.2.0` package was removed. It bundled SheetJS 0.18.5, so CVE-2023-30533 and CVE-2024-22363 could apply to imported XLSX parsing. The worker was isolation only, not parser remediation.

The replacement is maintained ExcelJS 4.4.0, plus documented package-manager overrides for:

- unzipper 0.12.5
- uuid 11.1.1
- archiver 7.0.1
- fast-csv 5.0.2
- glob 15.0.10
- minimatch 11.0.22

The final lockfile passes `npm audit` with zero findings. Independent CVE identifiers for the removed SheetJS 0.18.5 package no longer apply to the XLSX implementation because SheetJS code is no longer bundled by the final package.

ExcelJS's browser and worker import remains isolated in a throwaway Web Worker with a 60-second timeout and success/failure/timeout termination.

## D. Custom Number Formats

- Positive, negative and zero sections verified in unit tests.
- Custom literals, thousands, percentages and decimal places verified.
- Date patterns remain unsupported and are rejected.
- Invalid patterns remain rejected.
- Decimal-place buttons now update custom patterns rather than doing nothing.
- Browser custom-format application and reload persistence passed.
- XLSX custom-format round-trip coverage passed.

## E. Remaining Issues

- PowerShell 7 is not installed.
- Large bundle warnings remain.
- Setup scripts need disposable-environment testing before full Windows setup claim.
- Excel compatibility remains intentionally limited; this report does not claim complete Excel compatibility.

## F. Final Verdict

**READY FOR NEXT DEVELOPMENT PHASE**

The final implementation passed clean install, security audit, unit tests, build, browser feature testing, one-PC collaboration testing, and custom-format browser testing on Windows. No critical unresolved defect was found.
