<#
.SYNOPSIS  Kept from Phase 1.1. Runs the full verification; see verify-windows.ps1 for options and exit codes.
#>
& (Join-Path $PSScriptRoot 'verify-windows.ps1') @args
exit $LASTEXITCODE
