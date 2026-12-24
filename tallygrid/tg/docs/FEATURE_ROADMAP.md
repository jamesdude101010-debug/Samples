# Feature roadmap (first pass, from docs/checklist.md and screenshot-inventory.md; not a full code audit)
| P | Feature | Status | Missing / acceptance | Work needed |
|---|---|---|---|---|
| P1 | Replace XLSX library (bundled SheetJS 0.18.5) | COMPLETED | Replaced with ExcelJS 4.4.0 and patched transitive dependencies; verified audit and browser round trips | web/src/files.ts, dependency |
| P1 | Undo sheet operations | IMPLEMENTED, browser not verified | Deleted sheet restorable by Undo with cells and ranges | server/ops.ts, Editor; possible migration |
| P2 | Custom number formats | IMPLEMENTED | Number patterns done; date patterns missing | shared, web, server validation |
| P2 | Sort by colour, filter views | IMPLEMENTED: colour sort, filter, shared filter views | Sort/filter by fill or text colour | web, ops |
| P3 | Drag-move ranges, sheet grouping | PARTIAL: range move done, grouping missing | Mouse drag moves selection with undo | Grid, ops |
| P3 | Folders, templates, pivot tables, images | PARTIAL: templates, folders, basic pivot and pictures done; drawings missing | Needs separate specifications | web, server, migrations |
