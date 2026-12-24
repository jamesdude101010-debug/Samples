# One-time installation on the server PC. Needs Node.js 22 or newer and PostgreSQL 16 or newer already installed.
# Internet access is needed for this step only (npm packages).
. (Join-Path $PSScriptRoot 'common.ps1')

function Invoke-Checked([string]$what) { if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." } }
function New-Secret { -join ((48..57 + 65..90 + 97..122) | Get-Random -Count 28 | ForEach-Object { [char]$_ }) }
function ConvertFrom-Secure($s) { (New-Object Net.NetworkCredential('', $s)).Password }

if (-not (Get-Command node -ErrorAction SilentlyContinue)) { throw 'Install Node.js 22 LTS from https://nodejs.org first.' }
if ([int]((node --version).TrimStart('v').Split('.')[0]) -lt 22) { throw 'Node.js 22 or newer is required.' }
$psql = (Get-Command psql -ErrorAction SilentlyContinue).Source
if (-not $psql) {
  $psql = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue |
    Sort-Object { [int]$_.Directory.Parent.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $psql) { throw 'Install PostgreSQL from https://www.postgresql.org/download/windows/ first.' }

Set-Location $Root
if (Test-Path '.env') {
  Write-Host '.env already exists; the database and settings are left unchanged.'
} else {
  $env:PGPASSWORD = ConvertFrom-Secure (Read-Host 'Password of the PostgreSQL "postgres" user (chosen when PostgreSQL was installed)' -AsSecureString)
  $sql = @('-h','localhost','-U','postgres','-v','ON_ERROR_STOP=1','-tAc')
  $db = New-Secret
  $exists = & $psql @sql "SELECT 1 FROM pg_roles WHERE rolname='tallygrid'"; Invoke-Checked 'Connecting to PostgreSQL'
  if ($exists) { & $psql @sql "ALTER ROLE tallygrid LOGIN PASSWORD '$db'" } else { & $psql @sql "CREATE ROLE tallygrid LOGIN PASSWORD '$db'" }
  Invoke-Checked 'Creating the database user'
  $exists = & $psql @sql "SELECT 1 FROM pg_database WHERE datname='tallygrid'"
  if (-not $exists) { & $psql @sql 'CREATE DATABASE tallygrid OWNER tallygrid'; Invoke-Checked 'Creating the database' }

  # The database must answer this PC only. The Windows installer listens on every interface by default.
  & $psql @sql "ALTER SYSTEM SET listen_addresses = 'localhost'"; Invoke-Checked 'Restricting PostgreSQL to this PC'
  if (Test-Elevated) { Get-Service 'postgresql*' | Restart-Service -Force }
  else { Write-Warning 'Restart the PostgreSQL service (or this PC) so that it stops listening on the network.' }
  Remove-Item Env:PGPASSWORD

  $email = Read-Host 'Administrator email [admin@tallygrid.local]'
  if (-not $email) { $email = 'admin@tallygrid.local' }
  do { $admin = ConvertFrom-Secure (Read-Host 'Administrator password (10 or more characters, no single quote)' -AsSecureString) }
  while ($admin.Length -lt 10 -or $admin.Contains("'"))
  $port = Read-Host 'Port [8000]'; if (-not $port) { $port = '8000' }

  $lines = @("DATABASE_URL=postgres://tallygrid:$db@localhost:5432/tallygrid", 'HOST=0.0.0.0', "PORT=$port",
    "ADMIN_EMAIL=$email", "ADMIN_PASSWORD='$admin'", 'BACKUP_HOURS=24', 'BACKUP_KEEP=14', 'DATA_DIR=data')
  # Written without a byte order mark, which would corrupt the first setting.
  [IO.File]::WriteAllText((Join-Path $Root '.env'), (($lines -join "`n") + "`n"))
}

npm ci; Invoke-Checked 'npm ci'
npm run build:web; Invoke-Checked 'Building the web application'
Write-Host ''
Write-Host 'Installed. Next, in an administrator PowerShell:  .\scripts\tallygrid.ps1 firewall'
Write-Host 'Then start the server with start.bat.'
