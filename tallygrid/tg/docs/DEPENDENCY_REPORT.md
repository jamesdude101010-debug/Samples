# Dependency report

## Independent update - 24 December 2026

The previous `xlsx-js-style@1.2.0` package bundled SheetJS 0.18.5 and was vulnerable to the two reported SheetJS CVEs. It was removed from `package.json` and `package-lock.json`.

The final XLSX implementation uses `exceljs@4.4.0` with tested package-manager overrides:

- `unzipper@0.12.5`
- `uuid@11.1.1`
- `archiver@7.0.1`
- `fast-csv@5.0.2`
- `glob@15.0.10`
- `minimatch@11.0.22`

Verification:

- `npm ci`: PASS
- `npm audit`: 0 vulnerabilities
- `npm outdated`: no outdated direct packages
- Typecheck: PASS
- Unit tests: 106/106 PASS
- Production build: PASS
- XLSX and custom-format focused tests: PASS
- Browser feature suite: 27/27 PASS
- Custom-format browser workflow: PASS

The SheetJS CVE-2023-30533 and CVE-2024-22363 findings no longer apply to the final XLSX implementation. ExcelJS parsing remains isolated in a disposable worker with a 60-second timeout.
