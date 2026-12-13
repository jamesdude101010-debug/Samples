# Runs the Stage 1 worker tests on Windows 10/11 x64. Needs the .NET 10 SDK. No network access.
# Run tools\s2-spike\run-s2-windows.ps1 first (it downloads and hash-verifies pdfium.dll into artifacts\s2),
# or pass -DllPath to a pdfium.dll whose SHA-256 is the pinned value.
#   powershell -ExecutionPolicy Bypass -File tools\stage1-windows\run-stage1-windows.ps1
# Results are written to test-results\stage1-windows. Nothing here is a result until you run it.
[CmdletBinding()]
param([string]$DllPath = '')

$ErrorActionPreference = 'Stop'
$dllHash = '42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29'
if ([Environment]::OSVersion.Platform -ne 'Win32NT') { Write-Host 'This script is for Windows.'; exit 2 }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $DllPath) { $DllPath = Join-Path $root 'artifacts\s2\pdfium.dll' }
if (-not (Test-Path -LiteralPath $DllPath)) { Write-Host "pdfium.dll not found at $DllPath. Run tools\s2-spike\run-s2-windows.ps1 first."; exit 3 }
$DllPath = (Resolve-Path -LiteralPath $DllPath).Path
$actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $DllPath).Hash.ToLowerInvariant()
if ($actual -ne $dllHash) { throw "pdfium.dll SHA-256 mismatch: expected $dllHash, got $actual" }

$out = Join-Path $root 'test-results\stage1-windows'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$os = Get-CimInstance Win32_OperatingSystem
@("OS: $($os.Caption) $($os.Version) $($os.OSArchitecture)", "dotnet SDK: $(& dotnet --version)", "pdfium.dll SHA-256: $actual",
  "Authenticode status: $((Get-AuthenticodeSignature -LiteralPath $DllPath).Status)") | Set-Content -Encoding UTF8 (Join-Path $out 'environment.txt')

$failed = $false
function Step([string]$Name, [scriptblock]$Body) {
    Write-Host "== $Name"
    & $Body *>&1 | Tee-Object -FilePath (Join-Path $out "$Name.txt")
    if ($LASTEXITCODE -ne 0) { Write-Host "FAILED: $Name (exit $LASTEXITCODE)"; $script:failed = $true }
}

Step 'build-main-tests'  { & dotnet build (Join-Path $root 'tests\PocketPDF.Tests') -c Release }
Step 'main-suite'        { & dotnet (Join-Path $root 'tests\PocketPDF.Tests\bin\Release\net10.0\PocketPDF.Tests.dll') }
Step 'build-native'      { & dotnet build (Join-Path $root 'tests\PocketPDF.Worker.IntegrationTests') -c Release }
# On Windows the integration run includes the WindowsOnlyTests class: job object membership, memory limit, no child process, pipe ACL.
Step 'native-and-windows' { $env:POCKETPDF_PDFIUM_PATH = $DllPath; & dotnet (Join-Path $root 'tests\PocketPDF.Worker.IntegrationTests\bin\Release\net10.0\PocketPDF.Worker.IntegrationTests.dll') }

Write-Host ''
Write-Host "Logs: $out"
Write-Host 'Report the SUMMARY lines and any FAIL lines. Not covered by this script (no automated check exists yet):'
Write-Host '  - the worker dies when the host process is killed (job kill-on-close)'
Write-Host '  - shared memory (not implemented in Stage 1)'
Write-Host '  - the S2 spike and its JavaScript trigger matrix: run tools\s2-spike\run-s2-windows.ps1 separately'
if ($failed) { exit 1 }
