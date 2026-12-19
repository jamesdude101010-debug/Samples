#!/usr/bin/env bash
# Static checks for the WPF layer that run without Windows: XAML lint + C# compile against the real WPF reference assemblies.
set -euo pipefail
cd "$(dirname "$0")"
python3 check_wpf.py wpfcheck/obj/generated
dotnet build wpfcheck/WpfCheck.csproj -nologo -v q 2>&1 | grep -E "error|rror\(s\)" | sort -u
