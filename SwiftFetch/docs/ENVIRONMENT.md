# Environment limitations (this sandbox) and what they mean

| Limitation | Consequence |
|---|---|
| Linux only (Ubuntu 24.04), no Windows | WPF cannot be built/run; Windows-only code (`SparseFile` P/Invoke, `winsqlite3.dll` resolution, MAX_PATH/long paths, NTFS behaviour) is **written but unexecuted** |
| NuGet unreachable (`nuget.config` has no sources) | no xunit, no Microsoft.Data.Sqlite, no WPF/WiX packages, no logging abstractions; engine uses BCL only; custom test harness |
| No Chrome/Edge | extensions cannot be loaded or tested here |
| No IDM, no screenshots, no network access to IDM | UI fidelity work blocked until screenshots are provided |
| Public internet blocked except package hosts | all downloads tested against the local server only |
| 1 CPU core, 3 GB RAM | large-file timings are not representative |
