# Shared by setup.ps1 and tallygrid.ps1. Works with Windows PowerShell 5.1 and PowerShell 7.
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot

function Read-EnvFile {
  $values = @{}
  $file = Join-Path $Root '.env'
  if (Test-Path $file) {
    foreach ($line in Get-Content $file) {
      if ($line -match '^\s*([A-Z_]+)\s*=\s*(.*)$') { $values[$Matches[1]] = $Matches[2].Trim().Trim("'").Trim('"') }
    }
  }
  return $values
}
function Get-Port { $v = (Read-EnvFile)['PORT']; if ($v) { return [int]$v }; return 8000 }
function Get-DataDir {
  $v = (Read-EnvFile)['DATA_DIR']; if (-not $v) { $v = 'data' }
  if ([IO.Path]::IsPathRooted($v)) { return $v }
  return (Join-Path $Root $v)
}
function Test-Elevated {
  $id = [Security.Principal.WindowsIdentity]::GetCurrent()
  return (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}
function Assert-Elevated { if (-not (Test-Elevated)) { throw 'Run this from a PowerShell window opened with "Run as administrator".' } }
