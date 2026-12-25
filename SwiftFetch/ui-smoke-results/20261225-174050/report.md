# SwiftFetch UI smoke test report

- Run: 2026-12-25 17:41:32
- Environment: Microsoft Windows 10.0.26300; .NET 8.0.34
- Result: **176 passed, 0 failed** of 176 checks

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
| 67 | Options settings | all nine reference tabs are present | PASS | 9 |
| 68 | Options settings | Cancel discards edits to a temporary settings copy | PASS |  |
| 69 | Options settings | Options tab 1 loads | PASS |  |
| 70 | Options settings | Options tab 2 loads | PASS |  |
| 71 | Options settings | Options tab 3 loads | PASS |  |
| 72 | Options settings | Options tab 4 loads | PASS |  |
| 73 | Options settings | Options tab 5 loads | PASS |  |
| 74 | Options settings | Options tab 6 loads | PASS |  |
| 75 | Options settings | Options tab 7 loads | PASS |  |
| 76 | Options settings | Options tab 8 loads | PASS |  |
| 77 | Options settings | Options tab 9 loads | PASS |  |
| 78 | Options settings | OK applies settings and saves them | PASS |  |
| 79 | Options settings | Options settings survive reload | PASS |  |
| 80 | 3 Add URL input validation | Add URL dialog opens from the menu | PASS |  |
| 81 | 3 Add URL input validation | dialog is owned by and centred on the main window | PASS |  |
| 82 | 3 Add URL input validation | invalid text is rejected inline | PASS | Please enter a valid http:// or https:// address. |
| 83 | 3 Add URL input validation | ftp:// is rejected inline | PASS |  |
| 84 | 3 Add URL input validation | login fields disabled until 'Use authorization' is ticked | PASS |  |
| 85 | 3 Add URL input validation | login fields enable when ticked | PASS |  |
| 86 | 3 Add URL input validation | empty login is rejected when authorization is ticked | PASS | Please enter a login. |
| 87 | 3 Add URL input validation | Cancel closes the dialog and adds nothing | PASS |  |
| 88 | 4 Add URL real download | probe succeeded | PASS |  |
| 89 | 4 Add URL real download | file size displayed | PASS | 8.000  MB |
| 90 | 4 Add URL real download | resume support displayed | PASS |  |
| 91 | 4 Add URL real download | suggested name is 'setup.exe' | PASS |  |
| 92 | 4 Add URL real download | category preselected = Programs | PASS |  |
| 93 | 4 Add URL real download | default folder = <Downloads>\Programs | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Programs |
| 94 | 4 Add URL real download | 'Will be saved as' shows the target | PASS |  |
| 95 | 4 Add URL real download | editing the name updates the preview | PASS |  |
| 96 | 4 Add URL real download | invalid name shows an error and disables Start | PASS | The file name contains characters that Windows does not allow: \ / : * ? " < > / |
| 97 | 4 Add URL real download | Start is enabled again | PASS |  |
| 98 | 4 Add URL real download | download status window opens | PASS |  |
| 99 | 4 Add URL real download | file info dialog closed | PASS |  |
| 100 | 4 Add URL real download | a row appears in the main list | PASS | my setup.exe |
| 101 | 4 Add URL real download | status window shows 'Receiving data...' | PASS | Receiving data... |
| 102 | 4 Add URL real download | status window shows a transfer rate | PASS | 768.839  KB/sec |
| 103 | 4 Add URL real download | status window shows downloaded bytes and percent | PASS | 1.438  MB ( 17.97 % ) |
| 104 | 4 Add URL real download | main list row shows percent, rate and time left | PASS | 16.41% / 768.839  KB/sec / 9 sec |
| 105 | 4 Add URL real download | status bar shows the active download | PASS | 1 download  ·  1 active  ·  768.839  KB/sec |
| 106 | 4 Add URL real download | window title carries the percentage | PASS | 17% my setup.exe |
| 107 | 4 Add URL real download | Pause stops the transfer | PASS | Paused |
| 108 | 4 Add URL real download | no more data arrives while paused | PASS |  |
| 109 | 4 Add URL real download | Pause button disabled while paused | PASS |  |
| 110 | 4 Add URL real download | toolbar Resume is enabled for a paused download | PASS |  |
| 111 | 4 Add URL real download | toolbar Stop is disabled for a paused download | PASS |  |
| 112 | 4 Add URL real download | toolbar Resume continues the download | PASS |  |
| 113 | 4 Add URL real download | download completes | PASS | Completed  |
| 114 | 4 Add URL real download | row shows 'Complete' | PASS | Complete |
| 115 | 4 Add URL real download | resume continued from the saved offset | PASS | paused at 1,703,936 |
| 116 | 4 Add URL real download | setup.exe: file exists | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Programs\my setup.exe |
| 117 | 4 Add URL real download | setup.exe: size 8,388,608 | PASS | 8,388,608 |
| 118 | 4 Add URL real download | setup.exe: content identical (SHA-256) | PASS |  |
| 119 | 4 Add URL real download | setup.exe: name 'my setup.exe' | PASS | my setup.exe |
| 120 | 4 Add URL real download | setup.exe: folder 'C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Programs' | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Programs |
| 121 | 4 Add URL real download | Download complete dialog appears | PASS |  |
| 122 | 5 Add URL failures | 404: probe reports failure | PASS |  |
| 123 | 5 Add URL failures | 404: readable message | PASS | The file was not found on the server (404). |
| 124 | 5 Add URL failures | 404: Cancel closes the dialog and adds nothing | PASS |  |
| 125 | 5 Add URL failures | unreachable: readable message | PASS | Cannot connect to the server: No connection could be made because the target machine actively refused it. |
| 126 | 5 Add URL failures | auth: server demands a login | PASS | The server requires a login and password (HTTP 401/407). Tick "Use authorization" and enter them. |
| 127 | 5 Add URL failures | auth: wrong password still fails | PASS |  |
| 128 | 5 Add URL failures | auth: correct password succeeds | PASS |  |
| 129 | 5 Add URL failures | auth: download completes | PASS | Completed |
| 130 | 5 Add URL failures | vault.zip: file exists | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Compressed\vault.zip |
| 131 | 5 Add URL failures | vault.zip: size 200,000 | PASS | 200,000 |
| 132 | 5 Add URL failures | vault.zip: content identical (SHA-256) | PASS |  |
| 133 | 5 Add URL failures | vault.zip: name 'vault.zip' | PASS | vault.zip |
| 134 | 5 Add URL failures | vault.zip: folder 'C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Compressed' | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Compressed |
| 135 | 6 Duplicate names | name comes from Content-Disposition | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Documents\Quarterly Report.pdf |
| 136 | 6 Duplicate names | second download previews a numbered name | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Documents\Quarterly Report (1).pdf |
| 137 | 6 Duplicate names | both files exist, none overwritten | PASS |  |
| 138 | 6 Duplicate names | numbered copy has the right content | PASS |  |
| 139 | 7 Download later and File menu | Download Later adds a paused entry and opens no progress window | PASS |  |
| 140 | 7 Download later and File menu | entry is Paused | PASS | Paused |
| 141 | 7 Download later and File menu | File > Download Now is enabled for a paused download | PASS |  |
| 142 | 7 Download later and File menu | File > Download Now downloads the file | PASS | Completed |
| 143 | 7 Download later and File menu | clip.mp4: file exists | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Video\clip.mp4 |
| 144 | 7 Download later and File menu | clip.mp4: size 1,048,576 | PASS | 1,048,576 |
| 145 | 7 Download later and File menu | clip.mp4: content identical (SHA-256) | PASS |  |
| 146 | 7 Download later and File menu | clip.mp4: name 'clip.mp4' | PASS | clip.mp4 |
| 147 | 7 Download later and File menu | clip.mp4: folder 'C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Video' | PASS | C:\Users\Essa Khan\AppData\Local\Temp\swiftfetch-ui-smoke\5236d297eb2047a085ec73fca0fa8d25\Downloads\Video |
| 148 | 8 Stop, resume, delete | slow download is running | PASS | Downloading |
| 149 | 8 Stop, resume, delete | File > Stop Download stops it | PASS |  |
| 150 | 8 Stop, resume, delete | toolbar Resume restarts it | PASS |  |
| 151 | 8 Stop, resume, delete | toolbar Stop is enabled while downloading | PASS |  |
| 152 | 8 Stop, resume, delete | toolbar Stop stops it | PASS |  |
| 153 | 8 Stop, resume, delete | Downloads > Stop All stops everything | PASS |  |
| 154 | 8 Stop, resume, delete | a partial file exists while paused | PASS |  |
| 155 | 8 Stop, resume, delete | Delete asks what to do | PASS |  |
| 156 | 8 Stop, resume, delete | 'delete files' offered only when a finished file is selected | PASS |  |
| 157 | 8 Stop, resume, delete | row removed from the list | PASS |  |
| 158 | 8 Stop, resume, delete | partial file deleted | PASS |  |
| 159 | 8 Stop, resume, delete | 'delete files' is offered for a finished download | PASS |  |
| 160 | 8 Stop, resume, delete | finished download removed together with its file | PASS |  |
| 161 | 9 Find, categories, About | Find dialog opens | PASS |  |
| 162 | 9 Find, categories, About | Find selects a matching row | PASS | Quarterly Report.pdf |
| 163 | 9 Find, categories, About | Find Next moves to the other match | PASS | Quarterly Report (1).pdf |
| 164 | 9 Find, categories, About | Help > About opens | PASS |  |
| 165 | 9 Find, categories, About | category 'Documents' shows only the two reports | PASS | Quarterly Report.pdf, Quarterly Report (1).pdf |
| 166 | 9 Find, categories, About | 'Finished' lists the completed downloads | PASS |  |
| 167 | 9 Find, categories, About | View > Hide categories hides the pane | PASS |  |
| 168 | 9 Find, categories, About | menu label flips to 'Show categories' | PASS |  |
| 169 | 9 Find, categories, About | View > Show categories restores it | PASS |  |
| 170 | 10 Resize | minimum size keeps list and menu usable | PASS | list 672x353 |
| 171 | 10 Resize | menu bar spans the window | PASS |  |
| 172 | 10 Resize | large size: list grows with the window | PASS | 1307 |
| 173 | 11 Delete completed and Exit | File > Redownload replaces the entry and re-downloads | PASS |  |
| 174 | 11 Delete completed and Exit | Downloads > Delete All Completed is enabled | PASS |  |
| 175 | 11 Delete completed and Exit | all completed entries removed | PASS | 0 |
| 176 | 11 Delete completed and Exit | empty list shows the hint again | PASS | No downloads |

## Screenshots
- 01-main-window-empty.png
- 02-menu-Tasks.png
- 03-menu-File.png
- 04-menu-Downloads.png
- 05-menu-View.png
- 06-menu-Help.png
- 07-add-url-dialog.png
- 08-file-info-ready.png
- 09-file-info-invalid-name.png
- 10-download-in-progress.png
- 11-download-complete.png
- 12-main-window-with-download.png
- 13-file-info-404.png
- 14-file-info-unreachable.png
- 15-file-info-auth-required.png
- 16-file-info-duplicate.png
- 17-menu-File-with-selection.png
- 18-delete-dialog.png
- 19-about.png
- 20-category-documents.png
- 21-categories-hidden.png
- 22-resized-minimum.png
- 23-resized-large.png
- 24-final-empty.png
