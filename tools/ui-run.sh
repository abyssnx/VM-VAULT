#!/usr/bin/env bash
# Rebuilds the app into .run/ (portable mode, test data only) and starts it. Linux/macOS counterpart of ui-run.ps1.
# Usage: tools/ui-run.sh [--clean]
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
run="$root/.run"
pkill -x VMVault 2>/dev/null || true
sleep 0.5
export AVALONIA_TELEMETRY_OPTOUT=1
dotnet build "$root/src/VMVault.App" -v q -o "$run" | grep -E " error |Error\(s\)" || true
[[ "${1:-}" == "--clean" ]] && rm -rf "$run/Data"
touch "$run/portable.flag"
(cd "$run" && nohup ./VMVault > "$run/app.out" 2>&1 &)
echo "VM Vault (portable) iniciado desde $run"
