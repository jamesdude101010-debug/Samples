# Dependency report
No packages added, removed or upgraded. `npm ci` ran; `npm audit`: 0 vulnerabilities.
Finding: xlsx-js-style 1.2.0 bundles SheetJS 0.18.5, which npm audit does not flag. SheetJS before 0.19.3 (CVE-2023-30533, prototype pollution on crafted files) and before 0.20.2 (CVE-2024-22363, ReDoS) is affected. It reads imported files. Until replaced, import only trusted files. Maintenance status of replacements not yet checked.

Mitigation (no package change): imports are now parsed in a disposable worker, which keeps prototype pollution off the page and stops hung parses. The vulnerable code is still bundled; replacing it remains open.
