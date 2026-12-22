# Cold Turkey Blocker

All facts below were checked on **2026-11-18**. "Unverified" means I found no source or only one weak one.
I could not run the app; nothing here is from hands-on use.

## Snapshot

- **What it is:** a strict website and app blocker for Windows and macOS, built since 2010 by one developer (Felix, Cold Turkey Software, Inc., Canada). Its selling point is that a locked block is very hard to undo.
- **Who buys it:** students, writers, remote workers and people with ADHD or compulsive browsing/gaming who have already defeated softer blockers; also some parents (password lock).
- **Price:** free tier (websites only) or **Pro at $45 USD one-time**, valid on every Windows and Mac computer you personally use.

## Pricing

| Item | Price / terms | Source |
| --- | --- | --- |
| Blocker Free | $0. Website blocking, website exceptions, timed blocks, statistics. | [pricing](https://getcoldturkey.com/pricing/) |
| Blocker Pro ("Lifetime Access") | **$45.00 USD** one-time (GBP 35.00 and CAD 49.00, tax included). Adds app blocking, scheduled blocks, application password, "all locking features", custom user selection, breaks and allowances. | [pricing](https://getcoldturkey.com/pricing/) |
| Micromanager Pro (sibling) | $19.99 USD one-time. App allowlist for short sprints. | [micromanager pricing](https://getcoldturkey.com/micromanager/pricing/) |
| Writer Pro (sibling) | $14.99 USD one-time. Full-screen writing lock. | [writer pricing](https://getcoldturkey.com/writer/pricing/) |
| Bundle | "Save 10% when you buy all three." | [compare](https://getcoldturkey.com/compare/) |

- **How the price was read:** the pricing page shows no number in its HTML; the amount is filled in by the Paddle checkout widget. I read the figures from the price lookup that widget calls for the page's product IDs (598305, 601196, 601190), for US, GB and CA.
- **Model:** one-time, no subscription ("Pay once, own forever"), free lifetime updates.
- **Trial:** 7-day Pro trial, started from inside the free version. Micromanager and Writer have no trial.
- **Refund:** full refund within 30 days "for any reason". The terms add that more than 2 refund requests counts as abuse, and that Paddle may shorten the window for some payment methods ([terms](https://getcoldturkey.com/terms/)).
- **Devices:** no numeric limit. One key covers "all computers that you personally use", Windows and macOS. Personal use only; organisations need a separate licence.
- **Discounts:** 20% for students (student email required). One reviewer says other coupons were withdrawn.
- **Price history (from users, not the vendor):** 25 CAD in 2018 ([AlternativeTo](https://alternativeto.net/software/cold-turkey/about)); $39 in TechRadar's June 2022 review; $35 named by a 2023 Trustpilot reviewer; $45 now. Third-party 2026 articles still quote $39, so they are stale.

## Feature checklist

| Feature | Answer | Note |
| --- | --- | --- |
| Blocks desktop apps | Yes (Pro only) | By exe, by folder, by Microsoft Store app, or by window title. Blocked exes cannot be moved or renamed during a block. |
| Blocks games / launchers | Yes (Pro only) | Folder blocking is the suggested way for Steam and Discord. Free tier cannot block any app. |
| Blocks websites (and how: extension, hosts file, VPN/proxy, driver) | Yes (Free) | Browser extension in every browser, with incognito access and all-site access. Unsupported browsers can be blocked; the browser is closed if the extension is disabled. A 2024 third-party guide also describes hosts-file entries; unverified for the current version. |
| Allowlist mode (block everything except) | Partial | Websites: yes (`*.*` plus exceptions). Apps: no in Blocker by design; that is sold separately as Micromanager. |
| Per-app or per-site time budgets / daily limits | Yes (Pro) | Allowances per block (rolling window, or per day/week/month), "sessions" (number of uses) and earned "reward" breaks. Budgets attach to a block list, not to one app. |
| Recurring schedules | Yes (Pro) | Weekly grid, drag to create, 5-minute steps, repeats every week. |
| Strictness levels / locked mode that cannot be ended early | Yes | Lock types: timer, time range, random or custom text, delay, schedule, restart, password. |
| Bypass resistance (Task Manager, uninstall, clock change, safe mode) | Yes (strong, not total) | Uninstaller fails while locked; options to block Task Manager, date/time settings and the installer; background service restarts blocking. Safe Mode: one reviewer claims it works as a bypass (unverified). A third-party guide documents disabling the service through msconfig. |
| Escape hatch (password, random text, delay) | Yes | Random text 1–5000 characters, delay 1 minute–40 days, password, restart. Also "Pause for a Cause": pay for a 10-minute break, proceeds to WWF Canada (can be switched off). A timer lock has no in-app exit. |
| Focus timer / Pomodoro | Partial | Pomodoro exists only as a break pattern on a block. No session, sprint or countdown concept in the main product. |
| Breaks and cycles | Yes (Pro) | Pomodoro, allowance, reward, text-gated and delay-gated breaks. |
| Task list / intention per session | No | Not documented anywhere. |
| Stats / history | Yes (Free) | Time on sites and apps, top 5/10, by user and block. Tracks usage, not focus sessions. |
| Streaks, goals or gamification | No | None documented. |
| Journal / notes / export | Partial | No journal. Statistics export to JSON; blocks and lists import/export. |
| Sleep or bedtime blocking | Yes | "Device Blocks" (formerly Frozen Turkey) lock, log off or shut down the PC on a timer or schedule. |
| First-run onboarding quality | Partial | No guided wizard documented. Install, then add and configure an extension per browser. Reviewers report a learning curve (see Polish). |
| Tray / hotkeys / quick start | Partial | Tray icon with quick timers, start with Windows, command-line interface. No global hotkeys documented. |
| Notifications | Yes | Configurable advance warnings for block start/end, breaks, allowance running out, app blocks. |
| Dark / light themes | Yes | Dark theme added in version 4.0. |
| Accessibility (keyboard, screen reader) | Unknown | No statement found. Only in-list shortcuts (Ctrl+F, Ctrl+A, Delete, Enter) are documented. |
| Languages | Unknown | Chrome extension listing shows English only; desktop app languages not stated. Likely English only (unverified). |
| Sync across devices / account required | No / No | No account, no sync. A product key is emailed after purchase. |
| Platforms (Windows, Mac, iOS, Android, browser extensions) | Windows, Mac | Windows 11/10/8.1/7; macOS 10.14 to 26. Extensions for about 17 browsers. No iOS, Android, Linux or ChromeOS. |
| Needs admin rights / installs a service or driver | Yes | Admin needed to install ("there's no way around this"). Runs a background Windows service. No driver mentioned. |
| Signed installer / trust signals | Unknown | Installer signature not checked. Signals: 16 years old, named developer, Paddle as seller, Chrome extension 4.6 from 2.4K ratings and 200,000 users, Trustpilot 3.8 from 81 reviews (profile unclaimed). |
| Privacy posture (what leaves the machine) | Strong | Settings and stats stay local. Sent: licence activation counts and update checks; connection logs kept up to 2 months. Website uses self-hosted Matomo without cookies. |
| Support and update cadence | Email only, active | Human email support, reply in 1–2 business days, no phone. Six releases from April 2025 to March 2026; latest is 4.9(2) on 1 March 2026, so nothing new in 8 months. Legal pages updated 15 October 2026. |

## What users value

1. **It really cannot be cheated in a weak moment.** "Locks extremely difficult to bypass." ([Trustpilot](https://www.trustpilot.com/review/getcoldturkey.com), May 2026). Chrome store, Oct 2026: "it blocks everything and you literally cannot cheat it" ([Chrome Web Store](https://chromewebstore.google.com/detail/cold-turkey-blocker/pganeibhckoanndahmnfggfoeofncnii/reviews)).
2. **Pay once.** "One time purchase price for life is unheard of in the modern SaaS world" ([Trustpilot p2](https://www.trustpilot.com/review/getcoldturkey.com?page=2), Feb 2026). This is the most repeated praise after strictness.
3. **Fast, personal support from the developer.** "they got back to me in less than an hour with a clear fix" ([Trustpilot p2](https://www.trustpilot.com/review/getcoldturkey.com?page=2), Feb 2026).
4. **One tool for sites, apps and games.** "Blocks websites AND apps." ([Trustpilot](https://www.trustpilot.com/review/getcoldturkey.com), Apr 2026). An AlternativeTo user names Steam on a schedule as the reason they chose it.
5. **Depth of control.** "It has all the options you could ever want to customise your blocking settings" ([Trustpilot p4](https://www.trustpilot.com/review/getcoldturkey.com?page=4), Dec 2025).
6. **Accountability with another person.** "My wife's got the password should I need to unlock it." ([Hacker News](https://news.ycombinator.com/item?id=34385050), Jan 2023).
7. **Unlock by waiting, not by willpower.** A reviewer uses a 1–3 hour delay to unlock ([Trustpilot p2](https://www.trustpilot.com/review/getcoldturkey.com?page=2), Nov 2025).
8. **Scheduled evenings and shutdowns.** A reviewer schedules nightly device shutdowns ([Trustpilot](https://www.trustpilot.com/review/getcoldturkey.com), Jun 2026); a parent uses schedules so children still reach online school ([Trustpilot p4](https://www.trustpilot.com/review/getcoldturkey.com?page=4), Aug 2023).
9. **A free tier that already works.** "I actually can't get around in a moment of weakness" ([Trustpilot p2](https://www.trustpilot.com/review/getcoldturkey.com?page=2), Nov 2025, free version).
10. **Indie and local.** A Hacker News user recommends Pro partly because "it's indie software" ([Hacker News](https://news.ycombinator.com/item?id=18954571), Jan 2019).

## What users complain about

1. **Locked out of the browser or the whole PC.** "Completely locked me out from using browsers entirely and was a huge pain to try to uninstall." ([Trustpilot p3](https://www.trustpilot.com/review/getcoldturkey.com?page=3), May 2025). A student set the whole-computer lock by mistake and needed the developer to recover.
2. **Hard to remove; some call it malware-like.** "This software deeply integrates into the operating system, making it very difficult to uninstall!" ([Trustpilot p3](https://www.trustpilot.com/review/getcoldturkey.com?page=3), Feb 2025). An Oct 2026 review is titled "To fix it-- restore to Factory Settings."
3. **The browser gets closed even when the extension is installed.** "Horrible, keeps closing Chrome even though I have the extension installed." ([Trustpilot p2](https://www.trustpilot.com/review/getcoldturkey.com?page=2), Mar 2026). A Chrome update once broke the extension: "Chrome is shut down after 30 seconds."
4. **App blocking is behind the paywall.** "basic features like blocking EXE is paid walled" ([Trustpilot](https://www.trustpilot.com/review/getcoldturkey.com), Aug 2026).
5. **The price went up.** "Cold Turkey Blocker now costs double what it was when I first used it" ([Trustpilot p4](https://www.trustpilot.com/review/getcoldturkey.com?page=4), Feb 2022). It has risen again since.
6. **Crashes and odd behaviour on Windows.** A 2-star review titled "not working correctly 30-90% of time" reports crashes and blocks firing with multiple Windows accounts ([Trustpilot p3](https://www.trustpilot.com/review/getcoldturkey.com?page=3), Jul 2025).
7. **Setup is confusing at first.** "The set up is a bit confusing" ([Trustpilot p3](https://www.trustpilot.com/review/getcoldturkey.com?page=3), Jul 2024); a 10-year user: "there is a slight learning curve". TechRadar says it can seem complicated without a step-by-step guide.
8. **The interface looks old.** "UI looks a bit dated compared to newer focus apps." ([MakerStack](https://makerstack.co/reviews/cold-turkey-blocker-review/), Apr 2026; weak source, see gaps). A Trustpilot fan also asks for a modernised design.
9. **The extension needs access to every site.** "The application REQUIRES access to read and change user data on all websites." ([AlternativeTo](https://alternativeto.net/software/cold-turkey/about), Nov 2022).
10. **Mac is slower and easier to bypass.** "Very easily bypassed at least on MacOS unfortunately." ([Hacker News](https://news.ycombinator.com/item?id=49540394), Sep 2026). Several 1-star Trustpilot reviews are Mac slowdowns. Less relevant to a Windows launch, but it colours the overall score.

Looked for and not found: antivirus or SmartScreen warnings (no report in any source read), and "abandoned" claims (one 2023 reviewer instead praises regular updates). One reviewer says a refund was refused and that Safe Mode bypasses it (Trustpilot, Apr 2026); a single unverified claim.

## Polish

- **Steps to a first block (from the vendor's guide and reviews):** download; run the installer with admin rights; install the extension in each browser and grant incognito and all-site access; open Blocks, edit the default distraction list or import a category; switch the block on; optionally lock it. TechRadar (2022) timed the install at "a couple of minutes". No in-app wizard is documented.
- **Where new users stumble:** the extension step. Reviews describe install-and-verify loops and browsers closing after a 60-second grace period. The failure looks like the product attacking the user.
- **Mistakes are expensive.** The recovery path for a wrong lock is emailing the developer or following a reinstall page. The vendor's own FAQ entry is titled "I've made a terrible mistake."
- **Interface:** last major redesign was version 4.0 (undated in the release notes; year unverified). Opinions split: "nice UI" and "sleek design" from fans, "dated" from a 2026 reviewer. Dense settings: about ten strictness switches, seven lock types, six break types.
- **Block page:** a full page with a motivational line ("Goodbye X. Hello hobbies!") and remaining break time.
- **Rough edges seen:** the 4.9(2) release note warns that updating will switch on disabled blocks unless autostart settings are cleared first; the site's 404 page has a typo. Small, but consistent with a one-person product.
- **Tone of trust:** plain, personal ("My name is Felix and I make a living supporting this software"), public WWF donation totals ($126,182 CAD), and an AI policy saying the code is almost entirely hand-written.

## Lessons for Basalt

**Worth copying**

1. **State the licence in one generous sentence.** "All computers you personally use" plus a 30-day refund is repeated by reviewers word for word. Basalt's "up to 3 devices" is tighter; say it plainly and consider matching the 30-day refund.
2. **Graded exits instead of all-or-nothing.** A delay to unlock and a typed-text challenge are the most praised lock types. Sealed could offer "wait N minutes to end early" without needing admin rights.
3. **Time budgets.** "30 minutes of Discord a day" (allowances) is Cold Turkey's most distinctive feature after locks and Basalt has no equivalent.
4. **Block by folder and by window title.** Launchers move their exe on update; folder rules solve this for Steam and Discord without drivers.
5. **Usage stats that suggest what to block.** "Numbers don't lie": show the top time sinks and offer to add them to the blocklist.
6. **A named human, fast email replies, dated release notes.** Strictness, the one-time price and support speed are the three most repeated praises.

**Do not copy**

1. **Uninstall prevention, admin install and a background service.** These produce the worst reviews ("restore to Factory Settings"). Basalt's no-admin, always-removable design is the answer to them; say so on the site.
2. **Closing the user's browser as enforcement.** It punishes work in progress and breaks whenever a browser updates.
3. **Selling a break.** "Pause for a Cause" earns goodwill for a 16-year-old brand; for a new product it reads as charging people for their weak moment and adds payment and claims risk.
4. **Settings sprawl.** Dozens of switches create the learning curve reviewers mention. Three strengths is easier to explain than seven lock types.

**Where Cold Turkey is weak and Basalt can win**

- **Price:** $14.99 is one third of $45, and app blocking is exactly what Cold Turkey puts behind the paywall. Note its own siblings sit at $14.99 (Writer) and $19.99 (Micromanager, the "sprint" product).
- **It is a blocker, not a focus companion:** no sprint timer, goals, streaks, momentum, journal or per-session intention.
- **Safety:** no admin rights, clean uninstall, Soft and Firm strengths, and nothing that can lock someone out of email or banking. Works on school or work PCs where the user has no admin account.
- **First run:** a 3-step guided start against a manual, extension-heavy setup.
- **Where Basalt loses, honestly:** websites (Cold Turkey blocks them properly, for free), bypass resistance, allowances, Mac support, and 16 years of trust. Do not claim parity on any of these.

## Sources

All checked 2026-11-18.

- https://getcoldturkey.com/ — home page, feature list, claims
- https://getcoldturkey.com/pricing/ — tiers, trial, refund, devices; price via the page's Paddle checkout lookup
- https://getcoldturkey.com/micromanager/pricing/ and https://getcoldturkey.com/writer/pricing/ — sibling prices
- https://getcoldturkey.com/compare/ — product comparison, bundle, why no app allowlist
- https://getcoldturkey.com/features/ — locks, breaks, autostart, strictness
- https://getcoldturkey.com/support/ and https://getcoldturkey.com/support/user-guide/ — FAQ and user guide
- https://getcoldturkey.com/support/system-requirements/ — OS, browsers, admin rights
- https://getcoldturkey.com/news/ — release notes
- https://getcoldturkey.com/privacy/ , https://getcoldturkey.com/terms/ , https://getcoldturkey.com/ai/ , https://getcoldturkey.com/story/ , https://getcoldturkey.com/donations/
- https://www.trustpilot.com/review/getcoldturkey.com (pages 1–4) — 81 reviews, TrustScore 3.8
- https://chromewebstore.google.com/detail/cold-turkey-blocker/pganeibhckoanndahmnfggfoeofncnii/reviews — 4.6, 2.4K ratings, 200,000 users
- https://alternativeto.net/software/cold-turkey/about — 4.6 from 8 ratings, user comments
- Hacker News comments: https://news.ycombinator.com/item?id=34385050 , https://news.ycombinator.com/item?id=49540394 , https://news.ycombinator.com/item?id=18954571 , https://news.ycombinator.com/item?id=45946704 , https://news.ycombinator.com/item?id=42797482
- https://www.techradar.com/reviews/cold-turkey — review, 29 June 2022
- https://www.producthunt.com/products/cold-turkey/reviews — 2 reviews only
- https://www.windowsdigitals.com/uninstall-cold-turkey-during-a-block/ — removal guide, updated May 2024
- https://www.digitalzen.app/blog/cold-turkey-vs-freedom/ — competitor's blog, used only to cross-check the $45 price
- https://makerstack.co/reviews/cold-turkey-blocker-review/ and https://webiano.digital/cold-turkey-is-the-rare-focus-app-with-teeth/ — generic reviews with no evidence of testing; low weight

## Confidence and gaps

- **Reddit was not read.** Reddit blocks this research tool, so r/productivity, r/ADHD, r/nosurf, r/getdisciplined and the vendor's own r/coldturkeyblocker are missing. Blog posts claiming to summarise Reddit were not used as evidence. This is the largest gap; a person should skim r/coldturkeyblocker.
- **No hands-on run.** Onboarding, time to first block and interface quality come from the vendor's guide and reviews. No screenshots or videos were inspected.
- **Price:** high confidence for USD 45.00 today, but it comes from the checkout lookup, not visible page text. Regional prices differ.
- **Free versus Pro locks:** the pricing page lists "all locking features" as Pro, while the guide marks only the password lock as Pro. Which locks are free is unverified.
- **Unverified:** installer code signing; antivirus or SmartScreen behaviour; languages; screen reader and keyboard access; whether the current version still edits the hosts file; the Safe Mode bypass; Windows on ARM (4.9(1) says "arm64 support (except interface)" without naming the OS).
- **Not found:** Microsoft Store listing, G2 or Capterra pages, Edge add-on reviews (page did not load), MalwareTips thread (blocked).
- **Review bias:** Trustpilot's profile is unclaimed and small (81 reviews, 68% five-star, 25% one-star); many 1-star reviews are macOS. Counts and scores will drift.
