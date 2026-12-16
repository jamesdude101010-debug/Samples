# Builds everything and runs the test-suite. Requires the .NET 8 SDK (https://dot.net).
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
dotnet build SwiftFetch.sln -c Release
dotnet run --project tests/SwiftFetch.Engine.Tests -c Release --no-build -- --results TestResults @args
exit $LASTEXITCODE
