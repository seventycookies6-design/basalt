#!/usr/bin/env bash
# Copy this worktree's committed HEAD into the Windows test VM at C:\src\overhaul
# (its own clone, so C:\src\flowshield stays as other sessions left it).
# Usage: OVERHAUL/tools/vm-sync.sh            (VM must be up: `basalt-vm start`)
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
BUNDLE="${TMPDIR:-/tmp}/overhaul-$$.bundle"
trap 'rm -f "$BUNDLE"' EXIT
git bundle create "$BUNDLE" origin/main..HEAD >/dev/null 2>&1 || git bundle create "$BUNDLE" HEAD >/dev/null
scp -q "$BUNDLE" basalt-vm:C:/basalt/overhaul.bundle
ssh basalt-vm 'if (!(Test-Path C:\src\overhaul)) { git clone -q C:\src\flowshield C:\src\overhaul }; cd C:\src\overhaul; git fetch -q C:\basalt\overhaul.bundle HEAD; git checkout -q -f --detach FETCH_HEAD; git clean -fdq -e bin -e obj -e node_modules -e logs -e reports -e screenshots; git log --oneline -1'
