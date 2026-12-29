"""Tier 1: settings privacy."""

from __future__ import annotations
from pathlib import Path
import pytest
from config import SERVER_DIR
from ._helpers import first_run_shows, notification_allowed, terms_accepted

class TestTermsAcceptance:
    """The agreement that makes the liability limit worth something (legal 2.2-2.4)."""

    SOURCE = Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "LegalTerms.cs"
    LEGAL = Path(SERVER_DIR).parent / "Website" / "legal.html"

    def version(self) -> str:
        source = self.SOURCE.read_text(encoding="utf-8")
        return source.split('public const string Version = "')[1].split('"')[0]

    @pytest.mark.parametrize("recorded,accepted", [
        ("1.0 (17 September 2026)", True),
        ("", False),
        ("0.9 (1 January 2026)", False),      # older wording: ask again
        ("1.0 (17 september 2026)", False),   # exact match only
    ])
    def test_only_the_current_version_counts(self, recorded, accepted):
        assert terms_accepted(recorded, "1.0 (17 September 2026)") is accepted

    def test_the_gate_states_the_risk_that_matters(self):
        source = self.SOURCE.read_text(encoding="utf-8")
        warning = source.split("DataLossWarning =")[1].split(";")[0].lower()
        assert "closes programs" in warning and "unsaved work" in warning, \
            "the one thing that can cost a customer must be on the gate, not only in the terms"
        assert "system processes" in warning

    def test_the_recorded_version_is_on_the_legal_page(self):
        # A recorded acceptance is meaningless if nobody can tell which wording
        # it refers to, so the page carries the same version string.
        assert f"Version {self.version()}" in self.LEGAL.read_text(encoding="utf-8")

    def test_the_terms_cover_what_1_0_10_added(self):
        # 1.1 of the terms (#309): a schedule can start a sprint, and so close
        # apps, without anyone pressing Start; Soft closes an app only when
        # Close is chosen; template names reach Windows' own Jump List file.
        # Each is on the page everyone agrees to, or the recorded acceptance
        # doesn't cover it.
        page = " ".join(self.LEGAL.read_text(encoding="utf-8").split())
        terms = page.split('id="terms"')[1].split('id="privacy"')[0]
        privacy = page.split('id="privacy"')[1].split('id="refunds"')[0]
        assert "start a focus session by itself" in terms
        assert "Ask five minutes before" in terms
        assert "offered, never started by itself" in terms
        assert "unless you choose Close on its notice" in terms
        assert "templates, schedules and preferences" in privacy
        assert "Jump List" in privacy and "outside Basalt's encrypted settings" in privacy
        assert self.version() != "1.0 (17 September 2026)", \
            "these changes are material: the version must move so everyone is asked again"

    def test_accepting_records_the_version_and_the_time(self):
        source = self.SOURCE.read_text(encoding="utf-8")
        accept = source.split("public static void Accept(")[1].split("\n    }")[0]
        assert "TermsAcceptedVersion = Version" in accept
        assert "TermsAcceptedUtc" in accept

    def test_checkout_asks_the_buyer_to_agree(self):
        # custom_text cannot be used once Managed Payments is enabled (Stripe
        # rejects the whole session with it present, #192), so the checkbox no
        # longer carries its own custom message per request — it links to the
        # terms-of-service URL configured on the Stripe account itself
        # (Dashboard -> Settings -> Checkout), which points at
        # legal.html#terms. That page carries the "closes programs / unsaved
        # work" warning in full (checked against the legal page in tier 5,
        # and stated up front by the app's own first-run terms gate above).
        server = (Path(SERVER_DIR) / "server.js").read_text(encoding="utf-8")
        assert "consent_collection: { terms_of_service: 'required' }" in server
        assert "custom_text:" not in server, \
            "custom_text cannot be used once Managed Payments is enabled"

# ================================================= #202 settings save race

# ==================================== F23 — Your data export and delete

# ============ a settings file that could not be read (overhaul item 4)

class TestSettingsSurviveABadRead:
    """
    One catch-all used to move an unreadable settings.json aside and carry on
    with defaults, in silence: the license key, every sprint and every
    blocklist gone. The store now keeps the save before the latest and one
    copy per day, falls back to them, and reports what it did. These run the
    real SettingsService in a temp folder through ModelProbe; MomentumScore is
    the marker for "which save came back".
    """

    @staticmethod
    def run(*steps):
        from core.model_probe import probe
        return probe({"cmd": "settings-store", "steps": list(steps)})["steps"]

    @staticmethod
    def save(n):
        return {"do": "save", "momentum": n}

    REOPEN = {"do": "reopen"}

    @pytest.mark.parametrize("how", ["garbage", "empty", "truncate", "no-data", "foreign"])
    def test_an_unreadable_file_falls_back_to_the_save_before_it(self, how):
        *_, last = self.run(self.save(1), self.save(2), {"do": "damage", "how": how}, self.REOPEN)
        assert last["outcome"] == "RestoredFromBackup", last
        assert last["momentum"] == 1, "the save before the latest is the newest copy that survived"
        assert last["needsNotice"] is True, "the customer is told"
        assert last["kept"] is True, "the unreadable file is kept beside the data, not destroyed"
        assert any(name.startswith("settings.json.corrupt-") for name in last["files"]), last["files"]

    def test_with_that_gone_too_a_daily_backup_is_used(self):
        *_, last = self.run(self.save(1), self.save(2),
                            {"do": "damage", "how": "garbage"},
                            {"do": "damage", "how": "garbage", "file": "bak"}, self.REOPEN)
        assert last["outcome"] == "RestoredFromBackup", last
        assert last["momentum"] == 1, "today's backup was taken at the first save of the day"
        assert last["restoredWritten"] is True, "the notice can say when the copy was saved"

    def test_with_nothing_readable_it_starts_fresh_and_says_so(self):
        *_, last = self.run(self.save(1), self.save(2),
                            {"do": "damage", "how": "garbage"},
                            {"do": "damage", "how": "garbage", "file": "bak"},
                            {"do": "damage-backups", "how": "garbage"}, self.REOPEN)
        assert last["outcome"] == "StartedFresh", last
        assert last["momentum"] == 0
        assert last["needsNotice"] is True and last["kept"] is True

    def test_a_good_file_is_just_loaded(self):
        *_, last = self.run(self.save(1), self.save(2), self.REOPEN)
        assert last["outcome"] == "Loaded" and last["momentum"] == 2 and last["needsNotice"] is False

    def test_a_missing_file_is_a_fresh_start_not_a_restore(self):
        # Deleting the file (a --reset launch, a customer starting over) is a
        # choice; only an unreadable file is an accident worth undoing.
        *_, last = self.run(self.save(1), self.save(2), {"do": "delete"}, self.REOPEN)
        assert last["outcome"] == "NoFile" and last["momentum"] == 0 and last["needsNotice"] is False

    def test_a_restored_copy_is_written_back_and_the_bad_file_never_becomes_a_backup(self):
        steps = self.run(self.save(1), self.save(2), {"do": "damage", "how": "garbage"},
                         self.REOPEN, self.save(3), self.REOPEN,
                         {"do": "damage", "how": "garbage"}, self.REOPEN)
        assert steps[5]["outcome"] == "Loaded" and steps[5]["momentum"] == 3
        # Damaged again straight after: the save before 3 was the restored 1,
        # never the garbage that sat in settings.json in between.
        assert steps[7]["outcome"] == "RestoredFromBackup" and steps[7]["momentum"] == 1, steps[7]

    def test_one_backup_a_day_and_only_seven_kept(self):
        steps = [self.save(0)]
        for day in range(1, 11):
            steps += [{"do": "age-backups", "days": 1}, self.save(day)]
        last = self.run(*steps)[-1]
        assert last["dailyBackups"] == 7, last

    def test_two_saves_on_one_day_make_one_backup(self):
        *_, last = self.run(self.save(1), self.save(2), self.save(3))
        assert last["dailyBackups"] == 1

    def test_reset_removes_every_copy_that_could_bring_the_data_back(self):
        *_, last = self.run(self.save(1), self.save(2), {"do": "reset"})
        assert last["files"] == [] and last["dailyBackups"] == 0 and last["listed"] == 0

    def test_delete_everything_also_removes_the_unreadable_files(self):
        steps = self.run(self.save(1), self.save(2), {"do": "damage", "how": "garbage"},
                         self.REOPEN, self.save(3), {"do": "reset"}, {"do": "purge"})
        assert any(n.startswith("settings.json.corrupt-") for n in steps[5]["files"]), \
            "reset alone keeps the evidence (the automation suite relies on a clean file, not a clean folder)"
        assert steps[6]["files"] == [] and steps[6]["dailyBackups"] == 0
        assert steps[6]["gone"] is True

    def test_delete_everything_says_so_when_a_file_would_not_go(self):
        *_, last = self.run(self.save(1), {"do": "purge-while-open"})
        assert last["gone"] is False and "settings.json" in last["files"]

    def test_nothing_saves_the_data_back_after_delete_everything(self):
        *_, last = self.run(self.save(1), {"do": "purge"}, self.save(2))
        assert last["files"] == [], "a timer's save before the restart must not undo the delete"

    def test_a_crash_right_after_a_recovery_does_not_lose_it(self):
        *_, last = self.run(self.save(1), self.save(2), {"do": "damage", "how": "garbage"},
                            self.REOPEN, self.REOPEN)
        assert last["outcome"] == "Loaded" and last["momentum"] == 1, last

    BOUGHT = {"key": "FS-AAAA-BBBB-CCCC-DDDD", "status": "active"}

    def restore_oldest(self, before, now):
        """Back up `before`, save `now` a day later, restore the older copy and start again."""
        *_, last = self.run({**self.save(1), **before}, {"do": "age-backups", "days": 1},
                            {**self.save(2), **now}, {"do": "restore", "which": "oldest-daily"}, self.REOPEN)
        assert last["momentum"] == 1, "the older copy's data came back"
        return last

    def test_restoring_a_copy_from_before_the_purchase_keeps_the_license(self):
        last = self.restore_oldest({}, self.BOUGHT)
        assert last["isPro"] is True and last["key"] == self.BOUGHT["key"]

    def test_restoring_a_copy_does_not_bring_a_refunded_license_back(self):
        last = self.restore_oldest(self.BOUGHT, {**self.BOUGHT, "status": "refunded"})
        assert last["isPro"] is False

    def test_a_lost_license_can_still_come_back_from_a_copy(self):
        last = self.restore_oldest(self.BOUGHT, {"key": "", "status": ""})
        assert last["isPro"] is True and last["key"] == self.BOUGHT["key"]

    def test_a_backup_can_be_restored_and_the_restore_undone(self):
        steps = self.run(self.save(1), {"do": "age-backups", "days": 1}, self.save(2), self.save(3),
                         {"do": "restore", "which": "oldest-daily"},
                         self.save(9),          # ignored: memory is stale until the restart
                         self.REOPEN,
                         {"do": "restore", "which": "last-save"}, self.REOPEN)
        assert steps[4]["found"] and steps[4]["ok"], steps[4]
        assert steps[6]["outcome"] == "Loaded" and steps[6]["momentum"] == 1, \
            "the restored copy is what the next launch reads, and the stale save was refused"
        assert steps[7]["ok"], steps[7]
        assert steps[8]["momentum"] == 3, "the file a restore replaced is kept, so it can be put back"

    def test_an_unreadable_copy_is_neither_offered_nor_restored(self):
        steps = self.run(self.save(1), self.save(2),
                         {"do": "damage", "how": "garbage", "file": "bak"},
                         {"do": "restore-path", "name": "settings.json.bak"}, self.REOPEN)
        assert steps[2]["listed"] == 1, "only today's backup still decodes"
        assert steps[3]["ok"] is False
        assert steps[4]["outcome"] == "Loaded" and steps[4]["momentum"] == 2, "nothing was changed"

class TestSettingsRecoveryWords:
    @staticmethod
    def words(**request):
        from core.model_probe import probe
        out = probe({"cmd": "settings-recovery-copy", "now": "2026-11-18T15:00:00", **request})
        # Windows writes "9:30 AM" with a narrow no-break space on some builds.
        return {key: value.replace("\u202f", " ") if isinstance(value, str) else value
                for key, value in out.items()}

    def test_a_restore_says_which_copy_and_what_is_missing(self):
        out = self.words(outcome="RestoredFromBackup", writtenLocal="2026-11-17T09:30:00", kept=True)
        assert out["needsNotice"] is True
        assert out["title"] == "Basalt restored a backup"
        assert "yesterday at 9:30 AM" in out["body"], out["body"]
        assert "after that are missing" in out["body"]
        assert "unreadable file was kept" in out["body"]

    def test_a_fresh_start_says_the_license_is_still_valid(self):
        out = self.words(outcome="StartedFresh", kept=True)
        assert out["title"] == "Basalt could not read its settings"
        assert "your license is still valid" in out["body"] and "enter the key again" in out["body"]

    def test_times_follow_the_pc_not_a_fixed_format(self):
        out = self.words(outcome="RestoredFromBackup", writtenLocal="2026-11-10T18:05:00", culture="en-GB")
        assert "on 10 November at 18:05" in out["body"], out["body"]

    @pytest.mark.parametrize("outcome", ["NoFile", "Loaded"])
    def test_nothing_is_said_when_nothing_went_wrong(self, outcome):
        out = self.words(outcome=outcome)
        assert out["needsNotice"] is False and out["title"] == "" and out["body"] == ""

    def test_no_exclamation_marks_or_blame(self):
        for outcome in ("RestoredFromBackup", "StartedFresh"):
            out = self.words(outcome=outcome, writtenLocal="2026-11-17T09:30:00", kept=True)
            text = out["title"] + out["body"] + out["question"]
            assert "!" not in text and "corrupt" not in text.lower() and "error" not in text.lower()

    def test_the_restore_question_says_what_it_costs(self):
        out = self.words(outcome="Loaded", writtenLocal="2026-11-17T09:30:00")
        assert out["label"] == "Yesterday at 9:30 AM"
        assert "will be replaced" in out["question"] and "Basalt will restart" in out["question"]
