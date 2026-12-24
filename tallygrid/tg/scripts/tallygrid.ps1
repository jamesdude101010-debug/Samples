# Server control:  .\scripts\tallygrid.ps1 start|stop|restart|status|ip|logs|doctor|firewall|autostart|no-autostart
param([ValidateSet('start','stop','restart','status','ip','logs','doctor','firewall','autostart','no-autostart','run')][string]$Command = 'status')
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
function Get-Supervisor {
  $pidFile = Join-Path (Get-DataDir) 'supervisor.pid'
  if (-not (Test-Path $pidFile)) { return $null }
  $id = [int](Get-Content $pidFile -Raw)
  $p = Get-CimInstance Win32_Process -Filter "ProcessId = $id" -ErrorAction SilentlyContinue
  if ($p -and $p.CommandLine -match 'supervise\.mjs') { return $p }
  return $null
}
# $true only when the server answers and can reach the database.
function Test-Health {
  # Windows PowerShell rejects self-signed certificates, so with HTTPS only the process is checked.
  if ((Read-EnvFile)['TLS_CERT']) { return [bool](Get-ServerProcess) }
  try { return (Invoke-WebRequest "http://localhost:$(Get-Port)/api/health" -UseBasicParsing -TimeoutSec 3).StatusCode -eq 200 }
  catch { return $false }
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
  if (Get-Supervisor) {
    if (Test-Health) { Write-Host 'Tallygrid is already running.'; Show-Address; return }
    Stop-Server
  } elseif (Get-ServerProcess) {
    # A server left running without its supervisor is replaced by a supervised one.
    Stop-Server
  }
  if (-not (Test-Path (Join-Path $Root '.env'))) { throw 'No .env file. Run setup.bat first.' }
  $node = (Get-Command node).Source
  Start-Process -FilePath $node -ArgumentList 'scripts/supervise.mjs' -WorkingDirectory $Root -WindowStyle Hidden
  for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Seconds 1
    if ((Get-ServerProcess) -and (Test-Health)) { Write-Host 'Tallygrid started.'; Show-Address; return }
  }
  Stop-Server
  Get-Content (Join-Path (Get-DataDir) 'server.log') -Tail 20 -ErrorAction SilentlyContinue
  throw 'Tallygrid did not start. Check that PostgreSQL is running and the port is free. See data\server.log.'
}
function Stop-Server {
  # The supervisor goes first, otherwise it would restart the server.
  $found = $false
  foreach ($p in @((Get-Supervisor), (Get-ServerProcess))) {
    if (-not $p) { continue }
    # Every accepted edit is already committed to PostgreSQL, so ending the process loses nothing.
    Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue
    $found = $true
  }
  Remove-Item (Join-Path (Get-DataDir) 'server.pid'), (Join-Path (Get-DataDir) 'supervisor.pid') -ErrorAction SilentlyContinue
  if ($found) { Write-Host 'Tallygrid stopped.' } else { Write-Host 'Tallygrid is not running.' }
}

switch ($Command) {
  'start'   { Start-Server }
  'stop'    { Stop-Server }
  'restart' { Stop-Server; Start-Sleep -Seconds 1; Start-Server }
  'status'  {
    if (Test-Health) {
      Write-Host 'Running and healthy. Connected users and sessions: sign in as the administrator and open Administration.'; Show-Address
      if (-not (Get-Supervisor)) { Write-Warning 'No supervisor: a crash would not be recovered. Run restart.bat.' }
    }
    elseif (Get-Supervisor) { Write-Host 'Not healthy. The supervisor is retrying. Run: scripts\tallygrid.ps1 logs' }
    else { Write-Host 'Stopped.' }
  }
  'ip'      { Show-Address }
  'logs'    { Get-Content (Join-Path (Get-DataDir) 'server.log') -Tail 60 }
  'doctor'  {
    function Report([bool]$ok, [string]$good, [string]$bad) { if ($ok) { Write-Host "  OK    $good" } else { Write-Host "  CHECK $bad" } }
    Report (Test-Health) 'Server and database answer' 'Server or database is not answering. See: tallygrid.ps1 logs'
    Report ([bool](Get-Supervisor)) 'Crash recovery is active' 'Supervisor is not running. Run restart.bat'
    Report ([bool](Get-NetFirewallRule -DisplayName 'Tallygrid' -ErrorAction SilentlyContinue)) 'Firewall rule exists' 'No firewall rule. Run as administrator: tallygrid.ps1 firewall'
    Report (-not (Get-NetConnectionProfile | Where-Object { $_.NetworkCategory -eq 'Public' })) 'No network is marked Public' 'A network is marked Public, where the firewall rule does not apply'
    $open = Get-NetTCPConnection -LocalPort 5432 -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalAddress -notin '127.0.0.1', '::1' }
    Report (-not $open) 'PostgreSQL is not listening on the network (port 5432)' 'PostgreSQL listens on the network. Restart its service, or set listen_addresses to localhost'
    Show-Address
  }
  'run'     {
    # Foreground mode for the scheduled task. The supervisor stays running and restarts the server.
    if (Get-Supervisor) { return }
    Set-Location $Root
    & node scripts/supervise.mjs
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
