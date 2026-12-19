# Runs the real SwiftFetch window through the automated UI scenario and zips screenshots + report.
# Needs an interactive Windows desktop session: do not lock the screen or move the mouse over the app while it runs (about 2-3 minutes).
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
dotnet build SwiftFetch.Windows.sln -c Release
if ($LASTEXITCODE -ne 0) {
    Write-Error "Windows build failed. UI smoke test was not started."
    exit $LASTEXITCODE
}
$out = Join-Path (Get-Location) ("ui-smoke-results\" + (Get-Date -Format yyyyMMdd-HHmmss))
dotnet run --project tests\SwiftFetch.App.UiSmoke -c Release --no-build -- $out
$code = $LASTEXITCODE
if (Test-Path $out) { Compress-Archive -Path "$out\*" -DestinationPath "$out.zip" -Force; Write-Host "Send me: $out.zip" }
exit $code
