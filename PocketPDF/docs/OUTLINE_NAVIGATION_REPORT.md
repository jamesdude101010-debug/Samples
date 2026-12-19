# PDF outline (bookmark) navigation

Read-only bookmark tree in the viewer. CVE-2026-130976 stays INCONCLUSIVE and release-blocking; the PDFium binary and pin are unchanged.

## Flow
PDFium (worker process only) → `PdfiumEngine.GetOutlineChunk` copies bookmarks into managed values → `outline` worker operation (slices of parallel arrays: depths, pages, titles) → `PdfWorkerClient.GetOutlineAsync` validates every slice and rebuilds the tree (`OutlineLimits.BuildTree`, no recursion) → `PdfViewerViewModel` (`OutlineState`, `OutlineRoots`, active section, `RetryOutlineCommand`) → `PdfViewerView.xaml` panel. A click calls the existing `GoToPage`; there is no second navigation path.

## PDFium functions (fpdf_doc.h, present in the pinned build)
`FPDFBookmark_GetFirstChild(doc, bookmark)` (null bookmark = first top-level), `FPDFBookmark_GetNextSibling(doc, bookmark)`, `FPDFBookmark_GetTitle(bookmark, buffer, length)` (UTF-16LE, size in bytes including terminator; null buffer asks for the size), `FPDFBookmark_GetDest(doc, bookmark)`, `FPDFDest_GetDestPageIndex(doc, dest)` (-1 = none). Existence was confirmed with `nm -D` on the Linux build and they are required exports at engine start. **No action function is imported**; test W32 (exact import list + ban list) and O15 enforce this.

## Limits and safety
10,000 entries, 32 levels, 200 characters per title, 40,000 native node visits per walk, slices of at most 40,000 estimated JSON bytes (frame limit is 64 KiB; worst case checked by test O13). Iterative traversal, visited-node set against loops, titles larger than 8 KiB shown empty, control characters removed. Over-limit outlines are cut and flagged `Truncated`, never rejected. A malformed answer from the worker is a protocol error (worker restarted), exactly like search.
Protocol additions: op `outline`; request `OutlineStart`; response `OutlineDepths/Pages/Titles/Next/Total`. Titles are display text only (no plain string field was added to the response, and W33 still holds).

## Behaviour differing from common readers
Heading-only bookmarks are kept visible but inert. Web-link and launch bookmarks are shown inert (never opened). Titles longer than 200 characters are shortened. Active section is derived from the current page only.

## Tests (actually run, Linux)
Main suite 257/257 (new: O01–O16 model/protocol/XAML-contract, V32–V42 view model). Native suite with real Linux PDFium 43/43 (new: N40–N47: none, nested+Unicode, missing/invalid/URI/GoTo destinations, 3,000 entries over many slices, more than the limit, 60 levels, looping chain, closed document). Evidence: `test-results/outline/`.
**NOT VERIFIED:** WPF compile of the new XAML/code-behind, any on-screen behaviour, Windows PDFium, packaging. Commands: `build\verify-windows.ps1`, `build\stage-viewer.ps1`, then `docs/MANUAL_CHECKLIST.md` (Bookmarks section).
