$ErrorActionPreference = "SilentlyContinue"
Remove-Item "HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.swiftfetch.host" -Recurse -Force
Remove-Item "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\com.swiftfetch.host" -Recurse -Force
Remove-Item "HKCU:\Software\Mozilla\NativeMessagingHosts\com.swiftfetch.host" -Recurse -Force
$startup = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Startup\SwiftFetch.lnk"
Remove-Item $startup -Force
Remove-Item (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\SwiftFetch.lnk") -Force
Remove-Item (Join-Path $env:LOCALAPPDATA "Programs\SwiftFetch") -Recurse -Force
