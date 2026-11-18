# Overhaul progress

Read this first when resuming. Then `git log --oneline origin/main..HEAD`.

- **Worktree:** `/home/miles/flowshield-overhaul`, branch `overhaul/competitive-pass` (local only, never pushed, no upstream set).
- **Never:** commit/merge/push to `main`, force-push, touch other worktrees.

## Current phase

**Phase 1 (audit) and Phase 2 (competitor research) running in parallel.**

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

- Baseline verified on main + redesign (857f9b3): VM `dotnet build -c Release` 0 warnings / 0 errors; Linux compile check also clean; fast tests in the VM **1892 passed, 15 skipped, 223 deselected** (68 s). App launch + screenshots: running (`C:\basalt\captures\overhaul-baseline`).
- Phase 1 audit workflow (Keenan).
- Phase 2 competitor research children (Miles Google) — see table below.

## Active child tasks

Research child threads (thread id = `thread:delegated-task:command%3Amcp%3A70e859c3-bc48-4b3d-9594-260203e09de1%3Adelegate-task%3A<suffix>`), all now on `claudeAgent` after the Miles Google failure:

| Thread suffix | Scope (file it owns) | State |
| --- | --- | --- |
| `86f61f91-0e99-47c9-900e-2d8a249f79e6` | `OVERHAUL/research/cold-turkey.md` | running (run 2) |
| `3364d013-ae24-46f8-a93c-172fb638884e` | `OVERHAUL/research/focusme.md` | running (run 2) |
| `c3b61495-7b5b-4e85-aab0-95b5546b03ce` | `OVERHAUL/research/freedom.md` | running (run 2) |
| `a4f0ecc9-2320-435b-8ef1-6ee563bdd9ae` | `OVERHAUL/research/focus-to-do.md` | running (run 2) |
| `e15e440c-4d6c-4021-b11a-5926b064f428` | `OVERHAUL/research/forest.md` | running (run 2) |
| `755c242a-7d01-4674-b9a0-62eedc4ec052` | `OVERHAUL/research/windows-focus-sessions.md` | running (run 2) |
| `765d799a-f7fb-4a1e-9d03-7850517e5646` | `OVERHAUL/research/user-voice.md` | running (run 2) |

Research children write one file each and do not commit; the lead commits their files.

**Audit workflow (Keenan):** run id `wf_4942189d-d16`, 7 readers + 7 verifiers, each writing `OVERHAUL/audit/<slug>.md` (sprint-core, blocking, plans-schedule-sleep, history-insight, settings-licensing-lifecycle, shell-design-system, server-site-release).

## Next 3 items

1. `OVERHAUL/01-current-features.md` from the audit + VM run.
2. `OVERHAUL/02-competitors.md` from the research files in `OVERHAUL/research/`.
3. `OVERHAUL/03-plan.md`.

## Gotchas

- Run VM PowerShell with `OVERHAUL/tools/vm-ps.sh [--desktop] [--timeout MIN] <<'PS' ... PS` (avoids ssh quoting; `--desktop` for anything with a window). Fast tests: `python -m pytest automation/tests -m "not ui and not stripe" -q` through `--desktop`.
- The fast tests cannot run on Linux as-is (`conftest.py` imports pywinauto). Run them in the VM.
- UI and Stripe tiers are one at a time per machine; the VM is the machine for UI.
- Children share this worktree. Never give two children overlapping files; research children write one file each and do not commit.
