# Audit: Plans page and History

## Scope

Read-only audit of branch `overhaul/competitive-pass`, Windows app only. Files read once each:
`DesktopApp/Views/{PlansView,ScheduleView,SleepBlockingView,HistoryView}.xaml(.cs)`,
`DesktopApp/ViewModels/{ScheduleViewModel,SleepBlockingViewModel,HistoryViewModel}.cs`,
`DesktopApp/Services/{ScheduleService,JournalExportService,DataPrivacyService}.cs`,
`DesktopApp/Models/{SchedulePlanner,ScheduleMatcher,ScheduleText,SprintSchedule,StudyTemplate,HistoryStats,JournalExport,MomentumTrend}.cs`,
plus the callers needed to judge a feature (`MainViewModel.OnScheduleAction`, `AppBlockerService.IsWithinSleepWindow`).
Nothing was run (Linux); every finding is from reading the code. Tests were grepped, not read.

## Features

### Plans page shell (one page: Blocklists, Schedules, Templates) — solid
- What it does: one scrolling page hosting `BlockedAppsView` and `ScheduleView` (`Views/PlansView.xaml:14-19`); deep links from Today scroll a section to the top (`PlansView.xaml.cs:35-48`); an opened editor is brought into view (`PlansView.xaml.cs:50-55`). Entering the page refreshes all three sections (`ViewModels/MainViewModel.cs:421-425`).
- Bugs: none found.
- UX problems:
  - Three inline editors (sleep, schedule, template) can all be open at once, each with its own Save; nothing shows which one is unsaved. Pressing Edit on a second schedule row silently discards the first one's unsaved changes (`ScheduleViewModel.cs:254-279`).
  - "No Primary button anywhere on Plans" (`ScheduleView.xaml:12`): Save, Cancel, Edit, Start and Add are all ghost/quiet buttons, so the page has no visual next step for a new user.
  - Old page names survive only as navigation aliases (`MainViewModel.cs:80` maps "SleepBlocking"/"Schedule" to Plans). Class names `ScheduleView`/`ScheduleViewModel` and their doc comments still say "the Schedule page".
- Tests: see the per-feature lines below.

### Study templates (built-in, custom, edit, delete, restore, Start) — rough
- What it does: three built-ins seeded (`Models/StudyTemplate.cs:59-76`); rows with Start and Edit (`ScheduleView.xaml:228-290`); inline editor for name, minutes, shield, sprints in a row, break and blocklist (`ScheduleView.xaml:293-391`, `ScheduleViewModel.cs:396-470`); Delete inside the editor with a confirm that counts dependent schedules (`ScheduleViewModel.cs:472-497`); Restore built-ins in a "More" menu (`ScheduleViewModel.cs:499-517`).
- Bugs:
  - [low] Stale validation error survives Cancel — type 999 minutes, Save, then Cancel -> "Sprint length must be 5–240 minutes." stays under the Templates card with no editor open — `ViewModels/ScheduleViewModel.cs:45` — `CancelTemplateCommand = new RelayCommand(() => TemplateEditorVisible = false);` (the text is only cleared in `OpenTemplateEditor`/`SaveTemplate`) — confidence high.
  - [low] Break minutes are validated for a single-sprint template — choose "One sprint", clear the break field, Save -> refused with "Breaks must be 1–60 minutes." although the field means nothing for one sprint — `ViewModels/ScheduleViewModel.cs:442-447` — `if (!int.TryParse(TemplateBreak, ...) || !CycleState.IsValidBreakMinutes(breakMinutes))` — confidence high.
- UX problems:
  - Silent rewrites on Save: an empty name becomes "Untitled template" (`StudyTemplate.cs:101`), a duplicate name gets a number appended (`ScheduleViewModel.cs:459`); the only feedback is the toast with the new name.
  - The break field is always shown, even with "One sprint" selected; nothing says it only applies to 2-4 sprints.
  - Restore built-ins is hidden behind an unlabeled "..." icon button with a one-item menu; restoring does not reset a built-in the user edited (it only re-adds deleted ones), and the toast "All three built-in templates are already here." reads wrong when the user wanted a reset.
  - Exam prep ships as Sealed (`StudyTemplate.cs:68`); the row's Start goes straight to Today with no warning on the Plans row that this one cannot be ended early.
  - "Active profile" chip in the editor vs "blocklist" everywhere else on the page (`ScheduleViewModel.cs:410`): two words for one thing.
  - Edit and Delete are refused during a Sealed sprint with a caption under the Schedules card only (`StatusText`), not under Templates where the user pressed the disabled button.
- Tests: covered — `automation/tests/tier1` (template model/normalize), `tier3` UI flows by AutomationId (`NewTemplateButton`, `SaveTemplateButton`, `RestoreTemplatesButton`); see Cross-cutting for the grep.

### Scheduled sprints: create/edit/delete, days + time — rough
- What it does: a schedule is template + weekdays + start time + Ask first (`Models/SprintSchedule.cs`); inline editor with template chips, day chips, a free-text time and an Ask-first switch (`ScheduleView.xaml:122-182`, `ScheduleViewModel.cs:254-325`); per-row on/off switch (`ScheduleViewModel.cs:340-351`); "Next: tonight 17:00, Homework evening" line (`ScheduleViewModel.cs:194-212`, `Models/ScheduleText.cs:52-65`).
- Bugs:
  - [medium] Deleting a schedule is instant and unconfirmed — open a schedule, click "Delete schedule" (right-aligned in the same row as Save/Cancel) -> the schedule and its skip history are gone, no confirm, no undo, no toast; templates and blocklists both confirm — `ViewModels/ScheduleViewModel.cs:327-331` — `if (row is null || !EnsureCanEdit()) return;` / `S.Schedules.Remove(row.Schedule);` / `_main.SaveSettings();` — confidence high.
  - [low] A date typed in a time field is saved as midnight — type "1/2" (or "12/25") in "Starts at" -> accepted and stored as 00:00 instead of "isn't a valid time" — `ViewModels/SleepBlockingViewModel.cs:190-194` — `if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.NoCurrentDateDefault, out var dt))` / `value = dt.TimeOfDay; return true;` — confidence medium (not run; depends on culture parsing "1/2" as a date).
  - [low] "Next:" ignores Skip today — press Skip today on the 16:55 heads-up for a 17:00 schedule, open Plans -> "Next: tonight 17:00, Homework evening" although that start will not happen — `ViewModels/ScheduleViewModel.cs:202` — `.Select(s => (Schedule: s, At: ScheduleMatcher.NextStartUtc(s, nowUtc, zone)))` (no `IsSkipped` check, unlike `SchedulePlanner.Decide`) — confidence high.
  - [low] Stale "isn't a valid time" after Cancel, same pattern as templates — `ViewModels/ScheduleViewModel.cs:38` — `CancelScheduleCommand = new RelayCommand(() => ScheduleEditorVisible = false);` — confidence high.
- UX problems:
  - Time is a bare text box with no picker, no placeholder and no hint (the sleep editor has "24-hour time, such as 22:00."; this one has nothing). The error says "Use HH:mm" although "5pm" and "1700" are accepted. Times always display as 24-hour regardless of the Windows region (`ScheduleText.cs:40-44`); a US buyer sees "17:00".
  - A new schedule opens with no days chosen and Save disabled, with no text saying why (`ScheduleViewModel.cs:251-252`). With every template deleted, Add schedule opens an editor with an empty "Template" group and a permanently disabled Save, again unexplained.
  - No end time or duration is shown on the row or in the editor; the user has to remember how long the template is. No overlap warning when two schedules collide or one starts inside another's run (see next feature).
  - "Schedules — Start by themselves." header then "No other schedules yet" (`ScheduleViewModel.cs:198`): the wording only makes sense once you notice sleep blocking is counted as a schedule.
  - "Next:" is computed on entering the page and after edits only; left open past the start time it goes stale (`ScheduleViewModel.cs:184`).
  - No one-off (single date) schedule and no way to skip in advance or undo a Skip today.
- Tests: covered — tier 1 for `ScheduleText`/`SprintSchedule`, tier 3 for the editor; nothing found for delete-without-confirm or the stale status text.

### Schedule engine: heads-up, Start now / Skip today, Ask first, missed starts, DST, overlaps — rough
- What it does: 15 s tick asks the pure planner what is due (`Services/ScheduleService.cs:120-152`, `Models/SchedulePlanner.cs:75-129`); heads-up 5 minutes before; on-time starts within 1 minute of the tick; anything inside a gap (sleep, app closed, clock jump) is offered for 30 minutes and never auto-started; DST handled by converting each local date to one UTC instant (`Models/ScheduleMatcher.cs:28-44`); zone cache cleared on `SystemEvents.TimeChanged` (`ScheduleService.cs:157-169`).
- Bugs:
  - [medium] A scheduled start that collides with a running sprint or break is dropped silently — schedule B at 17:30 while schedule A's 45-minute sprint (17:00) is running, or any manual sprint -> B never runs, is never offered afterwards and the user is told nothing (log line only) — `ViewModels/MainViewModel.cs:702-708` — `if (IsSprintRunning || Today.IsOnBreak || IsLocked || ...)` / `Log.Info($"schedule {action.Kind} for {template.Name} skipped: busy or gated");` / `return;` — confidence high. This is the "overlaps" behaviour: there is none, and the editor does not warn.
  - [low] Basalt must be running: a start missed by more than 30 minutes is only logged (`SchedulePlanner.cs:121-126`). Not wrong, but nothing on Plans says schedules need the app open or what "missed" means.
- UX problems:
  - Ask first that was never shown turns a start into an offer (`MainViewModel.cs:732-738`): correct and careful, but from the user's side "my 17:00 schedule didn't start" has three different silent causes (busy, gap over 1 minute, card not seen).
  - Skip today is only reachable from the heads-up card on Today; the Plans row has no "skip next" and shows no "skipped today" state.
  - Heads-up lead (5 min) and late window (30 min) are fixed; the switch label "Ask five minutes before" is the only place either number appears.
- Tests: covered and deep — tier 1 planner/matcher tests (DST, gaps, skips, look-back) and tier 5 regressions by the look of the comments (#316, #289); the silent-drop-on-overlap behaviour is tested as intended behaviour, not as a gap.

### Nightly sleep-blocking window — rough
- What it does: a row with an on/off switch and "22:00 to 06:00, every night" (`ScheduleView.xaml:41-68`), an inline editor for start/end (`Views/SleepBlockingView.xaml`), enforcement by local time of day with midnight wrap (`Services/AppBlockerService.cs:299-311`); forced off when the trial ends (`SleepBlockingViewModel.cs:168-177`).
- Bugs:
  - [medium] The status line reports what is typed, not what is saved — saved window 22:00-06:00, type 07:00 in "Ends at" at 23:00 without pressing Save -> "Active now — the shield is up until 07:00." while enforcement still ends at 06:00 — `ViewModels/SleepBlockingViewModel.cs:159-161` — `? $"Active now — the shield is up until {EndText}."` / `: $"Armed. The shield raises itself at {StartText}.";` (`inWindow` on line 147 is computed from the saved settings) — confidence high.
  - [medium] "Done" neither saves nor reverts — type a new time, press Done -> editor closes, row still shows the old window, no warning; reopen and the unsaved text is back with the wrong status line above — `ViewModels/ScheduleViewModel.cs:49-54` — `CloseSleepEditorCommand = new RelayCommand(() => SleepEditorVisible = false);` and `EditSleepCommand` never resets `StartText`/`EndText` — confidence high.
  - [medium] Wrong price in the trial-ended card — `Views/SleepBlockingView.xaml:23` — `Text="Buy Basalt once for $4.99 to keep your nightly shield."` — the planned price is $14.99 (the same $4.99 is in `MainWindow.xaml:75`, `Views/SettingsView.xaml:86`, `MainViewModel.cs:502,665`) — confidence high that the string is there; whether $4.99 is still the intended beta price is the owner's call.
  - [low] An error message is erased by the next keystroke and replaced by the Armed/Active line built from invalid text — type "25:00", Save ("isn't a valid time"), type one more character -> "Armed. The shield raises itself at 25:001." — `SleepBlockingViewModel.cs:55` — `set { if (Set(ref _startText, value)) RefreshStatus(); }` — confidence high.
- UX problems:
  - No commitment at all: the row's switch turns the window off with one click at 01:00, even mid-window (`SleepBlockingViewModel.cs:30-48`). Cold Turkey and FocusMe sell exactly the opposite. At minimum the copy should not call it a "shield".
  - Every night only: no weekday/weekend choice, although scheduled sprints have day chips right below.
  - It blocks "the blocklist in use" (whichever profile happens to be active), not a chosen one; a template can pick a blocklist, the sleep window cannot.
  - Three names for one feature on one screen: "Sleep blocking" (row), "sleep window" (Save window, toast), "Scheduled blocking is off." / "nightly shield" (status, upsell).
  - The row never shows that the window is active right now; that state exists only inside the editor's status line.
  - After the trial lapses the feature is switched off in settings (`:171-175`) and not switched back on after purchase.
  - Typography: the status strings still use em dashes and an arrow in a log line, against the redesign's "commas, not middle dots" copy rule.
- Redesign leftovers: `WindowText`, `WindowSweepFraction`, `WindowStartAngle` and `SweepFraction()` (`SleepBlockingViewModel.cs:68-104`, set at `:149-153`) fed the removed sleep ring and have no binding left; the `IsLocked` upsell card inside the editor (`SleepBlockingView.xaml:13-28`) is unreachable in practice because the editor's fields are disabled and the lock screen covers the page (its own comment says so).
- Tests: thin for the editor — tier 1 covers `IsWithinSleepWindow` wrap and `TryParse`; nothing found for typed-vs-saved status or Done.

### History summary: momentum, this week, most blocked — solid
- What it does: one card with the momentum score and its change this week, the week's hours / sprints completed / blocks, turned-back count and the all-time most-blocked app (`Views/HistoryView.xaml:25-112`, `ViewModels/HistoryViewModel.cs:282-300`, `Models/HistoryStats.cs:76-92`). Refreshed on every visit (`MainViewModel.cs:420`).
- Bugs:
  - [low] The momentum number and its weekly change come from two sources — the number is the stored `S.MomentumScore`, the change is a replay of the sessions, so after any drift between them (older builds, a hand-restored settings file) the card can read "40, Up 55 this week" — `ViewModels/HistoryViewModel.cs:299-300` — `MomentumText = S.MomentumScore.ToString("0");` / `MomentumWeekText = HistoryStats.MomentumWeekText(HistoryStats.MomentumChangeThisWeek(S, now));` — confidence medium (needs existing drift to show).
- UX problems:
  - Only the current week is ever shown: no previous week, no month, no all-time hours, no comparison. After a year the page still says nothing a week-old install would not. Competitors show totals and trends.
  - "times the shield blocked an app" and "Turned back 4 times" sit together with no explanation of the difference.
  - Empty state for a brand-new user is three zeros plus "No change this week" and "Nothing has needed blocking yet." — accurate, but the card does not say what will appear.
- Redesign leftovers: `ExplainerToggleText` and `ToggleExplainerCommand` (`HistoryViewModel.cs:139-143`) have no binding since #434 made the disclosure a ToggleButton bound to `ExplainerVisible`.
- Tests: covered — `automation/tests/tier5/test_goals_history.py`, `tier1/test_goals_journal.py`.

### Statistics correctness (week boundaries, local time, DST, midnight, ended-early) — solid
- What it does: Monday-first weeks fixed regardless of culture (`HistoryStats.cs:33-41`); a sprint belongs to the local day it started (`:49`), so a 23:30 sprint stays on its evening and a Sunday-night one stays in last week; focus minutes are actual minutes whatever the outcome, "sprints completed" counts only finished ones (`:85-91`), and the page says so (`HistoryView.xaml:89`). Days are derived from `StartedUtc.ToLocalTime()`, so DST shifts cannot split or double a day.
- Bugs: none found.
- UX problems:
  - A sprint that crosses midnight is credited entirely to the start day; documented and consistent with the export, but the heatmap can show a 3-hour day where 2 of the hours were after midnight.
  - History is re-bucketed by the PC's current time zone on every draw, so after travel, old late-evening sprints can move to the next day. Rare.
  - `HistoryRow` rounds actual minutes, so a sprint ended at 24.6 of 25 minutes reads "25 min at Firm, ended early" (`HistoryViewModel.cs:40-43`).
- Tests: covered — tier 1 and tier 5 pin the week and day rules.

### 30-day heatmap — rough
- What it does: 30 cells, oldest first, five colour steps scaled to the window's busiest day, each cell named with its date and minutes (`HistoryStats.cs:119-156`, `HistoryView.xaml:120-201`).
- Bugs: none found.
- UX problems:
  - 30 cells in a 7-column `UniformGrid` (`HistoryView.xaml:164`) gives four full rows and a ragged fifth with two cells. The window rolls daily, so the weekday headings change every day and today is never in a predictable place; it does not line up with the Monday-first "This week" beside it. 28 or 35 days aligned to weeks would read as a calendar.
  - Steps are relative to the best day in the window, so one 4-hour day makes a month of 25-minute days look nearly empty, and the legend ("Less / More") gives no minutes.
  - Fixed at 30 days: no way to look further back, even though all data is kept.
- Tests: covered — `tier5/test_goals_history.py` (steps, legend, names).

### Sprint list and journal read-back, including scale after a year — rough
- What it does: every stored sprint, newest first, with date, "12 of 25 min at Firm, ended early", the plan and the journal line (`HistoryViewModel.cs:28-69, 318-320`, `HistoryView.xaml:244-290`); an empty state that points to Today (`:237-240`).
- Bugs:
  - [medium] The list is unbounded and unvirtualised — sessions are never trimmed (`Models/AppSettings.cs:750`, no `Remove` anywhere), and every visit to History clears and rebuilds one row per session in a plain `ItemsControl` inside a `StackPanel` in a `ScrollViewer`, so after a year of 4-6 sprints a day roughly 1,500-2,000 rows (about 8 elements each) are created on the UI thread each time the page opens — `ViewModels/HistoryViewModel.cs:318-320` — `Rows.Clear();` / `foreach (var session in S.Sessions.OrderByDescending(s => s.StartedUtc))` / `Rows.Add(new HistoryRow(session));` and `Views/HistoryView.xaml:244` — `<ItemsControl ItemsSource="{Binding Rows}" AlternationCount="100000" ...>` — confidence medium (the cost is not measured; the lack of virtualisation is certain).
- UX problems:
  - No grouping by day, no search, no filter (completed / ended early / has a note), no "show more": finding last month's note means scrolling the whole list. The milestones card sits under the entire list, so after a few weeks nobody reaches it.
  - Rows are read-only: a journal line cannot be corrected, and a single sprint cannot be deleted (only Delete everything).
  - Outcome words are lower-case fragments from the exporter ("completed", "interrupted", "unfinished"); "unfinished" and "interrupted" are never explained on the page.
  - Times are always 24-hour and English-pattern ("Mon 16 Nov, 17:05") regardless of Windows region, while day names follow the system language.
- Tests: covered for content (`tier5/test_goals_history.py`, `tier3/test_goals_data.py`); nothing found for a large history.

### Journal export (CSV / Markdown) — rough
- What it does: a Settings card with From/To dates, CSV or Markdown, a live "N sprints in this range" count and a Save dialog (`ViewModels/SettingsViewModel.cs:712-806`); CSV is UTF-8 with BOM, CRLF, formula-injection defused (`Models/JournalExport.cs:64-119`); Markdown is UTF-8 without BOM, grouped by day (`:127-169`); written only to the chosen path (`Services/JournalExportService.cs:27-43`). History's "Export your journal" button navigates to Settings (`HistoryViewModel.cs:105-112`).
- Bugs:
  - [medium] The default date range is frozen at app start — Basalt lives in the tray for days; open Settings on Thursday after launching on Monday -> "To" is still Monday, so the default export silently leaves out everything since — `ViewModels/SettingsViewModel.cs:712,719` — `private DateTime _exportFrom = DateTime.Now.Date.AddDays(-29);` / `private DateTime _exportTo = DateTime.Now.Date;` and the on-entry refresh only re-counts (`:820` `public void RefreshExportState() => Raise(nameof(ExportRangeText));`) — confidence high.
- UX problems:
  - History's "Export your journal" only switches to the Settings page (`_main.CurrentPage = AppPage.Settings;`); the export card is far down that page (`Views/SettingsView.xaml:556`) and nothing scrolls to it, so the button looks like it did the wrong thing.
  - No "everything" or "this month" preset; exporting a year means picking two dates by hand.
  - CSV has no outcome column matching the page (three yes/no columns instead) and no turned-back count, although History shows it; Markdown drops planned minutes and uses middle dots the redesign removed everywhere else (`JournalExport.cs:153-154`).
  - No PDF or plain-text option and no "open the file / show in folder" after saving; the only feedback is "Saved 12 sprints." and a toast.
- Tests: covered — `tier1/test_goals_journal.py` (escaping, BOM, ranges), `tier3/test_goals_data.py` (the History button); the frozen default range is not tested.

### Export my data / Delete everything (data privacy) — rough
- What it does: "Export everything" writes a readable JSON of sessions, profiles, templates, schedules, sleep window, momentum, milestones and licence status without the key (`Services/DataPrivacyService.cs:25-73`); "Delete everything" releases the seat, deletes the settings file and the logs folder, clears the Jump List and restarts into first run (`:81-110`, `SettingsViewModel.cs:1013-1054`); refused during a sprint.
- Bugs:
  - [medium] The confirm dialog promises a freed seat that an offline delete does not free — `Views/ConfirmDeleteDialog.xaml:24` says "If Basalt is licensed here, that seat is freed for another device first."; with no connection (or any HTTP error) the release fails, is only logged, and the local key is then wiped with no message, leaving one of the customer's three seats held — `Services/LicenseService.cs:363-367` — `catch (Exception ex)` / `// Deactivating locally must still work offline. The seat is recoverable from the website or by support.` / `Log.Warn($"could not release the device seat: {ex.Message}");` — confidence high on the code path; the user-visible impact depends on the website's seat page.
  - [low] The export's default file name still carries the old product name — `ViewModels/SettingsViewModel.cs:986` — `FileName = $"flowshield-data-{DateTime.Now:yyyy-MM-dd}.json",` — confidence high. (The settings and log folders are also `%APPDATA%\FlowShield`, shown to the user in "Your data".)
  - [low] A failed log-folder delete is swallowed with `Debug.WriteLine`, so "Delete everything" can leave logs behind and still restart as if clean — `Services/DataPrivacyService.cs:104-109` — `System.Diagnostics.Debug.WriteLine($"could not remove the logs folder: {ex.Message}");` — confidence medium (needs a locked log file).
- UX problems:
  - "Export everything" leaves out preferences and other stored fields (only the listed ones are written, `DataPrivacyService.cs:27-66`); the button name over-promises slightly. It is plain, unencrypted JSON containing journal text, and the status line only says "Saved. Your license key was left out."
  - No import: an export cannot be restored on a new PC, so "export" is a one-way door and a reinstall loses history. Competitors' sync/backup is a selling point here.
  - No partial delete (history only, or journal only): the only eraser is the one that also removes the licence and restarts the app.
- Tests: covered — `tier1/test_settings_privacy.py`, `tier5/test_claims_privacy.py` (policy vs export fields), `tier3/test_goals_data.py`; the offline seat path is not tested.

## Cross-cutting observations

- **Price string.** Every in-app price in and around this subsystem says $4.99 (`Views/SleepBlockingView.xaml:23`, `MainWindow.xaml:75`, `Views/SettingsView.xaml:86`, `ViewModels/MainViewModel.cs:502,665`); the launch plan is $14.99. Five hard-coded copies, no single constant.
- **Time entry and display.** Three free-text time boxes (schedule start, sleep start, sleep end) share one lenient parser (`SleepBlockingViewModel.TryParse`) that accepts "10pm" but whose errors say "Use HH:mm"; all times display as 24-hour irrespective of Windows region. A time picker or a region-aware format would remove a class of support questions. The parser's `H\:mm`, `HH\:mm` and `HHmm` formats are not valid `TimeSpan` specifiers and never match (harmless, dead).
- **Inline-editor pattern is inconsistent.** Schedule editor: Save / Cancel / Delete (no confirm). Template editor: Save / Cancel / Delete (confirm). Sleep editor: Save window / Done (no cancel, no revert). Status text is not cleared on Cancel in any of them.
- **Silent refusals.** A scheduled start that meets a running sprint, a break, the open-apps question or a gate is dropped with a log line only (`MainViewModel.cs:702-708`). For a product whose promise is "starts by itself", a toast or a line on Today ("Homework evening didn't start at 17:30: a sprint was running") is the missing feedback.
- **Naming drift after the redesign.** Classes, doc comments and AutomationIds still say "Schedule page" / "SleepBlocking" for what is now two sections of Plans; "profile" vs "blocklist"; "Sleep blocking" vs "sleep window" vs "nightly shield" vs "Scheduled blocking"; "FlowShield" in file and folder names the customer sees.
- **Orphans from the November redesign:** `SleepBlockingViewModel.WindowText`, `WindowSweepFraction`, `WindowStartAngle`, `SweepFraction()` (ring removed); `HistoryViewModel.ExplainerToggleText`, `ToggleExplainerCommand`; the unreachable `IsLocked` card in `SleepBlockingView.xaml:13-28`; `TemplateRow.PlansDetail`'s doc comment describes text ("the blocklist in use") the code no longer produces.
- **Unbounded growth.** `Sessions` is never trimmed and the whole settings file (sessions and journal text included) is re-serialised and DPAPI-encrypted on every save; History, the momentum replay and the export count all walk the full list. Fine for a beta, worth a cap, an archive file or virtualisation before a year of paying users.
- **Tests are strong on models, thin on editors.** About 135 test functions name these features. The gaps line up with the bugs above: Cancel/Done behaviour, typed-vs-saved sleep status, the export date default, large histories, offline delete.

## Strengths to protect

- The schedule engine is pure and carefully reasoned: UTC instants, one start per local date (so DST can neither skip nor double a sprint), gaps offered but never auto-started, one question after a long absence instead of a burst (`Models/SchedulePlanner.cs`, `Models/ScheduleMatcher.cs`).
- "Ask first" is honoured even on edge paths: a start whose heads-up nobody saw is downgraded to an offer, and the open-apps question is only skipped when the card really named the apps (`MainViewModel.cs:725-757`).
- Statistics are projections of the stored sessions, with scope labelled honestly ("Across all your sprints, not just this week.", "Sprints you ended early still count their minutes.").
- Export hygiene: BOM for Excel, CSV formula defusing, Markdown structure escaping, licence key excluded from the data export, files written only where the customer chose.
- Accessibility care throughout these views: every heatmap cell names its own value, rows carry full accessible names, AutomationIds sit on real controls.
