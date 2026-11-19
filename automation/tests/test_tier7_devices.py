"""
Tier 7 — the per-licence device limit.

Two failure modes matter and they pull in opposite directions: a shared key
working on unlimited machines costs revenue, and a cap that locks out a paying
customer costs something worse. Both are tested here.
"""

from __future__ import annotations

import uuid
from pathlib import Path

import pytest
import requests

from config import DESKTOP_DIR, SERVER_DIR

LIMIT = 3  # DEVICE_LIMIT default in server.js


def device(tag: str = "") -> str:
    """A distinct machine identifier, shaped like the app's hashed one."""
    return (uuid.uuid4().hex + uuid.uuid4().hex)[:32] if not tag else tag


@pytest.fixture
def licence(server):
    """
    An active licence to attach devices to, with its seats cleared first.

    Picked from the local cache rather than by validating an email address: an
    email alone no longer returns a licence key (#21).
    """
    import json as _json
    import subprocess as _sp

    picked = _sp.run(
        [NODE_EXE, str(Path(SERVER_DIR).parent / "tools" / "db_admin.js"), "pick-active"],
        cwd=str(Path(SERVER_DIR).parent), capture_output=True, text=True, timeout=60,
    )
    lines = (picked.stdout or "").strip().splitlines()
    row = _json.loads(lines[-1]) if lines and lines[-1] != "null" else None
    if not row:
        pytest.skip("no active subscription available")

    body = requests.post(f"{server}/validate", json={"licenseKey": row["license_key"]}, timeout=60).json()
    if not body.get("isPro"):
        pytest.skip("no active subscription available")

    requests.post(f"{server}/devices",
                  json={"licenseKey": row["license_key"], "action": "release-all"},
                  timeout=30)
    return row["license_key"]


def activate(server, key, device_id, name="Test PC"):
    return requests.post(
        f"{server}/validate",
        json={"licenseKey": key, "deviceId": device_id, "deviceName": name},
        timeout=60,
    ).json()


# ============================================================ the cap holds

@pytest.mark.stripe
class TestLimitEnforced:
    def test_devices_up_to_the_limit_are_accepted(self, server, licence):
        for index in range(LIMIT):
            body = activate(server, licence, device(), f"PC {index + 1}")
            assert body["isPro"] is True, f"device {index + 1} refused: {body}"
            assert body["deviceCount"] == index + 1

    def test_one_device_past_the_limit_is_refused(self, server, licence):
        for index in range(LIMIT):
            activate(server, licence, device(), f"PC {index + 1}")

        body = activate(server, licence, device(), "The one too many")

        assert body["isPro"] is False, "the seat limit did not hold"
        assert body["reason"] == "device_limit_reached"
        assert body["deviceCount"] == LIMIT
        assert body["deviceLimit"] == LIMIT

    def test_the_refusal_explains_what_to_do(self, server, licence):
        for _ in range(LIMIT):
            activate(server, licence, device())
        body = activate(server, licence, device())

        message = body.get("message", "").lower()
        assert "deactivate" in message, f"unhelpful refusal: {body.get('message')!r}"
        assert "device" in message

    def test_a_refused_device_is_not_a_payment_problem(self, server, licence):
        """The subscription is fine; only this machine is out of seats."""
        for _ in range(LIMIT):
            activate(server, licence, device())
        body = activate(server, licence, device())

        assert body["reason"] == "device_limit_reached"
        assert not body["reason"].startswith("subscription_")
        assert body.get("status") == "active", \
            "a seat problem must not be reported as a dead subscription"


# ===================================== the cap must not trap a paying customer

@pytest.mark.stripe
class TestLimitDoesNotLockOut:
    def test_the_same_device_never_consumes_a_second_seat(self, server, licence):
        """Reopening the app, or reinstalling, must not cost a slot."""
        mine = device()
        for attempt in range(6):
            body = activate(server, licence, mine)
            assert body["isPro"] is True, f"refused on attempt {attempt + 1}: {body}"
            assert body["deviceCount"] == 1, \
                f"one machine consumed {body['deviceCount']} seats"

    def test_releasing_a_seat_lets_a_new_machine_in(self, server, licence):
        used = [device() for _ in range(LIMIT)]
        for d in used:
            activate(server, licence, d)

        assert activate(server, licence, device())["isPro"] is False

        released = requests.post(
            f"{server}/devices",
            json={"licenseKey": licence, "action": "release", "deviceId": used[0]},
            timeout=30,
        ).json()
        assert released["deviceCount"] == LIMIT - 1

        body = activate(server, licence, device(), "Replacement laptop")
        assert body["isPro"] is True, "a freed seat was not reusable"

    def test_devices_can_be_listed(self, server, licence):
        activate(server, licence, device(), "Desktop")
        activate(server, licence, device(), "Laptop")

        body = requests.post(f"{server}/devices",
                             json={"licenseKey": licence}, timeout=30).json()

        assert body["deviceCount"] == 2
        assert {d["name"] for d in body["devices"]} == {"Desktop", "Laptop"}

    def test_listing_does_not_expose_raw_device_ids(self, server, licence):
        """Seat ids identify machines; the list is for naming, not tracking."""
        mine = device()
        activate(server, licence, mine, "Desktop")

        raw = requests.post(f"{server}/devices",
                            json={"licenseKey": licence}, timeout=30).text
        assert mine not in raw, "a raw device id was echoed back"

    def test_a_request_without_a_device_id_still_validates(self, server, licence):
        """curl, the test suite and support tooling have no machine identity."""
        body = requests.post(f"{server}/validate",
                             json={"licenseKey": licence}, timeout=60).json()
        assert body["isPro"] is True

    def test_a_request_without_a_device_id_claims_no_seat(self, server, licence):
        """...and therefore cannot be used to exhaust someone's allowance."""
        for _ in range(10):
            requests.post(f"{server}/validate", json={"licenseKey": licence}, timeout=60)

        body = requests.post(f"{server}/devices",
                             json={"licenseKey": licence}, timeout=30).json()
        assert body["deviceCount"] == 0, \
            f"{body['deviceCount']} phantom seats were consumed"


# ================================================================= the app

class TestAppSide:
    def test_the_app_sends_a_hash_not_a_machine_identifier(self):
        source = (Path(DESKTOP_DIR) / "Services" / "DeviceIdentity.cs").read_text(
            encoding="utf-8")

        assert "SHA256" in source, "the device id must be hashed"
        compute = source.split("private static string Hash(")[1]
        assert "Convert.ToHexString" in compute

        # The raw MachineGuid and the account SID are inputs to the hash,
        # never the value sent: both ids come out of Hash().
        for method in ("private static string ComputeLegacy()", "private static string? ComputeStable()"):
            body = source.split(method)[1].split("\n    }")[0]
            assert "Hash(" in body, f"{method} must return a hash"
            assert "return guid" not in body and "return sid" not in body

    def test_the_identifier_is_salted_to_this_app(self):
        source = (Path(DESKTOP_DIR) / "Services" / "DeviceIdentity.cs").read_text(
            encoding="utf-8")
        assert "Salt" in source, \
            "without a salt the same hash could be correlated across applications"

    def test_deactivating_releases_the_seat_before_forgetting_the_key(self):
        """
        Clearing the key first would leave the seat stranded — nobody would know
        which licence to free, and the customer loses a slot permanently.
        """
        source = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(
            encoding="utf-8")
        body = source.split("public async Task<DeactivateResult> DeactivateAsync")[1].split("\n    }")[0]

        release = body.index("ReleaseOwnSeatAsync(")
        # #202: the clearing mutation now runs inside MutateAndSave's
        # callback (on `s`, not `settings`), so it can be marshalled onto the
        # UI thread before it touches the shared settings object.
        clear = body.index('s.LicenseKey = ""')
        assert release < clear, "the seat must be released before the key is cleared"

        own_seat = source.split("private async Task<SeatRelease> ReleaseOwnSeatAsync")[1].split("\n    }")[0]
        assert 'action = "release"' in own_seat and "DeviceIdentity" in own_seat

    def test_a_failed_release_never_throws_and_delete_everything_still_wipes(self):
        """
        Delete everything must work offline, so the default path clears the
        local licence whatever the server said. (Settings' Deactivate asks to
        keep it instead: TestDeactivateTellsTheTruth in tier 5.)
        """
        source = (Path(DESKTOP_DIR) / "Services" / "LicenseService.cs").read_text(
            encoding="utf-8")
        signature = source.split("public async Task<DeactivateResult> DeactivateAsync")[1].split("{")[0]
        assert "keepLicenseIfSeatNotReleased = false" in signature

        retry = source.split("private async Task<HttpResponseMessage?> PostWithRetryAsync")[1].split(
            "\n    }")[0]
        assert "catch (Exception ex)" in retry and "return null;" in retry, \
            "a network failure must come back as 'no answer', not as an exception"


# ======================== Roadmap 5.7 — see and manage your devices (token)

@pytest.mark.stripe
class TestReleaseByToken:
    """
    Settings' "Your devices" list (Roadmap 5.7) releases an *other* device by
    the opaque deviceToken its row carried, never by a raw device id — the
    list response never contains one (see TestLimitDoesNotLockOut's
    test_listing_does_not_expose_raw_device_ids above). These exercise that
    exact path end to end against the live server.
    """

    def test_each_row_carries_a_release_token(self, server, licence):
        activate(server, licence, device(), "Desktop")

        body = requests.post(f"{server}/devices",
                             json={"licenseKey": licence}, timeout=30).json()

        assert len(body["devices"]) == 1
        token = body["devices"][0].get("deviceToken")
        assert token, "each device row needs a deviceToken to be releasable"
        assert len(token) >= 8

    def test_the_token_is_stable_across_listings(self, server, licence):
        activate(server, licence, device(), "Desktop")

        first = requests.post(f"{server}/devices",
                              json={"licenseKey": licence}, timeout=30).json()
        second = requests.post(f"{server}/devices",
                               json={"licenseKey": licence}, timeout=30).json()

        assert first["devices"][0]["deviceToken"] == second["devices"][0]["deviceToken"]

    def test_releasing_by_token_frees_the_seat(self, server, licence):
        used = [device() for _ in range(LIMIT)]
        for index, d in enumerate(used):
            activate(server, licence, d, f"PC {index + 1}")

        assert activate(server, licence, device())["isPro"] is False, \
            "the cap should be full before we release anything"

        listing = requests.post(f"{server}/devices",
                                json={"licenseKey": licence}, timeout=30).json()
        target = next(d for d in listing["devices"] if d["name"] == "PC 1")

        released = requests.post(f"{server}/devices", json={
            "licenseKey": licence,
            "action": "release",
            "releaseToken": target["deviceToken"],
        }, timeout=30).json()
        assert released["deviceCount"] == LIMIT - 1

        body = activate(server, licence, device(), "Replacement laptop")
        assert body["isPro"] is True, "releasing by token did not free the seat"

    def test_releasing_by_token_does_not_touch_other_devices(self, server, licence):
        activate(server, licence, device(), "Keep me")
        activate(server, licence, device(), "Release me")

        listing = requests.post(f"{server}/devices",
                                json={"licenseKey": licence}, timeout=30).json()
        target = next(d for d in listing["devices"] if d["name"] == "Release me")

        requests.post(f"{server}/devices", json={
            "licenseKey": licence,
            "action": "release",
            "releaseToken": target["deviceToken"],
        }, timeout=30)

        after = requests.post(f"{server}/devices",
                              json={"licenseKey": licence}, timeout=30).json()
        assert {d["name"] for d in after["devices"]} == {"Keep me"}

    def test_an_unrecognised_token_releases_nothing(self, server, licence):
        activate(server, licence, device(), "Desktop")

        response = requests.post(f"{server}/devices", json={
            "licenseKey": licence,
            "action": "release",
            "releaseToken": "0" * 16,
        }, timeout=30)
        assert response.status_code == 400

        after = requests.post(f"{server}/devices",
                              json={"licenseKey": licence}, timeout=30).json()
        assert after["deviceCount"] == 1, "an unrecognised token must not remove a device"

    def test_self_release_by_device_id_still_works_alongside_tokens(self, server, licence):
        """LicenseService.DeactivateAsync still sends its own raw device id —
        that path must keep working now that release also accepts a token."""
        mine = device()
        activate(server, licence, mine, "My PC")

        released = requests.post(f"{server}/devices", json={
            "licenseKey": licence,
            "action": "release",
            "deviceId": mine,
        }, timeout=30).json()
        assert released["deviceCount"] == 0


@pytest.mark.stripe
class TestActivationDuringCapShowsTheList:
    """
    Roadmap 5.7: hitting the cap during activation should not be a dead end —
    the app fetches the device list right there so the customer can release a
    seat without hunting for it. This pins the server-side half: the refusal
    still carries deviceCount/deviceLimit so the app can show
    "This licence is on N PCs" and immediately list them via /devices.
    """

    def test_the_refusal_has_what_the_app_needs_to_show_the_list_inline(self, server, licence):
        for index in range(LIMIT):
            activate(server, licence, device(), f"PC {index + 1}")

        refusal = activate(server, licence, device(), "One too many")
        assert refusal["reason"] == "device_limit_reached"
        assert refusal["deviceCount"] == LIMIT
        assert refusal["deviceLimit"] == LIMIT

        listing = requests.post(f"{server}/devices",
                                json={"licenseKey": licence}, timeout=30).json()
        assert len(listing["devices"]) == LIMIT


@pytest.mark.stripe
class TestSeatReleaseSurvivesDataLoss:
    """
    A redeploy wipes the cached database. If /devices answered 404 in that
    window, a customer deactivating would never free their seat — losing a slot
    permanently, on the one endpoint whose whole job is giving slots back.
    """

    def test_releasing_works_after_the_cache_is_lost(self, server, licence):
        import json as _json
        import subprocess as _sp

        mine = device()
        assert activate(server, licence, mine, "My PC")["isPro"] is True

        # Simulate the redeploy: the licence row disappears from the cache.
        result = _sp.run(
            [NODE_EXE, str(Path(SERVER_DIR).parent / "tools" / "db_admin.js"),
             "forget", licence],
            cwd=str(Path(SERVER_DIR).parent), capture_output=True, text=True, timeout=60,
        )
        assert _json.loads(result.stdout.strip().splitlines()[-1])["deleted"] is True

        body = requests.post(
            f"{server}/devices",
            json={"licenseKey": licence, "action": "release", "deviceId": mine},
            timeout=90,
        )

        assert body.status_code == 200, (
            f"releasing a seat after cache loss returned {body.status_code}; "
            f"the customer's slot would be stranded"
        )


NODE_EXE = __import__("shutil").which("node") or r"C:\Program Files\nodejs\node.exe"


class TestServerConfiguration:
    def test_the_limit_is_configurable(self):
        source = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        assert "process.env.DEVICE_LIMIT" in source
        assert "?? 3" in source, "the default should be 3 seats"

    def test_seats_are_only_checked_after_the_subscription_passes(self):
        """Otherwise a seat problem would be indistinguishable from an unpaid one."""
        source = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        validate = source.split("app.post('/validate'")[1].split("app.post(")[0]

        not_pro = validate.index("if (!view.isPro)")
        seat_check = validate.index("db.registerDevice")
        assert not_pro < seat_check, \
            "the subscription check must come before the seat check"


# ===================== Overhaul item 10 — seats that cannot trap a buyer

def owner_email(server, key) -> str:
    """The checkout address on a licence, read the only way allowed: with its key."""
    body = requests.post(f"{server}/validate", json={"licenseKey": key}, timeout=60).json()
    email = body.get("email") or ""
    if not email:
        pytest.skip("this licence has no email on record")
    return email


def seat_count(server, key) -> int:
    return requests.post(f"{server}/devices", json={"licenseKey": key}, timeout=30).json()["deviceCount"]


@pytest.mark.stripe
class TestTheCapCanBeEscapedFromANewDevice:
    """
    A buyer on three devices who installs on a fourth must be able to free a
    seat from that fourth machine, which holds no seat and no stored key: only
    the key they just typed.
    """

    def test_a_refused_device_can_list_release_and_then_activate(self, server, licence):
        for index in range(LIMIT):
            activate(server, licence, device(), f"PC {index + 1}")

        newcomer = device()
        assert activate(server, licence, newcomer, "New PC")["reason"] == "device_limit_reached"

        listing = requests.post(f"{server}/devices",
                                json={"licenseKey": licence, "deviceId": newcomer}, timeout=30).json()
        assert listing["ok"] is True and len(listing["devices"]) == LIMIT
        assert not any(d["isCurrent"] for d in listing["devices"]), \
            "the refused device holds no seat, so no row is this device"

        released = requests.post(
            f"{server}/devices",
            json={"licenseKey": licence, "action": "release",
                  "releaseToken": listing["devices"][0]["deviceToken"]},
            timeout=30)
        assert released.status_code == 200

        assert activate(server, licence, newcomer, "New PC")["isPro"] is True

    def test_an_email_alone_still_cannot_list_or_release(self, server, licence):
        email = owner_email(server, licence)
        mine = device()
        activate(server, licence, mine, "My PC")

        for action in ("list", "release", "release-all"):
            answer = requests.post(
                f"{server}/devices",
                json={"email": email, "action": action, "deviceId": mine}, timeout=30)
            assert answer.status_code == 400, f"{action} by email answered {answer.status_code}"
            assert "devices" not in answer.json()

        assert seat_count(server, licence) == 1, "an email address released a seat"


@pytest.mark.stripe
class TestADeviceCanReleaseItsOwnSeatWithoutTheKey:
    """
    Activation by email gives the device a seat but never the licence key, so
    it had nothing to release that seat with. /validate now hands each device
    a seat token that frees exactly its own seat.
    """

    def by_email(self, server, email, device_id, name="Email PC"):
        return requests.post(
            f"{server}/validate",
            json={"email": email, "deviceId": device_id, "deviceName": name}, timeout=60).json()

    def release(self, server, **body):
        return requests.post(f"{server}/devices", json={"action": "release", **body}, timeout=30)

    def test_email_activation_returns_a_seat_token_and_no_key(self, server, licence):
        body = self.by_email(server, owner_email(server, licence), device())
        assert body["isPro"] is True
        assert "licenseKey" not in body, "an email address must never reveal the key"
        assert isinstance(body.get("seatToken"), str) and len(body["seatToken"]) >= 32

    def test_the_seat_token_releases_this_devices_seat(self, server, licence):
        email = owner_email(server, licence)
        mine, other = device(), device()
        activate(server, licence, other, "Other PC")
        token = self.by_email(server, email, mine)["seatToken"]
        assert seat_count(server, licence) == 2

        answer = self.release(server, deviceId=mine, seatToken=token)
        assert answer.status_code == 200 and answer.json() == {"ok": True, "released": True}, \
            "the answer must say only whether a seat was released"

        listing = requests.post(f"{server}/devices", json={"licenseKey": licence}, timeout=30).json()
        assert [d["name"] for d in listing["devices"]] == ["Other PC"]

    def test_a_seat_token_cannot_release_another_device(self, server, licence):
        email = owner_email(server, licence)
        mine, other = device(), device()
        activate(server, licence, other, "Other PC")
        token = self.by_email(server, email, mine)["seatToken"]

        # Another device's id with my token: refused, nothing released.
        assert self.release(server, deviceId=other, seatToken=token).status_code == 403
        assert seat_count(server, licence) == 2

    def test_a_wrong_or_missing_seat_token_releases_nothing(self, server, licence):
        mine = device()
        self.by_email(server, owner_email(server, licence), mine)

        assert self.release(server, deviceId=mine, seatToken="0" * 32).status_code == 403
        assert self.release(server, deviceId=mine).status_code == 400
        assert self.release(server, seatToken="0" * 32).status_code == 400
        assert seat_count(server, licence) == 1

    def test_the_seat_token_is_not_the_token_shown_in_the_device_list(self, server, licence):
        mine = device()
        token = activate(server, licence, mine, "My PC")["seatToken"]
        listing = requests.post(f"{server}/devices", json={"licenseKey": licence}, timeout=30).json()
        assert token not in [d["deviceToken"] for d in listing["devices"]], \
            "anyone holding the key could then release as if they were that device"


@pytest.mark.stripe
class TestChangingDeviceIdKeepsOneSeat:
    """
    The app is moving to a device id that survives renaming the PC. While it
    changes over it sends the old id and the new one, and must end up with one
    seat, under the new id.
    """

    def move(self, server, key, old, new):
        return requests.post(
            f"{server}/validate",
            json={"licenseKey": key, "deviceId": old, "nextDeviceId": new, "deviceName": "My PC"},
            timeout=60).json()

    def test_the_seat_moves_instead_of_a_second_one_being_taken(self, server, licence):
        old, new = device(), device()
        activate(server, licence, old, "My PC")

        body = self.move(server, licence, old, new)
        assert body["isPro"] is True and body["deviceIdAdopted"] is True
        assert body["deviceCount"] == 1

        # The new id alone is now this device, and still takes no second seat.
        assert activate(server, licence, new, "My PC")["newDevice"] is False
        assert seat_count(server, licence) == 1

    def test_a_full_licence_does_not_refuse_its_own_device_changing_id(self, server, licence):
        old = device()
        activate(server, licence, old, "My PC")
        for index in range(LIMIT - 1):
            activate(server, licence, device(), f"PC {index + 2}")

        body = self.move(server, licence, old, device())
        assert body["isPro"] is True, "a seated device was locked out by its own id change"
        assert body["deviceCount"] == LIMIT

    def test_sending_both_ids_again_takes_no_extra_seat(self, server, licence):
        old, new = device(), device()
        activate(server, licence, old, "My PC")
        self.move(server, licence, old, new)
        assert self.move(server, licence, old, new)["deviceCount"] == 1

    def test_a_first_activation_with_both_ids_takes_one_seat_under_the_new_id(self, server, licence):
        old, new = device(), device()
        body = self.move(server, licence, old, new)
        assert body["deviceCount"] == 1 and body["newDevice"] is True

        listing = requests.post(f"{server}/devices",
                                json={"licenseKey": licence, "deviceId": new}, timeout=30).json()
        assert [d["isCurrent"] for d in listing["devices"]] == [True]

    def test_a_request_with_one_id_is_not_told_an_id_was_adopted(self, server, licence):
        assert activate(server, licence, device(), "My PC")["deviceIdAdopted"] is False

    def test_self_release_finds_the_seat_under_either_id(self, server, licence):
        old, new = device(), device()
        activate(server, licence, old, "My PC")
        self.move(server, licence, old, new)

        answer = requests.post(
            f"{server}/devices",
            json={"licenseKey": licence, "action": "release", "deviceId": old, "nextDeviceId": new},
            timeout=30).json()
        assert answer["deviceCount"] == 0


@pytest.mark.stripe
class TestASeatTokenReleasesOnlyTheSeatItWasIssuedFor:
    """
    Review of overhaul item 10: the seat-token release removed every device id
    the caller named from the token's licence, not just the seat the token
    belongs to. A token for one device, sent with a second device's id as
    nextDeviceId, released that second seat too.
    """

    def by_email(self, server, email, device_id, name="Email PC"):
        return requests.post(
            f"{server}/validate",
            json={"email": email, "deviceId": device_id, "deviceName": name}, timeout=60).json()

    def release(self, server, **body):
        return requests.post(f"{server}/devices", json={"action": "release", **body}, timeout=30)

    def names(self, server, key) -> list:
        listing = requests.post(f"{server}/devices", json={"licenseKey": key}, timeout=30).json()
        return sorted(d["name"] for d in listing["devices"])

    @pytest.mark.parametrize("order", ["mine_first", "other_first"])
    def test_another_devices_id_sent_alongside_is_not_released(self, server, licence, order):
        mine, other = device(), device()
        activate(server, licence, other, "Other PC")
        token = self.by_email(server, owner_email(server, licence), mine, "Email PC")["seatToken"]

        ids = ({"deviceId": mine, "nextDeviceId": other} if order == "mine_first"
               else {"deviceId": other, "nextDeviceId": mine})
        answer = self.release(server, seatToken=token, **ids)

        assert answer.status_code == 200 and answer.json() == {"ok": True, "released": True}
        assert self.names(server, licence) == ["Other PC"], \
            "a seat token released a seat it was not issued for"

    def test_a_token_for_the_old_id_is_refused_once_the_seat_has_moved(self, server, licence):
        """
        The app then asks /validate for a fresh token (ReleaseOwnSeatAsync
        retries once on 403), so nothing is stranded by the stricter rule.
        """
        email = owner_email(server, licence)
        old, new = device(), device()
        old_token = self.by_email(server, email, old)["seatToken"]
        moved = requests.post(
            f"{server}/validate",
            json={"email": email, "deviceId": old, "nextDeviceId": new, "deviceName": "Email PC"},
            timeout=60).json()
        assert moved["deviceIdAdopted"] is True and moved["seatToken"] != old_token

        stale = self.release(server, deviceId=old, nextDeviceId=new, seatToken=old_token)
        assert stale.status_code == 403
        assert seat_count(server, licence) == 1

        fresh = self.release(server, deviceId=new, seatToken=moved["seatToken"])
        assert fresh.status_code == 200 and fresh.json()["released"] is True
        assert seat_count(server, licence) == 0
