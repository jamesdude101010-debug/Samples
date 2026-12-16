# Shared by the pipeline scripts. Dot-source it; do not run it.
#
# Exit codes used by every pipeline script:
#   0  every mandatory check passed
#   1  unexpected script error
#   2  missing requirement
#   3  restore or build failed
#   4  automated tests failed
#   5  build output verification failed
#   6  startup test failed (process or main window)
#   7  GUI smoke test failed
#   8  in-app UI self-test failed
#   9  packaging failed
#  10  INCOMPLETE: nothing failed, but at least one step was skipped. This is not a pass.
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path -Parent $PSScriptRoot
$OnWindows = $env:OS -eq 'Windows_NT'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_UI_LANGUAGE = 'en'   # build summaries are parsed

function Join-Parts { return [IO.Path]::Combine([string[]]$args) }

# Creates the artifacts folder. Refuses a non-empty folder that these scripts did not create.
function Initialize-Artifacts([string]$path) {
    if (-not $path) { $path = Join-Parts $RepoRoot 'artifacts' }
    $marker = Join-Parts $path '.pocketpdf-artifacts'
    if ((Test-Path -LiteralPath $path) -and (Get-ChildItem -LiteralPath $path -Force) -and -not (Test-Path -LiteralPath $marker)) {
        Write-Host "[FAIL] '$path' is not empty and was not created by these scripts. It was left untouched."
        exit 2
    }
    New-Item -ItemType Directory -Force -Path $path, (Join-Parts $path 'logs'), (Join-Parts $path 'results') | Out-Null
    if (-not (Test-Path -LiteralPath $marker)) { New-Item -ItemType File -Path $marker | Out-Null }
    return (Resolve-Path -LiteralPath $path).Path
}

# Removes a folder that lies inside the artifacts folder.
function Reset-Folder([string]$artifacts, [string]$relative) {
    $folder = Join-Parts $artifacts $relative
    if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    return $folder
}

function Add-Result([string]$status, [string]$step, [string]$text) {
    $script:Checks.Add([pscustomobject]@{ status = $status; step = $step; text = $text })
    Write-Host "[$status] $step - $text"
}

# Records a check. On failure the stage stops with the given exit code.
function Assert-Step([bool]$ok, [string]$step, [string]$text, [int]$code) {
    if ($ok) { Add-Result 'PASS' $step $text; return }
    Add-Result 'FAIL' $step $text
    $script:StageCode = $code
    throw 'POCKETPDF-STOP'
}

# Records a check without stopping, so that more evidence can be collected. The first failure sets the exit code.
function Test-Step([bool]$ok, [string]$step, [string]$text, [int]$code) {
    if ($ok) { Add-Result 'PASS' $step $text; return $true }
    Add-Result 'FAIL' $step $text
    if ($script:StageCode -eq 0) { $script:StageCode = $code }
    return $false
}

function Add-Skip([string]$step, [string]$why) { Add-Result 'SKIP' $step $why }

# Runs a native program, saves all output to a log and returns the exit code.
function Invoke-Logged([string]$artifacts, [string]$logName, [string]$program, [string[]]$arguments) {
    $log = Join-Parts $artifacts 'logs' $logName
    Write-Host "      > $program $($arguments -join ' ')"
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'   # Windows PowerShell 5.1 treats native stderr as a script error under 'Stop'
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        & $program @arguments 2>&1 | ForEach-Object { "$_" } | Set-Content -LiteralPath $log -Encoding UTF8
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previous }
    Write-Host ("      exit $code after {0:0}s; log: $log" -f $watch.Elapsed.TotalSeconds)
    return $code
}

function Show-Matches([string]$artifacts, [string]$logName, [string]$pattern, [int]$first = 40) {
    Get-Content -LiteralPath (Join-Parts $artifacts 'logs' $logName) | Where-Object { $_ -match $pattern } |
        Select-Object -Unique -First $first | ForEach-Object { Write-Host "      $_" }
}

# Runs a native program and returns its standard output, discarding error text. The caller checks $LASTEXITCODE.
# Under 'Stop', Windows PowerShell 5.1 can turn redirected error text into a script error.
function Invoke-Quiet([string]$program, [string[]]$arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { return @(& $program @arguments 2>$null) }
    finally { $ErrorActionPreference = $previous }
}

# True when every name is stored in the file as UTF-16 text, the encoding .NET uses for resource names.
function Test-ResourceNames([string]$path, [string[]]$names) {
    $oneBytePerCharacter = [Text.Encoding]::GetEncoding(28591)
    $content = $oneBytePerCharacter.GetString([IO.File]::ReadAllBytes($path))
    foreach ($name in $names) {
        if (-not $content.Contains($oneBytePerCharacter.GetString([Text.Encoding]::Unicode.GetBytes($name)))) { return $false }
    }
    return $true
}

# 'self-contained', 'framework-dependent' or 'unknown', read from a published runtimeconfig.json.
function Get-RuntimeMode([string]$runtimeConfig) {
    $options = (Get-Content -LiteralPath $runtimeConfig -Raw | ConvertFrom-Json).runtimeOptions
    $names = @($options.PSObject.Properties | ForEach-Object { $_.Name })
    if ($names -contains 'includedFrameworks') { return 'self-contained' }
    if ($names -contains 'framework' -or $names -contains 'frameworks') { return 'framework-dependent' }
    return 'unknown'
}

# Returns the relative names of files that are missing or different in the second folder, or extra in it.
function Compare-Folders([string]$expected, [string]$actual) {
    function Get-Hashes([string]$root) {
        $full = (Resolve-Path -LiteralPath $root).Path
        $map = @{}
        Get-ChildItem -LiteralPath $full -Recurse -File -Force | ForEach-Object {
            $map[$_.FullName.Substring($full.Length + 1)] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
        return $map
    }
    $a = Get-Hashes $expected
    $b = Get-Hashes $actual
    return @(@($a.Keys) + @($b.Keys) | Sort-Object -Unique | Where-Object { $a[$_] -ne $b[$_] })
}

# Returns the entries of a SHA256SUMS file that do not match the files beside it.
function Test-Checksums([string]$sumsFile) {
    $folder = Split-Path -Parent $sumsFile
    return @(Get-Content -LiteralPath $sumsFile | Where-Object { $_ } | ForEach-Object {
        $hash, $name = $_ -split '  ', 2
        $file = Join-Parts $folder $name
        if (-not (Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hash) { $name } })
}

# Asks MSBuild for evaluated project values, so that no output path is assumed.
function Get-ProjectProperties([string]$project, [string[]]$names, [string[]]$extra = @()) {
    $arguments = @('msbuild', $project, '-p:Configuration=Release') + $extra + @($names | ForEach-Object { "-getProperty:$_" })
    $output = (& dotnet @arguments) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "MSBuild could not evaluate $project`n$output" }
    if ($names.Count -eq 1) { return @{ $names[0] = $output.Trim() } }
    $values = @{}
    ($output | ConvertFrom-Json).Properties.PSObject.Properties | ForEach-Object { $values[$_.Name] = $_.Value }
    return $values
}

function Get-BuildNumber([int]$given) {
    $number = $given
    if ($number -lt 0) { $number = 0; if ($env:CI_BUILD_NUMBER) { $number = [int]$env:CI_BUILD_NUMBER } }
    # Windows file versions hold 0-65535 in each part.
    return $number % 65536
}

# Runs one stage and always writes its result file.
function Invoke-Stage([string]$artifacts, [string]$stage, [bool]$scriptTestOnly, [scriptblock]$body) {
    $script:Checks = New-Object System.Collections.Generic.List[object]
    $script:StageCode = 0
    $resultFile = Join-Parts $artifacts 'results' "$stage.json"
    if (Test-Path -LiteralPath $resultFile) { Remove-Item -LiteralPath $resultFile -Force }
    Write-Host "=== PocketPDF stage: $stage ==="
    if ($scriptTestOnly) { Write-Host 'SCRIPT TEST ONLY - THIS IS NOT A WINDOWS VALIDATION' }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try { & $body }
    catch {
        if ($_.Exception.Message -ne 'POCKETPDF-STOP') {
            Add-Result 'FAIL' 'Script' "Unexpected error: $($_.Exception.Message)"
            Write-Host $_.InvocationInfo.PositionMessage
            if ($script:StageCode -eq 0) { $script:StageCode = 1 }
        }
    }
    $code = $script:StageCode
    if ($code -eq 0 -and @($script:Checks | Where-Object { $_.status -eq 'FAIL' }).Count -gt 0) { $code = 1 }
    if ($code -eq 0 -and @($script:Checks | Where-Object { $_.status -eq 'SKIP' }).Count -gt 0) { $code = 10 }
    if ($code -eq 0 -and $script:Checks.Count -eq 0) { $code = 1 }   # a stage that checked nothing has not passed
    $outcome = switch ($code) { 0 { 'PASS' } 10 { 'INCOMPLETE' } default { 'FAIL' } }
    $result = [pscustomobject]@{
        stage = $stage; outcome = $outcome; exitCode = $code; scriptTestOnly = $scriptTestOnly
        seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1); checks = @($script:Checks.ToArray())
    }
    ConvertTo-Json -InputObject $result -Depth 4 | Set-Content -LiteralPath $resultFile -Encoding UTF8
    # A readable log of this stage, written from the recorded checks.
    $stageLog = @("Stage: $stage", "Finished (UTC): $((Get-Date).ToUniversalTime().ToString('u'))")
    if ($scriptTestOnly) { $stageLog += 'SCRIPT TEST ONLY - THIS IS NOT A WINDOWS VALIDATION' }
    $stageLog += @($script:Checks | ForEach-Object { "[$($_.status)] $($_.step) - $($_.text)" })
    $stageLog += "Outcome: $outcome (exit $code)"
    $stageLog | Set-Content -LiteralPath (Join-Parts $artifacts 'logs' "stage-$stage.log") -Encoding UTF8
    Write-Host "=== $stage : $outcome (exit $code) ==="
    exit $code
}
