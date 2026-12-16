<#
.SYNOPSIS
  One command to verify PocketPDF on Windows: environment, SDK, restore, Release build, tests, output checks,
  startup, GUI smoke test, in-app UI self-test and packaging.
  Do not use the mouse or keyboard while application windows are open.
  Overall PASS (exit 0) only when every step ran and passed. Skipped steps give INCOMPLETE (exit 10).
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\verify-windows.ps1
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\verify-windows.ps1 -SkipSelfContained   # no runtime-pack download
#>
[CmdletBinding()]
param(
    [string]$Artifacts, [int]$BuildNumber = -1, [switch]$SkipGui, [switch]$SkipPackage, [switch]$SkipSelfContained,
    [switch]$SummaryOnly,   # used by CI: summarise the stage results already produced
    [switch]$ScriptTestOnly, [string]$StageScripts
)
. (Join-Path $PSScriptRoot 'ci-common.ps1')
if (-not $StageScripts) { $StageScripts = $PSScriptRoot }
$Artifacts = Initialize-Artifacts $Artifacts
$stages = @(
    @{ name = 'build'; script = 'ci-build.ps1'; code = 3 }, @{ name = 'test'; script = 'ci-test.ps1'; code = 4 },
    @{ name = 'smoke'; script = 'ci-smoke.ps1'; code = 6 }, @{ name = 'package'; script = 'ci-package.ps1'; code = 9 })

if (-not $SummaryOnly) {
    # Remove every earlier result so that nothing old can be counted.
    $null = Reset-Folder $Artifacts 'results'; $null = Reset-Folder $Artifacts 'logs'
    $shell = (Get-Process -Id $PID).Path
    foreach ($stage in $stages) {
        if ($stage.name -eq 'package' -and $SkipPackage) { continue }
        $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Parts $StageScripts $stage.script), '-Artifacts', $Artifacts)
        if ($stage.name -in 'build', 'package' -and $BuildNumber -ge 0) { $arguments += @('-BuildNumber', "$BuildNumber") }
        if ($stage.name -eq 'smoke' -and $SkipGui) { $arguments += '-SkipGui' }
        if ($stage.name -eq 'package' -and $SkipSelfContained) { $arguments += '-SkipSelfContained' }
        if ($ScriptTestOnly) { $arguments += '-ScriptTestOnly' }
        & $shell @arguments | Out-Host
        if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 10) { break }   # a mandatory stage failed; later stages do not run
    }
}

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("PocketPDF Windows verification, $((Get-Date).ToUniversalTime().ToString('u'))")
$lines.Add("OS: $([Environment]::OSVersion.VersionString)")
if ($ScriptTestOnly) { $lines.Add('SCRIPT TEST ONLY - THIS IS NOT A WINDOWS VALIDATION') }
$exit = 0
$incomplete = $false
foreach ($stage in $stages) {
    $file = Join-Parts $Artifacts 'results' "$($stage.name).json"
    $lines.Add('')
    if (-not (Test-Path -LiteralPath $file)) {
        $lines.Add("[SKIP] Stage '$($stage.name)' - NOT RUN")
        $incomplete = $true
        continue
    }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $lines.Add("Stage '$($stage.name)': $($result.outcome)")
    foreach ($check in @($result.checks)) { $lines.Add("[$($check.status)] $($check.step) - $($check.text)") }
    if ($result.outcome -eq 'FAIL' -and $exit -eq 0) { $exit = [int]$result.exitCode }
    elseif ($result.outcome -ne 'PASS' -and $result.outcome -ne 'FAIL') { $incomplete = $true }
    if ($result.scriptTestOnly -and -not $ScriptTestOnly) { $exit = 1; $lines.Add('[FAIL] This result came from a script test and cannot count.') }
}
if ($exit -eq 0 -and $incomplete) { $exit = 10 }
$lines.Add('')
if ($exit -eq 0) { $lines.Add('OVERALL: PASS. Visual and manual checks in docs/MANUAL_CHECKLIST.md are still required.') }
elseif ($exit -eq 10) { $lines.Add('OVERALL: INCOMPLETE (exit 10). Nothing that ran failed, but not every step ran. This is not a pass.') }
else { $lines.Add("OVERALL: FAIL (exit $exit)") }
if ($ScriptTestOnly) { $lines.Add('(Script test: the line above says nothing about PocketPDF on Windows.)') }
$lines | Set-Content -LiteralPath (Join-Parts $Artifacts 'verification-summary.txt') -Encoding UTF8
$lines | ForEach-Object { Write-Host $_ }
exit $exit
