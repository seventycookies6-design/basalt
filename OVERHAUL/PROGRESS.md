# Overhaul progress

Read this first when resuming. Then `git log --oneline origin/main..HEAD`.

- **Worktree:** `/home/miles/flowshield-overhaul`, branch `overhaul/competitive-pass` (local only, never pushed, no upstream set).
- **Never:** commit/merge/push to `main`, force-push, touch other worktrees.

## Current phase

**Phase 1 (audit) re-running lean; Phase 2 research 6 of 7 files in; Phase 3 next.**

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
| Worktree + branch | — |
| Adopt redesign as base | 857f9b3 |

## In progress

- Baseline verified on main + redesign (857f9b3): VM `dotnet build -c Release` 0 warnings / 0 errors; Linux compile check clean; fast tests in the VM **1892 passed, 15 skipped, 223 deselected** (68 s). Layout captures (52 images) and a 9-step click-through (`OVERHAUL/tools/walkthrough.py`) ran: every flow worked; runtime defects seen are listed below.
- **Keenan hit its 5-hour limit at about 10:22 CST on 2026-11-18** (reset 13:00 CST). The first audit workflow (`wf_4942189d-d16`, 7 readers at xhigh) died with nothing written: 2.07M tokens lost. Three research children died with it.
- **Audit, second attempt (Keenan):** workflow `wf_cd664da4-c24` (task `whk4fp54w`), 6 readers at medium effort that create `OVERHAUL/audit/<slug>.md` first and append as they go (sprint-core, blocking, plans-history, settings-licensing-lifecycle, shell-design-system, server-site-release), then one synthesis agent that confirms high-severity claims and writes `OVERHAUL/01-current-features.md`. If it dies again, the audit files on disk are the recovery point: re-run only the missing slugs.
- **Research:** `cold-turkey.md`, `focusme.md`, `freedom.md`, `focus-to-do.md`, `windows-focus-sessions.md`, `user-voice.md` complete and committed (bcaf90d). `forest.md` still being written by its child thread (suffix `e15e440c-...`, auto-resumed after the reset).

### Runtime defects seen in the VM (baseline, before any change)

1. Text fields (Style `Field`, `Styles/Theme.xaml:769`) render taller than their padding implies; the placeholder sits higher than typed text. The 40 px custom-minutes field in `Views/SetupPanel.xaml:119` clips typed digits to a sliver.
2. Windows attributes Basalt's notifications to "FlowShield" (old name).
3. 12-hour times on Today, 24-hour on Plans and History.
4. Copy: terms gate says "block list"; template editor says "Active profile".
5. Blocklist editor: empty Name box beside Rename/Duplicate/Delete; opens scrolled with its header clipped.
6. Price strings say $4.99 (decision #442 is $14.99).
7. To check: whether Enter on first-run step 1 skips setup (Skip setup showed the focus ring in the offscreen capture); `settings.json.corrupt-*` files in the VM's AppData.

## Active child tasks

| Thread suffix | Scope | State |
| --- | --- | --- |
| `e15e440c-4d6c-4021-b11a-5926b064f428` (thread id prefix `thread:delegated-task:command%3Amcp%3A70e859c3-bc48-4b3d-9594-260203e09de1%3Adelegate-task%3A`) | `OVERHAUL/research/forest.md` | running on `claudeAgent` |

## Next 3 items

1. `OVERHAUL/01-current-features.md` from the audit + VM run.
2. `OVERHAUL/02-competitors.md` from the research files in `OVERHAUL/research/`.
3. `OVERHAUL/03-plan.md`.

## Gotchas

- Run VM PowerShell with `OVERHAUL/tools/vm-ps.sh [--desktop] [--timeout MIN] <<'PS' ... PS` (avoids ssh quoting; `--desktop` for anything with a window). Fast tests: `python -m pytest automation/tests -m "not ui and not stripe" -q` through `--desktop`.
- The fast tests cannot run on Linux as-is (`conftest.py` imports pywinauto). Run them in the VM.
- **Usage:** one Keenan 5-hour window does not cover 7 xhigh readers plus 7 research children plus this thread. Run sub-agents at medium/high effort, cap parallel fan-out near 6, and make every agent write its file early and append, so a limit hit loses minutes, not the run.
- **The VM dies when this thread is paused** (qemu was a child of the session). Start it detached: `setsid -f bash -c 'basalt-vm start'`. Check `basalt-vm status` after any resume.
- UI and Stripe tiers are one at a time per machine; the VM is the machine for UI.
- Children share this worktree. Never give two children overlapping files; research children write one file each and do not commit.
