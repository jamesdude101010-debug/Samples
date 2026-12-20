# Printing — manual checklist (Windows)

Nothing in this list has been run. Phase 2G was written and tested on Linux without a printer; the Windows printing code (System.Printing, the dialog window, the job thread) has **not been compiled**. Tick a box only after you have seen the result with your own eyes, and write down the printer and driver.

Setup: `powershell -ExecutionPolicy Bypass -File .\build\verify-windows.ps1`, then `.\build\stage-viewer.ps1`, then start `artifacts\viewer\PocketPDF.exe`. Use only trusted test PDFs (`tests\fixtures\pdf\*`, `tests\fixtures\encrypted\*`).

Record: Windows version ____  Printer ____  Driver ____  Date ____

## A. Entry points and basic flow
- [ ] A1. No document open: File > Print… is greyed, the toolbar Print button is greyed, Ctrl+P does nothing.
- [ ] A2. Open `multi-page.pdf`; once the page appears, Print is enabled in all three places (File menu, toolbar, Ctrl+P).
- [ ] A3. While a tab is still "Opening", or showing a password card or an error card, Print is greyed.
- [ ] A4. Ctrl+P opens the dialog over the main window. The main window cannot be used until the dialog closes (it is modal). The dialog itself stays responsive while printers load.
- [ ] A5. Esc, the Close button and the window's X all close the dialog without printing.
- [ ] A6. Themes: the dialog is readable in Light, Dark and High Contrast.
- [ ] A7. Keyboard only: Tab reaches every control with a visible focus; Enter on Print prints.

## B. Microsoft Print to PDF (no paper needed)
- [ ] B1. Printer list contains "Microsoft Print to PDF"; the Windows default printer is selected first.
- [ ] B2. Print all pages of `multi-page.pdf`. Windows asks where to save. The saved file opens in PocketPDF and has the same number of pages, readable text, correct orientation.
- [ ] B3. In the Save window choose Cancel: PocketPDF shows "Sent to…" (it cannot tell) and no file is created. Record what happened.
- [ ] B4. Printing the same document twice in a row works.
- [ ] B5. Pages: current page only, range `2-3`, odd, even — the saved file has exactly those pages in order.
- [ ] B6. Paper A4, Letter, Legal, A3: only sizes the driver lists appear; the saved file's page size matches.
- [ ] B7. Landscape and portrait; Automatic follows the first printed page.
- [ ] B8. Scaling: Fit enlarges a small page; Actual size leaves it 100% (a big page is cut at the edge and the preview says so); Shrink oversized leaves small pages alone and shrinks big ones.
- [ ] B9. "Turn pages to fit the paper": a landscape page on portrait paper prints larger and turned when on, upright when off.

## C. Physical printer
- [ ] C1. A real printer prints exactly the selected pages. Margins: nothing important is cut off with Fit; the grey edge in the preview roughly matches the printer's real unprintable edge (the margin is one value taken from the driver for its current paper, an approximation).
- [ ] C2. Copies 3, Collate on: pages come out 1,2,3,1,2,3,… Collate off: 1,1,1,2,2,2,…
- [ ] C3. Two-sided (long edge and short edge) on a duplex printer: the flip direction is correct. On a printer without duplex the control is not shown.
- [ ] C4. Color vs Grayscale on a color printer: grayscale comes out without color. On a black-and-white printer the control is not shown.
- [ ] C5. Paper sizes the printer lacks are not offered. A3 only on printers that list it.
- [ ] C6. A printer that is switched off or offline: it is listed with a warning, the dialog does not freeze, and printing to it ends with a plain message, not a hang or a crash.
- [ ] C7. Unplug the printer (or stop the Print Spooler service) while the dialog is open, then Print: a plain error appears and the dialog stays usable.
- [ ] C8. Printer out of paper / jam while printing: the job waits in the Windows queue (that is Windows behaviour); PocketPDF is not blocked.
- [ ] C9. No printers installed (remove all, or use a clean VM): the dialog says so and offers Refresh; Print stays disabled.

## D. Preview
- [ ] D1. The preview shows the first selected page on the chosen paper and changes within about a second of each change (paper, orientation, scaling, centering, page range).
- [ ] D2. Previous/Next steps through the selected pages only.
- [ ] D3. Typing in the page range box stays responsive; an invalid range shows a message and hides the preview; no freeze.
- [ ] D4. A 500+ page document: opening the dialog and changing settings stays responsive and memory in Task Manager does not climb with the page count.

## E. Page ranges and validation
- [ ] E1. `1-3, 7, 10-` and `-4` work. `5-2`, `0`, `99`, `abc`, an empty box and a very long text each show a clear message and disable Print.
- [ ] E2. Copies: 0, -1, text and a number above the printer's limit are refused with a message.

## F. Large documents and cancelling
- [ ] F1. Print 100+ pages to Microsoft Print to PDF: progress shows "Sending page n of N"; the dialog stays responsive.
- [ ] F2. Press Cancel printing mid-way: it stops within a few pages, the dialog stays open with "Printing was cancelled", and the job is gone from the Windows print queue (Settings > Printers & scanners > the printer > Open print queue). Record if a job is left behind.
- [ ] F3. Close the dialog with X during a job: the job is cancelled first.
- [ ] F4. Kill `PocketPDF.Worker.exe` in Task Manager during a print job: a plain "PDF engine stopped, nothing was printed" message; PocketPDF stays running; reopening the document and printing works.

## G. Tabs and encrypted documents
- [ ] G1. Two tabs open: Print from tab 1 prints tab 1's pages; switch to tab 2 and print: tab 2's pages. Title of the dialog names the right file.
- [ ] G2. Open `tests\fixtures\encrypted\user-aes256.pdf` (password `user-pass-256`): Print is disabled on the password card and enabled after unlocking; the printout has the content. (Owner-password restrictions such as "no printing" are NOT enforced or reported by PocketPDF.)
- [ ] G3. The password does not appear in the dialog, the Windows print queue document name, or `%LOCALAPPDATA%` logs (search the log folder for the password text).

## H. Regression after printing
- [ ] H1. After printing: zoom, rotate, thumbnails, bookmarks, search, tab switching and closing all still work.
- [ ] H2. Exit PocketPDF during a job (only possible by closing the dialog first): no leftover `PocketPDF.Worker.exe`.
