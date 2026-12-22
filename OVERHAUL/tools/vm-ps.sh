#!/usr/bin/env bash
# Run a PowerShell script (read from stdin) inside the Windows test VM, avoiding
# ssh/PowerShell quoting. Add --desktop to run it in the logged-in desktop
# session (needed for anything that shows a window or takes a screenshot).
#   OVERHAUL/tools/vm-ps.sh <<'PS'
#   cd C:\src\overhaul; git log --oneline -1
#   PS
set -euo pipefail
DESKTOP=0; TIMEOUT=60
while [ $# -gt 0 ]; do case "$1" in --desktop) DESKTOP=1;; --timeout) TIMEOUT="$2"; shift;; esac; shift; done
ID="ov$(date +%s)$$"
TMP="$(mktemp)"; trap 'rm -f "$TMP"' EXIT
cat > "$TMP"
scp -q "$TMP" "basalt-vm:C:/basalt/runs/$ID.ps1"
if [ "$DESKTOP" = 1 ]; then
  ssh basalt-vm "powershell -ExecutionPolicy Bypass -File C:\\basalt\\run-in-desktop.ps1 -Command \"powershell -ExecutionPolicy Bypass -File C:\\basalt\\runs\\$ID.ps1\" -WorkDir C:\\src\\overhaul -TimeoutMinutes $TIMEOUT"
else
  ssh basalt-vm "powershell -ExecutionPolicy Bypass -File C:\\basalt\\runs\\$ID.ps1"
fi
