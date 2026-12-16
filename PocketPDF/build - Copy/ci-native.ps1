<#
.SYNOPSIS  Windows CI stage for the PDFium worker: obtains the pinned PDFium DLL, verifies its SHA-256, builds, and runs the native
           integration tests and the Windows-only job object and named-pipe tests. Any failure gives a non-zero exit code.
.DESCRIPTION
  The DLL comes only from third-party\pdfium-pin.json (the pinned PyPI wheel, verified by SHA-256 twice: wheel and DLL).
  If it cannot be obtained or verified the stage is BLOCKED and fails; no other binary is ever substituted.
  The main suite (including the worker process tests) is run by ci-test.ps1 earlier in the workflow.
  Required Windows tests are never skipped: the stage fails if the runner reports NOT RUN, a skip, or a count that differs from the source.
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\ci-native.ps1
#>
[CmdletBinding()]
param([string]$Artifacts, [string]$WheelPath, [switch]$ScriptTestOnly)
. (Join-Path $PSScriptRoot 'ci-common.ps1')
$Artifacts = Initialize-Artifacts $Artifacts

Invoke-Stage $Artifacts 'native' $ScriptTestOnly.IsPresent {
    Set-Location -LiteralPath $RepoRoot
    $pin = Get-Content -LiteralPath (Join-Parts $RepoRoot 'third-party' 'pdfium-pin.json') -Raw | ConvertFrom-Json
    $work = Reset-Folder $Artifacts 'native'

    # 1. Obtain the approved binary through the established provenance procedure (pinned wheel, hash-verified).
    if (-not $WheelPath) {
        $WheelPath = Join-Parts $work 'pypdfium2-win_amd64.whl'
        try {
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            $ProgressPreference = 'SilentlyContinue'
            Invoke-WebRequest -UseBasicParsing -Uri $pin.wheelUrl -OutFile $WheelPath
        }
        catch { Assert-Step $false 'BLOCKED: PDFium acquisition' "The pinned wheel could not be downloaded ($($_.Exception.GetType().Name)). No other binary is substituted." 2 }
    }
    $wheelActual = (Get-FileHash -Algorithm SHA256 -LiteralPath $WheelPath).Hash.ToLowerInvariant()
    Assert-Step ($wheelActual -eq $pin.wheelSha256) 'Wheel SHA-256' "expected $($pin.wheelSha256), actual $wheelActual" 2

    # 2. Extract only the DLL and verify its exact SHA-256.
    $dll = Join-Parts $work 'pdfium.dll'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($WheelPath)
    try {
        $entry = $zip.GetEntry($pin.dllEntry)
        Assert-Step ($null -ne $entry) 'DLL in wheel' $pin.dllEntry 2
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dll, $true)
    } finally { $zip.Dispose() }
    $dllActual = (Get-FileHash -Algorithm SHA256 -LiteralPath $dll).Hash.ToLowerInvariant()
    Assert-Step ($dllActual -eq $pin.dllSha256) 'pdfium.dll SHA-256' "expected $($pin.dllSha256), actual $dllActual" 2
    if ($OnWindows) { Add-Result 'PASS' 'Authenticode (information only)' "status $((Get-AuthenticodeSignature -LiteralPath $dll).Status); the DLL is development-only (CVE-2026-130976 INCONCLUSIVE)" }
    else { Add-Skip 'Authenticode (information only)' 'not Windows' }

    # 3. Build.
    $project = Join-Parts $RepoRoot 'tests' 'PocketPDF.Worker.IntegrationTests'
    $code = Invoke-Logged $Artifacts 'native-build.log' 'dotnet' @('build', $project, '-c', 'Release')
    Assert-Step ($code -eq 0) 'Build worker integration tests' "exit $code" 3

    # 4. Run native integration tests and the Windows-only tests (the runner includes both on Windows).
    if (-not $OnWindows -and -not $ScriptTestOnly) { Assert-Step $false 'Windows' 'This stage must run on Windows' 2 }
    $env:POCKETPDF_PDFIUM_PATH = $dll
    $dllUnderTest = Get-ChildItem -LiteralPath (Join-Parts $project 'bin' 'Release') -Recurse -Filter 'PocketPDF.Worker.IntegrationTests.dll' | Select-Object -First 1
    $code = Invoke-Logged $Artifacts 'native-tests.log' 'dotnet' @($dllUnderTest.FullName)
    $lines = @(Get-Content -LiteralPath (Join-Parts $Artifacts 'logs' 'native-tests.log'))
    $summary = @($lines | Where-Object { $_ -match '^SUMMARY total=(\d+) passed=(\d+) failed=(\d+) skipped=(\d+) duration=([\d.]+)s$' })
    Assert-Step ($summary.Count -eq 1) 'Native tests executed' "one summary line (runner exit $code)" 4
    $null = $summary[0] -match '^SUMMARY total=(\d+) passed=(\d+) failed=(\d+) skipped=(\d+)'
    $total = [int]$Matches[1]; $passed = [int]$Matches[2]; $failed = [int]$Matches[3]; $skipped = [int]$Matches[4]
    $declared = @(Get-ChildItem -LiteralPath $project -Filter '*Tests.cs' | Select-String -Pattern '^\s*\[Test\]').Count
    $notRun = @($lines | Where-Object { $_ -match '^NOT RUN' }).Count
    if ($ScriptTestOnly) { Add-Skip 'Windows-only tests' 'script test on a non-Windows system' }
    else { Assert-Step ($notRun -eq 0) 'Windows-only tests ran' 'the runner did not report NOT RUN' 4 }
    if (-not $ScriptTestOnly) { Assert-Step ($total -eq $declared) 'Discovery' "$total tests run; $declared declared in source" 4 }
    @("Total: $total", "Passed: $passed", "Failed: $failed", "Skipped: $skipped", "Declared: $declared", "Runner exit code: $code") |
        Set-Content -LiteralPath (Join-Parts $Artifacts 'results' 'native-summary.txt') -Encoding UTF8
    $lines | ForEach-Object { if ($_ -match '^FAIL  ') { Write-Host "      $_" } }
    Assert-Step ($code -eq 0 -and $failed -eq 0 -and $skipped -eq 0 -and $passed -eq $total) 'Native and Windows worker tests' "total $total, passed $passed, failed $failed, skipped $skipped" 4
}
