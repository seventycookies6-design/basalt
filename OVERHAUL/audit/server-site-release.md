# Audit: Licence server, marketing site and checkout, release and installer

## Scope

Read once, on branch `overhaul/competitive-pass`: `Server/server.js`, `Server/{db,email,licensekey,devicetoken,ratelimit,cooldown,keys}.js`, `Website/index.html`, `Website/checkout.js`, `Website/{success,support}.html`, `Website/config.js`, `tools/build_release.ps1`, `render.yaml`, `DEPLOY.md`; headings only of `Website/legal.html` and `Website/changelog.html`. Three client facts were confirmed by grep in `DesktopApp/Services/LicenseService.cs` because server bugs depend on them. Nothing was run; every finding is from reading code. Line numbers are for this branch.

## Features

### Licence key format and generation — solid
- What it does: `FS-XXXX-XXXX-XXXX-XXXC`, 15 random Crockford base32 symbols plus a position-weighted checksum, checked offline by server and app (`Server/licensekey.js:41-63`).
- Bugs: none found. `bytes[i] % 32` is unbiased (256 is a multiple of 32); 75 bits of entropy makes guessing pointless.
- UX problems:
  - The prefix is still `FS` (FlowShield) on a product called Basalt. Harmless, but a customer may wonder whose key it is. Changing it would orphan issued keys, so leave it and say nothing.
- Tests: covered (`automation/tests/test_tier1_models.py`, `tier1/test_licensing.py`, `test_tier5_license_spelling.py`).

### Checkout, licence-server mode (`POST /create-checkout`) — rough
- What it does: reserves a key, creates a payment-mode Checkout Session with the key in session and PaymentIntent metadata, requires the terms box, falls back without it if Stripe has no terms URL (`Server/server.js:509-575`).
- Bugs:
  - [high] Buyer is sent to an offline site after paying — `render.yaml` still points `WEBSITE_URL` at GitHub Pages, which CLAUDE.md says is offline on purpose (#165); every Checkout Session's `success_url` is built from it, so a buyer who pays lands on a 404 instead of the success page and never sees the key (and no email provider is configured either, see below) — `render.yaml:23-24`, `Server/server.js:528` — `value: https://seventycookies6-design.github.io/flowshield` / ``success_url: `${WEBSITE_URL}/success.html?session_id={CHECKOUT_SESSION_ID}`,`` — confidence: high that the config says this; medium that it is what is deployed (Render dashboard values can differ). Must change in the go-live batch (#166) together with `ALLOWED_ORIGINS` (`render.yaml:27-28`), or the new host's browser calls are blocked by CORS.
  - [medium] `/create-checkout` is the only customer route with no rate limiter — a script can create unlimited Stripe sessions and `pending` rows — `Server/server.js:509` — `app.post('/create-checkout', async (req, res) => {` (compare `app.get('/get-license', limiter.middleware('get-license'), ...` at 577) — confidence: high.
  - [low] A 100%-off promotion code (`allow_promotion_codes: true`, 527) completes with no PaymentIntent, so the key is stamped on nothing in Stripe; after the next database wipe that licence is unrecoverable by key, and by email (no succeeded payment to find) — `Server/server.js:439`, `449` — `status: subscription ? subscription.status : payment ? paymentStatusOf(payment) : 'active',` — confidence: medium.
  - [low] Raw Stripe error text is returned to the browser — `Server/server.js:573` — `res.status(502).json({ error: 'stripe_error', message: err.message });` — confidence: high.
- UX problems:
  - If the Stripe account has no terms URL, the sale goes through with no terms acceptance and the only signal is `/health` `termsConsent.working:false`. Nobody is told.
- Tests: covered for the happy path (`test_tier2_integration.py`, stripe-marked tiers); no test that the route is rate limited.

### Licence issuance and `GET /get-license` (success-page lookup) — rough
- What it does: resolves a session id to a key, minting one for Payment Link sessions, activating from Stripe's real state, then emailing (`Server/server.js:394-452`, `577-622`).
- Bugs:
  - [low] The comment promises not to make the buyer wait for mail, but the send is awaited before the key is returned; a slow SMTP server delays the key on screen — `Server/server.js:606-608` — `// round-trip; the claim guard stops the webhook duplicating it.` / `const emailed = await deliverLicenseEmail(result.row);` — confidence: high.
- UX problems:
  - A session id is the only credential: anyone with the success URL (browser history, a shared screenshot of the address bar) gets the key forever. Acceptable, but worth knowing.
  - 502/404 answers carry Stripe's raw message (620).
- Tests: covered (`test_tier2_integration.py`, `tier5/test_licensing.py`).

### Stripe webhook — broken
- What it does: verifies the signature, de-duplicates by event id, activates on `checkout.session.completed`, revokes on `charge.refunded`, tracks legacy subscription changes (`Server/server.js:976-1061`).
- Bugs:
  - [high] A failed webhook is never retried — the event id is recorded *before* the handler runs and never released, so when `syncFromSession` throws (Stripe API blip, timeout) the server answers 500, Stripe retries, and the retry is discarded as a duplicate. A buyer who closed the tab before the success page loaded gets no licence row and no email — `Server/server.js:992-995` and `1054-1057`, `Server/db.js:250-255` — `if (!db.claimEvent(event.id, event.type)) {` ... `// 500 asks Stripe to retry; the event id guard makes that safe.` / `return res.status(500).json({ error: 'handler_failed', message: err.message });` — confidence: high. Fix shape: delete the event row in the catch, or record it only after success.
  - [medium] Disputes are ignored: a chargeback (`charge.dispute.created` / `charge.dispute.funds_withdrawn`) leaves the licence active, because only a full refund sets `charge.refunded` — `Server/server.js:1012`, `1051-1052` — `default:` / ``log(`webhook ignored event type ${event.type}`);`` — confidence: high.
  - [low] `charge.refunded` does nothing if the row is not in the cache (wiped database); the refund is only noticed on that customer's next `/validate`. That re-check exists (693-705), so the licence does get revoked, just later — `Server/server.js:1016-1017` — confidence: high.
- UX problems: none customer-visible beyond the above.
- Tests: thin. `test_tier4_adversarial.py` and `test_tier2_integration.py` cover signature rejection and duplicates; nothing exercises "handler throws, Stripe retries".

### Licence email and resend (`deliverLicenseEmail`, `POST /resend-license`) — rough
- What it does: one email per licence via Resend, SMTP or a capture directory, claimed in the database so webhook and success page do not both send; resend answers identically for customers and strangers, with a per-address 10-minute cooldown (`Server/email.js`, `Server/server.js:329-356`, `785-835`).
- Bugs:
  - [high] Not switched on: DEPLOY.md says no provider is configured and `render.yaml` ships the Resend sandbox sender, which Resend only delivers to the account owner's own address. With delivery off, the key exists only on the success page — and that page is on an offline host (see checkout). A buyer can pay and receive nothing — `render.yaml:31-32`, `DEPLOY.md` "Before real money" — `value: FlowShield <onboarding@resend.dev>` — confidence: high for the repo; the live dashboard may differ.
  - [medium] The email states something false: "keep this email, it is the only copy we send", while the product has a resend endpoint and a "resend" control — `Server/email.js:81` — `Here is the key — keep this email, it is the only copy we send.` — confidence: high.
  - [medium] The sender name in `render.yaml` is still "FlowShield" while the email body says "Basalt"; a buyer gets a mail from a brand they did not buy — `render.yaml:32` — confidence: high.
  - [low] If `WEBSITE_URL` is unset the email's only link is the offline GitHub Pages URL — `Server/email.js:22` — `const SITE_URL = (process.env.WEBSITE_URL || 'https://seventycookies6-design.github.io/flowshield')` — confidence: high.
  - [low] `/resend-license` answers 503 `email_not_configured` to the public, which tells a customer nothing useful ("This server has no email provider configured.") — `Server/server.js:796-801` — confidence: high.
- UX problems:
  - The email has no download link, no receipt or refund line, and no "who we are" beyond the product name. It tells the buyer to "go to Settings" (matches `DesktopApp/Views/SettingsView.xaml:96,113`), which is good.
  - The email advertises "You can also activate with this email address instead of the key" (`email.js:55`, `96-97`) — that path is the broken one below.
  - Resend looks up by address only; a buyer who typed a different address at checkout than the one they remember gets the generic "on its way" and waits for nothing. That is the price of not being an oracle, but the page should say "check the address on your Stripe receipt".
- Tests: covered for template, once-only claim, resend and cooldown (`test_tier6_email.py`); real delivery is untested by design.

### Activation (`POST /validate`) — broken
- What it does: resolves key first, then email, rebuilding from Stripe when the cache misses; re-checks the payment at Stripe on every call so refunds propagate; then applies the device cap (`Server/server.js:624-775`).
- Bugs:
  - [high] Activating by email leaks a seat on every machine and cannot be undone from the app. An email-only caller is deliberately not told the key (726-729), so the app saves an empty key (`LicenseService.cs:221` `s.LicenseKey = body.LicenseKey ?? key;`), yet the server still registers a seat for that device (749). On Deactivate the app skips the release because it has no key (`LicenseService.cs:351` `if (!string.IsNullOrWhiteSpace(key))`), and "Your devices" also needs the key. A customer who follows the email's own advice ("activate with this email address instead") and replaces or reinstalls three times is told "already active on 3 devices" with no in-app way out — `Server/server.js:726-729`, `748-749` — `if (key !== row.license_key) {` / `delete view.licenseKey;` ... `const seat = db.registerDevice(row.license_key, deviceId, deviceName, DEVICE_LIMIT);` — confidence: high.
  - [high] An email address alone is a working licence. Anyone who knows a buyer's address gets `isPro: true` and takes one of that buyer's three seats; three strangers lock the buyer out (`device_limit_reached`). DEPLOY.md lists this under "Before real money" and it is still open — `Server/server.js:678-679` — `if (!row && email) row = db.findByEmail(email);` — confidence: high. At $14.99 with emails being semi-public this is both a revenue hole and a support cost. Fix shape already written in DEPLOY.md: email the key, require the key.
  - [medium] After a database wipe every device seat is forgotten (seats live only in SQLite, `Server/db.js:71-78`; the free plan wipes on each deploy, `render.yaml:68-71`), so the cap silently resets on every deploy — the cap is not real on this hosting — confidence: high.
  - [low] `/validate` says "FS-XXXX-XXXX-XXXX-XXXX" and calls Stripe on every validation; with Stripe slow, each app start's licence check is slow. Errors are swallowed and the cached status served, which is the right call (703-705).
- UX problems:
  - "No purchase found for those details." gives no next step (wrong address? typo? refund?) and no support contact.
  - The device-limit message says "Deactivate Basalt on a device you no longer use" — impossible if that device is dead or gone; it should point to "Your devices" in Settings on a machine that still works, or to support.
- Tests: covered for the main paths (`test_tier2_integration.py`, `test_tier4_adversarial.py`, `test_tier7_devices.py`, `tier5/test_licensing.py`); grep finds no test for "activate by email, then deactivate, seat is freed".

### Device cap and seat release (`POST /devices`) — rough
- What it does: lists device names, releases this device by id, another device by an HMAC token, or all devices; needs the licence key; rebuilds the row from Stripe after a wipe (`Server/server.js:848-936`, `Server/devicetoken.js`).
- Bugs:
  - See the email-activation seat leak above; it is the reachable lockout.
  - [low] Releasing another device fails closed with 503 when `DEVICE_TOKEN_SECRET` is unset in production; the customer sees "Releasing another device is unavailable right now. Try again later." though trying later never helps — `Server/server.js:892-897` — confidence: high (config-dependent).
- UX problems:
  - There is no web page for seat management. A customer whose only activated machines are dead must write to support, and `config.js` has `supportEmail: ""`.
  - `release-all` exists server-side; check the app exposes it, since it is the only self-service escape from a full licence.
- Tests: covered (`test_tier7_devices.py`).

### Refunds revoking a licence — rough
- What it does: `charge.refunded` webhook sets `refunded` on a full refund; `/validate` independently re-reads the PaymentIntent with `latest_charge` expanded (`Server/server.js:310-317`, `693-705`, `1012-1022`).
- Bugs: disputes not handled (see webhook). Partial refunds keep the licence, by design and documented.
- UX problems:
  - Revocation only reaches the app on its next successful validation; how long an offline app stays Pro is a client matter outside this scope.
  - A refunded customer who re-buys gets a new key; the old key says "That purchase was refunded" — clear enough.
- Tests: covered (`tier5/test_licensing.py`, stripe tiers); dispute path none.

### Rate limiting and abuse resistance — rough
- What it does: fixed-window 30 requests a minute per IP per route, loopback exempt; per-address resend cooldown; CORS allow-list (`Server/ratelimit.js`, `Server/cooldown.js`, `Server/server.js:79-112`).
- Bugs:
  - `/create-checkout` unlimited (above).
  - [low] Limits and cooldowns are in memory, and the free instance sleeps after 15 minutes, so both reset on every wake — `Server/ratelimit.js:17`, `Server/cooldown.js:13` — confidence: high.
  - [low] `/health` is public and reports licence counts by status, i.e. the sales figure, plus the database path and sender address — `Server/server.js:479` — `database: { driver: db.driver, path: db.DB_PATH, licenses: db.statusCounts() },` — confidence: high.
- UX problems:
  - The 429 text "Please wait a minute and try again" is fine. A shared office or university NAT could hit 30 a minute on `/validate` only with dozens of users, so the limit is reasonable.
- Tests: covered (`test_tier4_adversarial.py`, unit tests on the limiter).

### Rebuilding from Stripe after a wiped database — rough
- What it does: on a cache miss, finds the purchase by the key in PaymentIntent metadata, or by customer email, and rewrites the row (`Server/server.js:143-280`).
- Bugs:
  - Checked and fine: recovery by email needs a Stripe customer, and both paths create one (`Server/server.js:526`, `tools/setup_stripe_store.js:247`, both `customer_creation: 'always'`). A Payment Link made by hand in the dashboard would not, and its buyers could not be found by email after a wipe.
  - [low] `customers.list` matches the address case-sensitively, while the local lookup is case-insensitive (`db.js:120`); "Jane@x.com" at checkout and "jane@x.com" in the app works before a wipe and fails after — confidence: medium.
  - [low] Stripe search is eventually consistent (acknowledged at 161); a key used within about a minute of purchase on a freshly wiped server can read `not_found`.
  - [low] `/create-portal-session` does no recovery, so legacy subscribers get "No Stripe customer is linked" after any deploy — `Server/server.js:955-962` — confidence: high; legacy-only.
- UX problems: invisible when it works. The real fix is the commented-out `disk:` block.
- Tests: covered (`tier5/test_licensing.py` wipes rows and asserts recovery), stripe-marked so not in CI's fast run.

### Cold-start latency — rough
- What it does: Render free plan sleeps after 15 idle minutes; the app retries with "waking up" copy; the site has matching wait copy (`render.yaml:11`, `DEPLOY.md` "It sleeps").
- Bugs: none in code. It is a hosting choice: a buyer's first click on Buy, and first activation, can take about 50 seconds.
- UX problems:
  - A 50-second wait between clicking Buy and seeing Stripe is where a $14.99 impulse purchase is lost. This is already in the go-live batch (#166); it should not slip.
- Tests: client copy covered (`tier1/test_licensing.py`); nothing can test the host.

### Deployment docs and config (`render.yaml`, `DEPLOY.md`) — rough
- What it does: Render blueprint and the runbook.
- Bugs (doc contradictions a person will act on):
  - `DEPLOY.md` says the database is "`node:sqlite` at `/data/licenses.db`" and, lower down, that the disk is ephemeral; `render.yaml:72-76` has the disk commented out.
  - `DEPLOY.md` says "auto-deploy on push does not work"; `render.yaml:16` says `autoDeployTrigger: commit`.
  - `DEPLOY.md` says "a purchase on the published site issues a licence key"; the site is offline (#165).
  - `DEPLOY.md` says "five secrets"; `render.yaml` lists eight `sync:false` entries.
  - Both still say FlowShield throughout (service name is fixed, prose is not).
- UX problems: n/a (internal).
- Tests: `tier5/test_tooling.py` and the doc steward watch parts of this; the contradictions above got through.

### Checkout on the site (`Website/checkout.js`, Payment Link vs licence-server mode) — rough
- What it does: every `data-checkout` button POSTs `/create-checkout` and redirects to Stripe; with no server configured it goes to the Payment Link instead (`Website/checkout.js:113-181`). `config.js:23` sets the server, so the shipped site is always in licence-server mode.
- Bugs:
  - [medium] No fallback and no timeout: when the Render instance is asleep the button reads "Opening secure checkout…" for up to about 50 seconds with nothing changing, and when the server is down the buyer gets "Try again in a minute" although a working Payment Link is sitting in `config.js:17` unused — `Website/checkout.js:143-147`, `175` — `var res = await fetch(SERVER + '/create-checkout', {` / `showAlert('checkout-alert', 'error', friendlyError(err, null));` — confidence: high.
  - [low] The error alert lives only in the pricing section (`index.html:421`); a failed click on the nav or hero Buy button shows its message off-screen — confidence: high.
- UX problems:
  - The Payment Link branch (117-135, 257-283) is dead on the configured build. It also tells buyers to activate by email, the path this audit rates broken. Either delete it or make it the fallback.
  - The config global and storage keys are still `FLOWSHIELD_CONFIG`, `window.FlowShield`, `flowshield_pending_key`, `flowshield-theme` — rename leftovers, invisible to customers.
  - `paymentLink` is a `test_` link (`config.js:17`). Correct for the beta; it is a go-live item.
- Tests: covered (`automation/tests/tier5/test_website.py`, `test_tier2_integration.py`); no test for the server-asleep or server-down path.

### Success page (`Website/success.html`) — rough
- What it does: polls `/get-license` up to 10 times, shows the key, offers Activate (a `flowshield://activate?key=` link), Copy, Email me this key, Download, and manual steps (`Website/success.html`, `Website/checkout.js:191-366`).
- Bugs:
  - [medium] Developer wording shown to a customer who opens the page without a session: "This page expects a `session_id` in the URL" — `Website/checkout.js:244-246` — confidence: high.
  - [low] A refunded or unpaid session polls ten times as "Payment is still settling… (checked 3 of 10)" and ends on "The payment may still be settling", plus, if the key was stashed, "It activates as soon as Stripe confirms the charge" — untrue for a refund — `Website/checkout.js:203`, `350`, `358` — confidence: medium.
- UX problems:
  - Every failure state ends in "refresh" or "try again shortly". None gives a person to write to, because `supportEmail` is `""` (`config.js:28`). A buyer who has paid and sees "Could not retrieve your license" has nowhere to go.
  - "Activate in Basalt" is the primary button, above "Download Basalt". Someone who bought before installing clicks a `flowshield://` link that does nothing, with no explanation.
  - The card still uses the pre-redesign class `glass` (`success.html`, `styles.css:512-514` calls it "the success page's older name").
  - The key is promised nowhere else unless email is configured; the page should say "save this now" when `emailConfigured` is false.
- Tests: covered (`tier5/test_website.py`, `test_tier2_integration.py`).

### Lost-key form (`Website/support.html` + `checkout.js`) — broken
- What it does: takes an email and POSTs `/resend-license`; shows one neutral message whatever the outcome (`Website/checkout.js:448-509`).
- Bugs:
  - [high] The form promises an email the server has just refused to send. With no mail provider (the state DEPLOY.md documents) the server answers 503 `email_not_configured`; a rate limit answers 429; both fall into the final `else`, which tells the customer the key is on its way — `Website/checkout.js:497-498` — `} else {` / `if (note) note.textContent = 'If that address bought Basalt, the license key is on its way.';` — confidence: high. Only a 2xx should get that sentence; 429 and 5xx need "couldn't send right now, try again in a few minutes".
- UX problems:
  - No hint to check spam, to try the address on the Stripe receipt, or what to do if nothing arrives.
- Tests: thin. `tier5/test_website.py` and `test_tier6_email.py` cover the happy path and the non-oracle wording; nothing covers a 503 or 429 answer.

### Support page (`Website/support.html`) — stub
- What it does: says how to send a diagnostic log, links refunds, hosts the lost-key form.
- Bugs:
  - [high] The contact address is a literal placeholder, so there is no way to reach support or ask for the refund the site promises — `Website/support.html` "Get help" — `<p>Email that file to <strong>[support email]</strong> with a short description` — confidence: high. Known OWNER gap (`tier5/test_claims_privacy.py:59-72` allows it while it is on the legal checklist), but it is a launch blocker, not a detail.
- UX problems:
  - No troubleshooting content beyond three bullets: nothing on SmartScreen, antivirus flags, "my key says device limit", moving to a new PC, activating offline, uninstalling.
  - Says "Basalt updates itself"; the changelog lists automatic updates under "Unreleased", so check which is true of the build on the download link (not verified here).
- Tests: thin (placeholder guard only).

### Legal page (`Website/legal.html`, headings only) — rough
- What it does: Terms (9 sections), Privacy Policy, Refund Policy, Contact.
- Bugs:
  - [high] Contact is three placeholders — `Website/legal.html:309-311` — `<p>Basalt is operated by <strong>[operator name]</strong>,` / `<strong>[registered address]</strong>.</p>` / `<p>Support and privacy enquiries: <strong>[support email]</strong>.</p>` — confidence: high. The refund policy's "email us within 14 days" (`index.html:570`) cannot be used; that is a promise the site cannot keep today.
- UX problems: structure is clear and plain-worded. Body text not audited.
- Tests: covered for policy-versus-client consistency (`tier5/test_claims_privacy.py`).

### Sales page (`Website/index.html`) — rough
- What it does: hero with a real capture, three shield levels, a sample day, video and screenshots, three feature cards, pricing, privacy, FAQ, download dialog.
- Bugs:
  - [high] Price is $4.99 in eight places on the page, and nowhere in the repo is $14.99 — `Website/index.html:114`, `155`, `164`, `413`, `418`, `445`, `458`, `556` — `<button class="btn btn-ghost" data-checkout>Buy — $4.99</button>` — confidence: high. The same figure is hard-coded in the app (`DesktopApp/MainWindow.xaml`, `Views/SettingsView.xaml`, `Views/SleepBlockingView.xaml`, `ViewModels/MainViewModel.cs`), in `tools/setup_stripe_store.js`, in `changelog.html` and in tests (`tier5/test_claims_privacy.py`, `tier3/test_licensing.py`, `tier1/test_tooling.py`). A price change is a coordinated edit across site, app, Stripe price and tests; the amount actually charged comes from `STRIPE_PRICE_ID`, so the site and the charge can disagree.
  - [medium] The screenshots and video predate the redesign: `media/today.png`, `blocked-apps.png`, `sprint-complete.png` and the recording were last committed on 19 September (#139), the November redesign merged after, yet the page says "This is the app, not a mock-up. Captures of the build you download" — `Website/index.html:338-339`, and the comment at 131-132 admits `today.png` "is re-captured from the redesigned app under #144" — confidence: medium (not viewed; dated from `git log`).
  - [medium] The FAQ says websites are not handled at all ("Not today… a browser tab is still a way around it", `index.html:519-521`) while the changelog's Unreleased notes describe a website notice by tab title (`changelog.html:80+`). Once that build ships the FAQ undersells the product; today the changelog describes something customers cannot download.
  - [low] Privacy row says the licence check sends "your device name" (`index.html:487`); the FAQ says "your PC and Windows user name" (582). The app sends `"{MachineName} ({UserName})"` (`DesktopApp/Services/DeviceIdentity.cs:41`), so the FAQ is right and the privacy row is vague; `Server/server.js:629` ("no hardware id or user name is sent") is wrong.
- UX problems:
  - Nothing says who makes it. Footer is "© 2026 Basalt"; no person, company, country or contact. For an unsigned installer that closes other programs this is the largest missing trust signal.
  - No comparison. "Most blockers charge $30–$60 every year" is the only positioning, and it is unnamed on purpose. A buyer weighing Cold Turkey (also one-time) gets no reason to pick this.
  - The honest "no website blocking" answer is the right call but it is the deciding weakness against every named competitor, and it is four questions down.
  - The features section shows three cards (journal, sleep blocking, local data). Schedules, routines and study templates, breaks, goals, history and the Store-app picker — all in the changelog — are not on the page.
  - "Hard kill mode for instant closing on Soft" (455) is jargon in a pricing list.
  - The nav carries nine links plus theme and Buy; Terms, Privacy and Refunds belong in the footer only.
  - The FAQ misses the questions a buyer has after paying: how do I get my key, what if I lose it, can I move it to a new PC, does it work offline, what stops me just quitting Basalt.
  - No Open Graph or Twitter tags and no social image, so a shared link on Discord or Reddit is a bare URL.
  - The hero headline "Guard the hours that matter." does not say what the product is; the lede does. The kicker "For Windows 10 and 11" helps.
  - "Is there a Mac or phone version? Not today" is true of what is on sale; fine.
- Tests: covered for honesty and structure (`tier5/test_website.py`, `tier5/test_claims_privacy.py`); the $4.99 figure is pinned by tests, which will need changing with it.

### Download flow and SmartScreen explanation — rough
- What it does: Download opens a "what happens next" dialog, then links to `releases/latest/download/FlowShield-win-Setup.exe` on GitHub; a hero note and an FAQ entry explain the SmartScreen warning; phones get "copy the link" instead (`Website/index.html:147-186`, `609-648`, `749-773`; `styles.css:1349-1351`).
- Bugs:
  - [medium] No ARM download anywhere on the site. `build_release.ps1` builds and uploads `FlowShield-win-arm64-Setup.exe` and says emulation is "the last thing to leave" a blocker to, but the only link is the x64 installer, and an x64 install stays on the x64 update channel — `Website/index.html:148` — `href="https://github.com/seventycookies6-design/flowshield/releases/latest/download/FlowShield-win-Setup.exe">` — confidence: high.
  - [low] The file a Basalt customer downloads and sees in the SmartScreen dialog is called `FlowShield-win-Setup.exe`, from an unknown publisher. Deliberate (the updater needs the old package id), never explained on the page — confidence: high.
- UX problems:
  - The SmartScreen explanation is honest and well placed, said three times (hero, dialog, FAQ). Keep it until the build is signed.
  - Downloads and the update feed sit on GitHub, in a repo that is due to go private (#166); the link and the privacy row naming GitHub (`index.html:491`) both change then.
  - No file size, version number or checksum next to the download button.
  - On phones the copy button falls back to a `mailto:` with no recipient if the clipboard is refused (757-760), which is a reasonable fallback.
- Tests: covered (`tier5/test_website.py`); VM bench reports cover the real install.

### Changelog (`Website/changelog.html`, headings only) — rough
- What it does: release notes from 1.0.0 (11 September) to 1.0.10 (23 September), plus an Unreleased block.
- Bugs:
  - [low] A customer-facing "Unreleased" section lists a dozen changes, including the rename, automatic updates and the website notice, that no download contains.
- UX problems:
  - Ten releases in twelve days, then nothing dated for eight weeks: reads as abandoned, though the Unreleased list shows the opposite.
  - Version 1.0.2 is missing from the list without comment.
- Tests: covered against release tooling (`tier1/test_tooling.py`).

### Release build and installer (`tools/build_release.ps1`, Velopack) — rough
- What it does: publishes self-contained x64 and ARM64 builds, packs each with Velopack on its own channel, and with `-Publish` creates the GitHub Release that the site link and the in-app updater both read.
- Bugs:
  - [medium] `-Publish` has no guard rails: it does not check the branch is an up-to-date `main`, that the tree is clean, that tests passed, or that the version is higher than the last release, and it creates a full release (not a draft), so `releases/latest/download/…` and every installed copy's updater see the upload immediately — `tools/build_release.ps1:126-137` — ``& gh release create "v$Version" ` `` … `--title "Basalt $Version" --notes $notes` — confidence: high. CLAUDE.md asks for "from an up-to-date `main`"; nothing enforces it.
  - [low] No delta packages: `dist` is wiped and earlier releases are never fetched before `vpk pack`, so every update is the full self-contained payload — `tools/build_release.ps1:61` — `Remove-Item 'dist' -Recurse -Force -ErrorAction SilentlyContinue` — confidence: medium.
  - [low] `DesktopApp/FlowShield.csproj:13` still says `<Version>1.0.0</Version>` and the server reports `version: '1.0.0'` (`Server/server.js:64`, `459`), while releases are at 1.0.10. Release builds override it with `-p:Version`; any build made another way reports 1.0.0 and would be offered every update.
- UX problems:
  - Unsigned. The script prints the warning itself (109-112). At launch this is the biggest conversion loss in the whole funnel, and antivirus products treat an unsigned process-killer worse than SmartScreen does.
  - The installed program is `FlowShield.exe`, so Task Manager and Windows' app list show the old name beside a "Basalt" title.
  - Release notes on GitHub are a fixed two-paragraph string; the changelog page is maintained separately by hand.
- Tests: covered for the script's shape and the changelog link (`tier1/test_tooling.py`, `tier5/test_tooling.py`); the installer and updater are covered by the VM bench (`reports/vm/`), not by CI.

## Cross-cutting observations

- **The purchase path does not close today, in three independent ways.** Checkout returns to an offline host (`render.yaml:24`), no mail provider is configured (DEPLOY.md), and there is no support address anywhere (`config.js:28`, `support.html`, `legal.html:309-311`). Any one of these alone leaves a paying customer with nothing. All three are known and parked in the go-live batch (#166) or as OWNER items; they are listed here because together they are the launch.
- **Activation by email is advertised and is the weakest part of the system.** The licence email and the Payment Link success copy both recommend it; it lets a stranger use a buyer's seats, and it leaves the buyer's own app without the key it needs to release seats. Requiring the key removes both problems, and the email resend already covers "I lost my key".
- **Price.** $4.99 is in the site, the app, the Stripe setup script, the changelog and the tests. Moving to $14.99 is one coordinated change with a new Stripe price; the "$30–$60 every year" comparison still holds at $14.99.
- **Rename leftovers (FlowShield → Basalt).** Customer-visible: installer and exe names, `render.yaml` email sender, GitHub URLs, the `FS-` key prefix, `flowshield://`. Internal only: `FLOWSHIELD_CONFIG`, `window.FlowShield`, storage keys, `FLOWSHIELD_DB`, `APP_ID`. The package id, key prefix, URL scheme and `APP_ID` must stay; the email sender should not.
- **Redesign leftovers.** `.glass` on the success page; pre-redesign screenshots and video under a "not a mock-up" heading; `index.html` comments that describe captures still to be retaken (#144).
- **Free-tier hosting shapes the product.** Sleep (50-second first click), wiped database on every deploy (device cap resets, limiter and cooldown reset, recovery round-trips to Stripe). One paid instance with a disk removes a whole class of findings above.
- **Docs disagree with config.** DEPLOY.md contradicts `render.yaml` on the disk, auto-deploy and the number of secrets, and describes the offline site as published.
- **Server comments that are no longer true** and will mislead the next reader: "500 asks Stripe to retry; the event id guard makes that safe" (`server.js:1056`), "Don't make them wait for the SMTP round-trip" (606), "no hardware id or user name is sent" (629).

## Strengths to protect

- The database is treated as a cache of Stripe: keys are stamped into payment metadata and rows are rebuilt on demand, by key before email, with a test tier that wipes rows to prove it (`Server/server.js:143-280`).
- Failure never revokes: a Stripe outage serves the cached status, mail failures never fail a purchase, and the app words transport errors differently from a rejected key.
- Honest copy as policy: the site says what Basalt does not do, explains SmartScreen before the click, never claims an email or receipt it cannot vouch for, and tests enforce it (`tier5/test_claims_privacy.py`).
- Careful abuse design at small scale: non-oracle resend with per-address cooldown, key-only access to devices and the portal, HMAC release tokens that fail closed, loopback-only `?server=` override, offline checksum on keys.
