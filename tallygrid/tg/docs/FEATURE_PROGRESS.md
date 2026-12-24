# Feature progress
## Custom number formats (Format > Number > Custom number format…)
Implementation: COMPLETED for number patterns (0 # , . % literals, positive;negative;zero). Date patterns: NOT STARTED.
Files: shared/format.ts, shared/format.test.ts, server/ops.ts, web/src/Editor.tsx, web/src/files.ts. No database migration.
Verification: typecheck, `npm test` (103 passed), `npm run build:web` on Linux. Browser UI, XLSX round-trip of a custom format, and Windows: NOT VERIFIED.
The decimal-places buttons do not change a custom pattern.

## Isolated XLSX import
Implementation: COMPLETED (parsing in a throwaway Web Worker, 60 s limit). Files: web/src/xlsx.worker.ts, safeXlsx.ts, safeXlsx.test.ts, panels.tsx.
Verification: typecheck, `npm test` (105 passed), build; built worker parsed a small XLSX in headless Chromium. Full Import dialog and Windows: NOT VERIFIED.
