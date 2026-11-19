# Basalt overhaul: summary (19 November 2026)

Phase 5 of the competitive overhaul. What changed, how it was checked, what was left out and why, what is known to be wrong, and what to do next. The audit behind it is `01-current-features.md`, the competitor research is `02-competitors.md`, and the plan it followed is `03-plan.md`.

## Where the work is

- **Branch:** `overhaul/competitive-pass`, in the worktree `/home/miles/flowshield-overhaul`. Local only: nothing was pushed, and `main` was not touched.
- **Size:** 116 commits (100 without merges) on top of `main` at `ee8122f`. In the app, server, site, tools and tests: 132 files changed, about 17,000 lines added and 900 removed. Roughly 7,300 of the added lines are tests.
- **Base:** the first commit (`857f9b3`) merges the November redesign from `preview/368-redesign-integration` (open PRs #429, #436 to #441 and #437). Everything after that commit is this overhaul. I built on the redesign because polish on the old screens would have been thrown away when it lands.
- **Price assumed:** $14.99 once after a 7-day full trial, up to 3 devices (issue #442). The research in `02-competitors.md` supports that number.

## What changed

### Things that were broken and now work

| Was | Now |
| --- | --- |
| One unreadable `settings.json` reset the whole app in silence: license key, sprints, journal and blocklists gone. | Every save keeps the file it replaced, and one verified copy is kept per day for seven days. A failed read falls back to the newest good copy, and Today says what happened until you press OK. Settings > Your data can restore any copy. |
| Delete everything left quarantined copies (which held sprints, journal and license key) and the Start with Windows entry. | It removes the backups, the quarantined copies and the startup entry, and says afterwards whether the seat was freed. |
| Every text field was 16 px too tall with the placeholder above the typed text; the plan, journal and custom-length boxes clipped what you typed to a sliver. | Fields are 40 px, text and placeholder share a line, and typed text is readable. |
| Pressing Enter on the first step of the welcome skipped setup. | Enter goes forward at every step; Escape still skips. |
| Windows said notifications came from "FlowShield". | Notifications, Task Manager and file Properties say Basalt. The exe, folder and link scheme keep their names. |
| A blocked app run as administrator stayed open while Basalt said "closed by the shield" every 12 seconds. | An app counts as closed only when it is gone. One message says Basalt could not close it, and the summary lists it as "could not be closed". |
| The day streak never broke on a missed day if Basalt had been running. | Every day is judged once. |
| A cycle stalled if a blocked app was opened in the break, and started hours late after the PC slept through a break. | The next sprint starts and closes the app without asking. A slept-through break pauses the cycle and offers the next sprint. A journal line typed during the change is saved. |
| Pressing Start with a blocked app open left no way back. | "Not now" (or Escape) returns to Today, with the break or its offer intact. |
| Setting the PC clock back re-opened the free Cancel on a Sealed sprint; setting it forward completed the sprint with full credit. | Sprint time comes from a count that ignores the clock and still runs through sleep. |
| "Allow 5 minutes" on the Soft notice never ended while the app stayed in front. | It ends after 5 minutes. |
| A scheduled sprint that met a running sprint was dropped with only a log line; deleting a schedule had no confirm. | Basalt says the sprint did not start and offers it afterwards; delete asks first. |
| Editing another blocklist silently made it the one sprints use. | Editing and using are separate. The open blocklist says whether sprints use it, with a "Use for sprints" button. |
| The app picker said "No app called X found" while still scanning, accepted names that could never match, and called `code` "a protected system process". | It says it is still looking, refuses impossible names with what to do instead, and gives the true reason for each refusal. |
| The website notice never matched x.com and fired on every Google page for mail.google.com. | Short names and subdomains match sensibly. It is still a notice, not blocking. |
| A buyer at the 3-device cap could not free a seat from the PC that needed it. | The license's devices are listed where the message is (Settings and the trial-ended screen), and releasing one finishes the activation. |
| Deactivate wiped the key and said the seat was free even when the release failed; an email-only activation could never release its seat; renaming the PC used another seat. | Deactivate retries, keeps the license if the release fails and says so. An email-activated PC releases with a seat token. The device id no longer depends on the PC or account name, and the server moves the seat. |
| A failed Stripe webhook was never retried, so a buyer who closed the tab could end with no license. | The event is recorded only after it is handled. |
| The lost-key form said the key was on its way when the server had refused to send it. | It says so only on success. |
| Server and website addresses were frozen into every installed copy. | Only an explicit override is saved, so a host move reaches every install. |
| After a start straight to the tray, the global hotkey did nothing and an error could not show its dialog. | Both work without the window ever being opened. |
| The sleep editor reported typed, unsaved times as the window in force. | The status describes what is saved; Save and Cancel do what they say. |
| Logs had no stack traces, never rolled to a new day and were never pruned. | Traces, daily files, 14 days kept; "Copy details" includes the trace. |

### Added, from the competitor gaps

| Addition | Why |
| --- | --- |
| **A Sealed exit that costs something.** The wait starts at 30 seconds and grows with each sprint ended early in the last 7 days (60, 120, 240, capped at 300). The phrase is a freshly generated sentence that cannot be pasted. Today states the cost before Start. | "Make it harder for me to turn it off" is the most repeated wish in the research. |
| **Block games by library.** "All Steam games", "All Epic games" and each installed game, matched by the folder a program runs from. | Matching by exe name missed games started from a launcher, and the audience is students and gamers. |
| **An on-screen notice band.** Before Firm or Sealed closes an app, a small band at the top of the screen names it and counts down; sprint and break ends use it too. | The warning used to be a Windows notification, so Do Not Disturb hid it and the app just vanished. |
| **A mini timer.** A small always-on-top window with the countdown, shield and plan. It appears when Basalt is minimised during a sprint, from a button on Today, or from the tray. | The most requested Windows timer feature in rival apps' reviews. |
| **A record that builds up.** History steps back through earlier weeks, shows all-time totals and the best week, uses whole-week heatmap rows, and pages the sprint list so a year of use opens quickly. | Long-time users of rival apps stay for the record. |
| **One price from one constant: $14.99.** App, site, Stripe setup script and docs. | Port of PR #443 onto the redesigned screens. |

### Polish

- One time format, the PC's own, on every page; typed times accept either format.
- Copy pass: one name for each thing (blocklist, sleep window), no developer wording in customer errors, no statement that is untrue as written.
- Plans: the blocklist editor shows the current name and opens at its header, the template editor opens under its heading, every editor has Save and Cancel in the same place, and a disabled Save says why. One named style for compact buttons.
- The terms gate, the activation prompt and the in-window toast now match the redesigned cards.
- The window remembers its size, position and maximised state.
- The changelog's "Unreleased" block, the launch checklist's Sealed entry and Part B of the design system describe what now ships.

## How it was checked

- **Clean build and fast tests in a Windows 11 VM, on the final commit:** the Release build succeeds from empty `bin` and `obj` folders. 1,892 fast tests passed before any change; **2,813 pass now, none failing**. Many of the 921 new tests run the real C# rules (settings recovery, the sprint clock, the streak, folder matching, the Sealed wait) through the model probe; the rest pin wiring.
- **Click-through in the VM:** `OVERHAUL/tools/walkthrough.py` drives 12 flows and screenshots each; all 12 pass on the final tree. I looked at the first run, the setup panel, the Plans editors, a sprint from start to summary, the Soft notice, a Firm close with the band, the mini timer, History, the trial-ended screen and the recovery notice.
- **UI test tier (201 tests, 78 minutes, it takes over the screen):** on the full run 195 passed, 4 were skipped and 2 failed. Both failures were expectations in tests written before they could be run: the schedule field now shows the time in the PC's format, and the mini timer's accessible name is a spoken phrase. Both tests were corrected and pass. The whole tier was not run a second time after that; the two corrected tests and the band test were.
- **Independent review:** fresh agents reviewed the licence and server, blocking and sprint changes, and fixed the 8 bugs they could confirm. The most serious: a seat token could release another device's seat on the same license. No way was found for the blocker to close a protected process or Basalt itself.
- **The click-through caught two things tests had not:** the notice band's accessible name made the UI driver mistake it for the main window (driver fixed), and the privacy text no longer matched what the app sends (text fixed).

**Not checked, and it matters:**

- Nothing ran on a PC with Steam or Epic installed. Library discovery, the Win32 path lookup and blocking a launcher-started game are tested as rules only.
- No app was run as administrator against the blocker.
- One monitor, one scale, no screen reader, no high-contrast theme.
- The Stripe tier was not run (no keys in the VM), so the new seat and webhook tests under tier 7 have only been run against a local server by their author.
- The Mac and Android apps were not built. The price port changed five Swift files that were not compiled.
- Not seen on a screen: the notice after Delete everything that says whether the seat was freed, the device list on the trial-ended screen, and the Deactivate confirm. They are covered by static tests only.
- The band cannot draw over a game in exclusive full screen. The Settings text says so.

## Skipped, and why

| Plan item | Why it was left |
| --- | --- |
| 27. Basalt restarts itself if closed during a Firm or Sealed sprint | Ending the task is still the easiest bypass. A helper process that relaunches the app is the kind of change that earns "malware-like" reviews if it misbehaves once, and I could not test it enough in this pass. It is the first thing I would do next. |
| 32. Remove what the redesign orphaned | No customer sees it. The four near-identical segment templates were also left: they could not be folded without a screen to compare on. |
| 33. High contrast | Still only the window background. It needs a design pass on a real high-contrast theme. |
| 34. New site screenshots and video | The site is offline until launch (#165), and the capture kit predates the redesign. |

Verdicts on features Basalt does not have (website blocking through extensions, allowlist mode, daily budgets, sounds, sync and the rest) are in `02-competitors.md` with a reason each. Website blocking is the largest gap and stays LATER by the owners' earlier decision.

## Known issues

- An email-activated PC cannot deactivate against a server that issues no seat token. **Deploy the licence server before any build with these flows, with `DEVICE_TOKEN_SECRET` set.**
- A screen reader focused on the Sealed input does not hear the sentence to type; it is reachable only by moving to the text above.
- The break countdown, "Allow 5 minutes" and the 7-day window behind the Sealed wait still read the PC clock. Only sprint time is clock-proof.
- The mini timer's buttons work by mouse and UI Automation, not the keyboard, because the window never takes focus.
- Nine buttons in the blocklist editor still set their own padding.
- `Website/legal.html` still says "block list" in three places; I left the legal page's wording alone apart from the privacy disclosures below.
- The time count used for sprints (`Environment.TickCount64`) includes sleep on .NET 10. A reviewer found a report that .NET 11 may change that; check before moving.
- A deliberately malformed Steam manifest could widen one game's entry to the whole library.
- Low-severity findings the reviewers listed and left are in `PROGRESS.md`.

## Decisions for the owners

1. **The privacy text changed in this branch.** The app now sends a second hashed device identifier during a changeover and stores a server-issued seat token. `Website/legal.html` ("last updated" moved to 19 November 2026), the site's privacy section and the in-app "what leaves this PC" line were updated to say so. This is a legal promise: please read it. `LEGAL_CHECKLIST.md` 5.2 follows.
2. **The terms gate's sentence changed by one word** ("block list" to "blocklist") without a terms version bump.
3. **Price wording.** The port says $14.99 with the promise paragraph and FAQ sentence, but no "Early-adopter price" badge, because the redesign removed that element. "Early-adopter" implies a rise; `02-competitors.md` lists what that has cost others.
4. **The Sealed wait grows with sprints ended early at any shield**, not only Sealed ones. Say if it should be Sealed-only.
5. **One optional end-of-sprint sound?** Silent alarms are a top complaint about timer apps, but "no sounds" is a binding design rule, so I added the band and mini timer and left sound out.
6. Ten more questions, mostly about launch copy and support, are at the end of `02-competitors.md`.

## Landing it

This branch does not follow the repo's usual flow (one issue and one small pull request per change), because the brief asked for one worktree. To land it:

- **Merge the redesign PRs first** (#429, #436 to #441, #437). This branch contains them, so after they are on `main`, merging `main` into this branch resolves to this branch's side wherever both changed a file.
- **PR #443 (price) is superseded** by the port here.
- **#403 (Get help) and #404 (sleep schedule) will conflict** with the Settings and Plans changes.
- **Split by area.** The merge commits from the build rounds mark natural pull requests: settings safety (`705e6f5`), history, shell and housekeeping, blocking and game libraries, sprint logic, licence and server, price, band and mini timer, time format and copy, Plans polish. `PROGRESS.md` has the hashes.
- `tools/doc_steward/config.json` lists the `OVERHAUL/` documents as report-only and historical.

## What I would do next

1. **Run it on a real gaming PC for a day.** Steam and Epic discovery, a launcher-started game at each shield, an elevated app, a second monitor at another scale. This is the largest unverified area and the audience's main use.
2. **Item 27: come back if closed during Firm or Sealed.** With the Sealed exit now costly, ending the task is the remaining cheap bypass.
3. **Website blocking through a browser extension**, as the first release after launch. Until then the site and the app must keep saying "apps and games".
4. **A screen reader and high-contrast pass**, including the Sealed sentence and the mini timer's keyboard access.
5. **New site captures** once the screens stop moving, with the lock and the sprint as the headline and "your activity never leaves this PC" beneath.
6. **Dead code from the redesign** (item 32), to make the next change cheaper.
7. The owner purchases in #166 (code signing, domain, mail provider, hosting) remain the real gate to selling. No code replaces them.

## Accounts and usage

- The overflow account ("Miles Google") could not run this model at all: every child failed in a second with "requires usage credits", clearing around 1 December. All work ran on the Keenan account.
- Keenan hit its 5-hour limit twice on 18 November and a separate model cap that evening, which paused the work for about 18 hours. Sub-agent usage reported by the workflow tool was about 5.5 million tokens on the first day and 1.6 million on the second; the seven research children, one build round that was cut off, and this thread's own usage come on top of that.
- One audit run (about 2 million tokens) was lost to the first limit before anything was saved. After that, every agent wrote or committed as it went, and nothing else was lost.
