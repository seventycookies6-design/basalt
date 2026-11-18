# FocusMe

Researched 2026-11-18. Not installed or run: everything below comes from the vendor's site and docs, public reviews and forum comments. "Unverified" marks anything I could not confirm at a primary source.

## Snapshot

- **What it is:** a heavyweight website + app + game blocker (Reclaim Time Ltd, London) for Windows, Mac, Linux, Android and iPhone, built around "plans" with schedules, time budgets, forced breaks and an Enforced Mode that cannot be stopped.
- **Who buys it:** people who have already beaten softer blockers: self-described addicts (gaming, porn, doomscrolling), ADHD users, students in exam season, plus parents. Many reviewers are 4–9 year customers.
- **Price:** $17.95/month, $119.40/year or $449 lifetime, after a 14-day trial; 5 computers + 2 phones per licence.

## Pricing

Source: <https://focusme.com/pricing/> (raw page text checked 2026-11-18), cross-checked with <https://focusme.com/faq/> and <https://focusme.com/llms.txt>.

| Tier | Price | Model | Notes |
| --- | --- | --- | --- |
| Monthly | $17.95 / month | Subscription | Cancel any time (by emailing support, per the FAQ) |
| Yearly ("Best value") | $119.40 / year ($9.95/mo equivalent) | Subscription | The plan the vendor recommends |
| Lifetime | $449 once | One-time | "every future update, for as long as FocusMe exists" |
| Student / teacher | 30% off any plan | Discount | Needs a valid student email |
| Financial assistance | Not stated | — | Mentioned on the pricing page with no terms |

- **Free tier:** none on desktop. The Android and iPhone apps are free to download with blocking, schedules and limits; paid "Premium" adds sync and is included with a desktop licence.
- **Trial:** 14 days, full features, no card. It does need a name, email and password to start.
- **Refund:** 60-day "unconditional" money-back guarantee, processed by support within 24 hours (vendor claim).
- **Devices:** 5 computers (Windows, Mac or Linux) + 2 phones or tablets per licence. Not to be shared between users, except a parent with children under 18.
- **Payments:** card or PayPal through Paddle.
- **Price history (user reports, not vendor-confirmed):** a 2023 Trustpilot reviewer cites "a 3-year license for $50"; a blogger reports paying $19.99 once. The current prices are several times higher than what long-term fans paid.
- **Against Basalt:** one year of FocusMe costs about 8× Basalt's planned $14.99 lifetime; FocusMe's own lifetime is about 30×.

## Feature checklist

| Row | Answer | Note |
| --- | --- | --- |
| Blocks desktop apps | Yes | By process name, file path, window title or folder; a blocked app is "closed or minimised the moment it opens" with a message naming the plan. Includes Microsoft Store apps. |
| Blocks games / launchers | Yes | Steam, Epic, Battle.net, Riot, Roblox, Xbox, Discord named; can point at a whole Steam library folder. |
| Blocks websites (and how: extension, hosts file, VPN/proxy, driver) | Yes | The desktop app reads URLs and window titles in every browser with no extension; a free Chrome/Edge/Firefox extension makes it "faster and more precise". A "Network block" exists in the standard (admin) install; its mechanism is not stated (unverified). Matches by URL, partial URL, page title or RegEx; can block YouTube Shorts only. |
| Allowlist mode (block everything except) | Yes | "Block the whole internet except the sites you allow" and a whitelist-only "Block Entire Computer". |
| Per-app or per-site time budgets / daily limits | Yes | Hourly, daily, weekly or monthly budgets, session limits and launch-count limits per target. |
| Recurring schedules | Yes | Weekly Schedule, Multi-Day Plan, different rule per interval. |
| Strictness levels / locked mode that cannot be ended early | Yes | Unlocked → Gentle Guidance → Firm but Flexible → Lock it Down, plus Enforced Mode: cannot be stopped or weakened, "can only ever be made stricter". |
| Bypass resistance (Task Manager, uninstall, clock change, safe mode) | Yes | Restarts itself if killed; can block Task Manager, terminals and Windows Settings; Protect Uninstall hides it from Installed apps; own internet-verified clock; optional launch in Safe Mode (needs the admin service). |
| Escape hatch (password, random text, delay) | Yes | Random characters (5 / 10 / 25, configurable up to 2000), stop delay, capped pauses, password, accountability-partner approval, and an "assisted stop" by support with an optional self-set commitment fee and a wait of up to 90 days. |
| Focus timer / Pomodoro | Yes | Quick Timer and a Pomodoro schedule mode, with an always-on-top floating timer window. |
| Breaks and cycles | Yes | Enforced full-screen Screen Breaks with minimum break time, skip challenge and postpone protection. |
| Task list / intention per session | Partial | A built-in Tasks list (priorities, due dates, recurring, streaks). No per-session intention prompt found (unverified absence). |
| Stats / history | Yes | Activity tab: active time per app/site, blocks, "time reclaimed", today / last 7 days / calendar; optional AI Coach weekly reports. |
| Streaks, goals or gamification | Partial | Streaks on tasks and a "Time Goal" rule mode. No score or momentum mechanic found. |
| Journal / notes / export | Partial | No journal found. Activity exports to CSV; plans export to .FMP files. |
| Sleep or bedtime blocking | Yes | Via schedule (e.g. 11pm–7am nightly), a "Block Your PC at Night" guide and a sleep plan in the Plan Library. Not a dedicated feature. |
| First-run onboarding quality | Yes (recently reworked) | Theme pick, then Quick Setup: "What are you fighting?", "How bad is it, honestly?", Ready, with an automatic 10-minute demo session. Sign-up comes first. Reviewers still call the wider app complicated. |
| Tray / hotkeys / quick start | Partial | Runs from the tray, Quick Timer, command-line start/stop/list. Global hotkeys: unknown. |
| Notifications | Yes | Block notifications, sounds, quiet hours, time-left warnings. |
| Dark / light themes | Yes | Dark Theme toggle; theme chosen on first run. |
| Accessibility (keyboard, screen reader) | Unknown | Font Scale (Normal / Large / Extra Large) is documented; keyboard and screen-reader support are not mentioned anywhere I found. |
| Languages | Partial | A Language setting exists and the changelog mentions "Italian and other translations"; the list and count are unverified. |
| Sync across devices / account required | Yes / effectively yes | Plans, tasks and daily totals sync when signed in. Starting the trial requires an email and password; offline/key activation exists. Android sync is "in development" per the FAQ, while the Windows page says it syncs (vendor pages disagree). |
| Platforms (Windows, Mac, iOS, Android, browser extensions) | All five + Linux | Windows 10/11 64-bit (llms.txt still says Windows 7+), macOS 10.13+, Debian-based Linux, Android, iOS 16+, Chrome/Edge/Firefox/Safari add-ons. |
| Needs admin rights / installs a service or driver | Yes (standard install) | UAC prompt, installs to Program Files, optional "Extra Protection Service". A separate non-admin installer exists with weaker protection. Driver: unknown. |
| Signed installer / trust signals | Yes (vendor claim) | EV code-signing certificate on Windows, Apple notarisation, UK company address, Paddle checkout, Trustpilot 4.8 from 857 reviews. Signature not independently checked. |
| Privacy posture (what leaves the machine) | Mixed | Never signed in: only licence/trial checks (device ID, computer name, OS, version, key or trial email). Signed in: plans, blocklists, protection settings "including any plan or settings passwords", tasks and daily per-site/app totals sync by default. Weekly totals go to Customer.io for recap emails. AI Coach (opt-in) receives site/app names with times. Full URLs and page titles "never leave your PC". |
| Support and update cadence | Yes (very active) | About 40 desktop release entries dated 8 Oct–18 Nov 2026 on the changelog, several per day at times. Support is the most-praised thing on Trustpilot; the vendor says it is not 24/7. |

## What users value

1. **Enforced mode really holds.** A student who tries to get round it every ten minutes: "force mode is too hard to bypass." — Reddit r/IBO, 2026-02-05, <https://reddit.com/r/IBO/comments/1qvorpl/adhd_m26_students/o3p514k/>. Also Trustpilot, A.R, 2026-05-06: "almost impossible to bypass, especially when a plan is enforced."
2. **A painful but possible exit.** "requires you to enter a 999 character password before 'stopping' any limits" — r/LifeProTips, 2026-01-24, <https://reddit.com/r/LifeProTips/comments/1qkj055/lpt_request_how_do_you_stop_doomscrolling_before/o1ds8kn/>. Another user describes "an annoying as hell password combination" to reach games in work hours (r/CPTSD_NSCommunity, 2026-03-26).
3. **Friction with flexibility beats a hard wall for some.** A 4★ reviewer says full-lock tools backfired and FocusMe's pause system is the balance that counts — Trustpilot, Tiger Yi, 2026-07-22, <https://www.trustpilot.com/review/focusme.com?stars=4>.
4. **Daily limits for games, not just bans.** "the most comprehensive focus app/website blocker I have ever used", recommended for daily gaming limits — r/StopGaming, 2026-08-09, <https://reddit.com/r/StopGaming/comments/1vjhj01/how_to_curb_gaming_addiction/p2mwg3a/>.
5. **Someone else can hold the key.** Plans can need "permission from a friend or family member" — r/counterstrike2, 2026-05-30, <https://reddit.com/r/counterstrike2/comments/1tpeafd/turning_30_but_still_gaming_all_day_long/oopjaa0/>. A r/nosurf user had their husband set an unknown password (2026-01-08).
6. **Fast, human support.** The dominant theme of recent 5★ reviews: "Receptive, helpful, fast response time." (2026-10-28) and "support even answers on weekends" (2023) — <https://www.trustpilot.com/review/focusme.com?sort=recency>.
7. **Longevity and visible upkeep.** "I use it since 9 years and it just… works fine" (2026-10-06); "It is updated and improved regularly." (2026-10-02) — Trustpilot.
8. **Apps and sites in one tool on Windows.** It "nukes all unrelated websites and apps on your windows device" — r/IBO, 2026-09-01, <https://reddit.com/r/IBO/comments/1w3t05x/i_am_pretty_worried_after_a_terrible_dp1_year/p73mjje/>.
9. **No network slowdown.** "it does NOT slow down your network!" — Trustpilot, Jim Muir, 2026-09-15.

## What users complain about

1. **Complicated, dated interface.** "Terrible app, horrible UI and insanely complicated" (Trustpilot 1★, 2024-04-11); "the UI looks like it's from 2005" (r/ADHD, 2026-02-18, <https://reddit.com/r/ADHD/comments/1r829qd/is_there_any_good_app_blocker_for_windows/o61tmky/>); "Once you figure out how to use it lol" (r/nosurf, 2026-01-08). One user left for a competitor rather than learn it (Trustpilot 1★, 2023-12-18).
2. **Confusing setup that leaves things unblocked.** "It is difficult to follow directions for customizing the program" and sites got through — Trustpilot 3★, 2026-10-22, <https://www.trustpilot.com/review/focusme.com?stars=1&stars=2&stars=3>.
3. **Bugs and glitches.** "even though I have it set to not open on startup it inevitably does", plus pop-ups and freezing other programs (Trustpilot 3★, 2026-08-21); "buggy beyond belief" on Mac (2★, 2026-03-04); a statistics page with bugs (4★, 2023).
4. **Lock-in that goes wrong destroys trust.** After a trial ended, the login screen locked and a schedule was forced: "a very dangerous app to use or rely on" (Trustpilot 3★, 2023-09-23). Another had the PC "restarting everytime I tried to turn it off" (1★, 2023-10-28). The vendor's own changelog for 8.2.0.2 (17 Nov 2026) fixes a locked plan that kept blocking after a trial ended while showing as paused.
5. **Performance.** "It consumes a lot of RAM and doesn't consistently work cleanly" (Trustpilot 1★, 2024-12-16); "occasional CPU usage spikes" (4★, 2025-04-30); "terribly slow" plan setup on a Surface Go 2 (3★, 2023-05-07).
6. **False positives and collateral damage.** "it also closes tabs from sites I didn't say to close" (Trustpilot 4★, 2021-10-21); a broad filter "blocked and essentially deleted those pages with no way to restore them" (Chrome Web Store, 2022-12-12).
7. **Flaky browser extension.** Chrome Web Store rating 3.5/5 from 22 ratings, about 6,000 users: "requires reinstallation multiple times a day" (2024-12-12); "Always says addon is not found" (2024-08-26) — <https://chromewebstore.google.com/detail/focusme/bnejcfloclhfpfkmgglhdblllgeealgf/reviews>.
8. **Price.** A former user switched to free SelfControl: "can't beat the price" (r/productivity, 2026-04-16, <https://reddit.com/r/productivity/comments/1snaeal/website_blocking_on_a_timer_rather_than_a_schedule/ogkm0pp/>); "it's paid so you might want to check the free options first" (r/SeriousConversation, 2026-01-29); a Trustpilot 2★ regrets paying for a year (2025-04-27).
9. **Weak mobile side.** "kinda works but it is buggy" on Android (Reddit, 2026-07-08); Android blocking "could be avoided easily" (Trustpilot 4★, 2025-02-27).
10. **Not child-proof.** "They found ways to bypass the restrictions." — Trustpilot 2★, parent, 2022-05-19.

Not found: complaints about antivirus or SmartScreen warnings. That fits the EV-signed installer but is an absence of evidence, not proof.

## Polish

- **Sign-up before software.** The site's main action is a name/email/password form; the installer comes after. Basalt needs no account, so its first minute is shorter by design.
- **First run (from the docs, not run):** pick a theme → "What are you fighting?" (work distractions, adult content, social media, gaming; each becomes a plan) → "How bad is it, honestly?" (three strictness presets) → Ready, with a 10-minute demo focus session switched on so the user sees a real block straight away. This flow is new: the 13 Nov 2026 release notes list "An easier first day for new users" and a "cleaner, easier-to-read plan wizard".
- **Time to first block:** plausibly a few minutes through Quick Setup (vendor says "a few minutes"; unverified). The custom wizard is four steps (what, when, how strict, review).
- **Language is plain and honest in the new parts.** Preset names (Gentle Guidance, Firm but Flexible, Lock it Down) and the block message that "says which plan did it" are good. The docs even warn that none of the presets makes stopping impossible.
- **Depth shows through.** Settings has five tabs and a long Protection list (process, config, PowerShell history, startup cleaners, terminals, clock, safe mode, addon verification levels). Reviewers call this "clunky", "tricky" and "Highly Configurable But Lacking in Polish" (Trustpilot, 2024-04-16).
- **Rapid patching cuts both ways.** Six desktop releases on 16–18 Nov 2026 shows a live product, and also a stream of regressions in protection, trials and sync.
- **Marketing sprawl.** Eleven "vs" pages, six "alternatives" pages and a dozen use-case pages. The product is positioned for addiction recovery and parental control as much as for focus.

## Lessons for Basalt

**Worth copying**

1. **Name the block.** Every blocked app shows which plan closed it and why. Basalt's Firm and Sealed closures should always say which sprint and blocklist did it.
2. **A demo block inside onboarding.** FocusMe starts a 10-minute session at the end of Quick Setup so the user sees it work. Basalt's 3-step first run should end with a real, short sprint.
3. **Start from the problem, not the settings.** "What are you fighting?" maps answers to ready plans. Basalt's templates and profiles could be chosen the same way (games, chat, launchers).
4. **Graded friction between Firm and Sealed.** Short random-character challenges and capped pauses are what users praise most after Enforced Mode. A typed challenge or short wait before ending a Firm sprint early is cheap to build and needs no admin rights.
5. **Honesty about each strength.** State in the app what Sealed can and cannot stop. FocusMe tells users its presets do not make stopping impossible; Basalt, with no service or driver, must be even clearer.
6. **A 60-day, no-questions refund and a public changelog.** Both are trust signals a $14.99 product can match at almost no cost.

**Deliberately not copying**

1. **The anti-tamper arms race** (blocking Task Manager, hiding from Installed apps, safe-mode launch, an admin service). It conflicts with Basalt's no-admin, timid-blocker rule, and it is exactly where FocusMe's worst reviews come from: machines that would not shut down, plans stuck after a trial ended.
2. **Account and cloud sync by default.** FocusMe syncs blocklists, per-app daily totals and even plan passwords once signed in. Basalt's "no account, nothing leaves the machine" is a real difference; keep it.
3. **Subscription pricing and a $449 lifetime.** Price is a stated reason people leave for free tools. $14.99 once is the pitch.
4. **Everything-configurable plans** (RegEx, rule modes per interval, addon verification levels). The most repeated complaint is complexity. Basalt should stay a sprint timer with three strengths.

**Where FocusMe is weak and Basalt can win**

- **Price:** 8× per year, 30× for lifetime.
- **Simplicity and looks:** "UI from 2005" and "insanely complicated" against a clean three-strength timer.
- **Privacy:** no sign-up, no sync, no AI coach reading activity.
- **No admin, clean uninstall:** FocusMe's standard install wants UAC and a service and can resist removal.
- **Focus as the product:** FocusMe has no journal, no momentum score and no daily sprint goal; its identity is blocking, with Pomodoro as one schedule mode.
- **Where Basalt loses and should say so:** website blocking, time budgets, hard bypass resistance and mobile. Do not claim parity on any of them.

## Sources

All checked 2026-11-18.

- <https://focusme.com/pricing/> — prices, trial, refund, devices
- <https://focusme.com/features/> — feature list
- <https://focusme.com/windows/> — Windows specifics, strictness levels, version 8.2.0.4
- <https://focusme.com/faq/> — admin rights, EV signing, sync, privacy summary, refunds
- <https://focusme.com/changelog/> — release cadence and fixes
- <https://focusme.com/privacy-policy/> — section 20, what the desktop app sends (last updated 17 Nov 2026)
- <https://focusme.com/how-it-works/>, <https://focusme.com/focusme-vs-cold-turkey/>, <https://focusme.com/llms.txt>
- <https://docs.focusme.com/quick-start.md>, <https://docs.focusme.com/installation.md>, <https://docs.focusme.com/concepts/settings.md>, <https://docs.focusme.com/concepts/plan-protection.md>, <https://docs.focusme.com/concepts/commitment-settings.md>, <https://docs.focusme.com/advanced/uninstall.md>, <https://docs.focusme.com/concepts/activity.md>
- <https://www.trustpilot.com/review/focusme.com?sort=recency>, <https://www.trustpilot.com/review/focusme.com?stars=4>, <https://www.trustpilot.com/review/focusme.com?stars=1&stars=2&stars=3> — TrustScore 4.8, 857 reviews, 70 in the last 12 months
- <https://chromewebstore.google.com/detail/focusme/bnejcfloclhfpfkmgglhdblllgeealgf/reviews> — extension reviews
- <https://alternativeto.net/software/focus-me/about/> — 3.4 from 7 ratings, 35 likes
- <https://www.producthunt.com/products/focusme/reviews> — 5.0 from 4 reviews, all about four years old
- <https://www.saashub.com/focusme-reviews> — 4 reviews and a list of older Reddit threads
- <https://www.chronoid.app/blog/cold-turkey-vs-focusme> — comparison written by a competitor; used only for the "dense for beginners" view
- Reddit comments, read through the pullpush.io archive (`api.pullpush.io/reddit/search/comment/?q=focusme`), permalinks as listed in the two user sections

## Confidence and gaps

- **High confidence:** pricing, trial, refund, device limits, the feature list, strictness levels, protection settings and privacy details. All come from the vendor's own pages read as raw text today.
- **Medium confidence:** user sentiment. Trustpilot is 87% five-star and mostly "Verified" (invited) reviews, so it leans positive; the complaints come from its 20 one-to-three-star reviews. A search summary said some company replies offer free months for a video call; I did not see that myself (unverified).
- **Reddit:** reddit.com refused direct fetches. Comments were read from a third-party archive and the permalinks were not opened, so wording could differ slightly from the live posts or the posts may since have been deleted. One r/ADHD comment says FocusMe "has a free version"; the vendor lists no free desktop tier, so treat that as the commenter's mistake.
- **Blocked:** G2 and Capterra returned 403. No G2 or Capterra claims are used above.
- **Not checked:** Microsoft Store (no listing found or looked at), Google Play and App Store ratings, YouTube reviews, the community forum.
- **Unknown:** global hotkeys, keyboard and screen-reader accessibility, the language list, whether any kernel driver is installed, how "Network block" works, and whether the Windows build triggers SmartScreen or antivirus warnings in practice.
- **Not run:** onboarding steps, time to first block and UI quality are described from the docs, release notes and reviews. The Quick Setup flow is days old, so older reviews about confusing setup may not reflect it.
- **Vendor inconsistencies seen:** the Windows page says Windows 10+ and version 8.2.0.4 while llms.txt says Windows 7+ and the changelog lists 8.2.0.7; the FAQ says Android sync is in development while other pages say plans sync to Android.
