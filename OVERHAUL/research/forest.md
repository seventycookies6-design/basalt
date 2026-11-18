# Forest

Research for the Basalt overhaul. Everything here was checked on **2026-11-18** unless a different date is given.
Reddit itself blocks automated reading, so Reddit threads were read through the Arctic Shift public archive; the links below are the original Reddit URLs.

## Snapshot

- **What it is:** A gamified phone focus timer by Seekrtech (Taiwan, since 2014). You plant a tree for a set time; it grows if you stay off your phone and dies if you leave.
- **Who buys it:** Mostly students (exam revision, "study with me" groups) and people with ADHD who want a visible, immediate stake. Many used it for 5 to 10 years on a single purchase.
- **Price:** No longer one-time. Free download with ads, plus the **Forest Plus** subscription ($5.99/month or $35.99/year "Early Bird" on the US App Store). The old one-time Pro (about $3.99) stopped being sold in December 2025.

## Pricing

| Tier | Price | What you get | Source |
| --- | --- | --- | --- |
| Free | $0, with ads (vendor says never during a session) | Timer, Deep Focus, Time Guard, one soundscape, Plant Together, default tags, Focus Challenge, basic analytics | forestapp.cc/llms-full.txt |
| Plus (subscription) | **$5.99/month, $35.99/year**, both labelled "Early Bird" (US App Store). Vendor: "varies by region and platform" | Custom app allowlist, pauses (up to 5 min), custom tags, advanced analytics, all tree species, all soundscapes, 3x coins, no ads | apps.apple.com/us/app/id866450515 |
| Pro (legacy one-time) | Was about $3.99 on iOS; Android was free with a Pro unlock. **Not sold to new users** | Existing owners keep Pro, per the vendor | forestapp.cc/llms-full.txt |
| In-app currency | Crystals $0.99 to $21.99; "Sunshine Elixir" $0.99 and $1.99 | Buys trees, land styles, event items | US App Store listing |
| Browser extension | Free | Website blocking plus timer, signs in to the same account | Chrome Web Store listing |

- **Conflicting Plus prices:** a third-party review (Headway, 9 Oct 2026) says about $59.99/year; Reddit users in Dec 2025 report about €8 or about $10 a month. The App Store "Early Bird" figures may be a launch discount. Treat the regular price as **unverified**.
- **History:** Plus began rolling out in January 2025 (Reddit threads from that month). The paid app became a free download and Pro was withdrawn in December 2025 (Wikipedia; Reddit dates the withdrawal to about 11 Dec 2025).
- **Trial:** A free Plus trial started inside the app. A screen recording review shows a 1-week trial on the paywall; the vendor page gives no length.
- **Refunds:** Handled by Apple or Google, not by Forest (vendor page).
- **Device limit:** None stated. One account syncs across phone, tablet and browser. **Unverified** whether any cap exists.
- **Real trees:** Pro and Plus users can spend coins to plant up to 5 real trees per account; free users cannot (vendor page).

## Feature checklist

| Feature | Answer | Note |
| --- | --- | --- |
| Blocks desktop apps | No | No Windows or Mac app. The extension only acts inside the browser. |
| Blocks games / launchers | No | Not on a PC. On a phone, Deep Focus blocks any app not on the allowlist, which includes mobile games. |
| Blocks websites (and how: extension, hosts file, VPN/proxy, driver) | Partial | Chrome and Firefox extension only. Visiting a listed site kills the tree. Reviews report bugs and a keyboard bypass. |
| Allowlist mode (block everything except) | Yes | Phone Deep Focus is allowlist-based (custom allowlist is Plus for new users). Extension reviews mention both Blocklist and Allowlist modes. |
| Per-app or per-site time budgets / daily limits | No | Not found. Time Guard is schedule windows, not minute budgets. |
| Recurring schedules | Partial | Time Guard: recurring windows when chosen apps are blocked (phone). Multi-app scheduling is Plus. Scheduled timer sessions: not found. |
| Strictness levels / locked mode that cannot be ended early | Partial | Deep Focus cannot be switched off mid-session, but "Give Up" always ends it. No levels, no hard lock. |
| Bypass resistance (Task Manager, uninstall, clock change, safe mode) | No | A soft nudge by design. Not tested here; a review calls it "soft blocking only". An extension can be disabled like any other (**unverified** by test). |
| Escape hatch (password, random text, delay) | Yes | "Give Up" behind several confirmation dialogs; the tree dies and stays in your record. Plus adds a 5-minute pause. |
| Focus timer / Pomodoro | Yes | Countdown and stopwatch. Extension description is built around 30 minutes. Exact min/max lengths **unverified**. |
| Breaks and cycles | Partial | A break option exists in the 2026 interface (Reddit), but reviewers still ask for automatic Pomodoro cycles. |
| Task list / intention per session | Partial | Tags (Study, Work, Writing; custom tags are Plus) and a note after a session. No task list. |
| Stats / history | Yes | Day/week/month/year views and tag breakdowns for Pro and Plus. Free users report little or no stats. |
| Streaks, goals or gamification | Yes | The whole product: trees, coins, crystals, daily and monthly challenges, seasonal events, group planting. |
| Journal / notes / export | Partial | A short note per session. Data export: **unknown**. |
| Sleep or bedtime blocking | Partial | Time Guard can cover "before bed". Seekrtech sells a separate sleep app (SleepTown). |
| First-run onboarding quality | Partial | Clear 4-second demo, then mandatory sign-up and a subscription paywall before the first session; about 12 steps. |
| Tray / hotkeys / quick start | No | Desktop: only the browser toolbar popup. Phone: widgets and Live Activities, reported unreliable. |
| Notifications | Yes | Session-end notifications. An Oct 2026 Reddit thread title reports the end sound not playing (title only, not read). |
| Dark / light themes | Unknown | An Oct 2026 Reddit commenter asks them to "add dark mode", which suggests the new interface lacks it. **Unverified.** |
| Accessibility (keyboard, screen reader) | Unknown | No statement found. A Reddit thread title reports interference with Bluetooth hearing aids on iOS (title only). |
| Languages | Yes | 14 on iOS. The Chrome extension lists 3 (English, Simplified and Traditional Chinese). |
| Sync across devices / account required | Yes | Sync is the selling point and the main failure point. A review recording shows sign-up is mandatory before first use. |
| Platforms (Windows, Mac, iOS, Android, browser extensions) | Partial | iOS, iPadOS, visionOS, Android, Chrome, Firefox. **No Windows, no Mac.** Apple Watch app reportedly removed Sep 2026 (title only). |
| Needs admin rights / installs a service or driver | No | Extension only. It asks for access to all sites and tabs. |
| Signed installer / trust signals | Partial | Store-distributed. iOS US 4.8 from 50K ratings; Chrome extension **3.0 from 1.4K ratings**, 900,000 users. |
| Privacy posture (what leaves the machine) | Partial | Account and session history live on Forest's servers. App Store label lists contact info and usage data "used to track you"; free tier shows ads. Policy text not read. |
| Support and update cadence | Partial | Very frequent releases (25 iOS versions between late April and mid Nov 2026). Support is criticised: slow, sometimes no reply, an AI bot reply went viral. |

## What users value

1. **An immediate, visible stake.** "It is the only thing that keeps me off my phone and stops a doomscroll session" (r/productivity, Dec 2024, 166 points). A Firefox reviewer: "always makes me feel bad for killing that tree."
2. **The record that builds up.** "To see my forest after a full year is so satisfying" (same thread). In Oct 2026, long-time users say what keeps them is "all my data being on there already" and that it is "a tool and record keeper of my goals" (r/forestapp).
3. **No pausing.** "Forest is the only timer that does not allow pausing, it is a really cool feature"; another user says pausing "would mean that i failed the challenge" (r/productivity, Feb 2025).
4. **One simple idea, paid once.** "It was simple. It did what it said it would do. And it was worth the 5$ I spent" (r/forestapp, Dec 2025).
5. **Shared stakes with friends.** In group sessions everyone's tree dies if one person quits: "Neither of us wanted to be the reason we lost" (r/productivity, Dec 2024).
6. **One-tap presets per subject.** Users kept a favourite tree and tag for each course and were furious when Favourites went: "those two minutes put me out of the mood to study" (r/forestapp, Nov 2026).
7. **Meaning outside the app.** "Nothing beats a real world application that actually makes you feel like you have contributed" on real tree planting (r/forestapp, Oct 2026).
8. **Working at a computer.** "If it wasn't for the browser extension, I'd quit"; "the PC extension sets Forest apart" (r/forestapp, Oct and May 2026).
9. **ADHD study sessions.** "I have adhd and I can't bring myself to kill my tree" (r/GetStudying, Apr 2023). Another user with severe ADHD credits it with roughly doubling effective study hours (self-reported, r/productivity, Aug 2023).

**Why the tree works, and for whom it stops.** It turns a vague future cost into a small loss you can see right now, and it needs one decision to start. It stops working when:

- Everything is unlocked: "It just seems there aren't any long term goals" (r/forestapp, Oct 2026).
- The reward becomes the job: "the gamification started feeling like a chore rather than a motivator" (r/productivity, Sep 2025). Another quit because failing to grow enough trees "started to annoy me" (Aug 2023).
- The digital forest simply does not matter to the person: no "motivation or reward" (r/productivity, Sep 2025).
- The stake turns out to be fake. One user found a way to close the app without losing progress and "lost interest after that" (r/nosurf, Mar 2023). The mechanic only holds while leaving really costs something.
- The real problem is starting, not staying. A competitor blog (Inflow, Apr 2026, so biased) puts it as "Forest solves distraction, not initiation".
- I found no controlled study of the mechanic. The loss-aversion explanation is the vendor's own framing.

## What users complain about

1. **Paid-once owners pushed toward a subscription.** A Dec 2025 post (135 points) and a petition (374 signatures) say Pro statistics and tags moved behind Plus. Several commenters replied that it was a sign-out bug and their Pro features were intact, so the scale is **disputed**.
2. **Subscription price.** New users cannot buy Pro: "8€ per month is just not possible for me" (r/forestapp, Dec 2025). "I'm tired of everything I like getting subscriptions."
3. **Ads and upsells, including for people who paid.** "I have Pro since 2017. And now, I am getting ads?" (Apr 2026). Free accounts report "lots of unskippable ads" (Oct 2026).
4. **The 2026 redesign added friction.** "I have to press 3 buttons to go back to the main screen", with loading between each (Nov 2026). "I've given it up :( there's too much friction." "I have adhd and this is a nightmare."
5. **Lost progress and account trouble.** "I log back with my account and all my data is gone" (Feb 2025, 59 points). The archive shows a steady run of "lost all my data / trees / coins" threads through 2025 and 2026.
6. **Crashes, freezing and lag.** Threads from Nov 2026: "Anyone else's app keeps freezing and crashing?", "app lagging a LOT". Headway quotes a Play review: "the app keeps crashing over and over".
7. **The desktop side is weak.** Chrome extension sits at 3.0 stars. Sync broke for about a week in May 2026 ("upload failed"); a lifetime buyer could not log in; one reviewer reaches blocked sites using only the keyboard; another reports heavy memory use.
8. **No real desktop app, and no app blocking on a PC.** "Wish it worked for apps, so i could block steam, itchio, and epic" (Firefox review, 2023). A Feb 2025 r/productivity thread asks for exactly this and is pointed to Cold Turkey.
9. **Support.** A customer got what looked like a raw AI bot reply (176 points, Sep 2026). "Reached out to support and they never got back to me" (Dec 2025).
10. **Currency creep.** Post-session screens now push coin doubling; one user describes "in-app currency nonsense that I don't care about and then an advert" (Sep 2026).

Not found as a major theme: a "childish look" complaint. The nearest is irritation at novelty items ("cakes, houses and stuff") in the tree list. The product is not abandoned; the opposite problem applies, with weekly releases that keep changing things.

## Polish

- **First run (from a screen-recording review, not run by me):** a tree grows then withers in about 4 seconds, which explains the product without words. Then mandatory account creation at about 0:30 and a Plus paywall at about 1:06, before any session. Roughly 12 steps. The reviewer flags the forced sign-up as a drop-off risk.
- **Starting a session:** historically one screen and one tap, and that was the loved part. The 2026 redesign moved the time picker to a separate screen; after complaints it came back to the home screen in late Oct 2026.
- **End of session:** the weakest moment today. It grew to 3 or 4 taps with loading and a coin-doubling prompt, then was cut to 2 taps on 13 Nov 2026. Users want 1.
- **Giving up:** deliberate friction through several confirmations; a dead tree stays in the forest, though the record can be deleted. The phone app allows cancelling in the first seconds; the extension does not, and reviewers miss it.
- **Sound:** ambient soundscapes (rain and similar), mostly behind coins or Plus.
- **Perceived quality:** long described as "perfect" and "crisp and clean". In 2026 the words are "AI slop", "laggy", "lost touch". The vendor did respond within weeks to the loudest complaints, which users noticed ("They actually listened?").

**Forest-like on a Windows PC today:**

- The Chrome or Firefox extension: websites only, 3.0 stars on Chrome, no app or game blocking.
- Running the Android app in an emulator such as BlueStacks.
- Flora: Apple platforms only as far as I could find; no Windows version.
- Focus Plant: phone app; its Steam page for Windows still says "Coming soon".
- People who need app blocking on a PC get sent to Cold Turkey. Users leaving Forest in 2026 name phone apps (Focus Friend, YPT, Focumon), not desktop ones.

Satisfaction with all of these is low. The gap is real.

## Lessons for Basalt

**Worth copying, translated for a calm adult product:**

1. **A permanent, visible record of kept commitments.** The forest works as an archive people do not want to lose. Give Basalt one glanceable year view where every finished sprint leaves a mark and ended-early sprints show honestly but quietly. Momentum that decays instead of resetting already avoids Forest's "I failed, so I quit" problem.
2. **Make the commitment the feature.** Users praise that Forest cannot be paused. Name the cost of leaving in plain words before the sprint starts, and record "ended early" in history. Keep a short grace window in the first seconds for a mistaken start.
3. **One action to start, one or none to start the next.** People left a product they used for 8 years over two extra taps. Put templates (length, blocklist, strength, tag) one click from the main window and the tray, and never put anything between the end of a sprint and the next one.
4. **Tags and today's total on the main screen.** Per-subject tracking and the daily total were the two things users fought hardest to get back.
5. **Say what $14.99 buys, forever, in writing.** Forest's worst damage came from changing the deal on people who had paid. A plain "what you own" statement is a selling point right now.
6. **Guard the data.** Local storage with no account removes Forest's biggest failure (lost forests after sync or sign-in bugs). Add an obvious backup and restore so a new PC does not lose the history.

**Do not copy:**

1. **Coins, crystals, events and prompts after a session.** They are what users now resent, and they fill the exact moment that should feel finished.
2. **Account and paywall before the first session.** Basalt's no-account first run in 3 steps is already better; keep it that way.
3. **Shaming failure.** Dead trees motivate some people and drive others away. A quiet "ended early" beats a withered stump.
4. **Redesigns that remove things.** Favourites vanishing caused more anger than any bug.

**Where Basalt can win:**

- Forest has no Windows app and cannot block Discord, Steam or any launcher on a PC. Users ask for this by name.
- Its only desktop presence is a 3-star extension that depends on a sync service that fails.
- It is a soft nudge with no locked mode. Sealed is a clear step up.
- It now costs $36 to $72 a year against $14.99 once, and the one-time crowd is actively looking.
- It needs an account, shows ads, and declares tracking. Basalt sends nothing off the machine.

**Where Forest still wins:** phone blocking, group sessions, website blocking inside the browser, 14 languages, and ten years of emotional attachment.

## Sources

All checked 2026-11-18.

- Vendor feature and tier page: https://forestapp.cc/llms-full.txt
- US App Store listing (price, in-app purchases, versions, languages, privacy label): https://apps.apple.com/us/app/id866450515
- Chrome Web Store listing: https://chromewebstore.google.com/detail/forest-stay-focused-be-pr/kjacjjdnoddnpbbcjilcajfhhbdhkpgk
- Firefox add-on listing and reviews (read through Mozilla's public API): https://addons.mozilla.org/en-US/firefox/addon/forest-stay-focused-be-present/reviews/
- Wikipedia, Forest (application): https://en.wikipedia.org/wiki/Forest_(application)
- Headway review, 9 Oct 2026 (third party): https://makeheadway.com/blog/forest-app-review/
- ScreensDesign onboarding recording review: https://screensdesign.com/showcase/forest-focus-for-productivity
- Petition, started 3 Dec 2025: https://www.change.org/p/forest-respect-pro-users-and-restore-the-features-we-already-paid-for
- Inflow blog, 8 Apr 2026 (competitor, biased): https://www.getinflow.io/post/best-alternatives-forest-app-adhd
- Focus Plant on Steam ("Coming soon"): https://store.steampowered.com/app/3150410
- r/productivity, "I really recommend the forest app": https://www.reddit.com/r/productivity/comments/1hj0d1u/
- r/productivity, thanks post from a user with ADHD: https://www.reddit.com/r/productivity/comments/161rdxw/
- r/productivity, "Alternative for forest on pc that also blocks apps": https://www.reddit.com/r/productivity/comments/1ii5my4/
- r/productivity, experience with gamified apps: https://www.reddit.com/r/productivity/comments/1nay26h/
- r/GetStudying, "Is it worth the money?" (Apr 2023): https://www.reddit.com/r/GetStudying/comments/128kqv1/
- r/nosurf, recommendation thread (Mar 2023): https://www.reddit.com/r/nosurf/comments/11gwdls/
- r/forestapp, "What keeps you using forest?": https://www.reddit.com/r/forestapp/comments/1xew1n7/
- r/forestapp, Pro features and the petition: https://www.reddit.com/r/forestapp/comments/1pd26fa/
- r/forestapp, "Pro-version no longer available": https://www.reddit.com/r/forestapp/comments/1pmlwl1/
- r/forestapp, "Plus vs. Pro Feature list" (Jan 2025): https://www.reddit.com/r/forestapp/comments/1i1x8cz/
- r/forestapp, Pro user getting ads: https://www.reddit.com/r/forestapp/comments/1s9k9z0/
- r/forestapp, what Pro still includes: https://www.reddit.com/r/forestapp/comments/1wxi7rd/
- r/forestapp, AI support bot reply: https://www.reddit.com/r/forestapp/comments/1wmknhs/
- r/forestapp, "Just bring back the old UI": https://www.reddit.com/r/forestapp/comments/1xulqij/
- r/forestapp, "So annoying!" (taps after a session): https://www.reddit.com/r/forestapp/comments/1xt58p3/
- r/forestapp, "THIS" (Favourites removed): https://www.reddit.com/r/forestapp/comments/1xo1axi/
- r/forestapp, "They actually listened?": https://www.reddit.com/r/forestapp/comments/1xe8da5/
- r/forestapp, "Taps have been reduced to 2!!": https://www.reddit.com/r/forestapp/comments/1xv8z9u/
- r/forestapp, "App crashing and data deleted": https://www.reddit.com/r/forestapp/comments/1ixqu2s/
- r/forestapp, extension sync trouble (May 2026): https://www.reddit.com/r/forestapp/comments/1t56mcq/
- r/forestapp, former users on the decline: https://www.reddit.com/r/forestapp/comments/1wd1mn7/
- r/forestapp, "Forest 2 is cancelled" (Jul 2024): https://www.reddit.com/r/forestapp/comments/1e9dnrt/

## Confidence and gaps

- **Solid:** no Windows or Mac app; one-time Pro withdrawn; US App Store prices as listed today; extension ratings and versions; the 2026 redesign backlash and the vendor's partial reversal; the shape of user praise.
- **Unverified or conflicting:**
  - The regular (non "Early Bird") Plus price, and Android and regional prices.
  - Trial length, taken from one recording.
  - Whether Pro features were really removed or it was a sign-in bug.
  - Timer min/max lengths, dark mode, data export, accessibility, and any device cap.
  - Whether the Apple Watch app still exists.
- **Not read:** the Google Play listing (page would not load), Chrome Web Store individual reviews, Trustpilot, Hacker News, YouTube reviews, the full privacy policy text (hosted on a separate service), and Forest threads in r/ADHD and r/digitalminimalism (archive timed out; only one thread each was read from r/GetStudying and r/nosurf).
- **Not tested:** I did not install or run Forest or the extension. Onboarding and bypass notes come from reviews and a third-party recording.
- **Bias to keep in mind:** r/forestapp in late 2026 is dominated by unhappy long-time users. The iOS rating is still 4.8, so the silent majority may be content.
