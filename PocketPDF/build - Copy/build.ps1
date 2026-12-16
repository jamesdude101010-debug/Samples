<#
.SYNOPSIS  Kept from Phase 1.1. Builds and tests; -Package also creates the distributable ZIPs.
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\build.ps1 [-Package]
#>
param([switch]$Package)
$shell = (Get-Process -Id $PID).Path
$stages = @('ci-build.ps1', 'ci-test.ps1')
if ($Package) { $stages += 'ci-package.ps1' }
foreach ($stage in $stages) {
    & $shell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $stage) | Out-Host
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
exit 0
