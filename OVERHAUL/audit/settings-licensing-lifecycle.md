# Audit: Settings, trial and licensing, first run, updates, startup, persistence

## Scope
Read-only audit of the worktree at /home/miles/flowshield-overhaul (branch overhaul/competitive-pass), Windows app only, by reading code; the app was not run. Read in full: DesktopApp/ViewModels/{SettingsViewModel,FirstRunViewModel}.cs, Views/SettingsView.xaml, Services/{LicenseService,LicenseWaitCopy,TrialRecord,DeviceIdentity,UpdateService,UpdateCoordinator,StartupEntry,DeepLink,SettingsService,SingleInstance,Log}.cs, Models/{AppSettings,TrialStart,UpdatePolicy,FirstRunPolicy}.cs, Program.cs. Read in part: the lock screen, first run, activation prompt and terms gate in MainWindow.xaml; the matching ranges of ViewModels/MainViewModel.cs and App.xaml.cs; DataPrivacyService.DeleteEverythingAsync. Tests were grepped, not read. Not checked: the licence server's behaviour (Server/), the installer, and anything that needs a real Windows machine (Velopack apply, Run key, DPAPI). Findings marked medium confidence depend on one of those.

Ratings at a glance: broken — settings persistence/recovery, licence card flows (device-cap dead end, deactivate claim), licence card view, trial-ended lock screen and buying. rough — activation service, device cap/seat release, deactivate, trial clock, device identity, Start with Windows, updates, Settings Focus / Data / About, first run, activation prompt, diagnostics. solid — deep-link parsing, single instance, terms gate, Settings App, Settings Notifications. stub — none.

## Features

### Settings persistence (DPAPI envelope, atomic write, corrupt-file recovery) — broken
- What it does: `SettingsService` keeps everything (licence, trial start, blocklists, sessions, terms acceptance, preferences) in one DPAPI-encrypted JSON envelope at `%APPDATA%\FlowShield\settings.json`; Save is write-temp-then-`File.Replace` and coalesces identical writes (DesktopApp/Services/SettingsService.cs:101-180).
- **When a file is declared corrupt (exactly):** `Load()` wraps the whole read in one `catch (Exception)` (SettingsService.cs:125-132). ANY exception quarantines the file to `settings.json.corrupt-<utc>` and returns `new AppSettings()`:
  1. `File.ReadAllText` throws `IOException`/`UnauthorizedAccessException` (file briefly locked by antivirus, OneDrive/backup, a second process mid-`File.Replace`) - a transient condition, not corruption.
  2. envelope is not JSON (`JsonException`): truncated, zero-filled after a power cut, hand-edited.
  3. `Data` is not base64 (`FormatException`).
  4. `ProtectedData.Unprotect` throws `CryptographicException`: different Windows user, profile copied/restored to another PC, Windows reinstall, password reset by an admin, a non-domain roaming of `%APPDATA%` (the file is in Roaming on purpose, but DPAPI keys do not roam outside a domain).
  5. the decrypted JSON does not deserialize into `AppSettings` (`JsonException`): one unknown enum value, one wrong-typed field, e.g. a file written by a NEWER build then opened by an older one (the dev build and the installed copy share this file, and so does a rollback after a bad update). One bad field throws away the whole file.
  - Not quarantined, but silently replaced with defaults on the next save: a missing file, an envelope that parses to `null`, or an empty `Data` (SettingsService.cs:107-110).
- **What the user loses:** everything in `AppSettings`: licence key + email + `IsPro` (a paying customer lands on the trial or the lock screen and must find their key again, and re-activation takes a device seat check), every blocklist profile, templates and schedules, all session history / momentum / streak / milestones, goal, theme, notification choices, `FirstRunCompleted` (first run is shown again) and `TermsAcceptedVersion` (terms gate again). The trial start survives only because of the registry copy (TrialRecord). A sprint in progress (`ActiveSprint`, including a Sealed one) is forgotten, so the shield drops.
- Bugs:
  - [high] A transient read error is treated as corruption and wipes the customer's data — settings.json is locked for a moment at launch (AV scan, backup, sync) -> `ReadAllText` throws -> file is renamed to `.corrupt-*` (or, if the rename also fails, left in place and then overwritten by the next `Save`) and the app starts as a brand-new install with no licence — DesktopApp/Services/SettingsService.cs:125-131 — `catch (Exception ex) { ... TryQuarantine(); return new AppSettings(); }` — confidence: high (code path), medium (how often it fires in the field).
  - [high] No recovery and no user-facing notice after quarantine — nothing ever reads a `.corrupt-*` file back, no last-known-good copy is kept (`File.Replace(temp, SettingsPath, null)` passes no backup name, SettingsService.cs:175), and the user is not told their settings were reset or where the old file went; a paying customer just sees the trial/lock screen — SettingsService.cs:129 `Log.Warn($"settings load failed (...); starting fresh");` — confidence: high.
  - [medium] The temp file is not flushed before the swap — `File.WriteAllText(temp, ...)` then `File.Replace` without `Flush(true)`: a power cut or hard reset shortly after a save can leave a zero-length or NUL-filled settings.json (classic NTFS delayed-write), which the next launch declares corrupt. Plausible source of the `settings.json.corrupt-*` files seen on the test machine — SettingsService.cs:173-176 — `File.WriteAllText(temp, JsonSerializer.Serialize(envelope, JsonOpts));` — confidence: medium.
  - [high] The fresh defaults are written straight back at startup, so a failed quarantine destroys the good file — `App.OnStartup` calls `ViewModel.SaveSettings()` unconditionally right after load (DesktopApp/App.xaml.cs:181, "Persist immediately so a settings file always exists after first run"). If `Load` failed on a locked file and `File.Move` in `TryQuarantine` failed for the same reason (its `catch { }` is silent, SettingsService.cs:202-205), the still-intact settings.json is replaced by an empty one a few hundred ms later with no copy kept — confidence: medium-high.
  - [medium] "Delete everything" leaves the quarantined copies behind — `DataPrivacyService.DeleteEverythingAsync` removes settings.json and the logs folder only (DesktopApp/Services/DataPrivacyService.cs:74-108; `Reset()` deletes just `SettingsPath`, SettingsService.cs:187), so every `settings.json.corrupt-*` (and a stray `.tmp`) with the customer's sessions, journal and licence key stays on disk after they asked for everything to be deleted — a privacy promise the build does not keep — confidence: high.
  - [low] `Save` uses a fixed temp name (`settings.json.tmp`, SettingsService.cs:172) and can throw on a sharing violation or full disk. `MainViewModel.SaveSettings` catches that and toasts "Couldn't save settings — see the log in Settings." (MainViewModel.cs:540-554), which is good, but the change stays only in memory and nothing retries; `LicenseService.MutateAndSave` calls `Save` directly, so a failed write after a successful activation surfaces as "Validation failed: <IO message>" under the "Couldn't reach the license server" headline while the session is in fact activated.
  - [low] Forward-incompatible by construction — `Envelope.Version` is written but never checked on load, so a newer file is not recognised as "newer", it is just declared corrupt when a field fails to parse — SettingsService.cs:109-117 — confidence: medium.
  - [low] `.corrupt-*` files accumulate forever; each holds the DPAPI blob with the licence key. No cleanup, no cap.
- UX problems:
  - After a reset the user gets first run + terms gate again with zero explanation. Cold Turkey/Freedom keep account state server-side; here the only copy of the licence key is this file.
  - Nothing in Settings says where settings live or offers "restore from backup".
- Tests: thin for the failure paths — grep `corrupt` / `Quarantine` in automation/tests/tier1/test_settings_privacy.py and tier5/test_settings_safety.py (see Cross-cutting).

### Licence activation by key or email (errors, offline, cold start, retries) — rough
- What it does: `LicenseService.ValidateAsync` POSTs key/email/device id to `<server>/validate`, retries transport errors and 5xx on `LicenseWaitCopy`'s schedule, reports "waking up" progress, caches `IsPro` in settings; transport failure is never a verdict (DesktopApp/Services/LicenseService.cs:121-284). Startup re-check in `RefreshAsync` (308-336).
- Bugs:
  - [medium] Customer-facing error copy is developer copy — a buyer whose first activation hits the ~50 s cold start and exhausts the retries is told the raw server URL and to "check it's running" — LicenseService.cs:203-205 — `$"Couldn't reach the license server at {settings.LicenseServerUrl}. " + "It may still be waking up — check it's running, then try again."` — confidence: high.
  - [medium] Any definitive non-Pro answer at startup silently removes a paid licence — `RefreshAsync` downgrades on every `Definitive && !IsPro` (LicenseService.cs:322-329), which includes `not_found` (server database lost/reset: the server is on a free host) and `device_limit_reached`. After the trial window that means the lock screen on next launch, with no message saying why (the result's message is discarded) — `if (result.Definitive && !result.IsPro && settings.IsPro)` — confidence: medium (depends on server durability; code path is certain).
  - [low] The 35 s `HttpClient.Timeout` (LicenseService.cs:45,50) also caps each attempt regardless of `LicenseWaitCopy.TimeoutForAttempt`; a single attempt can never outlast a 50 s cold start, so success depends on the retry landing after the host woke. Works, but the first-activation wait is long (see Settings section for what the user sees).
- UX problems:
  - Key-or-email in one call is good, but an email-only lookup that matches nothing says "We couldn't find a purchase for those details" with no next step (resend key link, support address).
  - Old "subscription" wording survives in the fallback copy (`That subscription is ...`, LicenseService.cs:247-248) for a one-time-purchase product.
  - No cancel button possible: `ValidateAsync` takes no CancellationToken, so a user who mistyped must wait out the whole retry ladder.
- Tests: covered — automation/tests/tier1/test_licensing.py, tier3/test_licensing.py, tier5/test_licensing.py, test_tier5_license_spelling.py.

### 3-device cap, device list and releasing a seat — rough
- What it does: `/devices` list on demand, release another device by opaque token, counts cached for the licence card (LicenseService.cs:391-492).
- Bugs:
  - [medium] Device list and release have no cold-start handling — one request, 35 s timeout, no retry; with the server asleep (the normal state on the free host) opening "Your devices" waits 35 s and then says "Couldn't reach the license server." The activation path retries, this one does not — LicenseService.cs:430-434, 454-459 — `using var response = await _http.PostAsJsonAsync(url, new { licenseKey = key, deviceId = DeviceIdentity.Id, });` — confidence: high.
  - [low] `ListDevicesAsync` needs `LicenseKey`; fine after activation (server returns the key), but a non-JSON error body throws into the generic catch and is reported as "Couldn't reach the license server" even though it was reached — LicenseService.cs:435, 454-458 — confidence: medium.
- UX problems:
  - A customer blocked by `device_limit_reached` on a NEW machine cannot see or release seats from that machine (the list needs an activated key locally; the message only says "already active on the maximum number of devices"). They must go to an old PC or contact support. This is the classic lockout complaint for capped licences.
- Tests: covered server-side in test_tier7_devices.py; client path thin.

### Deactivate on this PC — rough
- What it does: releases this machine's seat, then clears key/email/IsPro locally (LicenseService.cs:346-382).
- Bugs:
  - [medium] Deactivating while the server is asleep or offline leaks the seat — the release is a single un-retried POST; on failure the local key is wiped anyway, so the app can no longer release it and the user is not told. Three such deactivations (reinstalls, new PC) and the paying customer is locked out by the cap — LicenseService.cs:363-368 — `catch (Exception ex) { // Deactivating locally must still work offline. The seat is recoverable from the website or by support.` — confidence: high. (Also a 4xx/5xx reply is only logged, never checked: `Log.Info($"device seat release: HTTP {(int)response.StatusCode}")`, line 361.)
- UX problems: no confirmation of what happened to the seat ("seat released" vs "could not release, do it from another device").
- Tests: thin — grep `Deactivate` in tier3/test_licensing.py.

### 7-day trial: start, clock tampering, reinstall — rough
- What it does: trial start is the earlier of `settings.TrialStartedUtc` and an HKCU registry copy (`Software\FlowShield\Trial\StartedUtc`), so reinstall, "Delete everything" or a quarantined settings file does not restart it (DesktopApp/Models/AppSettings.cs:856-889, Models/TrialStart.cs:17-24, Services/TrialRecord.cs:24-50). `TrialDays = 7` (AppSettings.cs:847).
- Bugs:
  - [medium] A wrong clock on first launch locks a genuine new user out, and correcting the clock does not fix it — first launch with the clock ahead (say +30 days) records the start in the future in BOTH copies; once Windows syncs time, `nowUtc >= start.AddDays(-1)` is false, so the trial reads as ended and the lock screen shows on day one. The comment claims the opposite — AppSettings.cs:877-880 — `TrialStartedUtc is { } start && nowUtc >= start.AddDays(-1) && nowUtc < start.AddDays(TrialDays);` — confidence: high (logic), low frequency. Same result if the clock was far behind at first launch (start in the past -> `now >= start+7`).
  - [low] Rollback detection only covers "more than a day before the start": setting the clock back to any time inside the 7-day window keeps the trial alive indefinitely, because no last-seen high-water mark is stored (AppSettings.cs:877-880) — confidence: high. Acceptable for a $15 one-off, but the comment oversells it.
  - [low] The trial is per Windows account (HKCU + per-user settings): a new local account gets a new 7 days. Documented as accepted in TrialRecord.cs:13-14.
- UX problems: see "Trial status and trial-ended lock screen" below for what the user is shown.
- Tests: covered — grep `EnsureTrialStarted`, `IsTrialActiveAt`, `TrialRecord` in automation/tests/tier1/test_licensing.py and tier5/test_licensing.py.

### Device identity (what counts as a "device") — rough
- What it does: SHA-256 of salt + Windows MachineGuid + machine name + user name, first 128 bits; display name `MACHINE (user)` is sent with it (DesktopApp/Services/DeviceIdentity.cs:32-81).
- Bugs:
  - [medium] Renaming the PC or the Windows account, or reinstalling Windows, changes the device id and silently consumes a second seat while the old one stays taken — `parts.Add(Environment.MachineName); parts.Add(Environment.UserName);` (DeviceIdentity.cs:68-69). Combined with the leaked-seat-on-deactivate bug and the 3-seat cap this is a realistic route to "paying customer locked out" — confidence: high.
  - [low] If MachineGuid and the names are all unreadable the id degrades to a constant shared by every such machine (DeviceIdentity.cs:71-74). Rare.
- UX problems: the machine name and Windows user name leave the PC as the seat label; make sure the privacy policy names both (the project rule requires it).
- Tests: thin — test_tier7_devices.py covers the server; grep `DeviceIdentity` in tier1.

### Start with Windows — rough
- What it does: writes/removes `HKCU\...\Run\FlowShield = "<exe>" --tray`; refreshed on every installed launch; removed on uninstall (DesktopApp/Services/StartupEntry.cs:19-55, 65-71).
- Bugs:
  - [low] Failure is swallowed, so the toggle can say "on" when nothing was registered (policy-locked Run key, `ProcessPath` null) — StartupEntry.cs:41-44 — `catch (Exception ex) { Log.Error("could not update the Run key", ex); }` — confidence: medium.
  - [low] A user who disables Basalt under Task Manager > Startup apps (the `StartupApproved` value) still sees the in-app toggle on; Basalt never reads that state. Confidence: high.
- UX problems: starts hidden in the tray (`--tray`) with no first-time hint, so "did it start?" is unanswered unless the user finds the tray icon. Registry value is still named `FlowShield` (shows as "FlowShield" in some startup managers) for a product sold as Basalt.
- Tests: covered — grep `StartupEntry` / `BuildCommand` in automation/tests/tier1/test_desktop.py and tier5/test_desktop_lifecycle.py.

### flowshield:// deep links — solid
- What it does: `flowshield://activate?key=FS-…` is parsed strictly (scheme, action, Crockford key shape) and can only pre-fill a key for one confirming click; registered per user on install/update and re-checked on every installed launch; removed on uninstall (DesktopApp/Services/DeepLink.cs:25-104, Program.cs:25-29).
- Bugs: none found in the parser/registration.
- UX problems: the scheme and its display name are still `flowshield` / `URL:FlowShield` (DeepLink.cs:16, 55), so the browser prompt may say FlowShield while the customer bought Basalt. Only `activate` exists: no `flowshield://start` for automation, which Cold Turkey/Freedom users may expect.
- Tests: covered — grep `ParseActivationKey` in automation/tests/tier1/test_licensing.py.

### Single instance — solid
- What it does: per-user session mutex + named pipe; a second launch forwards its args (deep link, `--reset`) and exits before settings load (DesktopApp/Services/SingleInstance.cs:34-90, Program.cs:40-58).
- Bugs:
  - [low] If the running copy is hung, the second launch logs "didn't answer; exiting" and the user sees nothing at all — Program.cs:54-57 — confidence: high.
- UX problems: none for the normal path.
- Tests: covered — grep `SingleInstance` in automation/tests/tier5/test_desktop_lifecycle.py.

### In-app updates (check, download, apply, deferral, failure) — rough
- What it does: Velopack against the GitHub Releases feed; auto check 60 s after launch and every 24 h, background download, apply only on restart/quit and never while a sprint, break, cycle, sleep or schedule shield is active (DesktopApp/Services/UpdateService.cs:83-156, UpdateCoordinator.cs:44-93, Models/UpdatePolicy.cs:11-18).
- Bugs:
  - [high] The update feed is a hard-coded public GitHub repo that the launch plan takes private — every copy installed before the feed moves has `GithubSource(ReleaseFeed, null, false)` baked in with no token and no remote override, so when the repo goes private (planned in the go-live batch) those installs can never update again and silently report "check failed" — UpdateService.cs:21,45 — `private const string ReleaseFeed = "https://github.com/seventycookies6-design/flowshield";` — confidence: medium (depends on the order of the go-live steps; the code has no fallback).
  - [medium] `LastCheckFailed` is not on `IUpdateService`, and `UpdateCoordinator` treats failure and "up to date" the same (returns null) while stamping `_lastCheckUtc` so the next automatic try is 24 h later — a laptop that was offline 60 s after launch waits a day for its next check — UpdateCoordinator.cs:57 — `_lastCheckUtc = nowUtc; // Failures wait a day too; no repeated requests offline.` — confidence: high.
  - [low] No download progress and no size: `DownloadUpdatesAsync(update)` is called without a progress callback (UpdateService.cs:98), so a manual check on a slow line shows only "checking".
- UX problems:
  - The feed URL exposes the owner's personal GitHub handle to anyone watching traffic or reading the binary; fine for beta, odd for a paid product.
  - Deferral is correct and is a real strength, but the only message is a notification "installs the next time Basalt restarts" (UpdateCoordinator.cs:90); a tray app that is never quit can sit on a staged update for weeks.
- Tests: covered for policy — grep `UpdatePolicy`, `UpdateCoordinator`, `WhatsNew` in automation/tests/tier1/test_desktop.py; real install/update only on the VM bench (reports/vm).

### Settings > Licence card: activate / device-cap / deactivate flows (view model) — broken
- What it does: `SettingsViewModel.ActivateAsync` shows the "contacting / waking up" ladder, then one of four outcomes; the device list is loaded on expand; Deactivate clears the licence (DesktopApp/ViewModels/SettingsViewModel.cs:183-252, 339-412). Retry budget is 35 + 2 + 15 + 5 + 15 = 72 s (Services/LicenseWaitCopy.cs:42-61), which does cover a ~50 s cold start.
- Bugs:
  - [high] The device-cap rescue is a dead end on the machine that needs it — new PC, licence already on 3 devices -> Activate -> `device_limit_reached` -> the card says "Release one to activate here" and calls `LoadDevicesAsync`, but `ListDevicesAsync` reads `settings.LicenseKey`, which is only ever saved on a successful activation, so it returns "No license key to look up." and no device can be released from here — SettingsViewModel.cs:228-230 `LicenseDetailText = $"This license is on {limit} devices. Release one to activate here."; await LoadDevicesAsync(force: true);` and LicenseService.cs:422-425 `var key = settings.LicenseKey; if (string.IsNullOrWhiteSpace(key)) return new DeviceListResult(false, ..., "No license key to look up.");` — confidence: high (the typed key in `LicenseKeyInput` is never passed to the list or release calls; ReleaseDeviceAsync has the same guard at LicenseService.cs:471-473). Works only if a key from an earlier activation is still stored.
  - [high] Deactivate always claims the seat was freed — offline or with the server asleep (35 s, no retry) the release fails and is only logged, but the toast still says the seat is free; the key is then gone locally so it cannot be retried — SettingsViewModel.cs:251 — `_main.Toast("Deactivated on this device. Its seat is free for another device.");` — confidence: high.
  - [medium] Pressing Activate with both fields empty reports a network failure — `ValidateAsync` returns `LicenseResult.Failure(...)` (non-definitive) for empty input, and the view model maps every non-definitive result to the transport headline — LicenseService.cs:127-128 `return LicenseResult.Failure("Enter your license key (or the email you used at checkout).");` + SettingsViewModel.cs:219 `LicenseStatusText = "Couldn't reach the license server";` — confidence: high. The same headline is used for "The license server returned an unreadable response" and `Validation failed: <exception text>`.
  - [medium] Deactivate has no busy state and freezes the card for up to 35 s with no feedback when the server is asleep — `DeactivateAsync` never sets `IsBusy` and writes no status text (SettingsViewModel.cs:244-252); the only sign is the button going disabled (AsyncRelayCommand's own re-entry guard, Infrastructure/Mvvm.cs:69-74). Delete everything runs the same call and sits on "Deleting…" for the same 35 s — confidence: high.
  - [low] The device-cap fallback hard-codes 3 (`_main.Settings.DeviceLimit > 0 ? ... : 3`, SettingsViewModel.cs:227); fine today, wrong the day the server's limit changes and the reply omits it.
- UX problems:
  - Up to 72 s of waiting with two static lines and no progress indicator, countdown or cancel; a buyer who has just paid sees "The server is waking up. This can take up to a minute." as their first post-purchase experience. Cold Turkey/FocusMe activate offline-verifiable keys instantly.
  - The licence fields are pre-filled with the stored key in clear text (`_licenseKeyInput = main.Settings.LicenseKey`, line 28): anyone looking at the Settings page can copy the key.
  - Property and command names are still "Pro" (`IsPro`, `GetProCommand`, `OpenUpgradePage`) for a product with no tiers; harmless to users, confusing to maintainers.
- Tests: covered for copy and the wait ladder (tier1/test_licensing.py, tier3/test_licensing.py); the device-cap-on-a-new-PC path is not (grep `No license key to look up` finds no test, see Cross-cutting).

### Settings > Licence card (view) — broken
- What it does: status line, Buy button, key + email fields, Activate / Deactivate, and a "Your devices" disclosure (DesktopApp/Views/SettingsView.xaml:53-228).
- Bugs:
  - [high] The devices panel is only rendered when a licence is already active, so the device-cap message has nothing under it — on `device_limit_reached` the view model sets `IsDevicesExpanded = true`, but the whole block is inside `<StackPanel Visibility="{Binding IsPro, Converter={StaticResource BoolVis}}">` (SettingsView.xaml:133), and `IsPro` is false in exactly that case. The customer reads "Release one to activate here." and sees no list and no button — confidence: high. (Second half of the dead end described in the view-model section.)
  - [medium] Hard-coded old price: `Content="Buy Basalt — $4.99"` (SettingsView.xaml:86). See Cross-cutting for every occurrence.
  - [low] `LicenseBusyText` ("Checking…", SettingsView.xaml:123-126) is bound to the shared `IsBusy`, which Delete everything also sets (SettingsViewModel.cs:1029), so "Checking…" appears on the licence card while data is being deleted — confidence: high.
- UX problems:
  - Deactivate is a one-click, unconfirmed action sitting 8 px from Activate, while releasing someone else's device gets a two-step confirm (SettingsView.xaml:118-121 vs 181-216). Deactivating is the more destructive of the two.
  - "License key" + "Email used at checkout (optional)" does not say that EITHER is enough; the hint that email alone works only appears as an error after pressing Activate on empty fields.
  - No "Lost your key?" / "Contact support" link anywhere in Settings; the only outbound links are Terms and Privacy.
  - Activate is a ghost button that simply goes disabled for the 72 s wait; the busy signs are a small "Checking…" caption plus a headline that says "Contacting the license server…" (two wordings for one state, no spinner or progress).
  - Rail labels and group headers disagree: rail "License & devices" / "Your data" vs headers "License" / "Data" (SettingsView.xaml:24, 36 vs 54, 549).
- Tests: covered for ids and copy — grep `LicenseStatusText`, `ActivateProButton`, `DevicesToggleButton` in automation/tests/tier3/test_licensing.py; AutomationIds still say "Pro" (`GetProButton`, `ActivateProButton`).

### Settings > Focus (daily goal, breaks, shields) — rough
- What it does: goal kind + target with inline validation and a planned day off; two break lengths; Soft full-screen notice switch; Hard kill mode switch (SettingsView.xaml:231-366; SettingsViewModel.cs:431-501, 567-708, 908-950). All wired and saved on change.
- Bugs: none found in the wiring.
- UX problems:
  - "Hard kill mode — Terminate blocked apps the moment they launch — no grace period." (SettingsView.xaml:358-359) does not say which shield levels it changes, that unsaved work can be lost, or how it relates to the "A blocked app is closing" warning notification further down. It is the most dangerous switch on the page and has the least explanation.
  - Switching goal kind silently resets the target to 90 / 3 (SettingsViewModel.cs:594-599), discarding a customised number; switching back does not restore it.
  - Invalid input errors use two colours for the same kind of error: goal error is Rose (line 271), break errors are Amber (lines 311, 325).
  - No default sprint length or default shield here; those live only on Today, so "Settings" is not where a user finds them.
- Tests: covered — grep `GoalTargetInput`, `ShortBreakMinutesInput`, `HardKillModeToggle` in automation/tests/tier3/test_goals_data.py, test_breaks_schedule.py, test_blocking.py.

### Settings > App (preferences, appearance) — solid
- What it does: Start with Windows, minimise to tray on close, global hotkey Ctrl+Alt+F, theme System/Dark/Light applied live (SettingsView.xaml:369-443; SettingsViewModel.cs:416-548).
- Bugs: none found beyond the Start-with-Windows notes above.
- UX problems: British "Minimise"/"minimised" in visible copy next to American "License" everywhere else, and the control's own accessible name is "Minimize to tray on close" (SettingsView.xaml:393 vs 395). The hotkey is fixed; competitors let you choose it.
- Tests: covered — grep `StartWithWindowsToggle`, `ThemeDarkRadio`, `GlobalHotkeyToggle` in automation/tests/tier3/test_shell.py and tier5/test_keyboard_notifications.py.

### Settings > Notifications — solid
- What it does: master switch plus nine per-kind switches, each persisted in `NotificationKinds`; children disable when the master is off (SettingsView.xaml:446-545; SettingsViewModel.cs:825-899, 952-960).
- Bugs: none found.
- UX problems: a flat list of nine identical switches with no grouping (sprint / schedule / app / account); no "send a test notification".
- Tests: covered — grep `NotifyUpdateReadyToggle`, `NotificationsToggle` in automation/tests/tier5/test_keyboard_notifications.py.

### Settings > Data (journal export, export everything, delete everything) — rough
- What it does: date-ranged CSV/Markdown journal export; full JSON export without the licence key; Delete everything with a confirm dialog, seat release and relaunch to first run (SettingsView.xaml:548-650; SettingsViewModel.cs:712-820, 982-1054).
- Bugs:
  - [medium] Delete everything is only blocked by a running sprint, not by the other shields the updater respects — during a break in a study cycle, an enforcing sleep window or a scheduled block, Delete everything wipes settings and relaunches as a fresh install, which drops that shield; `RestartForUpdate` uses `_main.CanApplyUpdate` for exactly this reason — SettingsViewModel.cs:41 — `DeleteEverythingCommand = new AsyncRelayCommand(DeleteEverythingAsync, () => !IsBusy && !_main.IsSprintRunning);` — confidence: medium (not checked whether sleep blocking guards itself elsewhere).
  - [low] The export file is still named `flowshield-data-<date>.json` (SettingsViewModel.cs:986) in a product called Basalt.
  - [low] No check that From <= To in the journal export; the count line just reads "0 sprints in this range" (SettingsViewModel.cs:757-764).
- UX problems:
  - Privacy copy names GitHub as the update host and says "Automatic update checks can be turned off in Settings" on the Settings page itself (SettingsView.xaml:616); both need rewriting when the feed moves.
  - Export has no import: "Export everything" cannot be restored, so it is not a backup, and nothing says so. After a settings reset (see persistence) there is no way back.
- Tests: covered — grep `ExportDataButton`, `DeleteEverythingButton`, `WhatLeavesText` in automation/tests/tier1/test_settings_privacy.py and tier5/test_settings_safety.py, test_claims_privacy.py.

### Settings > About (updates card, advanced, diagnostics) — rough
- What it does: version, auto-check switch, Check for updates, Restart to update with a deferral line; Advanced has the licence server URL, settings path, terms acceptance line, Terms/Privacy links, "Show the welcome again" and "Open diagnostic log" (SettingsView.xaml:653-749; SettingsViewModel.cs:66-147, 550-563, 962).
- Bugs:
  - [low] The "License server" URL box (`DevOnlyFields`, SettingsView.xaml:701-712) is collapsed unless the app is launched with `--dev` (Views/SettingsView.xaml.cs:29-31), so customers do not see it; with `--dev` or `--server=` anyone can point validation at their own server, and the value then persists in settings.json — confidence: high. See Cross-cutting.
- UX problems:
  - No "last checked" time and no download progress on the Updates card; a manual check shows "Checking for updates…" until the whole download finishes.
  - The diagnostics story is one button that opens a raw log file in whatever handles `.log`; no "copy diagnostics", no version/OS summary, no support address to send it to.
  - The settings path is shown twice (Your data card and Advanced, SettingsView.xaml:609-611 and 708-711).
  - The comment at SettingsView.xaml:45-49 still describes two/three adaptive columns, but every group is `MaxColumns="1"`: `AdaptiveColumns` is now an expensive StackPanel (redesign leftover).
- Tests: covered for copy — grep `UpdateStatusText`, `CheckForUpdatesButton`, `OpenLogButton`, `ShowFirstRunButton` in automation/tests/tier3/test_shell.py and tier5/test_desktop_lifecycle.py.

### Trial status and the trial-ended lock screen (buying, activating when locked) — broken
- What it does: during the trial the licence card reads "Free trial, N days left" and one tray notice fires on the last day; when access ends a scrim + raised card covers every page with a Buy button, one key field and Activate; it waits for a running sprint, break or journal prompt to finish (DesktopApp/MainWindow.xaml:209-278; ViewModels/MainViewModel.cs:172-181, 501-512, 589-600, 659-670).
- Bugs:
  - [high] The Buy button opens a site that is offline, at a URL frozen into every user's settings file — Buy calls `Settings.WebsiteUrl + "/index.html#pricing"` (MainViewModel.cs:972-977) and `WebsiteUrl` is a persisted setting whose default is `"https://seventycookies6-design.github.io/flowshield"` (Models/AppSettings.cs:737). The project's own rules say that GitHub Pages site is offline on purpose and moves host before launch; because the value is serialized into settings.json on the first save, changing the default in a later build does not change it for anyone who has already run the app. Same for Terms/Privacy links (Models/LegalTerms.cs:44-48) and the crash dialog's hard-coded support URL (Views/FriendlyErrorDialog.xaml.cs:14) — confidence: high.
  - [high] Same freeze for the licence server: `LicenseServerUrl` is a persisted setting defaulting to `"https://flowshield-license-server.onrender.com"` (AppSettings.cs:735). The go-live plan replaces the sleeping host; every install that ran before that keeps validating against the old address, with no migration in the code (grep finds the two URLs only at those lines) — a paying customer cannot activate or is shown "Couldn't reach the license server" — confidence: high on the mechanism.
  - [high] Device-cap dead end is worst here — the lock screen shows only `LicenseDetailText` ("This license is on 3 devices. Release one to activate here.", MainWindow.xaml:271-274) and covers Settings, so there is no device list at all; see the Licence card sections.
  - [medium] No way to activate by email once locked — the lock screen has a key field only (MainWindow.xaml:249-266); the email field is on the Settings page it covers ("nothing behind this can be operated", MainWindow.xaml:210-212). A buyer who lost the key email cannot use the documented email route — confidence: high.
  - [medium] The honest "waking up" copy never reaches the lock screen — `ActivateAsync` reports progress into `LicenseStatusText`, but the lock screen binds only `IsBusy` ("Checking…") and `LicenseDetailText`, which is blanked for the wait (MainWindow.xaml:267-274; SettingsViewModel.cs:191-192). A just-paid customer watches a static "Checking…" for up to 72 s. On failure the headline ("Not activated" / "Couldn't reach…") is also missing; only the detail line shows — confidence: high.
  - [medium] Old price in four user-visible places on this path: rail button `Content="Buy Basalt — $4.99"` (MainWindow.xaml:75), lock paragraph `"Buy Basalt once for $4.99 to keep using it. ..."` (MainViewModel.cs:502), last-day notification `"Buy Basalt once for $4.99 to keep it — no subscription."` (MainViewModel.cs:665), Settings card (SettingsView.xaml:86).
  - [low] The last-day notice says "Your free trial ends tomorrow" whenever `TrialDaysLeft <= 1`, i.e. any time in the final 24 h, including when it ends in an hour (MainViewModel.cs:661-664).
- UX problems:
  - Buying is a browser hand-off with a toast ("Opened the Basalt store page in your browser.") shown even if nothing opened; there is no in-app explanation of what happens next (key by email, click the link, or paste here).
  - While locked the user cannot export their data, open the log, read the terms or reach support: "Nothing is deleted" is true, but the records are unreachable until they pay. Cold Turkey and Freedom degrade to a limited free mode instead.
  - The lock screen's Buy button carries no price while the rail's and the Settings one do; three Buy buttons, three wordings.
  - No reminder of the trial during days 1-6 other than the Settings card: the end arrives as one tray notice and then a wall.
- Tests: covered for copy and visibility — grep `TrialEndedPanel`, `LockActivateButton`, `TrialEndedText` in automation/tests/tier3/test_licensing.py and tier5/test_licensing.py. Nothing exercises the lock screen with a slow or capped server.

### Terms acceptance gate — solid
- What it does: a top-most panel at startup until the current `LegalTerms.Version` is accepted; acceptance version + time are stored and shown in Settings > Advanced; a new terms version re-shows it; first run opens only after it (MainWindow.xaml:512-557; MainViewModel.cs:207-254; Models/LegalTerms.cs:20-48; App.xaml.cs:176).
- Bugs: none found in the gate itself. (Its two "Read…" links depend on the frozen `WebsiteUrl`, see above: a user asked to agree to terms they cannot open is a legal-exposure item.)
- UX problems: no Decline/Quit button, only the sentence "If you don't agree, close Basalt and uninstall it" while closing the window minimises to tray by default. Still uses the capital eyebrow ("BEFORE YOU START") and plain `Card` that the redesign removed from first run and the lock screen (MainWindow.xaml:520-523).
- Tests: covered — grep `TermsGatePanel`, `AcceptTermsButton`, `TermsAcceptedText` in automation/tests/tier3/test_shell.py and tier5/test_claims_privacy.py.

### Three-step first run — rough
- What it does: step 1 pick apps (suggestions found on this PC pre-ticked, browsers never), step 2 shield (Firm default), step 3 length 25/45 + Start with Windows + trial line; Skip at any step; marked done as soon as it is shown; re-openable from Settings > Advanced; never shown to an existing user, over the lock screen or over a resumed sprint (DesktopApp/ViewModels/FirstRunViewModel.cs:142-257; Models/FirstRunPolicy.cs:29-46; MainWindow.xaml:280-479).
- Bugs:
  - [medium] Re-running the welcome overwrites the user's sprint length — `Show()` falls back to 25 when the current length is not 25 or 45, and `Finish` writes that back: a user on a 30- or 50-minute default who opens "Show the welcome again" and presses Finish is silently moved to 25 — FirstRunViewModel.cs:165 `Minutes = FirstRunPolicy.SprintLengths.Contains(_main.Today.SelectedMinutes) ? _main.Today.SelectedMinutes : 25;` and :247 `_main.Today.SelectedMinutes = Minutes;` — confidence: high.
  - [low] Finishing before discovery returns adds nothing — `Show()` clears the rows and loads the app list on a background task (FirstRunViewModel.cs:169-189); a quick Next, Next, Start in the first second or two starts a first sprint with an empty blocklist, the exact thing the welcome exists to prevent. There is no loading state on the empty list — confidence: medium.
  - [low] "Start my first sprint" does nothing visible if the sprint cannot start — `if (startSprint && _main.Today.StartCommand.CanExecute(null))` (FirstRunViewModel.cs:256) closes the welcome either way with no message.
- UX problems:
  - Next is always enabled: zero apps ticked gives no warning that the sprint will block nothing.
  - Every suggested app found on the PC is pre-ticked and the default shield is Firm, so the very first click on "Start my first sprint" can close Discord/Spotify/Steam mid-use. The copy says "ticked for you to confirm" but nothing counts or lists what will be closed on step 3.
  - Skip leaves no trace of where to finish setup later; "Show the welcome again" is buried under Settings > About > Advanced.
  - No websites step although website blocking exists; only 25 and 45 minutes although Today offers custom lengths.
  - `CheckedCount` is raised and logged but shown nowhere (no "5 apps selected").
- Tests: covered — grep `FirstRunPanel`, `FirstRunNextButton`, `ShouldShow`, `PreTicked` in automation/tests/tier1/test_desktop.py, tier3/test_shell.py, tier5/test_desktop_lifecycle.py.

### Activation link confirmation prompt (flowshield:// in the app) — rough
- What it does: a link at launch or from a second launch pre-fills the key and shows "Activate this license?" above the lock screen; Activate runs the normal activation (MainViewModel.cs:258-309; MainWindow.xaml:481-510; App.xaml.cs:205-217).
- Bugs: none found.
- UX problems: after Confirm the prompt closes and the result appears on the Settings page (or as one detail line under the lock screen), with the same silent 72 s wait. The panel still has the pre-redesign capital eyebrow "FROM YOUR PURCHASE" and unraised `Card` (MainWindow.xaml:488-491).
- Tests: covered — grep `ConfirmActivationButton`, `ActivationLinkKey` in automation/tests/tier3/test_licensing.py.

### Diagnostics and logs — rough
- What it does: an append-only daily text log in `%APPDATA%\FlowShield\logs\flowshield-<date>.log`; "Open diagnostic log" opens the file; unhandled UI exceptions show a friendly dialog (DesktopApp/Services/Log.cs:10-47; SettingsViewModel.cs:962; App.xaml.cs:243-248).
- Bugs:
  - [low] No retention: one file per day forever, never pruned (Log.cs:25) — confidence: high.
  - [low] The file name is fixed at first use (`_path ??= Init()`), so a tray app left running writes weeks of entries into the file named for its start day, and "Open diagnostic log" opens that one (Log.cs:15) — confidence: high.
  - [low] Exceptions are logged as type + message only, no stack trace (Log.cs:32-33), which makes field reports like the corrupt-settings ones hard to diagnose.
- UX problems: nothing tells the user what is in the log or how to send it; no support address in the app outside the crash dialog. Every toast is logged, including device names.
- Tests: thin — grep `OpenLogButton` in automation/tests/tier3/test_shell.py; no test of log content or retention.

## Cross-cutting observations

**Where the price is hard-coded ($4.99; planned $14.99).** There is no single constant. In the Windows app:
- DesktopApp/MainWindow.xaml:75 — `Content="Buy Basalt — $4.99"` (nav rail Buy)
- DesktopApp/Views/SettingsView.xaml:86 — `Content="Buy Basalt — $4.99"` (licence card Buy)
- DesktopApp/ViewModels/MainViewModel.cs:502 — `"Buy Basalt once for $4.99 to keep using it. ..."` (lock screen paragraph; the doc comment at :494 quotes it too)
- DesktopApp/ViewModels/MainViewModel.cs:665 — `"Buy Basalt once for $4.99 to keep it — no subscription."` (last-day notification)
- DesktopApp/Views/SleepBlockingView.xaml:23 — `Text="Buy Basalt once for $4.99 to keep your nightly shield."`
Outside the app the same figure is in Website/index.html, Website/changelog.html, tools/setup_stripe_store.js, automation/make_report.py, README.md, SELLING.md, STRIPE_SETUP.md, LEGAL_CHECKLIST.md, LAUNCH_FEATURE_CHECKLIST.md, DESIGN_SYSTEM.md, and it is pinned by tests in automation/tests/tier1/test_tooling.py, tier3/test_licensing.py, tier5/test_licensing.py, tier5/test_claims_privacy.py and tier5/test_design_controls.py. A price change is a five-string app edit plus the site, the Stripe product and those tests; one `Pricing.Display` constant would make it one. A price shown in the app that differs from the checkout price is a false-claim risk under the project's own legal rules.

**Endpoints are persisted user settings, not build constants.** `LicenseServerUrl` and `WebsiteUrl` (Models/AppSettings.cs:735, 737) are written into every settings.json on first save. The launch plan moves both hosts. Without a migration (or moving them out of settings), everyone who ran a beta build keeps the old addresses for activation, the Buy button, Terms/Privacy and support. The update feed has the mirror-image problem: it is a constant (Services/UpdateService.cs:21), so old builds can only ever look at the GitHub repo that is due to go private. These three together are the biggest launch risk in this subsystem.

**Start with Windows outlives the settings that describe it.** Nothing but the Settings toggle and the uninstaller ever removes the Run value (callers: App.xaml.cs:98, StartupEntry.cs:69, SettingsViewModel.cs:425). After Delete everything or a quarantined settings file, the fresh settings say `StartWithWindows = false` (toggle off) while Windows still launches Basalt at sign-in.

**Failure paths are untested.** No test loads a damaged, truncated, foreign-user or newer-format settings.json (grep `corrupt` / `Quarantine` in automation/tests finds only licence-key checksum tests and the settings guard's own helper). The device-cap test only asserts that the string "Release one to activate here" exists in the source (automation/tests/tier5/test_licensing.py:709-722), which is how a branch that cannot work passes CI. Nothing tests Deactivate with the server unreachable, or the lock screen with a slow server.

**The licence design leans entirely on a server that sleeps.** Activation (72 s worst case), device list, release and deactivate all need a live round trip; only activation retries. An offline-verifiable signed key would remove the wait from the first paid experience; short of that, the list/release/deactivate calls should share activation's retry ladder and tell the truth when they fail.

**Redesign (November) leftovers in this subsystem.**
- Orphaned view-model members with no XAML binding: `SettingsViewModel.IsTrial`, `TrialDaysLeft` (the removed big "days left" number, SettingsViewModel.cs:166-171) and `UpdatesSupported` (:100).
- Stale comment vs markup: SettingsView.xaml:45-49 describes two/three adaptive columns; all six groups use `MaxColumns="1"`.
- Half-migrated overlays: first run and the lock screen moved to `CardRaised` + sentence case; the terms gate and the activation prompt still use `Card` + capital `Eyebrow` (MainWindow.xaml:488-491, 520-523).
- Duplicated content: the settings path appears on the Your data card and again in Advanced; "Checking…" duplicates the status headline.
- Naming left from earlier product shapes: `IsPro`, `GetProCommand`, `OpenUpgradePage`, AutomationIds `GetProButton` / `ActivateProButton` / `GetProNavButton`; "subscription" fallback copy in LicenseService.cs:247-248; `flowshield-data-*.json`, `flowshield-*.log`, Run value and URL scheme named FlowShield in a product sold as Basalt. The internal names are deliberate (documented in TrialRecord.cs:16-17); the user-visible ones (export file name, browser prompt, startup list) are not.
- Mixed spelling in visible copy: "Minimise"/"minimised" beside "License", "Initialise" in code.

**Dev surface in a shipped page.** The licence-server URL box is hidden unless the app is started with `--dev` (Views/SettingsView.xaml.cs:29-31, App.xaml.cs:73-77), so normal customers do not see it; anyone who reads the docs can add `--dev` or `--server=` and point validation at a server of their own. Accepted for a $15 product, but it should be a conscious decision, and `--server=` currently persists into settings.json for good.

## Strengths to protect
- Transport failure is never a verdict: an unreachable server cannot downgrade a paid install (`LicenseResult.Failure`, `Definitive`, LicenseService.cs:26-27, 322), and the wait copy is honest about a cold start.
- Shield-safe lifecycle: updates, restart, Delete everything, the lock screen and the trial notice all wait for a running sprint; Velopack hooks run before anything else; one instance per user with argument hand-over (Program.cs, UpdatePolicy.CanApply, MainViewModel.RefreshAccess).
- Deep links can only pre-fill a strictly-shaped key for one confirming click; nothing activates or changes from a web page (DeepLink.cs:25-43).
- Trial start is mirrored outside settings and the earlier date wins, so reinstall, Delete everything and a quarantined file do not hand out a new trial (TrialStart.cs, TrialRecord.cs).
- Settings writes are temp-then-replace, coalesced, DPAPI-protected and always made from a cloned snapshot on one thread (SettingsService.cs:149-180; LicenseService.MutateAndSave) — the right skeleton; it needs a backup copy, a flush, and a narrower definition of "corrupt".
- Every Settings control is wired and saved on change with inline validation; privacy copy on the Your data card states exactly what leaves the PC, and the device id is a salted hash.
