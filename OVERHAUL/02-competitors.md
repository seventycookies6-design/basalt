# Basalt: competitors and gaps (researched 18 November 2026)

Phase 2 of the competitive overhaul. It compares Basalt, as audited in `01-current-features.md`, with six products a Windows buyer would weigh it against, and turns the differences into verdicts. Detailed notes and the link for every quote are in `OVERHAUL/research/`.

## Summary

- **Where Basalt stands.** It is the only product in this set that joins a sprint timer to an app blocker for one payment, with no account and no admin rights. The blockers (Cold Turkey, FocusMe, Freedom, StayFree) are stronger at blocking. The timers (Focus To-Do, Windows Focus Sessions) block nothing.
- **Price.** $14.99 once is below every paid blocker checked (Cold Turkey Pro $45 once, Freedom about $40 a year, FocusMe $119.40 a year) and $3 above Focus To-Do's $11.99 lifetime, which blocks nothing on Windows. The number is sound. The objection will be "why pay at all", because StayFree is free and Cold Turkey's free tier blocks websites.
- **Gap 1: the lock is easy to undo.** "Make it harder for me to turn it off" is the most repeated wish on Windows. Sealed today is a 30-second wait and a phrase printed beside the box, and a clock change or ending the task beats every shield.
- **Gap 2: websites.** Four of the six block websites, three of them in a free tier. Basalt shows a notice, and the notice misfires. Real blocking is LATER by owner decision, so the launch wording has to be exact.
- **Gap 3: games started from a launcher.** "Keep me out of Steam" is the second wish and the audience is students and gamers, but Basalt matches by exe name and its picker does not find Steam or Epic games.
- **Protect 1: it cannot trap anyone.** No admin rights, service, driver or uninstall lock. The harshest reviews of Cold Turkey, FocusMe and Freedom are about lock-outs and hard removals.
- **Protect 2: no account, local data, one payment.** Accounts, failed sync, billing surprises and changed deals produce the angriest reviews of Freedom, Focus To-Do and Forest.
- **Protect 3: the sprint is the product.** Three plainly named shields around a timer with breaks. StayFree's users ask for exactly this, and Cold Turkey and Freedom have no real timer.
- **A caution from the evidence.** Timer apps lose their stars over broken basics (an alarm that does not ring, an app that will not reopen), not over missing features. The Phase 1 audit rates 13 of Basalt's 98 features broken, so fixing those outranks most additions below.

## How this was researched (and its limits)

- **Sources.** Eight research files, all written on 18 November 2026, from vendor sites and help pages, store listings and their review feeds (Microsoft Store, Chrome, Firefox, App Store), Trustpilot, AlternativeTo, Hacker News and Microsoft's forums.
- **No competitor was installed or run.** Onboarding, time to first block, bypass behaviour and interface quality come from documentation and reviews. A 30-minute StayFree install on the test VM is worth doing before any comparison claim is published.
- **Reddit could not be read by the research tools.** It blocked search and direct requests. Five files have no Reddit evidence at all. The FocusMe and Forest files read Reddit comments through third-party archives; those permalinks were not opened, so wording may differ from the live posts. This is the largest gap. A person should spend an hour in r/productivity, r/ADHD, r/nosurf, r/StopGaming and r/GetStudying to test the rankings here.
- **Prices were read on 18 November 2026 and must be re-checked before any is quoted on the site.** Three are soft: Cold Turkey's $45 comes from its checkout lookup, not visible page text; Freedom's $99.50 Forever price is a November coupon on a $199 list price; Focus To-Do lists two lifetime add-ons ($11.99 and $29.99) and which one the app shows is unverified.
- **Review bias.** The Trustpilot profiles for Cold Turkey (81 reviews) and Freedom (31) are unclaimed and small. FocusMe's (857) is mostly invited reviews and leans positive. StayFree's Store reviews lean positive because the app prompts for them. Quotes marked "via reader" in `user-voice.md` were read through an automated page reader and should be spot-checked before public reuse.
- **Not reached:** G2 and Capterra (blocked), most tech-press article bodies, Feedback Hub, YouTube reviews.
- **Basalt's column** comes from `01-current-features.md`, weak points included. Its tags (code-confirmed, seen running, reader-only) still apply.
- **Rankings are a reading of the evidence, not a survey.** "Unverified" is carried through from the research files wherever it appeared.

## The six competitors

### 1. Cold Turkey Blocker

- **What it is:** a strict website and app blocker for Windows and Mac, built by one developer since 2010. It has locks and schedules but no sprint timer.
- **Price today:** free tier (websites only) or Pro at $45.00 once, covering every computer the buyer personally uses; 7-day Pro trial; 30-day refund. Source: <https://getcoldturkey.com/pricing/> (amount read from the page's Paddle checkout lookup). Sibling products: Micromanager $19.99 and Writer $14.99, both one-time.
- **Who buys it:** students, writers, remote workers and people with ADHD or compulsive gaming who have already beaten softer blockers.
- **Valued most:** (1) It holds in a weak moment: "it blocks everything and you literally cannot cheat it" ([Chrome Web Store](https://chromewebstore.google.com/detail/cold-turkey-blocker/pganeibhckoanndahmnfggfoeofncnii/reviews), Oct 2026). (2) Paying once: "One time purchase price for life is unheard of in the modern SaaS world" ([Trustpilot](https://www.trustpilot.com/review/getcoldturkey.com?page=2), Feb 2026). (3) Fast replies from the developer himself.
- **Complained about most:** (1) Lock-outs and hard removal: "Completely locked me out from using browsers entirely and was a huge pain to try to uninstall." ([Trustpilot](https://www.trustpilot.com/review/getcoldturkey.com?page=3), May 2025). (2) It closes the browser even with its extension installed (Trustpilot, Mar 2026). (3) App blocking is paid, "basic features like blocking EXE is paid walled" ([Trustpilot](https://www.trustpilot.com/review/getcoldturkey.com), Aug 2026), and the price has risen from about 25 CAD in 2018 (user reports).
- **Unverified:** a Safe Mode bypass (one reviewer), whether the hosts file is still edited, installer signing, languages.

### 2. FocusMe

- **What it is:** a heavyweight website, app and game blocker (Reclaim Time Ltd, London) for Windows, Mac, Linux and phones, built around "plans" with schedules, time budgets, forced breaks and an Enforced Mode.
- **Price today:** $17.95 a month, $119.40 a year or $449 lifetime; 14-day trial that needs an email and password; 60-day refund; 5 computers and 2 phones. Source: <https://focusme.com/pricing/>.
- **Who buys it:** people who have beaten softer blockers (gaming, porn, doomscrolling), ADHD users, students in exam season, parents. Many reviewers are 4 to 9 year customers.
- **Valued most:** (1) Enforced Mode holds: "force mode is too hard to bypass." ([r/IBO, read through an archive](https://reddit.com/r/IBO/comments/1qvorpl/adhd_m26_students/o3p514k/), Feb 2026). (2) A painful but possible exit (long random-character challenges, capped pauses) and daily limits for games. (3) Support: "Receptive, helpful, fast response time." ([Trustpilot](https://www.trustpilot.com/review/focusme.com?sort=recency), Oct 2026).
- **Complained about most:** (1) Complicated and dated: "Terrible app, horrible UI and insanely complicated" ([Trustpilot](https://www.trustpilot.com/review/focusme.com?stars=1&stars=2&stars=3), Apr 2024); "the UI looks like it's from 2005" ([r/ADHD, archive](https://reddit.com/r/ADHD/comments/1r829qd/is_there_any_good_app_blocker_for_windows/o61tmky/), Feb 2026). (2) Lock-in that goes wrong: "a very dangerous app to use or rely on" (Trustpilot, Sep 2023); the vendor's 17 Nov 2026 changelog fixes a locked plan that kept blocking after a trial ended. (3) Price, bugs and memory use.
- **Unverified:** how its "Network block" works, whether a driver is installed, real SmartScreen behaviour (EV signing is a vendor claim).

### 3. Freedom

- **What it is:** a cross-platform website and app blocker (since 2009) built around timed or scheduled sessions that sync to every device on one account. The Windows client is a tray menu; schedules live in a web dashboard.
- **Price today:** free tier capped at 2-hour sessions; Premium $8.99 a month or $3.33 a month billed yearly; Forever $99.50 once with a November coupon (list $199). The 7-day trial is on the yearly plan only and converts automatically. No refund policy is published. Source: <https://freedom.to/pricing> and <https://freedom.to/plans>.
- **Who buys it:** writers, students and knowledge workers who want the same block on laptop and phone.
- **Valued most:** (1) One block across every device ([TechCrunch](https://techcrunch.com/2025/12/25/the-best-distraction-blockers-to-jumpstart-your-focus-in-the-new-year), Dec 2025). (2) Simplicity: "Its simple to use and it just does what it says." ([Trustpilot](https://uk.trustpilot.com/review/freedom.to), Apr 2024). (3) Locked Mode and schedules that start by themselves.
- **Complained about most:** (1) Weak app blocking on Windows: "on Windows is it mostly useless, as it is very easy to make a blocked app run." ([AlternativeTo](https://alternativeto.net/software/macfreedom/about/), Feb 2025). (2) Easy to get round (safe mode, closing the program) and it does not always start with the PC (Trustpilot, 2024 to 2026). (3) Billing: "Free tier only allows setting blocking for 2 hours." and "They will charge your credit card without your consent." ([Trustpilot](https://www.trustpilot.com/review/freedom.to), Oct and Mar 2026).
- **Unverified:** admin rights, installer signing, themes, a history feature. Windows-specific review volume is thin (about four reviews).

### 4. StayFree for Windows

- **What it is:** a free screen-time tracker with app and website limits from ST Pulse, a Sensor Tower company. A usage-limit tool first; its Pomodoro mode is new and reviewers call it unfinished. Microsoft Store: 4.8 from 1,042 ratings.
- **Price today:** free, with no in-app purchases on Windows. Source: <https://apps.microsoft.com/detail/9n51fgrv6nhg>. It is paid for in data: Sensor Tower's panel policy covers app usage, websites visited and ad data, sold as de-identified aggregates, with an opt-out (<https://sensortower.com/panel-privacy>). Whether collection is on by default on Windows is unverified.
- **Who uses it:** students and gamers who want awareness and daily limits, on the phone as well as the PC.
- **Valued most:** (1) The price: "Best part, it's free." (Store, Sep 2025). (2) Sync across PC, browser and phone, with clear usage charts. (3) Friction and gentle blocking, including for games: "By blocking steam until a set time in the day, I don't even feel tempted" (Store, Aug 2026).
- **Complained about most:** (1) Too easy to switch off, the most repeated complaint: "i put a password on but I can still click deactivate" (Store, Jul 2026). (2) No simple sprint: a reviewer wants to "set a timer when I want to lock in for 1 hour" (Store, Aug 2026). (3) Privacy and the extension: high CPU use, broken sites, and a sign-in that asked to read the mailbox (Chrome Web Store, Nov 2026).
- **Unverified:** real bypass behaviour, any service or driver, onboarding, tray and hotkeys.

### 5. Focus To-Do

- **What it is:** a Pomodoro timer joined to a to-do list, with optional account sync across Windows, Mac, phones and Chrome. It blocks nothing on Windows. Microsoft Store: 4.7 from 8,828 ratings.
- **Price today:** free to install; premium $3.99 for 3 months or $11.99 lifetime on the US Microsoft Store (a second $29.99 lifetime add-on is also listed; which is live is unverified). The vendor site shows no prices or refund terms. Source: <https://apps.microsoft.com/detail/9n8gpb2tk8gb?hl=en-US&gl=US>. No Steam listing was found.
- **Who buys it:** students and solo workers who want one cheap app for tasks and time; many mention exams and ADHD.
- **Valued most:** (1) The one-time price: "The alternatives seem to demand monthly subscriptions, but this app is fine for the one-off price." (Store, Feb 2022). (2) Timer and task list in one window. (3) Seeing the work add up: "It makes me feel proud to see what I've accomplished." ([App Store](https://apps.apple.com/us/app/focus-to-do-focus-timer-tasks/id966057213), Apr 2020).
- **Complained about most:** (1) The Windows app will not reopen: "every time i close the app it won't open again until i restart my PC" (Store, Feb 2024; still reported Jun 2026). (2) Sync failures and lost data: "It straight up doesn't sync anymore. Busted app and I paid good money for it." (Store, Sep 2026). (3) History reported as moved behind the paywall (Oct 2026), rating nags, and a buggy mini timer.
- **Unverified:** trial length, the exact free and premium split, accessibility.

### 6. Windows 11 Focus Sessions

- **What it is:** a focus timer in the Clock app joined to system Focus, which turns on Do Not Disturb and hides taskbar badges. It blocks nothing. Family Safety, the "free blocker" people try next, is a parental control, and its Windows app was deprecated in November 2026.
- **Price today:** free with Windows 11. Source: <https://www.microsoft.com/en-us/windows/tips/focus-sessions>.
- **Who uses it:** anyone on Windows 11 who finds the Focus button under the taskbar calendar.
- **Valued most:** (1) Already there and one click away, with a small on-screen timer ([Windows Latest](https://www.windowslatest.com/2026/04/29/new-clock-app-focus-sessions/), Apr 2026). (2) It hides notification dots as well as toasts. (3) The daily progress and streak: a user asked Microsoft where that data is stored so they could keep it ([Tech Community](https://techcommunity.microsoft.com/discussions/windows11/clock-app---daily-progress-and-streak-data-storage/4277305), Oct 2024).
- **Complained about most:** (1) No real blocking. (2) Rigid lengths and breaks; the forum answer was "Use a third-party timer instead of the system's focus mode" ([Tech Community](https://techcommunity.microsoft.com/discussions/windows11/windows-11-how-does-the-built-in-focus-mode-timer-function/4536701), Jul 2026). (3) Weak integrations and stuck data: "in reality it's just a cluttered timer" ([Tech Community](https://techcommunity.microsoft.com/discussions/to-doinsiders_windows/clock-app-windows-10-not-able-to-see-my-day-task-list/4025942), Feb 2024); Spotify sign-in was broken for about three months in 2023; no history view, export or sync.
- **Unverified:** exact timer steps and break lengths today. A leaked redesign (Insights, Focus Score, reflection) has no release date and contains no blocking.

## Price position

| Product | Model | Price today (source) | What a Windows user gets for it |
| --- | --- | --- | --- |
| Basalt | One-time, after a 7-day full trial | $14.99 planned; the app and site still say $4.99 (issue #442; `01-current-features.md`) | Sprint timer with app blocking at three shields, up to 3 devices, no account. No website blocking. |
| Cold Turkey Blocker | Free tier; one-time Pro | $0, or $45.00 once ([pricing](https://getcoldturkey.com/pricing/)) | Free: website blocking and statistics. Pro: app and game blocking, schedules, locks and allowances on every personal PC and Mac. 30-day refund. |
| FocusMe | Subscription or lifetime | $17.95 a month, $119.40 a year, $449 once ([pricing](https://focusme.com/pricing/)) | Everything: sites, apps, games, budgets, Enforced Mode, 5 computers and 2 phones. 14-day trial, 60-day refund. |
| Freedom | Free tier; subscription or one-time | $0 (2-hour sessions); $8.99 a month; $3.33 a month billed yearly; Forever $99.50 with a coupon, list $199 ([pricing](https://freedom.to/pricing)) | Website and app blocking synced across devices. Schedules and Locked Mode need Premium. Account required. |
| StayFree | Free | $0, no in-app purchases ([Store](https://apps.microsoft.com/detail/9n51fgrv6nhg)) | App and site limits, usage charts, phone sync. Usage data goes to Sensor Tower's panel (an opt-out exists). |
| Focus To-Do | Free; short subscription or lifetime | $3.99 per 3 months or $11.99 once; a $29.99 lifetime add-on is also listed ([Store](https://apps.microsoft.com/detail/9n8gpb2tk8gb?hl=en-US&gl=US)) | Pomodoro timer and task list. No blocking. Sync is paid, and history is too according to an Oct 2026 reviewer. |
| Windows Focus Sessions | Built in | $0 ([Microsoft](https://www.microsoft.com/en-us/windows/tips/focus-sessions)) | Timer, Do Not Disturb, daily goal and streak. Blocks nothing. |

- **$14.99 once is the right number on this evidence.** It is one third of Cold Turkey Pro, less than one month of FocusMe and less than half a year of Freedom's yearly plan. It sits $3 above Focus To-Do's lifetime price, and the difference buys the one thing Focus To-Do cannot do on Windows.
- **The band is familiar.** Cold Turkey prices its own small tools at $14.99 (Writer) and $19.99 (Micromanager, its sprint tool). A one-time price is the most praised commercial trait in the category.
- **Say "once", not "lifetime".** "there is no such thing as a lifetime subscription anymore" ([HN, 2025](https://news.ycombinator.com/item?id=44997226)). A plain "buy once" for an app with no server-side service is easier to believe.
- **The objection it will actually meet is "why pay at all".** StayFree blocks apps and sites for free, Cold Turkey's free tier blocks websites, and plain timers are free everywhere. The honest answers are a lock that holds, a finished sprint timer, and no account or data collection. Each has to be true in the shipped build.
- **Second objection: "for $45 Cold Turkey also blocks websites and resists bypass".** Basalt should not be sold as a cheaper Cold Turkey. It is the safe sprint blocker for apps and games.
- **Third: the licence terms.** "Up to 3 devices" is tighter than Cold Turkey's "all computers that you personally use". Cold Turkey (30 days) and FocusMe (60 days) publish refund windows. Basalt's refund wording was not checked in the audit.
- **Students are price-sensitive and no data was found on what they will pay.** One reviewer writes "(I'm broke)"; rivals offer student discounts (Cold Turkey 20%, FocusMe 30%, Focus Bear 50%). The 7-day full trial matches Cold Turkey's and meets the minimum one Hacker News buyer named.
- **"Early-adopter price" implies a rise.** Cold Turkey's rises drew complaints and Forest's change of deal drew a petition. Put in writing what an early buyer keeps.

## Feature matrix

Cells: Yes / Partial / No / ? (unknown or unverified in the research). Rows are the checklist used in every research file. "Pro" and "Premium" mean the paid tier only. Basalt's column is from the Phase 1 audit.

| Feature | Basalt | Cold Turkey | FocusMe | Freedom | StayFree | Focus To-Do | Windows Focus Sessions |
| --- | --- | --- | --- | --- | --- | --- | --- |
| **Blocking** | | | | | | | |
| Blocks desktop apps | Yes: by exe name; apps run as admin are not closed | Yes (Pro) | Yes | Yes: app must be running to be listed | Yes | No | No |
| Blocks games / launchers | Partial: exe name only; picker misses Steam and Epic games | Yes (Pro): by folder | Yes: whole Steam library folder | Partial: nothing game-specific | Partial: fails on some Steam games | No | No |
| Blocks websites (and how) | No: title notice only, inexact | Yes (free): extension | Yes: no extension needed | Yes: browser mode or system proxy | Yes: extension | No | No |
| Allowlist mode | No | Partial: websites only | Yes | Partial: websites only | ? | No (Android only) | No |
| Time budgets / daily limits | No | Yes (Pro) | Yes | No | Yes: core feature | No | Partial: Family Safety only |
| Recurring schedules | Yes: scheduled sprints; needs Basalt running | Yes (Pro) | Yes | Yes (Premium, web dashboard) | Yes | Partial: tasks only | Partial: Do Not Disturb hours |
| Strictness levels / locked mode | Yes: Soft, Firm, Sealed | Yes: seven lock types | Yes: presets plus Enforced Mode | Partial: one switch (Premium) | Partial: PIN, text challenge | No | No |
| Bypass resistance | No: a clock change or ending the task beats it | Yes: strong, not total | Yes | Partial | No (mostly unverified) | No | No |
| Escape hatch | Partial: 30 s wait and a phrase shown beside the box | Yes: text, delay, password | Yes: text, delay, partner | Partial: once per 7 days | Yes: PIN, text, timed pause | No | No |
| Sleep or bedtime blocking | Yes: nightly window; one click turns it off | Yes: locks or shuts down the PC | Yes: by schedule | Partial: by schedule (Premium) | Partial: by schedule | No | No |
| **Timer** | | | | | | | |
| Focus timer / Pomodoro | Yes: 5 to 240 minutes | Partial: a break pattern only | Yes: with floating timer | Partial: session countdown | Partial: new, unfinished | Yes | Yes: fixed steps (unverified) |
| Breaks and cycles | Partial: auto-start fails in two cases | Yes (Pro) | Yes: enforced breaks | No | ? | Yes | Partial: automatic only |
| Task list / intention per session | Partial: one plan line | No | Partial: task list | No | ? | Yes: the core | Partial: Microsoft To Do only |
| **Motivation and record** | | | | | | | |
| Stats / history | Partial: current week and 30-day heatmap | Yes: usage stats | Yes | ? | Yes: 90-day chunks | Yes: reported paid on Windows | Partial: yesterday and today |
| Streaks, goals, gamification | Yes: momentum, goal, streak (streak never breaks: bug) | No | Partial: task streaks | No | ? | Yes: plant, groups, leaderboard | Yes: goal and streak |
| Journal / notes / export | Yes: one line, CSV and Markdown; no import | Partial: JSON stats | Partial: CSV | ? | Partial: CSV | Partial: task notes | No |
| **Everyday use** | | | | | | | |
| First-run onboarding | Partial: 3 steps; Enter skips it | Partial: no wizard | Yes: new Quick Setup, after sign-up | Partial: account first | ? | Partial: no wizard | Partial |
| Tray / hotkeys / quick start | Partial: tray, hotkey, Jump List; no mini timer | Partial: tray timers | Partial: tray, floating timer | Partial: tray menu | ? | Partial: buggy mini window | Yes: Win+N, mini timer |
| Notifications | Partial: old-style balloons, sender "FlowShield", hidden by Do Not Disturb | Yes | Yes | Yes | Yes | Partial: end alert reported missing | Yes |
| Dark / light themes | Yes | Yes | Yes | ? | Yes: 13 themes | Yes: dark since 2026 | Yes |
| Accessibility | Partial: high contrast not built | ? | ? | ? | ? | ? | Yes |
| Languages | English only | ? (likely English) | Partial | Partial (Windows unverified) | Partial: 15 claimed | Partial: English, Chinese | ? |
| **Platform and trust** | | | | | | | |
| Sync / account required | No sync / no account | No / no | Yes / needed for the trial | Yes / mandatory | Yes / only for sync | Yes (paid) / optional | No / no |
| Platforms | Windows only | Windows, Mac | Windows, Mac, Linux, phones | Windows, Mac, phones, extensions | Windows, Mac, Linux, phones, extensions | Windows, Mac, phones, Chrome | Windows only |
| Needs admin / service / driver | No, by rule | Yes: admin and a service | Yes (standard install) | ? | ? | ? | No |
| Signed installer / trust signals | No: unsigned, new | ?: 16 years, named developer | Yes (vendor claim): EV certificate | ?: 17 years, press | Yes: Microsoft Store | Partial: Store-signed | Yes: part of Windows |
| Privacy posture | Strong: local and encrypted; activation sends a device hash | Strong | Mixed: syncs when signed in | Partial: third-party trackers named | Weak: data panel, opt-out | Partial: sync stored in China | Partial |
| Support and updates | Weak today: no support address, undated changelog | Email, active | Very active | Slow, fixes only | Active | Partial: Windows trails mobile | Partial |

## What users actually value

Ranked by how often and how strongly each showed up across the research files.

1. **A block that holds in a weak moment.** Top praise for Cold Turkey and FocusMe, top complaint about StayFree, and wish 1 in `user-voice.md`. Delivered by Cold Turkey and FocusMe; partly by Freedom's paid Locked Mode; not by StayFree, Focus To-Do or Windows. Basalt has Sealed, but its exit is light and a clock change opens it.
2. **Staying out of Steam, games and chat apps, in the same tool.** StayFree reviewers describe blocking Steam until a set hour; a Steam forum user blocks gaming with Cold Turkey "sometimes for weeks" (via reader). Delivered by Cold Turkey Pro (folder rules) and FocusMe (library folder); partly by StayFree; poorly by Freedom. Basalt: by exe name only.
3. **Paying once.** The most praised commercial trait, for Cold Turkey, Focus To-Do and Forest before it changed. "I avoid subscriptions like the plague" ([HN, 2026](https://news.ycombinator.com/item?id=48540689)). Delivered by Cold Turkey, Focus To-Do and Basalt.
4. **Friction, not a wall.** Typed text and delays are the exits users name with approval: StayFree's "typing a ridiculously long paragraph", FocusMe's random characters, Cold Turkey's delay to unlock. "It doesn't need to be impossible" ([HN, 2025](https://news.ycombinator.com/item?id=45535279)). Delivered by Cold Turkey, FocusMe, StayFree and DigitalZen. Basalt: a 30-second wait.
5. **Websites blocked in every browser.** For the general audience sites are the main complaint; Hacker News threads are about YouTube and Reddit, not desktop apps. Delivered by Cold Turkey (free), FocusMe, Freedom and StayFree. Not by Basalt. The research's confidence that this matters as much to Basalt's own audience is low.
6. **Never being trapped.** Lock-out reviews are the harshest in the category: Cold Turkey called malware-like after a hard uninstall, Deep Focus and Cisdem AppCrypt blocking Task Manager. Delivered by Basalt, StayFree and Windows. Not by Cold Turkey or FocusMe.
7. **A simple timer whose basics always work.** The alarm rings, breaks follow in order, the app starts. A silent alarm is Focus 10's most repeated complaint; Focus To-Do's is that it will not reopen. "most of us just want the timer nothing biggy" ([Focus To-Do, Store](https://apps.microsoft.com/detail/9n8gpb2tk8gb), May 2026). Delivered best by Windows Focus Sessions and the free Store timers.
8. **A record that builds up.** Forest: "To see my forest after a full year is so satisfying" ([r/productivity, archive](https://www.reddit.com/r/productivity/comments/1hj0d1u/), Dec 2024). Focus To-Do users call the totals a reinforcer. Delivered by Forest, Focus To-Do and StayFree. Basalt shows the current week and 30 days.
9. **A small always-visible timer.** Asked for across Focus 10, PowerPom and Focus To-Do reviews. Delivered by Windows Focus Sessions and FocusMe; Focus To-Do's is buggy. Not by Basalt.
10. **Fast human support and visible upkeep.** Among the top three praises for Cold Turkey and FocusMe, and noted for StayFree and DigitalZen. Basalt has no support address yet (an owner item).

Also valued, but out of scope for a Windows-only launch: one block across phone and PC (Freedom, StayFree).

## Gaps and verdicts

Verdicts are the lead's. ADD = build before launch; LATER = after launch; SKIP = do not build. Cost: S = under a day, M = a few days, L = weeks. Rows marked "(added from research)" carry a proposed verdict, not the lead's.

| Gap | Who has it | Verdict | Cost | Reasoning |
| --- | --- | --- | --- | --- |
| Real website blocking in every browser (extension) | Cold Turkey (free tier), FocusMe, Freedom, StayFree | LATER | L | The most-asked feature and free elsewhere, but extensions need store accounts and review that will not land by 1 January (owner decision F10). At $14.99 the copy must say apps and games, never "website blocker". |
| Website title notice accuracy (x.com never matches; mail.google.com fires on all of Google) | Basalt's own feature; FocusMe matches by URL and title | ADD | S | Under a day to make the one website feature honest. A notice that misfires earns the "blocks nothing" review Freedom gets. |
| Graded exit friction (a typed challenge not printed beside the box, escalating waits, Sealed's cost stated before Start) | Cold Turkey, FocusMe, StayFree, DigitalZen; Freedom rations one exit per 7 days | ADD | S-M | The top wish, and the exits users praise need no admin rights. It is what a $14.99 buyer gets that free StayFree does not give. |
| Sprint timing that ignores PC clock changes | FocusMe (own clock), Cold Turkey (can block date and time settings), DigitalZen (vendor claim) | ADD | S | A clock change is a well-known first bypass and today it opens Sealed. Cheap, and no rule is bent. |
| Self-restart if Basalt is closed or crashes during Firm or Sealed | FocusMe (restarts if killed), Cold Turkey (service) | ADD if safe and removable, else LATER | M | Ending the task is the first thing people try. A user-level watchdog raises the bar without a service; it must end with the sprint and never resist uninstall, or it buys the lock-out reviews. |
| Uninstall prevention, Task Manager blocking, drivers, services, hosts file, system proxy | Cold Turkey, FocusMe, Freedom, Deep Focus | SKIP | n/a | Forbidden by the timid-blocker rule and the source of the worst reviews in the category. "Cannot break your PC" is worth more at $14.99 than an arms race Basalt would lose. |
| Elevated apps: say plainly that Basalt could not close them | Nobody documents this well; Freedom is said to need admin for it (unverified) | ADD (the honesty); SKIP (closing them) | S | Today Basalt reports "closed" when the app is still open. A false claim costs more trust than the gap. Closing them needs admin rights, which are ruled out. |
| Block games by library folder (Steam, Epic), not only by exe name | Cold Turkey (folder rules), FocusMe (Steam library folder) | ADD | M | The second wish and the stated audience. A few days of Windows-only work turns "by exe name" into "your whole library", which StayFree does not manage for some Steam games. |
| Allowlist mode ("block everything except") | FocusMe; Cold Turkey sells it apart as Micromanager ($19.99); Freedom and Cold Turkey for websites | LATER | M-L | Real demand at exam time, but closing everything not on a list collides with the safety rule and cannot be designed well by 1 January. |
| Per-app daily time budgets and always-on limits | Cold Turkey, FocusMe, StayFree; Family Safety in part | SKIP for launch | L | A different product shape that needs always-on tracking; weeks of work that would blur a sprint tool. See the next section. |
| Compact always-on-top mini timer | Windows Focus Sessions, FocusMe; Focus To-Do (buggy) | ADD | M | The most requested timer feature on Windows, and Windows itself has one for free. It must be reliable: Focus To-Do's buggy one costs it stars. |
| On-screen warning before Firm closes an app; sprint and break alerts that do not rely on a Windows notification | StayFree (pop-up with "+1 minute"), Cold Turkey (advance warnings); Freedom quits apps with no warning | ADD | S-M | Do Not Disturb hides today's warning and the app just vanishes. Alerts that always arrive are a basic that costs timer apps their stars. |
| Native toasts with Start now / Skip buttons; a correct sender name | Windows Focus Sessions | LATER (toasts); ADD (sender name) | not costed; S | Buttons need app identity work for an unpackaged app, which will not fit before 1 January. The sender reading "FlowShield" is a small fix. |
| Turning on Windows Do Not Disturb during a sprint | Windows only | SKIP | n/a | No supported API for an ordinary desktop app; starting a Focus session is a Limited Access Feature. Reading Focus state may be possible (unverified for an unpackaged app). |
| Sounds, ambient noise, music, Spotify | Focus To-Do, FocusMe, Freedom, Windows (Spotify) | SKIP | n/a | The binding design rule is calm with no sounds, and Spotify is the most-broken part of Focus Sessions. One optional end-of-sprint sound is an owner question; see the next section. |
| Task manager / to-do list | Focus To-Do, FocusMe, Windows (To Do) | SKIP | n/a | Basalt has one plan line per sprint. Projects and tags are where Focus To-Do's confusion complaints come from, and nobody pays $14.99 for a second to-do list. |
| Trees, coins, collectables, social features | Forest, Focus To-Do (plant, groups, leaderboard) | SKIP | n/a | Clashes with the calm identity, and Forest's users now resent the coins and prompts. Keep momentum and the journal. |
| History beyond the current week (earlier weeks, month, all-time) | StayFree, Focus To-Do, FocusMe, Forest | ADD | S-M | Long-time users stay for the record, and the data is already stored. A one-time purchase should feel worth more each month. |
| Automatic backups of the data file, and import / restore | StayFree (backup and restore); Cold Turkey and FocusMe (rule import and export) | ADD | S-M | Lost history did the most damage to Forest and Focus To-Do. Basalt resets everything on one bad read and, with no account, has no other safety net. |
| Accounts, cloud sync, phone apps | Freedom, StayFree, FocusMe, Focus To-Do | LATER | L | Not needed for a Windows-only launch; planned in #414 and #408. Until then "no account" is a selling point. |
| Passwords held by a friend, money penalties, accountability partners | Cold Turkey (password), FocusMe (partner, fee), DigitalZen (friend, money), StayFree (PIN) | SKIP | n/a | The lead's view: chart padding at this price. The evidence disagrees on the friend-held password only; see the next section. |
| Forced breaks, break enforcement | FocusMe | SKIP | n/a | No user in the research asked for it, and it is a second thing that could trap someone. |
| Languages other than English | StayFree (15 claimed), Freedom (4 on iOS), Focus To-Do (Chinese) | LATER | L | Weeks across the app, site and legal text. Most rivals' Windows clients are English-first as well. |
| One price everywhere ($14.99) with a written statement of what it buys | Cold Turkey (plain licence, 30-day refund), FocusMe (60-day refund) | ADD | S | The app and site say $4.99 in 13 places. Forest and Focus To-Do were hurt most by changing the deal. Signing, a domain, email and hosting are owner purchases (#166): launch-critical, not buildable here. |
| A first run that cannot be skipped by accident and ends in a real first sprint | FocusMe (ends in a 10-minute demo session) | ADD (fix) | S | Enter skips setup today. A 7-day trial is won or lost in the first session. |
| Privacy as a headline against StayFree | Answers StayFree, Freedom and Focus To-Do | ADD (copy) | S | The one argument a free rival cannot answer by shipping a feature. Name no competitor on the site without the re-check rule. Two cautions are in the next section. |
| Notices and warnings that show over a full-screen game, or say that they could not (added from research) | Nobody reliably; StayFree's pop-up fails too | Proposed: ADD a VM check and an honest fallback; LATER for a full fix | S for the check | Gamers are the audience and "popups above games" is asked for by name. Basalt's Soft notice is reported not to show over exclusive full screen (reader-only). |
| A published refund window (added from research) | Cold Turkey 30 days, FocusMe 60, DigitalZen 30 | Proposed: ADD as copy once the owner sets the terms | S | Freedom publishes none and collects one-star billing reviews. Cheap trust for a new, unsigned $14.99 product. |
| A subject label per sprint, with hours per label (added from research) | Forest (tags), Focus To-Do (projects) | Proposed: ADD in a small form (the template name as the label), else LATER | S-M | Students ask for it in so many words, and templates already exist. It is a label, not a task manager. |
| "Block until" a set time or date (added from research) | StayFree, Cold Turkey, FocusMe | Proposed: LATER | M | "No Steam before 5 pm" and exam-season bans are how gamers and students describe success, but this is the always-on shape, like budgets. |
| Dated public release notes and a named support contact (added from research) | Cold Turkey, FocusMe, Freedom | Proposed: ADD | S | Fast human support and visible upkeep are top-three praises for both paid blockers. Basalt's changelog is undated and its support address is a placeholder (owner item). |
| A Microsoft Store listing (added from research) | StayFree, Focus To-Do, Deep Focus, PowerPom | Proposed: LATER (owner call) | M (unverified) | Store apps install signed with no SmartScreen prompt, and the free rivals live there. Whether Store rules allow Basalt's blocking and its own licence sales is unverified. |

## Verdicts the evidence argues against

The table keeps the lead's verdicts. These five are where the research points another way, in whole or in part.

1. **Sounds: SKIP.** The evidence argues for one end-of-sprint sound. Windows, Focus To-Do and Freedom (as an option) all play one, and FocusMe lists notification sounds. A silent alarm is Focus 10's most repeated complaint (five Store reviews, 2019 to 2020) and a Focus To-Do three-star reason (Sep 2026). SKIP is supported for music and Spotify (the Focus Sessions integration was broken for three months) and only weakly contested for ambient sound (praised in Focus To-Do alone).
2. **A password held by a friend: SKIP as chart padding.** Users name it with respect in three places: Cold Turkey ("My wife's got the password should I need to unlock it.", [HN, 2023](https://news.ycombinator.com/item?id=34385050)), FocusMe (friend or family approval; a password set by a husband; Reddit through an archive, 2026) and three more Hacker News comments from 2025 and 2026. A Sealed exit code that someone else types in needs no account or server; cost S-M. The sources skew to adults with compulsive use, not students. For money penalties and server-side partner approval the evidence is vendor-side only, and SKIP stands.
3. **Per-app daily budgets: SKIP for launch.** Nothing argues for building it by 1 January. The evidence says to record it as LATER, not drop it: it is StayFree's core, Cold Turkey's most distinctive feature after locks, and what FocusMe users recommend for gaming ([r/StopGaming, archive](https://reddit.com/r/StopGaming/comments/1vjhj01/how_to_curb_gaming_addiction/p2mwg3a/), Aug 2026). The StayFree file notes that many users want awareness and limits, not sprints.
4. **Privacy as a headline against StayFree: ADD.** The copy is cheap, but two things argue against "headline". First, most StayFree reviewers do not mention privacy; their complaints are that limits are easy to switch off and that there is no sprint mode, and privacy ranks last of ten deal-breakers in `user-voice.md`. Lead with the lock and the sprint, and use privacy as the supporting line. Second, the build does not fully back the claim yet: Delete everything leaves quarantined copies that hold sessions, the journal and the licence key (audit item 25), and activation sends a device hash built from the machine and user name. Fix the first, and word the claim as "your activity never leaves this PC", not "nothing leaves".
5. **Website blocking: LATER.** The evidence does not overturn the owner's decision, but this is the feature the category is judged on, and three rivals include it in a free tier. The research's own reading (inference, low confidence) is that apps-only satisfies the Steam-and-Discord job and fails anyone who arrives expecting a "blocker". So: never describe the title notice as blocking, consider pointing users to a free extension such as LeechBlock, and treat the extension as the first release after launch.

### The lead's resolution

After reading the evidence above, the verdicts stand as follows.

- **Sounds stay SKIP in this overhaul.** "No sounds" is in the binding part of the design system, which is the owners' rule to change, not mine. The problem behind the complaints (a sprint or break that ends unnoticed) is taken on directly: the on-screen band and the compact timer in the plan do not depend on a Windows notification. If the owners answer yes to question 3, one optional sound is a small addition.
- **A friend-held code moves from SKIP to LATER.** It fits beside the stronger Sealed exit and needs no account, but it is not needed to launch.
- **Daily budgets move from SKIP to LATER,** recorded as the always-on shape together with "block until".
- **Privacy is a supporting line, not the headline.** Lead with the lock and the sprint. The claim is worded "your activity never leaves this PC", and Delete everything is fixed in the plan so the build backs it.
- **Website blocking stays LATER.** The notice is never described as blocking. Pointing to a third-party extension is question 4.
- **Added from research:** dated release notes are in the plan's site item. A subject label per sprint is LATER unless History's work makes it nearly free. The refund window is already stated in the app (14 days, on the trial-ended screen); the site and legal page should say the same. Notices over an exclusive full-screen game cannot be checked on the test VM (no GPU game), so it goes under known issues with honest wording. A Store listing is the owners' call.

## What Basalt already does better (protect it)

Basalt-side evidence is from the Phase 1 audit; competitor weaknesses are from the research files.

1. **It cannot lock anyone out.** No admin rights, service, driver or uninstall lock, and a critical-process list that is checked on every close and cannot be edited (audit: solid). Answers Cold Turkey's "restore to Factory Settings" review, FocusMe's PC that kept restarting, and the Store blockers that disabled Task Manager.
2. **No account, and the data stays on the PC, encrypted.** Answers Freedom's mandatory account, StayFree's data panel, Focus To-Do's sync stored in China and lost on sign-out, and FocusMe syncing plan passwords. See caution 4 above.
3. **The sprint is the product.** Timer, shields, breaks, cycles and templates in one flow. StayFree users ask for it, Cold Turkey has only break patterns, Freedom has no breaks, and Focus To-Do and Windows cannot block. Cycles are rated broken in the audit and must be fixed for this to stay true.
4. **Three plainly named shields.** Soft, Firm and Sealed against Cold Turkey's seven lock types, FocusMe's "insanely complicated" plans and Freedom's single paid switch. Soft also serves people who want nothing closed, which is what one Focus Sessions writer likes about it.
5. **It warns before it closes, and reports what it stopped.** Ask, 10 seconds, then close; the summary card names each app. Freedom quits apps at once and warns that unsaved work can be lost; Windows shows nothing at the end of a session.
6. **Honest copy, enforced by tests.** Websites are labelled "notice only" and SmartScreen is explained before the download. Freedom's "free" tier and its "blocks nothing" reviews show what the opposite costs.
7. **One payment, no tiers.** Answers Freedom's auto-converting trial, Focus To-Do's history moving behind the paywall and Forest withdrawing its one-time price. A network failure is never treated as a licence verdict.
8. **Momentum that decays instead of resetting, with a journal line and export.** Microsoft added an Off switch to its daily goal in a June 2026 build, Forest users quit when the game became a chore, and Focus Sessions data cannot be exported. The day streak never breaks today (audit bug), which undercuts this until fixed.
9. **Windows-first.** Taskbar progress, Jump List, Mica and live light and dark themes (audit: solid). Focus To-Do's Windows app waited until 2026 for dark mode; Freedom on Windows is a tray menu plus a web dashboard.
10. **A lifecycle that respects the shield.** Updates, quit and the trial lock wait for a running sprint, and the schedule engine is safe across daylight saving. FocusMe's trial-end lock bug and Freedom failing to start with the PC are the comparison.

## Also looked at

Not in the matrix because they have no Windows desktop blocker, solve a different job, or are too small to judge.

- **Forest.** A gamified phone focus timer (Seekrtech). No Windows or Mac app; its only desktop presence is a browser extension rated 3.0 from 1.4K ratings on Chrome. Now a subscription: $5.99 a month or $35.99 a year "Early Bird" on the US App Store (<https://apps.apple.com/us/app/id866450515>; regular price unverified). The one-time Pro was withdrawn in December 2025. The lesson: users stay for the record ("all my data being on there already") and leave over lost data, ads and extra taps.
- **DigitalZen.** A Windows, Mac and Linux blocker with five graded locks (code, cooldown, friend, schedule, money penalty; vendor description, details unverified). Free browser add-on; Premium $3 a month billed annually; lifetime $119 (<https://www.digitalzen.app/pricing>, <https://www.digitalzen.app/lifetime-price/>). Account needed. Its FAQ admits an administrator can still remove it. `user-voice.md` recommends it for the main matrix; it is left out because the lead chose six and its reviews are near-uniformly five-star from new accounts (sentiment unverified). It is the first candidate for a seventh column.
- **Cold Turkey Micromanager.** The sibling that does app allowlists for short sprints, $19.99 once (<https://getcoldturkey.com/micromanager/pricing/>), no trial. The closest thing Cold Turkey sells to a Basalt sprint.
- **Focus Bear.** Routines, Pomodoro and app and site blocking aimed at ADHD, with a Windows app. Free tier; Pro $9.99 a month; 50% student discount (<https://www.focusbear.io/pricing>). Closest in shape to Basalt among subscription apps. User sentiment not researched.
- **Deep Focus.** A Microsoft Store app, free with paid analytics, 4.6 from 23 ratings. Pomodoro plus blocking; can lock Task Manager. Praised for looking native to Windows 11, marked down for being too aggressive.
- **LeechBlock NG.** A free browser extension, websites only (<https://www.proginosko.com/leechblock/>). Praised for delays and limited overrides; removable in two clicks. A companion to an apps-only tool more than a rival.
- **PowerPom and Focus 10.** Free Store timers (4.7 from 3,015 ratings; 4.5 from 296). They set the "a timer is free" expectation. Complaints: silent alarms, a bulky window, no labels.
- **Opal, one sec, Session, Flow.** No Windows desktop app (one sec has a browser extension). Opal is the top price anchor at $99.99 a year or $399 lifetime (<https://opalapp.com/pricing>). One sec's breathing pause is a design reference for Soft.
- **RescueTime and Rize.** Automatic time trackers at $9 a month (<https://www.rescuetime.com/pricing>) and $9.99 to $12.99 a month (<https://rize.io/pricing>). A different job.
- **AppBlock and ScreenZen.** Phone-first. AppBlock's prices and ScreenZen's Windows build are both unverified.

## Owner questions this raises

1. **Price wording.** Is it "$14.99 once", or an "early-adopter price" that will rise? If it rises, what does an early buyer keep? Does "up to 3 devices" stay, given Cold Turkey's "all computers that you personally use"? Is a student discount wanted at this price?
2. **Refund window.** Cold Turkey publishes 30 days and FocusMe 60. Freedom publishes none and is punished for it. What does Basalt publish? (Touches `LEGAL_CHECKLIST.md`.)
3. **The sound question.** Is one optional, soft end-of-sprint sound acceptable under the calm rule, and is it on or off by default?
4. **Website blocking timing.** Confirm LATER (F10). Until then, may the app or site point users to a free third-party extension such as LeechBlock?
5. **A friend-held code for Sealed.** Wanted, or still out? It needs no account.
6. **Naming competitors.** If StayFree is named, the accurate wording is that its owner sells de-identified aggregates, with an opt-out. The site is offline until #166, so this is for launch copy.
7. **Support.** Which address, who answers, and how fast? Fast human replies are a top-three praise for both paid blockers.
8. **Microsoft Store.** Is a Store listing wanted after launch, as a signed install route next to the direct download?
9. **Windows Focus.** Should Basalt apply to Microsoft for the Limited Access token (a free form) so a later version could start a Focus session?
10. **Closing the research gaps.** An hour of Reddit reading by a person, a StayFree install on the VM, and whether DigitalZen earns a seventh column.

## Sources

All checked 18 November 2026. Each research file in `OVERHAUL/research/` holds the full list, including the permalink for every Reddit and Hacker News comment quoted.

- **Cold Turkey:** <https://getcoldturkey.com/pricing/>, <https://getcoldturkey.com/features/>, <https://getcoldturkey.com/compare/>, <https://getcoldturkey.com/terms/>, <https://getcoldturkey.com/news/>, <https://getcoldturkey.com/micromanager/pricing/>, <https://getcoldturkey.com/writer/pricing/>, <https://www.trustpilot.com/review/getcoldturkey.com> (pages 1 to 4), <https://chromewebstore.google.com/detail/cold-turkey-blocker/pganeibhckoanndahmnfggfoeofncnii/reviews>, <https://alternativeto.net/software/cold-turkey/about>, <https://www.techradar.com/reviews/cold-turkey>, <https://www.lengrand.fr/on-gaming-addiction-and-working-around-coldturkey>
- **FocusMe:** <https://focusme.com/pricing/>, <https://focusme.com/features/>, <https://focusme.com/windows/>, <https://focusme.com/faq/>, <https://focusme.com/changelog/>, <https://focusme.com/privacy-policy/>, <https://docs.focusme.com/quick-start.md>, <https://docs.focusme.com/concepts/plan-protection.md>, <https://www.trustpilot.com/review/focusme.com?sort=recency>, <https://chromewebstore.google.com/detail/focusme/bnejcfloclhfpfkmgglhdblllgeealgf/reviews>; Reddit comments through the pullpush.io archive
- **Freedom:** <https://freedom.to/pricing>, <https://freedom.to/plans>, <https://freedom.to/terms>, <https://freedom.to/privacy>, <https://support.freedom.to/en/articles/13764747-what-s-included-in-free-and-premium-plans>, <https://support.freedom.to/en/articles/4530040-freedom-subscription-and-billing-faq>, <https://support.freedom.to/en/articles/4523572-how-to-block-apps-on-windows>, <https://support.freedom.to/en/articles/1802927-locked-mode>, <https://support.freedom.to/en/articles/4529917-freedom-troubleshooting-for-windows>, <https://support.freedom.to/en/articles/7020254-freedom-for-windows-release-notes>, <https://uk.trustpilot.com/review/freedom.to>, <https://dk.trustpilot.com/review/freedom.to>, <https://alternativeto.net/software/macfreedom/about/>, <https://techcrunch.com/2025/12/25/the-best-distraction-blockers-to-jumpstart-your-focus-in-the-new-year>
- **StayFree:** <https://apps.microsoft.com/detail/9n51fgrv6nhg> (listing data and 160 reviews), <https://stayfreeapps.com/>, <https://sensortower.com/stayfree-privacy> (redirects to <https://sensortower.com/panel-privacy>), <https://chromewebstore.google.com/detail/stayfree-website-blocker/elfaihghhjjoknimpccccmkioofjjfkf>, <https://addons.mozilla.org/en-US/firefox/addon/stayfree/reviews/>, <https://www.trustpilot.com/review/stayfreeapps.com>, <https://alternativeto.net/software/stayfree/about/>
- **Focus To-Do:** <https://apps.microsoft.com/detail/9n8gpb2tk8gb?hl=en-US&gl=US> (catalogue data, add-on prices, reviews), <https://www.focustodo.cn/>, <https://www.focustodo.cn/privacy-policy>, <https://apps.apple.com/us/app/focus-to-do-focus-timer-tasks/id966057213>, <https://play.google.com/store/apps/details?id=com.superelement.pomodoro&hl=en_US&gl=US>, <https://chromewebstore.google.com/detail/focus-to-do-pomodoro-time/ngceodoilcgpmkijopinlkmohnfifjfb>, <https://goalsandprogress.com/focus-to-do-review-2026/>, <https://store.steampowered.com/search/?term=Focus+To-Do> (no listing found)
- **Windows Focus Sessions:** <https://support.microsoft.com/topic/cbcc9ddb-8164-43fa-8919-b9a2af072382>, <https://www.microsoft.com/en-us/windows/tips/focus-sessions>, <https://learn.microsoft.com/en-us/windows-insider/release-notes/apps/clock>, <https://learn.microsoft.com/en-us/uwp/api/windows.ui.shell.focussessionmanager>, <https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/applifecycle/focus-session>, <https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features>, <https://www.windowslatest.com/2026/04/29/new-clock-app-focus-sessions/>, <https://www.windowslatest.com/2023/05/01/windows-11s-flagship-spotify-integration-broken-for-three-months/>, <https://www.ninjaone.com/blog/how-to-start-and-end-focus-sessions-in-windows-11/>, <https://zapier.com/blog/best-distraction-blocker-apps/>, and the Tech Community threads linked in the block above
- **Forest:** <https://forestapp.cc/llms-full.txt>, <https://apps.apple.com/us/app/id866450515>, <https://chromewebstore.google.com/detail/forest-stay-focused-be-pr/kjacjjdnoddnpbbcjilcajfhhbdhkpgk>, <https://addons.mozilla.org/en-US/firefox/addon/forest-stay-focused-be-present/reviews/>, <https://en.wikipedia.org/wiki/Forest_(application)>, <https://www.change.org/p/forest-respect-pro-users-and-restore-the-features-we-already-paid-for>; Reddit threads through the Arctic Shift archive
- **Voice of the user and the wider field:** Microsoft Store reviews for [Deep Focus](https://apps.microsoft.com/detail/9pddb0jvq277), [Cisdem AppCrypt](https://apps.microsoft.com/detail/xpdfg3mktmp2qs), [Focus Commit](https://apps.microsoft.com/detail/9nnfpjpdk076), [Focus 10](https://apps.microsoft.com/detail/9nblggh5g2xh) and [PowerPom](https://apps.microsoft.com/detail/9p5zscl5qc8w); Hacker News threads <https://news.ycombinator.com/item?id=45085014>, <https://news.ycombinator.com/item?id=44996058>, <https://news.ycombinator.com/item?id=48540689>; Steam Community <https://steamcommunity.com/discussions/forum/10/601913886224047113/>
- **Prices of the others:** <https://www.digitalzen.app/pricing>, <https://www.digitalzen.app/lifetime-price/>, <https://opalapp.com/pricing>, <https://apps.apple.com/us/app/one-sec-screen-time-focus/id1532875441>, <https://rize.io/pricing>, <https://www.rescuetime.com/pricing>, <https://www.focusbear.io/pricing>, <https://www.stayinsession.com/pricing>, <https://flow.app/pricing>, <https://appblock.app/premium/> (no amounts shown; unverified), <https://www.proginosko.com/leechblock/>
