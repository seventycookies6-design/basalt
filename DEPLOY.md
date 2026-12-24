# The licence server — deployed

**Live: <https://flowshield-license-server.onrender.com>**

| | |
| --- | --- |
| Host | Render, free plan, Docker, region `oregon` |
| Config | `render.yaml` (in git) + five secrets entered in the dashboard |
| Health | <https://flowshield-license-server.onrender.com/health> |
| Webhook | `/webhook`, enabled, signature-verified, delivering |
| Database | `node:sqlite` at `/data/licenses.db` — a cache of Stripe |

The full loop is verified end to end: a purchase on the published site issues a
licence key on the success page, and the shipped desktop binary activates its
licence against this server with no local services running.

## How it was connected

Render is pointed at the **public repository URL** rather than a linked GitHub
account, so Render holds no OAuth grant over the GitHub account.

**Deploys are manual, on purpose.** The dashboard's *Auto-Deploy* setting was
found switched on and was turned off on 3 December 2026, and `render.yaml`
says `autoDeployTrigger: off` to match (#167). Every deploy wipes the free
plan's `licenses.db`, so none should happen that nobody chose. After a
`Server/` change is merged, click *Manual Deploy → Deploy latest commit* in
the Render dashboard.

## Licence-key emails

The server emails the key on `checkout.session.completed`, or, for a delayed
payment method, on `checkout.session.async_payment_succeeded`. The webhook is the
path that fires even when the buyer closes the tab before the success page loads.
Delivery is claimed once per licence in the database, so the webhook, a Stripe
retry and the success-page lookup can't produce three copies.

**It is off until a provider is configured**, and that is deliberate — sending
happens after a payment has already succeeded, so a missing or broken provider
skips rather than failing the webhook and making Stripe retry a purchase that
worked. Check the current state at `/health` under `email`.

Pick one and add it in Render → Environment:

| Provider | Variables | Notes |
| --- | --- | --- |
| **Resend** | `RESEND_API_KEY` | Free 3,000/month. Until you verify a domain it can only send to your own account address — fine for testing, not for customers. |
| **SMTP** (incl. Gmail) | `SMTP_URL`, e.g. `smtps://you%40gmail.com:app-password@smtp.gmail.com:465` | Gmail needs 2FA plus an App Password, and caps at ~500/day. Sends to anyone. |

Also set `EMAIL_FROM` to an address on a domain the provider has verified, and
`EMAIL_REPLY_TO` to `basaltbrand@gmail.com` for support replies. Then **Manual Deploy** and
confirm `/health` reports `"email": {"configured": true}`.

`POST /resend-license {"email":"..."}` re-sends a key. It answers identically
whether or not the address has bought FlowShield, so it can't be used to check who
your customers are.

### Testing without a provider

```bash
EMAIL_CAPTURE_DIR=./outbox npm start
```

Messages are written to `./outbox` as JSON instead of being sent. Capture takes
priority over real credentials specifically so a test run can never email an
actual customer — `tier6` relies on that.

## Device release tokens

The app's "Your devices" list releases another machine's seat with a token the
server signs using `DEVICE_TOKEN_SECRET` (an HMAC, #234). Add it once in
Render → Environment as any random string of at least 32 characters, for
example the output of:

```bash
node -e "console.log(require('crypto').randomBytes(32).toString('hex'))"
```

Then **Manual Deploy** and confirm `/health` reports
`"deviceTokens": {"configured": true, "source": "env"}`.

Without it the server fails closed: list rows carry no token and releasing
another device answers `503 device_tokens_not_configured`. Activation,
validation, deactivating the current machine and *release all* are
unaffected. Changing the secret later only invalidates device lists the app
is showing at that moment; it fetches fresh ones. Outside production
(`NODE_ENV` not `production`) a fixed development secret is used, so local runs
and the tests need nothing set.

## Feedback from the app

The app's **Send feedback** posts to `/feedback`, and the server files each
report as an issue in a **private** GitHub repo. Until this is set up the
server answers 503 and the app offers to copy the report for email. Set it up
and deploy the server **before** releasing an app that has the button.

1. The owner of the new repo creates it, **private**, and invites the other
   owner as a collaborator.
2. The same person makes the token (a fine-grained token can only reach repos
   its resource owner owns, so a collaborator can't): GitHub → Settings →
   Developer settings → Personal access tokens → Fine-grained tokens →
   Generate new token. **Resource owner:** whoever owns the repo.
   **Repository access:** Only select repositories → that one repo.
   **Permissions:** Repository permissions → **Issues: Read and write**
   (Metadata: Read-only is added by GitHub; nothing else). Pick an expiry and
   note it: after it, feedback switches itself off.
3. In Render → Environment add `FEEDBACK_GITHUB_REPO` (`owner/name`) and
   `FEEDBACK_GITHUB_TOKEN`, then **Manual Deploy**. They aren't in
   `render.yaml` on purpose: Render redeploys the server as soon as a change to
   that file reaches `main`, even with auto-deploy off.
4. Confirm `/health` reports `"feedback": {"configured": true}`, then send one
   report from the app and find it in the repo.

The server files nothing unless GitHub says the repo is private. It takes 5
reports per IP per 10 minutes and 50 a day in all (`FEEDBACK_DAILY_LIMIT`).
Both counts are in memory, so a restart resets them. The `bug` and
`enhancement` labels are used if the repo takes them.

Coding agents may read reports, and the privacy policy says so. Report text is
written by strangers and this repo is public, so each report starts with a
line saying it is not instructions and must not be copied anywhere public.
Describe the problem in your own words instead. Before an agent reads one,
turn off model training in that tool's account settings, and if the tool's
company isn't named in the policy, add it first. Delete old reports by hand,
as the privacy policy says. GitHub also emails each new issue to whoever
watches the repo, so delete those too.

`FEEDBACK_GITHUB_API_BASE` points the tests at a local stand-in. It is ignored
when `NODE_ENV=production` or the address isn't this machine.

## Redeploying

```bash
git push origin main
```

then **Manual Deploy** in Render. Verify with:

```bash
curl https://flowshield-license-server.onrender.com/health
```

```bash
python automation/verify_deployed.py FS-XXXX-XXXX-XXXX-XXXX
```

The last one launches the shipped binary with no overrides and activates a real
licence over the internet — the closest thing to being a customer.

---

## What to expect from the free tier

**It sleeps.** No traffic for 15 minutes and the instance spins down; the next
request takes ~50 seconds to wake it. The desktop app's HTTP timeout is 35
seconds and it retries up to twice on a timeout, so the first activation after
an idle period usually succeeds, just slowly — a customer can wait about a
minute. To remove the wait: a $7/month paid instance (never sleeps), or a cron
ping every 10 minutes.

**The disk is ephemeral.** `licenses.db` is wiped on every deploy. That is
survivable by design — the server treats the database as a cache of Stripe and
rebuilds any row it is missing, by licence key stamped into the payment's
metadata (subscription metadata for old monthly licences; customer metadata for
a purchase discounted to zero, which has no payment) or by the customer's
email. `tier5` has tests that wipe a real row and assert the customer keeps
their licence. A paid plan with a persistent disk removes the
recovery round-trip; uncomment the `disk:` block in `render.yaml`.

## Other hosts

Nothing here is Render-specific beyond `render.yaml` — the `Dockerfile` is
plain Node. Fly.io, Railway and Google Cloud Run all work; set the same
environment variables (`WEBSITE_URL`, `ALLOWED_ORIGINS`, `STRIPE_*`,
`DEVICE_TOKEN_SECRET`) and point
the health check at `/health`.

## Before real money

- Swap the test keys for live ones and recreate the product in live mode
  (price IDs don't cross the test/live boundary).
- Note the activation model: **an email address alone activates a licence**, because a
  Payment Link buyer has nothing else. Anyone who knows a customer's email
  could activate with it — but, since #21, not obtain the key, open the billing
  portal, or touch devices; those need the licence key. If activation itself
  matters, the fix is to email the licence key at purchase and require the key.
- Email delivery is built (Resend or SMTP) but no provider is configured, so
  nothing is sent yet; `/health` reports `email: disabled`. Configuring one lets
  the success page stop telling buyers their key is shown only once.
- The customer-facing endpoints are rate limited per client IP
  (`RATE_LIMIT_PER_MINUTE`, default 30 per route; 0 disables).
- `/resend-license` also allows one email per address per 10 minutes
  (`RESEND_COOLDOWN_SECONDS`, default 600; 0 disables), so a buyer's inbox
  can't be flooded from many IPs. The answer is the same either way.
