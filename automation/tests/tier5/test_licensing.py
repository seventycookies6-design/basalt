"""Tier 5: licensing."""

from __future__ import annotations
import json
import os
import subprocess
from datetime import datetime, timedelta, timezone
from pathlib import Path
import pytest
import requests
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from ._helpers import NODE_EXE, _db_admin

# ============================ payment-link purchases get a licence key

class TestPaymentLinkPurchase:
    """
    A Payment Link checkout carries no client_reference_id.

    The published site sells through a Payment Link (GitHub Pages cannot run
    the license server), so a buyer arriving at the success page had no
    reserved key. syncFromSession bailed out with `no_license_reference` and
    the customer got a 422 — having paid.
    """

    def test_minting_is_idempotent_per_session(self, server, needs_stripe):
        """Two lookups of one session must never yield two different keys."""
        created = requests.post(f"{server}/create-checkout", json={}, timeout=45).json()
        session_id = created["sessionId"]

        first = requests.get(f"{server}/get-license",
                             params={"session_id": session_id}, timeout=25).json()
        second = requests.get(f"{server}/get-license",
                              params={"session_id": session_id}, timeout=25).json()

        assert first.get("licenseKey") == second.get("licenseKey"), \
            f"session produced two keys: {first.get('licenseKey')} / {second.get('licenseKey')}"

# ==================================== checkout works under Managed Payments

# ======================= a cancelled subscription actually loses Pro

# ============ Roadmap 5.2 — honest waiting while the licence server wakes

# ============ an email address is not proof of identity (#21)

@pytest.mark.stripe
class TestSurvivesDataLoss:
    """
    Free hosting tiers have ephemeral disks, so licenses.db is wiped on every
    redeploy. Treating it as the record would silently drop every paying
    customer to "not_found" after a routine deploy — so Stripe is the record
    and the database is a cache that rebuilds itself.
    """

    def _pick_active(self):
        raw = _db_admin("pick-active")
        row = json.loads(raw) if raw and raw != "null" else None
        if not row or not row.get("email"):
            pytest.skip("no active licence with an email to exercise recovery against")
        return row

    def test_a_wiped_row_is_rebuilt_from_stripe(self, server, needs_stripe):
        row = self._pick_active()

        wiped = json.loads(_db_admin("forget", row["license_key"]))
        assert wiped["deleted"] is True, wiped

        body = requests.post(f"{server}/validate",
                             json={"email": row["email"]}, timeout=45).json()

        assert body["isPro"] is True, (
            f"a paying customer lost Pro when the database was wiped: {body}"
        )
        # An email alone no longer reveals the key (#21); the row is rebuilt all the same.
        assert "licenseKey" not in body, body
        # Recovery only presented an email, not the wiped key, so it is free to
        # mint a fresh license_key rather than reuse the forgotten one — that
        # guarantee is test_recovery_keeps_the_key_the_customer_already_has's
        # job, which does present the key. Look the rebuilt row up by email.
        rebuilt = json.loads(_db_admin("by-email", row["email"]) or "null")
        assert rebuilt and rebuilt["status"] == "active", rebuilt

    def test_recovery_keeps_the_key_the_customer_already_has(self, server, needs_stripe):
        """
        Minting a fresh key on recovery would orphan the one they wrote down.

        The presented key matters because one email address can hold several
        subscriptions — buying twice, or any Payment Link purchase, creates a
        separate Stripe customer each time. Recovery must return the key the
        customer actually presented, not whichever subscription Stripe happened
        to list first.
        """
        row = self._pick_active()
        original = row["license_key"]

        assert json.loads(_db_admin("forget", original))["deleted"] is True

        body = requests.post(
            f"{server}/validate",
            json={"licenseKey": original, "email": row["email"]},
            timeout=45,
        ).json()

        assert body["isPro"] is True, body
        assert body["licenseKey"] == original, (
            f"recovery issued {body.get('licenseKey')} instead of the customer's "
            f"existing key {original} — is it picking an arbitrary subscription "
            f"for this email?"
        )

    def test_recovery_is_stable_across_repeated_calls(self, server, needs_stripe):
        """Two recoveries of the same licence must not produce two keys."""
        row = self._pick_active()
        original = row["license_key"]

        keys = []
        for _ in range(2):
            _db_admin("forget", original)
            body = requests.post(
                f"{server}/validate",
                json={"licenseKey": original, "email": row["email"]},
                timeout=45,
            ).json()
            keys.append(body.get("licenseKey"))

        assert keys[0] == keys[1] == original, f"recovery churned keys: {keys}"

    def test_a_presented_key_is_not_shadowed_by_the_email(self, server, needs_stripe):
        """
        One address can hold several subscriptions — buying twice, and every
        Payment Link purchase, creates a separate Stripe customer. Resolving
        the email before exhausting the presented key handed the customer a
        *different* subscription's licence key.
        """
        row = self._pick_active()
        original = row["license_key"]
        email = row["email"]

        # Only meaningful when the address really does have more than one.
        others = requests.post(f"{server}/validate", json={"email": email}, timeout=45).json()
        if not others.get("isPro"):
            pytest.skip("no active subscription for this address")

        assert json.loads(_db_admin("forget", original))["deleted"] is True

        body = requests.post(
            f"{server}/validate",
            json={"licenseKey": original, "email": email},
            timeout=45,
        ).json()

        assert body["licenseKey"] == original, (
            f"the email lookup shadowed the presented key: asked for {original}, "
            f"got {body.get('licenseKey')}"
        )

    def test_a_recovered_row_keeps_the_customer_email(self, server, needs_stripe):
        """
        Recovery by key returns `customer` as a bare id, so the address has to
        be fetched. Without it the rebuilt row has no email — the customer
        cannot activate by email and no licence email can reach them, which
        only surfaces after a redeploy has already wiped the cache.
        """
        row = self._pick_active()
        assert json.loads(_db_admin("forget", row["license_key"]))["deleted"] is True

        body = requests.post(f"{server}/validate",
                             json={"licenseKey": row["license_key"]}, timeout=60).json()

        assert body["isPro"] is True, body
        assert body.get("email"), (
            "the recovered licence has no email address; licence emails and "
            "email activation would both silently stop working"
        )

# ============ a one-time purchase after a 7-day trial (#29)

class TestTrialThenOneTimePurchase:
    """
    Basalt moved from a free tier plus a $4.99/month subscription to a
    7-day trial with everything unlocked and a one-time $4.99 purchase. Each
    check here guards a way that change could silently come undone.
    """

    @staticmethod
    def read(*parts) -> str:
        return (Path(DESKTOP_DIR).parent.joinpath(*parts)).read_text(encoding="utf-8")

    def test_checkout_takes_a_one_time_payment(self):
        route = self.read("Server", "server.js").split("app.post('/create-checkout'")[1].split("\napp.")[0]
        assert "mode: 'payment'" in route and "mode: 'subscription'" not in route
        assert "payment_intent_data: { metadata: { license_key" in route, \
            "the key must go on the payment, or a lost database can't be rebuilt"
        assert "customer_creation: 'always'" in route, \
            "without a customer the purchase can't be found by email"

    def test_a_refund_revokes_the_licence(self):
        server = self.read("Server", "server.js")
        status = server.split("function paymentStatusOf")[1].split("\n}")[0]
        assert "charge.refunded" in status and "'refunded'" in status
        assert "case 'charge.refunded':" in server
        validate = server.split("app.post('/validate'")[1].split("\napp.")[0]
        assert "row.stripe_payment_intent_id" in validate, \
            "/validate must re-check a purchase, or a missed refund webhook keeps it active"

    def test_payments_are_recoverable_after_data_loss(self):
        recover = self.read("Server", "server.js").split("async function recoverFromStripe")[1].split("\n}")[0]
        assert "paymentIntents.search" in recover and "paymentIntents.list" in recover

# ==================== a trial that never nags (F20, #9) =====================

# ===================== Roadmap 5.7 — see and manage your devices (UI)

# ============ Overhaul item 10b — Deactivate tells the truth

# ============ Overhaul item 10a — the device cap can be escaped from a new PC

# ============ Overhaul item 10c — activation by email no longer leaks a seat

class TestEmailActivationCanReleaseItsSeat:
    """
    Activating by email took a seat on the server, but the app stored no key
    (the server never tells an email-only caller the key), and Deactivate
    released only by key: the seat could never be given back. The app now keeps
    the per-device seat token /validate returns and releases with that.
    """

    SERVICE = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(encoding="utf-8")
    SERVER = (Path(DESKTOP_DIR).parent / "Server" / "server.js").read_text(encoding="utf-8")
    TOKENS = (Path(DESKTOP_DIR).parent / "Server" / "devicetoken.js").read_text(encoding="utf-8")

    def own_seat(self) -> str:
        return self.SERVICE.split("private async Task<SeatRelease> ReleaseOwnSeatAsync")[1].split(
            "\n    }")[0]

    def test_an_install_from_before_seat_tokens_fetches_one_first(self):
        body = self.own_seat()
        assert 'await ValidateAsync("", settings.LicenseEmail, settings, progress)' in body
        assert "if (!check.Definitive) return SeatRelease.Failed;" in body, \
            "an unreachable server must not be read as 'no seat to release'"

    def test_the_server_branch_needs_no_key_and_accepts_no_email(self):
        devices = self.SERVER.split("app.post('/devices'")[1].split("\napp.")[0]
        branch = devices.split("if (!key && action === 'release' && ownIds.length && presentedSeatToken)")[1].split(
            "if (!key) {")[0]
        assert "tokensMatch(seatToken(d.license_key, d.device_id), presentedSeatToken)" in branch
        assert "licenseKey" not in branch and "devices:" not in branch, \
            "the seat-token answer must carry no key and no device list"
        assert "req.body?.email" not in devices and "body.email" not in devices, \
            "/devices must not read an email address from the request"

# ============ Overhaul item 10d — the trial-ended screen activates like Settings

# ============ Overhaul item 10e — renaming the PC no longer takes another seat

# ============ Review of overhaul item 10 — fixes found reading the licence work

# ============ one-time purchase gaps: delayed payments and free orders (#450)

FAKE_STRIPE = Path(__file__).with_name("_fake_stripe.js")

# A purchase as Stripe holds it after checkout: paid for by default.
_BUY = """
const KEY = 'FS-295X-1XXH-R8HF-4VKK';
const EMAIL = 'buyer@example.com';
function buy(world, { free = false, unpaid = false, link = false, guest = false } = {}) {
  if (!guest) world.customers.cus_1 = { id: 'cus_1', email: EMAIL, metadata: {} };
  if (!free) {
    world.payments.pi_1 = {
      id: 'pi_1', customer: 'cus_1', status: unpaid ? 'processing' : 'succeeded',
      metadata: link ? {} : { license_key: KEY, app: 'FlowShield' },
      latest_charge: { refunded: false },
    };
  }
  return (world.sessions.cs_1 = {
    id: 'cs_1', mode: 'payment', status: 'complete',
    payment_status: unpaid ? 'unpaid' : free ? 'no_payment_required' : 'paid',
    client_reference_id: link ? null : KEY, metadata: {},
    customer: guest ? null : 'cus_1', customer_details: { email: EMAIL },
    payment_intent: free ? null : 'pi_1',
  });
}
"""

def _fake_stripe(tmp_path, scenario: str) -> dict:
    """Run a scenario against the real server with an in-memory Stripe."""
    env = {k: v for k, v in os.environ.items()
           if k not in ("RESEND_API_KEY", "SMTP_URL", "SMTP_HOST", "DEVICE_LIMIT")}
    env.update(FLOWSHIELD_DB=str(tmp_path / "licences.db"),
               FLOWSHIELD_DB_DRIVER="node-sqlite",
               EMAIL_CAPTURE_DIR=str(tmp_path / "outbox"))
    script = f"{_BUY}\nrequire({json.dumps(str(FAKE_STRIPE))})(async (t) => {{ {scenario} }});"
    result = subprocess.run([NODE_EXE, "-e", script], cwd=str(SERVER_DIR), env=env,
                            capture_output=True, text=True, timeout=60)
    assert result.returncode == 0, result.stderr[-1500:]
    return json.loads(result.stdout.strip().splitlines()[-1])

def _emails(tmp_path) -> int:
    outbox = tmp_path / "outbox"
    return len(list(outbox.iterdir())) if outbox.exists() else 0

class TestDelayedPayment:
    """
    A delayed payment method completes Checkout while still unpaid, and only
    checkout.session.async_payment_succeeded says the money arrived. It was
    ignored, so the buyer was never emailed; and a completed session counted
    as paid whatever its payment_status said.
    """

    @pytest.mark.parametrize("has_payment", [True, False])
    def test_an_unpaid_session_unlocks_nothing(self, tmp_path, has_payment):
        out = _fake_stripe(tmp_path, f"""
            const session = buy(t.world, {{ unpaid: true }});
            if (!{json.dumps(has_payment)}) session.payment_intent = null;
            const hook = await t.webhook('checkout.session.completed', session);
            const page = await t.get('/get-license?session_id=cs_1');
            const byKey = await t.post('/validate', {{ licenseKey: KEY }});
            const byEmail = await t.post('/validate', {{ email: EMAIL }});
            return {{ hook, page, byKey, byEmail }};
        """)
        assert out["hook"]["http"] == 200, out
        assert out["page"]["http"] == 202 and out["page"]["pending"] is True, out
        for name in ("page", "byKey", "byEmail"):
            assert out[name]["isPro"] is False, (name, out[name])
        assert _emails(tmp_path) == 0

    def test_it_activates_and_emails_once_when_the_payment_arrives(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            const session = buy(t.world, { unpaid: true });
            await t.webhook('checkout.session.completed', session);
            session.payment_status = 'paid';
            t.world.payments.pi_1.status = 'succeeded';
            const hook = await t.webhook('checkout.session.async_payment_succeeded', session);
            const row = t.db.findByKey(KEY);
            await t.webhook('checkout.session.async_payment_succeeded', session);
            await t.get('/get-license?session_id=cs_1');
            return { hook, row };
        """)
        assert out["hook"]["http"] == 200, out
        assert out["row"]["status"] == "active", out
        assert _emails(tmp_path) == 1

    def test_it_still_activates_when_that_webhook_never_comes(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            const session = buy(t.world, { unpaid: true });
            await t.webhook('checkout.session.completed', session);
            const before = await t.post('/validate', { licenseKey: KEY });
            session.payment_status = 'paid';
            t.world.payments.pi_1.status = 'succeeded';
            const after = await t.post('/validate', { licenseKey: KEY });
            return { before, after };
        """)
        assert out["before"]["isPro"] is False, out
        assert out["after"]["isPro"] is True, out

    def test_a_failed_payment_activates_nothing(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            const session = buy(t.world, { unpaid: true });
            await t.webhook('checkout.session.completed', session);
            t.world.payments.pi_1.status = 'requires_payment_method';
            const hook = await t.webhook('checkout.session.async_payment_failed', session);
            const check = await t.post('/validate', { licenseKey: KEY });
            return { hook, check };
        """)
        assert out["hook"]["http"] == 200, out
        assert out["check"]["isPro"] is False, out
        assert _emails(tmp_path) == 0

class TestAFreePurchaseSurvivesAWipedDatabase:
    """
    A 100%-off purchase has no PaymentIntent, and recovery only looked at
    payments and subscriptions, so the licence died with the database.
    """

    @pytest.mark.parametrize("shape", ["{ free: true }",
                                       "{ free: true, link: true }",
                                       "{ free: true, link: true, guest: true }"])
    def test_it_comes_back_by_key_and_by_email(self, tmp_path, shape):
        out = _fake_stripe(tmp_path, f"""
            const session = buy(t.world, {shape});
            await t.webhook('checkout.session.completed', session);
            const bought = (await t.get('/get-license?session_id=cs_1')).licenseKey;
            t.wipe();
            const byKey = await t.post('/validate', {{ licenseKey: bought }});
            t.wipe();
            await t.post('/validate', {{ email: EMAIL }});
            const byEmail = t.db.findByEmail(EMAIL);
            t.wipe();
            await t.webhook('checkout.session.completed', session);
            const resynced = t.db.findByEmail(EMAIL);
            return {{ bought, byKey, byEmail, resynced,
                      customers: Object.keys(t.world.customers).length }};
        """)
        assert out["byKey"]["isPro"] is True, out
        assert out["byEmail"]["license_key"] == out["bought"], out
        assert out["byEmail"]["status"] == "active", out
        assert out["resynced"]["license_key"] == out["bought"], out
        assert out["customers"] == 1, out

    @pytest.mark.parametrize("change", [
        "session.status = 'open';",
        "session.payment_status = 'unpaid';",
        "delete t.world.sessions.cs_1;",
    ])
    def test_the_stamp_alone_grants_nothing(self, tmp_path, change):
        out = _fake_stripe(tmp_path, f"""
            const session = buy(t.world, {{ free: true }});
            await t.webhook('checkout.session.completed', session);
            {change}
            t.wipe();
            const byKey = await t.post('/validate', {{ licenseKey: KEY }});
            const byEmail = await t.post('/validate', {{ email: EMAIL }});
            return {{ byKey, byEmail }};
        """)
        assert out["byKey"]["isPro"] is False and out["byEmail"]["isPro"] is False, out

    def test_a_customer_who_bought_nothing_gets_nothing(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            t.world.customers.cus_1 = { id: 'cus_1', email: EMAIL, metadata: {} };
            return await t.post('/validate', { email: EMAIL });
        """)
        assert out["isPro"] is False and out["reason"] == "not_found", out

class TestAStripeErrorIsNotAVerdict:
    """
    /validate answered not_found with HTTP 200 when its cache was empty and
    Stripe errored, and the app locks a paying customer out on any 200.
    """

    @pytest.mark.parametrize("who", ["{ licenseKey: KEY }", "{ email: EMAIL }",
                                     "{ licenseKey: KEY, email: EMAIL }"])
    def test_a_wiped_cache_during_an_outage_says_try_again(self, tmp_path, who):
        out = _fake_stripe(tmp_path, f"""
            const session = buy(t.world);
            await t.webhook('checkout.session.completed', session);
            t.wipe();
            t.world.down = true;
            const during = await t.post('/validate', {who});
            t.world.down = false;
            const after = await t.post('/validate', {who});
            return {{ during, after }};
        """)
        assert out["during"]["http"] == 503, out
        assert "reason" not in out["during"], out
        assert out["after"]["http"] == 200 and out["after"]["isPro"] is True, out

    def test_a_cached_license_still_works_during_an_outage(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            const session = buy(t.world);
            await t.webhook('checkout.session.completed', session);
            t.world.down = true;
            return await t.post('/validate', { licenseKey: KEY });
        """)
        assert out["http"] == 200 and out["isPro"] is True, out

    @pytest.mark.parametrize("down,http", [("'search'", 200), ("true", 503)])
    def test_a_second_purchase_never_stands_in_for_the_key(self, tmp_path, down, http):
        """The cache holds only the other purchase under the same address."""
        out = _fake_stripe(tmp_path, f"""
            const session = buy(t.world);
            await t.webhook('checkout.session.completed', session);
            t.wipe();
            const OTHER = 'FS-AAAA-BBBB-CCCC-DDDD';
            t.db.createPending(OTHER, EMAIL, null);
            t.db.activate(OTHER, {{ status: 'active', email: EMAIL }});
            t.world.down = {down};
            return await t.post('/validate', {{ licenseKey: KEY, email: EMAIL }});
        """)
        assert out["http"] == http, out
        if http == 200:
            assert out["isPro"] is True and out["licenseKey"] == "FS-295X-1XXH-R8HF-4VKK", out

    def test_a_key_nobody_bought_is_still_refused(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            return await t.post('/validate', { licenseKey: KEY, email: EMAIL });
        """)
        assert out["http"] == 200 and out["reason"] == "not_found", out

class TestOneSyncForEveryPath:
    """The webhook, success page, /validate and recovery share one writer."""

    def test_a_refunded_purchase_is_not_revived(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            const session = buy(t.world);
            await t.webhook('checkout.session.completed', session);
            t.world.payments.pi_1.latest_charge.refunded = true;
            const checked = await t.post('/validate', { licenseKey: KEY });
            const page = await t.get('/get-license?session_id=cs_1');
            await t.webhook('checkout.session.completed', session);
            t.wipe();
            const recovered = await t.post('/validate', { email: EMAIL });
            return { checked, page, recovered };
        """)
        for name in ("checked", "page", "recovered"):
            assert out[name]["isPro"] is False, (name, out[name])
        assert out["recovered"]["http"] == 200
        assert out["recovered"]["reason"] == "license_refunded", out

    def test_a_historical_subscription_session_is_never_treated_as_free_pro(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            t.world.customers.cus_1 = {
              id: 'cus_1', email: EMAIL,
              metadata: { license_key: KEY, app: 'FlowShield', checkout_session: 'cs_sub' },
            };
            t.world.sessions.cs_sub = {
              id: 'cs_sub', mode: 'subscription', status: 'complete',
              payment_status: 'paid', client_reference_id: KEY, metadata: {},
              customer: 'cus_1', customer_details: { email: EMAIL },
              payment_intent: null, subscription: 'sub_old',
            };
            const page = await t.get('/get-license?session_id=cs_sub');
            const byKey = await t.post('/validate', { licenseKey: KEY });
            const byEmail = await t.post('/validate', { email: EMAIL });
            return { page, byKey, byEmail };
        """)
        assert out["page"]["http"] == 422 and out["page"]["error"] == "unsupported_session_mode", out
        assert out["byKey"]["isPro"] is False and out["byKey"]["reason"] == "not_found", out
        assert out["byEmail"]["isPro"] is False and out["byEmail"]["reason"] == "not_found", out

    def test_revisiting_a_paid_payment_link_after_wipe_keeps_the_stamped_key(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            buy(t.world, { link: true });
            const first = await t.get('/get-license?session_id=cs_1');
            t.wipe();
            const again = await t.get('/get-license?session_id=cs_1');
            return { first, again };
        """)
        assert out["first"]["isPro"] is True and out["again"]["isPro"] is True, out
        assert out["first"]["licenseKey"] == out["again"]["licenseKey"], out

    def test_a_free_session_retrieve_outage_returns_503_not_not_found(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            const session = buy(t.world, { free: true });
            await t.webhook('checkout.session.completed', session);
            t.wipe();
            t.world.down = 'retrieve';
            return await t.post('/validate', { licenseKey: KEY });
        """)
        assert out["http"] == 503 and out["error"] == "lookup_unavailable", out


class TestResendCooldown:
    """#286: /resend-license needs a per-address cooldown, not only a per-IP limit."""

    def _run(self, script):
        result = subprocess.run([NODE_EXE, "-e", script], cwd=str(SERVER_DIR),
                                capture_output=True, text=True, timeout=60)
        assert result.returncode == 0, result.stderr[:400]
        return json.loads(result.stdout.strip().splitlines()[-1])

    def test_one_send_per_address_per_window_across_case(self):
        out = self._run(
            "let t=0;const c=require('./cooldown').createCooldown({windowMs:600000,now:()=>t});"
            "const r=[c.tryAcquire('a@x.com'),c.tryAcquire(' A@X.com '),c.tryAcquire('b@x.com')];"
            "t=599999;r.push(c.tryAcquire('a@x.com'));"
            "t=600000;r.push(c.tryAcquire('a@x.com'));"
            "console.log(JSON.stringify(r));")
        assert out == [True, False, True, False, True]

    def test_a_zero_window_disables_it(self):
        out = self._run(
            "const c=require('./cooldown').createCooldown({windowMs:0});"
            "console.log(JSON.stringify([c.tryAcquire('a@x.com'),c.tryAcquire('a@x.com')]));")
        assert out == [True, True]


class TestLostKeyFormTellsTheTruth:
    """Runs the real lostKeyOutcome function from Website/checkout.js in Node."""

    HARNESS = r"""
    const fs = require('fs'), vm = require('vm');
    const [src, cases] = process.argv.slice(1);
    const sandbox = {
      window: {
        location: { hostname: 'basalt.example', search: '' },
        FLOWSHIELD_CONFIG: { licenseServerUrl: 'https://licence.example.test' },
      },
      document: { getElementById: () => null, querySelector: () => null,
                  querySelectorAll: () => [], addEventListener: () => {} },
      URLSearchParams, URL, console, setTimeout, fetch: () => Promise.reject(new Error('x')),
    };
    vm.createContext(sandbox);
    vm.runInContext(fs.readFileSync(src, 'utf8'), sandbox);
    const out = JSON.parse(cases).map(([status, payload]) =>
      sandbox.window.FlowShield.lostKeyOutcome(status, payload));
    process.stdout.write(JSON.stringify(out));
    """

    ON_ITS_WAY = "If that address bought Basalt, the license key is on its way."

    def _outcomes(self, cases):
        result = subprocess.run(
            [NODE_EXE, "-e", self.HARNESS, str(Path(WEBSITE_DIR) / "checkout.js"),
             json.dumps(cases)],
            capture_output=True, text=True, timeout=30)
        assert result.returncode == 0, result.stderr[:400]
        return json.loads(result.stdout)

    def test_only_a_success_says_the_key_is_on_its_way(self):
        ok, no_mail, limited, broken = self._outcomes([
            [200, {"ok": True, "message": self.ON_ITS_WAY}],
            [503, {"error": "email_not_configured",
                   "message": "This server has no email provider configured."}],
            [429, {"error": "rate_limited",
                   "message": "Too many requests. Please wait a minute and try again."}],
            [500, None],
        ])
        assert ok == {"sent": True, "message": self.ON_ITS_WAY}
        for failed in (no_mail, limited, broken):
            assert failed["sent"] is False
            assert "on its way" not in failed["message"], failed["message"]

    def test_no_mail_provider_and_too_many_requests_each_say_what_happened(self):
        no_mail, limited = self._outcomes([[503, None], [429, None]])
        assert no_mail["message"] != limited["message"]
        assert "cannot send email right now" in no_mail["message"]
        assert "no key was sent" in no_mail["message"]
        assert "Too many requests" in limited["message"]
        assert "no email was sent" in limited["message"]

    def test_a_bad_address_is_still_asked_for_again(self):
        (bad,) = self._outcomes([[400, {"error": "missing_email"}]])
        assert bad == {"sent": False, "message": "Enter a valid email address."}

    def test_the_failure_messages_keep_to_the_tone_rules(self):
        messages = [o["message"] for o in self._outcomes([[503, None], [429, None], [500, None]])]
        for message in messages:
            assert "!" not in message
            assert "licence" not in message.lower(), "customer text spells it license"
