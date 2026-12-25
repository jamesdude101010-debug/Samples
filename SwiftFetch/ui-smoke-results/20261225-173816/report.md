# SwiftFetch UI smoke test report

- Run: 2026-12-25 17:38:59
- Environment: Microsoft Windows 10.0.26300; .NET 8.0.34
- Result: **163 passed, 1 failed** of 164 checks

| # | Section | Check | Result | Detail |
|---|---|---|---|---|
| 1 | 1 Startup | main window is visible | PASS |  |
| 2 | 1 Startup | window fits the work area | PASS | 1180x720 in 1536x816 |
| 3 | 1 Startup | 5 top-level menus | PASS |  |
| 4 | 1 Startup | 12 toolbar buttons | PASS | 12 |
| 5 | 1 Startup | 8 list columns | PASS |  |
| 6 | 1 Startup | status bar text | PASS | No downloads |
| 7 | 1 Startup | download list is empty at start | PASS |  |
| 8 | 2 Menus and toolbar | menu 'Tasks' opens | PASS |  |
| 9 | 2 Menus and toolbar | menu 'File' opens | PASS |  |
| 10 | 2 Menus and toolbar | menu 'Downloads' opens | PASS |  |
| 11 | 2 Menus and toolbar | menu 'View' opens | PASS |  |
| 12 | 2 Menus and toolbar | menu 'Help' opens | PASS |  |
| 13 | 2 Menus and toolbar | menu item 'Add new download' state matches the view-model | PASS | enabled=True |
| 14 | 2 Menus and toolbar | menu item 'Add batch download' state matches the view-model | PASS | enabled=True |
| 15 | 2 Menus and toolbar | menu item 'Add batch download from clipboard' state matches the view-model | PASS | enabled=True |
| 16 | 2 Menus and toolbar | menu item 'Run site grabber' state matches the view-model | PASS | enabled=True |
| 17 | 2 Menus and toolbar | menu item 'Show drop target' state matches the view-model | PASS | enabled=True |
| 18 | 2 Menus and toolbar | menu item 'Export' state matches the view-model | PASS | enabled=True |
| 19 | 2 Menus and toolbar | menu item 'Import' state matches the view-model | PASS | enabled=True |
| 20 | 2 Menus and toolbar | menu item 'Exit' state matches the view-model | PASS | enabled=True |
| 21 | 2 Menus and toolbar | menu item 'Stop Download' state matches the view-model | PASS | enabled=False |
| 22 | 2 Menus and toolbar | menu item 'Remove' state matches the view-model | PASS | enabled=False |
| 23 | 2 Menus and toolbar | menu item 'Download Now' state matches the view-model | PASS | enabled=False |
| 24 | 2 Menus and toolbar | menu item 'Redownload' state matches the view-model | PASS | enabled=False |
| 25 | 2 Menus and toolbar | menu item 'Pause All' state matches the view-model | PASS | enabled=False |
| 26 | 2 Menus and toolbar | menu item 'Stop All' state matches the view-model | PASS | enabled=False |
| 27 | 2 Menus and toolbar | menu item 'Delete All Completed' state matches the view-model | PASS | enabled=False |
| 28 | 2 Menus and toolbar | menu item 'Find' state matches the view-model | PASS | enabled=True |
| 29 | 2 Menus and toolbar | menu item 'Find Next' state matches the view-model | PASS | enabled=True |
| 30 | 2 Menus and toolbar | menu item 'Scheduler' state matches the view-model | PASS | enabled=True |
| 31 | 2 Menus and toolbar | menu item 'Start queue' state matches the view-model | PASS | enabled=True |
| 32 | 2 Menus and toolbar | menu item 'Stop queue' state matches the view-model | PASS | enabled=True |
| 33 | 2 Menus and toolbar | menu item 'Speed Limiter' state matches the view-model | PASS | enabled=True |
| 34 | 2 Menus and toolbar | menu item 'Options' state matches the view-model | PASS | enabled=True |
| 35 | 2 Menus and toolbar | menu item 'Hide categories' state matches the view-model | PASS | enabled=True |
| 36 | 2 Menus and toolbar | menu item 'Arrange files' state matches the view-model | PASS | enabled=True |
| 37 | 2 Menus and toolbar | menu item 'Toolbar' state matches the view-model | PASS | enabled=True |
| 38 | 2 Menus and toolbar | menu item 'SwiftFetch tray icon' state matches the view-model | PASS | enabled=True |
| 39 | 2 Menus and toolbar | menu item 'Customize URL List...' state matches the view-model | PASS | enabled=True |
| 40 | 2 Menus and toolbar | menu item 'Dark Mode support' state matches the view-model | PASS | enabled=True |
| 41 | 2 Menus and toolbar | menu item 'Font' state matches the view-model | PASS | enabled=True |
| 42 | 2 Menus and toolbar | menu item 'Language' state matches the view-model | PASS | enabled=True |
| 43 | 2 Menus and toolbar | menu item 'Help contents' state matches the view-model | PASS | enabled=True |
| 44 | 2 Menus and toolbar | menu item 'Tutorials' state matches the view-model | PASS | enabled=True |
| 45 | 2 Menus and toolbar | menu item 'Scheduler and queues' state matches the view-model | PASS | enabled=True |
| 46 | 2 Menus and toolbar | menu item 'Grabber Help' state matches the view-model | PASS | enabled=True |
| 47 | 2 Menus and toolbar | menu item 'Tip of the Day...' state matches the view-model | PASS | enabled=True |
| 48 | 2 Menus and toolbar | menu item 'SwiftFetch Home Page' state matches the view-model | PASS | enabled=True |
| 49 | 2 Menus and toolbar | menu item 'Contact Support' state matches the view-model | PASS | enabled=True |
| 50 | 2 Menus and toolbar | menu item 'Check for updates...' state matches the view-model | PASS | enabled=True |
| 51 | 2 Menus and toolbar | menu item 'About SwiftFetch' state matches the view-model | PASS | enabled=True |
| 52 | 2 Menus and toolbar | menu item 'Tell a friend' state matches the view-model | PASS | enabled=True |
| 53 | 2 Menus and toolbar | at least the idle-enabled commands are enabled (Add, Find, Hide categories, About, Exit) | PASS | 33 |
| 54 | 2 Menus and toolbar | toolbar 'Add URL' state matches | PASS | enabled=True |
| 55 | 2 Menus and toolbar | toolbar 'Resume' state matches | PASS | enabled=False |
| 56 | 2 Menus and toolbar | toolbar 'Stop' state matches | PASS | enabled=False |
| 57 | 2 Menus and toolbar | toolbar 'Stop All' state matches | PASS | enabled=False |
| 58 | 2 Menus and toolbar | toolbar 'Delete' state matches | PASS | enabled=False |
| 59 | 2 Menus and toolbar | toolbar 'Delete Completed' state matches | PASS | enabled=False |
| 60 | 2 Menus and toolbar | toolbar 'Options' state matches | PASS | enabled=True |
| 61 | 2 Menus and toolbar | toolbar 'Scheduler' state matches | PASS | enabled=True |
| 62 | 2 Menus and toolbar | toolbar 'Start Queue' state matches | PASS | enabled=True |
| 63 | 2 Menus and toolbar | toolbar 'Stop Queue' state matches | PASS | enabled=True |
| 64 | 2 Menus and toolbar | toolbar 'Grabber' state matches | PASS | enabled=True |
| 65 | 2 Menus and toolbar | toolbar 'Tell a Friend' state matches | PASS | enabled=True |
| 66 | Options settings | Options dialog opens | PASS |  |
| 67 | Options settings | step completed without exception | **FAIL** | NullReferenceException: Object reference not set to an instance of an object. |
| 68 | 3 Add URL input validation | Add URL dialog opens from the menu | PASS |  |
| 69 | 3 Add URL input validation | dialog is owned by and centred on the main window | PASS |  |
| 70 | 3 Add URL input validation | invalid text is rejected inline | PASS | Please enter a valid http:// or https:// address. |
| 71 | 3 Add URL input validation | ftp:// is rejected inline | PASS |  |
| 72 | 3 Add URL input validation | login fields disabled until 'Use authorization' is ticked | PASS |  |
| 73 | 3 Add URL input validation | login fields enable when ticked | PASS |  |
| 74 | 3 Add URL input validation | empty login is rejected when authorization is ticked | PASS | Please enter a login. |
| 75 | 3 Add URL input validation | Cancel closes the dialog and adds nothing | PASS |  |
| 76 | 4 Add URL real download | probe succeeded | PASS |  |
| 77 | 4 Add URL real download | file size displayed | PASS | 8.000  MB |
| 78 | 4 Add URL real download | resume support displayed | PASS |  |
| 79 | 4 Add URL real download | suggested name is 'setup.exe' | PASS |  |
| 80 | 4 Add URL real download | category preselected = Programs | PASS |  |
| 81 | 4 Add URL real download | default folder = <Downloads>\Programs | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Programs |
| 82 | 4 Add URL real download | 'Will be saved as' shows the target | PASS |  |
| 83 | 4 Add URL real download | editing the name updates the preview | PASS |  |
| 84 | 4 Add URL real download | invalid name shows an error and disables Start | PASS | The file name contains characters that Windows does not allow: \ / : * ? " < > / |
| 85 | 4 Add URL real download | Start is enabled again | PASS |  |
| 86 | 4 Add URL real download | download status window opens | PASS |  |
| 87 | 4 Add URL real download | file info dialog closed | PASS |  |
| 88 | 4 Add URL real download | a row appears in the main list | PASS | my setup.exe |
| 89 | 4 Add URL real download | status window shows 'Receiving data...' | PASS | Receiving data... |
| 90 | 4 Add URL real download | status window shows a transfer rate | PASS | 770.311  KB/sec |
| 91 | 4 Add URL real download | status window shows downloaded bytes and percent | PASS | 1.312  MB ( 16.41 % ) |
| 92 | 4 Add URL real download | main list row shows percent, rate and time left | PASS | 16.41% / 771.332  KB/sec / 9 sec |
| 93 | 4 Add URL real download | status bar shows the active download | PASS | 1 download  ·  1 active  ·  771.332  KB/sec |
| 94 | 4 Add URL real download | window title carries the percentage | PASS | 16% my setup.exe |
| 95 | 4 Add URL real download | Pause stops the transfer | PASS | Paused |
| 96 | 4 Add URL real download | no more data arrives while paused | PASS |  |
| 97 | 4 Add URL real download | Pause button disabled while paused | PASS |  |
| 98 | 4 Add URL real download | toolbar Resume is enabled for a paused download | PASS |  |
| 99 | 4 Add URL real download | toolbar Stop is disabled for a paused download | PASS |  |
| 100 | 4 Add URL real download | toolbar Resume continues the download | PASS |  |
| 101 | 4 Add URL real download | download completes | PASS | Completed  |
| 102 | 4 Add URL real download | row shows 'Complete' | PASS | Complete |
| 103 | 4 Add URL real download | resume continued from the saved offset | PASS | paused at 1,638,400 |
| 104 | 4 Add URL real download | setup.exe: file exists | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Programs\my setup.exe |
| 105 | 4 Add URL real download | setup.exe: size 8,388,608 | PASS | 8,388,608 |
| 106 | 4 Add URL real download | setup.exe: content identical (SHA-256) | PASS |  |
| 107 | 4 Add URL real download | setup.exe: name 'my setup.exe' | PASS | my setup.exe |
| 108 | 4 Add URL real download | setup.exe: folder 'C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Programs' | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Programs |
| 109 | 4 Add URL real download | Download complete dialog appears | PASS |  |
| 110 | 5 Add URL failures | 404: probe reports failure | PASS |  |
| 111 | 5 Add URL failures | 404: readable message | PASS | The file was not found on the server (404). |
| 112 | 5 Add URL failures | 404: Cancel closes the dialog and adds nothing | PASS |  |
| 113 | 5 Add URL failures | unreachable: readable message | PASS | Cannot connect to the server: No connection could be made because the target machine actively refused it. |
| 114 | 5 Add URL failures | auth: server demands a login | PASS | The server requires a login and password (HTTP 401/407). Tick "Use authorization" and enter them. |
| 115 | 5 Add URL failures | auth: wrong password still fails | PASS |  |
| 116 | 5 Add URL failures | auth: correct password succeeds | PASS |  |
| 117 | 5 Add URL failures | auth: download completes | PASS | Completed |
| 118 | 5 Add URL failures | vault.zip: file exists | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Compressed\vault.zip |
| 119 | 5 Add URL failures | vault.zip: size 200,000 | PASS | 200,000 |
| 120 | 5 Add URL failures | vault.zip: content identical (SHA-256) | PASS |  |
| 121 | 5 Add URL failures | vault.zip: name 'vault.zip' | PASS | vault.zip |
| 122 | 5 Add URL failures | vault.zip: folder 'C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Compressed' | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Compressed |
| 123 | 6 Duplicate names | name comes from Content-Disposition | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Documents\Quarterly Report.pdf |
| 124 | 6 Duplicate names | second download previews a numbered name | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Documents\Quarterly Report (1).pdf |
| 125 | 6 Duplicate names | both files exist, none overwritten | PASS |  |
| 126 | 6 Duplicate names | numbered copy has the right content | PASS |  |
| 127 | 7 Download later and File menu | Download Later adds a paused entry and opens no progress window | PASS |  |
| 128 | 7 Download later and File menu | entry is Paused | PASS | Paused |
| 129 | 7 Download later and File menu | File > Download Now is enabled for a paused download | PASS |  |
| 130 | 7 Download later and File menu | File > Download Now downloads the file | PASS | Completed |
| 131 | 7 Download later and File menu | clip.mp4: file exists | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Video\clip.mp4 |
| 132 | 7 Download later and File menu | clip.mp4: size 1,048,576 | PASS | 1,048,576 |
| 133 | 7 Download later and File menu | clip.mp4: content identical (SHA-256) | PASS |  |
| 134 | 7 Download later and File menu | clip.mp4: name 'clip.mp4' | PASS | clip.mp4 |
| 135 | 7 Download later and File menu | clip.mp4: folder 'C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Video' | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\e94d6f58541048c4b31d89e807870614\Downloads\Video |
| 136 | 8 Stop, resume, delete | slow download is running | PASS | Downloading |
| 137 | 8 Stop, resume, delete | File > Stop Download stops it | PASS |  |
| 138 | 8 Stop, resume, delete | toolbar Resume restarts it | PASS |  |
| 139 | 8 Stop, resume, delete | toolbar Stop is enabled while downloading | PASS |  |
| 140 | 8 Stop, resume, delete | toolbar Stop stops it | PASS |  |
| 141 | 8 Stop, resume, delete | Downloads > Stop All stops everything | PASS |  |
| 142 | 8 Stop, resume, delete | a partial file exists while paused | PASS |  |
| 143 | 8 Stop, resume, delete | Delete asks what to do | PASS |  |
| 144 | 8 Stop, resume, delete | 'delete files' offered only when a finished file is selected | PASS |  |
| 145 | 8 Stop, resume, delete | row removed from the list | PASS |  |
| 146 | 8 Stop, resume, delete | partial file deleted | PASS |  |
| 147 | 8 Stop, resume, delete | 'delete files' is offered for a finished download | PASS |  |
| 148 | 8 Stop, resume, delete | finished download removed together with its file | PASS |  |
| 149 | 9 Find, categories, About | Find dialog opens | PASS |  |
| 150 | 9 Find, categories, About | Find selects a matching row | PASS | Quarterly Report.pdf |
| 151 | 9 Find, categories, About | Find Next moves to the other match | PASS | Quarterly Report (1).pdf |
| 152 | 9 Find, categories, About | Help > About opens | PASS |  |
| 153 | 9 Find, categories, About | category 'Documents' shows only the two reports | PASS | Quarterly Report.pdf, Quarterly Report (1).pdf |
| 154 | 9 Find, categories, About | 'Finished' lists the completed downloads | PASS |  |
| 155 | 9 Find, categories, About | View > Hide categories hides the pane | PASS |  |
| 156 | 9 Find, categories, About | menu label flips to 'Show categories' | PASS |  |
| 157 | 9 Find, categories, About | View > Show categories restores it | PASS |  |
| 158 | 10 Resize | minimum size keeps list and menu usable | PASS | list 672x353 |
| 159 | 10 Resize | menu bar spans the window | PASS |  |
| 160 | 10 Resize | large size: list grows with the window | PASS | 1307 |
| 161 | 11 Delete completed and Exit | File > Redownload replaces the entry and re-downloads | PASS |  |
| 162 | 11 Delete completed and Exit | Downloads > Delete All Completed is enabled | PASS |  |
| 163 | 11 Delete completed and Exit | all completed entries removed | PASS | 0 |
| 164 | 11 Delete completed and Exit | empty list shows the hint again | PASS | No downloads |

## Screenshots
- 01-main-window-empty.png
- 02-menu-Tasks.png
- 03-menu-File.png
- 04-menu-Downloads.png
- 05-menu-View.png
- 06-menu-Help.png
- 07-failure-Options-settings.png
- 08-add-url-dialog.png
- 09-file-info-ready.png
- 10-file-info-invalid-name.png
- 11-download-in-progress.png
- 12-download-complete.png
- 13-main-window-with-download.png
- 14-file-info-404.png
- 15-file-info-unreachable.png
- 16-file-info-auth-required.png
- 17-file-info-duplicate.png
- 18-menu-File-with-selection.png
- 19-delete-dialog.png
- 20-about.png
- 21-category-documents.png
- 22-categories-hidden.png
- 23-resized-minimum.png
- 24-resized-large.png
- 25-final-empty.png
