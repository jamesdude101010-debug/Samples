# Velorin UI redesign: status

Not yet compiled or run on Windows.

Done: light/dark/system themes, button styles, download table with progress bars, Options side navigation,
Download Status tabs, shared window styling on dialogs, browser popup (rendered in headless Chromium only).

Not done: main window chrome, sidebar, toolbar grouping, search field, menus and column headers, custom form controls,
dialog-by-dialog layout, dialog and theme animations, installer presentation, screenshots, new tests.

To test
1. `dotnet build SwiftFetch.Windows.sln`
2. `dotnet test tests/SwiftFetch.Engine.Tests`, then run tests/SwiftFetch.App.UiSmoke
3. Options: change theme, press OK, reopen every dialog; use arrow keys on the side navigation.
4. Start, pause, fail and complete a download; check the Status column.
