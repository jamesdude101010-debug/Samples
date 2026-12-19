# Phase 2F — password-protected PDFs and error handling

CVE-2026-130976 remains INCONCLUSIVE and release-blocking; PDFium binary and SHA-256 pin unchanged; no JavaScript, URI or process execution added.

## What existed
An inline password box (no show/hide, cancel or empty-password handling), a combined "password needed or wrong" engine code, one generic "unreadable" file error, per-tab failure card with Reopen for engine crashes, non-modal aggregated notices for files that fail the pre-check.

## What changed
- **Engine/protocol:** `PasswordRequired` vs `PasswordIncorrect` (engine knows whether a password was supplied); new codes `FileLocked`, `AccessDenied`, `TooManyPages` (appended to the enum); `DocumentLimits` (50,000 pages, 512-character passwords, no NUL); host and worker both validate passwords; the host closes and rejects a document with an impossible page count. The password goes to PDFium in a native UTF-8 buffer that is wiped and freed immediately (the marshaller's unwipeable copy is gone).
- **Viewer logic:** empty submit stays at the prompt without calling the engine; one submission at a time; Cancel → "Locked" state with Enter password / Close tab; `CloseCommand`/`CloseRequested` closes the tab; `MessageTitle`; Try again only for retryable codes (file in use, access, busy, crash, timeout ...); titles and plain messages for every code.
- **UI:** one card for opening, password, locked and failure states (existing theme brushes/styles): password box with Show toggle, Cancel/Open, Escape cancels, focus returns after a wrong password, fields cleared on submit and on leaving the prompt.
- **Tests:** fixtures `tests/fixtures/encrypted/` (+ generator) made with qpdf: AES-256 user≠owner, owner-only, AES-128, Unicode password.

## Tests actually run (Linux)
Main suite 270/270 (new: P01–P11, X01–X02). Native suite with real Linux PDFium 51/51 (new: N50–N57; N04 and N18 were deliberately updated for the new, more precise codes: N04 now expects PasswordRequired then PasswordIncorrect; N18 also accepts AccessDenied for a folder). Evidence: `test-results/phase2f/`.
**NOT VERIFIED:** WPF compile/appearance, Windows file-lock and permission behaviour, Windows PDFium, real worker kill from Task Manager, packaging.

## Not done / limits
Password cannot be wiped from managed strings (see KNOWN_ISSUES). No modal dialog (inline card by design: other tabs stay usable). Owner restrictions (print/copy) are not enforced or displayed.
