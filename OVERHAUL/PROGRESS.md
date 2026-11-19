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
| **Plan item 4: settings never reset in silence** (backups, recovery, notice, restore, complete delete) | 705e6f5, fd4aff1, eadc13f |
| ModelProbe: area command files (`Commands.<Area>.cs`, found by reflection) | (next commit after eadc13f) |

Verified in the VM after item 4: build clean, fast tests **1929 passed**, the three tier 4 UI tests that damage settings.json pass (`pytest automation/tests/test_tier4_adversarial.py -k TamperedSettings`). Not yet looked at on screen: Settings > Your data > Restore a backup, and the notice card on Today (do it in the next click-through).

## In progress

**Keenan hit its 5-hour limit a second time (about 14:50 CST, reset 18:00).** Build round 1 died with it: the blocking agent had saved nothing, history had 1 commit, licence 2 commits plus uncommitted server edits. Round 2 was launched at 18:10 CST.

**Build round 2 (workflow `wf_f2c1da61-69a`, task `w1g916cm1`): five agents, each in its own worktree and branch, committing after every item.** All five worktrees already contain `overhaul/competitive-pass` up to the ModelProbe change.

| Worktree | Branch | Plan items (in its order) | State when launched |
| --- | --- | --- | --- |
| `/home/miles/flowshield-ov-blocking` | `overhaul/wip-blocking` | 16, 15, 19, 5, 25 | nothing yet |
| `/home/miles/flowshield-ov-history` | `overhaul/wip-history` | 26 (6 done: 019dbb7) | streak fix committed |
| `/home/miles/flowshield-ov-licence` | `overhaul/wip-licence` | 10b, 10a, 10c, 10d, 10e (11a 5ea7153, 11b b41435f done) | uncommitted server edits for 10 |
| `/home/miles/flowshield-ov-sprint` | `overhaul/wip-sprint` | 14, 7a, 7b, 8, 22 | new |
| `/home/miles/flowshield-ov-shell` | `overhaul/wip-shell` | 13a, 18, 31, 17, 13b, 12, 28 | new |

**To collect a branch (whether or not the workflow finished):** `git -C <worktree> log --oneline overhaul/competitive-pass..HEAD`, read the diff, then in this worktree `git merge --no-ff overhaul/wip-<slug>`, resolve, `OVERHAUL/tools/vm-check.sh`, fix what fails, and tick the items here. Uncommitted work in a sub-worktree after a cut-off is unfinished: relaunch that agent (the round 2 script tells agents to check `git log` and `git status` and continue) rather than merging it. When a branch is fully merged: `git worktree remove <path>` and `git branch -d overhaul/wip-<slug>`.

## Next 3 items

1. Collect and merge the five round 2 branches (order: history, shell, blocking, sprint, licence), VM fast tests after each, then the click-through (`OVERHAUL/tools/walkthrough.py`).
2. Item 9 (price): cherry-pick PR #443's commits from `origin/feat/442-early-adopter-price` after the licence branch is in, resolve against the redesign. Then items 20 and 21 (one time format, copy pass) across the merged tree.
3. Items 24 and 23 (on-screen band, mini timer), 27 (self-restart) if safe, then batch 5 polish and Phase 5.

## Gotchas

- Run VM PowerShell with `OVERHAUL/tools/vm-ps.sh [--desktop] [--timeout MIN] <<'PS' ... PS` (avoids ssh quoting; `--desktop` for anything with a window). Fast tests: `python -m pytest automation/tests -m "not ui and not stripe" -q` through `--desktop`.
- The fast tests cannot run on Linux as-is (`conftest.py` imports pywinauto). Run them in the VM.
- **Usage, measured twice:** a window lasts about 1.5 hours of this kind of work. Coding inside this (large-context) thread is the most expensive way to do it; fresh sub-agents with tight briefs are several times cheaper per tool call. The lead should orchestrate, merge and verify in few turns, and hand implementation to agents.
- **Usage:** one Keenan 5-hour window does not cover 7 xhigh readers plus 7 research children plus this thread. Run sub-agents at medium/high effort, cap parallel fan-out near 6, and make every agent write its file early and append, so a limit hit loses minutes, not the run.
- **The VM dies when this thread is paused** (qemu was a child of the session). Start it detached: `setsid -f bash -c 'basalt-vm start'`. Check `basalt-vm status` after any resume.
- Local test runner on Linux: `~/.venv-basalt-overhaul/bin/python -m pytest <files> --noconftest -q -p no:cacheprovider` from `automation/` (static tests only; probe and UI tests need the VM).
- UI and Stripe tiers are one at a time per machine; the VM is the machine for UI.
- Children share this worktree. Never give two children overlapping files; research children write one file each and do not commit.
