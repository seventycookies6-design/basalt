# Basalt overhaul: the plan (18 November 2026)

Ranked by **impact on "worth paying $14.99 for" divided by effort**. Broken things from `01-current-features.md` come first, then the gaps `02-competitors.md` gave an ADD verdict, then polish that touches many files.

- **Effort:** S = under a day, M = a few days, L = a week or more (for one person; an agent is faster, the ratio holds).
- **Launch-critical (LC):** a paying stranger would hit it, or the launch cannot honestly happen without it.
- **Delegable (D):** self-contained enough to hand to another agent with a file list and acceptance test. The overflow account cannot run this model until about 1 December, so "delegate" currently means a sub-agent on the same account in its own worktree, reviewed before it is merged in.
- Every item: implemented fully, compile check on Linux, fast tests in the Windows VM, a test in the matching tier, one commit, `PROGRESS.md` updated.

Rules that bound every item: the blocker stays timid (no admin, services, drivers, hosts file; never touch `CriticalProcesses`); Part A of `DESIGN_SYSTEM.md` (calm, tokens only, the word list, no sounds); never claim what the build cannot back; keep existing `AutomationId`s.

## Batch 1: broken, cheap, seen by everyone

| # | Item | Why it matters | Effort | LC | D | Main files |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | **Text fields render correctly.** Remove the doubled padding in the `Field` style, centre the placeholder with typed text, make the custom-minutes box readable. | Every form in the app looks slightly wrong today, and one field cannot be read. | S | yes | no | `Styles/Theme.xaml`, `Views/SetupPanel.xaml` |
| 2 | **First run cannot be skipped by accident.** Focus starts on the app list; Enter means Next; Skip needs a deliberate click or Tab. | Onboarding is the first minute of the trial. | S | yes | no | `MainWindow.xaml(.cs)` |
| 3 | **Windows calls the app Basalt.** Notification sender, Task Manager and file properties say Basalt; the data export is named for Basalt. The exe, folder and link scheme keep their names (owner decision at the rename). | A notification "from FlowShield" looks like a different program. | S | yes | no | `FlowShield.csproj`, `SettingsViewModel.cs` |
| 4 | **Settings can never silently reset.** Rolling automatic backups; a failed read restores the newest good backup and says so; a quarantine that fails never gets overwritten; import/restore from a backup or an export; Delete everything also removes backups, quarantined copies and the startup entry. | Today one bad read loses the licence key, history and blocklists with no word. This is the worst thing the audit found, and lost data is what damaged Forest and Focus To-Do most. | M | yes | no | `Services/SettingsService.cs`, `App.xaml.cs`, `Services/DataPrivacyService.cs`, `SettingsViewModel.cs`, `Views/SettingsView.xaml` |
| 5 | **Honest reports for apps Basalt cannot close.** An app run as administrator is reported once as "could not be closed", not as "closed" every 12 seconds; the summary counts an app as closed only when it is gone. | A false "closed by the shield" is a broken promise in the product's core. | S | yes | no | `Services/AppBlockerService.cs`, `Models/StoppedApps.cs` |
| 6 | **The day streak breaks when a day is missed.** | A headline number that only grows is not a streak. | S | yes | no | `Models/DailyGoal.cs` |
| 7 | **The open-apps question has a way back**, and cannot stall a cycle: mid-cycle the next sprint starts and warns the apps instead of asking. A break that the PC slept through ends in an offer, not an auto-start. | Start currently has no cancel; cycles quietly stop or start at the wrong time. | M | yes | no | `ViewModels/TodayViewModel.cs`, `Views/TodayView.xaml`, `Models/CycleState.cs` |
| 8 | **Sprint time ignores PC clock changes.** Elapsed time comes from a monotonic clock while Basalt runs; the wall clock is only used across a restart, with bounds. | Setting the clock back hands a Sealed sprint a free Cancel; forward completes it with full credit. | M | yes | no | `ViewModels/TodayViewModel.cs`, `Models/EndSprintPolicy.cs`, `Models/AppSettings.cs` |

## Batch 2: money and licence paths

| # | Item | Why it matters | Effort | LC | D | Main files |
| --- | --- | --- | --- | --- | --- | --- |
| 9 | **One price, from one constant: $14.99 once**, in the app and on the site, with one sentence saying what it buys (every feature, up to 3 devices, no subscription). Port of PR #443 onto the redesigned UI. | Five app strings and eight site strings say $4.99; the decision (#442) is $14.99. | S | yes | yes | new `Models/Pricing.cs`, `MainWindow.xaml`, `Views/SettingsView.xaml`, `Views/SleepBlockingView.xaml`, `MainViewModel.cs`, `Website/index.html`, `tools/setup_stripe_store.js` |
| 10 | **Licence and seat flows that cannot trap a buyer.** At the device cap, the list of devices appears where the message is (Settings and the lock screen) and a seat can be released there; Deactivate reports the truth and keeps the key if the release failed; email activation stores the key the server returns so its seat can be released; the lock screen accepts key or email and shows progress. | A paying customer on a fourth PC has no way forward today, and seats leak three ways. | M | yes | yes | `Services/LicenseService.cs`, `SettingsViewModel.cs`, `Views/SettingsView.xaml`, `MainWindow.xaml`, `MainViewModel.cs`, `Server/server.js` |
| 11 | **Server: a failed webhook is retried; the lost-key form tells the truth.** Claim the Stripe event only after the handler succeeds; a 503 or 429 on resend says so. | A buyer who closes the tab early can end with no licence and no email. | S | yes | yes | `Server/server.js`, `Server/db.js`, `Website/checkout.js` |
| 12 | **Addresses are not frozen into installs.** Only an explicit override is saved; defaults come from the build, so a host move at go-live reaches every copy. The error dialog's help link uses the same address. | Otherwise every beta install keeps dead links for Buy, Terms, activation and help after launch. | S | yes | no | `Models/AppSettings.cs`, `Views/FriendlyErrorDialog.xaml.cs` |

## Batch 3: small truths (each S)

| # | Item | LC | D | Main files |
| --- | --- | --- | --- | --- |
| 13 | A scheduled sprint that could not start says so; deleting a schedule asks first, like templates and blocklists. | yes | no | `MainViewModel.cs`, `ScheduleViewModel.cs`, `Views/ScheduleView.xaml` |
| 14 | "Allow 5 minutes" lasts 5 minutes, then the notice returns. | yes | no | `Models/SoftOverlayPolicy.cs` |
| 15 | The website notice matches short names (x.com) and stops firing on a whole company (mail.google.com on every Google page). | no | no | `Models/WebsiteTitleMatch.cs` |
| 16 | Editing a blocklist does not change which one sprints use. | yes | no | `ViewModels/BlockedAppsViewModel.cs` |
| 17 | Tray-only start: the global hotkey works before the window is first opened, and an error still gets its dialog. | yes | no | `MainWindow.xaml.cs`, `Views/FriendlyErrorDialog.xaml.cs` |
| 18 | The sleep editor shows what is saved; Done saves or asks. | no | no | `ViewModels/SleepBlockingViewModel.cs`, `ViewModels/ScheduleViewModel.cs` |
| 19 | The app picker says "still looking" while it scans, and Add by name refuses text that cannot be a program. `code` and `python` are refused for the true reason. | no | no | `ViewModels/BlockedAppsViewModel.cs` |
| 20 | **One time format, the PC's own**, on every page and in every editor. | yes | yes | `Models/TodayCopy.cs`, `ViewModels/HistoryViewModel.cs`, `Models/ScheduleText.cs`, sleep and schedule editors |
| 21 | **Copy pass:** one word for each thing (blocklist, sleep window), no developer wording in customer errors, no statement that is not true as written ("One click starts the sprint", "Still guarding", "Momentum 196.0"). | yes | yes | strings across `Models/*Copy.cs`, view models, `Website/checkout.js` |

## Batch 4: what competitors have that Basalt should (ADD verdicts)

| # | Item | Why it matters | Effort | LC | D | Main files |
| --- | --- | --- | --- | --- | --- | --- |
| 22 | **A Sealed exit that costs something, said up front.** The phrase is a random line you must type from a place you cannot paste from, the wait grows with each early end that week, and Start says what Sealed will cost before you commit. | "Make it harder for me to turn it off" is the top wish in every review source; Sealed today is a 30-second wait and a phrase printed beside the box. | S-M | yes | no | `Models/EndSprintPolicy.cs`, `ViewModels/TodayViewModel.cs`, `Views/TodayView.xaml` |
| 23 | **A compact always-on-top timer.** A small window with the countdown, shield and plan; opens from the tray, the hotkey or by shrinking the main window; remembers its place. | The most-requested Windows timer feature in Focus To-Do and Focus Sessions reviews; today the countdown lives in the tray overflow. | M | no | yes | new `Views/MiniTimerWindow.xaml(.cs)`, hooks in `MainWindow.xaml.cs`, a Settings toggle |
| 24 | **Warnings you can see.** Before Firm closes an app, a small on-screen band names it and counts down; sprint and break ends show the same band. None of it depends on a Windows notification, so Do Not Disturb cannot hide it. | Today the warning is a notification; under Do Not Disturb the app simply vanishes ten seconds later. | M | yes | no | new `Views/NoticeBandWindow.xaml(.cs)`, `MainViewModel.cs`, `Services/AppBlockerService.cs` |
| 25 | **Block games by library.** One blocklist entry covers anything launched from a Steam or Epic library folder, found from the launchers' own files; the picker lists installed games. | "Keep me out of Steam and games until the work is done" is the second wish, and the audience is students and gamers. Matching by exe name misses launcher-started games. | M | no | yes | `Services/AppCatalog.cs`, `Services/AppBlockerService.cs`, `Models/AppPicker.cs`, `Data/app_suggestions.json` |
| 26 | **A record that builds up.** History can step back through earlier weeks and shows month and all-time totals; the sprint list is virtualised so a year of use stays fast. | Long-time users of Forest and Focus To-Do stay for the record; Basalt shows only this week. | S-M | no | yes | `ViewModels/HistoryViewModel.cs`, `Views/HistoryView.xaml`, `Models/HistoryStats.cs` |
| 27 | **Basalt comes back if it is closed during a Firm or Sealed sprint.** A user-level helper restarts it within seconds; no admin rights, no service, gone when the sprint ends and on uninstall. | Ending the task is the first bypass anyone tries. This raises the bar without the anti-tamper arms race that earns Cold Turkey its worst reviews. | M | no | no | `Program.cs`, new `Services/SprintGuard.cs`, `TodayViewModel.cs` |

## Batch 5: polish that makes it feel finished

| # | Item | Effort | LC | D | Main files |
| --- | --- | --- | --- | --- | --- |
| 28 | The window remembers its size, position and maximised state; restore from the tray keeps it maximised. | S | no | yes | `MainWindow.xaml.cs`, `Models/AppSettings.cs` |
| 29 | Plans editors behave one way: the blocklist editor shows the current name and opens at its header; the template editor opens beside the button that opened it; all three editors have Save and Cancel. | M | no | yes | `Views/BlockedAppsView.xaml`, `Views/ScheduleView.xaml`, `Views/PlansView.xaml` |
| 30 | Waiting shows progress: activation, deactivate, the picker's first scan, an update download. | S | no | yes | licence card, lock screen, picker, About |
| 31 | Logs carry stack traces, are pruned after 14 days, and Soft stops writing a line every 2 seconds. Copy details in the error dialog includes the trace. | S | yes | yes | `Services/Log.cs`, `Views/FriendlyErrorDialog.xaml.cs`, `Services/AppBlockerService.cs` |
| 32 | Remove what the redesign orphaned: unbound view-model members, unused styles and converters, the five pasted segment templates folded into one. | M | no | yes | `Styles/Theme.xaml`, view models |
| 33 | High contrast follows the binding rule (system colours, solid borders, no gradients or shadows). | M-L | no | yes | `Services/WindowBackdrop.cs`, `Services/ThemeService.cs`, `Styles/*` |
| 34 | The site shows the app as it now looks: new captures from the capture kit, the price sentence, "your activity never leaves this PC" as a supporting line under the lock and the sprint, and dated release notes. | S-M | yes | yes | `Website/index.html`, `Website/media/`, `automation/capture/*` |

## Not in this plan

- **Website blocking through browser extensions:** LATER, first after launch (owner decision F10). It needs store accounts and review.
- **Allowlist mode, per-app daily budgets and "block until", a friend-held exit code, a subject label per sprint, sync, phone apps, other languages, a Store listing:** LATER; reasons in `02-competitors.md`.
- **Uninstall prevention, Task Manager blocking, drivers, services, hosts file:** SKIP for good.
- **Sounds:** SKIP under the binding design rule; raised as an owner question.
- **Owner actions no code can do:** the code-signing certificate, a domain and support address, a mail provider, a host that allows selling, Stripe activation, the legal placeholders (#166, `LEGAL_CHECKLIST.md`). All launch-critical.

## Order of work

Batch 1 in the order listed (1, 2, 3 are an afternoon; 4 is the largest and most valuable). Then 9 to 12. Batch 3 can be interleaved, since each is small. Batch 4 in the order 22, 24, 23, 25, 26, 27. Batch 5 as time allows, with 31 and 34 before launch. Items marked D can run beside the core work when their files do not overlap with the item in hand.
