# Server control:  .\scripts\tallygrid.ps1 start|stop|restart|status|ip|logs|firewall|autostart|no-autostart
param([ValidateSet('start','stop','restart','status','ip','logs','firewall','autostart','no-autostart','run')][string]$Command = 'status')
. (Join-Path $PSScriptRoot 'common.ps1')
$TaskName = 'Tallygrid server'

function Get-ServerProcess {
  $pidFile = Join-Path (Get-DataDir) 'server.pid'
  if (-not (Test-Path $pidFile)) { return $null }
  $id = [int](Get-Content $pidFile -Raw)
  # Check the command line so that a reused process ID is never mistaken for the server.
  $p = Get-CimInstance Win32_Process -Filter "ProcessId = $id" -ErrorAction SilentlyContinue
  if ($p -and $p.CommandLine -match 'server[\\/]main\.ts') { return $p }
  return $null
}
function Get-LanAddress {
  Get-NetIPAddress -AddressFamily IPv4 |
    Where-Object { $_.IPAddress -notmatch '^(127\.|169\.254\.)' } |
    ForEach-Object { [pscustomobject]@{ Address = $_.IPAddress; Adapter = $_.InterfaceAlias } }
}
function Show-Address {
  $port = Get-Port; $scheme = 'http'; if ((Read-EnvFile)['TLS_CERT']) { $scheme = 'https' }
  Write-Host 'Other computers on this network open one of:'
  foreach ($a in Get-LanAddress) { Write-Host ("  {0}://{1}:{2}   ({3})" -f $scheme, $a.Address, $port, $a.Adapter) }
}
function Start-Server {
  if (Get-ServerProcess) { Write-Host 'Tallygrid is already running.'; Show-Address; return }
  if (-not (Test-Path (Join-Path $Root '.env'))) { throw 'No .env file. Run setup.bat first.' }
  $data = Get-DataDir; New-Item -ItemType Directory -Force $data | Out-Null
  $node = (Get-Command node).Source
  Start-Process -FilePath $node -ArgumentList '--import','tsx','server/main.ts' -WorkingDirectory $Root -WindowStyle Hidden `
    -RedirectStandardOutput (Join-Path $data 'server.log') -RedirectStandardError (Join-Path $data 'server.err.log')
  for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Seconds 1
    if (Get-ServerProcess) { Write-Host 'Tallygrid started.'; Show-Address; return }
  }
  Get-Content (Join-Path $data 'server.err.log') -Tail 20 -ErrorAction SilentlyContinue
  throw 'Tallygrid did not start. See data\server.err.log.'
}
function Stop-Server {
  $p = Get-ServerProcess
  if (-not $p) { Write-Host 'Tallygrid is not running.'; return }
  # Every accepted edit is already committed to PostgreSQL, so ending the process loses nothing.
  Stop-Process -Id $p.ProcessId -Force
  Remove-Item (Join-Path (Get-DataDir) 'server.pid') -ErrorAction SilentlyContinue
  Write-Host 'Tallygrid stopped.'
}

switch ($Command) {
  'start'   { Start-Server }
  'stop'    { Stop-Server }
  'restart' { Stop-Server; Start-Sleep -Seconds 1; Start-Server }
  'status'  {
    $p = Get-ServerProcess
    if ($p) { Write-Host "Running (process $($p.ProcessId)). Connected users and sessions: sign in as the administrator and open Administration."; Show-Address }
    else { Write-Host 'Stopped.' }
  }
  'ip'      { Show-Address }
  'logs'    { Get-Content (Join-Path (Get-DataDir) 'server.log') -Tail 40; Get-Content (Join-Path (Get-DataDir) 'server.err.log') -Tail 20 -ErrorAction SilentlyContinue }
  'run'     {
    # Foreground mode for the scheduled task.
    $data = Get-DataDir; New-Item -ItemType Directory -Force $data | Out-Null
    Set-Location $Root
    $ErrorActionPreference = 'Continue'
    & node --import tsx server/main.ts *>> (Join-Path $data 'server.log')
  }
  'firewall' {
    Assert-Elevated
    $port = Get-Port
    Get-NetFirewallRule -DisplayName 'Tallygrid' -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    New-NetFirewallRule -DisplayName 'Tallygrid' -Direction Inbound -Action Allow -Protocol TCP -LocalPort $port -Profile Private,Domain -RemoteAddress LocalSubnet | Out-Null
    Write-Host "Firewall now allows TCP port $port from the local subnet on Private and Domain networks."
    foreach ($n in Get-NetConnectionProfile | Where-Object { $_.NetworkCategory -eq 'Public' }) {
      Write-Warning "'$($n.Name)' is marked Public, so the rule does not apply to it. If this is your own network: Set-NetConnectionProfile -InterfaceIndex $($n.InterfaceIndex) -NetworkCategory Private"
    }
  }
  'autostart' {
    Assert-Elevated
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" run" -WorkingDirectory $Root
    $trigger = New-ScheduledTaskTrigger -AtStartup
    $principal = New-ScheduledTaskPrincipal -UserId ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType S4U
    # A zero time limit stops Windows from ending the server after three days.
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 10 -RestartInterval (New-TimeSpan -Minutes 1) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null
    Write-Host 'Tallygrid will start when this PC starts.'
  }
  'no-autostart' { Assert-Elevated; Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false; Write-Host 'Automatic start removed.' }
}
