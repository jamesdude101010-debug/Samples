# Building and verifying PocketPDF on Windows

**These instructions have not been run on Windows.** The scripts were tested with PowerShell 7.4 on Linux using stand-in programs. Windows PowerShell 5.1 is untested.

## Required
- Windows 10 or 11, x64
- .NET 10 SDK, x64 (includes the Windows Desktop runtime). `global.json` selects the SDK. Visual Studio is optional.
- Internet access only to build the self-contained and portable packages: `dotnet publish` downloads runtime packs from nuget.org. The application itself needs no internet. The solution references no NuGet packages.

## One command
Extract the ZIP to a new folder you can write to, open PowerShell there and run:

    powershell -ExecutionPolicy Bypass -File build\verify-windows.ps1

Leave the mouse and keyboard alone while application windows are open. `-ExecutionPolicy Bypass` applies only to that command; read the scripts first if you wish.
The result is in `artifacts\verification-summary.txt`, logs in `artifacts\logs\`.
Options: `-SkipGui`, `-SkipSelfContained`, `-SkipPackage`. Any skip gives INCOMPLETE, never PASS.

## Individual steps
| Step | Command | Does |
|---|---|---|
| Build | `build\ci-build.ps1` | Environment, restore, Release build of the whole solution with warnings as errors, output checks |
| Test | `build\ci-test.ps1` | All automated tests; checks that the number run equals the number declared |
| Start-up and GUI | `build\ci-smoke.ps1` | Needs a successful build step |
| Package | `build\ci-package.ps1` | ZIPs, content checks, launch of each extracted ZIP, checksums |

Run each with the `powershell -ExecutionPolicy Bypass -File` prefix. `build\build.ps1 [-Package]` and `build\self-test.ps1` remain as wrappers.
Unit tests alone, on any OS: `dotnet run --project tests/PocketPDF.Tests -c Release`.

## Launch
Expected executable: `src\PocketPDF.App\bin\Release\net10.0-windows\PocketPDF.exe`. The build script asks MSBuild for the real path and records it in `artifacts\results\app.json`.
Data is kept in `%LOCALAPPDATA%\PocketPDF\`, or in `Data\` beside the program when `portable.flag` is there.

## Exit codes
0 pass · 1 script error · 2 missing requirement · 3 restore or build · 4 tests · 5 build output · 6 start-up or window · 7 GUI smoke · 8 in-app UI self-test · 9 packaging · 10 incomplete (not a pass)

## Start-up and GUI testing
Four levels are reported separately: (1) the process starts, logs start-up and stays alive; (2) a responding window titled PocketPDF appears and closes with exit code 0; (3) Windows UI Automation uses the controls from outside; (4) the app's built-in self-test drives itself and checks persistence after restart.

Level 3 covers title, visibility, menu, navigation buttons, presence of the Open File buttons, a tool page, Settings, the three theme options, saving the Dark choice, opening a seeded recent file, and normal close. It does **not** click Open File (the system dialog), drag and drop, or judge appearance.

| Option considered | Decision |
|---|---|
| Windows UI Automation from PowerShell, with `AutomationProperties.AutomationId` | Chosen: built into Windows, no packages |
| FlaUI | Easier API, but adds NuGet dependencies |
| WinAppDriver | Needs a separate server and client library; not chosen |

Whether UI Automation works on the GitHub runner, and whether each ID is exposed (especially the page containers), is unknown until it runs. A failure there fails the run. To run it locally, use `build\ci-smoke.ps1` in a normal signed-in desktop session.

## CI workflow
`.github/workflows/windows-ci.yml`: every push on any branch, pull requests and manual runs, on `windows-latest`. It runs the four scripts above and uploads diagnostics even after a failure (14 days) and the three ZIPs only after success (30 days). Actions are pinned to commits. Environment variables are not dumped to logs.

To use it, put the project root (the folder with `PocketPDF.sln`, including `.github` and `.gitattributes`) in a GitHub repository. For a private repository, check your Actions minutes first. "Run workflow" normally appears once the file is on the default branch. Download results from the run's Artifacts section.

## Running it on GitHub for the first time
These steps publish your code, so run them yourself or explicitly authorize someone to. Use a **private** repository unless you intend to publish the source.
1. On github.com create an empty repository (no README, licence or .gitignore).
2. Install Git for Windows. Extract the project ZIP and open PowerShell in the folder that contains `PocketPDF.sln`.
3. Check what will be uploaded before committing:

       git init -b main
       git add -A
       git status

4. If the list contains nothing private, run these, replacing the address with your repository's:

       git commit -m "PocketPDF 0.1.2 source"
       git remote add origin https://github.com/YOUR-NAME/YOUR-REPOSITORY.git
       git push -u origin main

   Git asks you to sign in through the browser. Do not paste passwords or tokens into chat or into project files. If the folder already belongs to a repository, do not run `git init`, and never force-push.
5. Open the repository's Actions tab, select the run, wait for it to finish, and download the `diagnostics-...` artifact, whether it passed or failed.

For a private repository, check your Actions minutes first.

## Evidence a run produces
Stage logs `logs\stage-*.log`, build, test and publish logs, process output and app logs, `verification-summary.txt`, GUI screen captures in `smoke\build\gui\`, in-app renderings in `smoke\build\ui\`, and `packages\SHA256SUMS.txt`.
GUI captures copy the screen area of the window, so another window on top would appear in them. Check pictures and logs before sharing. Package launch tests run from `PocketPDF-smoke-*` folders in your temporary folder, which you can delete afterwards.

## Versioning
Set `VersionPrefix` (now 0.1.2) in `Directory.Build.props` and the matching version in `src/PocketPDF.App/app.manifest` (a test compares them). Assembly version is `0.1.2.0`; file version `0.1.2.N`; displayed version `0.1.2+build.N`. N is the GitHub run number (`CI_BUILD_NUMBER`), or `-BuildNumber`, else 0. Scripts wrap N at 65536 because of the Windows limit; the CI value is passed through the scripts.

## Warnings
Warnings are errors in every project, with no suppressions; a test enforces this. The WPF project's earlier exception was removed. It was a precaution because that project had never been compiled, not a response to known warnings. **The first Windows build may therefore fail on warnings.** Fix them; if one must be suppressed, make it narrow and document why.

## Packages
| Package | Target PC needs | Tradeoffs |
|---|---|---|
| Framework-dependent | .NET 10 Desktop Runtime x64 | Smaller; runtime fixes arrive through the installed runtime |
| Self-contained | Nothing extra expected | Much larger; you must rebuild and redistribute to ship runtime security fixes |
| Portable | Same as self-contained | Adds `portable.flag`; needs a writable folder |

Sizes and start-up times have not been measured; the package step prints sizes. Before public distribution, add the .NET licence and third-party notices to self-contained builds. There is no installer, and the programs are unsigned, so Windows may show warnings.

## Compatibility
| Item | Build target | Runtime intent | Tested |
|---|---|---|---|
| Windows 11 x64 | Yes | Intended | No |
| Windows 10 x64 | Yes | Intended; check Microsoft's current .NET 10 supported-version list for your edition | No |
| GitHub `windows-latest` (a Windows Server image) | Build and test host | Not a substitute for Windows 10 or 11 | Never run |
| x86, ARM64 | Not targeted | | No |
| Display scaling | Manifest and layout settings present | 100 to 200% intended | No |
| Minimum window | 800x480, limited to the work area | | Values only |
| Fonts | Windows UI and icon fonts are used, not bundled | Check every icon visually | No |
| File dialog | Standard Windows dialog | | No |
| File associations | None configured | | Not applicable |

## Troubleshooting
| Symptom | Action |
|---|---|
| Exit 2, SDK not found or not 10.x | Install the .NET 10 SDK x64, open a new window, check `dotnet --version` |
| NETSDK1100 | The solution is being built on a non-Windows system |
| Exit 3 | Read `artifacts\logs\restore.log` or `build.log` |
| Publish cannot download runtime packs | Check nuget.org access, or use `-SkipSelfContained` (result is INCOMPLETE) |
| Exit 6 | Read the `*-stderr.log`, `*-app-*.log` and `*-windows-events.log` files |
| Exit 7 | Use an unlocked desktop session; do not touch input; check scaling and the reported control ID |
| "not empty and was not created by these scripts" | Choose another `-Artifacts` folder |
| Windows blocks the scripts | Unblock the ZIP (file Properties) before extracting; organisation policy may still block scripts |

## Stage 1 worker validation on Windows
1. `tools\s2-spike\run-s2-windows.ps1` (downloads the pinned wheel, verifies hashes, runs the spike).
2. `tools\stage1-windows\run-stage1-windows.ps1` or `build\ci-native.ps1` (native and Windows-only worker tests).
Send back the logs. Until then every Windows result is NOT RUN.
