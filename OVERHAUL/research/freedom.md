# Freedom

Research date: 2026-11-18. Nothing was installed or run; everything below comes from the vendor's site and help
centre, review sites and store listings. "Unverified" means I found no source I trust for it.

## Snapshot

- **What it is:** a cross-platform website and app blocker (first released 2009, developer Eighty Percent Solutions) built around timed or scheduled "sessions" that sync to every device on one account.
- **Who buys it:** writers, students and knowledge workers who want the same block on laptop and phone at once; press coverage (TechCrunch, NYT, Guardian, BBC) leans on that cross-device angle.
- **Price:** free tier capped at 2-hour sessions; Premium $8.99/month or $3.33/month billed yearly; "Forever" one-time, $99.50 on the website today (list $199).

## Pricing

Checked 2026-11-18 at <https://freedom.to/pricing> and <https://freedom.to/plans>.

| Tier | Price | Notes |
| --- | --- | --- |
| Free | $0 | Start-now sessions only, **max 2 hours each**. Includes website, app and whole-internet blocking, custom blocklists, website exceptions (Mac/Windows), sync, unlimited devices. No schedules, no Locked Mode. |
| Premium monthly | $8.99/month | "plus tax where applicable" |
| Premium yearly | $3.33/month billed yearly (App Store lists $39.99/year) | The only tier with a trial: 7 days, then payment is taken automatically |
| Forever | $99.50 one-time, shown struck through from $199 ("50% OFF"; the button carries coupon `NOV2026`) | App Store lists Forever at a flat $199.00. Does not renew. |

- **Premium adds:** scheduling, recurring sessions, "start later" sessions, Locked Mode, sessions longer than 2 hours, partner discounts ("Perks"). Source: <https://support.freedom.to/en/articles/13764747-what-s-included-in-free-and-premium-plans>.
- **Devices:** "Unlimited Devices" on every tier, free included.
- **Trial:** 7 days on the yearly plan only; the billing FAQ says payment "is processed after 7 days", so it converts unless cancelled. Whether a card is required up front is implied, not stated.
- **Refund policy:** **none published.** Neither the terms (<https://freedom.to/terms>) nor the billing FAQ states a refund window. A third-party site claims a 30-day guarantee; unverified, and one Trustpilot reviewer (Sep 2023) says a refund was refused.
- **Tax:** VAT is added to UK and EU website purchases since 21 Oct 2026 (billing FAQ).
- **Website vs stores:** website billing runs through Chargebee in USD and may be discounted; App Store listing also shows $12.99 monthly and $59.99 yearly variants, so store prices can be higher.
- **Conflicting third-party figures (ignore):** some 2026 review blogs still describe a "7 free sessions" trial and a $159.99 lifetime price. Neither matches the vendor's pages today.

## Feature checklist

Answers describe the **Windows client** unless noted.

| Feature | Answer | Note |
| --- | --- | --- |
| Blocks desktop apps | Yes | "Automatically quits selected desktop applications" during a session. One app blocklist per device, not synced. An app must be **running** to be added to the list. |
| Blocks games / launchers | Partial | Any running desktop program can be picked and games are named as an example, but nothing game-specific is documented. A Windows user review says blocked apps are "very easy" to run anyway. |
| Blocks websites (and how: extension, hosts file, VPN/proxy, driver) | Yes | Default on Windows is "Non-Proxy Mode": browser-based blocking in a list of supported browsers (Chrome, Edge, Firefox, Opera, Brave, Vivaldi and others). The alternative is a local system proxy that covers all browsers. Optional extension shows the green block screen. No driver or hosts file mentioned. |
| Allowlist mode (block everything except) | Yes | "Website Exceptions" (Mac/Windows only) plus "block the entire internet". Websites only; no allowlist for apps. |
| Per-app or per-site time budgets / daily limits | No | Not in the Windows client. A search snippet mentions separate browser extensions that "pause, limit and monitor"; unverified. |
| Recurring schedules | Yes | Premium only. Created in the web dashboard, not in the Windows app. |
| Strictness levels / locked mode that cannot be ended early | Partial | One switch, Locked Mode (Premium): no quitting, logging out, turning on exceptions or removing blocked apps mid-session. No graded levels. |
| Bypass resistance (Task Manager, uninstall, clock change, safe mode) | Partial | Optional "Block Task Manager", "Block System Settings", "Run on Startup". Vendor says protection holds only while the app is running with a session active. Users report safe mode and closing the program defeat it. Clock change: unknown. |
| Escape hatch (password, random text, delay) | Partial | With Locked Mode on, the dashboard's "End Session" works **once per 7 days**. No password, typing challenge or delay. Without Locked Mode, one click ends a session. |
| Focus timer / Pomodoro | Partial | A session is a countdown block. "Pomodoro sessions" are focus-sound audio tracks paced 25/5, not a sprint timer. Whether they exist in the Windows client is unverified. |
| Breaks and cycles | No | Nothing documented. |
| Task list / intention per session | No | Nothing documented. |
| Stats / history | Unknown | A search snippet of a features page names "Session Annotation & History", but the live features and plans pages I fetched do not show it. The privacy policy mentions an optional local "Insight" plugin. |
| Streaks, goals or gamification | No | Nothing documented. |
| Journal / notes / export | Unknown | See "Session Annotation" above; no export documented. |
| Sleep or bedtime blocking | Partial | Possible with a recurring evening schedule (Premium). No dedicated bedtime feature. |
| First-run onboarding quality | Partial | Account sign-up, install, log in, then a "Launch Tour" guide. Setup is split between the tray menu and a web dashboard; a reviewer calls the sessions page "confusing". Not run by me. |
| Tray / hotkeys / quick start | Partial | Lives in the system tray (butterfly icon) with "Start a Session". No hotkeys documented. |
| Notifications | Yes | Optional sound and notification on session start and end. |
| Dark / light themes | Unknown | Not documented. |
| Accessibility (keyboard, screen reader) | Unknown | Not documented anywhere I looked. |
| Languages | Partial | iOS listing: English, French, German, Spanish. Windows client languages unverified. |
| Sync across devices / account required | Yes | Sync is the core feature. **An account is mandatory**, even for the browser extension. |
| Platforms (Windows, Mac, iOS, Android, browser extensions) | Yes | Windows, Mac, iOS, Android, Chromebook/Linux (through the Chrome extension), plus Chrome and Firefox extensions. |
| Needs admin rights / installs a service or driver | Unknown | Not documented. Proxy mode changes the system proxy. A search snippet of the help article says Freedom must run as administrator to block apps that run elevated; my direct fetch of that article did not show the line. |
| Signed installer / trust signals | Unknown | Installer signature not checked (nothing downloaded). Trust signals: 17 years old, mainstream press, public dated release notes. Against: Trustpilot 2.7/5 on an unclaimed profile. |
| Privacy posture (what leaves the machine) | Partial | Policy says it does not "track, store, retain, or transmit your app or website use". But account email, blocklists and sessions live on its servers, and it names Google Analytics, Meta Pixel, Microsoft Clarity, Intercom, Chargebee and crash reporters keyed to email or user id. |
| Support and update cadence | Yes | Windows 2.32.1 (Oct 2026), 2.32 (May 2026), 2.31.6 (Jan 2026): three small releases this year, almost all bug and browser-compatibility fixes. In-app human support (vendor claim); user reports of support are mixed. |

## What users value

1. **One block across every device.** TechCrunch (Dec 2025) recommends it "if you want to block distractions across all of your devices at once". <https://techcrunch.com/2025/12/25/the-best-distraction-blockers-to-jumpstart-your-focus-in-the-new-year>
2. **It changes habits for some people.** Trustpilot, Dan, 5★, Mar 2026: "genuinely changed… saved — my life". <https://uk.trustpilot.com/review/freedom.to>
3. **Simplicity.** Trustpilot, Udi, 5★, Apr 2024: "Its simple to use and it just does what it says." (same page)
4. **A pay-once option.** Trustpilot, Elisha, 5★, Nov 2025: "I paid a once off amount for the lifetime of freedom option". <https://dk.trustpilot.com/review/freedom.to>
5. **Locked Mode feels solid when it holds.** App Store review, Nov 2024: "really can't be messed around with". <https://apps.apple.com/us/app/freedom-screen-time-control/id1269788228> (iOS, not Windows)
6. **Human support.** Trustpilot, Lynsey Tiplady, 4★, Apr 2026: "the customer service is really good if you need help". (UK Trustpilot page)
7. **Sync reaches platforms with no native app.** Firefox add-on review, 5★, Dec 2022: "Works great to sync across accounts" (on a Linux laptop). <https://addons.mozilla.org/en-US/firefox/addon/freedom-website-blocker/reviews/>
8. **Schedules that start by themselves.** Praised even in a competitor founder's review, which also credits the "clean" dashboard. <https://www.tryhugo.app/blog/freedom-app-review-2026> (competitor blog; weigh accordingly)

Scale check: the iOS app holds 4.5/5 from about 6.1K ratings. I found no comparable volume of reviews for the Windows client.

## What users complain about

1. **Windows app blocking is weak.** AlternativeTo, j0, 3/5, Feb 2025: "on Windows is it mostly useless, as it is very easy to make a blocked app run." <https://alternativeto.net/software/macfreedom/about/>
2. **Easy to get round.** Trustpilot, Beth, 2★, Dec 2025: "log into safe mode and take away its permission to block things." Anon, 1★, Apr 2024: "you can just close the program and it will allow you to go on any website." <https://dk.trustpilot.com/review/freedom.to>
3. **Doesn't start, or doesn't start with the PC.** Trustpilot, Naomi Browne, 1★, Aug 2025: "Installed the app on my Windows and it literally would not open up." Josefine Poulsen, 2★, Nov 2026: "Doesnt automatically run when you open your pc". (UK and DK Trustpilot pages)
4. **Silent failure.** App Store review, Nov 2024: "Protection will sometimes randomly cease to work." A competitor founder reports the Chrome extension disconnecting on day six with no warning (tryhugo.app, competitor blog).
5. **"Free" that isn't.** Trustpilot, Oscar Cardenas, 1★, Oct 2026: "Free tier only allows setting blocking for 2 hours." Deborah Sedzifa, 1★, Nov 2025: "falsely markets their block tool as free", plus "pop-ups to upgrade".
6. **Billing surprises and refunds.** Trustpilot, Devon Glide, 1★, Mar 2026: "They will charge your credit card without your consent." Constantinos Terzis, 1★, Sep 2023, says a refund was refused. No refund policy is published.
7. **Account and subscription just to block a site.** Firefox add-on, 1★, Feb 2022: "requires you to sign up for an account and then pay a subscription". Another, Jan 2021: "Pricing needs to be much clearer."
8. **Stagnation.** Trustpilot, Ken (lifetime buyer), 3★, Apr 2026: "disappointed at the lack of features being added." The Windows release notes back this up: fixes only since 2024.
9. **Confusing setup.** AlternativeTo, miguelgarza, 4/5, Sep 2024: "the sessions page is confusing/needs a redesign."
10. **Breaks other software.** Not a review but the vendor's own troubleshooting: proxy mode can cut desktop and Store apps off the internet, VPNs conflict, and "some antivirus or security software may block Freedom from running". <https://support.freedom.to/en/articles/4529917-freedom-troubleshooting-for-windows>

Looked for and **not found**: "locked myself out" stories, SmartScreen warnings on install, and crash reports specific to recent Windows builds (the release notes list several crash fixes in 2024–25, which implies they existed).

## Polish

Described from the help centre and reviews; I did not run it.

- **Shape of the app:** a tray menu, not a window. Session start, device and blocklist pickers, options and Locked Mode are menu items; scheduling opens the browser dashboard. The product is really a web service with thin clients.
- **Steps to a first website block:** create account → download and install → log in → pick a preset or custom blocklist → Start a Session. Preset blocklists make this short.
- **Steps to a first app block (longer):** launch the app you want blocked → tray → Manage Blocked Desktop Apps → tick it → Save → open the dashboard → tick "Desktop Apps" for the session → start. Apps that are not running do not appear until you launch them and press Refresh.
- **Block experience:** a calm green screen for websites. In the default Windows mode there is a "brief 1–2 second delay before the block screen appears"; the vendor recommends the extension to remove it. Blocked apps simply quit, and the vendor warns this can lose unsaved work. No warning step is documented.
- **Signs of accumulated workarounds:** options such as "Non-Proxy Mode", "Legacy input blocking" and "Block Fullscreen Browsers" (because some browsers escape the block in fullscreen) expose implementation problems to the user.
- **Marketing vs product:** the site is polished and current; the Windows client changelog is a slow drip of compatibility fixes. A long-standing product that is maintained, not developed.

## Lessons for Basalt

**Worth copying**

1. **Preset blocklists by category** so a first block takes seconds. Basalt's 3-step first run should offer ready-made sets (games and launchers, chat, video) rather than an empty list.
2. **A rationed escape, not a missing one.** Freedom's "End Session once per 7 days" under Locked Mode is a tidy answer to "what if I really need out". A comparable limited-use release for Sealed would be honest and hard to abuse.
3. **A public, dated release notes page.** It is Freedom's best trust signal on Windows and costs almost nothing. Basalt can also beat it on substance.
4. **Plain documentation of what cannot be blocked** (Freedom admits PWAs and unsupported browsers slip through). Basalt should state its website-notice limit just as plainly.
5. **Use the Forever price as an anchor.** A market leader charging $99.50–$199 for lifetime access makes $14.99 one-time easy to justify. Any on-site comparison must cite the price and the date checked.
6. **Session start/end sound and notification as simple toggles.** Small, expected, already close to what Basalt has.

**Deliberately not copying**

1. **Mandatory account and a web dashboard for core setup.** It drives 1-star reviews ("need to create an account for a website blocker") and puts blocklists on a server. Basalt's no-account, local, encrypted storage is a selling point.
2. **Network interception (system proxy).** It breaks VPNs, Store apps and dev servers and draws antivirus attention. It also contradicts Basalt's no-admin, no-driver rule.
3. **Blocking Task Manager and System Settings.** Users still get out through safe mode, so it buys a broken promise and breaks Basalt's "deliberately timid" rule. Never claim "cannot be bypassed".
4. **Auto-charging trial, upgrade pop-ups and an unpublished refund policy.** These produce the angriest reviews Freedom has. Basalt's trial should end without charging, and the refund terms should be written down.

**Where Freedom is weak and Basalt can win**

- **Windows desktop apps and games.** It is Freedom's least-loved surface: apps must be running to be listed, one list per device, no warning before closing, and users say blocked apps relaunch easily. This is Basalt's whole focus.
- **Everything around the block.** No sprint timer, breaks, cycles, daily goal, momentum, journal or stats worth the name. Basalt is a focus tool; Freedom is a filter.
- **Strength you can choose.** Freedom has on/off Locked Mode behind a paywall. Soft / Firm / Sealed is a clearer and kinder model.
- **Price and privacy.** $14.99 once against $39.99 a year, with no account and nothing leaving the machine.
- **Starting reliably with Windows and never failing silently.** Two of Freedom's recurring complaints. If Basalt cannot enforce a block it should say so on screen.

**Where Freedom is stronger (be honest about it):** real website blocking across browsers, and phones. Basalt should not imply it competes there.

## Sources

All checked 2026-11-18.

- <https://freedom.to/pricing> and <https://freedom.to/plans> — prices, tiers, plan features
- <https://support.freedom.to/en/articles/13764747-what-s-included-in-free-and-premium-plans> — free vs Premium
- <https://support.freedom.to/en/articles/4530040-freedom-subscription-and-billing-faq> — trial, billing, VAT, Forever
- <https://freedom.to/terms> — no refund terms; auto-renewal
- <https://freedom.to/privacy> — data collection and third parties
- <https://freedom.to/freedom-for-windows> and <https://freedom.to/features> — Windows claims and feature list
- <https://support.freedom.to/en/articles/4523572-how-to-block-apps-on-windows> — app blocking on Windows
- <https://support.freedom.to/en/articles/4523544-freedom-for-windows-desktop-menu-options-explained> — every menu option
- <https://support.freedom.to/en/articles/1802927-locked-mode> — Locked Mode per platform
- <https://support.freedom.to/en/articles/6116638-how-to-prevent-uninstallation-of-the-freedom-app> — uninstall protection
- <https://support.freedom.to/en/articles/4523542-non-proxy-mode-for-windows> — how websites are blocked
- <https://support.freedom.to/en/articles/4582061-supported-browsers-for-website-exceptions-and-non-proxy-mode-on-windows> — browser list (read through a search snippet)
- <https://support.freedom.to/en/articles/4529917-freedom-troubleshooting-for-windows> — antivirus and VPN conflicts
- <https://support.freedom.to/en/articles/7020254-freedom-for-windows-release-notes> — versions and dates
- <https://freedom.to/blog/desktop-app-blocking-now-available-on-windows/> — 2018 launch post, unsaved-work warning
- <https://uk.trustpilot.com/review/freedom.to> and <https://dk.trustpilot.com/review/freedom.to> — 31 reviews, TrustScore 2.7
- <https://alternativeto.net/software/macfreedom/about/> — 3.0 from 8 ratings, the one Windows-specific review
- <https://addons.mozilla.org/en-US/firefox/addon/freedom-website-blocker/reviews/> — 3.3 from 32 reviews
- <https://chromewebstore.google.com/detail/freedom/abdkjmofmjelgafcdffaimhgdgpagmop> — 3.2 from 103 ratings, 50,000 users, updated 9 Jul 2026
- <https://apps.apple.com/us/app/freedom-screen-time-control/id1269788228> — 4.5 from 6.1K ratings, store prices, languages
- <https://techcrunch.com/2025/12/25/the-best-distraction-blockers-to-jumpstart-your-focus-in-the-new-year> — press view, $199 lifetime at the time
- <https://en.wikipedia.org/wiki/Freedom_(application)> — history and developer
- <https://www.tryhugo.app/blog/freedom-app-review-2026> and <https://www.tryhugo.app/blog/freedom-vs-cold-turkey-2026> — **competitor's blog**, used only for a hands-on anecdote

## Confidence and gaps

- **Reddit and Hacker News: not covered.** Reddit refused direct fetches and no search returned a thread, so there are no first-hand Reddit quotes here. One "Reddit" quote relayed by a competitor blog turned out to be a Trustpilot review, so I left second-hand Reddit claims out.
- **G2 returned 403; no Capterra or Microsoft Store listing found.** G2 is reported by aggregators as 4.8/5 from 7 reviews; unverified.
- **Windows review volume is thin.** The Windows-specific evidence is about four user reviews plus the vendor's own troubleshooting pages. Direction is consistent, sample is small.
- **Not run.** Onboarding time, UI quality, themes, accessibility, hotkeys, languages on Windows, installer signature, SmartScreen behaviour and whether install needs admin are all unverified.
- **How "Block Task Manager" works, and whether it needs elevation, is undocumented.**
- **History/annotation feature:** one snippet names it, the live pages do not. Treat as unknown.
- **Refund policy:** absence confirmed on the terms and billing FAQ pages only; a policy may exist elsewhere or be handled case by case by support.
- **Forever price is a moving target:** $99.50 today with a November coupon, $199 list and in the App Store.
- **Trustpilot caveat:** unclaimed profile, uninvited reviews, 31 in total; it over-represents angry customers.
