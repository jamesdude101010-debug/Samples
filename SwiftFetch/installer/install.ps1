param(
  [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\SwiftFetch"),
  [string]$ChromeExtensionId = "",
  [string]$EdgeExtensionId = "",
  [switch]$RegisterFirefox
)
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force $InstallDir | Out-Null
Copy-Item (Join-Path $PSScriptRoot "..\src\SwiftFetch.App\bin\Release\net8.0-windows\*") $InstallDir -Recurse -Force
Copy-Item (Join-Path $PSScriptRoot "..\src\SwiftFetch.NativeHost\bin\Release\net8.0-windows\*") $InstallDir -Recurse -Force

$hostPath = Join-Path $InstallDir "SwiftFetch.NativeHost.exe"
$hostPathJson = $hostPath.Replace("\", "\\")
$templateChrome = Get-Content (Join-Path $PSScriptRoot "native-messaging\com.swiftfetch.chrome.json") -Raw
$templateEdge = Get-Content (Join-Path $PSScriptRoot "native-messaging\com.swiftfetch.edge.json") -Raw
$templateFirefox = Get-Content (Join-Path $PSScriptRoot "native-messaging\com.swiftfetch.firefox.json") -Raw
$manifestDir = Join-Path $InstallDir "NativeMessaging"
New-Item -ItemType Directory -Force $manifestDir | Out-Null

if ($ChromeExtensionId) {
  $chromeManifest = $templateChrome.Replace("SWIFTFETCH_HOST_PATH",$hostPathJson).Replace("SWIFTFETCH_EXTENSION_ID",$ChromeExtensionId)
  $chromeManifestPath = Join-Path $manifestDir "com.swiftfetch.chrome.json"; Set-Content -Encoding UTF8 $chromeManifestPath $chromeManifest
  New-Item -Path "HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.swiftfetch.host" -Force | New-ItemProperty -Name "(default)" -Value $chromeManifestPath -PropertyType String -Force | Out-Null
}
if ($EdgeExtensionId) {
  $edgeManifest = $templateEdge.Replace("SWIFTFETCH_HOST_PATH",$hostPathJson).Replace("SWIFTFETCH_EXTENSION_ID",$EdgeExtensionId)
  $edgeManifestPath = Join-Path $manifestDir "com.swiftfetch.edge.json"; Set-Content -Encoding UTF8 $edgeManifestPath $edgeManifest
  New-Item -Path "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\com.swiftfetch.host" -Force | New-ItemProperty -Name "(default)" -Value $edgeManifestPath -PropertyType String -Force | Out-Null
}
if ($RegisterFirefox) {
  $firefoxManifest = $templateFirefox.Replace("SWIFTFETCH_HOST_PATH",$hostPathJson)
  $firefoxManifestPath = Join-Path $manifestDir "com.swiftfetch.firefox.json"; Set-Content -Encoding UTF8 $firefoxManifestPath $firefoxManifest
  New-Item -Path "HKCU:\Software\Mozilla\NativeMessagingHosts\com.swiftfetch.host" -Force | New-ItemProperty -Name "(default)" -Value $firefoxManifestPath -PropertyType String -Force | Out-Null
}

$startup = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Startup\SwiftFetch.lnk"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($startup)
$shortcut.TargetPath = Join-Path $InstallDir "SwiftFetch.exe"
$shortcut.Arguments = "--background"
$shortcut.Save()

Write-Host "SwiftFetch installed to $InstallDir"
