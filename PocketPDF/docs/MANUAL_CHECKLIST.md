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
- [ ] 30. Ctrl+O, Ctrl+W, Ctrl+Shift+W, Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+B, Ctrl+Shift+B, Ctrl+comma, Alt+Home.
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
