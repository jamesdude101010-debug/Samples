param(
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) "final")
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$stage = Join-Path $OutputDirectory "stage"
if (Test-Path $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage "app"), (Join-Path $stage "native-host"), (Join-Path $stage "extensions") | Out-Null
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null

$nugetSource = "https://api.nuget.org/v3/index.json"
dotnet publish src\SwiftFetch.App\SwiftFetch.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true "-p:RestoreSources=$nugetSource" -o (Join-Path $stage "app")
if ($LASTEXITCODE -ne 0) { throw "Publishing SwiftFetch failed." }
dotnet publish src\SwiftFetch.NativeHost\SwiftFetch.NativeHost.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true "-p:RestoreSources=$nugetSource" -o (Join-Path $stage "native-host")
if ($LASTEXITCODE -ne 0) { throw "Publishing the browser native host failed." }

powershell.exe -ExecutionPolicy Bypass -File extensions\build.ps1
if ($LASTEXITCODE -ne 0) { throw "Building browser extensions failed." }
foreach ($browser in @("chrome", "edge", "firefox")) {
    $archive = Join-Path $root "artifacts\extensions\SwiftFetch-$browser.zip"
    Copy-Item -LiteralPath $archive -Destination (Join-Path $stage "extensions") -Force
    Copy-Item -LiteralPath $archive -Destination (Join-Path $OutputDirectory "SwiftFetch-$browser-extension.zip") -Force
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot "uninstall.ps1") -Destination (Join-Path $stage "uninstall.ps1") -Force
$payload = Join-Path $stage "SwiftFetchPayload.zip"
$stageSetup = Join-Path $stage "setup"
Compress-Archive -Path (Join-Path $stage "app"), (Join-Path $stage "native-host"), (Join-Path $stage "extensions"), (Join-Path $stage "uninstall.ps1") -DestinationPath $payload -CompressionLevel Optimal -Force
dotnet publish installer\SwiftFetch.Setup\SwiftFetch.Setup.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true "-p:RestoreSources=$nugetSource" "-p:SwiftFetchPayload=$payload" -o $stageSetup
if ($LASTEXITCODE -ne 0) { throw "Publishing the setup executable failed." }
$target = Join-Path $OutputDirectory "SwiftFetch-Setup.exe"
Copy-Item -LiteralPath (Join-Path $stageSetup "SwiftFetch-Setup.exe") -Destination $target -Force
Remove-Item -LiteralPath $stage -Recurse -Force
Write-Host "Created $target and the Chrome, Edge, and Firefox extension archives in $OutputDirectory."
