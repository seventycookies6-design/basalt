# Windows 11 built-in focus tools (Focus Sessions, Focus / Do Not Disturb, Family Safety)

Checked 2026-11-18. "Unverified" means I could not confirm it from a page I read today. Reddit and the
Microsoft Store listing were not readable by my tools (see Confidence and gaps), so user opinion here comes
from Microsoft's own forums, Hacker News and the tech press.

## Snapshot

- **What it is:** a focus timer in the Windows Clock app (Focus Sessions) joined to the system Focus mode, which turns on Do Not Disturb and hides taskbar badges and flashing. It blocks nothing.
- **Who uses it:** anyone on Windows 11 who finds it, mostly through the Focus button under the taskbar calendar; students and people who already use Microsoft To Do or Spotify get the most from it.
- **Price:** free, already installed. Family Safety (the "free blocker" people try) is also free, and its Windows app was deprecated this month.

## Pricing

| Item | Cost | Account or version requirement |
| --- | --- | --- |
| Focus Sessions (Clock app) and Focus mode | Free with Windows 11 | No account for the timer itself. Focus needs the Clock app; if it was uninstalled it must be reinstalled from the Store (Microsoft support page). |
| To Do task list in a session | Free | Microsoft account "to sync" (Microsoft tips page). To Do app installed. |
| Spotify in a session | Free feature | Spotify account. Whether Spotify Premium is needed for playback control: **unverified**. |
| Streak and daily progress | Free | Stored locally in an SQLite file in the Clock app's package folder; not synced, not exported (Tech Community reply Jan 2026; NinjaOne Apr 2026). |
| Windows edition | No edition limit found | **Unverified** that Home and Pro are identical. Also back-ported to Windows 10, whose support ended 14 Oct 2025. |
| Family Safety app and game limits | Free | Every person needs a Microsoft account in a family group, signed in on the PC. Any paid tier: **unverified**. |

What changed recently:

- **June 2026, Clock 11.2605.9.0** (Insider, then Beta and Release Preview on 24 June): the daily goal can be turned **Off**, completed tasks no longer clutter the session list, a rounding bug that showed "49 minutes instead of 50" was fixed, and several screen-reader and High Contrast fixes landed. Whether this has reached every stable PC: **unverified**.
- **April 2026, leaked redesign** (Windows Latest hands-on): a new Focus page with an Insights page, a Focus Score, a post-session reflection scale (Deep focus to Distracted), "auto-pause when focus fades", on-device AI that suggests task steps, and Canvas/Moodle assignment links. Many parts were placeholders and there is **no release date**. Nothing in it blocks apps.
- **November 2026:** Microsoft's deprecated-features list says the Family Safety app for Windows "is deprecated and is planned for removal"; the features stay reachable from the web portal and the phone app.

## Feature checklist

| Feature | Answer | Note |
| --- | --- | --- |
| Blocks desktop apps | No | Focus only silences notifications, badges and flashing. Family Safety can cap an app's daily time, but for a managed family member. |
| Blocks games / launchers | No | Same. Family Safety "app and game limits" is the only route, and it is a parental control. |
| Blocks websites (and how: extension, hosts file, VPN/proxy, driver) | No | None in Focus. Family Safety filters sites in Edge only and blocks other browsers for the managed account. |
| Allowlist mode (block everything except) | No | Do Not Disturb has a priority-notifications list, which is an allowlist for notifications, not apps. |
| Per-app or per-site time budgets / daily limits | Partial | Only through Family Safety, per app or game. Microsoft: time limits do not apply to websites. |
| Recurring schedules | Partial | Do Not Disturb can turn on at set hours. Focus Sessions cannot be scheduled (NinjaOne). Family Safety has per-day schedules. |
| Strictness levels / locked mode that cannot be ended early | No | Any session can be ended early from the timer or the notification centre. |
| Bypass resistance (Task Manager, uninstall, clock change, safe mode) | No | Nothing to bypass. Family Safety enforcement was reported failing in June 2026. |
| Escape hatch (password, random text, delay) | No | Not applicable. Family Safety uses a parent's approval. |
| Focus timer / Pomodoro | Yes | Countdown set with up/down arrows. Fixed steps: 5 minutes under half an hour, 15 above (step sizes from older sources; range **unverified**). |
| Breaks and cycles | Partial | Breaks are inserted automatically from the total length, or skipped. Break length 5/10/15 minutes (2021 source; **unverified** today). No custom cycle. |
| Task list / intention per session | Partial | Microsoft To Do tasks only. Users say My Day cannot be chosen and syncing is slow. |
| Stats / history | Partial | Daily progress: yesterday, today, streak. No history view. An Insights page is leaked, not shipped. |
| Streaks, goals or gamification | Yes | Daily goal and a day streak. The goal can be turned off since the June 2026 build. |
| Journal / notes / export | No | No notes, no export. Reflection rating is leaked, not shipped. |
| Sleep or bedtime blocking | No | Do Not Disturb hours can cover the night, but nothing is blocked. |
| First-run onboarding quality | Partial | A "Get started" card in the Clock app; no guided setup. Quality judgement **unverified** (not run today). |
| Tray / hotkeys / quick start | Yes | Win+N, pick minutes, press Focus. Also Settings > System > Focus. No dedicated global hotkey found. |
| Notifications | Yes | Toast and sound when a focus period or break ends. |
| Dark / light themes | Yes | App theme setting; follows Windows. |
| Accessibility (keyboard, screen reader) | Yes | Microsoft ships regular fixes (June 2026: double announcements, lost keyboard focus, High Contrast). |
| Languages | Unknown | Follows the Windows display language; count **unverified**. |
| Sync across devices / account required | No | Session data is local. Only To Do tasks sync, with a Microsoft account. |
| Platforms (Windows, Mac, iOS, Android, browser extensions) | Windows only | Windows 11 (and Windows 10). No phone companion for Focus Sessions. |
| Needs admin rights / installs a service or driver | No | Part of Windows; the Clock app updates through the Store. |
| Signed installer / trust signals | Yes | Ships with Windows. This is the strongest trust signal there is. |
| Privacy posture (what leaves the machine) | Partial | Session data stays local. To Do and Spotify use send data to those services. Windows diagnostic data: **unverified**. |
| Support and update cadence | Partial | Insider notes show Clock updates in June and July 2026, but Spotify sign-in stayed broken about three months in 2023. |

## What users value

1. **It is already there and one click away.** A Windows Latest writer says they use it daily, started from the notification centre with the mini timer on screen (Apr 2026). <https://www.windowslatest.com/2026/04/29/new-clock-app-focus-sessions/>
2. **It hides notification dots, which plain Do Not Disturb does not.** Jordan Myers: with Focus on, "all notification dots and cards disappear", including Discord and Slack badges (May 2025; read on a mirror, original outlet probably How-To Geek, **unverified**). <https://cuwffoz.pages.dev/posts/windows-11-s-pomodoro-timer-helps-with-my-productivity-but-it-s-not-perfect>
3. **System authority.** Same author: being part of Windows, it "has permission to do things that browser timers can't", and it cannot get lost in a browser tab.
4. **Breaks stay quiet too.** Same author values that notifications stay hidden during breaks, so a break does not turn into catching up on messages.
5. **Nothing is blocked, and some people want that.** Same author likes that apps stay usable for research while the clock runs. This is the argument for Basalt's Soft strength.
6. **Music that starts with the session.** Microsoft sells it as playlists that start with the timer; the size of the outcry when it broke shows people used it (Windows Latest, May 2023). <https://www.windowslatest.com/2023/05/01/windows-11s-flagship-spotify-integration-broken-for-three-months/>
7. **Daily progress and the streak matter to people.** A user asked Microsoft where the per-day and "streak" data is stored so they could keep it (Oct 2024). <https://techcommunity.microsoft.com/discussions/windows11/clock-app---daily-progress-and-streak-data-storage/4277305>
8. **Tech press goodwill.** TechRadar called it "incredibly useful" and a Tom's Guide columnist uses it to stay on task. Both seen only as search excerpts; article bodies would not load, so treat as **unverified** wording.

I found no source where a user praises the To Do integration; that point is not included for that reason.

## What users complain about

1. **No real blocking.** Microsoft's own description lists only Do Not Disturb, badges and flashing. Nothing stops you opening Steam or Discord. <https://support.microsoft.com/topic/cbcc9ddb-8164-43fa-8919-b9a2af072382>
2. **Rigid lengths.** ChristopherLewis (Jul 2026) says it lacks simple Pomodoro settings and cannot do a 50-minute countdown. The reply: "Use a third-party timer instead of the system's focus mode". <https://techcommunity.microsoft.com/discussions/windows11/windows-11-how-does-the-built-in-focus-mode-timer-function/4536701>
3. **Rigid breaks.** HotCakeX (Aug 2021): "I want to specify every X minutes the break happens". Still the same model today. <https://techcommunity.microsoft.com/t5/windows-insider-program/windows-11-focus-sessions-feedbacks/m-p/2669788>
4. **Buggy and missing basics.** Hacker News user pharke rewrote it for himself after finding it "buggy and lacking some features I wanted (like a pause button!)" (Nov 2022). <https://news.ycombinator.com/item?id=33583063>
5. **To Do integration is the weakest part.** SLarson1: "in reality it's just a cluttered timer" (Feb 2024). PMA1633 on not being able to pick My Day: "Absolute MADNESS this isn't an option!!" (Mar 2026). Still being requested in July 2026. Myers calls it "shockingly poor". <https://techcommunity.microsoft.com/discussions/to-doinsiders_windows/clock-app-windows-10-not-able-to-see-my-day-task-list/4025942>
6. **Spotify keeps breaking.** Sign-in was a blank panel from late February to mid-May 2023 because of an expired certificate (Windows Latest, TweakTown). A July 2025 report on Microsoft Q&A, "nothing happens" after agreeing, has no confirmed fix. <https://learn.microsoft.com/en-us/answers/a/12137912>
7. **Hidden, and seen as clutter by some.** Myers found it only by opening the taskbar calendar. Holaway (Mar 2025): "just another way for them to push 'productivity features' nobody asked for." <https://techcommunity.microsoft.com/discussions/windows11/clock-app-needs-update-on-windows-11/4391366>
8. **Your data is stuck.** No history view, no export, no sync; the storage question in point 7 above waited 15 months for an answer. NinjaOne: the data "isn't synced to the cloud".
9. **Ending and Do Not Disturb are confusing.** Pause alone does not end a session and can leave quiet mode on (NinjaOne). A Sept 2026 thread about Do Not Disturb changing state by itself was answered with "Check whether you are starting Focus sessions". <https://techcommunity.microsoft.com/discussions/windows11/why-does-windows-11-keep-turning-off-do-not-disturb-after-every-restart/4559165>
10. **Neglect.** Windows Latest: the current Focus page "hasn't received any major UI updates for quite some time". Microsoft's own July 2026 notes fix tasks that "disappear upon completion".

Not confirmed: "timer stops after sleep" appears only in a generic fix-it article with no user reports; "streak resets" and "sessions not counted" had no thread I could find beyond the rounding bug Microsoft fixed.

What people install instead (from the August 2026 Zapier round-up; it never mentions the built-in tools): Cold Turkey Blocker ($45 one-time Pro, Windows and Mac), Freedom ($8.99 a month or $199 lifetime), LeechBlock NG (free browser extension). Zapier's test for a blocker is that it should be "annoying (at the very least) to disable", which Focus Sessions is not.

## Polish

**How a session starts.** Three entry points: Win+N and the Focus row under the calendar (minus, minutes, plus, Focus button); Settings > System > Focus; or the Clock app's Focus sessions page with a time spinner, a "skip breaks" tick box, the task list, the Spotify card and a Daily progress card. One press starts it.

**While it runs.** A small always-on-top timer appears (expandable to the full Clock view). Do Not Disturb switches on, taskbar badges and flashing are hidden. Each of those four behaviours is a toggle in Settings > System > Focus.

**How it ends.** A toast and a sound. Notifications that arrived during the session wait in the notification centre. If Do Not Disturb was already on, it stays on. Nothing asks what you did, nothing is logged for you to read back later.

**Look and feel.** Standard WinUI: Mica window background, rounded cards, Segoe UI Variable, Segoe Fluent icons, the user's accent colour on the progress ring, light and dark with the system. (From prior knowledge of the app, not re-inspected today.)

What "feels native on Windows 11" means concretely for Basalt (WPF):

- **Follow the system theme and accent colour.** WPF's Fluent theme (`ThemeMode="System"`, .NET 9 and later) gives Windows 11 control shapes, light/dark and accent support. Use it as a floor for stock controls only where it agrees with `DESIGN_SYSTEM.md`.
- **Window chrome:** rounded 8px window corners and the system backdrop (Mica) on the main window; plain solid surfaces inside cards. Specific values **unverified** against Microsoft's current spec today.
- **Type:** Segoe UI Variable at the Windows type ramp sizes, sentence case, no all-caps labels.
- **Taskbar progress:** show sprint progress on the taskbar button (`TaskbarItemInfo.ProgressValue`), paused state in yellow. Windows' own timer does not do this, so it is a small place to be better.
- **Real toasts** with an app name and icon in the notification centre, and action buttons (Start break, Skip).
- **A compact always-on-top timer** like the system one, since that is the habit Focus Sessions users already have.
- **Respect Focus state:** when Windows Focus is active, an app that pops unrelated windows feels foreign.

## Lessons for Basalt

**Should Basalt turn on Do Not Disturb during a sprint?** It would be the single most "native" thing to do, but there is **no supported way for an ordinary app to do it today**:

- `Windows.UI.Shell.FocusSessionManager` lets any app **read** state (`IsFocusActive`, `IsFocusActiveChanged`).
- **Starting or ending** a session (`TryStartFocusSession`, `DeactivateFocus`) is a Limited Access Feature. Microsoft: "You must obtain approval and an unlock token before using them."
- Do Not Disturb has no public on/off API. The registry and quiet-hours tricks in blog posts are undocumented and change between builds. Do not ship them.
- Whether an unpackaged WPF app can call the read-only API, or use an unlock token without package identity: **unverified**, needs a test on the VM bench.

Worth copying or integrating:

1. **Read Windows Focus, never fight it.** If Focus is active, say so in Basalt; if it is not, offer a one-click "Open Windows Focus settings" (`ms-settings:quiethours`) at sprint start. Apply for the Limited Access token in parallel (a free form; the decision to apply is the owners').
2. **Make Basalt's own alerts survive Do Not Disturb.** A user running Windows Focus alongside a sprint will not see ordinary toasts. Sprint-end and break-end must also show in the app, the tray and the compact timer; consider the toast `urgent` scenario, which the user can allow through.
3. **One-press start plus a compact timer.** Match the two-second start from the notification centre: tray click, last template, go.
4. **Free lengths and a pause.** Any minute value, user-set break rule, visible pause. These are the most repeated requests against the built-in timer, and Basalt already has templates and cycles to show off.
5. **Quiet breaks.** People value that the break is protected too. Basalt's break state should keep its notices calm.
6. **Keep the goal optional.** Microsoft just added "Off" to the daily goal. Basalt's momentum score that decays instead of resetting is a better answer to streak anxiety; say that plainly.

Do not copy:

- **Third-party account integrations (Spotify, To Do).** They are the most complained-about parts, broke for months, and each needs an account. They would also break Basalt's "no account, nothing leaves the machine" promise.
- **Breaks derived from total length.** Users want to choose the rhythm.
- **AI coaching and a "focus score" from on-device models.** Microsoft is heading there with far more resources; it is unshipped, hardware-gated, and not what a blocker buyer pays for.
- **Dependence on another app or a sign-in to start.** Focus fails if the Clock app is missing or a linked service will not answer.

The three clearest reasons a Focus Sessions user upgrades to a paid app:

1. **It actually stops the distraction.** Silencing Discord's badge is not the same as closing Discord. Firm and Sealed have no free equivalent in Windows.
2. **It fits their rhythm.** 50/10, custom cycles, schedules, a bedtime window, profiles.
3. **Their record is theirs.** History, weekly stats, a journal line per sprint and export, instead of "yesterday, today, streak" in a hidden database.

Risk to watch: if the leaked redesign ships in 2027, reason 3 narrows (insights, reflection). Reason 1 does not. Lead the pitch with blocking.

## Sources

All checked 2026-11-18.

- Microsoft support, Focus: <https://support.microsoft.com/topic/cbcc9ddb-8164-43fa-8919-b9a2af072382>
- Microsoft tips, Focus Sessions: <https://www.microsoft.com/en-us/windows/tips/focus-sessions>
- Clock app Insider release notes (June and July 2026): <https://learn.microsoft.com/en-us/windows-insider/release-notes/apps/clock>
- Windows Latest, leaked Focus redesign (29 Apr 2026): <https://www.windowslatest.com/2026/04/29/new-clock-app-focus-sessions/>
- FocusSessionManager API reference: <https://learn.microsoft.com/en-us/uwp/api/windows.ui.shell.focussessionmanager>
- Detect and react to focus session state (updated Oct 2026): <https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/applifecycle/focus-session>
- Toast schema, `scenario` attribute: <https://learn.microsoft.com/en-us/uwp/schemas/tiles/toastschema/element-toast>
- WPF Fluent theme (.NET 9): <https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net90>
- Deprecated Windows features (Family Safety app, Nov 2026): <https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features>
- Family Safety, set app and game limits: <https://support.microsoft.com/en-us/account-billing/set-app-and-game-limits-a45e2d2d-4b55-a320-c8e5-daf610447a05>
- Family Safety limits not enforced (Jun 2026): <https://learn.microsoft.com/en-us/answers/questions/5917828/family-safety-no-longer-limiting-childs-time-and-s>
- Family Safety deprecation coverage (10 Nov 2026, Japanese): <https://forest.watch.impress.co.jp/docs/news/2155147.html>
- Tech Community, timer cannot do 50 minutes (Jul 2026): <https://techcommunity.microsoft.com/discussions/windows11/windows-11-how-does-the-built-in-focus-mode-timer-function/4536701>
- Tech Community, Focus Sessions feedback (Aug 2021): <https://techcommunity.microsoft.com/t5/windows-insider-program/windows-11-focus-sessions-feedbacks/m-p/2669788>
- Tech Community, To Do "My Day" in Focus Sessions (2024 to 2026): <https://techcommunity.microsoft.com/discussions/to-doinsiders_windows/clock-app-windows-10-not-able-to-see-my-day-task-list/4025942>
- Tech Community, where streak data is stored (Oct 2024, answered Jan 2026): <https://techcommunity.microsoft.com/discussions/windows11/clock-app---daily-progress-and-streak-data-storage/4277305>
- Tech Community, "Clock app needs update" (Mar 2025): <https://techcommunity.microsoft.com/discussions/windows11/clock-app-needs-update-on-windows-11/4391366>
- Tech Community, Do Not Disturb changing state (Sep 2026): <https://techcommunity.microsoft.com/discussions/windows11/why-does-windows-11-keep-turning-off-do-not-disturb-after-every-restart/4559165>
- Microsoft Q&A, Spotify will not connect (Jul 2025): <https://learn.microsoft.com/en-us/answers/a/12137912>
- Windows Latest, Spotify broken three months (1 May 2023): <https://www.windowslatest.com/2023/05/01/windows-11s-flagship-spotify-integration-broken-for-three-months/>
- TweakTown, Spotify fix (16 May 2023): <https://www.tweaktown.com/news/91497/windows-11-finally-gets-fix-for-broken-game-changing-feature/index.html>
- Jordan Myers opinion piece, mirror copy (dated 23 May 2025): <https://cuwffoz.pages.dev/posts/windows-11-s-pomodoro-timer-helps-with-my-productivity-but-it-s-not-perfect>
- Hacker News comment by pharke (13 Nov 2022): <https://news.ycombinator.com/item?id=33583063>
- How-To Geek, built-in Pomodoro timer (30 Nov 2021): <https://www.howtogeek.com/768636/how-to-use-windows-11s-built-in-pomodoro-timer/>
- NinjaOne, start and end Focus sessions (updated 21 Apr 2026): <https://www.ninjaone.com/blog/how-to-start-and-end-focus-sessions-in-windows-11/>
- Zapier, best distraction blockers (updated Aug 2026): <https://zapier.com/blog/best-distraction-blocker-apps/>
- WiseChecker, timer stops after sleep (6 Jun 2026; generic, low confidence): <https://wisechecker.com/?p=29971>

## Confidence and gaps

- **Reddit was not reachable** (blocked to my search and fetch tools), so r/Windows11, r/productivity, r/ADHD, r/getdisciplined and r/nosurf are not represented. This is the largest gap; a person or a tool with Reddit access should spot-check the complaints list.
- **Microsoft Store reviews of the Clock app** did not load (the page returned only its title). No rating or review text is quoted.
- **Feedback Hub** items cannot be read on the web; only the links users posted are cited.
- **Tech-press bodies that would not load:** TechRadar, Tom's Guide, Windows Central, Neowin, Digital Citizen and ElevenForum. Where they appear, the wording comes from search excerpts and is flagged.
- **The Jordan Myers article** was read on a mirror site. The author name and date come from the mirror; the original outlet (probably How-To Geek) is unverified.
- **Exact timer rules** (minimum and maximum length, step sizes, when breaks are inserted, break lengths, daily goal options, how the streak is counted) come from older write-ups and are not confirmed on a current build. Check on the Windows VM before quoting any number publicly.
- **Spotify Premium requirement**, the **languages count**, **Home versus Pro differences** and **Windows diagnostic data for the Clock app** are unverified.
- **Family Safety for self-control:** I found no source saying whether an adult can cap their own apps with it; it is designed for a parent managing another account. Whether limits cover every desktop program is not stated by Microsoft.
- **Whether the June 2026 Clock update is on all stable PCs**, and when the leaked redesign ships, are unknown.
- **The Do Not Disturb conclusion** rests on Microsoft's API docs (read today). Whether an unpackaged WPF app can call `FocusSessionManager` at all, and whether a Limited Access token can be used without package identity, was not tested.
- Nothing was built or run for this research; the Polish section describes the documented behaviour, not a fresh hands-on.
