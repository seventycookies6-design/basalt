# Basalt: current features (audit, 18 November 2026)

Phase 1 of the competitive overhaul. This is an inventory of what the Windows product does today, how well each part works, and what is wrong with it. It proposes nothing; later phases do that.

## What Basalt is, who it is for, and the price assumed

Basalt (formerly FlowShield) is a Windows focus timer and app blocker, written in WPF on .NET 10. You pick a sprint length and a shield, press Start, and Basalt deals with the apps on your blocklist until the timer ends:

- **Soft** shows a full-screen notice over a blocked app and leaves it running.
- **Firm** warns the app to save, waits 10 seconds, then closes it.
- **Sealed** does the same and locks the blocklist until the sprint ends.

Finished sprints feed a momentum score, a day streak, an optional daily goal and a one-line journal. Around that core sit named blocklists, study templates, scheduled sprints, a nightly sleep window, a History page with a heatmap and export, a 7-day full trial, and a one-time licence for up to 3 devices. There is no account. Everything is stored in one encrypted file on the PC.

**Audience so far:** students and gamers on Windows PCs who want distracting apps closed while they study or work.

**Price assumed: $14.99 once, 3 devices, no subscription, no account.** `main`, the app and the site all still say $4.99. Issue #442 records the decision to move to $14.99 ("early-adopter price") and PR #443 is open. Price findings below are judged against $14.99. If #443 does not merge, the wrong-price findings fall away and only "the price is typed out in many places" remains.

**State of the business:** internal beta. Stripe is in test mode, the site is offline on purpose (#165), and hosting, email and signing are parked in the go-live batch (#166). No stranger can buy Basalt today, so purchase-path findings are launch gates, not live incidents.

## How this audit was done (and its limits)

1. **Six read-only subsystem audits** (`OVERHAUL/audit/*.md`: sprint-core, blocking, plans-history, settings-licensing-lifecycle, shell-design-system, server-site-release). Each reader read the code on branch `overhaul/competitive-pass` (main plus the November redesign, commit 857f9b3) on Linux. Nothing was run by the readers. All six expected files were present.
2. **A run by the lead in a Windows 11 VM on 18 November 2026:** Release build with 0 warnings and 0 errors (also a Linux compile check); fast tests 1892 passed, 15 skipped, 223 deselected in 68 s; the app launches and every main page renders in dark and light at 1536x824 and 1092x614. A click-through worked end to end for: the terms gate, the three first-run steps, the setup panel, the blocklist editor and app search, the schedule, template and sleep editors, starting, running and completing a sprint with the summary and break offer, ending early inside the grace period, the Soft notice over a blocked app, Firm closing an open blocked app, History with export, and the trial-ended screen.
3. **A verification pass for this document.** For every reader bug marked high, and every feature rated broken or stub, the cited lines were opened and read again. A number of medium bugs that rank high below were checked the same way.

**Tags on each finding:**

- **(code-confirmed)** the cited lines were re-read for this document and the code does what is described. It was not run unless the tag also says so.
- **(seen running)** the lead saw it in the VM.
- **(reader-only)** from a subsystem audit, not re-checked. Treat line numbers as approximate.

**Ratings:** *solid* works and is tested, with minor problems only. *rough* works on the main path but has real bugs or UX problems. *broken* has at least one confirmed case where it gives a wrong result, loses data, says something untrue, or its promise can be defeated; the main path may still work. *stub* is barely implemented.

**Limits.** Nothing was tested with an elevated app, a second monitor, a screen reader, a real payment, a tray-only launch, a sleeping PC or a year of history. Performance was read, not measured. The 223 deselected UI and Stripe tests were not run. The readers listed 101 features; three were the same feature seen from two audits and are merged here, leaving 98 rows. No reader claim that was re-checked turned out to be false; a few were downgraded or had a citation corrected, and those are named where they appear.

App paths below are file names under `DesktopApp/`. Server, site and tool paths are written in full.

## Scorecard

| Area | Features | Solid | Rough | Broken | Stub |
| --- | ---: | ---: | ---: | ---: | ---: |
| Today and the sprint | 20 | 9 | 7 | 4 | 0 |
| Blocking and blocklists | 11 | 3 | 7 | 1 | 0 |
| Plans (templates, schedules, sleep) | 5 | 1 | 4 | 0 | 0 |
| History and your data | 6 | 2 | 4 | 0 | 0 |
| Trial, licence and buying in the app | 9 | 1 | 6 | 2 | 0 |
| Settings, first run and lifecycle | 10 | 4 | 5 | 1 | 0 |
| Shell, design system, accessibility | 16 | 3 | 10 | 2 | 1 |
| Licence server | 12 | 1 | 9 | 2 | 0 |
| Site, checkout and release | 9 | 0 | 7 | 1 | 1 |
| **Total** | **98** | **24** | **59** | **13** | **2** |

A quarter of the product is solid, and the solid parts are the pure rules (timing, schedules, statistics, parsing). Most of what is rough is the surface around them: editors, feedback, copy and layout. The broken rows cluster in three places: settings recovery, the licence and seat flows, and the edges of the sprint (cycles, clock, streak).

## Features by area

### Today and the sprint

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| Sprint length: presets and custom | solid | Validated 5 to 240, remembered, about 25 tests. | The custom field clips what you type to a sliver; the ring still updates, SetupPanel.xaml:119 (seen running; cause under Text fields). Idle ring reads 90:00, running reads 1:29:59, TodayViewModel.cs:2480 (reader-only). Length sits behind Set up while the shield stays on the card (reader-only). |
| Shield choice and warnings | solid | Promises and caveats are honest and tested. | Shift+1/2/3 change the shield during a break with no selector on screen, TodayViewModel.cs:1395 (reader-only). Sealed's real cost, a 30 s wait and a typed phrase, is not stated before Start (reader-only). "Best for classes, homework, exams" is student-only copy (reader-only). |
| Setup panel: sprints in a row, blocklist | rough | Seen working; missing guards and a Start button. | A sprint can start on a blocklist with 0 apps and the status still reads "Basalt is holding at Firm." (reader-only). The cycle count silently persists across launches (reader-only). No Start in the panel; break lengths are in Settings (reader-only). |
| Intention ("Your plan") | solid | 80-character cap, shown while running and in the journal prompt. | Cleared after sprint 1 of a cycle, TodayViewModel.cs:2306 (reader-only). |
| Open-apps question before a sprint | broken | There is no way to back out. | Both buttons call StartSprint; Start, Set up and the plan field stay hidden until one is pressed, TodayViewModel.cs:1732-1750, TodayView.xaml:404-411 (code-confirmed). It can draw on top of the result card, TodayView.xaml:394 and 416 (reader-only). The list is a snapshot and goes stale, TodayViewModel.cs:1791 (reader-only). |
| Running state: ring, countdown, Details | solid | Seen working; clear and tested. | Details gives a count of blocked apps, not their names (reader-only). |
| Ending early, per shield | rough | Grace, Firm and Sealed flows are right and tested, but the clock is trusted. | Setting the PC clock back makes elapsed time negative, which re-opens the free Cancel even at Sealed, TodayViewModel.cs:168, EndSprintPolicy.cs:73-75 (code-confirmed, not run). Sealed's phrase is printed in the panel it is typed into (reader-only). Cancelling inside a cycle drops the whole cycle without saying so, TodayViewModel.cs:272 (reader-only). |
| Completion and summary card | solid | Seen working; names the apps that were stopped. | Notification says "Momentum 196.0" with a stray decimal, TodayViewModel.cs:2317 (reader-only). An interrupted sprint gets no card (reader-only). |
| "What moved?" journal line | rough | Saves, but is easy to lose. | In a cycle the next sprint auto-starts and hides the prompt mid-typing; the text is not saved, TodayViewModel.cs:1888 (code-confirmed line, scenario not run). An empty save toasts "Logged.", :2466 (reader-only). Enter does not save (reader-only). |
| Breaks and multi-sprint cycles | broken | "Starts by itself" fails in two ordinary cases. | A cycle stalls if a blocked app was opened in the break: the open-apps question goes up and nothing is enforced, after "Back to it" was already notified, TodayViewModel.cs:895, 1786-1799 (code-confirmed, not run). Sleep during a break: the first tick on wake starts the next sprint, Sealed included, :899-906 (code-confirmed, not run). "Sprints in a row" for the long break never expires, :2264 (reader-only). |
| Surviving restart, crash, sleep, clock change | broken | Restart and sleep are handled with care; a clock change is not. | Clock set forward past halfway completes the sprint with full momentum and goal credit; before halfway it ends as interrupted with no penalty and the shield down, TodayViewModel.cs:2103-2126, AppSettings.cs:245-256 (code-confirmed, not run). A crash or Task Manager kill stops blocking until Basalt is started again (reader-only). |
| Momentum and its explainer | rough | Arithmetic is consistent; the scoring is odd. | Twelve 5-minute sprints (+60) beat one 60-minute sprint (+24); nothing above 75 minutes earns more, TodayViewModel.cs:2445 (reader-only). A bare number with no scale; the explainer leaves Today (reader-only). |
| Day streak | broken | A missed day does not break it. | Settle never judges a day on which Basalt ran: the walk starts at the day after the last settled day, which is today, and stops. With Start with Windows on, the streak only grows, DailyGoal.cs:185-233 (code-confirmed, not run). A sprint crossing midnight counts for no streak day, TodayViewModel.cs:2452 (reader-only). |
| Daily goal bar | solid | Correct, 18 tests. | Cannot be set from Today; invisible until found in Settings (reader-only). |
| Milestones | rough | Only four, all reachable in two weeks. | The card disappears with Save note and is already marked shown, TodayViewModel.cs:2390 (reader-only). |
| Template cards on Today | rough | Heading and behaviour disagree. | Heading says "One click starts the sprint." but a click on the card only fills Today in (reader-only). A click does nothing and says nothing when locked, TodayViewModel.cs:1464 (reader-only). |
| Heads-up card for scheduled sprints | solid | Names what will close, expires correctly, 11 tests. | Text ignores cycles (reader-only). Its times are 12-hour while Plans shows 24-hour (seen running). |
| Up next card | solid | Shows the next schedule or the sleep window. | Says "Nothing scheduled" if the soonest schedule's template was deleted, TodayViewModel.cs:1383 (reader-only). |
| Trial and lock interplay | solid | Start is refused when locked; the lock waits for sprint, break and summary. | No time limit on the summary hold (reader-only). |
| Keyboard: Space to start or end | rough | Works; undiscoverable and unguarded. | Space during a break or over the result card starts a new sprint at once, TodayViewModel.cs:1093 (reader-only). |

### Blocking and blocklists

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| Detecting and closing blocked apps | broken | The main path was seen working; an app run as administrator is not closed and Basalt says it was. | KillAll swallows the access-denied error, then "closed by the shield" is reported, about every 12 s for the whole sprint, AppBlockerService.cs:511-514, 626-641 (code-confirmed; not run with an elevated app). Hard kill makes the same claim, :467-468 (code-confirmed). Matching is by exe name only, so renamed exes and launcher-started games slip through (reader-only). Up to 2 s to notice plus a fresh 10 s on every relaunch, with no escalation (reader-only). Soft writes a log line every 2 s per running blocked app, :457 (code-confirmed). |
| Critical-process safety list | solid | Checked on every close, name and add path; not user-editable. | Typing "code" or "python" is refused as "a protected system process", which is not true, BlockedAppsViewModel.cs:646-648 (code-confirmed). Shared hosts such as wwahost can be added by name (reader-only). |
| Store and packaged apps | solid | Manifest parsing is pure and tested; frames are closed without touching ApplicationFrameHost. | The Win32 side can only be proved on the VM bench (reader-only). |
| Soft full-screen notice | rough | Seen working; good guard against accidental answers. | "Allow 5 minutes" never expires while the app stays in front, SoftOverlayPolicy.cs:101-107 (code-confirmed; pinned as intended by a tier 1 test). "Close X" can do nothing and gives no feedback, MainViewModel.cs:915 (reader-only). Focused window only; will not show over an exclusive full-screen game (reader-only). Back to work brings Basalt forward, not the user's work (reader-only). |
| Firm warn-then-close | rough | Seen working. | The warning depends on a Windows notification, so Do Not Disturb hides it and the app vanishes 10 s later (reader-only). Fixed 10 s grace (reader-only). |
| Sealed blocklist lock | solid | Every edit is refused in the view model with a reason; tier 5 tests. | A refused toggle is not reverted, BlockedAppsViewModel.cs:695 (reader-only; not reachable by hand). |
| Website notice on browser titles | rough | Honestly labelled "notice only"; the matching is approximate. | x.com is accepted but never matches, because names under 3 letters match by host only, WebsiteTitleMatch.cs:121-122 (code-confirmed). mail.google.com reduces to "google" and fires on every Google page, :88-96 (code-confirmed). apple.com or medium.com fire on any title with that word, :123-126 (code-confirmed). The largest gap against Cold Turkey, Freedom and FocusMe, which block sites (reader-only). |
| App picker | rough | Seen working once scanned; jargon and false negatives. | Says "No app called X found" while the first scan is still running, BlockedAppsViewModel.cs:482-483 (code-confirmed). Add by name saves any text, such as "Google Chrome", that can never match a process, :644-669 (code-confirmed). Suggestions are hidden unless the scan finds their exe, so a closed Discord may not appear, AppPicker.cs:233 (reader-only). Steam and Epic games are not found, AppCatalog.cs:171 (reader-only). No Browse button; "process name" wording (reader-only). |
| Blocklist profiles | rough | Create, rename, duplicate, delete and switch work and are tested. | Edit on another list silently makes it the list sprints use, BlockedAppsViewModel.cs:121-129 (code-confirmed). The Name box is empty beside Rename, Duplicate and Delete, and the editor opens scrolled with its card header clipped (seen running). New and Duplicate do the same thing (reader-only). |
| Editing during a sprint | rough | Edits apply on the next sweep. | At Firm the block is one click from off, with no friction and no record (reader-only). |
| What-was-stopped reporting | rough | Per-app counts on the summary card. | "closed" is recorded at the warning, so an app that survived still reads "closed once", AppBlockerService.cs:504, 654 (code-confirmed). Soft counts tray presence as one nudge and never more (reader-only). |

### Plans (templates, schedules, sleep)

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| Plans page shell | solid | One scrolling page; editors are brought into view. | The template editor opens at the bottom of the Templates card, far from New template, and the Schedules card stretches beside it with empty space (seen running). Three inline editors can be open at once (reader-only). |
| Study templates | rough | Seen working end to end, with a confirm on delete. | The editor offers "Active profile" where the product's word is blocklist, ScheduleViewModel.cs:410 (seen running). Break minutes are validated for a single sprint, :442 (reader-only). Error text survives Cancel, :45 (reader-only). Restore built-ins is hidden in a one-item menu (reader-only). |
| Scheduled sprints: create, edit, delete | rough | Seen working; the editor is bare. | Delete is instant, with no confirm, undo or toast, ScheduleViewModel.cs:327-331 (code-confirmed). Times are 24-hour only, typed into a free-text box (seen running). Save is disabled with no reason given (reader-only). "Next:" ignores Skip today, :202 (reader-only). |
| Schedule engine | rough | DST, gaps and missed starts are handled and tested. | A start that meets a running sprint, a break or the open-apps question is dropped with only a log line, MainViewModel.cs:702-708 (code-confirmed). Nothing says schedules need Basalt running (reader-only). |
| Nightly sleep window | rough | Seen working; the midnight wrap is enforced correctly. | The status line reports typed, unsaved times, SleepBlockingViewModel.cs:155-161 (code-confirmed). Done neither saves nor reverts, ScheduleViewModel.cs:49-54 (code-confirmed). One click turns it off mid-window; every night only; cannot pick a blocklist (reader-only). Four names for one feature (reader-only). |

### History and your data

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| History summary | solid | Correct and honestly labelled. | Only ever the current week (reader-only). The momentum number and its weekly change come from two sources, HistoryViewModel.cs:299 (reader-only). |
| Statistics correctness | solid | Monday weeks, start-day attribution, DST-safe; pinned in tiers 1 and 5. | None found. |
| 30-day heatmap | rough | Accurate; reads badly. | 30 cells in 7 columns leave a ragged fifth row and headings that shift daily, HistoryView.xaml:164 (reader-only). The legend has no minutes (reader-only). |
| Sprint list and journal read-back | rough | Seen working; will not scale. | Every session is rebuilt into an unvirtualised list on each visit and sessions are never trimmed, HistoryViewModel.cs:318 (reader-only; cost not measured). No grouping, search, filter, edit or single delete (reader-only). Times are 24-hour here and 12-hour on Today (seen running). |
| Journal export (CSV, Markdown) | rough | Seen working; careful encoding and escaping. | The default date range is frozen at app start, SettingsViewModel.cs:712-719 (reader-only). History's export button lands at the top of Settings (reader-only). |
| Export everything, Delete everything | rough | Export leaves the key out; delete is incomplete. | Delete leaves settings.json.corrupt-* copies (six were on the test VM) and the Start-with-Windows registry value, DataPrivacyService.cs:78-110, SettingsService.cs:183-191 (code-confirmed). The dialog promises a freed seat that an offline delete does not free, LicenseService.cs:351-368 (code-confirmed). It is blocked only by a running sprint, not a break or the sleep window, SettingsViewModel.cs:41 (code-confirmed). The file is named flowshield-data, :986 (reader-only). No import (reader-only). |

### Trial, licence and buying in the app

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| Activation by key or email (client) | rough | A 72 s retry ladder; a network failure is never treated as a verdict. | The error shows the raw server URL and "check it's running", LicenseService.cs:204 (code-confirmed). The startup refresh silently removes a paid licence on any definitive non-Pro answer, :322 (reader-only). No cancel (reader-only). |
| Licence card in Settings | broken | The device-cap rescue cannot work and Deactivate misreports. | Capped on a new PC: the card says "Release one to activate here", but the list needs a stored key, saved only on success, and the devices panel is hidden unless already licensed, SettingsViewModel.cs:222-230, LicenseService.cs:422-425, SettingsView.xaml:133 (code-confirmed). Deactivate always toasts "Its seat is free", with no confirm and no busy state for up to 35 s, SettingsViewModel.cs:244-252 (code-confirmed). An empty Activate reads as a network failure, LicenseService.cs:128 (reader-only). |
| 3-device cap, list and release (client) | rough | Works on an activated PC with the server awake. | List and release have no cold-start retry: 35 s, then an error, LicenseService.cs:430 (reader-only). |
| Deactivate on this PC | rough | Clears the licence locally. | One un-retried release call; on failure the key is wiped anyway and the seat leaks, LicenseService.cs:351-368 (code-confirmed). After an email-only activation there is no key, so the release is skipped, :220, :351 (code-confirmed). |
| 7-day trial | rough | A registry copy stops reinstall resets. | A wrong clock at first launch locks out a new user for good, AppSettings.cs:877 (reader-only). A clock set back inside the window extends the trial (reader-only). |
| Trial-ended lock screen and buying | broken | The screen was seen rendering; the ways out of it are weak. | Buy opens a website address stored in settings.json, whose default is the site that is offline on purpose, MainViewModel.cs:974, AppSettings.cs:737 (code-confirmed). A key field only, no email, and a static "Checking…" for up to 72 s, MainWindow.xaml:249-274 (code-confirmed). The device-cap message appears with no list (code-confirmed). It says $4.99, MainViewModel.cs:502 (seen running). Export, the log and the terms are unreachable while locked (reader-only). |
| Device identity | rough | A salted hash. | The hash includes the machine and user name, so renaming either uses another seat, DeviceIdentity.cs:68-69 (code-confirmed). |
| flowshield:// deep links | solid | Strict parsing; a link can only pre-fill a key for one confirming click. | The browser prompt may say FlowShield (reader-only). |
| Activation link prompt | rough | Works. | The result lands on Settings after a silent wait; it still has the capital eyebrow and plain card, MainWindow.xaml:488-491 (reader-only). |

### Settings, first run and lifecycle

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| Settings persistence | broken | Any load error resets everything, with no backup and no notice. | One catch-all quarantines the file and returns defaults, so a bad field, a newer-format file, a DPAPI failure or a read error each lose the licence, history and blocklists, SettingsService.cs:105-131 (code-confirmed). No backup is kept and the temp file is not flushed, :173-175 (code-confirmed). Startup saves the defaults straight back, so a failed quarantine overwrites the original, App.xaml.cs:181, SettingsService.cs:194-205 (code-confirmed; trigger not reproduced). Six .corrupt-* files sat on the test VM (seen running; cause not established). |
| In-app updates | rough | Deferral during sprints is right. | The feed is a constant pointing at a public GitHub repo that is due to go private, UpdateService.cs:21, 45 (code-confirmed). A failed check waits 24 h, UpdateCoordinator.cs:57 (code-confirmed). No progress (reader-only). |
| Start with Windows | rough | Works. | The registry value survives Delete everything and a settings reset while the toggle reads off (code-confirmed for Delete everything). A registry failure is swallowed, StartupEntry.cs:41 (reader-only). |
| Single instance | solid | Mutex plus argument hand-over before settings load. | Silent exit if the running copy is hung (reader-only). |
| Terms acceptance gate | solid | Seen working; versioned and recorded. | Says "block list", LegalTerms.cs:26 (seen running). Its links use the stored website address, LegalTerms.cs:48 (code-confirmed). No Quit button; old card and capital eyebrow (reader-only). |
| Three-step first run | rough | Seen working. | Skip setup holds keyboard focus at step 1, so Enter skips setup, MainWindow.xaml:298, MainWindow.xaml.cs:140-150 (seen running). Re-running it resets a custom length to 25, FirstRunViewModel.cs:165 (code-confirmed). Every found app is pre-ticked with Firm as the default, and zero apps gives no warning (reader-only). It can finish before app discovery returns, :180 (reader-only). |
| Settings > Focus | rough | All wired and validated. | Hard kill mode is the riskiest switch with the least explanation (reader-only). The goal target resets when the kind changes (reader-only). |
| Settings > App | solid | Toggles and the live theme switch are saved. | "Minimise" beside "License"; fixed hotkey (reader-only). |
| Settings > Notifications | solid | A master switch plus nine per-kind switches. | A flat list with no test notification (reader-only). |
| Settings > About | rough | Version, check, restart. | No last-checked time or progress; the settings path is shown twice (reader-only). |

### Shell, design system, accessibility

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| Window chrome, rail, page switching | rough | Renders in both themes at both sizes. | Restore from the tray un-maximises, MainWindow.xaml.cs:843 (reader-only). Size and position are never remembered, MainWindow.xaml:8 (reader-only). No per-monitor DPI manifest (code-confirmed: none in FlowShield.csproj). Overlays leave the rail live (reader-only). |
| Tray icon | rough | Quit and End go through the real gates. | The icon never hides after a sprint, MainWindow.xaml.cs:623 (reader-only). A stock light WinForms menu; single click does nothing; a "Still guarding" balloon on every close, :881 (reader-only). |
| Notifications | rough | The policy is solid and tested. | Windows shows the sender as FlowShield: the assembly name is FlowShield and no title is set, FlowShield.csproj:10 (seen running). Legacy balloons with no action buttons; only the latest is clickable (reader-only). |
| Text fields (the Field style) | broken | Every field is wrong and one is unusable. | Padding is applied twice, so fields are about 16 px too tall and the placeholder sits higher than typed text; at height 40 the custom-minutes box leaves a sliver, Theme.xaml:779, 789, 801, SetupPanel.xaml:119 (seen running). |
| Global hotkey | rough | Works once the window has been shown. | Not registered after a tray launch until the window is first opened, MainWindow.xaml.cs:285-286, 855-871 (code-confirmed, not run). Not rebindable; a conflict turns it off (reader-only). |
| Jump list, taskbar progress, title | solid | Rebuilt on template change; tested. | None found. |
| Light and dark themes | solid | Seen in both; the token swap is careful and tested. | Dialog windows keep a light title bar in dark mode (reader-only). |
| High contrast | stub | Only the window background changes. | Cards, text, gradients and shadows stay token-coloured, against the binding design rule, WindowBackdrop.cs:173-175 (code-confirmed). |
| Mica with fallback | solid | Supported DWM path with a solid fallback. | Acrylic for dropdowns and flyouts is not built; stale comments (reader-only). |
| Motion and reduced motion | rough | Durations collapse when animations are off. | Read once per template, so a live change needs a restart, Theme.xaml:820 (reader-only). |
| Accessibility | rough | Names and tab scopes are good. | The focus ring shows after mouse clicks and is doubled on keyboard focus, Theme.xaml:418 (reader-only). The ring is about 2:1 contrast, Tokens.xaml:22 (reader-only). No live regions, so toasts are silent to screen readers (reader-only). |
| Error handling and error dialog | broken | The help route is dead. | Get help opens the offline GitHub Pages support page and ignores the stored website address, FriendlyErrorDialog.xaml.cs:13-14 (code-confirmed). After a tray-only launch the dialog sets its owner to a window that was never shown, which WPF refuses, so the handler likely throws, :22, App.xaml.cs:246 (code-confirmed mechanism, not run). Copy details has no stack trace, :21 (code-confirmed). |
| Confirm dialog | rough | Works with Esc and Cancel. | A separate OS window with a light caption bar, unlike every in-window question (reader-only). |
| Logging and diagnostics | rough | Never throws. | No stack traces, Log.cs:32-33 (code-confirmed). The file name is fixed at first write and files are never pruned, Log.cs:15, 25 (code-confirmed). One button opens the raw file; no support route (reader-only). |
| Startup time and idle cost | rough | Not measured. | A drop shadow on every card is re-rasterised each tick; all pages are built at start; several idle timers (reader-only). |
| UI consistency | rough | No hard-coded colours; the rest drifts. | 12-hour times on Today, 24-hour on Plans and History, TodayCopy.cs:17, HistoryViewModel.cs:36 (seen running). 61 literal font sizes, 69 off-scale spacings, 12 button height overrides, 5 pasted copies of one segment template, unstyled tooltip and menu (reader-only). |

### Licence server

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| Licence key format | solid | 75 bits, checksum, tested. | The FS prefix is a rename leftover; leave it (reader-only). |
| Checkout (POST /create-checkout) | rough | Happy path tested. | The success URL is built from WEBSITE_URL, which the blueprint sets to the offline GitHub Pages site, render.yaml:26-27, Server/server.js:528 (code-confirmed; launch gate, see note below). No rate limiter on this route, Server/server.js:509 (reader-only). |
| Issuance and GET /get-license | rough | Works. | The email send is awaited before the key is shown, Server/server.js:606 (reader-only). |
| Stripe webhook | broken | A failed event is lost. | The event id is claimed before the handler runs; on an error the server answers 500 and Stripe's retry is discarded as a duplicate, Server/server.js:992-995, 1054-1057, Server/db.js:250-255 (code-confirmed). Chargebacks are ignored, :1051 (reader-only). |
| Licence email and resend | rough | Template, once-only send and cooldown are tested. | No mail provider is configured, DEPLOY.md:32, 139 (code-confirmed; launch gate). The email says "the only copy we send" though resend exists, Server/email.js:81 (reader-only). Sender name is FlowShield (reader-only). |
| Activation (POST /validate) | broken | Email activation is unsafe in both directions. | An email address alone returns a valid licence and takes one of the buyer's seats, Server/server.js:678-679 (code-confirmed; already listed in SELLING.md as a known weakness). An email-only caller gets a seat but no key, so the app can never release it, Server/server.js:726-729, 748-749 (code-confirmed). Seats live only in a database wiped on each deploy (reader-only). |
| Device cap and release (POST /devices) | rough | Tested. | No web page for seat management (reader-only). |
| Refunds | rough | Full refunds revoke. | Chargebacks do not (reader-only). |
| Rate limiting | rough | 30 a minute per IP per route. | Held in memory, so it resets on every wake; /health reports licence counts publicly, Server/server.js:479 (reader-only). |
| Rebuild from Stripe after a wipe | rough | Tested in the Stripe tier. | Email lookup turns case-sensitive after a wipe (reader-only). |
| Cold start | rough | A hosting choice. | About 50 s on the first Buy click and the first activation (reader-only). |
| Deployment docs and config | rough | Internal. | DEPLOY.md contradicts render.yaml on the disk, auto-deploy and the number of secrets (reader-only). |

### Site, checkout and release

| Feature | Rating | Why | Obvious bugs and UX problems |
| --- | --- | --- | --- |
| Checkout on the site | rough | Works with the server awake. | No timeout or fallback: "Opening secure checkout…" for up to 50 s while the Payment Link sits unused, Website/checkout.js:143-147 (reader-only). |
| Success page | rough | Polls and shows the key. | "This page expects a session_id in the URL" is shown to customers, Website/checkout.js:244 (reader-only). Activate sits above Download (reader-only). No contact to fall back on: supportEmail is empty, Website/config.js:28 (code-confirmed). |
| Lost-key form | broken | Says the key is on its way when it is not. | A 503 (no mail provider) and a 429 both fall into the branch that promises the email, Website/checkout.js:492-499 (code-confirmed). |
| Support page | stub | No way to reach support. | The contact is the literal "[support email]", Website/support.html:82 (code-confirmed; OWNER item). |
| Legal page | rough | Clear structure; body not audited. | Operator, address and support email are placeholders, Website/legal.html:309-311 (code-confirmed; OWNER item). |
| Sales page | rough | Honest copy. | $4.99 in eight places, Website/index.html (code-confirmed). Screenshots and video predate the redesign under "This is the app, not a mock-up" (reader-only). The FAQ says websites are not handled while the changelog describes the notice (reader-only). Nothing says who makes it (reader-only). |
| Download and SmartScreen explanation | rough | Honest, and said three times. | No ARM download link; the file is FlowShield-win-Setup.exe from an unknown publisher (reader-only). |
| Changelog | rough | Maintained by hand. | A customer-facing "Unreleased" block; nothing dated for eight weeks (reader-only). |
| Release build and installer | rough | Builds x64 and ARM64. | Publishing has no checks for branch, clean tree, tests or version, and creates a full release at once, tools/build_release.ps1:126-137 (reader-only). Unsigned (reader-only). |

## Broken or misleading today (ranked, with the scenario and file:line for each)

Most damaging first. Items 1 to 20 are code-confirmed or seen running. Items marked *launch gate* cannot hurt a customer during the internal beta but will on the first day of selling.

1. **A settings load error resets the whole app, with no backup and no notice.** Any exception while reading settings.json (a bad field, a file from a newer build, a Windows profile change, a read error) moves the file aside and starts fresh. The customer loses the licence key, all history, blocklists, templates and schedules, and sees the terms gate and first run again with no explanation. Nothing reads the quarantined file back. `Services/SettingsService.cs:105-131`, `:173-175`, `App.xaml.cs:181` (code-confirmed; six quarantined files were on the test VM).
2. **A buyer capped at 3 devices cannot free a seat from the PC that needs it.** New PC, licence already on 3 devices, press Activate: "Release one to activate here." The device list needs a stored key, which is saved only after a successful activation, and the list panel is hidden unless already licensed. The lock screen shows the same sentence with nothing under it. `ViewModels/SettingsViewModel.cs:222-230`, `Services/LicenseService.cs:422-425`, `Views/SettingsView.xaml:133`, `MainWindow.xaml:271` (code-confirmed).
3. **Seats leak three ways, and Basalt says they did not.** Deactivate while offline or while the server is asleep (its normal state): the release fails, the key is wiped, and the toast says "Its seat is free for another device." Activate by email only: a seat is taken but no key is stored, so it can never be released. Rename the PC or Windows account: a new seat is used. Three leaks reach the cap in item 2. `ViewModels/SettingsViewModel.cs:244-252`, `Services/LicenseService.cs:220`, `:351-368`, `Server/server.js:726-729`, `:748-749`, `Services/DeviceIdentity.cs:68-69` (code-confirmed).
4. **A blocked app run as administrator stays open while Basalt reports it closed.** Firm or Sealed sprint, blocked app started elevated: the kill fails, the failure is only logged, and "closed by the shield" is toasted about every 12 s. The summary card then lists it as closed. `Services/AppBlockerService.cs:511-514`, `:626-641`, `:654` (code-confirmed; not run with an elevated app).
5. **An email address alone is a working licence.** Anyone who knows a buyer's address can activate with it and take one of that buyer's three seats. `Server/server.js:678-679` (code-confirmed; a known weakness in SELLING.md, more costly at $14.99).
6. **A failed Stripe webhook is never retried.** If the handler throws once, the event is already marked seen, so Stripe's retry is thrown away. A buyer who closed the tab early gets no licence row and no email. `Server/server.js:992-995`, `:1054-1057`, `Server/db.js:250-255` (code-confirmed).
7. **The purchase path does not close** (*launch gate*). After paying, the buyer is returned to the offline GitHub Pages site; no mail provider is configured; and there is no support address anywhere. Any one of the three leaves a paying customer with nothing. `render.yaml:26-27`, `Server/server.js:528`, `DEPLOY.md:32`, `Website/config.js:28`, `Website/support.html:82`, `Website/legal.html:309-311` (code-confirmed). The readers rated the first two as live high-severity bugs; they are downgraded here to launch gates because Stripe is in test mode and the site is offline on purpose.
8. **The lost-key form promises an email the server refused to send.** With no mail provider the server answers 503, and the page says "the license key is on its way." `Website/checkout.js:492-499` (code-confirmed).
9. **Addresses are frozen into installed copies** (*launch gate*). The licence server and website addresses are saved into settings.json on first run, the update feed is a constant, and the error dialog's support link is a constant. When the hosts move at go-live, every copy that ran before then keeps the old addresses for activation, Buy, Terms, updates and help. `Models/AppSettings.cs:735-737`, `Services/UpdateService.cs:21`, `Views/FriendlyErrorDialog.xaml.cs:13-14` (code-confirmed).
10. **The day streak does not break on a missed day.** Streak 5; on Tuesday Basalt starts with Windows but no sprint is done; on Wednesday the streak is still 5 and becomes 6 with the next sprint. Tuesday is never judged. `Models/DailyGoal.cs:185-233` (code-confirmed, not run).
11. **Every text field is taller than designed and one cannot be read.** The placeholder sits higher than typed text in the licence key, email, search, blocklist name, add by name and website fields. The custom sprint length box shows a sliver of what you type. `Styles/Theme.xaml:779`, `:789`, `:801`, `Views/SetupPanel.xaml:119` (seen running).
12. **Every price in the app and on the site says $4.99.** Five strings in the app and eight on the sales page, with no shared constant; the amount charged comes from Stripe, so page and charge can disagree. `MainWindow.xaml:75`, `Views/SettingsView.xaml:86`, `ViewModels/MainViewModel.cs:502`, `:665`, `Views/SleepBlockingView.xaml:23`, `Website/index.html` (seen running; wrong only if $14.99 ships).
13. **A cycle's "next sprint starts by itself" fails quietly.** Open a blocked app in the break: the next sprint does not start, though "Back to it, sprint 2 of 3" was notified. Close the lid in a break: the next sprint starts by itself on wake, whenever that is. `ViewModels/TodayViewModel.cs:895`, `:899-906`, `:1786-1799` (code-confirmed, not run).
14. **Pressing Start with a blocked app open leaves no way back.** The only buttons are "Close them now" and "Start anyway"; both start the sprint. `ViewModels/TodayViewModel.cs:1732-1750`, `Views/TodayView.xaml:404-411` (code-confirmed).
15. **Changing the PC clock beats every shield.** Set it back and a Sealed sprint offers a free Cancel. Set it forward past halfway and the sprint completes with full credit. `ViewModels/TodayViewModel.cs:168`, `:2103-2126`, `Models/EndSprintPolicy.cs:73-75`, `Models/AppSettings.cs:245-256` (code-confirmed, not run).
16. **Scheduled sprints fail silently, and a schedule is deleted in one click.** A start that meets a running sprint or a break is dropped with a log line only. Delete schedule has no confirm, undo or toast, where templates and blocklists confirm. `ViewModels/MainViewModel.cs:702-708`, `ViewModels/ScheduleViewModel.cs:327-331` (code-confirmed).
17. **"Allow 5 minutes" has no limit while the app stays in front.** Press Allow on Discord and keep using it for 40 minutes: no notice returns. `Models/SoftOverlayPolicy.cs:101-107` (code-confirmed; intended, but the label promises a limit).
18. **The website notice misses and over-fires.** x.com never matches. mail.google.com fires on all of Google. `Models/WebsiteTitleMatch.cs:88-96`, `:121-126` (code-confirmed).
19. **Editing another blocklist changes which list sprints use.** "School" is in use; press Edit on "Weekend"; the next sprint enforces "Weekend", with no message. `ViewModels/BlockedAppsViewModel.cs:121-129` (code-confirmed).
20. **Windows presents Basalt as FlowShield.** The notification sender, the exe in Task Manager, the data folder, the export file name and the installer all carry the old name. `FlowShield.csproj:10` (seen running for notifications).
21. **The trial-ended screen offers a key field only.** No email route, a static "Checking…" for up to 72 s, and no way to export data, open the log or read the terms. `MainWindow.xaml:249-274` (code-confirmed).
22. **The tray-only state breaks two shell features.** After Start with Windows, the global hotkey does nothing until the window is first opened, and an unhandled error likely crashes the app instead of showing the error dialog. `MainWindow.xaml.cs:285-286`, `:855-871`, `Views/FriendlyErrorDialog.xaml.cs:22` (code-confirmed mechanism, not run; the crash was rated high by the reader and is downgraded to medium until one VM check).
23. **The sleep editor shows what you typed, not what is saved.** Type 07:00 without saving and the status reads "the shield is up until 07:00" while enforcement still ends at 06:00. Done closes the editor without saving or reverting. `ViewModels/SleepBlockingViewModel.cs:155-161`, `ViewModels/ScheduleViewModel.cs:49-54` (code-confirmed).
24. **First run can be skipped by pressing Enter.** Skip setup holds keyboard focus at step 1. `MainWindow.xaml:298`, `MainWindow.xaml.cs:140-150` (seen running).
25. **Delete everything does not delete everything.** Quarantined settings copies, which hold the sessions, journal and licence key, stay on disk, and so does the Start-with-Windows entry. `Services/DataPrivacyService.cs:78-110` (code-confirmed). This is a privacy promise the build does not keep; it touches `LEGAL_CHECKLIST.md`.
26. **The picker says an app does not exist while it is still looking, and Add by name accepts anything.** `ViewModels/BlockedAppsViewModel.cs:482-483`, `:644-669` (code-confirmed).
27. **High contrast is not implemented** beyond the window background. `Services/WindowBackdrop.cs:173-175` (code-confirmed).
28. **Support has nothing to work with.** Errors are logged without stack traces, and "Get help" in the error dialog opens the offline site. `Services/Log.cs:32-33`, `Views/FriendlyErrorDialog.xaml.cs:13-14` (code-confirmed).

## Rough edges that cost polish (grouped: consistency, copy, layout, feedback, performance)

**Consistency**

- Times are 12-hour on Today ("ends 10:10 AM") and 24-hour on Plans, History and Settings ("18:00", "Tue 17 Nov, 18:05"); Plans also requires 24-hour entry (seen running).
- The three inline editors on Plans behave three ways: schedule delete has no confirm, template delete does, and the sleep editor has "Save window" and "Done" with no cancel (reader-only, two parts code-confirmed).
- Two dialog systems (OS windows for confirm and error, in-window overlays for everything else) and four different cards for the four overlays (reader-only).
- Two segmented controls for the same kind of choice, 36 px buttons beside 40 px ones, and 13 px text in fields beside 14 px in buttons and dropdowns; Plans is where the November redesign is least finished (reader-only).
- Three Buy buttons with three wordings; the price typed out five times (seen running).
- "Minimise" beside "License"; goal errors in rose, break errors in amber (reader-only).

**Copy**

- One thing, several names: "block list" on the terms gate against "blocklist" elsewhere; "Active profile" in the template editor; "on the shield" in a toast; "Sleep blocking", "sleep window", "nightly shield" and "Scheduled blocking" for one feature (first two seen running).
- Statements that are not true as written: "protected system process" for code and python; "One click starts the sprint."; "Allow 5 minutes"; "Still guarding" when nothing is guarded; "Its seat is free for another device."; "keep this email, it is the only copy we send".
- Developer wording shown to customers: the server URL and "check it's running" in an activation error; "This page expects a session_id"; "Type its process name under Add by name"; "Use HH:mm".
- Leftovers from earlier product shapes: "That subscription is" in a fallback message; "Your free trial ends tomorrow" shown in the final hours.
- "Sealed" promises more than a 30-second wait and a phrase printed in the same panel deliver.

**Layout**

- Text fields too tall with misaligned placeholders; the custom-minutes box unreadable (seen running).
- The blocklist editor opens scrolled with its header clipped and an empty Name box (seen running).
- The template editor opens at the bottom of its card, far from New template; the Schedules card stretches with empty space (seen running).
- The 30-day heatmap has a ragged fifth row and weekday headings that move every day (reader-only).
- The setup panel has no Start button; sprint setup is split between the card, the panel and Settings (reader-only).
- Every page spends 80 px on a title that repeats the selected tab; the compact rail hides the trial badge and Buy (reader-only).
- The window forgets its size, position and maximised state (reader-only).

**Feedback**

- Most feedback is a toast inside Basalt's own window, which is hidden during a sprint and silent to screen readers (reader-only).
- Silent failures: a dropped scheduled start, a settings reset, a template card clicked while locked, "Close X" on the Soft notice, a failed Start-with-Windows registration (first one code-confirmed).
- Waiting with no progress: up to 72 s of static text on activation, 35 s of nothing on Deactivate, no scanning state in the picker, no download progress on updates (Deactivate code-confirmed).
- Buttons disabled with no reason: Save on a new schedule, Save with no templates (reader-only).
- Notifications are legacy balloons with no Start now or Skip buttons, so every notice means "click, then find the card" (reader-only).

**Performance** (read from code, none of it measured)

- History rebuilds one row per stored sprint on every visit, without virtualisation; sprints are never trimmed.
- The whole settings file, journal included, is re-serialised and encrypted on every save.
- Each card carries a drop shadow that is re-rendered on every countdown tick.
- All four pages are built before Today first paints.
- Several timers (15 s, 15 s, 60 s) keep the process from going fully idle.
- Logs are never pruned, and Soft adds a line every 2 s per running blocked app.
- Every update is the full self-contained package; no delta packages are built.
- What a customer feels is latency, not load: up to 2 s before a blocked app is noticed.

## Redesign leftovers and dead code

The November redesign restyled controls and merged pages, and left the old structure underneath. None of this is visible as a bug; it is what makes the next change slower. All reader-only unless tagged.

- **Plans is three old pages stacked.** `BlockedAppsView`, `ScheduleView` and `SleepBlockingView` are nested whole; class names, comments and AutomationIds still say "Schedule page", "Blocked Apps" and "SleepBlocking"; the old page names are still accepted as navigation aliases (MainViewModel.cs:79-80).
- **Unbound view-model members.** Today: `SummaryIntentionText`, `PrimaryActionLabel`, `NotRunning`, `ShieldLevels`, `ProfileSwitcherVisible`, `GetProCommand`, `BlocksToday`, `SessionsToday`, `FocusMinutesToday`. Blocklists: `LimitText`, `SuggestedProfileNames`, `SelectedApp`. Sleep: `WindowText`, `WindowSweepFraction`, `WindowStartAngle`, `SweepFraction()` (still computed on every refresh, SleepBlockingViewModel.cs:149-153, code-confirmed). History: `ExplainerToggleText`, `ToggleExplainerCommand`. Settings: `IsTrial`, `TrialDaysLeft`, `UpdatesSupported`. Shell: `CurrentPageSubtitle` returns "" on every arm.
- **Unused styles and assets.** `SegmentShield`, `PickerItem`, four converters, icons `IconBlocked` and `IconSleep`, `Motion.Hover` and `Motion.Page`, `FlowShield.Running.ico` (fallback only), about a dozen generated brushes.
- **Duplicated templates.** Five pasted copies of one segmented-chip template, about 400 lines (Theme.xaml:961-1370).
- **Half-migrated overlays.** First run and the lock screen moved to the raised card and sentence case; the terms gate and the activation prompt still use the plain card and a capital eyebrow (MainWindow.xaml:488-491, 520-523). The toast still uses pre-redesign tokens (MainWindow.xaml:568-578).
- **Unreachable UI.** The trial-ended card inside the sleep editor (SleepBlockingView.xaml:13-28) sits behind the lock screen; it is one of the five $4.99 strings.
- **Stale comments that will mislead.** "500 asks Stripe to retry; the event id guard makes that safe" (Server/server.js:1056, code-confirmed: the opposite is true); "no hardware id or user name is sent" (Server/server.js:629); "Acrylic is not built yet" (Theme.xaml:302); two or three adaptive columns in Settings where every group is one column (SettingsView.xaml:45-49).
- **Names from earlier product shapes.** `IsPro`, `GetProCommand`, `OpenUpgradePage`, AutomationIds `GetProButton` and `ActivateProButton` in a product with no tiers; the dead Payment Link branch in Website/checkout.js; `.glass` on the success page.
- **Site media older than the app.** Screenshots and video were last captured in September, before the redesign.

## What is already strong (protect it)

- **Pure, tested rules.** End-of-sprint policy, cycle state, daily goal, schedule planner and matcher, statistics, Soft notice policy, website title match and Store manifest parsing are UI-free classes with strong tier 1 coverage. 1892 fast tests pass in 68 s.
- **The critical-process list** is checked on every path that can close or name a process and cannot be edited by the user.
- **Graceful close:** ask, 10 seconds, then close, counted once per app, with a guard so a break or a finished sprint never closes anything.
- **Restart, crash and sleep handling for sprints:** saved before enforcement starts, a capped heartbeat, "interrupted" as an honest third outcome, and a Sealed sprint that resumes on its own blocklist.
- **The schedule engine:** one start per local date, so daylight saving can neither skip nor double a sprint; missed starts are offered, never auto-started.
- **Honest copy as policy, enforced by tests.** Soft says it only nudges; websites are labelled "notice only"; the site explains SmartScreen before the click and says what Basalt does not do.
- **A network failure is never a licence verdict.** A sleeping or unreachable server cannot downgrade a paid install.
- **Shield-safe lifecycle.** Updates, restart, quit, the lock screen and the trial notice all wait for a running sprint; no tray, hotkey or Jump List entry bypasses Firm or Sealed.
- **Deep links** can only pre-fill a strictly shaped key for one confirming click.
- **The summary card names which apps were stopped and how often,** which Windows Focus Sessions and Freedom do not show.
- **Design tokens.** No hard-coded colour in any view; the live dark and light swap is careful and tested.
- **Export hygiene.** Excel-safe CSV, formula defusing, Markdown escaping, licence key left out.
- **The server treats its database as a cache of Stripe,** with keys stamped into payment records and rows rebuilt on demand.

## Out of scope (Android, Mac) and what was not checked

**Out of scope.** The Android app (`AndroidApp/`) and the Mac app (`AppleApps/`) were not audited. Neither is offered to customers. Nothing here should be read as a statement about them.

**Not checked, and worth one pass each on the VM bench:**

- A blocked app started as administrator (item 4), a renamed exe, a launcher-started game, a Store app frame.
- A tray-only launch: press the hotkey, then force an exception (item 22).
- A damaged, truncated, newer-format or foreign-user settings.json, and where the six quarantined files on the VM came from (item 1).
- Sleep and clock changes during a sprint, a break and a cycle (items 13 and 15).
- A missed day with Basalt running at sign-in (item 10).
- Whether Discord's suggestion appears when Discord is installed but closed.
- A second monitor at a different scale; an exclusive full-screen game under the Soft notice.
- A screen reader, Windows text scaling and a high-contrast theme.
- History with 1,500 or more sprints; idle CPU and GPU during a sprint; cold start time.
- Any real payment, email delivery or webhook failure; the values actually set in the Render dashboard, which may differ from `render.yaml`.
- The body text of the legal page; the Windows on ARM build on real hardware.
- The 223 deselected UI and Stripe tests.

**Corrections to the reader audits made here.** The reader's `render.yaml` line numbers were off by a few lines; the right ones are used above. Two server findings rated high as live bugs are treated as launch gates (item 7). The tray-launch crash is downgraded to medium until it is run (item 22). The streak bug was rated medium by its reader and is ranked higher here because the streak is a headline number on Today. Three pairs of reader features were merged: the licence card's view and view model; logging and diagnostics; and the Settings data card with journal export and delete.
