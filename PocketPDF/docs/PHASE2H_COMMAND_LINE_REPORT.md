# Phase 2H — command-line PDF opening

Status: **implemented; logic and IPC tested on Linux; the Windows application has NOT been built or run with these changes by me.** No registry change, no file association, no installer change, no PDF editing. Nothing was committed or pushed.

## 1. Findings from the inspection
* **Single instance existed, forwarding did not.** `App.xaml.cs` took a named mutex (`Local\PocketPDF-<hash of the data folder>`); a second launch only showed "PocketPDF is already running" and exited. Command-line arguments were read only for `--self-test`. No path argument was ever opened.
* **One open pipeline already existed and is reused unchanged:** `MainViewModel.OpenPathsAsync` -> `DocumentInspector` (invalid path, folder, wrong extension, empty, not a PDF, access denied, unreadable, timeout) -> `AddOrUpdateTab` (an already-open file selects its tab; each new tab has its own viewer, which handles password prompts and damaged files) -> one summary notification. Drag and drop, the file picker and Recent files use the same method. Phase 2H adds **no** second validator or opener.
* Phase 2G printing and the G32 progress fix (`IUiDispatcher`, `ProgressSink`) are untouched.
* `docs/FEATURE_STATUS.md` is at the repository root (not under `docs/`) and was last audited in Phase 2A; only a Phase 2H section was appended.

## 2. Files
| File | Purpose |
| --- | --- |
| `src/PocketPDF.Application/Launch/LaunchParser.cs` | Arguments -> full paths. Relative paths resolve against the launcher's folder; de-duplicates; rejects options (`-x`, `--x`), empty, NUL, device paths (`\\.\`), over-long; max 2,000 arguments; produces plain messages. No disk access. |
| `.../InstanceNames.cs` | Mutex name (identical to before) and pipe name (`PocketPDF-open-<hash>`; no path inside). |
| `.../InstanceProtocol.cs` | Length-prefixed JSON frames, 4 MiB cap, version 1. |
| `.../InstanceServer.cs` | Per-user (`CurrentUserOnly`) local named pipe; reads with timeouts; replies `accepted` (received and queued) or `rejected`; after replying waits for the sender to close (so it can grant focus), then calls `Activate`. Survives malformed requests. |
| `.../InstanceClient.cs` | Connects with retry until a deadline (the first instance may still be starting), sends once, never retries after sending, reports `Forwarded`, `Refused`, `Unreachable` or `NoAnswer`. |
| `.../LaunchCoordinator.cs` | Queue: requests wait until `MarkReady()` (window shown, session restored), then open one request at a time through `OpenPathsAsync`; refuses after `Close()`. |
| `src/PocketPDF.Presentation/ViewModels/MainViewModel.Launch.cs` | `ReportLaunchProblems` (shown in the existing notification, max five lines). |
| `src/PocketPDF.App/App.xaml.cs` | Starts the coordinator and pipe right after the mutex and log exist; queues this process's own arguments; `MarkReady()` after initialization; second launch forwards and exits 0 (ok) or 2 (failed, with a message box); no-argument second launch unchanged; disposes server and coordinator on exit; window activation. |
| `src/PocketPDF.App/Services/ForegroundPermission.cs` | `AllowSetForegroundWindow` for the running instance's process id. |
| Tests | `tests/PocketPDF.Tests/LaunchTests.cs` (L01–L32); `PrintingTests.FakePdf` made `internal` with a per-path open-failure hook; the shortcut test is unchanged. |
| Docs | this report, ROADMAP, FEATURE_STATUS, ARCHITECTURE, README, KNOWN_ISSUES, MANUAL_CHECKLIST. |

## 3. Command-line syntax
```
PocketPDF.exe [path ...]
```
* Zero paths: normal start (second launch: unchanged "already running" message).
* Each path is one argument. Quote a path that has spaces or commas: `PocketPDF.exe "C:\Docs\Annual Report.pdf" "D:\Other, final.pdf"`. Windows (and .NET) split and unquote the command line; the application receives the finished arguments. Unicode works as the file system does.
* Relative paths (`.\Docs\Report.pdf`, `..\x.pdf`) resolve against the folder the command was run from, also when forwarded to a running instance.
* The same file twice (or by two spellings) opens once; a file already open in a tab selects that tab (existing policy).
* Anything starting with `-` is **not** an option: it is reported as "not a file". (`--self-test ...` remains a development switch and bypasses all of this.)
* Not accepted: device paths, empty arguments, more than 2,000 arguments (the first 2,000 are used and a message says so; Windows itself limits a command line to 32,767 characters).

## 4. How forwarding works
1. The first instance takes the named mutex, then starts a local named pipe server (`CurrentUserOnly`: only the same Windows user can connect; local only, no network, no sockets) before the slow part of startup. Its own arguments and any forwarded request go into the coordinator queue.
2. A later launch with paths connects (retrying up to 10 s if the pipe is not up yet), sends `{version, working folder, arguments}` once, and waits up to 5 s for the answer.
3. The running instance replies "accepted" as soon as the request is **queued**, with its process id. The launcher allows that process to take the foreground, closes the pipe and exits 0. The running instance then raises its window.
4. Opening happens afterwards on the UI thread, one request at a time, through the normal pipeline; per-file problems show in the running instance. Until the window is ready (`MarkReady`) requests wait; after shutdown starts they are refused and the launcher shows "PocketPDF is closing, so the files were not opened".
5. Failures are never hidden: unreachable, refused, or a lost answer each produce a message box and exit code 2. A lost answer is **not** retried, so a file cannot open twice.

## 5. Tests (Linux, executed)
| Result | |
| --- | --- |
| `dotnet run --project tests/PocketPDF.Tests` | **357/357**, three consecutive runs (325 before + 32 new). `test-results/phase2h/main-suite.txt` |
| `dotnet run --project tests/PocketPDF.Worker.IntegrationTests` (real Linux libpdfium) | **53/53**. `test-results/phase2h/native-suite.txt` |

What L01–L32 verify, using real components rather than string checks: no arguments; one, several, ordered paths; spaces, commas, Unicode (Japanese, Cyrillic, Arabic, emoji); stray quotes; relative paths against a stated folder; duplicates; invalid arguments; the 2,000 cap; end-to-end into a real `MainViewModel` with the real `DocumentInspector` (valid + missing + folder + `.txt` + not-a-PDF + empty mixed in one request, names only in messages); corrupt PDF tab; password prompt with the password absent from messages and logs; duplicate-tab policy; the real fixture PDFs; requests before ready queued in order; a slow open not blocking receipt; a failing open reported generically; refusal after close; a **real named pipe** server and client: forwarding, activation after the sender finishes, 12 concurrent launches, launch before the pipe exists, forwarding during startup, no server, closing server, server disposed and recreated, a peer that vanishes (exactly one delivery attempt), garbage/oversized/truncated/wrong-version frames, 1,500 paths, an impossible 5 MB argument; forwarding into a real view model; startup ordering with a restored session; source guards (no network or registry code, `CurrentUserOnly`, no path in the pipe name, mutex name unchanged).

Not tested by any automated test (cannot be on Linux): how Windows splits a real command line, a genuine second process, window activation and focus, the WPF startup code, Explorer-style launches, elevation differences.

## 6. Build and verification results
* Linux: projects the test suites build compile with 0 errors (warnings as errors). `PocketPDF.App` cannot be built on Linux; **its Phase 2H changes are uncompiled.**
* **Windows: not run by me.** Run, in a normal PowerShell:
```powershell
Set-Location C:\Projects\Samples\PocketPDF
git status --short --branch
git diff --stat
dotnet restore .\PocketPDF.sln
dotnet build .\PocketPDF.sln -c Release --no-restore -warnaserror
dotnet run --project .\tests\PocketPDF.Tests -c Release
powershell -ExecutionPolicy Bypass -File .\build\verify-windows.ps1
powershell -ExecutionPolicy Bypass -File .\build\stage-viewer.ps1
```
then the manual checks in `docs/MANUAL_CHECKLIST.md` ("Command-line opening"), from Command Prompt and PowerShell, including the already-running case with several files.

## 7. Limitations
See KNOWN_ISSUES.md "Command-line opening". In short: focus may only flash; the launcher confirms receipt not opening; elevation mismatch is not bridged; a second launch without files is unchanged; no file association (Phase 11).

## 8. Roadmap status
2H: implemented, Linux-tested, **Windows NOT VERIFIED**. Not marked complete. No other phase changed. CVE-2026-130976 remains INCONCLUSIVE and release-blocking; the PDFium binary and SHA-256 pin are unchanged; no commit or push was made.
