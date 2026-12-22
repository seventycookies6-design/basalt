# Split by tools/split_tests.py; edit this area directly after merge.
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

    def test_sync_mints_a_key_when_there_is_no_reference(self):
        source = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        block = source.split("async function syncFromSession")[1].split("\n}")[0]

        assert "licensekey.generate()" in block, (
            "syncFromSession must mint a key for sessions without a "
            "client_reference_id — Payment Link buyers have no reserved key"
        )
        assert "findBySession" in block, (
            "minting must be keyed to the session id, or a refresh issues a "
            "second key for the same purchase"
        )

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

class TestCheckoutManagedPayments:
    """
    Stripe rejects `custom_text` outright once Managed Payments is enabled
    (on by default for newer accounts — see the tax-code comment in
    tools/setup_stripe_store.js for the same default hitting another field):
    every /create-checkout call returned a 500 for every buyer, "custom_text
    cannot be used with Managed Payments". Managed Payments is kept on rather
    than disabled per-request, matching that script's choice, so custom_text
    must simply never be sent — not merely toggled off with
    managed_payments[enabled]=false.

    Unit-by-source and stripe-key-free on purpose: this is exactly the class
    of bug CI cannot catch (CI has no keys) but that breaks every real
    checkout, so the regression test must not depend on keys either.
    """

    def test_create_checkout_never_sends_custom_text(self):
        source = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        create_checkout = source.split("app.post('/create-checkout'")[1].split("\napp.post(")[0]
        assert "custom_text:" not in create_checkout, (
            "custom_text cannot be used once Managed Payments is enabled; "
            "Stripe rejects the whole checkout session with a 500 for every buyer"
        )
        assert "consent_collection" in create_checkout, (
            "the terms-of-service consent checkbox must still be requested"
        )


# ======================= a cancelled subscription actually loses Pro

class TestLicenseRevocation:
    """
    The startup re-check downgraded Pro only for a hardcoded list of statuses
    (not_found, canceled, unpaid). A subscription ending as incomplete_expired
    or paused kept Pro indefinitely.
    """

    def test_downgrade_is_not_a_hardcoded_status_list(self):
        source = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(
            encoding="utf-8")
        refresh = source.split("public async Task RefreshAsync")[1].split("\n    }")[0]

        assert 'result.Status is "not_found"' not in refresh, (
            "matching specific bad statuses silently keeps Pro for any status "
            "not on the list"
        )
        assert "result.Definitive" in refresh and "!result.IsPro" in refresh, \
            "downgrade should follow the server's verdict"

    def test_an_unreachable_server_is_not_a_verdict(self):
        """A flaky connection must never revoke a paying user's licence."""
        source = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(
            encoding="utf-8")
        failure = source.split("public static LicenseResult Failure")[1].split(";")[0]
        assert "Definitive: false" in failure, \
            "transport failures must be marked non-definitive"


# ============ Roadmap 5.2 — honest waiting while the licence server wakes

class TestHonestWaitingNeverClaimsInvalidKey:
    """
    A timeout while the Render free instance wakes up must never be worded
    like a rejected key. Before this fix, the UI's headline was always
    "❌ Not activated" regardless of whether the server rejected the key
    or was simply unreachable, and the retry loop gave up after one short,
    undelayed retry with no distinction between "the key is wrong" and
    "the host hasn't woken up yet".
    """

    def test_activate_view_model_treats_transport_failure_differently(self):
        source = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(
            encoding="utf-8")
        activate = source.split("private async Task ActivateAsync")[1].split(
            "\n    private async Task DeactivateAsync")[0]

        assert "IsTransportFailure" in activate, (
            "ActivateAsync must branch on whether the failure was a transport "
            "problem before choosing its headline"
        )
        assert "Couldn't reach the license server" in activate, (
            "a timeout/connection failure needs its own honest headline, "
            "distinct from a rejected key"
        )
        # The rejection headline must stay reachable, but only from the
        # non-transport branch.
        # Only what follows the server call: "nothing typed" is answered
        # before it, with the same headline, and never reaches the server.
        activate = activate.split("_license.ValidateAsync(")[1]
        not_activated_index = activate.index('"Not activated"')  # no emoji in product copy since #434
        transport_index = activate.index("IsTransportFailure")
        assert transport_index < not_activated_index, (
            "the transport-failure branch must be checked before falling "
            "through to the generic rejection headline"
        )

    def test_license_service_never_maps_a_timeout_to_a_rejection_reason(self):
        source = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(
            encoding="utf-8")
        validate = source.split("public async Task<LicenseResult> ValidateAsync")[1].split(
            "\n    /// <summary>Silent re-check")[0]

        # Every path that gives up on the transport (response stays null)
        # must return through LicenseResult.Failure, never construct a
        # definitive rejection.
        unreachable_branch = validate.split("if (response is null)")[1].split(
            "using var _ = response;")[0]
        assert "LicenseResult.Failure" in unreachable_branch
        assert "Definitive: true" not in unreachable_branch

    def test_retry_schedule_is_the_shared_pure_helper(self):
        """Tier 1 unit-tests LicenseWaitCopy directly; this pins that the
        retry loop actually uses it rather than duplicating its own numbers."""
        source = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(
            encoding="utf-8")
        validate = source.split("public async Task<LicenseResult> ValidateAsync")[1].split(
            "\n    /// <summary>Silent re-check")[0]

        assert "LicenseWaitCopy.TotalAttempts" in validate
        assert "LicenseWaitCopy.TimeoutForAttempt" in validate
        assert "LicenseWaitCopy.RetryDelaysSeconds" in validate
        assert "LicenseWaitCopy.MessageFor" in validate


class TestActivateButtonStaysDisabledWhileBusy:
    """
    AsyncRelayCommand.CanExecute returns false while its task is in flight, so
    binding the button to it is what keeps it disabled during the (now much
    longer, retrying) activation wait. If a future change swapped
    ActivateCommand for a plain RelayCommand, or the button stopped binding to
    it, the disabled-while-busy guarantee would silently disappear.
    """

    def test_activate_command_is_the_reentrancy_safe_async_command(self):
        vm = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(
            encoding="utf-8")
        assert "AsyncRelayCommand ActivateCommand" in vm, (
            "ActivateCommand must stay an AsyncRelayCommand, whose CanExecute "
            "is false for the whole duration of ActivateAsync"
        )

    def test_async_relay_command_disables_itself_while_running(self):
        mvvm = (Path(DESKTOP_DIR) / "Infrastructure" / "Mvvm.cs").read_text(
            encoding="utf-8")
        can_execute = mvvm.split("public bool CanExecute(object? parameter) => !_running")
        assert len(can_execute) == 2, (
            "AsyncRelayCommand.CanExecute must gate on !_running so a "
            "long-running Activate click can't be double-fired"
        )

    def test_activate_button_binds_to_the_async_command(self):
        xaml = (Path(DESKTOP_DIR) / "Views" / "SettingsView.xaml").read_text(
            encoding="utf-8")
        button = xaml.split('AutomationId="ActivateProButton"')[0][-400:]
        assert 'Command="{Binding ActivateCommand}"' in button

    def test_busy_state_is_visible_on_the_licence_card(self):
        xaml = (Path(DESKTOP_DIR) / "Views" / "SettingsView.xaml").read_text(
            encoding="utf-8")
        assert 'AutomationId="LicenseBusyText"' in xaml
        assert 'Visibility="{Binding IsBusy, Converter={StaticResource BoolVis}}"' in xaml


# ============ an email address is not proof of identity (#21)

class TestEmailIsNotAuthentication:
    """
    /create-portal-session and /devices accepted an email address in place of
    the licence key, and /validate echoed the key back to an email-only caller:
    anyone who knew a customer's address could cancel their subscription, list
    their PCs and release their seats, or obtain their key.
    """

    @staticmethod
    def route(name: str) -> str:
        source = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        return source.split(f"app.post('/{name}'")[1].split("\napp.")[0]

    def test_the_portal_and_devices_ignore_email(self):
        for name in ("create-portal-session", "devices"):
            body = self.route(name)
            assert "req.body?.email" not in body, f"/{name} still reads an email address"
            assert "findByEmail" not in body, f"/{name} still looks licences up by email"
            assert "missing_license_key" in body, f"/{name} must refuse a request without a key"

    def test_validate_redacts_the_key_unless_it_was_presented(self):
        body = self.route("validate")
        assert "key !== row.license_key" in body and "delete view.licenseKey" in body

    def test_the_customer_endpoints_are_rate_limited(self):
        source = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        for name in ("validate", "devices", "create-portal-session", "resend-license"):
            assert f"'/{name}', limiter.middleware('{name}')" in source, f"/{name} is not rate limited"

    def test_the_app_no_longer_opens_a_billing_portal(self):
        """There is no subscription to manage since the one-time purchase (#29)."""
        source = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(encoding="utf-8")
        view = (Path(DESKTOP_DIR) / "Views" / "SettingsView.xaml").read_text(encoding="utf-8")
        assert "create-portal-session" not in source
        assert "Manage subscription" not in view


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

    def test_the_server_stamps_keys_onto_stripe_for_recovery(self):
        source = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        assert "metadata: { ...(subscription.metadata || {}), license_key" in source, (
            "the licence key must be written onto the Stripe subscription, or it "
            "cannot be recovered after data loss"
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

    def test_the_store_script_creates_a_one_time_price(self):
        script = self.read("tools", "setup_stripe_store.js")
        create = script.split("async function ensurePrice")[1].split("\n}")[0]
        assert "recurring: { interval" not in create
        assert "!p.recurring" in create, "a monthly price must never be reused as the purchase price"
        assert "'charge.refunded'" in script, "refunds must reach the webhook"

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

    def test_the_trial_starts_on_first_launch_and_is_saved(self):
        main = self.read("DesktopApp", "ViewModels", "MainViewModel.cs")
        app = self.read("DesktopApp", "App.xaml.cs")
        assert "Settings.EnsureTrialStarted(recordedTrialStart)" in main
        assert app.index("new MainViewModel(") < app.index("ViewModel.SaveSettings();"), \
            "the trial start must be persisted straight away"

    def test_a_locked_app_cannot_start_a_sprint_or_keep_blocking_at_night(self):
        today = self.read("DesktopApp", "ViewModels", "TodayViewModel.cs")
        start = today.split("private void StartSprint()")[1].split("\n    }")[0]
        assert "_main.IsLocked" in start
        sleep = self.read("DesktopApp", "ViewModels", "SleepBlockingViewModel.cs")
        tier = sleep.split("public void OnTierChanged()")[1].split("\n    }")[0]
        assert "IsLocked" in tier and "IsSleepBlockEnabled = false" in tier

    def test_the_trial_ending_mid_sprint_does_not_drop_the_shield(self):
        main = self.read("DesktopApp", "ViewModels", "MainViewModel.cs")
        refresh = main.split("public void RefreshAccess()")[1].split("\n    }")[0]
        # F20 extended this to also hold off while the sprint's summary card
        # is still on screen — see TestTrialNeverNagsDuringASprint below.
        # F5 widened the guard again: IsFocusInProgress is a running sprint plus
        # the break that follows one.
        assert "if (IsFocusInProgress || Today.JournalPromptVisible) return;" in refresh

    def test_the_expire_trial_flag_only_takes_access_away(self):
        app = self.read("DesktopApp", "App.xaml.cs")
        block = app.split('"--expire-trial"')[1].split("\n        }")[0]
        assert "IsPro" not in block, "a command-line flag must never grant a licence"

    def test_the_expire_trial_in_flag_cannot_grant_or_extend_a_trial(self):
        # --expire-trial-in=<seconds> (added for F20's tier 3 coverage) must
        # hold the same invariant as --expire-trial: it may only pull the
        # trial's start earlier, never move it later. An unbounded seconds
        # value (e.g. --expire-trial-in=99999999) would otherwise compute a
        # start in the future and hand out a fresh trial.
        app = self.read("DesktopApp", "App.xaml.cs")
        block = app.split("var expireInArg = args.FirstOrDefault(")[1].split(
            "// The first-run welcome")[0]
        assert "IsPro" not in block, "a command-line flag must never grant a licence"
        assert "candidateStart < currentTrialStart" in block, \
            "the new start must only be applied when it is earlier than the current one"
        assert "ViewModel.Settings.TrialStartedUtc is { } currentTrialStart" in block, \
            "with no trial started yet, the flag must be ignored rather than starting one"

    @pytest.mark.parametrize("current_start_days_ago,seconds,expect_applied", [
        (0, 5, True),           # a few seconds into a fresh trial: pulls it in, as intended
        (0, 604_800, False),    # exactly TrialDays worth of seconds: start would equal "now", not earlier
        (0, 99_999_999, False), # a huge value: start would land far in the future — the reported bug
        (3, 500_000, False),    # already 3 days into the trial; this value would push the start later
        (6, 10, True),          # deep into the trial: still allowed to pull it in further
    ])
    def test_expire_trial_in_never_moves_the_start_later(self, current_start_days_ago, seconds, expect_applied):
        """Mirror of the fixed App.xaml.cs block: candidateStart is only ever applied when earlier."""
        trial_days = 7
        now = datetime.now(timezone.utc)
        current_start = now - timedelta(days=current_start_days_ago)
        candidate_start = now - timedelta(days=trial_days) + timedelta(seconds=seconds)
        applied = candidate_start < current_start
        assert applied is expect_applied
        if applied:
            assert candidate_start < current_start, "a bug here would let the trial restart or extend"

    def test_the_site_no_longer_sells_a_subscription(self):
        for name in ("index.html", "success.html", "checkout.js", "legal.html"):
            text = (Path(WEBSITE_DIR) / name).read_text(encoding="utf-8").lower()
            for phrase in ("/mo", "per month", "billed monthly", "renews automatically",
                           "get pro", "free forever", "subscription is active"):
                assert phrase not in text, f"{name} still says {phrase!r}"


# ==================== a trial that never nags (F20, #9) =====================

class TestTrialNeverNagsDuringASprint:
    """
    The trial is reduced to exactly three surfaces (checklist F20): the
    sidebar tier badge, one "1 day left" notice on the last day, and the lock
    screen after the trial ends. None of the three may reach a running sprint,
    or the sprint's summary card, source-level — not just "the panel doesn't
    happen to render on top".
    """

    @staticmethod
    def read(*parts) -> str:
        return (Path(DESKTOP_DIR).joinpath(*parts)).read_text(encoding="utf-8")

    def test_every_notification_is_gated_on_sprint_state(self):
        # Belt-and-braces with TestNotificationsStayQuiet above: Notify() is
        # the single chokepoint every NotificationKind (including TrialEnding)
        # goes through, and it always passes the live sprint state in.
        main = self.read("ViewModels", "MainViewModel.cs")
        notify = main.split("public bool Notify(")[1].split("\n    }")[0]
        assert "NotificationPolicy.ShouldShow(kind, Settings, IsFocusInProgress)" in notify

        notifications = self.read("Models", "Notifications.cs")
        interrupts = notifications.split("public static bool InterruptsFocus(")[1].split(";")[0]
        assert "NotificationKind.TrialEnding" in interrupts, \
            "TrialEnding must be one of the kinds NotificationPolicy blocks during a sprint"

    def test_trial_ending_is_the_only_trial_notification_kind(self):
        # F20: "the only trial messages are the badge, one day-6 notice, and
        # the lock screen." If a second trial-related NotificationKind is ever
        # added, it must also be wired into InterruptsFocus — this test forces
        # that decision to be made, not skipped.
        notifications = self.read("Models", "Notifications.cs")
        kinds_block = notifications.split("public enum NotificationKind")[1].split("}")[0]
        # Exactly one enum member name contains "Trial".
        member_lines = [line.strip().rstrip(",") for line in kinds_block.splitlines()
                         if line.strip() and not line.strip().startswith("//")
                         and not line.strip().startswith("/*") and not line.strip().startswith("*")
                         and not line.strip().startswith("<")]
        trial_members = [m for m in member_lines if "Trial" in m]
        assert trial_members == ["TrialEnding"], trial_members

    def test_the_lock_screen_never_flips_on_mid_sprint(self):
        # RefreshAccess is the only place IsLocked can change after launch
        # (OnTierChanged only runs from inside it, from --expire-trial at
        # startup, or after a purchase/deactivation). The sprint guard has to
        # live at its top, before anything about access is read.
        main = self.read("ViewModels", "MainViewModel.cs")
        refresh = main.split("public void RefreshAccess()")[1].split("\n    }")[0]
        code_lines = [line.strip() for line in refresh.splitlines()
                      if line.strip() and not line.strip().startswith("//") and line.strip() != "{"]
        # IsFocusInProgress covers a running sprint and the break after one (F5).
        assert code_lines[0].startswith("if (IsFocusInProgress"), \
            "the sprint guard must be the first statement RefreshAccess runs"

    def test_the_lock_also_waits_out_the_summary_card(self):
        # A trial can end between the last tick of a sprint and the moment its
        # summary card is dismissed. The lock must wait for that dismissal too
        # (checklist F20's worked example), not just for IsSprintRunning to
        # flip false the instant the timer hits zero.
        main = self.read("ViewModels", "MainViewModel.cs")
        refresh = main.split("public void RefreshAccess()")[1].split("\n    }")[0]
        assert "Today.JournalPromptVisible" in refresh, \
            "RefreshAccess must also skip while the sprint summary/journal card is on screen"

        today = self.read("ViewModels", "TodayViewModel.cs")
        save_journal = today.split("private void SaveJournal()")[1].split("\n    }")[0]
        assert "_main.RefreshAccess()" in save_journal, \
            "dismissing the summary must re-check access immediately, not on the next minute's tick"

    def test_the_tier_badge_dot_follows_the_design_system(self):
        # DESIGN_SYSTEM.md §7 "Tier badge": primary while trialling, ok once
        # bought, warn once the trial has ended.
        main = self.read("ViewModels", "MainViewModel.cs")
        dot = main.split("public string TierBadgeDotKey =>")[1].split(";")[0]
        assert '"Green"' in dot and '"Primary"' in dot and '"Amber"' in dot
        assert dot.index("IsPro") < dot.index('"Green"')

    def test_no_gate_toast_fires_until_the_trial_has_actually_ended(self):
        # The per-feature "your trial has ended" toasts (Today, Blocked Apps,
        # Sleep Blocking, hard kill) are defence-in-depth behind the lock
        # screen (CLAUDE.md "Covered controls"), never a standalone nag — each
        # one is conditioned on _main.IsLocked, which is already false for the
        # whole trial and for the running sprint/summary window above.
        for file, guard in [
            ("ViewModels/TodayViewModel.cs", "if (_main.IsLocked)"),
            ("ViewModels/BlockedAppsViewModel.cs", "_main.IsLocked"),
            ("ViewModels/SleepBlockingViewModel.cs", "_main.IsLocked"),
            ("ViewModels/SettingsViewModel.cs", "_main.IsLocked"),
        ]:
            source = self.read(*file.split("/"))
            assert guard in source, f"{file} must gate its trial-ended toast on IsLocked"


# ===================== Roadmap 5.7 — see and manage your devices (UI)

class TestDevicesListIsFetchedOnDemandOnly:
    """
    The device list must be fetched only when the card is expanded (the
    first time) or Refresh is pressed — never on a timer, never in the
    background. A regression here (e.g. a DispatcherTimer wired to
    LoadDevicesAsync, or a fetch in the constructor) would hit the licence
    server on every Settings open and on every tick, for no reason.
    """

    SETTINGS_VM = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(
        encoding="utf-8")

    def test_no_timer_touches_the_device_loader(self):
        assert "DispatcherTimer" not in self.SETTINGS_VM, (
            "devices must never be polled; fetch only on expand or Refresh"
        )

    def test_the_constructor_does_not_call_the_loader_directly(self):
        """
        LoadDevicesAsync legitimately appears in the constructor as a command
        lambda (`() => LoadDevicesAsync(...)`, wired to RefreshDevicesCommand)
        — that's fine, it only runs when the button is clicked. What must not
        appear is an *immediate* call, i.e. `await LoadDevicesAsync` or
        `ListDevicesAsync` reached directly rather than through a command.
        """
        ctor = self.SETTINGS_VM.split("public SettingsViewModel(")[1].split(
            "\n    public AsyncRelayCommand ActivateCommand")[0]
        assert "await LoadDevicesAsync" not in ctor
        assert "await ListDevicesAsync" not in ctor
        assert "await _license.ListDevicesAsync" not in ctor

    def test_toggle_only_fetches_the_first_time_it_expands(self):
        toggle = self.SETTINGS_VM.split("private async Task ToggleDevicesAsync")[1].split(
            "\n    private async Task LoadDevicesAsync")[0]
        assert "_devicesLoadedOnce" in toggle, (
            "collapsing and re-expanding must not re-fetch; only the first "
            "expand (or an explicit Refresh) should hit the server"
        )

    def test_refresh_always_forces_a_fetch(self):
        assert "RefreshDevicesCommand = new AsyncRelayCommand(() => LoadDevicesAsync(force: true))" \
               in self.SETTINGS_VM


class TestDeviceReleaseNeedsConfirmation:
    """
    Release is a quiet button (DESIGN_SYSTEM.md §7), but it still removes a
    device's seat, so a single click must not do it. There has to be an
    explicit confirm/cancel step between the two, and the confirm control
    must be visually distinct (BtnDanger) from the initial Release click.
    """

    SETTINGS_VIEW = (Path(DESKTOP_DIR) / "Views" / "SettingsView.xaml").read_text(
        encoding="utf-8")
    SETTINGS_VM = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(
        encoding="utf-8")

    def test_release_does_not_call_the_server_directly(self):
        """Clicking Release only requests confirmation; it must not itself
        call ReleaseDeviceAsync."""
        vm = self.SETTINGS_VM
        request = vm.split("RequestReleaseCommand = new RelayCommand(")[1].split(");")[0]
        assert "ReleaseDeviceAsync" not in request
        assert "IsConfirmingRelease = true" in request

    def test_a_second_explicit_step_is_required_to_actually_release(self):
        vm = self.SETTINGS_VM
        confirm = vm.split("ConfirmReleaseCommand = new AsyncRelayCommand(")[1].split(");")[0]
        assert "ReleaseDeviceAsync" in confirm

    def test_cancel_is_available_and_does_not_release(self):
        vm = self.SETTINGS_VM
        cancel = vm.split("CancelReleaseCommand = new RelayCommand(")[1].split(");")[0]
        assert "ReleaseDeviceAsync" not in cancel
        assert "IsConfirmingRelease = false" in cancel

    def test_the_confirm_button_uses_the_destructive_style(self):
        xaml = self.SETTINGS_VIEW
        confirm_button = xaml.split('Command="{Binding DataContext.ConfirmReleaseCommand')[0][-400:]
        assert 'Style="{StaticResource BtnDanger}"' in confirm_button

    def test_the_initial_release_button_uses_the_quiet_style(self):
        xaml = self.SETTINGS_VIEW
        release_button = xaml.split('Command="{Binding DataContext.RequestReleaseCommand')[0][-400:]
        assert 'Style="{StaticResource BtnQuiet}"' in release_button

    def test_a_device_can_never_release_its_own_seat_from_this_list(self):
        """CanRelease is false for the current device — that's Deactivate,
        not a row in this list."""
        vm = (Path(DESKTOP_DIR) / "ViewModels" / "DeviceRowViewModel.cs").read_text(
            encoding="utf-8")
        assert "CanRelease => !IsCurrent" in vm


class TestDeviceCapShowsTheListInline:
    """
    Hitting the 3-device cap during Activate must not be a dead end — the
    app shows the message right there and loads the list so the customer can
    release a seat without hunting for a separate control (Roadmap 5.7).
    """

    SETTINGS_VM = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(
        encoding="utf-8")

    def test_activate_recognises_the_cap_reason(self):
        activate = self.SETTINGS_VM.split("private async Task ActivateAsync")[1].split(
            "\n    private async Task DeactivateAsync")[0]
        assert 'result.Status == "device_limit_reached"' in activate

    def test_the_cap_message_names_the_limit_and_the_fix(self):
        activate = self.SETTINGS_VM.split("private async Task ActivateAsync")[1].split(
            "\n    private async Task DeactivateAsync")[0]
        cap_branch = activate.split('result.Status == "device_limit_reached"')[1].split(
            "\n            else\n")[0]
        assert "devices" in cap_branch
        assert "Release one to activate here" in cap_branch

    def test_hitting_the_cap_loads_and_expands_the_device_list(self):
        activate = self.SETTINGS_VM.split("private async Task ActivateAsync")[1].split(
            "\n    private async Task DeactivateAsync")[0]
        cap_branch = activate.split('result.Status == "device_limit_reached"')[1].split(
            "\n            else\n")[0]
        assert "LoadDevicesAsync" in cap_branch
        assert "IsDevicesExpanded = true" in cap_branch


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

    def test_the_route_applies_it_before_sending_and_answers_generically(self):
        source = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        route = source.split("app.post('/resend-license'")[1].split("\n});")[0]
        assert route.index("resendCooldown.tryAcquire") < route.index("deliverLicenseEmail")
        assert route.rstrip().endswith("return res.json(generic);"), \
            "a cooled-down address must get the same answer, or the route becomes an oracle"


class TestLostKeyFormTellsTheTruth:
    """
    Overhaul item 11b. /resend-license answers 503 when the server has no mail
    provider and 429 when it is rate limited. Both used to fall into the branch
    of the Lost-your-key form that says the key is on its way. Only a success
    may say that. Runs the real function from checkout.js in node.
    """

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

    def test_the_form_uses_that_function_and_keeps_the_typed_address_on_failure(self):
        js = (Path(WEBSITE_DIR) / "checkout.js").read_text(encoding="utf-8")
        handler = js.split("getElementById('lost-key-form')")[1].split("\n    var nav")[0]
        assert "lostKeyOutcome(res.status, payload)" in handler
        assert "on its way" not in handler, \
            "the form must not promise an email outside lostKeyOutcome's success branch"
        assert "if (outcome.sent && emailInput) emailInput.value = ''" in handler, \
            "the address is cleared only when the request was accepted"

    def test_the_failure_messages_keep_to_the_tone_rules(self):
        messages = [o["message"] for o in self._outcomes([[503, None], [429, None], [500, None]])]
        for message in messages:
            assert "!" not in message
            assert "licence" not in message.lower(), "customer text spells it license"


# ============ Overhaul item 10b — Deactivate tells the truth

class TestDeactivateTellsTheTruth:
    """
    Deactivate made one un-retried call to a server that sleeps and takes about
    50 seconds to wake. When that call failed the key was wiped anyway and the
    toast said "Its seat is free for another device": the seat was lost and
    could not be given back from that PC. Now the release waits the server out,
    and a release that still fails keeps the licence and says so.
    """

    SERVICE = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(encoding="utf-8")
    VM = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(encoding="utf-8")
    COPY = (Path(DESKTOP_DIR) / "Services" / "LicenseWaitCopy.cs").read_text(encoding="utf-8")

    def deactivate_vm(self) -> str:
        return self.VM.split("private async Task DeactivateAsync")[1].split(
            "\n    private string _deviceText")[0]

    def test_the_release_uses_the_activation_retry_ladder(self):
        own_seat = self.SERVICE.split("private async Task<SeatRelease> ReleaseOwnSeatAsync")[1].split(
            "\n    }")[0]
        assert "PostWithRetryAsync(" in own_seat, "the release must not be a single un-retried call"

        retry = self.SERVICE.split("private async Task<HttpResponseMessage?> PostWithRetryAsync")[1].split(
            "\n    }")[0]
        for part in ("LicenseWaitCopy.TotalAttempts", "LicenseWaitCopy.TimeoutForAttempt",
                     "LicenseWaitCopy.RetryDelaysSeconds", "LicenseWaitCopy.MessageFor",
                     "ReportWakingUpLaterAsync"):
            assert part in retry, f"the release ladder no longer uses {part}"

    def test_only_a_server_answer_counts_as_released(self):
        own_seat = self.SERVICE.split("private async Task<SeatRelease> ReleaseOwnSeatAsync")[1].split(
            "\n    }")[0]
        assert "if (response is null) return SeatRelease.Failed;" in own_seat
        assert "if (response.IsSuccessStatusCode) return SeatRelease.Released;" in own_seat
        assert own_seat.rstrip().endswith("return SeatRelease.Failed;"), \
            "an answer that is neither success nor 'no such license' must not count as released"

    def test_a_failed_release_keeps_the_licence_when_asked_to(self):
        body = self.SERVICE.split("public async Task<DeactivateResult> DeactivateAsync")[1].split(
            "\n    }")[0]
        keep = body.index("seat == SeatRelease.Failed && keepLicenseIfSeatNotReleased")
        wipe = body.index('s.LicenseKey = ""')
        assert keep < wipe
        assert "return new DeactivateResult(Deactivated: false, SeatReleased: false);" in body[keep:wipe]

    def test_settings_asks_first_and_keeps_the_licence_on_failure(self):
        vm = self.deactivate_vm()
        ask = vm.index("ConfirmDeleteDialog.Ask(")
        call = vm.index("_license.DeactivateAsync(")
        assert ask < call, "Deactivate must ask before it does anything"
        assert "keepLicenseIfSeatNotReleased: true" in vm

        failed = vm.split("if (!result.Deactivated)")[1].split("return;")[0]
        assert "LicenseWaitCopy.SeatNotReleasedMessage" in failed
        assert "Toast(" not in failed and 'LicenseKeyInput = ""' not in failed

    def test_the_seat_is_called_free_only_after_the_server_confirmed(self):
        vm = self.deactivate_vm()
        assert vm.index("if (!result.Deactivated)") < vm.index("_main.Toast(LicenseWaitCopy.DeactivatedMessage)")
        assert "seat is free" not in self.VM.split("private async Task DeactivateAsync")[1].split(
            "\n    private string _deviceText")[0], "the claim lives in LicenseWaitCopy, said once"

    def test_progress_is_shown_while_the_seat_is_released(self):
        vm = self.deactivate_vm()
        assert "IsBusy = true;" in vm and "IsBusy = false;" in vm
        assert "LicenseStatusText = LicenseWaitCopy.MessageFor(0);" in vm
        assert "new Progress<string>" in vm

    def test_the_failure_copy_is_plain_and_true(self):
        message = self.COPY.split("public const string SeatNotReleasedMessage =")[1].split(";")[0]
        assert "was not released" in message and "still activated here" in message
        assert "Try again when you are online" in message
        assert "!" not in message


# ============ Overhaul item 10a — the device cap can be escaped from a new PC

class TestDeviceCapRescue:
    """
    A buyer on three devices who activated on a fourth was told "Release one to
    activate here", but the device list needed a stored key (saved only after a
    successful activation) and the panel was hidden unless already licensed, so
    there was nothing to release from. The key typed in the refused attempt now
    lists that licence's devices, releases one and finishes the activation.
    """

    SERVICE = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(encoding="utf-8")
    VM = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(encoding="utf-8")
    SETTINGS_XAML = (Path(DESKTOP_DIR) / "Views" / "SettingsView.xaml").read_text(encoding="utf-8")
    MAIN_XAML = (Path(DESKTOP_DIR) / "MainWindow.xaml").read_text(encoding="utf-8")

    def cap_branch(self) -> str:
        activate = self.VM.split("private async Task ActivateAsync()")[1].split(
            "\n    private async Task DeactivateAsync")[0]
        return activate.split('result.Status == "device_limit_reached"')[1].split(
            "\n            else\n")[0]

    def lock_panel(self) -> str:
        return self.MAIN_XAML.split('AutomationId="TrialEndedPanel"')[1].split(
            "first run (F18)")[0]

    def test_listing_and_releasing_accept_the_typed_key(self):
        listing = self.SERVICE.split("public async Task<DeviceListResult> ListDevicesAsync(")[1].split(
            "\n    }")[0]
        assert "string? licenseKey = null" in listing
        assert "string.IsNullOrWhiteSpace(licenseKey) ? settings.LicenseKey : licenseKey.Trim()" in listing

        release = self.SERVICE.split("public async Task<bool> ReleaseDeviceAsync(")[1].split("\n    }")[0]
        assert "string? licenseKey = null" in release
        payload = release.split("PostAsJsonAsync(url, new")[1].split("}")[0]
        assert "releaseToken = deviceToken" in payload
        assert "deviceId" not in payload, \
            "the server releases by device id when one is sent, which would not be the chosen row"

    def test_the_refused_key_is_kept_in_memory_and_never_saved(self):
        branch = self.cap_branch()
        assert "_rescueKey = typedKey;" in branch and "IsDeviceRescue = true;" in branch
        assert "Settings.LicenseKey =" not in self.VM, "the view model must not write the key to settings"
        assert "_rescueKey" not in self.SERVICE

    def test_the_list_and_the_release_use_the_kept_key(self):
        load = self.VM.split("private async Task LoadDevicesAsync")[1].split("\n    }")[0]
        assert "ListDevicesAsync(_main.Settings, rescue ? _rescueKey : null)" in load
        release = self.VM.split("private async Task ReleaseDeviceAsync")[1].split("\n    }")[0]
        assert "ReleaseDeviceAsync(_main.Settings, device.DeviceToken, rescueKey)" in release

    def test_releasing_a_device_finishes_the_activation_without_retyping(self):
        release = self.VM.split("private async Task ReleaseDeviceAsync")[1].split("\n    }")[0]
        rescued = release.split("if (ok && rescueKey is not null)")[1].split("else if (ok)")[0]
        assert "LicenseKeyInput = rescueKey;" in rescued and "await ActivateAsync();" in rescued

    def test_an_email_alone_is_asked_for_the_key_instead_of_shown_devices(self):
        branch = self.cap_branch()
        no_key = branch.split("if (typedKey.Length == 0)")[1].split("else")[0]
        assert "Enter its license key" in no_key
        assert "LoadDevicesAsync" not in no_key and "IsDeviceRescue = true" not in no_key

    def test_the_rescue_ends_on_success_and_when_the_key_field_changes(self):
        activate = self.VM.split("private async Task ActivateAsync()")[1].split(
            "\n    private async Task DeactivateAsync")[0]
        success = activate.split("if (result.IsPro)")[1].split("else if")[0]
        assert "EndDeviceRescue();" in success

        setter = self.VM.split("public string LicenseKeyInput")[1].split("\n    }")[0]
        assert "EndDeviceRescue();" in setter

        end = self.VM.split("private void EndDeviceRescue()")[1].split("\n    }")[0]
        assert '_rescueKey = "";' in end and "Devices.Clear();" in end

    def test_the_settings_card_shows_the_list_while_rescuing(self):
        assert "public bool ShowDevices => IsPro || IsDeviceRescue;" in self.VM
        panel = self.SETTINGS_XAML.split("your devices (Roadmap 5.7)")[1].split("<Border Height")[0]
        assert 'Visibility="{Binding ShowDevices, Converter={StaticResource BoolVis}}"' in panel

    def test_the_lock_screen_shows_the_list_and_can_release(self):
        panel = self.lock_panel()
        for needle in ('Visibility="{Binding IsDeviceRescue, Converter={StaticResource BoolVis}}"',
                       'ItemsSource="{Binding Devices}"',
                       "DataContext.RequestReleaseCommand",
                       "DataContext.ConfirmReleaseCommand",
                       "DataContext.CancelReleaseCommand",
                       "StringFormat=LockReleaseDevice_{0}",
                       "StringFormat=LockConfirmReleaseDevice_{0}"):
            assert needle in panel, f"the lock screen's device list lost {needle}"

    def test_last_seen_uses_the_pcs_own_time_format(self):
        row = (Path(DESKTOP_DIR) / "ViewModels" / "DeviceRowViewModel.cs").read_text(encoding="utf-8")
        assert "HH:mm" not in row, "a hard-coded 24-hour pattern ignores the PC's format"
        assert "TimeText.DateAndTime(utc.ToLocalTime())" in row, "the one helper every shown time goes through"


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

    def test_the_app_stores_the_seat_token_on_activation(self):
        assert '[JsonPropertyName("seatToken")]' in self.SERVICE
        activated = self.SERVICE.split("if (body.IsPro)")[1].split("return new LicenseResult")[0]
        assert 's.LicenseSeatToken = body.SeatToken ?? "";' in activated

    def test_without_a_key_the_release_is_by_device_id_and_seat_token(self):
        body = self.own_seat()
        by_token = body.split("device seat release\");")[1]
        payload = by_token.split("PostWithRetryAsync(url, new")[1].split("}")[0]
        assert "seatToken = settings.LicenseSeatToken" in payload
        assert "deviceId = ids.DeviceId" in payload
        assert "email" not in payload and "licenseKey" not in payload

    def test_an_install_from_before_seat_tokens_fetches_one_first(self):
        body = self.own_seat()
        assert 'await ValidateAsync("", settings.LicenseEmail, settings, progress)' in body
        assert "if (!check.Definitive) return SeatRelease.Failed;" in body, \
            "an unreachable server must not be read as 'no seat to release'"

    def test_email_activation_still_stores_no_key_it_was_not_given(self):
        activated = self.SERVICE.split("if (body.IsPro)")[1].split("return new LicenseResult")[0]
        assert 's.LicenseKey = body.LicenseKey ?? "";' in activated
        validate = self.SERVER.split("app.post('/validate'")[1].split("\napp.")[0]
        assert "if (key !== row.license_key) {\n    delete view.licenseKey;" in validate

    def test_deactivating_forgets_the_seat_token(self):
        body = self.SERVICE.split("public async Task<DeactivateResult> DeactivateAsync")[1].split(
            "\n    }")[0]
        assert 's.LicenseSeatToken = "";' in body

    def test_the_server_branch_needs_no_key_and_accepts_no_email(self):
        devices = self.SERVER.split("app.post('/devices'")[1].split("\napp.")[0]
        branch = devices.split("if (!key && action === 'release' && ownIds.length && presentedSeatToken)")[1].split(
            "if (!key) {")[0]
        assert "tokensMatch(seatToken(d.license_key, d.device_id), presentedSeatToken)" in branch
        assert "licenseKey" not in branch and "devices:" not in branch, \
            "the seat-token answer must carry no key and no device list"
        assert "req.body?.email" not in devices and "body.email" not in devices, \
            "/devices must not read an email address from the request"

    def test_the_seat_token_is_a_separate_secret_from_the_list_token(self):
        assert "`seattoken|${licenseKey}|${deviceId}`" in self.TOKENS
        assert "timingSafeEqual" in self.TOKENS

    def test_the_data_export_does_not_carry_the_seat_token(self):
        export = (Path(DESKTOP_DIR) / "Services" / "DataPrivacyService.cs").read_text(encoding="utf-8")
        assert "LicenseSeatToken" not in export


# ============ Overhaul item 10d — the trial-ended screen activates like Settings

class TestLockScreenActivation:
    """
    The trial-ended screen took a key only, showed a static "Checking…" for a
    wait that can last a minute, and a failure named the server's URL and said
    "check it's running". It now takes the key or the checkout email, shows the
    staged wait copy, and customers get a plain sentence.
    """

    SERVICE = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(encoding="utf-8")
    COPY = (Path(DESKTOP_DIR) / "Services" / "LicenseWaitCopy.cs").read_text(encoding="utf-8")
    VM = (Path(DESKTOP_DIR) / "ViewModels" / "SettingsViewModel.cs").read_text(encoding="utf-8")
    MAIN_XAML = (Path(DESKTOP_DIR) / "MainWindow.xaml").read_text(encoding="utf-8")

    def lock_panel(self) -> str:
        return self.MAIN_XAML.split('AutomationId="TrialEndedPanel"')[1].split(
            "first run (F18)")[0]

    def test_it_takes_a_key_or_the_checkout_email(self):
        panel = self.lock_panel()
        assert 'AutomationId="LockLicenseKeyInput"' in panel
        email = panel.split('AutomationId="LockLicenseEmailInput"')[0][-300:]
        assert "SettingsPage.LicenseEmailInput" in email
        activate = panel.split('AutomationId="LockActivateButton"')[0][-300:]
        assert 'Command="{Binding SettingsPage.ActivateCommand}"' in activate
        assert 'Style="{StaticResource BtnGhost}"' in activate, "Buy is the one Primary on this screen"

    def test_the_wait_shows_the_staged_copy_not_a_static_word(self):
        panel = self.lock_panel()
        assert 'Text="Checking…"' not in panel
        busy = panel.split('AutomationId="LockLicenseBusyText"')[0][-500:]
        assert 'Text="{Binding SettingsPage.LicenseStatusText}"' in busy
        assert 'Visibility="{Binding SettingsPage.IsBusy, Converter={StaticResource BoolVis}}"' in busy
        activate = self.VM.split("private async Task ActivateAsync()")[1].split(
            "\n    private async Task DeactivateAsync")[0]
        assert "LicenseStatusText = LicenseWaitCopy.MessageFor(0);" in activate
        assert "if (!answered) LicenseStatusText = message;" in activate

    def test_customers_are_not_shown_the_server_address_or_an_exception(self):
        validate = self.SERVICE.split("public async Task<LicenseResult> ValidateAsync")[1].split(
            "\n    /// <summary>Silent re-check")[0]
        for line in validate.splitlines():
            if "LicenseResult.Failure(" in line or line.strip().startswith('"') or line.strip().startswith('$"'):
                assert "LicenseServerUrl" not in line.split("FailureMessage(")[0], line
        assert "check it's running" not in self.SERVICE
        assert '$"Validation failed' not in self.SERVICE
        assert validate.count("LicenseWaitCopy.FailureMessage(") >= 5, \
            "every transport failure goes through the one function that hides developer detail"

    def test_developer_detail_needs_the_dev_flag(self):
        helper = self.COPY.split("public static string FailureMessage(")[1].split(";")[0]
        assert "devMode &&" in helper and ": customerMessage" in helper
        assert "private static bool DevMode => (System.Windows.Application.Current as App)?.DevMode == true;" \
            in self.SERVICE

    def test_the_customer_sentences_are_plain_and_calm(self):
        for name in ("UnreachableMessage", "NoVerdictMessage"):
            text = self.COPY.split(f"public const string {name} =")[1].split(";")[0]
            assert "!" not in text and "http" not in text.lower() and "running" not in text
            assert "ry again" in text
        unreachable = self.COPY.split("public const string UnreachableMessage =")[1].split(";")[0]
        assert "Your license is not affected" in unreachable

    def test_an_answer_that_is_not_a_verdict_cannot_reject_or_revoke(self):
        """A 429 or a proxy error page parsed as 'not Pro' would read as a
        rejected key, and at startup would take a paid license away."""
        validate = self.SERVICE.split("public async Task<LicenseResult> ValidateAsync")[1].split(
            "\n    /// <summary>Silent re-check")[0]
        guard = validate.index("if (!response.IsSuccessStatusCode)")
        assert guard < validate.index("ReadFromJsonAsync<ValidateResponse>()")
        assert "LicenseResult.Failure(" in validate[guard:guard + 400]

    def test_nothing_typed_is_not_blamed_on_the_server(self):
        activate = self.VM.split("private async Task ActivateAsync()")[1].split(
            "\n    private async Task DeactivateAsync")[0]
        empty = activate.split("string.IsNullOrWhiteSpace(keyInput) && string.IsNullOrWhiteSpace(emailInput)")[1]
        assert empty.index("Enter your license key, or the email you paid with.") < empty.index("IsBusy = true;")


# ============ Overhaul item 10e — renaming the PC no longer takes another seat

class TestRenamingThePcKeepsItsSeat:
    """
    The device id hashed the PC's name and the Windows user name, so renaming
    either made the same PC a new device and used another seat. The stable id
    hashes the MachineGuid and the account SID; the old id is sent alongside
    until the server confirms it moved the seat. (The rule itself is run in
    tier 1, and the server's half in tier 7.)
    """

    IDENTITY = (Path(DESKTOP_DIR) / "Services" / "DeviceIdentity.cs").read_text(encoding="utf-8")
    SERVICE = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(encoding="utf-8")

    def test_the_stable_id_leaves_out_both_names(self):
        stable = self.IDENTITY.split("private static string? ComputeStable()")[1].split("\n    }")[0]
        assert "MachineName" not in stable and "UserName" not in stable
        assert "WindowsIdentity.GetCurrent()" in stable and "MachineGuid()" in stable
        assert "Hash(new[] { StableSalt, guid, sid })" in stable

    def test_the_old_id_is_computed_exactly_as_before(self):
        """Any change here orphans every seat already held."""
        legacy = self.IDENTITY.split("private static string ComputeLegacy()")[1].split("\n    }")[0]
        assert "var parts = new List<string> { Salt };" in legacy
        assert legacy.index("parts.Add(guid)") < legacy.index("parts.Add(Environment.MachineName);") \
            < legacy.index("parts.Add(Environment.UserName);")
        assert 'private const string Salt = "FlowShield.device.v1";' in self.IDENTITY
        assert 'string.Join("|", parts)' in self.IDENTITY

    def test_no_admin_rights_are_needed(self):
        assert "writable: false" in self.IDENTITY
        assert "Registry.LocalMachine.OpenSubKey(" in self.IDENTITY
        assert "CreateSubKey" not in self.IDENTITY and "SetValue" not in self.IDENTITY

    def test_every_request_takes_its_ids_from_the_rule(self):
        assert "DeviceIdentity.Id" not in self.SERVICE and "DeviceIdentity.LegacyId" not in self.SERVICE \
            and "DeviceIdentity.StableId" not in self.SERVICE
        assert self.SERVICE.count("DeviceIdentity.For(settings)") == 4, \
            "validate, the device list, and both ways of releasing this PC's seat"
        assert self.SERVICE.count("nextDeviceId = ids.NextDeviceId") == 4

    def test_the_new_id_is_used_alone_only_on_the_servers_word(self):
        activated = self.SERVICE.split("if (body.IsPro)")[1].split("return new LicenseResult")[0]
        assert "DeviceIdRules.AdoptedAfter(ids, body.DeviceIdAdopted == true)" in activated
        assert self.SERVICE.count("LicenseDeviceId =") == 1

    def test_releasing_another_device_still_sends_no_id_of_this_pc(self):
        release = self.SERVICE.split("public async Task<bool> ReleaseDeviceAsync(")[1].split("\n    }")[0]
        payload = release.split("PostAsJsonAsync(url, new")[1].split("}")[0]
        assert "deviceId" not in payload and "nextDeviceId" not in payload


# ============ Review of overhaul item 10 — fixes found reading the licence work

class TestASeatTokenReleasesOnlyItsOwnSeat:
    """
    The seat-token branch of /devices removed every device id the request
    named (deviceId and nextDeviceId) from the token's licence. A token issued
    for one device, sent with another device's id beside it, so released a
    seat it was never issued for. Only the rows whose own token matched go.
    test_tier7_devices.py proves it against a running server.
    """

    SERVER = (Path(DESKTOP_DIR).parent / "Server" / "server.js").read_text(encoding="utf-8")

    def branch(self) -> str:
        devices = self.SERVER.split("app.post('/devices'")[1].split("\napp.")[0]
        return devices.split(
            "if (!key && action === 'release' && ownIds.length && presentedSeatToken)")[1].split(
            "if (!key) {")[0]

    def test_only_rows_whose_token_matched_are_removed(self):
        branch = self.branch()
        assert "for (const seat of mine) {" in branch
        assert "db.removeDevice(seat.license_key, seat.device_id);" in branch
        assert branch.count("db.removeDevice(") == 1

    def test_no_id_is_removed_just_because_the_request_named_it(self):
        branch = self.branch()
        assert "for (const id of ownIds)" not in branch
        removal = branch.split("db.removeDevice(")[1].split(")")[0]
        assert "ownIds" not in removal and "deviceId" not in removal.replace("seat.device_id", "")


class TestOnlyAKeyTheServerConfirmedIsStored:
    """
    A key typed beside the checkout email, with one character wrong, still
    activated: the server found the purchase by the email and left the key out
    of its answer. The app stored the typed key anyway. Deactivate then asked
    the server to release a seat on a license it had never heard of, got 404,
    read that as "nothing to release" and said the seat was free while it was
    still held. Your devices could not be listed either.
    """

    SERVICE = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(encoding="utf-8")
    SERVER = (Path(DESKTOP_DIR).parent / "Server" / "server.js").read_text(encoding="utf-8")

    def activated(self) -> str:
        return self.SERVICE.split("if (body.IsPro)")[1].split("return new LicenseResult")[0]

    def test_the_typed_key_is_never_stored_on_its_own_say_so(self):
        activated = self.activated()
        assert 's.LicenseKey = body.LicenseKey ?? "";' in activated
        assert "?? key" not in activated and "s.LicenseKey = key" not in activated

    def test_the_server_leaves_the_key_out_unless_the_caller_presented_it(self):
        """What the rule above relies on: a matching key comes back, any other does not."""
        validate = self.SERVER.split("app.post('/validate'")[1].split("\napp.")[0]
        assert "if (key !== row.license_key) {\n    delete view.licenseKey;" in validate
        assert "licenseKey: row.license_key," in self.SERVER.split("function publicView(")[1].split("\n}")[0]

    def test_a_pc_without_a_stored_key_releases_by_seat_token(self):
        """So the PC above can still give its seat back."""
        own = self.SERVICE.split("private async Task<SeatRelease> ReleaseOwnSeatAsync")[1].split("\n    }")[0]
        assert own.index("if (!string.IsNullOrWhiteSpace(settings.LicenseKey))") \
            < own.index("seatToken = settings.LicenseSeatToken")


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
    id: 'cs_1', status: 'complete',
    payment_status: unpaid ? 'unpaid' : free ? 'no_payment_required' : 'paid',
    client_reference_id: link ? null : KEY, metadata: {},
    customer: guest ? null : 'cus_1', customer_details: { email: EMAIL },
    payment_intent: free ? null : 'pi_1', subscription: null,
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

    def test_the_store_script_subscribes_the_webhook_to_the_events(self):
        script = (Path(SERVER_DIR).parent / "tools" / "setup_stripe_store.js").read_text(encoding="utf-8")
        events = script.split("const WEBHOOK_EVENTS = [")[1].split("];")[0]
        for name in ("completed", "async_payment_succeeded", "async_payment_failed"):
            assert f"'checkout.session.{name}'" in events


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

    def test_an_old_monthly_licence_follows_its_subscription(self, tmp_path):
        out = _fake_stripe(tmp_path, """
            const sub = t.world.subscriptions.sub_1 = {
              id: 'sub_1', customer: 'cus_1', status: 'active',
              current_period_end: 2000000000, metadata: { license_key: KEY },
            };
            t.world.customers.cus_1 = { id: 'cus_1', email: EMAIL, metadata: {} };
            const recovered = await t.post('/validate', { licenseKey: KEY });
            sub.status = 'past_due';
            sub.current_period_end = 2100000000;
            await t.webhook('customer.subscription.updated', sub);
            const updated = t.db.findByKey(KEY);
            sub.status = 'active';
            const checked = await t.post('/validate', { licenseKey: KEY });
            return { recovered, updated, checked };
        """)
        assert out["recovered"]["isPro"] is True, out
        assert out["updated"]["status"] == "past_due", out
        assert out["updated"]["current_period_end"] == 2100000000, out
        assert out["updated"]["stripe_customer_id"] == "cus_1", out
        assert out["checked"]["isPro"] is True, out
