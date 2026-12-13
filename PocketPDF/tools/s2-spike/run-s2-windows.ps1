# Runs the S2 PDFium spike on Windows 10/11 x64. Needs the .NET 10 SDK. Python is not needed.
# The only network access is one download of the pinned wheel (skip it with -WheelPath).
#   powershell -ExecutionPolicy Bypass -File tools\s2-spike\run-s2-windows.ps1
[CmdletBinding()]
param([string]$WheelPath = '')

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$wheelUrl = 'https://files.pythonhosted.org/packages/fe/7f/8aa446529fa14523e5c18f89e823afc95526689f76a75efe68a82a10d850/pypdfium2-5.15.2-py3-none-win_amd64.whl'
$wheelHash = '74d1bace34fb01c660d0b64344d5a4b7d276942b7c6623c88ab59ea21c5acfbd'
$dllHash = '42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29'

function Assert-Hash([string]$File, [string]$Expected) {
    $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $File).Hash.ToLowerInvariant()
    if ($actual -ne $Expected) { throw "SHA-256 mismatch for $(Split-Path -Leaf $File): expected $Expected, got $actual" }
    Write-Host "Verified SHA-256 of $(Split-Path -Leaf $File)"
}

if ([Environment]::OSVersion.Platform -ne 'Win32NT') { Write-Host 'This script is for Windows.'; exit 2 }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$work = Join-Path $root 'artifacts\s2'
$out = Join-Path $work 'results'
New-Item -ItemType Directory -Force -Path $out | Out-Null

if (-not $WheelPath) {
    $WheelPath = Join-Path $work 'pypdfium2-5.15.2-py3-none-win_amd64.whl'
    if (-not (Test-Path -LiteralPath $WheelPath)) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -UseBasicParsing -Uri $wheelUrl -OutFile $WheelPath
    }
}
$WheelPath = (Resolve-Path -LiteralPath $WheelPath).Path
Assert-Hash $WheelPath $wheelHash

# Extract only the DLL. Nothing else in the wheel is used or run.
$dll = Join-Path $work 'pdfium.dll'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($WheelPath)
try {
    $entry = $zip.GetEntry('pypdfium2_raw/pdfium.dll')
    if ($null -eq $entry) { throw 'pdfium.dll not found in the wheel' }
    [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dll, $true)
} finally { $zip.Dispose() }
Assert-Hash $dll $dllHash

# Machine description for the report. No user name, machine name or paths.
$os = Get-CimInstance Win32_OperatingSystem
$cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
$ram = [Math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
@(
    "OS: $($os.Caption) $($os.Version) $($os.OSArchitecture)"
    "CPU: $($cpu.Name.Trim()) ($($cpu.NumberOfLogicalProcessors) logical)"
    "RAM GiB: $ram"
    "dotnet SDK: $(& dotnet --version)"
    "pdfium.dll SHA-256: $dllHash"
    "Authenticode status: $((Get-AuthenticodeSignature -LiteralPath $dll).Status)"
) | Set-Content -Encoding UTF8 -Path (Join-Path $out 'environment.txt')

$project = Join-Path $root 'tools\s2-spike\S2Spike'
& dotnet build $project -c Release
if ($LASTEXITCODE -ne 0) { Write-Host 'S2: BUILD FAILED'; exit 1 }
& dotnet run --project $project -c Release --no-build -- run $dll (Join-Path $root 'tests\fixtures\pdf') (Join-Path $root 'tools\s2-spike\fixtures') $out
$code = $LASTEXITCODE
Write-Host ''
if ($code -eq 0) { Write-Host 'S2 WINDOWS RUN: PASS' } else { Write-Host "S2 WINDOWS RUN: FAIL (exit $code)" }
Write-Host 'Send back the .txt files in artifacts\s2\results. If a check failed, look through them for private paths first.'
exit $code
