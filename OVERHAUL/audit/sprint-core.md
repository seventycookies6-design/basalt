# Audit: Sprint core (Today page, timer, shields, breaks, end of sprint, momentum)

## Scope

Read once, in full: `DesktopApp/ViewModels/TodayViewModel.cs` (2571 lines), `DesktopApp/Views/TodayView.xaml` (60-760), `DesktopApp/Views/SetupPanel.xaml`, `DesktopApp/Models/{CycleState,EndSprintPolicy,DailyGoal,TodayCopy,Milestones,RingCaption,BreakCopy,ShieldCopy,SprintOptionsCopy}.cs`.
Grepped only: `TodayView.xaml.cs`, `MainViewModel.cs`, `MainWindow.xaml.cs`, `Models/AppSettings.cs` (`RunningSprint.Decide/RecordedEnd/NoteStillWatching`), `automation/tests` (test names).
Not read: `SetupPanel.xaml.cs`, `StartSprintArg.cs`, the blocker, the scheduler, History.
Nothing was run (Linux, read-only). Every finding is from reading code; confidence says how sure the reading is.

## Features

### Sprint length: presets and custom — solid
- What it does: 15/25/45/60/90 segments plus Custom (5-240, typed, validated as you type, remembered) in the setup panel (SetupPanel.xaml:83-130, TodayViewModel.cs:381-513).
- Bugs:
  - [low] Idle and running countdowns use different formats — pick 90 -> idle ring "90:00", one second after Start "1:29:59" — TodayViewModel.cs:2480 vs 2157 — `RemainingText = $"{SelectedMinutes:00}:00";` — high.
  - [low] A custom default restored at launch may light no segment — `Today.SelectedMinutes = Settings.DefaultSprintMinutes;` (MainViewModel.cs:95) sets 50 without `IsCustomSelected`, so `PresetMinutes` is 50 and neither a preset nor Custom is checked — medium-low (line 95's surroundings not read).
- UX problems:
  - Length lives behind "Set up" while the shield sits on the card; the panel's footer has to explain it ("The shield level stays on Today, next to Start.", SetupPanel.xaml:70).
  - With an invalid custom length Done and Close do nothing (TodayViewModel.cs:1166-1167 keeps the panel open); only the amber line says why.
- Tests: covered (about 25 `custom` tests, tier1/tier3).

### Shield choice (Soft / Firm / Sealed) and its warnings — solid
- What it does: segmented selector on the Now card, Shift+1/2/3, one-line promise plus "best for", amber caveats for Sealed without Start-with-Windows and Soft with hard kill (TodayView.xaml:235-293, TodayViewModel.cs:515-548).
- Bugs:
  - [low] Shift+1/2/3 change the shield during a break and while the result card is up, with no selector on screen; a cycle's next auto-started sprint takes it — TodayViewModel.cs:1395-1396 — `_main.CurrentPage == AppPage.Today && !_main.FirstRun.IsVisible && !IsRunning;` — high.
- UX problems:
  - "Best for classes / homework / exams" is student-only copy on a product sold to anyone.
  - Sealed's real cost (30 s wait and a typed phrase) is not stated before Start; "locks the list until the sprint ends" is all it says.
- Tests: covered (tier1 models, tier3 UI).

### Setup panel: sprints in a row, blocklist — rough
- What it does: flyout with length, "Sprints in a row" 1-4 and a blocklist dropdown showing each list's apps (SetupPanel.xaml:132-199).
- Bugs: none found.
- UX problems:
  - A sprint can be started on a blocklist with 0 apps; the only hint is "Default blocklist, 0 apps" in the summary and the status "Basalt is holding at Firm." (RingCaption.Engaged) while nothing is blocked.
  - Break lengths are not here (Settings only), though the panel is where a cycle with breaks is chosen.
  - Cycle count persists across launches (`S.CycleSprints`), so a "4 sprints" choice made once silently applies to every later Start.
  - Two identical closers (X and Done) and no Start button in the panel: set up, close, then find Start.
- Tests: covered for cycle and dropdown ids; thin for the panel's own behaviour.

### Intention ("Your plan") — solid
- What it does: optional 80-character line, shown large while running, repeated in the journal prompt (TodayViewModel.cs:576-604, TodayView.xaml:296-327).
- Bugs: none found.
- UX problems: in a cycle the plan is cleared after sprint 1 (`IntentionText = ""`, 2306) and sprints 2-4 auto-start with none.
- Tests: covered (tier1/test_goals_journal.py).

### Pre-sprint "blocked apps are open" question (F7) — broken
- What it does: if a blocked app is open when Start is pressed, the Now card's right side becomes a two-button question (TodayViewModel.cs:1786-1799, TodayView.xaml:394-413).
- Bugs:
  - [medium] No way to back out — press Start with a blocked app open -> the only buttons are "Close them now" and "Start anyway", both call `StartSprint()`; Start, Set up and the plan field are hidden (`ReadyVisible`, 1220) until one is pressed — TodayViewModel.cs:1732-1750, TodayView.xaml:404-411 — `_closeThemNowCommand ??= new RelayCommand(() => DismissRunningApps(closeThem: true));` — high.
  - [medium] Drawn on top of the result card — result card up (`JournalPromptVisible`), blocked app open, then "Start next sprint", a template's Start, Space, or a cycle's break running out -> both StackPanels in the single-cell `NowSide` Grid are visible at once — TodayView.xaml:394 and 416; TodayViewModel.cs:1796 sets `RunningAppsPanelVisible = true;` before `BeginRunning` clears the prompt (1888) — medium-high.
  - [low] The list is a snapshot: closing the apps yourself leaves the question up, still naming them — TodayViewModel.cs:1791-1792 — high.
- UX problems:
  - At Firm and Sealed both buttons do the same thing (the code comment at 1742-1749 says so); a choice with one outcome.
  - "They will be asked to close ... with N seconds to save" is the only warning; there is no "let me save first, I'll start after".
- Tests: thin (tier3 presses the two buttons; nothing for backing out or for the question arriving mid-cycle).

### Running state: ring, countdown, status line, Details — solid
- What it does: draining ring, "until 10:19 PM", "Sprint 2 of 3", status "Basalt is holding. 3 apps blocked at Firm.", Details disclosure with shield, blocklist, start time and blocks so far (TodayView.xaml:124-185, 318-359; TodayViewModel.cs:2083-2163).
- Bugs: none found beyond the clock ones under "Surviving restart".
- UX problems:
  - What is blocked is a count; the app names are one click away on another page, not in Details.
  - "Adds when this sprint finishes" on the Momentum card does not say how much.
- Tests: covered (tier3 ids, tier5 ring captions).

### Ending early and the escape hatch per shield — rough
- What it does: first 2 minutes "Cancel sprint" (no record); then Soft ends at once, Firm confirms after 5 s, Sealed waits 30 s then needs "end my sprint" typed; the panel states the momentum cost before you pay it (EndSprintPolicy.cs:52-104, TodayViewModel.cs:186-258). Quit and window close go through the same flow.
- Bugs:
  - [medium] Setting the PC clock back turns any sprint, Sealed included, back into a free cancel — 40 minutes into a Sealed sprint, set the clock back an hour -> button reads "Cancel sprint", one click, no wait, no phrase, no record, no momentum loss — TodayViewModel.cs:168 and EndSprintPolicy.cs:74 — `private TimeSpan Elapsed => _current is null ? TimeSpan.Zero : DateTime.UtcNow - _current.StartedUtc;` / `elapsed < GracePeriod ? EndFlow.Cancel` — high.
- UX problems:
  - Sealed's phrase is printed in the same panel it must be typed into; against Cold Turkey or FocusMe this is a 30-second speed bump, and the copy should say so rather than "sealed".
  - The panel's "N minutes left" is written once when it opens and goes stale during Sealed's 30 s.
  - Grace-period cancel inside a cycle silently drops the whole cycle (TodayViewModel.cs:272); nothing says "cycle cancelled".
- Tests: covered (about 20 sealed/phrase tests); none with a clock moved back.

### Completion and the summary card — solid
- What it does: lit mark replaces the ring; "25 minutes focused", "Firm, 10:04 to 10:19 PM.", what was closed or nudged, which apps, today's momentum change, streak day (TodayViewModel.cs:2207-2433, TodayView.xaml:416-446).
- Bugs:
  - [low] The notification prints momentum with a decimal the app never shows ("Momentum 196.0") — TodayViewModel.cs:2317 — `$"{_current.PlannedMinutes} minutes done. Momentum {S.MomentumScore:0.0}.",` — high.
  - [low] Dead line: `Progress = completed ? 1 : Progress;` (2308) is overwritten by `UpdateIdleDisplay()` on 2309 (sets 0) — high.
- UX problems:
  - An interrupted sprint (PC slept) gets no card at all, only a toast and a status line; the minutes it did record are not shown.
  - A sprint that slept through its end still records its full planned length once half was watched (AppSettings.cs:285), so "60 minutes focused" can be 31.
- Tests: covered (tier1 copy, tier3 summary ids).

### "What moved?" journal line — rough
- What it does: one text box under the summary; Save note writes it to the last session, Not now closes the card (TodayViewModel.cs:2463-2475, 1305-1312).
- Bugs:
  - [medium] In a cycle the prompt is taken away mid-typing — sprint 1 of 3 ends, break auto-starts, user is typing the note when the break runs out -> next sprint starts and `BeginRunning` hides the card; the text is never saved — TodayViewModel.cs:1888 — `JournalPromptVisible = false;` — high.
  - [low] Saving an empty box toasts "Logged." and stores an empty note — TodayViewModel.cs:2466-2469 — high.
- UX problems:
  - Enter in the box does not save (no default button bound in TodayView.xaml:458-466).
  - No way back to a skipped note from Today; it has to be found on History.
- Tests: covered for save (8 journal tests); none for the cycle case.

### Breaks and multi-sprint cycles — broken
- What it does: a finished sprint offers a 5-minute break (15 on every fourth in a row); in a cycle the break and the next sprint start by themselves; break state survives a restart (CycleState.cs, TodayViewModel.cs:659-953, 2338-2372).
- Bugs:
  - [medium] A cycle stops by itself whenever a blocked app was opened in the break — 3 x 25 cycle, open Discord during the break (the shield is down for exactly this), break runs out -> `StartSprint()` puts up the F7 question and returns; nothing is enforced until someone answers it in a window that may be in the tray, yet the notification says "Back to it — sprint 2 of 3." — TodayViewModel.cs:895 and 1786-1799 — `if (_cycle.StartsNextSprint) StartSprint();` — medium-high.
  - [medium] Sleep or hibernate during a cycle's break auto-starts the next sprint on wake, however long later — close the lid in the break, open it next morning -> first tick ends the break and starts sprint 2 (Sealed included, if no blocked app is open); the restart path refuses exactly this ("that needs someone at the desk", 924-928) — TodayViewModel.cs:902-906 — `EndBreak(notify: true);` / `ContinueCycleOrIdle();` — medium-high.
  - [low] "Sprints in a row" for the long break never expires — 3 finished on Monday, 1 on Thursday -> Thursday's is "4 sprints in a row, so this break is 15 minutes" — TodayViewModel.cs:2264-2269 (reset only on a non-finished sprint) — high.
- UX problems:
  - A single sprint's "Take a break" offer stays on screen indefinitely (the tick keeps running for it, 2096-2099).
  - "End break" in a cycle starts the next sprint at once; the label does not say so. "Start next sprint" beside it does the same thing.
  - During a break the ring, status line and card all say the shield is down, but nothing shows what the next sprint will be (length, shield).
- Tests: covered for rules (tier1 CycleState) and one tier3 cycle; none for open apps at break end or sleep during a break.

### Surviving restart, crash, sleep and clock change — broken
- What it does: the running sprint is saved before enforcement starts, a heartbeat adds watched time every 30 s, a restart resumes it on its own blocklist, and a sprint whose time ran out unwatched is "interrupted" rather than finished (TodayViewModel.cs:1937-2081, 2103-2127; AppSettings.cs:224-286).
- Bugs:
  - [medium] Winding the clock forward ends any sprint, and past halfway it pays out in full — 90-minute Sealed sprint, at minute 46 set the clock ahead two hours -> "Sprint complete", +30 momentum, 90 minutes towards the goal and streak, shield down; before halfway it is "interrupted" with no penalty and the shield still drops — TodayViewModel.cs:2104-2125, AppSettings.cs:254 and 285 — `var remaining = _endsAtUtc - now;` / `return nowUtc > plannedEndUtc ? plannedEndUtc : nowUtc;` — high.
  - [medium] Clock set back: free cancel (see Ending early) — TodayViewModel.cs:168.
- UX problems:
  - The countdown is pure wall clock; `Environment.TickCount64` is already tracked (2173-2197) but only to log late ticks.
  - A crash or Task Manager kill simply stops the blocker until Basalt is started again; the Sealed caveat mentions reboot, not this.
- Tests: covered well for restart and sleep (26 resume/interrupt tests); none assert that a clock step cannot earn credit or re-open Cancel.

### Momentum and "How momentum works" — rough
- What it does: +10 x (minutes/25, clamped 0.5-3) per finished sprint; ended early x0.85-2 (Sealed x0.7-5); 30-day line scaled to its own peak; the explainer is a link to History (TodayViewModel.cs:2439-2461, 1015-1019, 1030-1050).
- Bugs: none found (the arithmetic matches what the end panel predicts).
- UX problems:
  - Easily gamed and oddly capped: twelve 5-minute sprints an hour earn +60, one 60-minute sprint +24, and anything over 75 minutes earns the same +30 (`Math.Clamp(session.PlannedMinutes / 25.0, 0.5, 3.0)`, 2445).
  - A bare number with no scale or unit; "How momentum works" leaves Today for another page.
  - Nothing in these files lowers it for days away, so it only ever falls when a sprint is ended early: the honest user who tries hard sprints is the one who loses points.
  - The chart rescales to its own peak, so a flat week and a great week look alike.
- Tests: covered (13 momentum tests).

### Day streak — broken
- What it does: counts days with a finished sprint, or with the daily goal met; one planned day off per rolling week (DailyGoal.cs:139-233).
- Bugs:
  - [medium] A missed day does not break the streak if Basalt was opened that day — streak 5, Tuesday Basalt runs (it starts with Windows) but no sprint is done, Wednesday launch -> `Settle` walks from `settled + 1`, which is Wednesday itself, and breaks out; Tuesday is never judged, streak stays 5 and becomes 6 on the next sprint — DailyGoal.cs:210-221 — `for (var day = settled.AddDays(1); day <= date; day = day.AddDays(1))` ... `if (day == date) { CountDayIfNewlyCounted(s, date); break; }` — high (the only streak-breaking tests settle 2-3 days back: tier1/test_goals_journal.py:87, 119).
  - [low] A sprint that crosses midnight counts for no streak day — started 23:40, finished 00:10 -> it belongs to yesterday by start date (DailyGoal.cs:52, 82) but `NoteProgress` is asked about the new day (TodayViewModel.cs:2441, 2452) and yesterday is never re-judged — medium.
- UX problems: "No streak yet" and "1-day streak" sit on the Momentum card with no hint of what makes a day count (goal or one sprint).
- Tests: covered for the cases written; the daily-opened missed day is untested.

### Daily goal bar — solid
- What it does: "42 / 90 minutes" or "1 / 3 sprints" with a bar, "Goal met" / "Day off", a toast when it is reached; hidden with no goal (TodayViewModel.cs:2544-2562, TodayView.xaml:626-644).
- Bugs: none found here (the midnight case above also leaves the late sprint off today's bar).
- UX problems: no way to set or change the goal from Today; the bar is invisible until someone finds it in Settings.
- Tests: covered (18 goal tests).

### Milestones — rough
- What it does: four one-off cards (first Sealed sprint, ten hours, seven-day streak, momentum 100), shown once under the summary, then listed on History (Milestones.cs, TodayViewModel.cs:2379-2391).
- Bugs:
  - [low] The card sits inside the summary panel, so Save note or Not now removes it with the summary, and it is already marked shown — TodayView.xaml:480-495 inside the `JournalPromptVisible` panel; TodayViewModel.cs:2390 `foreach (var record in fresh) record.Shown = true;` — high.
- UX problems: four milestones, all reachable inside the first two weeks (momentum 100 is about ten 25-minute sprints); a paying customer never sees another.
- Tests: thin (3 tests).

### Template cards on Today — rough
- What it does: one card per template; the card fills Today in, its small Start button starts the sprint (TodayView.xaml:697-757, TodayViewModel.cs:1462-1513).
- Bugs:
  - [low] Clicking a card when the trial has ended does nothing and says nothing (reachable while the result card holds the lock screen back) — TodayViewModel.cs:1464 — `if (IsRunning || IsOnBreak || _main.IsLocked) return;` — medium.
- UX problems:
  - The heading says "One click starts the sprint." but a click on the card only fills in (tooltip "Fill in Today with this template"); only the small Start does what the heading says.
  - Filling in gives no feedback beyond the summary line changing; the applied card is not marked.
  - The card hides entirely with no templates, so a new user never learns templates exist from Today.
- Tests: covered (tier3 template ids, tier5 schedule lifecycle).

### Heads-up card for scheduled sprints — solid
- What it does: "Homework evening starts at 17:00" naming the open apps it will close, "is due now", or "You missed ..." for 30 minutes; Start now / Skip today (TodayViewModel.cs:1555-1670).
- Bugs: none found.
- UX problems: the text is "45 minutes at Firm." even for a 3-sprint cycle; "Skip today" toasts "Your momentum is unchanged", an answer to a question nobody asked.
- Tests: covered (11 heads-up tests).

### Up next card — solid
- What it does: next schedule start or the sleep window, whichever is first (TodayViewModel.cs:1373-1392, TodayCopy.cs:135-175).
- Bugs:
  - [low] If the soonest schedule's template was deleted, "Nothing scheduled" shows even when later schedules exist — TodayViewModel.cs:1377-1385 — `if (soonest.Schedule is not null && S.FindTemplate(soonest.Schedule.TemplateId) is { } template)` — medium.
- UX problems: none worth listing.
- Tests: covered (tier1 TodayCopy).

### Trial and lock interplay — solid
- What it does: Start is refused with a toast once locked; the lock screen waits for a running sprint, a break and the summary card (MainViewModel.cs:172-188, TodayViewModel.cs:1777-1781, 2471-2474).
- Bugs: none found.
- UX problems: the lock waits for the summary card with no time limit, and a cycle that hits the lock mid-run just stops with a toast.
- Tests: covered (tier1/test_licensing.py, #284 regression).

### Keyboard: Space to start or end — rough
- What it does: Space on Today toggles the sprint unless a text box has focus or the setup panel is open (TodayViewModel.cs:1080-1097).
- Bugs:
  - [low] Space during a break, or with the result card up, starts a new sprint at once (ending the break, dropping the unsaved note) — TodayViewModel.cs:1093-1097 has no `IsOnBreak` / `JournalPromptVisible` / `RunningAppsPanelVisible` check — medium (depends on which control has focus).
- UX problems: the shortcut is undiscoverable from Today (no hint on the Start button).
- Tests: thin.

## Cross-cutting observations

- **The wall clock is trusted everywhere.** Countdown, grace period, break end and the half-watched rule all read `DateTime.UtcNow`. Sleep was handled carefully (#203, #300); a clock step was not. One monotonic "seconds watched" figure would close the forward-credit and back-cancel holes together.
- **`StartSprint()` is one door for six callers** (Start, Space, tray, template, schedule, cycle). The F7 question assumes a person just pressed something; the cycle and Space paths break that assumption (stalled cycle, overlapping panels, no cancel).
- **The Now card's right side is five overlapping panels in one Grid cell** (TodayView.xaml:198-501), each with its own visibility flag. Only `ReadyVisible` excludes the others; the F7 panel and the summary panel can both be true.
- **November redesign leftovers in TodayViewModel.cs** (no binding or caller outside the file):
  - `SummaryIntentionText` / `SummaryIntentionVisible` (635-639, still filled at 2420-2422).
  - `PrimaryActionLabel` (351), `NotRunning` (322), `ShieldLevels` (515), `ProfileSwitcherVisible` (1122), `SprintOptionsRowVisible` as a public property.
  - `GetProCommand` on Today (55, 493): freemium-era name, unbound in TodayView/SetupPanel.
  - `BlocksToday`, `SessionsToday`, `FocusMinutesToday` (957-964): no longer bound; blocks today are not shown anywhere on Today now.
  - `SprintOptionsToggleText` is a constant "Set up" behind a binding (1172); `SkipBreakCommand` / `SkipBreakButton` now mean "End break"; `Log.Info(IsOnBreak ? "break cut short" : "break skipped")` (842) has a dead branch.
  - Comments still describe removed UI: "the cycle chooser above it" (68), "the template chips" (74), "segmented buttons" for the blocklist.
- **Copy drift:** "shield" means three things (the level, the sprint's blocking, the nightly sleep shield); "Blocked Apps page" in comments vs "Plans" in the UI; student-only "best for" lines.

## Strengths to protect

- The end-of-sprint rules are pure, UI-free and well tested (`EndSprintPolicy`, `CycleState`, `DailyGoal`), and the end panel states the exact momentum cost before the user pays it.
- Restart, crash and sleep handling is unusually careful: saved before enforcement, heartbeat with a cap, "interrupted" as an honest third outcome, a Sealed sprint resumes on its own blocklist.
- The copy never over-promises: Soft says it only nudges, the hard-kill and Sealed-without-autostart caveats sit beside the selector, break text names the sleep shield when it is still up.
- The summary card names which apps were stopped and how often, which is evidence the blocker worked that Windows Focus Sessions and Freedom do not give.
