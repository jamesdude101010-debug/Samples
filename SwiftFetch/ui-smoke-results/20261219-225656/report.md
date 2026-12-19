# SwiftFetch UI smoke test report

- Run: 2026-12-19 22:57:37
- Environment: Microsoft Windows 10.0.26300; .NET 8.0.34
- Result: **55 passed, 12 failed** of 67 checks

| # | Section | Check | Result | Detail |
|---|---|---|---|---|
| 1 | 1 Startup | main window is visible | PASS |  |
| 2 | 1 Startup | window fits the work area | PASS | 1180x720 in 1536x816 |
| 3 | 1 Startup | 5 top-level menus | PASS |  |
| 4 | 1 Startup | 12 toolbar buttons | PASS | 12 |
| 5 | 1 Startup | 8 list columns | PASS |  |
| 6 | 1 Startup | status bar text | PASS | No downloads |
| 7 | 1 Startup | download list is empty at start | PASS |  |
| 8 | 2 Menus and toolbar | step completed without exception | **FAIL** | XamlParseException: Cannot find non-neutral culture related to 'en-us'. |
| 9 | 3 Add URL input validation | Add URL dialog opens from the menu | PASS |  |
| 10 | 3 Add URL input validation | dialog is owned by and centred on the main window | PASS |  |
| 11 | 3 Add URL input validation | invalid text is rejected inline | PASS | Please enter a valid http:// or https:// address. |
| 12 | 3 Add URL input validation | ftp:// is rejected inline | PASS |  |
| 13 | 3 Add URL input validation | login fields disabled until 'Use authorization' is ticked | PASS |  |
| 14 | 3 Add URL input validation | login fields enable when ticked | PASS |  |
| 15 | 3 Add URL input validation | empty login is rejected when authorization is ticked | PASS | Please enter a login. |
| 16 | 3 Add URL input validation | Cancel closes the dialog and adds nothing | PASS |  |
| 17 | 4 Add URL real download | probe succeeded | PASS |  |
| 18 | 4 Add URL real download | file size displayed | PASS | 8.000  MB |
| 19 | 4 Add URL real download | resume support displayed | PASS |  |
| 20 | 4 Add URL real download | suggested name is 'setup.exe' | PASS |  |
| 21 | 4 Add URL real download | category preselected = Programs | PASS |  |
| 22 | 4 Add URL real download | default folder = <Downloads>\Programs | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\07c5130df1ca4d6c93b031fea094fa21\Downloads\Programs |
| 23 | 4 Add URL real download | 'Will be saved as' shows the target | PASS |  |
| 24 | 4 Add URL real download | step completed without exception | **FAIL** | InvalidOperationException: Cannot find non-neutral culture related to 'en-us'. |
| 25 | 5 Add URL failures | 404: probe reports failure | PASS |  |
| 26 | 5 Add URL failures | 404: readable message | PASS | The file was not found on the server (404). |
| 27 | 5 Add URL failures | 404: Cancel closes the dialog and adds nothing | **FAIL** |  |
| 28 | 5 Add URL failures | unreachable: readable message | **FAIL** | The file was not found on the server (404). |
| 29 | 5 Add URL failures | auth: server demands a login | **FAIL** | The file was not found on the server (404). |
| 30 | 5 Add URL failures | step completed without exception | **FAIL** | InvalidOperationException: Cannot find non-neutral culture related to 'en-us'. |
| 31 | 6 Duplicate names | name comes from Content-Disposition | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\07c5130df1ca4d6c93b031fea094fa21\Downloads\Documents\Quarterly Report.pdf |
| 32 | 6 Duplicate names | second download previews a numbered name | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\07c5130df1ca4d6c93b031fea094fa21\Downloads\Documents\Quarterly Report (1).pdf |
| 33 | 6 Duplicate names | both files exist, none overwritten | PASS |  |
| 34 | 6 Duplicate names | numbered copy has the right content | PASS |  |
| 35 | 7 Download later and File menu | Download Later adds a paused entry and opens no progress window | PASS |  |
| 36 | 7 Download later and File menu | entry is Paused | PASS | Paused |
| 37 | 7 Download later and File menu | File > Download Now is enabled for a paused download | PASS |  |
| 38 | 7 Download later and File menu | step completed without exception | **FAIL** | XamlParseException: Cannot find non-neutral culture related to 'en-us'. |
| 39 | 8 Stop, resume, delete | slow download is running | PASS | Downloading |
| 40 | 8 Stop, resume, delete | File > Stop Download stops it | PASS |  |
| 41 | 8 Stop, resume, delete | toolbar Resume restarts it | PASS |  |
| 42 | 8 Stop, resume, delete | toolbar Stop is enabled while downloading | PASS |  |
| 43 | 8 Stop, resume, delete | toolbar Stop stops it | PASS |  |
| 44 | 8 Stop, resume, delete | Downloads > Stop All stops everything | PASS |  |
| 45 | 8 Stop, resume, delete | a partial file exists while paused | PASS |  |
| 46 | 8 Stop, resume, delete | Delete asks what to do | PASS |  |
| 47 | 8 Stop, resume, delete | 'delete files' offered only when a finished file is selected | PASS |  |
| 48 | 8 Stop, resume, delete | row removed from the list | PASS |  |
| 49 | 8 Stop, resume, delete | partial file deleted | PASS |  |
| 50 | 8 Stop, resume, delete | 'delete files' is offered for a finished download | **FAIL** |  |
| 51 | 8 Stop, resume, delete | step completed without exception | **FAIL** | InvalidOperationException: 'Remove and delete files' is not visible |
| 52 | 9 Find, categories, About | Find dialog opens | PASS |  |
| 53 | 9 Find, categories, About | Find selects a matching row | PASS | Quarterly Report.pdf |
| 54 | 9 Find, categories, About | Find Next moves to the other match | PASS | Quarterly Report (1).pdf |
| 55 | 9 Find, categories, About | Help > About opens | PASS |  |
| 56 | 9 Find, categories, About | category 'Documents' shows only the two reports | PASS | Quarterly Report.pdf, Quarterly Report (1).pdf |
| 57 | 9 Find, categories, About | 'Finished' lists the completed downloads | **FAIL** |  |
| 58 | 9 Find, categories, About | View > Hide categories hides the pane | PASS |  |
| 59 | 9 Find, categories, About | menu label flips to 'Show categories' | PASS |  |
| 60 | 9 Find, categories, About | View > Show categories restores it | PASS |  |
| 61 | 10 Resize | minimum size keeps list and menu usable | PASS | list 672x353 |
| 62 | 10 Resize | menu bar spans the window | PASS |  |
| 63 | 10 Resize | large size: list grows with the window | PASS | 1307 |
| 64 | 11 Delete completed and Exit | File > Redownload replaces the entry and re-downloads | PASS |  |
| 65 | 11 Delete completed and Exit | Downloads > Delete All Completed is enabled | PASS |  |
| 66 | 11 Delete completed and Exit | all completed entries removed | **FAIL** | 1 |
| 67 | 11 Delete completed and Exit | empty list shows the hint again | **FAIL** | 1 download |

## Screenshots
- 01-main-window-empty.png
- 02-failure-2-Menus-and-toolbar.png
- 03-add-url-dialog.png
- 04-file-info-ready.png
- 05-failure-4-Add-URL-real-download.png
- 06-file-info-404.png
- 07-file-info-unreachable.png
- 08-file-info-auth-required.png
- 09-failure-5-Add-URL-failures.png
- 10-file-info-duplicate.png
- 11-failure-7-Download-later-and-File-menu.png
- 12-delete-dialog.png
- 13-failure-8-Stop,-resume,-delete.png
- 14-about.png
- 15-category-documents.png
- 16-categories-hidden.png
- 17-resized-minimum.png
- 18-resized-large.png
- 19-final-empty.png
