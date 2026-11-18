# StayFree for Windows

Researched 2026-11-18. Nothing here was tested hands-on: StayFree was not installed. Facts come from the Microsoft Store listing data, 160 Microsoft Store reviews (US, GB, CA, AU, IN markets), Chrome and Firefox add-on reviews, Trustpilot, AlternativeTo and Sensor Tower's privacy policy. "Unverified" means no source was found either way.

## Snapshot

- A free screen-time tracker with app and website limits, published by ST Pulse / "StayFree Apps", a Sensor Tower company. Microsoft Store: 4.8 from 1,042 ratings, updated 2026-11-04.
- It is a usage-limit tool first (daily limits, schedules, in-app blocking of Shorts/Reels, cross-device sync). A Pomodoro mode is new on Windows and reviewers call it unfinished.
- The price is paid in data: usage, websites visited and ads seen feed Sensor Tower's market-intelligence products in de-identified form. Its weakest point in reviews is that limits are easy to switch off.

## Pricing

| Item | Price | Source (checked 2026-11-18) |
| --- | --- | --- |
| Windows app (Microsoft Store) | Free; no add-ons, no in-app purchases, not a subscription | Store listing data for product 9N51FGRV6NHG: `price: 0`, `hasAddOns: false`, `hasInAppPurchases: false` - https://apps.microsoft.com/detail/9n51fgrv6nhg |
| Vendor site | "Download for Free"; no plans or prices shown anywhere | https://stayfreeapps.com/ |
| Chrome / Firefox extension | Free | https://chromewebstore.google.com/detail/stayfree-website-blocker/elfaihghhjjoknimpccccmkioofjjfkf |
| iOS / Android apps | Listed as Free; in-app purchases on mobile unverified | https://apps.apple.com/us/app/id1631132311 |
| AlternativeTo | "Free", $0 | https://alternativeto.net/software/stayfree/about/ |

- **Everything unlocked on Windows?** As far as the evidence goes, yes. No paid tier was found. Two loose ends, both unverified: the Store description mentions "premium desktop themes", and a `purchases.stayfreeapps.com` site exists but is branded for StayWise, a sibling Sensor Tower app.
- **Account:** not needed to track or block. Sync needs linking devices; reviewers describe signing in with Google ("couldn't log in with google", "stay free accounts (no google)" as a request), while an AlternativeTo reviewer describes account-free pairing. Both may exist; exact flow unverified.
- **Device limits:** none stated by StayFree. The Store's own terms allow install on up to ten Windows devices. One reviewer says two Windows PCs cannot sync with each other (Store review, 2026-07-16).

## Ownership and data

Publisher on the Store is "ST Pulse"; the site footer reads "© 2026 ST Pulse, a Sensor Tower company". Sensor Tower sells app and ad market intelligence. StayFree is one of its "panel" apps: `sensortower.com/stayfree-privacy` redirects to the **Panel Privacy Policy**, effective 2026-09-23, which names StayFree alongside StayFocusd, ActionDash, Luna VPN and others. The Store listing's own privacy link (stayfreeapps.com/privacy) is a script-rendered page that could not be read; whether its text matches is unverified.

Quotes from https://sensortower.com/panel-privacy (reached via https://sensortower.com/stayfree-privacy):

- What is collected: "ads being displayed in your social media feeds, and collect stats on which websites you visit, ad context, ad interactions, ad metadata, app usage data, website usage data, informational queries"
- What is sent to the server: "the Services Data; the Survey Data; the Generic ID; App configuration data; your IP address; your device type; your browser version; non-granular location"
- What it is used for: "to power and sell in an anonymized form other products and services such as the Sensor Tower products and services available at sensortower.com" and "in training of neural networks and artificial intelligence"
- Selling: "We do not sell your personal information. We do sell de-identified and/or aggregated consumer information"
- Breadth of reuse: "We may anonymize information from the Collected Data ... and use the Anonymized Information for any purpose."
- If email is linked: Email Data includes "email subject, body, and metadata for processing and extracting commerce information"
- Consent and identity: "The App will ask for your explicit consent to transmit the below-listed Collected Data"; data is keyed to "a randomly generated unique identifier". The app "may run in the background on your device to collect aspects of the Collected Data."

Other facts:

- The Chrome Web Store disclosure for the extension lists: personally identifiable information, personal communications, location, web history, user activity, website content.
- **Opt-out exists.** Reviewers on Firefox add-ons (2024-10-22) and AlternativeTo (2024-08) say a setting turns collection off, and a 2022 Sensor Tower blog post says features stay free after opting out (https://sensortower.com/blog/data-privacy-makes-data-better; seen in search results, not opened). Whether it is on by default on Windows in 2026, and where the switch is, is unverified.
- The policy does not describe the Windows app separately; it applies to all platforms the app ships on ("mobile, browser and desktop application marketplaces").

Fair summary for Basalt's marketing: StayFree does not sell named personal data, and says so. It does send usage, browsing and ad data to its owner, which sells de-identified aggregates. Do not say "StayFree sells your data" without the word "de-identified".

## Feature checklist

| Feature | Answer | Note |
| --- | --- | --- |
| Blocks desktop apps | Yes | Instantly, on a schedule, after a daily limit, per session, or permanently (Store listing). |
| Blocks games / launchers | Partial | Tracks games; a reviewer blocks Steam until a set hour. Another cannot limit some Steam games, and pop-ups fail over full-screen programs. |
| Blocks websites (and how) | Yes | Through a browser extension (Chrome, Edge, Firefox, Safari); keyword blocking; in-app blocking hides Shorts, Reels, feeds. Opera not supported per a reviewer. |
| Allowlist mode (block everything except) | Unknown | Not in the listing or any review read. |
| Per-app or per-site time budgets / daily limits | Yes | Core feature; categories let one limit cover a group. |
| Recurring schedules | Yes | "Scheduled and recurring app blocks". A reviewer asks for different limits per weekday, so that part may be missing. |
| Strictness levels / locked mode that cannot be ended early | Partial | PIN, text challenge, "Hide On/Off Toggle", permanent block. No timed session that truly cannot be ended was found. |
| Bypass resistance (Task Manager, uninstall, clock change, safe mode) | No (mostly unverified) | Several reviews: limits can be deactivated without the PIN. No uninstall protection found for Windows. Task Manager, clock and safe mode untested. |
| Escape hatch (password, random text, delay) | Yes | "+1 minute", deactivate for 5 minutes to 1 hour, PIN, long text challenge (not randomised on desktop per a reviewer). |
| Focus timer / Pomodoro | Partial | Pomodoro mode exists on Windows as of Oct-Nov 2026; reviewer calls it work in progress, with no website blocking inside it. |
| Breaks and cycles | Unknown | Implied by Pomodoro; not confirmed. |
| Task list / intention per session | Unknown | No evidence of one. |
| Stats / history | Yes | Hourly and daily charts per app and site, across devices. History view capped at 90-day chunks since a 2026 update. |
| Streaks, goals or gamification | Unknown | None listed for Windows. |
| Journal / notes / export | Partial | CSV export of usage history; backup and restore of settings. No journal. |
| Sleep or bedtime blocking | Partial | Scheduled blocks can cover nights (reviewers use it for late gaming). No dedicated bedtime feature found on Windows. |
| First-run onboarding quality | Unknown | Not tested. Reviews say "intuitive"; a few are confused by the layout. |
| Tray / hotkeys / quick start | Unknown | "Runs quietly in the background"; tray and hotkeys unverified. |
| Notifications | Yes | Over-use reminders and limit pop-ups; one reviewer wants custom text. |
| Dark / light themes | Yes | 13 themes including dark. |
| Accessibility (keyboard, screen reader) | Unknown | Nothing stated anywhere. |
| Languages | Partial | Listing claims 15 languages; the Store package lists English (United States) only. |
| Sync across devices / account required | Yes / No | Sync is a headline feature; account only needed for sync. |
| Platforms (Windows, Mac, iOS, Android, browser extensions) | Yes | Windows, Mac, Linux, Android, iOS, Chrome, Firefox, Edge, Safari (AlternativeTo). iOS client rated poorly. |
| Needs admin rights / installs a service or driver | Unknown | Store package (x64, about 170 MB) declares "Uses all system resources". Store installs need no admin. Service or driver unverified. |
| Signed installer / trust signals | Yes | Microsoft Store distribution, 4.8 from 1,042 ratings, "30M+ users" claim (vendor). |
| Privacy posture (what leaves the machine) | Weak | App usage, sites visited, ad data, IP, device type, coarse location go to Sensor Tower, with an opt-out. See above. |
| Support and update cadence | Yes | Store update 2026-11-04, extension 2026-11-05; developer replies to most recent reviews; email and Discord. |

## What users value

All Microsoft Store quotes are from the Store's review feed for product 9N51FGRV6NHG (https://apps.microsoft.com/detail/9n51fgrv6nhg).

1. **It is free, and people say so constantly.** "Best part, it's free." (5 stars, 2025-09-26). "Just keep this free please." (2026-06-29).
2. **Cross-device sync.** "synced across my PC, browser and phone" (2026-03-21). "Consistent at blocking ... across 3 platforms" (2026-03-18).
3. **Seeing where the time goes.** "The UI is very clean, intuitive and includes a variety of interactive graphs" (2025-09-03). Trustpilot: "It works very well and I love the statistics." (2026-05-16, https://www.trustpilot.com/review/stayfreeapps.com).
4. **Friction that makes you stop and think.** "I love the feature of blocking apps that can only be unlocked by typing a ridiculously long paragraph." (2026-08-14).
5. **Gentle blocking rather than killing the app.** "doesn't close them immediately and instead remind the user to hop off the game" (2026-11-05). A Persian-language review praises the motivational line shown on the block screen (2026-10-21).
6. **In-app blocking.** "It can block shorts if one still want to watch longs" (2026-10-16).
7. **It works for gamers.** "By blocking steam until a set time in the day, I don't even feel tempted" (2026-08-18). "Helped me control my gaming addiction" (title, 2026-09-20).
8. **Responsive developers.** A reviewer emailed support and "they updated the app fixing the issues I had" (2025-02-05).

## What users complain about

1. **Too easy to switch off. This is the most repeated complaint.** "i put a password on but I can still click deactivate" (1 star, 2026-07-22). "There is a way to deactivate without a password" (3 stars, 2026-08-18). "i can easily turn this app off" (4 stars, 2026-10-24). Trustpilot: "I want it to make it more strict" (2025-11-03). The developer's answer each time is a buried setting, "Hide On/Off Toggle".
2. **Escape hatches leak.** "If you deactivate for five minutes, it actually gives you unlimited time, as long as you stay on the same app." (2026-06-23). A Firefox reviewer: if you stay on the site, the limit never kicks you out (2022-09-18, https://addons.mozilla.org/en-US/firefox/addon/stayfree/reviews/).
3. **No simple "lock in for an hour" sprint.** "there isn't a mode to like set a timer when I want to lock in for 1 hour where I choose apps" (2026-08-30). The new Pomodoro mode "has some room for improvement" (2026-10-09).
4. **Privacy and trust.** "With AI these days I no longer trust any platform to monitor what I do" (1 star, 2026-10-13). Chrome reviewer on sign-in: "it ask to view, search, and read my mail box!!!" (2026-11-12, Chrome Web Store). AlternativeTo: "If you don't pay for the product, you are the product." (2024-08-13).
5. **Updates that change things without asking.** Same 2026-10-13 review: self-updating and UI changes "broke my trust", and history is now only viewable in 90-day chunks, which the developer confirmed.
6. **The extension is heavy and has broken sites.** "Excessive CPU usage when navigating, latest update" (2026-11-13, Chrome). Four 1-star Firefox reviews on 2026-01-24/25 say an update broke the styling of websites. "slows down the loading of the YouTube website" (Firefox, 2024-09-28).
7. **Games and full-screen.** "I can't set usage limits for some games downloaded from Steam." and pop-ups fail over full-screen programs (3 stars, 2026-05-18).
8. **Bugs, tracking accuracy and nagging.** Limits count while the laptop sleeps (2026-03-05); "inaccurate by like 10-20 percent" (2025-09-09); Firefox tracking stops after a minute without mouse movement (2026-02-23); "Harassing me for a review" (1 star, 2026-10-16); one 2024 report of a frozen desktop needing safe mode to remove the app (2 stars, 2024-07-01; single report).

Not found: battery complaints on Windows, or widespread crash reports. The Windows app lagging the phone app shows up only in small ways (text challenge randomised on phone but not desktop; keyword settings editable on phone but not laptop; PIN not synced).

## Polish

- **Rated highly.** In the 160 Store reviews read: 125 five-star, 20 four-star, 5 three-star, 2 two-star, 8 one-star. "It's very polished and fully featured for a free program." (2026-06-24).
- **Onboarding and time to first block:** unverified; not installed. Website blocking needs a second install (the browser extension), which reviewers have to tell each other about: "Just make sure you install the extensions on your browsers." (2026-08-04).
- **UI:** dashboard of charts, 13 themes. Layout is deep enough that people miss existing features (PIN, permanent block, Edge support all "requested" by users who already had them).
- **Blocked-app screen:** a pop-up over the app, not a kill. It shows a motivational line, a "+1 minute" button and a "close app" button, plus timed deactivate options. Reviewers say "+1 minute" sometimes gives only seconds, and that "close app" brings StayFree itself to the front. Exact appearance unverified (screenshots not viewed).

## Why pay for Basalt instead

Reasons a StayFree user would pay $14.99:

1. **Nothing leaves the PC.** StayFree's owner collects "stats on which websites you visit" and sells de-identified aggregates. Basalt has no account, no server-side usage data, and that claim is checkable. This is the only argument StayFree cannot answer by shipping a feature.
2. **A lock that stays locked.** The top StayFree complaint is "I can still click deactivate". Sealed mode is exactly what those users ask for, provided Basalt is honest that it resists impulse, not a determined user with Task Manager.
3. **The sprint is the product.** StayFree users are asking for "set a timer ... lock in for 1 hour"; its Pomodoro is new and unfinished. Basalt's timer, breaks, cycles, templates and journal are the finished version of that request.
4. **It actually closes the game.** StayFree shows a pop-up that fails over some full-screen programs and some Steam games. Basalt's Firm and Sealed close the process.
5. **No browser extension, no nagging, no surprises.** No CPU-hungry extension, no review prompts, no silent updates that take features away, full history kept locally.
6. **$14.99 once is small.** Smaller than one month of most paid rivals, with a 7-day full trial to prove points 2 to 4.

Reasons they would not:

1. **StayFree blocks websites properly and hides Shorts and Reels.** Basalt does not block websites. For a doomscroller in a browser, Basalt loses outright.
2. **Phone plus PC in one place, for free.** Basalt is Windows-only at launch with no sync.
3. **Many users want awareness and daily limits, not sprints.** StayFree's always-on tracking and per-app daily budgets do a job Basalt does not do, and most of its reviewers do not mention privacy at all.

## Lessons for Basalt

Copy:

1. **A "finish what you're doing" grace button** on Firm blocks (their "+1 minute"), made to work reliably and only once per block.
2. **A human line on the block screen.** Users single out the motivational message; Basalt's Soft notice can carry the sprint's own intention instead.
3. **Typed-text friction as the escape hatch** for ending a Firm sprint early, with random text each time (their desktop version repeats it, and users noticed).
4. **"Block until" as a first-class case**: "no Steam before 5 pm" is how gamers describe their win. Scheduled sprints and the sleep window should be this easy to set up.
5. **Reply to every review**, and export to CSV. Both are cheap and visibly valued.

Do not copy:

1. **Protection that is opt-in and hidden.** If a strength says it holds, it must hold by default; never answer "it is in Settings".
2. **Review prompts, silent UI changes and removing access to old history.**
3. **Any sign-in that asks for more than the feature needs** (their Gmail permission is the single most alarming review on the Chrome store).

## DigitalZen (short profile)

- **What it is:** a blocker from a small independent team: a free browser add-on plus paid desktop and mobile apps that block sites and apps, with focus sessions, Pomodoro and schedules.
- **Windows:** yes, Windows 10 and 11 officially (https://digitalzen.app/frequently-asked-questions). Admin or service requirements unverified.
- **Price today (2026-11-18):** Basic free (browser add-on only). Premium "$3 per month, billed annually" (struck-through $5), unlimited personal devices, 14-day trial without a card: https://www.digitalzen.app/pricing. Lifetime $119 one-time (from $199), 30-day money-back: https://www.digitalzen.app/lifetime-price/. Prices exclude VAT.
- **Account:** needed (name and email; the FAQ says a fake name is fine). Settings and "limited usage analytics" sync to its servers; "We do not sell your personal data."
- **Graded locks:** the vendor describes five "adaptive locks": code, cooldown, friend verification, schedule, money penalty, applied per session or system-wide (vendor blog via search results; the unlock detail of each is unverified). Also uninstall, extension and DNS protection, and resistance to clock changes.
- **Honest about limits:** the FAQ admits that with administrator rights and skill "you can ultimately still remove the app".
- **Loved:** fast, personal support ("Customer support resolves issues quickly", Trustpilot 2026-11-10); and that it works everywhere, especially Linux, with blocks syncing across devices. Trustpilot 4.8 from 64 reviews; Firefox add-on 4.84 from 70 ratings, about 658 daily users.
- **Hated:** the desktop apps go behind a subscription after the trial ("after the seven days you lose basically everything to premium", 1 star, Firefox, 2026-07-31), and suspicion that the uniformly glowing reviews are not organic (same review; disputed by the developer). Minor: a subscription-process problem and an extension bug mentioned inside a 5-star Trustpilot review.
- **Take from it:** (1) a ladder of escape hatches the user picks in advance (code, cooldown, a friend) is easier to understand than one "strict" switch, and maps onto Soft / Firm / Sealed; (2) say plainly what the lock cannot stop; (3) Basalt's $14.99 one-time looks very cheap next to $119 lifetime, which is worth stating in a comparison.

## Sources

All checked 2026-11-18.

- https://stayfreeapps.com/ (vendor home, footer, links)
- https://apps.microsoft.com/detail/9n51fgrv6nhg (Store listing; details and reviews read from the Store's public data for this product: `apps.microsoft.com/api/ProductsDetails/GetProductDetailsById/9n51fgrv6nhg` and `apps.microsoft.com/api/products/getReviews/9n51fgrv6nhg`)
- https://sensortower.com/stayfree-privacy, which redirects to https://sensortower.com/panel-privacy (policy effective 2026-09-23)
- https://sensortower.com/digital-wellbeing-privacy (same policy text, summarised)
- https://chromewebstore.google.com/detail/stayfree-website-blocker/elfaihghhjjoknimpccccmkioofjjfkf and its /reviews page (200,000 users, 4.4 from 2.8K ratings, v2.11.3)
- https://addons.mozilla.org/en-US/firefox/addon/stayfree/reviews/ (read through the add-ons site's public ratings data; 4.39 from 126 ratings, about 6,066 daily users)
- https://www.trustpilot.com/review/stayfreeapps.com (4.1 from 42 reviews, mostly about the phone app)
- https://alternativeto.net/software/stayfree/about/
- https://stayfree.en.uptodown.com/windows (version 3.8.4.0, 2026-11-05)
- https://www.digitalzen.app/pricing, https://www.digitalzen.app/lifetime-price/, https://digitalzen.app/frequently-asked-questions
- https://www.trustpilot.com/review/www.digitalzen.app, https://addons.mozilla.org/en-US/firefox/addon/digitalzen/reviews/
- Seen only as search-result summaries, not opened: https://sensortower.com/blog/data-privacy-makes-data-better, https://www.digitalzen.app/blog/cold-turkey-alternative-for-windows/ (five lock types), https://focusport.in/blog/best-app-blockers-android.html (a rival's table rating StayFree's strict mode "Weak")

## Confidence and gaps

- **High confidence:** the Windows price (free, no purchases), ownership, the privacy policy quotes (copied from the page text), the feature list as the vendor states it, and the review themes (160 Store reviews read in full).
- **Medium:** that the opt-out covers everything on Windows; that sync works both by Google sign-in and by pairing code; the Pomodoro mode's exact scope.
- **Not tested, so unverified:** real bypass behaviour (Task Manager, uninstall, clock change, safe mode), whether a service or driver is installed, onboarding and time to first block, tray and hotkeys, accessibility, the exact look of the block screen, CPU and memory use of the desktop app. A 30-minute install on the Windows test VM would settle all of these and is worth doing before any comparison claim is published.
- **Bias notes:** Store reviews skew positive because the app prompts for them (a reviewer complains about the prompting). Trustpilot reviews are mostly about the phone app. Reddit and YouTube were not consulted. No Hacker News discussion was found.
- **Policy scope:** the quoted policy covers the whole Sensor Tower app family, so it describes what StayFree may collect, not proof of what the Windows app sends in practice. A network capture would be needed to say more.
