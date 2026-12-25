$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts\extensions"
New-Item -ItemType Directory -Force $out | Out-Null
foreach ($browser in @("chrome","edge","firefox")) {
  $dest = Join-Path $out $browser
  Remove-Item -Recurse -Force $dest -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force $dest | Out-Null
  if ($browser -eq "firefox") {
    Copy-Item (Join-Path $root "extensions\firefox\*") $dest -Recurse -Force
  } else {
    Copy-Item (Join-Path $root "extensions\$browser\manifest.json") $dest
    Copy-Item (Join-Path $root "extensions\shared\*") $dest -Recurse -Force
  }
  Compress-Archive -Path (Join-Path $dest "*") -DestinationPath (Join-Path $out "SwiftFetch-$browser.zip") -Force
}
