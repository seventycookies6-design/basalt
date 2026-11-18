# Audit: Blocking engine and blocklists

## Scope

Read once, on branch `overhaul/competitive-pass`, on Linux (nothing was run, so every finding is from reading code):

- `DesktopApp/Services/AppBlockerService.cs`, `AppCatalog.cs`, `PackagedWindows.cs`
- `DesktopApp/Views/SoftOverlayWindow.xaml(.cs)`, `DesktopApp/Views/BlockedAppsView.xaml`
- `DesktopApp/Models/SoftOverlayPolicy.cs`, `GracefulClose.cs`, `WebsiteTitleMatch.cs`, `PackagedApp.cs`, `StoppedApps.cs`, `AppPicker.cs`, `BlocklistProfile.cs`
- `DesktopApp/ViewModels/BlockedAppsViewModel.cs`, `DesktopApp/CLAUDE.md`, `DesktopApp/Data/app_suggestions.json`
- Callers read only as far as needed: `MainViewModel.cs` 770-970 (blocker event handlers), `MainWindow.xaml.cs` 536-607 (overlay host), `AppSettings.cs` 22-96 and 380-504 (BlockedApp, profile methods).
- Tests were grepped by feature name, not read.

Not checked: real behaviour on Windows (UIPI, Store app frames, exclusive full-screen games, DPI), the sleep window UI, first-run picker, Today's summary card rendering.

## Features

### Detecting and closing blocked apps by process — broken

- What it does: a `System.Timers.Timer` sweeps every 2 s while a sprint or the sleep window enforces (`AppBlockerService.cs:161`, `Tick` 328-533). It lists all processes, matches `Process.ProcessName` against the active profile's process names, groups by blocklist entry, then notes (Soft), warns then kills (Firm/Sealed) or kills at once (hard kill).
- Bugs:
  - [high] An app running as administrator is never closed, and Basalt says it was — Firm or Sealed sprint, blocked app started elevated (many game launchers, anything "Run as administrator") -> `CloseMainWindow` is refused across integrity levels, `Process.Kill` throws access denied, the catch only logs, and `Report(... Closed)` still runs, so the toast reads "X closed by the shield." The deadline is then removed, so the cycle repeats about every 12 s for the whole sprint: same false toast each time, app still open — `AppBlockerService.cs:511-514` and `636-640` — confidence high on the code path, medium on how common elevated apps are.
    ```csharp
    KillAll(processes, shield);
    lock (_gate) _closingAt.Remove(key);
    Report(app, processes, shield, BlockOutcome.Closed, counts: false);
    ```
    ```csharp
    catch (Exception ex)
    {   // Access denied on an elevated process is routine — log and move on.
        Log.Warn($"could not close pid {Safe(() => process.Id)}: {ex.Message}");
    ```
    Hard kill has the same false claim once per sighting (`AppBlockerService.cs:467-468`).
  - [low] Soft writes a log line every 2 s for every running blocked app — Soft sprint with Discord in the tray -> about 1,500 "nudged blocked app" lines per 50-minute sprint per app — `AppBlockerService.cs:457` — the `Log.Info` sits outside the `if (firstSighting)` on the next line — confidence high.
    ```csharp
    Log.Info($"nudged blocked app {key} at shield {shield}");
    if (firstSighting) Report(app, processes, shield, BlockOutcome.Noted, counts: true);
    ```
  - [low] Sweeps can overlap — the timer is `AutoReset = true` and both event handlers call `dispatcher.Invoke` synchronously (`MainViewModel.cs:837`, `942`), so a UI thread busy for more than 2 s lets a second `Tick` start on another pool thread; the check-then-set on `_closingAt` is not atomic, so an app can be asked to close twice and reported twice — `AppBlockerService.cs:161-162`, `474-498` — confidence medium.
  - [low] The timer thread reads `BlockedApp.ExtraProcessNames` while the UI thread appends to it — picking an app that tops up an existing entry mid-sprint (`BlockedAppsViewModel.cs:531` `existing.ExtraProcessNames.AddRange(missing)`) can throw "Collection was modified" inside `Tick` at `AppBlockerService.cs:374`; the timer swallows it and that sweep is lost. The class comment at 91-96 guards the outer list only — confidence medium.
- UX problems:
  - Matching is by exe name only. A renamed exe, a portable copy under another name, or a game started by a launcher under its own exe name is not blocked. Nothing in the UI says so.
  - `Kill(entireProcessTree: false)` (`:633`): closing Steam or Epic leaves a game they started running, because the game's exe is not on the list.
  - Worst-case latency is 2 s to notice plus the 10 s grace, and every relaunch gets a fresh 10 s. A blocked game can be reopened for 10 s at a time, indefinitely, with no escalation. Cold Turkey and FocusMe close on sight.
  - Everything is keyed on the entry's display name (`running`, `_present`, `_closingAt`, `AskToClose`). Two entries with the same name share one grace period and one count.
- Tests: covered for the rules (`automation/tests/tier1/test_blocking.py`, `tier5/test_blocking.py`); nothing covers a kill that fails.

### Critical-process safety list — solid

- What it does: a fixed, non-editable set (`AppBlockerService.cs:68-78`) checked before every match in `Tick` (405), `RunningBlockedApps` (208), `AskToClose` (256) and `ReportForeground` (596), and again when adding by name (`BlockedAppsViewModel.cs:646`), in `AddProcesses` (516) and in the picker (`AppPicker.cs:142`, `220`). `ApplicationFrameHost` is on it, so one Store app never takes the others down.
- Bugs:
  - [low] Shared hosts are kept out of the picker but not out of "Add by name" — typing `wwahost` or `gamelaunchhelper` is accepted and then closes every web-based Store app or every Game Pass launcher during a sprint — `PackagedApp.SharedHosts` (`PackagedApp.cs:30-33`) is only consulted in `FromManifest`; `BlockedAppsViewModel.cs:646` checks `CriticalProcesses` alone — confidence high.
    ```csharp
    if (AppBlockerService.CriticalProcesses.Contains(processName))
    ```
- UX problems:
  - The list carries developer tooling as "critical": `python`, `pythonw`, `node`, `dotnet`, `msbuild`, `devenv`, `code`, `claude` (`:77`). A customer who types `code` to block VS Code is told `"code" is a protected system process and can't be blocked.` (`BlockedAppsViewModel.cs:648`), which is not true.
  - Not on the list, though a user could type them: `taskmgr`, `taskhostw`, `dllhost`, `textinputhost`, `searchapp`, `lockapp`, `systemsettings`, `msedgewebview2` (shared by many apps). None is reachable from the picker, which skips everything under the Windows folder.
- Tests: covered (`tier1/test_blocking.py`, `tier5/test_soft_shield.py`).

### Store and packaged apps (detection, frames, Game Pass) — solid

- What it does: reads each package's `AppxManifest.xml` and `MicrosoftGame.config` into picker entries (`PackagedApp.cs:45-133`), finds the app process behind an `ApplicationFrameWindow` (`PackagedWindows.cs:52-76`) and posts `WM_CLOSE` to its frame instead of killing the frame host (`:103-112`).
- Bugs: none found by reading.
- UX problems:
  - A hidden manifest entry with a different name from every visible one is dropped (`PackagedApp.cs:100-105`), so a Store app whose window runs under such a helper would not be caught. Only the Xbox case is known.
- Tests: covered for parsing (`test_tier1_models.py`, `tier1/test_blocking.py`, `test_tier4_adversarial.py`); the Win32 frame code can only be proved on the VM bench.

### Soft full-screen notice — rough

- What it does: when a blocked app becomes the foreground window, a topmost window fills that app's monitor (`SoftOverlayWindow.xaml.cs:331-355`) with the plan, the time left and three buttons: Back to work, Close X, Allow 5 minutes. A 1.5 s input lock, no default button, Enter swallowed (`:396-414`). `SoftOverlayPolicy` shows it once per sighting.
- Bugs:
  - [medium] "Allow 5 minutes" is unlimited while the app stays in front — Soft sprint, press Allow on Discord, keep using Discord for 40 minutes -> no notice ever returns, because the first sweep inside the window marks the sighting as seen and later sweeps return early — `SoftOverlayPolicy.cs:103-107` — the toast says "allowed for 5 minutes" (`:311-312`). Deliberate and pinned by `tier1/test_blocking.py:354` ("a quiet window expiring does not interrupt what you are doing"), but the button's words promise a limit the code does not keep — confidence high.
    ```csharp
    _sighting = displayName;
    if (!isNewSighting) return false;
    if (IsQuiet(displayName, nowUtc)) return false;
    ```
    The same path means returning to the app within 5 s of Back to work silences it for that whole stay.
  - [low] "Close X" can do nothing and says nothing — app with no main window (tray only) or one that ignores the request -> `AskToClose` returns 0, the result only goes to the log (`MainViewModel.cs:915-920`), the notice is gone and `CloseIt` keeps the sighting, so nothing shows again while the app stays in front (`SoftOverlayPolicy.cs:146-151`) — confidence high.
- UX problems:
  - Only the focused window is looked at (`AppBlockerService.cs:568`). A blocked app visible on a second monitor while another window has focus never gets a notice.
  - The notice is an ordinary topmost window. Over an exclusive full-screen game it will not show; nothing tells the user Soft does not work there.
  - Back to work brings Basalt's own window forward (`MainWindow.xaml.cs:571`), not the work the user was doing, so "back to work" costs another Alt+Tab.
  - Soft counts an app as a distraction when it is merely running, once, and then never again however often the user goes back to it (`AppBlockerService.cs:452-458`). Discord in the tray scores the same as fifteen visits.
  - With the Soft notice turned off in Settings (`MainViewModel.cs:861`), Soft is a toast inside Basalt's own window, which is usually hidden: in effect nothing.
  - Up to 2 s passes before the notice appears. The input lock handles accidental answers, but the delay reads as lag next to Windows Focus or Cold Turkey.
- Tests: covered (`tier1/test_blocking.py`, `tier3/test_soft_shield.py`, `tier5/test_soft_shield.py`, `tier5/test_window_layout.py`).

### Firm warn-then-close — rough

- What it does: first sighting asks every window to close (`CloseMainWindow`, or the Store frame), sets a 10 s deadline, raises a toast and a Windows notification "X is blocked — closing in 10 s. Save your work." (`GracefulClose.cs:40-44`, `AppBlockerService.cs:476-505`), then kills what is left.
- Bugs: the elevated-app false "closed" loop above is this path.
- UX problems:
  - The warning relies on a Windows notification (`MainViewModel.cs:966-968`). With Do Not Disturb on, or notifications denied, the only warning is a toast inside Basalt's hidden window, and the app vanishes 10 s later with unsaved work.
  - The grace is fixed at 10 s; a "save changes?" dialog left open is killed with the document.
  - An app that closes to the tray (Discord) is asked, hides, and is killed 10 s later anyway; correct, but the user who obeyed the warning still sees "closed by the shield".
  - No escalation for repeat relaunches, and no option to stop the app relaunching itself (Steam, Discord auto-start helpers).
- Tests: covered for the rules (`tier1/test_blocking.py`, `tier1/test_sprints.py`, `tier5/test_blocking.py`); the wording is pinned in `tier5/test_claims_privacy.py`.

### Sealed blocklist lock — solid

- What it does: while a Sealed sprint runs (`BlockedAppsViewModel.cs:628`), every edit is refused in the view model, not only by disabled controls: add (586-599), remove (677), toggle (695), sites (749, 779), switch (253), rename, duplicate, new and delete (364-377), each with a toast naming the reason.
- Bugs:
  - [low] A refused toggle is not undone — the switch's two-way binding has already written `IsEnabled` into the same `BlockedApp` instance the blocker's snapshot holds (the copy is shallow, `AppBlockerService.cs:95-96`), and `ToggleApp` returns without restoring it — `BlockedAppsViewModel.cs:695-699`. A person cannot reach it, because the switch is disabled by `CanEditApps` (`BlockedAppsView.xaml:153`), but it breaks the folder rule that a gate must hold in the view model — confidence medium.
    ```csharp
    if (IsSealed)
    {
        _main.Toast(SealedToast(app.DisplayName));
        return;
    ```
- UX problems:
  - The Sealed row can still be opened with Edit, showing a full editor whose every control is disabled; only the small caption at the top says why.
  - Sealed locks the list, not the route round it: this audit did not check quitting Basalt, hard kill or the sleep window.
- Tests: covered (`tier5/test_blocking.py`, `tier5/test_sprints.py`, `tier5/test_claims_privacy.py`).

### Website notice matched on browser titles — rough

- What it does: for 14 browser process names, reads the foreground window's title, strips the browser's own name, and shows the notice (no Close button) when the title contains a listed host or its name as a whole word (`WebsiteTitleMatch.cs:107-129`). At every shield, sprint only. The page labels it "Websites, notice only" and says it can miss a page or catch a search (`BlockedAppsView.xaml:205`, `242`).
- Bugs:
  - [medium] x.com is accepted and then almost never matches — add `x.com`, open X -> the tab title is "Home / X", the keyword `x` is under three letters so only the literal host matches, and no notice shows. Pinned as intended by `test_tier1_models.py:1527`, but the page takes the site with no warning — `WebsiteTitleMatch.cs:121-122` — confidence high.
    ```csharp
    var keyword = Keyword(host);
    if (keyword.Length < 3) continue;
    ```
    Same shape for any site whose title does not carry its name: `news.ycombinator.com` (title "Hacker News"), most Reddit post pages ("title : r/sub").
  - [medium] Subdomains collapse to one word, so a narrow block becomes a wide one — add `mail.google.com` -> keyword is `google`, and every Google search, Docs and Drive tab gets the notice — `WebsiteTitleMatch.cs:93-96` — confidence high.
    ```csharp
    var take = labels.Length - 1;   // drop the top-level domain
    ...
    return labels[take - 1];
    ```
  - [low] Common-word site names fire on unrelated pages — `apple.com`, `medium.com`, `live.com`, `time.com`, `indeed.com` match any title with that word (`:123-126`) — confidence high. Costs one notice each time, never a closed window.
- UX problems:
  - This is the largest gap against Cold Turkey, Freedom and FocusMe, which block sites. Basalt shows a dismissible notice, in the focused window only, for sites whose title happens to name them. The in-app copy is honest; any store or site copy that says "blocks websites" would not be.
  - The notice cannot fire for a video playing in a browser on a second monitor while another window has focus.
  - Browsers not covered: DuckDuckGo, Mullvad Browser, Pale Moon, Whale. No message when the user's browser is not one of the 14.
  - A website notice counts as a distraction every time it shows; an app counts once per run (`MainViewModel.cs:873-879`). The two numbers are added together on the summary.
  - No Enter-to-add on the field is visible in the view, and the 50-site cap only appears as a toast when hit.
- Tests: thin for a feature this approximate: one file (`test_tier1_models.py`, about lines 1480-1552); no UI test of the notice for a site.

### App picker (suggestions, installed scan, search, add by name) — rough

- What it does: merges a 26-app suggestion file with apps found from Start Menu `.lnk` files, the Uninstall registry keys, Store packages and windows open now (`AppCatalog.cs:25-33`), drops updaters and installers (`AppPicker.cs:197-199`), filters by search and adds an entry with all its processes. "Add by name" takes a process name or an exe path (`BlockedAppsViewModel.cs:637-672`).
- Bugs:
  - [medium] Searching while the first scan runs says the app does not exist — open a blocklist and type "Discord" at once -> `_allEntries` is still empty (`BlockedAppsViewModel.cs:55`), so the notice reads `No app called "Discord" found. Type its process name under Add by name.` There is no "Looking for apps" state — `BlockedAppsViewModel.cs:482-483` — confidence high.
    ```csharp
    : results.Count == 0 && query.Length > 0
        ? $"No app called “{PickerQuery!.Trim()}” found. Type its process name under Add by name."
    ```
  - [medium] A suggestion is hidden unless the scan finds its exe, and the scan cannot find Squirrel-installed apps that are not open — `AppPicker.cs:233` removes every uncovered suggestion; Discord's shortcut targets `Update.exe`, which `IsNotAnApp` filters (the comment at `AppPicker.cs:194-195` says so), and its Uninstall `DisplayIcon` is an `.ico`, which `FromExe` rejects (`AppCatalog.cs:213`). So Discord, the app the search hint names, is likely missing unless its window is open — confidence medium (the registry value needs checking on the VM).
    ```csharp
    result.RemoveAll(r => r.Source == PickerSource.Suggested && !covered.Contains(r));
    ```
  - [medium] "Add by name" accepts anything and reports success — type "Google Chrome" -> an entry with process `Google Chrome` is saved, toast-free but listed as "Google Chrome.exe, blocked 0×", and it never matches a running process — `BlockedAppsViewModel.cs:644-669`; no check against running or installed apps — confidence high.
  - [low] The updater filter also drops real apps — any name or process containing `download`, `driver`, `update`, `setup`, `runtime`, `bundle`, `plugin` (JDownloader, Free Download Manager, Driver: San Francisco) never appears — `AppPicker.cs:178-189` — confidence high.
  - [low] Steam and Epic games are mostly invisible — their Start Menu entries are `.url` files, and only `*.lnk` is read (`AppCatalog.cs:171`); they appear only while running — confidence medium.
- UX problems:
  - "Type its process name" and "A process name ("steam") or the path to an .exe" are jargon for a paying customer. There is no Browse button; competitors have one.
  - The Refresh icon gives no feedback, and the picker lists nothing at all for a second or more on first open.
  - The suggestion file is thin and partly unconfirmed: 6 of 26 entries are `"verified": false` (WhatsApp, Messenger, Minecraft Launcher, Netflix, Disney+, Twitch Studio); plain Opera users see their browser labelled "Opera GX"; no Teams, Zoom, Signal, GOG Galaxy, Rockstar, TikTok.
  - Rows show `steam.exe, steamwebhelper.exe, blocked 3×` under each name: process names again, and the count is lifetime with no label.
  - An entry's processes cannot be edited after adding; the only route is remove and re-add.
  - Copy drift: the toast says "X is on the shield" (`:505`) where everything else says "blocklist".
- Tests: covered for merge, filter and safety (`tier1/test_blocking.py`, `tier3/test_blocking.py`, `tier5/test_blocking.py`); none for the scanning state or an unmatched manual name.

### Blocklist profiles (create, rename, duplicate, delete, switch) — rough

- What it does: named lists of apps and sites; one is active and is the only one enforced (`BlocklistProfile.cs`, `AppSettings.cs:422-488`). Plans shows a row per list with chips, a radio to choose the one sprints use, and Edit, which opens the editor in the row's place (`BlockedAppsView.xaml:370-487`). Names are trimmed, capped at 40 and made unique.
- Bugs:
  - [medium] Edit or "Add an app" on another list silently makes it the list sprints use — two lists, "School" in use; press Edit on "Weekend" to tidy it -> `SelectProfile` switches the active profile with a log line and no toast; the next sprint (or the one running at Soft or Firm) now enforces "Weekend" — `BlockedAppsViewModel.cs:124-129` — confidence high.
    ```csharp
    if (!row.IsActive)
    {
        SelectProfile(row.Profile);
    ```
- UX problems:
  - The Name field opens empty while editing a list that has a name (`ProfileNameText` starts as `""`, `:216`). Renaming means typing the whole name again and pressing Rename; nothing shows the current name in the field.
  - The same field secretly names the next "New blocklist" (`:284`), a coupling the comment in the view says exists "so a script can name it".
  - New blocklist copies the current list rather than starting empty, and Duplicate does the same thing with a different name; two buttons, one behaviour. Both make the copy active.
  - Delete removes the open list and then activates whichever list is first (`AppSettings.cs:475`), without saying which.
  - No way to reorder lists, and no per-list shield or schedule from this page.
- Tests: covered (`tier1/test_blocking.py`, `tier3/test_blocking.py`, `tier5/test_blocking.py`).

### Editing during a sprint — rough

- What it does: outside Sealed, every edit saves and republishes to the blocker (`UpdateSettings`, `AppBlockerService.cs:171-179`), so it applies on the next 2 s sweep. An app removed mid-grace is dropped from `_closingAt` and not killed (`:520-525`).
- Bugs: none beyond the collection race listed under detection.
- UX problems:
  - At Firm the block is one click from off: remove the app, flip its switch, pick another list or delete the list, all mid-sprint with no friction and no record in the summary. Firm's promise is only as strong as the user's wish not to open Plans.
  - Adding an app that is already open mid-sprint closes it 10 s later with only the standard warning; the page does not say so at the moment of adding.
- Tests: thin (`tier5/test_blocking.py` covers Sealed refusals; nothing found for a Firm mid-sprint edit taking effect).

### "What was stopped" reporting and the pre-sprint heads-up — rough

- What it does: `StoppedApps` keeps per-app closed and nudge counts for the summary card, in memory, five lines then "and N more" (`StoppedApps.cs`). `RunningBlockedApps` lists blocked apps open before a sprint starts (`AppBlockerService.cs:190-226`).
- Bugs:
  - [medium] "closed" is recorded for apps that were not closed — the count is taken at the warning (`AppBlockerService.cs:504`, `Terminated: outcome != BlockOutcome.Noted` at `:654`), so an elevated app that survives every kill, or an app removed from the list mid-grace, still reads "Discord · closed once" under "What Basalt stopped this sprint" — confidence high.
    ```csharp
    Terminated: outcome != BlockOutcome.Noted,
    ```
- UX problems:
  - At Soft a line such as "Discord · 1 nudge" appears for an app that only sat in the tray, and stays at 1 however many times the user went back to it.
  - The list is lost if Basalt restarts mid-sprint (documented in the class comment), so a resumed sprint under-reports.
  - Lines use middle dots (`StoppedApps.cs:89`) where the November redesign moved the notice to commas.
- Tests: thin (`test_tier1_models.py` for `StoppedApps`; `tier1/test_blocking.py` and `tier5/test_schedule_lifecycle.py` for the heads-up).

## Cross-cutting observations

- **Redesign leftovers in the view model.** `LimitText` is still built on every refresh (`"{n} blocked · no limit"`, `BlockedAppsViewModel.cs:708`) and bound nowhere. `SuggestedProfileNames` (`:214`, `AppSettings.cs:342`) is read by no view; the same three names are hard-coded in a `HelpText` (`BlockedAppsView.xaml:31`). `SelectedApp` is bound (`:99`) and never read. `RefreshRunningCommand` and `RefreshProcessesButton` keep the old running-process picker's names. `BlocklistProfile.IsActive` and `AppCountText` are documented as feeding "switcher chips" that no longer exist.
- **Names still say the old page.** The Plans section is `BlockedAppsView` and `BlockedAppsViewModel`; comments throughout refer to "the switcher", "Blocked Apps" and "the page"; `app_suggestions.json` calls itself the "Blocked Apps picker".
- **`RefreshStatus` rebuilds every row's chips on each keystroke** in Add by name (`:608`, `:723`). Cheap now; it scales with lists times apps.
- **One identity for an app is its display name.** The blocker, the Soft policy's quiet windows, `AskToClose` and `StoppedApps` all key on it, while the list itself dedupes by process name. Two entries with one name are possible and behave as one.
- **Feedback lives in toasts inside Basalt's window.** During a sprint that window is normally hidden, so "is on your blocklist", "closed by the shield" and the Sealed refusals are mostly unseen. Only the Firm warning also goes to Windows.
- **Polling cost is fine; polling latency is the product's feel.** `Process.GetProcesses()` every 2 s only while enforcing is cheap. The 2 s gap is what a customer notices next to tools that react at once.
- **Honesty is ahead of capability.** "Websites, notice only", "Nothing is closed unless you choose to" and the picker's protected-process message are all true. The exceptions found are the "closed by the shield" toast after a failed kill, "Allow 5 minutes", and "protected system process" for `code` and `python`.

## Strengths to protect

- The critical-process check is in every path that can close or name a process, and is not user-editable.
- Graceful close: ask first, 10 s, then kill, with the count taken once per app rather than per process (#138).
- The stale-sweep guard (`StillEnforcing`, #289) so a break or a finished sprint never closes an app.
- The Soft notice's input guard: 1.5 s lock, no default button, Enter swallowed, gates in the click handlers as well as the visuals.
- Physical-pixel placement of the notice on the blocked app's own monitor, which survives mixed DPI.
- Store app handling that never touches `ApplicationFrameHost`, and pure, tested manifest parsing.
- Sealed refusals enforced in the view model with a reason in words.
- Pure models (`SoftOverlayPolicy`, `WebsiteTitleMatch`, `GracefulClose`, `StoppedApps`, `PackagedApp`) that tier 1 can test without Windows.
