"""Tier 5: settings safety."""

from __future__ import annotations
import os
from pathlib import Path
import pytest
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from ._helpers import _FakeWinreg

# ============ user data must not live inside the install directory

# ============ a test run must not rewrite the owner's installed app

class TestSuiteLeavesUserSettingsAlone:
    """
    The dev build and an installed Basalt share one settings file. The
    suite wiped and rewrote it and never put it back, so after a run on the
    owner's machine their installed copy was pointed at http://localhost:3000.
    """

    @pytest.fixture
    def guard(self, tmp_path, monkeypatch):
        from core import settings_guard

        settings = tmp_path / "settings.json"
        monkeypatch.setattr(settings_guard, "SETTINGS_PATH", settings)
        monkeypatch.setattr(settings_guard, "BACKUP_PATH",
                            settings.with_name("settings.json.pre-tests"))
        monkeypatch.setattr(settings_guard, "_stop_dev_build", lambda: None)
        # These tests exercise file preservation in isolation; the session's
        # outer guard separately protects the real Windows Run value.
        monkeypatch.setattr(settings_guard, "winreg", None)
        return settings_guard

    def test_existing_settings_come_back_byte_for_byte(self, guard):
        guard.SETTINGS_PATH.write_bytes(b"owner's envelope")
        guard.back_up()
        guard.SETTINGS_PATH.write_bytes(b"left behind by a test")
        guard.restore()

        assert guard.SETTINGS_PATH.read_bytes() == b"owner's envelope"
        assert not guard.BACKUP_PATH.exists()

    def test_no_settings_before_means_none_after(self, guard):
        guard.back_up()
        guard.SETTINGS_PATH.write_bytes(b"left behind by a test")
        guard.restore()

        assert not guard.SETTINGS_PATH.exists()
        assert not guard.BACKUP_PATH.exists()

    def test_an_interrupted_run_does_not_overwrite_the_backup(self, guard):
        """A killed run never restored; the next run must not back up its debris."""
        guard.SETTINGS_PATH.write_bytes(b"owner's envelope")
        guard.back_up()
        guard.SETTINGS_PATH.write_bytes(b"left behind by a killed run")

        guard.back_up()
        guard.restore()

        assert guard.SETTINGS_PATH.read_bytes() == b"owner's envelope"

    def test_every_entry_point_that_launches_the_app_is_guarded(self):
        """
        Found by scanning, not by a list. The F27 capture scripts launched the
        app and seeded invented sample data straight into settings.json while
        this test was still naming four files by hand, so the rule missed them.
        """
        import ast

        def calls_launch_app(source: str) -> bool:
            """
            Parsed, not grepped: make_report.py explains launch_app() in a
            docstring without ever calling it.
            """
            try:
                tree = ast.parse(source)
            except SyntaxError:
                return False
            return any(
                isinstance(node, ast.Call)
                and isinstance(node.func, ast.Attribute)
                and node.func.attr == "launch_app"
                for node in ast.walk(tree)
            )

        automation = Path(__file__).resolve().parents[2]
        launchers = sorted(
            path for path in automation.rglob("*.py")
            if "tests" not in path.parts
            and path.name != "app_controller.py"  # where launch_app is defined
            and calls_launch_app(path.read_text(encoding="utf-8"))
        )
        assert len(launchers) >= 4, "the scan found almost nothing — check it still works"
        for script in launchers:
            source = script.read_text(encoding="utf-8")
            assert "with preserve_user_settings():" in source, \
                f"{script.name} launches the app but doesn't preserve the owner's settings"
        conftest = (automation / "tests" / "conftest.py").read_text(encoding="utf-8")
        assert "autouse=True" in conftest and "preserve_user_settings()" in conftest

    def test_the_startup_entry_is_also_backed_up_and_restored(self):
        guard = (Path(__file__).resolve().parents[2] / "core" /
                 "settings_guard.py").read_text(encoding="utf-8")
        assert "_back_up_startup_registration()" in guard
        assert "_restore_startup_registration()" in guard
        assert 'RUN_VALUE_NAME = "FlowShield"' in guard

# ==================================================== #202 settings save race

class TestTheSuiteLeavesTheOwnersTrialAlone:
    """
    Clean launches delete the trial record and --expire-trial backdates it.
    Without a restore, one test run would leave the owner's real trial
    expired, or restarted.
    """

    @pytest.fixture
    def guard(self, tmp_path, monkeypatch):
        from core import settings_guard

        settings = tmp_path / "settings.json"
        monkeypatch.setattr(settings_guard, "SETTINGS_PATH", settings)
        monkeypatch.setattr(settings_guard, "BACKUP_PATH", tmp_path / "settings.json.pre-tests")
        monkeypatch.setattr(settings_guard, "STARTUP_BACKUP_PATH", tmp_path / "startup.pre-tests.json")
        monkeypatch.setattr(settings_guard, "TRIAL_BACKUP_PATH", tmp_path / "trial.pre-tests.json")
        monkeypatch.setattr(settings_guard, "_stop_dev_build", lambda: None)
        fake = _FakeWinreg()
        monkeypatch.setattr(settings_guard, "winreg", fake)
        return settings_guard, fake

    def key(self, guard):
        return (guard.TRIAL_KEY, guard.TRIAL_VALUE_NAME)

    def test_the_owners_trial_start_comes_back(self, guard):
        guard, fake = guard
        fake.values[self.key(guard)] = ("2026-09-30T10:00:00.0000000Z", fake.REG_SZ)
        guard.back_up()
        guard.clear_trial_record()
        assert self.key(guard) not in fake.values
        fake.values[self.key(guard)] = ("2026-09-01T00:00:00.0000000Z", fake.REG_SZ)  # --expire-trial
        guard.restore()
        assert fake.values[self.key(guard)] == ("2026-09-30T10:00:00.0000000Z", fake.REG_SZ)
        assert not guard.TRIAL_BACKUP_PATH.exists()

    def test_no_record_before_means_none_after(self, guard):
        guard, fake = guard
        guard.back_up()
        fake.values[self.key(guard)] = ("2026-10-05T00:00:00.0000000Z", fake.REG_SZ)
        guard.restore()
        assert self.key(guard) not in fake.values

    def test_an_interrupted_run_keeps_the_first_backup(self, guard):
        guard, fake = guard
        fake.values[self.key(guard)] = ("owner's", fake.REG_SZ)
        guard.back_up()
        fake.values[self.key(guard)] = ("left by a killed run", fake.REG_SZ)
        guard.back_up()
        guard.restore()
        assert fake.values[self.key(guard)] == ("owner's", fake.REG_SZ)

# ============ a bad read reset the whole app in silence (overhaul item 4)



class TestSettingsReadRacesTheAtomicWrite:
    """Reader retries past transient File.Replace locks and times out cleanly."""

    def test_a_locked_file_is_retried_then_raises(self, tmp_path, monkeypatch):
        from core import state_verifier

        target = tmp_path / "settings.json"
        target.write_text("{}", encoding="utf-8")

        calls = {"n": 0}
        real = Path.read_text

        def flaky(self, *args, **kwargs):
            if self == target:
                calls["n"] += 1
                if calls["n"] < 3:
                    raise PermissionError(13, "Permission denied")
            return real(self, *args, **kwargs)

        monkeypatch.setattr(Path, "read_text", flaky)
        assert state_verifier._read_past_a_replace(target) == "{}"
        assert calls["n"] == 3, "the read should have been retried, not passed through"

    def test_it_gives_up_rather_than_hanging(self, tmp_path, monkeypatch):
        target = tmp_path / "settings.json"
        target.write_text("{}", encoding="utf-8")

        from core import state_verifier

        monkeypatch.setattr(
            Path, "read_text",
            lambda self, *a, **k: (_ for _ in ()).throw(PermissionError(13, "denied")))
        with pytest.raises(PermissionError):
            state_verifier._read_past_a_replace(target, timeout=0.2)
