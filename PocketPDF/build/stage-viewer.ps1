<#
.SYNOPSIS
  DEVELOPMENT ONLY. Builds the app and the worker, and stages the worker plus the pinned pdfium.dll beside the app so the viewer can open PDFs.
  The DLL comes only from third-party\pdfium-pin.json (pinned wheel, SHA-256 verified twice). It is never substituted.
  CVE-2026-130976 is INCONCLUSIVE for this DLL: do not distribute the output folder.
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\stage-viewer.ps1
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\stage-viewer.ps1 -WheelPath C:\path\to\pypdfium2-5.15.2-py3-none-win_amd64.whl
#>
[CmdletBinding()]
param([string]$Output, [string]$WheelPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Output) { $Output = Join-Path $root 'artifacts\viewer' }
$pin = Get-Content -LiteralPath (Join-Path $root 'third-party\pdfium-pin.json') -Raw | ConvertFrom-Json
New-Item -ItemType Directory -Force -Path $Output | Out-Null
$work = Join-Path $Output '_work'; New-Item -ItemType Directory -Force -Path $work | Out-Null

if (-not $WheelPath) {
    $WheelPath = Join-Path $work 'pypdfium2-win_amd64.whl'
    if (-not (Test-Path -LiteralPath $WheelPath)) { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12; Invoke-WebRequest -UseBasicParsing -Uri $pin.wheelUrl -OutFile $WheelPath }
}
$wheel = (Get-FileHash -Algorithm SHA256 -LiteralPath $WheelPath).Hash.ToLowerInvariant()
if ($wheel -ne $pin.wheelSha256) { throw "Wheel SHA-256 mismatch: expected $($pin.wheelSha256), actual $wheel. Nothing was staged." }

& dotnet publish (Join-Path $root 'src\PocketPDF.App\PocketPDF.App.csproj') -c Release -o $Output --no-self-contained
if ($LASTEXITCODE -ne 0) { throw "App publish failed ($LASTEXITCODE)" }
$workerOut = Join-Path $Output 'worker'
& dotnet publish (Join-Path $root 'src\PocketPDF.Worker\PocketPDF.Worker.csproj') -c Release -o $workerOut --no-self-contained
if ($LASTEXITCODE -ne 0) { throw "Worker publish failed ($LASTEXITCODE)" }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($WheelPath)
try {
    $entry = $zip.GetEntry($pin.dllEntry)
    if ($null -eq $entry) { throw "Entry $($pin.dllEntry) not found in the wheel." }
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $workerOut 'pdfium.dll'), $true)
} finally { $zip.Dispose() }
$dll = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $workerOut 'pdfium.dll')).Hash.ToLowerInvariant()
if ($dll -ne $pin.dllSha256) { Remove-Item -LiteralPath (Join-Path $workerOut 'pdfium.dll') -Force; throw "pdfium.dll SHA-256 mismatch: expected $($pin.dllSha256), actual $dll. The DLL was removed." }
Set-Content -LiteralPath (Join-Path $workerOut 'pdfium.sha256') -Value $pin.dllSha256 -NoNewline -Encoding ascii
Remove-Item -LiteralPath $work -Recurse -Force
Write-Host "Staged: $Output (run PocketPDF.exe). pdfium.dll verified: $dll"
