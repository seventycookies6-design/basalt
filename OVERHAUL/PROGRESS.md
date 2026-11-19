# Overhaul progress

Read this first when resuming. Then `git log --oneline origin/main..HEAD`.

- **Worktree:** `/home/miles/flowshield-overhaul`, branch `overhaul/competitive-pass` (local only, never pushed, no upstream set).
- **Never:** commit/merge/push to `main`, force-push, touch other worktrees.

## Current phase

**Phase 5 (verify).** Phase 4's build rounds are all merged. `04-summary.md` is drafted in the working tree (uncommitted) with one placeholder, `UI_TIER_RESULT`, to be filled from the UI tier run before it is committed.

## Accounts (from `orchestrator_capabilities`, 2026-11-18)

| Instance id | Name | Role |
| --- | --- | --- |
| `claudeAgent` | Keenan Claude | Primary. This thread, workflows, review, integration, core changes. |
| `claudeAgent_miles_google` | Miles Google | Overflow. The only other Claude instance that can run child tasks. All `delegate_task` children go here, model `claude-fable-5-2`. |

No usage data (windows / leftPercent / resetsAt) came back from the capabilities call, so there is nothing to re-check before delegating.

**`claudeAgent_miles_google` is OUT for Fable 5.2 until about 2026-12-01.** All 7 research children failed within a second on 2026-11-18 16:05 UTC with "Fable 5.2 requires usage credits" / "usage limit reached, resets in 295h 55m". The brief allows only the same model on a Claude instance, so there is no overflow capacity: the 7 child threads were moved to `claudeAgent` (Keenan) with `t3_thread_configure` and continued with `t3_thread_send`. Until that reset (or until the owner allows a cheaper model on the Miles account), new parallel work runs on Keenan through Workflow/Agent, not `delegate_task`.

## Key decisions

1. **Base = `main` (ee8122f) + the November redesign.** First commit on the branch is a merge of `preview/368-redesign-integration` (857f9b3), which holds the open redesign PRs #429, #436, #438, #439, #440, #441 and the site PR #437. They are built, CI-green and the planned UI; polish built on the old UI would be thrown away when they land. My own changes are everything after 857f9b3.
2. **Price assumption: $14.99 once after a 7-day full trial.** `main` still says $4.99; issue #442 records the decision to move to $14.99 "early-adopter price" and PR #443 (open) implements it. The branch still shows $4.99 in strings until a plan item ports that.
3. **No .NET on this Linux host by default.** A user-local SDK is installed at `~/.dotnet-basalt` for compile checks (`~/.dotnet-basalt/dotnet build -c Release -p:EnableWindowsTargeting=true` in `DesktopApp/`). Real runs, UI and the fast tests happen in the Windows VM.
4. **Windows VM:** `basalt-vm start|stop|status`, `ssh basalt-vm`. My checkout there is `C:\src\overhaul` (separate from `C:\src\flowshield`). `OVERHAUL/tools/vm-sync.sh` copies the committed HEAD in. UI/app launches must go through `C:\basalt\run-in-desktop.ps1 -Command "..." -WorkDir C:\src\overhaul`.
5. Branch name and "no issue per item" follow the overhaul brief, not the repo's usual `<type>/<issue>-<name>` flow. Nothing is pushed or opened as a PR.

## Done

| Item | Commit |
| --- | --- |
| Worktree + branch; adopt redesign as base | 857f9b3 |
| Phase 2 research files (8) | bcaf90d, c55afbd, d12daa1 |
| Phase 1 audit: `01-current-features.md` + `audit/*.md` | 0214e37 |
| Phase 3 plan: `03-plan.md` | 658593d |
| Phase 2 doc: `02-competitors.md` | a64f24a |
| Plan item 1: text fields (Field style) | 8c3b3b7 |
| Plan items 2, 3: first-run Enter; Windows names the app Basalt | 5440afd |
| Tools: `vm-check.sh`, walkthrough keyboard step | cc58bac |
| **Plan item 4: settings never reset in silence** (backups, recovery, notice, restore, complete delete) | 705e6f5, fd4aff1, eadc13f |
| ModelProbe: area command files (`Commands.<Area>.cs`, found by reflection) | (next commit after eadc13f) |

Verified in the VM after item 4: build clean, fast tests **1929 passed**, the three tier 4 UI tests that damage settings.json pass (`pytest automation/tests/test_tier4_adversarial.py -k TamperedSettings`). Not yet looked at on screen: Settings > Your data > Restore a backup, and the notice card on Today (do it in the next click-through).

## In progress

**Everything from rounds 2, 3 and 4 is merged** (2026-11-19 about 14:10 CST; HEAD at or after cbb8c16). On that tree: Linux compile clean; VM build clean; VM fast tests **2811 passed, 0 failed**; the 12-step click-through (`OVERHAUL/tools/walkthrough.py`) passes; the notice band, mini timer, recovery notice and Windows sender name were looked at on screen.

Round 4 added (merged): items 20 and 21 (one time format through `Models/TimeText.cs`, copy pass, changelog "Unreleased" entries, checklist and Part B notes, `tools/doc_steward/config.json` entries for `OVERHAUL/*.md`), item 29 (Plans editors, `BtnCompact`, terms gate / activation prompt / toast restyled). Then two small lead commits: the schedule editor uses `TimeText`; the UI driver finds the main window by AutomationId (the band's accessible name "Basalt notice" matched the driver's title pattern).

**Running now:** the full UI tier on the final tree, detached (`systemd-run --user`), started 14:12 CST. Result: `/tmp/claude-1000/-home-miles-flowshield/60589cf2-f17d-4da6-94c9-01e5fa82f704/scratchpad/ui-run.out` (ends with `EXIT`); full pytest log in the VM at `C:\basalt\runs\ui-final.txt`. While it runs the VM is too loaded to answer SSH; do not sync or run anything else there. A screenshot through the QEMU monitor works when SSH does not (`screendump` on `~/VMs/basalt/windows-11/windows-11-monitor.socket`).

**When it ends:** read the failures. Tier 3 tests were rewritten by the build agents and never run, so expect some to need fixing (test or product). Fix, re-run only the failed tests (`pytest <ids>` through `vm-ps.sh --desktop`), then replace `UI_TIER_RESULT` in `04-summary.md` with the real numbers, commit, and finish.

Not doing in this pass (reasons are in `04-summary.md`): 27 self-restart, 32 dead-code removal, 33 high contrast, 34 site captures.

The five sub-worktrees (`/home/miles/flowshield-ov-*`, branches `overhaul/wip-*`) are fully merged and can be removed: `git worktree remove <path>` then `git branch -d overhaul/wip-<slug>`.

## Next 3 items

1. UI tier result: fix what is real, re-run the failed tests.
2. Fill `UI_TIER_RESULT` in `04-summary.md`, commit it, remove the merged sub-worktrees.
3. If usage remains: item 27 (self-restart during Firm or Sealed), then the nine leftover padding overrides in `BlockedAppsView.xaml`.

## Gotchas

- Run VM PowerShell with `OVERHAUL/tools/vm-ps.sh [--desktop] [--timeout MIN] <<'PS' ... PS` (avoids ssh quoting; `--desktop` for anything with a window). Fast tests: `python -m pytest automation/tests -m "not ui and not stripe" -q` through `--desktop`.
- The fast tests cannot run on Linux as-is (`conftest.py` imports pywinauto). Run them in the VM.
- **Usage, measured twice:** a window lasts about 1.5 hours of this kind of work. Coding inside this (large-context) thread is the most expensive way to do it; fresh sub-agents with tight briefs are several times cheaper per tool call. The lead should orchestrate, merge and verify in few turns, and hand implementation to agents.
- **Usage:** one Keenan 5-hour window does not cover 7 xhigh readers plus 7 research children plus this thread. Run sub-agents at medium/high effort, cap parallel fan-out near 6, and make every agent write its file early and append, so a limit hit loses minutes, not the run.
- **The VM dies when this thread is paused** unless it runs in its own systemd scope: `systemd-run --user --unit=basalt-vm-ov-$(date +%s) -p KillMode=process -p RemainAfterExit=yes /home/miles/.local/bin/basalt-vm start` (`setsid` was not enough). Long VM jobs can be detached the same way (`systemd-run --user --unit=... <script>` writing to a file). Check `basalt-vm status` after any resume.
- **Two limits on Keenan:** the 5-hour window, and a separate "Fable limit" that was reached after roughly 9 million sub-agent tokens in one day and took about 18 hours to clear. Budget rounds accordingly; never fan out more than about 5 agents, and prefer medium effort.
- Local test runner on Linux: `~/.venv-basalt-overhaul/bin/python -m pytest <files> --noconftest -q -p no:cacheprovider` from `automation/` (static tests only; probe and UI tests need the VM).
- UI and Stripe tiers are one at a time per machine; the VM is the machine for UI.
- Children share this worktree. Never give two children overlapping files; research children write one file each and do not commit.
