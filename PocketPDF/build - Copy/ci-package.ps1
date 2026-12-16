<#
.SYNOPSIS
  Creates and verifies the distributable ZIPs, then starts the application from each extracted ZIP.
    A framework-dependent  needs the .NET 10 Desktop Runtime on the target PC
    B self-contained       includes the runtime (downloads runtime packs from nuget.org at build time)
    C portable             self-contained plus portable.flag, so data stays beside the program
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\ci-package.ps1
#>
[CmdletBinding()]
param(
    [string]$Artifacts, [int]$BuildNumber = -1, [switch]$SkipSelfContained, [switch]$SkipLaunchTest,
    [switch]$ScriptTestOnly, [string]$StandInFramework, [string]$StandInSelfContained
)
. (Join-Path $PSScriptRoot 'ci-common.ps1')
$Artifacts = Initialize-Artifacts $Artifacts
$number = Get-BuildNumber $BuildNumber

function New-Package([string]$kind, [string]$folder, [string]$packages, [string]$version, [string[]]$mustContain, [string[]]$mustNotContain) {
    $zipName = "PocketPDF-$version.$number-$kind-win-x64.zip"
    $zip = Join-Parts $packages $zipName
    Compress-Archive -Path (Join-Parts $folder '*') -DestinationPath $zip -Force
    $extract = Reset-Folder $Artifacts "packages-extracted/$kind"
    Expand-Archive -LiteralPath $zip -DestinationPath $extract
    $missing = @($mustContain | Where-Object { $f = Join-Parts $extract $_; -not ((Test-Path -LiteralPath $f) -and ($_ -eq 'portable.flag' -or (Get-Item -LiteralPath $f).Length -gt 0)) })
    Assert-Step ($missing.Count -eq 0) "Package $kind" "Extracted ZIP has the required files $($missing -join ', ')" 9
    $unexpected = @($mustNotContain | Where-Object { Test-Path -LiteralPath (Join-Parts $extract $_) })
    Assert-Step ($unexpected.Count -eq 0) "Package $kind" "No unexpected files $($unexpected -join ', ')" 9
    $different = @(Compare-Folders $folder $extract)
    Assert-Step ($different.Count -eq 0) "Package $kind" "Every extracted file matches the published file (SHA-256) $($different -join ', ')" 9
    $expectedMode = 'self-contained'
    if ($kind -eq 'framework-dependent') { $expectedMode = 'framework-dependent' }
    if ($ScriptTestOnly) { Add-Skip "Runtime mode $kind" 'stand-in is not a real publish (script test)' }
    else {
        $mode = Get-RuntimeMode (Join-Parts $extract 'PocketPDF.runtimeconfig.json')
        Assert-Step ($mode -eq $expectedMode) "Runtime mode $kind" "runtimeconfig.json declares: $mode" 9
    }
    Add-Result 'PASS' "Package $kind" ("{0} ({1:0.0} MB)" -f $zipName, ((Get-Item -LiteralPath $zip).Length / 1MB))

    if ($SkipLaunchTest) { Add-Skip "Launch $kind" 'not run'; return }
    $exeName = $mustContain[0]
    # Only for script tests on Linux or macOS: extracting a ZIP there drops the execute permission.
    if ($ScriptTestOnly -and -not $OnWindows) { & chmod +x (Join-Parts $extract $exeName) }
    $smokeArguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Parts $PSScriptRoot 'ci-smoke.ps1'), '-Artifacts', $Artifacts,
        '-Exe', (Join-Parts $extract $exeName), '-Label', "package-$kind", '-StageName', "smoke-package-$kind", '-StartupOnly', '-Isolated')
    if ($kind -ne 'framework-dependent') { $smokeArguments += '-ExpectOwnRuntime' }
    if ($ScriptTestOnly) { $smokeArguments += '-ScriptTestOnly' }
    & (Get-Process -Id $PID).Path @smokeArguments | Out-Host
    $code = $LASTEXITCODE
    if ($ScriptTestOnly -and $code -eq 10) { Add-Skip "Launch $kind" 'stand-in started; window check needs Windows' }
    else { Assert-Step ($code -eq 0) "Launch $kind" "Application started and closed from the extracted ZIP (exit $code)" 9 }
}

Invoke-Stage $Artifacts 'package' $ScriptTestOnly.IsPresent {
    Set-Location -LiteralPath $RepoRoot
    $packages = Reset-Folder $Artifacts 'packages'
    $project = Join-Parts $RepoRoot 'src' 'PocketPDF.App' 'PocketPDF.App.csproj'
    $version = (Get-ProjectProperties $project @('VersionPrefix')).VersionPrefix
    $suffix = '.exe'
    if ($ScriptTestOnly -and -not $OnWindows) { $suffix = '' }
    $app = @("PocketPDF$suffix", 'PocketPDF.dll', 'PocketPDF.runtimeconfig.json')
    $runtime = @('coreclr.dll', 'hostfxr.dll', 'PresentationFramework.dll', 'wpfgfx_cor3.dll')
    if ($ScriptTestOnly) { $runtime = @('coreclr.dll') }

    function Publish([string]$kind, [string[]]$options, [string]$standIn) {
        $out = Reset-Folder $Artifacts "publish/$kind"
        if ($ScriptTestOnly) { Copy-Item -Path (Join-Parts $standIn '*') -Destination $out -Recurse }
        else {
            $code = Invoke-Logged $Artifacts "publish-$kind.log" 'dotnet' (@('publish', $project, '-c', 'Release', '-o', $out, "-p:BuildNumber=$number") + $options)
            if ($code -ne 0) { Show-Matches $Artifacts "publish-$kind.log" ': (error|warning) ' }
            Assert-Step ($code -eq 0) "Publish $kind" "dotnet publish (exit $code)" 9
        }
        return $out
    }

    $framework = Publish 'framework-dependent' @() $StandInFramework
    New-Package 'framework-dependent' $framework $packages $version $app @($runtime[0], 'portable.flag', 'Data')

    if ($SkipSelfContained) { Add-Skip 'Package self-contained' 'not built'; Add-Skip 'Package portable' 'not built' }
    else {
        $full = Publish 'self-contained' @('-r', 'win-x64', '--self-contained', 'true') $StandInSelfContained
        New-Package 'self-contained' $full $packages $version ($app + $runtime) @('portable.flag', 'Data')
        $portable = Reset-Folder $Artifacts 'publish/portable'
        Copy-Item -Path (Join-Parts $full '*') -Destination $portable -Recurse
        Set-Content -LiteralPath (Join-Parts $portable 'portable.flag') -Value 'Settings are stored in the Data folder beside this file.'
        Set-Content -LiteralPath (Join-Parts $portable 'README-PORTABLE.txt') -Value "PocketPDF $version.$number portable, Windows x64.`r`nExtract to a folder you can write to and run PocketPDF.exe. No installation is needed.`r`nSettings, recent-file paths and logs are kept in the Data folder. This is a development build."
        New-Package 'portable' $portable $packages $version ($app + $runtime + @('portable.flag')) @('Data')
    }

    $sums = @(Get-ChildItem -LiteralPath $packages -Filter '*.zip' | Sort-Object Name | ForEach-Object { "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLower())  $($_.Name)" })
    $sumsFile = Join-Parts $packages 'SHA256SUMS.txt'
    $sums | Set-Content -LiteralPath $sumsFile -Encoding ASCII
    $wrong = @(Test-Checksums $sumsFile)
    Assert-Step ($sums.Count -gt 0 -and $wrong.Count -eq 0) 'Checksums' "$($sums.Count) ZIP checksums written, read back and verified $($wrong -join ', ')" 9
    ConvertTo-Json -InputObject ([pscustomobject]@{ version = "$version.$number"; commit = "$env:GITHUB_SHA"; builtUtc = (Get-Date).ToUniversalTime().ToString('u'); sdk = "$(& dotnet --version)"; scriptTestOnly = [bool]$ScriptTestOnly }) |
        Set-Content -LiteralPath (Join-Parts $packages 'build-info.json') -Encoding UTF8
}
