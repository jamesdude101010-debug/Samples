#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build SwiftFetch.sln -c Release
dotnet run --project tests/SwiftFetch.Engine.Tests -c Release --no-build -- --results TestResults "$@"
