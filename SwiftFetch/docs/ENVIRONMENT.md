# Environment limitations (this sandbox) and what they mean

| Limitation | Consequence |
|---|---|
| Linux only (Ubuntu 24.04), no Windows | WPF cannot be built/run; Windows-only code (`SparseFile` P/Invoke, `winsqlite3.dll` resolution, MAX_PATH/long paths, NTFS behaviour) is **written but unexecuted** |
| NuGet unreachable (`nuget.config` has no sources) | no xunit, no Microsoft.Data.Sqlite, no WPF/WiX packages, no logging abstractions; engine uses BCL only; custom test harness |
| No Chrome/Edge | extensions cannot be loaded or tested here |
| No IDM, no screenshots, no network access to IDM | UI fidelity work blocked until screenshots are provided |
| Public internet blocked except package hosts | all downloads tested against the local server only |
| 1 CPU core, 3 GB RAM | large-file timings are not representative |

## Static WPF verification without Windows (added in round 3)
* `tools/check_wpf.sh` lints the XAML and compiles the WPF C# against the real WPF reference assemblies. It needs the `Microsoft.WindowsDesktop.App.Ref` pack in
  `/usr/lib/dotnet/packs` (copied from the conda-forge `dotnet-sdk` win-64 package; `Microsoft.NET.Sdk.WindowsDesktop` is not needed for this check).
* A full MSBuild of the WPF project on Linux is impossible: `PresentationBuildTasks.dll` is a Windows-only image ("incorrect format").
* Running it under Wine failed: Ubuntu Wine 9.0's wineserver aborts in this VM; vanilla Wine 9.20 starts but cannot load managed assemblies of the Windows runtime.
