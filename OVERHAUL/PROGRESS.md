# Overhaul progress

Read this first when resuming. Then `git log --oneline origin/main..HEAD`.

- **Worktree:** `/home/miles/flowshield-overhaul`, branch `overhaul/competitive-pass` (local only, never pushed, no upstream set).
- **Never:** commit/merge/push to `main`, force-push, touch other worktrees.

## Current phase

**Phase 4 (build).** Phases 1 to 3 are written and committed: `01-current-features.md`, `02-competitors.md`, `03-plan.md`. Work down `03-plan.md` in its order.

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

Verified in the VM after items 1 to 3: build clean, fast tests **1901 passed**, click-through of first run (keyboard), setup panel, Plans editors and lock screen all pass; custom length reads "37".

## In progress

- **Lead (this worktree): plan item 4, settings can never silently reset.** Design: `settings.json.bak` (last good, via File.Replace, only when the current file is known good), one verified backup per day in `%APPDATA%\FlowShield\backups\` (7 kept), Load() falls back to .bak then backups newest first and records `LastLoad` for a notice card on Today, Reset() also clears .bak and backups, Delete everything also removes `.corrupt-*` and the startup registry value, Settings > Your data gets "Restore a backup". Tests through ModelProbe (add `Services/SettingsService.cs` to the probe). UI test `test_tier4_adversarial.py::test_a_corrupt_settings_file_does_not_brick_the_app` may need its expectation checked.
- **Three sub-agents (Keenan, workflow) in their own worktrees, to be reviewed and cherry-picked in:**

| Worktree | Branch | Plan items | Files it owns |
| --- | --- | --- | --- |
| `/home/miles/flowshield-ov-blocking` | `overhaul/wip-blocking` | 5, 15, 16, 19, 25 | `Services/AppBlockerService.cs`, `Services/AppCatalog.cs`, `Models/AppPicker.cs`, `Models/WebsiteTitleMatch.cs`, `Models/StoppedApps.cs`, `ViewModels/BlockedAppsViewModel.cs`, `Views/BlockedAppsView.xaml`, new game-library models |
| `/home/miles/flowshield-ov-history` | `overhaul/wip-history` | 6, 26 | `Models/DailyGoal.cs`, `Models/HistoryStats.cs`, `ViewModels/HistoryViewModel.cs`, `Views/HistoryView.xaml(.cs)` |
| `/home/miles/flowshield-ov-licence` | `overhaul/wip-licence` | 10, 11 | `Services/LicenseService.cs`, licence parts of `SettingsViewModel.cs` / `SettingsView.xaml`, lock screen in `MainWindow.xaml` / `MainViewModel.cs`, `Server/*.js`, `Website/checkout.js` |

Merge each back with `git cherry-pick` (or `git merge --no-ff`) into `overhaul/competitive-pass`, run `OVERHAUL/tools/vm-check.sh`, then `git worktree remove` the sub-worktree and delete its branch.

## Next 3 items

1. Finish item 4; review and merge the three sub-agent branches; VM fast tests and click-through.
2. Items 7, 8 (open-apps question and cycles; monotonic sprint time), then 9 (price: cherry-pick PR #443's commits from `origin/feat/442-early-adopter-price` and resolve against the redesign), 12, 13, 14, 17, 18.
3. Items 22, 24, 23 (Sealed exit, on-screen band, mini timer), then 20, 21 (time format, copy pass) once the other branches are merged.

## Gotchas

- Run VM PowerShell with `OVERHAUL/tools/vm-ps.sh [--desktop] [--timeout MIN] <<'PS' ... PS` (avoids ssh quoting; `--desktop` for anything with a window). Fast tests: `python -m pytest automation/tests -m "not ui and not stripe" -q` through `--desktop`.
- The fast tests cannot run on Linux as-is (`conftest.py` imports pywinauto). Run them in the VM.
- **Usage:** one Keenan 5-hour window does not cover 7 xhigh readers plus 7 research children plus this thread. Run sub-agents at medium/high effort, cap parallel fan-out near 6, and make every agent write its file early and append, so a limit hit loses minutes, not the run.
- **The VM dies when this thread is paused** (qemu was a child of the session). Start it detached: `setsid -f bash -c 'basalt-vm start'`. Check `basalt-vm status` after any resume.
- Local test runner on Linux: `~/.venv-basalt-overhaul/bin/python -m pytest <files> --noconftest -q -p no:cacheprovider` from `automation/` (static tests only; probe and UI tests need the VM).
- UI and Stripe tiers are one at a time per machine; the VM is the machine for UI.
- Children share this worktree. Never give two children overlapping files; research children write one file each and do not commit.
