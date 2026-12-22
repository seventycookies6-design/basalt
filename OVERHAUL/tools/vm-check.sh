#!/usr/bin/env bash
# Sync the committed HEAD into the Windows VM, build Release, run the fast
# tests there, and print the last lines of each. The VM is the authority for
# tests: the suite's conftest needs Windows.
#   OVERHAUL/tools/vm-check.sh            build + fast tests
#   OVERHAUL/tools/vm-check.sh --no-tests build only
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
basalt-vm status | grep -q running || { echo "VM is not running: setsid -f bash -c 'basalt-vm start'"; exit 2; }
OVERHAUL/tools/vm-sync.sh
if [ "${1:-}" = "--no-tests" ]; then
  OVERHAUL/tools/vm-ps.sh <<'PS'
cd C:\src\overhaul\DesktopApp
taskkill /im FlowShield.exe /f 2>$null | Out-Null
dotnet build -c Release 2>&1 | Select-String -Pattern "error|warn|Build succeeded|Elapsed" | Select-Object -Last 12
PS
else
  OVERHAUL/tools/vm-ps.sh --desktop --timeout 30 <<'PS'
cd C:\src\overhaul\DesktopApp
taskkill /im FlowShield.exe /f 2>$null | Out-Null
dotnet build -c Release 2>&1 | Select-String -Pattern "error|warn|Build succeeded|Elapsed" | Select-Object -Last 12
cd C:\src\overhaul
$env:NO_COLOR = "1"
python -m pytest automation/tests -m "not ui and not stripe" -q -p no:cacheprovider --color=no 2>&1 | Select-String -Pattern "FAILED|ERROR|passed|failed|error" | Select-Object -Last 40
PS
fi
