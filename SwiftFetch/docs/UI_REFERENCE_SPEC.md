# UI reference spec (from the 19 screenshots in `docs/reference/`)

Every statement below was read off a screenshot you supplied (IDM 6.43, Windows 11, dark mode). **Nothing is copied from IDM's artwork:** the product name, icons
(system Segoe glyphs) and brand colours are our own; only layout, captions and behaviour are reproduced, as you asked. Items marked **[?]** are not visible in any
screenshot yet. Screenshots D1–D7 are 1920×1020; the dialogs are 572×651 (Options) and 725×547 (download status).

## D1 Main window
* Title bar "Internet Download Manager 6.43" (ours: "SwiftFetch"); menu bar **Tasks · File · Downloads · View · Help · Registration** (Registration = licensing, **not recreated**).
* Toolbar (left→right, icon above caption, two captions are truncated by IDM itself): **Add URL, Resume, Stop, Stop All, Delete, Delete C…, Options, Scheduler, Start Qu… ▾, Stop Qu… ▾, Grabber, Tell a Frie…**.
  Enabled with nothing selected: Add URL, Delete C…, Options, Scheduler, Start/Stop Queue, Grabber, Tell a Friend; disabled: Resume, Stop, Stop All, Delete.
* Left "Categories" pane (~130 px, close "x" in its header): **All Downloads ▾ {Compressed, Documents, Music, Programs, Video} · Unfinished ▸ · Finished ▸ · Grabber projects · Queues ▸**.
* List columns: **File Name · Q · Size · Status · Time left · Transfer rate · Last Try … · Description**; zebra rows (~21 px at 1920 px width); example row: `208.35  MB`, `Complete`, `Dec 01 0…`.
* Colours sampled: chrome `#202020`, toolbar + zebra-light `#393939`, zebra-dark `#191919`, menu popup `#2C2C2C`, text `#DCDCDC`, disabled text `#828790`.
* → `MainWindow`, `MainMenu.ToolbarButtons`, `ListColumns`, `MainViewModel.BuildTree`, `Theme.xaml` · tested: structure/order/captions.

## D2–D6 Menus (exact items, in order; separators as shown)
| Menu | Items |
|---|---|
| Tasks | Add new download · Add batch download · Add batch download from clipboard · Run site grabber · — · Show drop target · — · Export ▸ · Import ▸ · — · Exit |
| File *(all four disabled with no selection)* | Stop Download · Remove · Download Now · Redownload |
| Downloads | Pause All · Stop All *(both disabled when idle)* · — · Delete All Completed · — · Find (Ctrl+F) · Find Next (F3) · — · Scheduler · Start queue ▸ · Stop queue ▸ · — · Speed Limiter ▸ · — · Options |
| View | Hide categories · Arrange files ▸ · Toolbar ▸ · IDM tray icon ▸ · Customize URL List… · ✓ Dark Mode support · Font ▸ · — · Language ▸ |
| Help | Help contents · Tutorials · Scheduler and queues · Grabber Help · Tip of the Day… · — · IDM Home Page · Contact IDM Support · — · Check for updates… · — · About IDM · Tell a friend |
* Contents of every ▸ submenu are **[?]**.  → `MainMenu.TopLevel` · tested.

## D7 Add URL dialog
Title "Enter new address to download"; **Address** editable drop-down (focused, blue focus border); group "☐ Use authorization" with **Login** / **Password** boxes (disabled until ticked);
**OK / Cancel** right-aligned. Validation texts **[?]**. → `AddUrlWindow` (our wording for errors).

## D8 Options ("Internet Download Manager Configuration", 9 tabs in two rows, light system style)
| Tab | Controls observed (defaults as shown) | Model |
|---|---|---|
| General | "Advanced browser integration is enabled" + Restart · ☑ Launch on startup · ☐ Auto-start downloading of URLs placed to clipboard · ☑ list "Capture downloads from the following browsers" (Safari, Brave, Chrome, IE, Edge, Edge Legacy, Firefox, …) + Add browser… · Keys… · "Customize IDM menu items in context menu of browsers" Edit… · "…Download panels in browsers" Edit… | `AppSettings` ✔ UI ✘ |
| File types | Auto-start list `3GP 7Z AAC ACE AIF APK ARJ ASF AVI BIN BZ2 EXE GZ GZIP IMG ISO LZH M4A M4V MKV MOV MP3 MP4 MPA MPE MPEG MPG MSI MSU OGG OGV PDF PLJ PPS PPT QT R0* R1* RA RAR RM RMVB SEA SIT SITX TAR TIF TIFF WAV WMA WMV Z ZIP` + Default · excluded sites `*.update.microsoft.com download.windowsupdate.com *.download.windowsupdate.com siteseal.thawte.com ecom.cimetz.com *.voice2page.com` + Default · "excluded addresses" Edit list… | defaults ✔ filter ✔ tested · UI ✘ |
| Save to | Category drop-down (General), New / Edit…, "Automatically put in 'General' the file types not listed in any other category", default directory `Downloads\` + Browse, ☑ Change folder … on last selected, ☐ Set file creation date as provided by the server, Temporary directory (`…\Roaming\IDM\`) + explanatory note | ✔ / UI ✘ |
| Downloads | Customize "Download progress" dialog Edit… · ☑ Show start download dialog (+ sub-option "Do not start downloading, only add to queue", greyed) · ☑ Show download complete dialog · ☑ Start downloading immediately while displaying "Download File Info" · ☑ Show queue selection panel on "Download Later" · ☑ …on closing batch dialogs · ☐ Ignore file modification time changes when resuming · duplicate-link action drop-down ("Show a dialog and ask what to do.") · User-Agent `Mozilla/5.0 (Windows NT 6.1; Trident/7.0; rv:11.0) like Gecko` · Virus checking settings Edit… | ✔ / UI ✘ |
| Connection | Default max. conn. number **16** (drop-down) · Exceptions list (Server / Number) New/Delete/Edit · ☐ Download limits: "no more than 200 MBytes every 5 hours", ☑ warning before stopping | ✔ / UI ✘ (limits enforcement ✘) |
| Proxy / Socks | Get System · ☑ use browser's proxy on interception errors · radio: **No proxy/socks** (default) · Use system settings · Use automatic configuration script (Address) · Manual (address, port, user, password, http/https/ftp checkboxes, Advanced/Socks…) · ☐ FTP PASV | ✔ model / engine uses `IWebProxy` only |
| Sites Logins | list Site/path · User · Password; New / Edit / Remove | model ✔ / engine credentials per site ✘ |
| Dial Up / VPN | ☐ Use Windows Dial Up/VPN · Connection, User name, Password, ☐ Save password, Apply · Redial attempts (0 = endlessly) · seconds between attempts (30) | model ✔; feature **not planned** (RAS) |
| Sounds | events: Download complete · Download failed · Queue processing started · Queue processing stopped/finished — each ☐ + file; Browse… / Play | model ✔ / UI ✘ |
Window: ~572×651, title "Internet Download Manager Configuration", OK / Help at the bottom right. Tab order, two tab rows (row order swaps when a bottom-row tab is selected — a Win32 tab-control behaviour).

## D9 Download status window (dark)
* Title: file name, prefixed with whole percent from 1 % ("4% name.exe"). Three tabs: **Download status · Speed Limiter · Options on completion**.
* Download status: URL line, **Status** `Receiving data...`, **File size** `208.355  MB`, **Downloaded** `1.842  MB ( 0.88 % )`, **Transfer rate** `1.140  MB/sec`, **Time left** `3 min 1 sec`, **Resume capability** `(unknown)` until known.
* Overall progress bar; buttons **<< Hide details** (left), **Pause**, **Cancel**; caption "Start positions and download progress by connections"; segment bar with red start markers; connection list **N. · Downloaded · Info** (rows 1–7 always shown; `Receiving data...`, `Send GET...`).
* Speed Limiter tab: Transfer rate · ☐ Use Speed Limiter · "Maximum download speed:" `10` KBytes/sec · ☐ Remember Speed Limiter settings for this file on download stop/resume · Hide tab.
* Options on completion: Save To path · ☑ Show download complete dialog · greyed while it is on: Hang up modem when done / Exit … when done / Turn off computer when done (+ combo "Shut down", Force processes to terminate) · Hide tab.
* → `StatusDialogFormatter` (tested against these strings), `DownloadStatusWindow` (**not compiled here**).

## Still missing for full fidelity (please send)
Right-click menus (list, categories, queue) · Download File Info dialog · Download complete dialog · File Properties · Scheduler (all tabs) · Queue dialogs · Site Grabber wizard pages · Batch download dialog ·
clipboard prompt · tray menu · "Delete" confirmation · duplicate-link dialog · error dialogs · browser extension popup / video panel / context menu · the drop-down items for Export, Import, Start/Stop queue, Speed Limiter, Arrange files, Toolbar, Language · the Options tabs' sub-dialogs (Keys…, Edit…, Add browser…) · the rest of the capture-browser list.
