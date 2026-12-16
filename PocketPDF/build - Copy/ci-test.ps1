<#
.SYNOPSIS  Runs the whole automated test suite and reports totals. Any failure gives exit code 4.
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\ci-test.ps1
#>
[CmdletBinding()]
param([string]$Artifacts, [string]$TestFolder, [switch]$ScriptTestOnly)
. (Join-Path $PSScriptRoot 'ci-common.ps1')
if (-not $TestFolder) { $TestFolder = Join-Parts $RepoRoot 'tests' 'PocketPDF.Tests' }
$Artifacts = Initialize-Artifacts $Artifacts
$summaryFile = Join-Parts $Artifacts 'results' 'test-summary.txt'
if (Test-Path -LiteralPath $summaryFile) { Remove-Item -LiteralPath $summaryFile -Force }   # never leave an earlier run's totals

Invoke-Stage $Artifacts 'test' $ScriptTestOnly.IsPresent {
    Set-Location -LiteralPath $RepoRoot
    # 'dotnet run' builds first, so an out-of-date test binary is never run.
    $code = Invoke-Logged $Artifacts 'unit-tests.log' 'dotnet' @('run', '--project', $TestFolder, '-c', 'Release')
    $lines = @(Get-Content -LiteralPath (Join-Parts $Artifacts 'logs' 'unit-tests.log'))
    $summary = @($lines | Where-Object { $_ -match '^SUMMARY total=(\d+) passed=(\d+) failed=(\d+) skipped=(\d+) duration=([\d.]+)s$' })
    if ($summary.Count -ne 1) { Show-Matches $Artifacts 'unit-tests.log' 'error|FAIL' }
    Assert-Step ($summary.Count -eq 1) 'Tests executed' "The test runner finished and printed one summary (exit $code)" 4
    $null = $summary[0] -match '^SUMMARY total=(\d+) passed=(\d+) failed=(\d+) skipped=(\d+) duration=([\d.]+)s$'
    $total = [int]$Matches[1]; $passed = [int]$Matches[2]; $failed = [int]$Matches[3]; $skipped = [int]$Matches[4]; $duration = $Matches[5]
    @("Total: $total", "Passed: $passed", "Failed: $failed", "Skipped: $skipped", "Duration: $duration s", "Runner exit code: $code") |
        Set-Content -LiteralPath $summaryFile -Encoding UTF8

    # Counted independently from the source, so a test that is not discovered cannot go unnoticed.
    $declared = @(Get-ChildItem -LiteralPath $TestFolder -Filter '*.cs' | Select-String -Pattern '^\s*\[Test\]').Count
    Assert-Step ($declared -gt 0 -and $total -eq $declared) 'Discovery' "$total tests run; $declared declared in source" 4

    if ($failed -gt 0) {
        $show = $false
        $lines | ForEach-Object { if ($_ -match '^(PASS|FAIL)  ') { $show = $_ -match '^FAIL' }; if ($show) { Write-Host "      $_" } }
    }
    $logFails = @($lines | Where-Object { $_ -cmatch '^FAIL  ' }).Count
    Assert-Step ($code -eq 0 -and $failed -eq 0 -and $logFails -eq 0 -and $skipped -eq 0 -and $passed -eq $total) 'Automated tests' "total $total, passed $passed, failed $failed, skipped $skipped, $duration s" 4
}
