# Windows manual checklist

Run after `build\verify-windows.ps1` passes. Record Windows version, display resolution and scaling.
Mark each Pass, Fail or Not run. Use the files in tests\fixtures\pdf. **No item has been run yet.**

## Window and appearance
- [ ] 1. Main window opens centred, fully on screen, with no blank area or error.
- [ ] 2. No overlapping controls or clipped text on any sidebar page, at default and minimum size.
- [ ] 3. Every icon shows a sensible symbol, not an empty box. Taskbar and title-bar icon show.
- [ ] 4. Menus, submenus and context menus open and align correctly. Check marks line up (menu template changed).
- [ ] 5. Maximize, restore and resize. Close while maximized and reopen. Also: maximize, minimize, close from the taskbar, reopen (B07).
- [ ] 6. Scaling 100%, 125%, 150%, 200%: window fits above the taskbar and all pages can be reached (B01). Move between monitors with different scaling.
- [ ] 7. Close on a second monitor, disconnect it, reopen: window is visible.

## Themes
- [ ] 8. Light and Dark: text, menus, drop-downs, tooltips and scroll bars are readable.
- [ ] 9. Hover and press the blue Open button in both themes: text stays readable (B06). Hover other buttons: the effect is visible.
- [ ] 10. "Use Windows setting": change the Windows app mode while open; window and title bar follow.
- [ ] 11. High contrast: text, selection and focus are distinguishable.

## Navigation and panels
- [ ] 12. Every sidebar entry opens its page; unfinished tools say so. The selected entry is highlighted.
- [ ] 13. Hide and restore both panels from toolbar, View menu, Settings and shortcuts.
- [ ] 14. Resize both panels by mouse and arrow keys; restart; widths return.
- [ ] 15. At minimum width, drag one splitter, then widen the window: the other panel keeps its width (B05).
- [ ] 16. Swap the sidebar side, restart, check it stays.

## Files and tabs
- [ ] 17. Open File: picker appears; select several fixtures; Cancel changes nothing.
- [ ] 18. Each fixture behaves as listed in TEST_REPORT.md; no crash or freeze. Details panel is correct.
- [ ] 19. Drag one and several files from Explorer onto sidebar, page, tabs and toolbar. The overlay appears without distracting flicker (B11).
- [ ] 20. Drag out of the window quickly and press Esc during a drag: overlay disappears. Drag a folder and a .txt: clear message.
- [ ] 21. Open the same file twice (also with different letter case): one tab.
- [ ] 22. Open 15 or more files: tab strip scrolls and the selected tab stays visible. Switch and close tabs; close all.
- [ ] 23. "Open file location" works for paths with spaces, commas and non-English characters. "Copy file path" pastes correctly.

## Recent files and settings
- [ ] 24. Recents show name, path, size and date. Pin, unpin, remove, Open Recent menu all work, and after restart.
- [ ] 25. Delete a recent file on disk, restart: shows "Not found"; opening it explains.
- [ ] 26. Clear history asks first; No keeps the list; Yes empties it.
- [ ] 27. Change every setting, restart, confirm each. Test "Reopen documents" and the All Tools landing page.
- [ ] 28. Put invalid text in settings.json (copy it first), start: warning shown, app works.

## Keyboard and general
- [ ] 29. Keyboard only: all controls reachable with visible focus; Alt opens menus.
- [ ] 30. Ctrl+O, Ctrl+P (print; see docs/PRINTING_MANUAL_CHECKLIST.md), Ctrl+W, Ctrl+Shift+W, Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+B, Ctrl+Shift+B, Ctrl+comma, Alt+Home.
- [ ] 31. About dialog appears. Data and log folders open.
- [ ] 32. Starting a second copy shows "already running".
- [ ] 33. Open and close 100 tabs: the app stays responsive; note memory in Task Manager before and after.
- [ ] 34. Start with the network disabled: everything above still works.

## Bookmarks (outline) — manual checks on Windows

1. Open a PDF with bookmarks, tick "Bookmarks" (or Ctrl+B): the tree appears; headings are readable, long titles are cut with "…" and show the full title in a tooltip.
2. Expand and collapse with the arrows: the page does not change.
3. Click a bookmark (also a parent bookmark): the view goes to its page; Enter/Space on the selected entry does the same; arrow keys alone do not navigate.
4. Scroll the document: the highlighted bookmark follows the page; nothing jumps.
5. A PDF without bookmarks shows "This document has no bookmarks."; a heading-only bookmark does nothing when clicked.
6. Unicode titles (accents, CJK, Arabic, emoji) display correctly; dark theme and high contrast are readable.
7. Open two PDFs in tabs: each tab shows its own bookmarks; closing a tab leaves the other untouched.
8. Rendering, zoom, rotation, thumbnails and search still work with the panel open; no PocketPDF.Worker.exe remains after closing the app.

## Passwords and errors — manual checks on Windows (Phase 2F)
Fixtures: `tests\fixtures\encrypted\` (passwords are in `tests\fixtures\generate_encrypted_fixtures.py`: user-aes256 = `user-pass-256` or `owner-pass-256`; user-aes128 = `user-pass-128`; unicode-aes256 = `pässwörd-日本語`; owner-only-aes256 opens with no password) and `tests\fixtures\pdf\password-protected.pdf` (`pocketpdf-test`).
1. Open user-aes256.pdf: a "Password required" card appears with a hidden password box focused; the other tabs keep working.
2. Click Open with the box empty: it says to enter a password, nothing else happens.
3. Type a wrong password, Enter: "The password is not correct. Try again."; the box is empty and focused; the right password opens the document.
4. "Show" reveals the typed text and hides it again; Escape or Cancel shows "Document is locked" with "Enter password" and "Close tab" (both work).
5. Open two encrypted files in two tabs with different passwords: each asks for its own; a wrong password in one does not affect the other.
6. owner-only-aes256.pdf opens without any prompt. Unicode password works.
7. Open a corrupted file (corrupted-header.pdf): "Can't open this file" with Close tab (no Try again). A missing file: a single notice, repeated opens replace it.
8. Open a PDF held open by another program with exclusive access (e.g. copy it and open the copy in a tool that locks it): "File is in use"; after closing that tool, Try again opens it.
9. Remove read permission on a copy (Properties > Security): "Access denied".
10. End PocketPDF.Worker.exe in Task Manager while a document is open: the tab shows "The PDF engine stopped" and Try again recovers; other tabs show the same notice for their own documents and recover with Try again.
11. Close the app: no PocketPDF.Worker.exe remains.

## Command-line opening (Phase 2H) — manual checks on Windows

Use `artifacts\viewer\PocketPDF.exe` after `build\stage-viewer.ps1`. Test PDFs: `tests\fixtures\pdf\*`. Nothing here has been run.

1. [ ] Command Prompt: `PocketPDF.exe "C:\Path With Spaces\one-page.pdf"` opens one tab.
2. [ ] PowerShell: `& .\PocketPDF.exe "C:\Path With Spaces\one-page.pdf" "C:\Path With Spaces\multi-page.pdf"` opens two tabs; the last is selected.
3. [ ] Relative: from the fixtures folder run `& C:\...\PocketPDF.exe .\one-page.pdf` and `..\pdf\one-page.pdf`; each opens the file next to where you ran it, not next to the exe.
4. [ ] Names with comma, Unicode (copy a fixture to `日本語 レポート, 2026.pdf`, `Привет.pdf`, `résumé.pdf`) open correctly from both shells.
5. [ ] Explorer-style: drag a PDF onto `PocketPDF.exe` in Explorer; it opens (this is a launch with a path, not a file association).
6. [ ] No arguments: normal start, Home page.
7. [ ] With PocketPDF already open and another window focused, run the command again with one file: the existing window comes forward (or flashes if Windows refuses; note which) and a new tab opens; no second PocketPDF window or process remains (`Get-Process PocketPDF`).
8. [ ] Same with three files: three tabs. Same file again: no duplicate tab, the existing tab is selected.
9. [ ] Minimize PocketPDF, run the command: the window is restored.
10. [ ] Start PocketPDF and, within a second, run a second command with a file (e.g. `Start-Process .\PocketPDF.exe; Start-Sleep -Milliseconds 300; .\PocketPDF.exe .\one-page.pdf`): the file opens; it is not lost.
11. [ ] Missing file, a folder, a `.txt`, a renamed non-PDF, an empty `.pdf`, a corrupt PDF (`tests\fixtures\pdf\corrupted-*.pdf`): each gives a clear message naming only the file name; valid files in the same command still open.
12. [ ] `tests\fixtures\encrypted\user-aes256.pdf` from the command line: a password prompt in its tab (password `user-pass-256`); the password is not in any message or in the log.
13. [ ] A locked file (open it in another program with exclusive access) and a file without read permission: clear message, others still open.
14. [ ] Close the running PocketPDF while a second launch is sending (script a loop of launches and close the window): the launcher shows a message and exits with code 2 or 0; nothing hangs; no orphan `PocketPDF.Worker.exe`.
15. [ ] Run PocketPDF as administrator, then a normal launch with a file: the launcher reports that it could not reach the running instance (expected; note the wording).
16. [ ] A command with 200+ files (generate with PowerShell) stays responsive; the notification shows at most five problems and "…and N more".
17. [ ] Exit code: `$LASTEXITCODE` is 0 after a successful forward, 2 after a failed forward.
18. [ ] After all of the above: viewer, passwords, printing (Ctrl+P), tabs, drag and drop, recent files and settings still work.
