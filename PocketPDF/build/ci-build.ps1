<#
.SYNOPSIS  Environment check, dependency restore, Release build of the whole solution, and output verification.
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\ci-build.ps1
#>
[CmdletBinding()]
param(
    [string]$Artifacts, [int]$BuildNumber = -1, [string]$Solution, [string]$AppProject,
    [switch]$ScriptTestOnly   # tests this script with a stand-in project; proves nothing about Windows
)
. (Join-Path $PSScriptRoot 'ci-common.ps1')
if (-not $Solution) { $Solution = Join-Parts $RepoRoot 'PocketPDF.sln' }
if (-not $AppProject) { $AppProject = Join-Parts $RepoRoot 'src' 'PocketPDF.App' 'PocketPDF.App.csproj' }
$Artifacts = Initialize-Artifacts $Artifacts
$number = Get-BuildNumber $BuildNumber
$appInfo = Join-Parts $Artifacts 'results' 'app.json'
if (Test-Path -LiteralPath $appInfo) { Remove-Item -LiteralPath $appInfo -Force }   # never reuse an old build's result

Invoke-Stage $Artifacts 'build' $ScriptTestOnly.IsPresent {
    Set-Location -LiteralPath $RepoRoot
    if ($ScriptTestOnly) { Add-Skip 'Windows x64' 'script test' }
    else {
        Assert-Step ($OnWindows -and [Environment]::Is64BitOperatingSystem) 'Windows x64' "OS: $([Environment]::OSVersion.VersionString)" 2
    }
    Assert-Step ($null -ne (Get-Command dotnet -ErrorAction SilentlyContinue)) 'dotnet' 'dotnet command found (install the .NET 10 SDK x64 if not)' 2
    $sdks = @(& dotnet --list-sdks)
    $selected = "$(Invoke-Quiet 'dotnet' @('--version') | Select-Object -First 1)"
    $selectedOk = $LASTEXITCODE -eq 0 -and "$selected" -match '^10\.'
    # Only versions are recorded. Environment variables are never written to logs.
    @("OS: $([Environment]::OSVersion.VersionString)", "PowerShell: $($PSVersionTable.PSVersion)",
      "Runner image: $env:ImageOS $env:ImageVersion", "Build configuration: Release", "Commit: $env:GITHUB_SHA",
      "Run id: $env:GITHUB_RUN_ID", "Repository: $env:GITHUB_REPOSITORY", "Selected SDK: $selected", 'Installed SDKs:') + $sdks +
      @('Installed runtimes:') + @(& dotnet --list-runtimes) |
        Set-Content -LiteralPath (Join-Parts $Artifacts 'logs' 'environment.log') -Encoding UTF8
    Assert-Step $selectedOk 'SDK detected' ".NET SDK selected by global.json: $selected" 2
    if (-not $ScriptTestOnly) {
        $desktop = (& dotnet --list-runtimes) -match '^Microsoft\.WindowsDesktop\.App 10\.'
        Assert-Step ([bool]$desktop) 'Desktop runtime' '.NET 10 Desktop Runtime installed' 2
    }

    $code = Invoke-Logged $Artifacts 'restore.log' 'dotnet' @('restore', $Solution)
    if ($code -ne 0) { Show-Matches $Artifacts 'restore.log' 'error' }
    Assert-Step ($code -eq 0) 'Restore' "Dependency restore for the whole solution (exit $code)" 3
    $unresolved = @(Get-Content -LiteralPath (Join-Parts $Artifacts 'logs' 'restore.log') | Where-Object { $_ -match '\b(warning|error) NU\d+' })
    Assert-Step ($unresolved.Count -eq 0) 'Dependencies resolved' "No NuGet warnings or unresolved packages ($($unresolved.Count))" 3

    $code = Invoke-Logged $Artifacts 'build.log' 'dotnet' @('build', $Solution, '-c', 'Release', '--no-restore', '--no-incremental',
        '-warnaserror', "-p:BuildNumber=$number")
    if ($code -ne 0) { Show-Matches $Artifacts 'build.log' ': (error|warning) ' }
    Assert-Step ($code -eq 0) 'Release build' "Whole solution, Release, warnings are errors (exit $code)" 3
    $buildLog = Get-Content -LiteralPath (Join-Parts $Artifacts 'logs' 'build.log')
    $warnings = "$($buildLog -match '^\s*\d+ Warning\(s\)' | Select-Object -Last 1)".Trim()
    $errors = "$($buildLog -match '^\s*\d+ Error\(s\)' | Select-Object -Last 1)".Trim()
    Assert-Step ($warnings -eq '0 Warning(s)' -and $errors -eq '0 Error(s)') 'No warnings' "Build summary: $warnings, $errors" 3
    $listed = @(& dotnet sln $Solution list | Where-Object { $_ -match 'proj$' })
    $notBuilt = @($listed | Where-Object { $name = [IO.Path]::GetFileNameWithoutExtension(($_ -replace '\\', '/')); -not ($buildLog -match "^\s+$([regex]::Escape($name)) -> ") })
    Assert-Step ($listed.Count -gt 0 -and $notBuilt.Count -eq 0) 'All projects built' "$($listed.Count - $notBuilt.Count) of $($listed.Count) solution projects produced output $($notBuilt -join ', ')" 3

    # --- output verification, using paths evaluated from the project itself
    $p = Get-ProjectProperties $AppProject @('TargetDir', 'AssemblyName', 'TargetFramework', 'OutputType', 'FileVersion', 'MSBuildProjectDirectory', 'MSBuildProjectName', 'IntermediateOutputPath') @("-p:BuildNumber=$number")
    $dir = $p.TargetDir
    $name = $p.AssemblyName
    $suffix = '.exe'
    if ($ScriptTestOnly -and -not $OnWindows) { $suffix = '' }
    $exe = Join-Parts $dir "$name$suffix"
    Assert-Step ((Test-Path -LiteralPath $exe -PathType Leaf) -and (Get-Item -LiteralPath $exe).Length -gt 0) 'Executable generated' "$exe" 5
    foreach ($file in "$name.dll", "$name.runtimeconfig.json", "$name.deps.json") {
        $path = Join-Parts $dir $file
        Assert-Step ((Test-Path -LiteralPath $path) -and (Get-Item -LiteralPath $path).Length -gt 0) 'Runtime files' "$file exists and is not empty" 5
    }
    [xml]$projectXml = Get-Content -LiteralPath $AppProject -Raw
    $references = @($projectXml.SelectNodes('//ProjectReference') | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension(($_.Include -replace '\\', '/')) })
    $missing = @($references | Where-Object { -not (Test-Path -LiteralPath (Join-Parts $dir "$_.dll")) })
    Assert-Step ($missing.Count -eq 0) 'Project libraries' "$($references.Count) referenced project libraries present $($missing -join ', ')" 5

    $intermediate = $p.IntermediateOutputPath -replace '\\', [IO.Path]::DirectorySeparatorChar
    if (-not [IO.Path]::IsPathRooted($intermediate)) { $intermediate = Join-Parts $p.MSBuildProjectDirectory $intermediate }
    # Named exactly: the WPF markup compiler can leave files for its temporary *_wpftmp project in the same folder.
    $assemblyInfo = Join-Parts $intermediate "$($p.MSBuildProjectName).AssemblyInfo.cs"
    $isRelease = (Test-Path -LiteralPath $assemblyInfo) -and (Get-Content -LiteralPath $assemblyInfo -Raw) -match 'AssemblyConfigurationAttribute\("Release"\)'
    $compiled = Join-Parts $intermediate "$name.dll"
    $same = (Test-Path -LiteralPath $compiled) -and (Get-FileHash -LiteralPath $compiled).Hash -eq (Get-FileHash -LiteralPath (Join-Parts $dir "$name.dll")).Hash
    Assert-Step ($isRelease -and $same) 'Release configuration' 'The output assembly is the one compiled as Release' 5

    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Parts $dir "$name.dll")).FileVersion
    Assert-Step ($version -eq $p.FileVersion -and $version.EndsWith(".$number")) 'Version' "File version $version, build number $number" 5

    if ($ScriptTestOnly) { Add-Skip 'WPF output' 'PE header, runtime framework and compiled XAML checks (script test)' }
    else {
        $bytes = [IO.File]::ReadAllBytes($exe)
        $pe = [BitConverter]::ToInt32($bytes, 0x3C)
        $machine = [BitConverter]::ToUInt16($bytes, $pe + 4)
        $subsystem = [BitConverter]::ToUInt16($bytes, $pe + 24 + 68)
        Assert-Step ($bytes[0] -eq 0x4D -and $bytes[1] -eq 0x5A -and $machine -eq 0x8664 -and $subsystem -eq 2) 'Windows executable' ('x64 Windows GUI program (machine 0x{0:X4}, subsystem {1})' -f $machine, $subsystem) 5
        $config = Get-Content -LiteralPath (Join-Parts $dir "$name.runtimeconfig.json") -Raw
        Assert-Step ($config -match 'Microsoft\.WindowsDesktop\.App') 'Desktop framework' 'runtimeconfig.json requires the Windows Desktop runtime' 5
        Assert-Step (Test-ResourceNames (Join-Parts $dir "$name.dll") @('mainwindow.baml', 'views/homeview.baml')) 'XAML compiled' 'Compiled XAML resources are inside the assembly' 5
    }
    ConvertTo-Json -InputObject ([pscustomobject]@{ exe = $exe; targetDir = $dir; fileVersion = $version; buildNumber = $number }) |
        Set-Content -LiteralPath (Join-Parts $Artifacts 'results' 'app.json') -Encoding UTF8
}
