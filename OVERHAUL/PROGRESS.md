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

**Build round 2 finished and is merged (2026-11-18, about 19:00 CST).** All five agents completed every item on their lists; the five branches merged into `overhaul/competitive-pass` with no textual conflicts (merge commits f555043 history, 97918f3 shell, a29b3f9 blocking, c476521 sprint, 7dadb1a licence). After the merge: Linux compile clean, VM build clean, VM fast tests **2501 passed** (one pinned-text test updated, c09f493).

Items now in the branch (implemented, fast-tested, NOT yet reviewed or clicked through): 5, 6, 7a, 7b, 8, 10a-e, 11a, 11b, 12, 13a, 13b, 14, 15, 16, 17, 18, 19, 22, 25, 26, 28, 31.

**The first review round (`wf_28773ddd-d1a`) died after 90 seconds on 2026-11-18 at about 19:10 CST: "You've reached your Fable limit".** That is a separate cap from the 5-hour window; this thread was resumed at 13:00 CST on 2026-11-19. Nothing was committed by those reviewers. The UI tier run was killed with the session.

**Running now (launched 2026-11-19 13:05 CST):**
1. Round 3 (workflow `wf_3f82b830-527`, task `wh5o05qig`), five agents, each committing in a sub-worktree:
   - reviewers that fix what they confirm: licence in `flowshield-ov-licence`, blocking in `flowshield-ov-blocking`, sprint in `flowshield-ov-sprint` (history and shell areas get no dedicated reviewer: lower risk, covered by tests and the click-through);
   - plan item 9 (price $14.99 from one constant, port of PR #443) in `flowshield-ov-shell`;
   - plan items 24 then 23 (on-screen notice band, mini timer) in `flowshield-ov-history`.
   Collect: `git -C <worktree> log --oneline overhaul/competitive-pass..HEAD`, then `git merge --no-ff overhaul/wip-<slug>` here and `OVERHAUL/tools/vm-check.sh`.
2. The full UI tier in the VM, as a detached systemd user unit so a session pause cannot kill it. Result file: `/tmp/claude-1000/-home-miles-flowshield/60589cf2-f17d-4da6-94c9-01e5fa82f704/scratchpad/ui-run.out` (ends with an `EXIT` line). The build agents rewrote several tier 3 tests, so failures need reading.

**Things the agents flagged for the lead (not done yet):**
- Privacy text: the app now also sends `nextDeviceId` and stores a server-issued seat token; `Website/legal.html` line 207 and the in-app "what leaves this PC" text must match (the licence reviewer was asked to fix this).
- Deploy order at go-live: the licence server must be deployed before a build with the new seat flows ships.
- `ConfirmDeleteDialog` says the seat "is freed for another device first"; offline it is not. `DeactivateAsync` now returns `SeatReleased` for Delete everything to use.
- `Models/AppAddresses.cs` earlier-default lists are empty on purpose; add the current two addresses at the host move (#166).
- Sealed wait grows with early ends at any shield (30, 60, 120, 240, 300 s). Owner may prefer Sealed-only.
- Docs still describing the old Sealed exit: `LAUNCH_FEATURE_CHECKLIST.md:243`, `Website/changelog.html:188`.
- Break countdown still follows the PC clock (only sprint time is monotonic).
- `$4.99` still in `Views/SleepBlockingView.xaml:23` and the trial-ending notification (item 9 will fix).
- Cannot be checked on the VM: Steam/Epic discovery and a launcher-started game; an elevated blocked app (can be done: start charmap elevated).

## Next 3 items

1. Collect the review round's fixes (merge the five wip branches again), VM fast tests, read the UI tier result and fix what is real, then the click-through (`OVERHAUL/tools/walkthrough.py`, extend it for the new flows).
2. Item 9 (price $14.99 from one constant: cherry-pick PR #443 from `origin/feat/442-early-adopter-price`, resolve against the redesign), then items 20 and 21 (one time format, copy pass) across the merged tree, then 24 and 23 (on-screen band, mini timer).
3. Batch 5 polish (29, 30, 32, 34), item 27 if safe, then Phase 5: clean build, all tests, click-through, `04-summary.md`.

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
