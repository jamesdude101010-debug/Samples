# Building and running on Windows

Requirements: Windows 10 1809+ or 11, **.NET 8 SDK** (https://dot.net). Internet only needed if you later add NuGet packages.

```powershell
git clone <your repo> ; cd SwiftFetch          # or unzip the delivered archive
.\scripts\build.ps1                            # builds the solution (Release) and runs the test-suite
.\scripts\build.ps1 --include-slow             # also runs the 2.5 GiB test (needs ~3 GB free disk)
.\scripts\build.ps1 --filter Resume            # run a subset by name
```
Results: console + `TestResults\results.txt` + JUnit-style `TestResults\results.xml`. **First thing to do on Windows:** run the suite and tell me which tests fail —
Windows-specific code paths (NTFS sparse flag, `winsqlite3.dll`, file-locking on move, path rules) have never run.

**Desktop app (Windows only — never run by me; see `docs/WINDOWS_UI_FIX_REPORT.md`):**
```powershell
dotnet build SwiftFetch.Windows.sln -c Release       # includes src\SwiftFetch.App (WPF)
dotnet run --project src\SwiftFetch.App -c Release
```
**Per-user installer and browser extensions:**
```powershell
powershell.exe -ExecutionPolicy Bypass -File installer\build-installer.ps1
```
This creates `final\SwiftFetch-Setup.exe` and Chrome, Edge, and Firefox extension ZIPs. The installer is self-contained for Windows x64; native messaging registration for Chrome/Edge requires the extension ID shown by the browser after loading its ZIP.
**Automated UI test (needs an unlocked interactive session):** `.\scripts\ui-smoke.ps1` — runs the real window through the full scenario and writes `ui-smoke-results\<time>.zip` (report + screenshots). Send me that zip.

Please send me any compiler errors verbatim, and a screenshot of the running main window next to `docs\reference\D1_Main_Window.png`.
`SwiftFetch.sln` (no WPF) remains the cross-platform solution used by `build.ps1` and the tests.

Try the engine by hand:
```powershell
# terminal 1 – local test server (serves generated files; any size)
dotnet run --project src\SwiftFetch.TestServer -c Release -- --port 8080
# terminal 2 – download with 8 connections, Ctrl+C pauses safely
dotnet run --project src\SwiftFetch.Cli -c Release -- get "http://127.0.0.1:8080/gen/500000000?seed=3" -c 8 -d C:\Temp\dl
dotnet run --project src\SwiftFetch.Cli -c Release -- list
dotnet run --project src\SwiftFetch.Cli -c Release -- resume 1
```
Server query options: `ranges=0` (no range support) · `unknown=1` (no Content-Length) · `bps=<bytes/s>` throttle per connection · `etag=` · `name=` (Content-Disposition) ·
`fail=<n>` first n requests 503 · `drop=<n>&dropat=<bytes>` cut n connections after N bytes. Add `--https` for a self-signed HTTPS server.

If `sqlite3` cannot be loaded, set `SWIFTFETCH_SQLITE_PATH` to a SQLite DLL (e.g. `e_sqlite3.dll`).
Linux/macOS: `./scripts/build.sh` (needs system libsqlite3).
