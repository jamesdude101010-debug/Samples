<#
.SYNOPSIS
  Startup and GUI tests of a built application. Four results are reported separately:
    1 process startup       the program starts, logs startup and stays alive
    2 main window           a responding window titled PocketPDF appears and closes normally
    3 UI interaction        Windows UI Automation clicks through the running app
    4 in-app UI self-test   the app drives its own controls, saves screenshots and checks restart persistence
  Passing level 1 or 2 does not show that the interface works.
.EXAMPLE   powershell -ExecutionPolicy Bypass -File build\ci-smoke.ps1
#>
[CmdletBinding()]
param(
    [string]$Artifacts, [string]$Exe, [string]$Label = 'build', [string]$StageName = 'smoke',
    [int]$MinimumAliveSeconds = 10, [int]$LaunchTimeoutSeconds = 60, [int]$UiTimeoutSeconds = 300,
    [switch]$StartupOnly, [switch]$SkipGui, [switch]$SkipSelfTest, [switch]$ScriptTestOnly,
    [switch]$Isolated,          # run from a new temporary folder outside the project
    [switch]$ExpectOwnRuntime   # the application must load the .NET runtime from its own folder
)
. (Join-Path $PSScriptRoot 'ci-common.ps1')
. (Join-Path $PSScriptRoot 'gui-smoke.ps1')
$Artifacts = Initialize-Artifacts $Artifacts

function Read-AppLog([string]$dataFolder) {
    $folder = Join-Parts $dataFolder 'logs'
    if (-not (Test-Path -LiteralPath $folder)) { return '' }
    return (@(Get-ChildItem -LiteralPath $folder -Filter '*.log' | ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw }) -join "`n")
}

Invoke-Stage $Artifacts $StageName $ScriptTestOnly.IsPresent {
    if (-not $Exe) {
        $info = Join-Parts $Artifacts 'results' 'app.json'
        Assert-Step (Test-Path -LiteralPath $info) 'Build result' 'A successful ci-build result exists' 5
        $Exe = (Get-Content -LiteralPath $info -Raw | ConvertFrom-Json).exe
    }
    Assert-Step (Test-Path -LiteralPath $Exe -PathType Leaf) 'Executable' "$Exe" 5
    $work = Reset-Folder $Artifacts "smoke/$Label"
    $logs = Join-Parts $Artifacts 'logs'
    # A copy with portable.flag runs the ordinary startup path with separate data; the user's settings are not used.
    $runRoot = $work
    if ($Isolated) { $runRoot = Join-Parts ([IO.Path]::GetFullPath([IO.Path]::GetTempPath())) "PocketPDF-smoke-$([guid]::NewGuid().ToString('N'))" }
    $app = Join-Parts $runRoot 'app'
    New-Item -ItemType Directory -Path $app -Force | Out-Null
    Get-ChildItem -LiteralPath (Split-Path -Parent $Exe) -Force | Where-Object { $_.Name -ne 'Data' } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $app -Recurse }
    Set-Content -LiteralPath (Join-Parts $app 'portable.flag') -Value 'smoke test'
    $data = Join-Parts $app 'Data'
    $document = Join-Parts $runRoot 'one-page.pdf'
    Copy-Item -LiteralPath (Join-Parts $RepoRoot 'tests' 'fixtures' 'pdf' 'one-page.pdf') -Destination $document
    New-Item -ItemType Directory -Path $data | Out-Null
    $seed = [pscustomobject]@{ Path = $document; SizeBytes = (Get-Item -LiteralPath $document).Length; LastOpenedUtc = '2026-01-01T00:00:00+00:00'; IsPinned = $false }
    [IO.File]::WriteAllText((Join-Parts $data 'recent-files.json'), (ConvertTo-Json -InputObject @($seed)))

    $stdout = Join-Parts $logs "$Label-stdout.log"
    $stderr = Join-Parts $logs "$Label-stderr.log"
    $started = Get-Date
    $process = Start-Process -FilePath (Join-Parts $app (Split-Path -Leaf $Exe)) -WorkingDirectory $app -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    if ($Isolated) { Add-Result 'PASS' 'Isolation' "Launched a copy in a new temporary folder: $app" }
    $null = $process.Handle   # without this, Windows PowerShell can report an empty ExitCode
    $closedByGui = $false
    try {
        # Level 1
        $deadline = $started.AddSeconds($LaunchTimeoutSeconds)
        $logged = $false
        while ((Get-Date) -lt $deadline -and -not $process.HasExited) {
            if ((Read-AppLog $data) -match 'Started version') { $logged = $true; break }
            Start-Sleep -Milliseconds 250
        }
        $early = ''
        if ($process.HasExited) { $early = " The process exited early with code $($process.ExitCode)." }
        Assert-Step $logged '1 Process startup' "The application logged startup within $LaunchTimeoutSeconds s.$early" 6
        $remaining = $MinimumAliveSeconds - ((Get-Date) - $started).TotalSeconds
        if ($remaining -gt 0) { $null = $process.WaitForExit([int]($remaining * 1000)) }
        $process.Refresh()
        $early = ''
        if ($process.HasExited) { $early = " It exited with code $($process.ExitCode)." }
        Assert-Step (-not $process.HasExited) '1 Process startup' "Still running $MinimumAliveSeconds s after launch.$early" 6

        # Level 2. A startup error dialog also has a window, so the title, response and log are all checked.
        if ($ScriptTestOnly) { Add-Skip '2 Main window' 'needs Windows (script test)' }
        else {
            $shown = $false
            while ((Get-Date) -lt $deadline -and -not $process.HasExited) {
                $process.Refresh()
                if ($process.MainWindowHandle -ne [IntPtr]::Zero -and $process.MainWindowTitle -eq 'PocketPDF' -and $process.Responding) { $shown = $true; break }
                Start-Sleep -Milliseconds 500
            }
            Assert-Step $shown '2 Main window' "A responding window titled PocketPDF appeared (title: '$($process.MainWindowTitle)')" 6
        }

        if ($ExpectOwnRuntime) {
            if ($ScriptTestOnly) { Add-Skip 'Own runtime' 'needs a self-contained Windows build (script test)' }
            else {
                $process.Refresh()
                $runtime = @($process.Modules | Where-Object { $_.ModuleName -eq 'coreclr.dll' } | ForEach-Object { $_.FileName })
                $appFull = (Get-Item -LiteralPath $app).FullName + [IO.Path]::DirectorySeparatorChar
                Assert-Step ($runtime.Count -eq 1 -and $runtime[0].StartsWith($appFull, [StringComparison]::OrdinalIgnoreCase)) 'Own runtime' "coreclr.dll loaded from: $($runtime -join ', ')" 6
            }
        }

        # Level 3
        if (-not $StartupOnly) {
            if ($SkipGui -or $ScriptTestOnly) { Add-Skip '3 UI interaction' 'GUI smoke test not run' }
            else {
                try { $closedByGui = Invoke-GuiSmoke $process $data 'one-page.pdf' (Join-Parts $work 'gui') }
                catch {
                    if ($_.Exception.Message -eq 'POCKETPDF-STOP') { $script:StageCode = 7 }
                    else { $null = Test-Step $false '3 UI interaction' "UI Automation failed: $($_.Exception.Message). It needs an interactive desktop session." 7 }
                }
            }
        }

        if (-not $closedByGui) { $process.Refresh(); $null = $process.CloseMainWindow() }
        $closed = $process.WaitForExit(20000)
        Assert-Step $closed '2 Normal close' 'The application closed when asked' 6
        Assert-Step ($process.ExitCode -eq 0) '2 Normal close' "Exit code $($process.ExitCode)" 6
    }
    finally {
        if (-not $process.HasExited) { $process.Kill(); $null = $process.WaitForExit(5000); Write-Host '      The process had to be terminated.' }
        $exitText = 'unknown'
        if ($process.HasExited) { $exitText = "$($process.ExitCode)" }
        @("Executable: $Exe", "Started: $($started.ToString('u'))", "Process id: $($process.Id)", "Exit code: $exitText") |
            Set-Content -LiteralPath (Join-Parts $logs "$Label-process.log") -Encoding UTF8
        $appLogs = Join-Parts $data 'logs'
        if (Test-Path -LiteralPath $appLogs) {
            Get-ChildItem -LiteralPath $appLogs -Filter '*.log' | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Parts $logs "$Label-app-$($_.Name)") }
        }
        # A crash before logging starts appears only in the Windows event log.
        if ($OnWindows -and $script:StageCode -ne 0) {
            try {
                Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = $started; ProviderName = '.NET Runtime', 'Application Error' } -ErrorAction Stop |
                    Where-Object { $_.Message -match 'PocketPDF' } | ForEach-Object { "$($_.TimeCreated) $($_.ProviderName)`r`n$($_.Message)`r`n" } |
                    Set-Content -LiteralPath (Join-Parts $logs "$Label-windows-events.log") -Encoding UTF8
            }
            catch { Write-Host '      No matching Windows event log entries.' }
        }
    }
    Assert-Step (Test-Path -LiteralPath (Join-Parts $data 'settings.json')) '2 Normal close' 'Settings were saved' 6
    Assert-Step (-not ((Read-AppLog $data) -cmatch ' ERROR ')) '1 Process startup' 'The application log has no errors' 6

    # Level 4
    if (-not $StartupOnly) {
        if ($SkipSelfTest) { Add-Skip '4 In-app UI self-test' 'not run' }
        else {
            $ui = Join-Parts $work 'ui'
            $fixtures = Join-Parts $RepoRoot 'tests' 'fixtures' 'pdf'
            foreach ($phase in 'first', 'verify') {
                $arguments = "--self-test `"$ui`" --fixtures `"$fixtures`""
                if ($phase -eq 'verify') { $arguments += ' --verify-persistence' }
                $run = Start-Process -FilePath $Exe -ArgumentList $arguments -PassThru
                $null = $run.Handle
                $finished = $run.WaitForExit($UiTimeoutSeconds * 1000)
                if (-not $finished) { $run.Kill() }
                $report = Join-Parts $ui "results-$phase.txt"
                $lines = @()
                if (Test-Path -LiteralPath $report) { $lines = @(Get-Content -LiteralPath $report -Encoding UTF8) }
                $lines | ForEach-Object { Write-Host "      $_" }
                # The exit code and the report must both say it passed.
                $passed = $finished -and $run.ExitCode -eq 0 -and $lines.Count -gt 1 -and ($lines[-1] -ceq 'PASSED') -and
                    @($lines | Where-Object { $_ -cmatch '^FAIL' }).Count -eq 0
                if (-not (Test-Step $passed '4 In-app UI self-test' "$phase run (finished: $finished)" 8)) { break }
            }
        }
    }
}
