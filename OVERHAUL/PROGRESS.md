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

**Round 3 finished and is merged (2026-11-19, about 13:45 CST), merge commits up to c713a02; Linux compile clean; NOT yet run in the VM** (the UI tier was still running there against the pre-round-3 tree, so the VM checkout must not be synced until `ui-run.out` ends with `EXIT`).

What round 3 added:
- **Review fixes, licence** (5064301, ce24505, 4185ac5): a seat token could release another device's seat on the same licence through `nextDeviceId`; a mistyped key plus the right email stored the wrong key; `Website/legal.html`, the site's privacy section and `WhatLeavesText` now disclose the second device identifier and the seat token (legal page "last updated" moved to 19 November 2026; terms version unchanged; `LEGAL_CHECKLIST.md` 5.2 follows).
- **Review fixes, blocking** (4cda64e, 9e02683, 39261fa, c7d6e76, 45d07af): game libraries are re-read when enforcement begins and every 5 minutes; "battle.net" is a program name; switching the blocklist on Today refreshes the page's list; a reopened could-not-close app is not announced as closing. No safety hole found.
- **Review fix, sprint** (93db914): "Not now" on the open-apps question keeps the break or its offer.
- **Item 9, price** (b33e4cd): `$14.99` from `Models/Pricing.cs` in the app, the Mac app, the site, `tools/setup_stripe_store.js` and the docs; cherry-picked from PR #443 (3bb7215) and resolved to the redesigned markup. No "Early-adopter price" badge (the redesign removed that element); the promise paragraph and FAQ sentence are there.
- **Items 24 and 23** (10 commits): the on-screen notice band (`Views/NoticeBandWindow`, `Models/NoticeBand.cs`, switch in Settings > Notifications) and the mini timer (`Views/MiniTimerWindow`, `Models/MiniTimer.cs`, button on Today's running state, two tray items, switch in Settings > App). Neither has been seen on a screen yet.

Left by the reviewers as low severity (candidates for `04-summary.md` known issues): email-activated PC cannot deactivate against a server without `DEVICE_TOKEN_SECRET`; Delete everything's dialog still says the seat is freed first; "Last verified" uses a fixed date format; `TickCount64` may stop counting sleep on .NET 11; a screen reader does not hear the Sealed sentence from the input box; break countdown, "Allow 5 minutes" and the 7-day Sealed window still read the PC clock; a hostile Steam manifest could widen one game's entry to the whole library; folder normalisation cost per sweep.

**Running now:** the detached UI tier (see below) and a background wait for it (bash task). When it ends: read `ui-run.out`, then `OVERHAUL/tools/vm-check.sh` on the merged tree, then fix what is real.

UI tier result file: `/tmp/claude-1000/-home-miles-flowshield/60589cf2-f17d-4da6-94c9-01e5fa82f704/scratchpad/ui-run.out` (ends with an `EXIT` line). It ran against c09f493 (build round 2 merged, before round 3).

**Still flagged for the lead:**
- Deploy order at go-live: licence server before a build with the new seat flows; set `DEVICE_TOKEN_SECRET`.
- `Models/AppAddresses.cs` earlier-default lists are empty on purpose; add the current two addresses at the host move (#166).
- Sealed wait grows with early ends at any shield (30, 60, 120, 240, 300 s). Owner may prefer Sealed-only.
- Docs describing the old Sealed exit: `LAUNCH_FEATURE_CHECKLIST.md:243`, `Website/changelog.html:188`.
- Cannot be checked on the VM: Steam/Epic discovery and a launcher-started game.

## Next 3 items

1. Read the UI tier result; `vm-check.sh` on the merged tree (c713a02 or later); fix real failures; look at the band and the mini timer on screen (extend `OVERHAUL/tools/walkthrough.py`).
2. Round 4 (at most 3 agents, medium effort): items 20 and 21 (one time format, copy pass, changelog "Unreleased" entries, `tools/doc_steward/config.json` entries for `OVERHAUL/*.md`, Part B notes for the band and mini timer); item 29 (Plans editors); UI test fixes if needed.
3. Phase 5: clean build, fast + UI tiers, full click-through, `04-summary.md`. Not doing in this pass (say why in the summary): 27 self-restart, 32 dead-code removal, 33 high contrast, 34 site captures.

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
