"""Tier 5: blocking."""

from __future__ import annotations
import json
import re
import shutil
import subprocess
import time
from pathlib import Path
import psutil
import pytest
from core.installed_apps import STEAM_INSTALLED
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from core import state_verifier as verify
from ._helpers import DESKTOP

# ============================== blocklist is not enumerated across threads

class TestBlocklistThreadSafety:
    """
    The watcher ran on a timer thread and enumerated the same List<BlockedApp>
    the UI thread adds to and removes from. An enumeration racing a mutation
    throws "Collection was modified" from inside a timer callback.
    """

    @pytest.mark.ui
    def test_rapid_blocklist_edits_do_not_destabilise_the_app(self, fresh_app):
        """Churn the list while the watcher is running and confirm it survives."""
        fresh_app.navigate_to_tab("Today")
        fresh_app.start_sprint()          # watcher now enumerating every 2s
        time.sleep(1.0)

        fresh_app.navigate_to_tab("Blocked Apps")
        for index in range(3):
            fresh_app.add_blocked_app(f"churn-{index}")
            time.sleep(0.4)
        for index in range(3):
            fresh_app.remove_blocked_app(f"churn-{index}")
            time.sleep(0.4)

        assert fresh_app.current_page_title() == "Plans", "the app fell over"
        assert fresh_app.blocked_app_names() == [], fresh_app.blocked_app_names()

        fresh_app.navigate_to_tab("Today")
        fresh_app.stop_sprint()
        assert "early" in fresh_app.session_state().lower()

# ================================= the blocked-app list updates on screen

# ============================ sleep blocking actually blocks

# ============ blocking Steam left steamwebhelper running (F8, #58)

class TestEveryProcessOfAnAppIsBlocked:
    """
    A blocklist entry held one process name, so blocking Steam closed steam.exe
    and left steamwebhelper (the store and chat windows) running.
    """

    @staticmethod
    def read(*parts) -> str:
        return (Path(DESKTOP_DIR).joinpath(*parts)).read_text(encoding="utf-8")

    def test_older_settings_files_still_load(self):
        from core.model_probe import probe

        loaded = probe({
            "cmd": "update-settings",
            "settings": {
                "BlockedApps": [{"ProcessName": "steam", "DisplayName": "Steam"}],
            },
        })
        assert loaded["BlockedApps"][0]["ProcessName"] == "steam"
        assert loaded["BlockedApps"][0]["ExtraProcessNames"] == []

    @pytest.mark.ui
    @pytest.mark.skipif(not STEAM_INSTALLED, reason="the picker lists Steam only where it is installed")
    def test_a_firm_sprint_closes_steams_helper_too(self, fresh_app, tmp_path):
        import shutil
        import subprocess

        import psutil

        # A harmless stand-in: Windows' own ping, renamed to Steam's helper.
        helper = tmp_path / "steamwebhelper.exe"
        shutil.copy(Path(r"C:\Windows\System32\PING.EXE"), helper)
        proc = subprocess.Popen([str(helper), "-n", "600", "127.0.0.1"],
                                stdout=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            fresh_app.navigate_to_tab("Blocked Apps")
            fresh_app.set_text("AppSearchInput", "steam")
            time.sleep(0.6)
            fresh_app.click("PickApp_steam")
            time.sleep(0.8)

            fresh_app.navigate_to_tab("Today")
            fresh_app.select_shield("Firm")
            time.sleep(0.4)
            fresh_app.start_sprint()

            deadline = time.time() + 15
            while time.time() < deadline and psutil.pid_exists(proc.pid) and proc.poll() is None:
                time.sleep(0.5)
            assert proc.poll() is not None, "steamwebhelper kept running during a Firm sprint on Steam"
        finally:
            if proc.poll() is None:
                proc.kill()

# ================================== blocklist profiles must not break anything

# ============================== #289 — a sweep that outlives its sprint

@pytest.mark.ui
class TestBlockedAppsListKeepsItsViewport:
    """#377: profiles and websites consumed the default card's entire height.

    All five apps were saved, but the zero-height list exposed one stale UIA
    row and customers could not reach any of the apps they had added.
    """

    @pytest.mark.parametrize("compact", [False, True], ids=["default", "compact"])
    def test_the_fifth_app_can_be_seen_and_removed(self, fresh_app, compact):
        if compact:
            import ctypes

            scale = ctypes.windll.user32.GetDpiForWindow(fresh_app.window.handle) / 96
            fresh_app.window.wrapper_object().iface_transform.Resize(800 * scale, 540 * scale)
        fresh_app.navigate_to_tab("Blocked Apps")
        expected = {f"limit-probe-{index}" for index in range(5)}
        for process in sorted(expected):
            assert fresh_app.add_blocked_app(process), f"Add disabled for {process}"

        def saved_apps():
            return {app["ProcessName"] for app in verify.read_settings()["BlockedApps"]}

        assert saved_apps() == expected, "every distinct blocked app must be persisted"
        bounds = fresh_app.element("BlockedAppsList").rectangle()
        assert bounds.height() > 0 and bounds.width() > 0, "the blocked-app list has no viewport"
        assert len(fresh_app.blocked_app_names()) == 5

        # Since Plans (#433) the page is the one thing that scrolls; the
        # blocklist is open in it, and has no scroll of its own.
        scroll = fresh_app.element("PlansPageScroll").iface_scroll
        last_id = "RemoveApp_limit-probe-4"

        def reveal_last_app():
            button = fresh_app.element(last_id)
            if not scroll.CurrentVerticallyScrollable:
                assert fresh_app._is_on_screen(button), "nothing scrolls, yet the fifth row is clipped"
                return button
            # The picker can follow the apps when stacked, so the last app is
            # reached before the bottom of the whole page.
            for percent in range(0, 101, 5):
                scroll.SetScrollPercent(-1, percent)
                button = fresh_app.element(last_id)
                if fresh_app._is_on_screen(button):
                    return button
                time.sleep(0.1)
            pytest.fail("the fifth row is still clipped after scrolling")

        button = reveal_last_app()

        # Wheel input over a row must scroll back up the page, too. An inner
        # ListBox ScrollViewer can swallow it even when it cannot scroll. On
        # Plans (#433) the blocklist's name field is what sits above its apps
        # (Add by name moved below them).
        from pywinauto import mouse

        centre = button.rectangle().mid_point()
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline and not fresh_app._is_on_screen(fresh_app.element("ProfileNameInput")):
            mouse.scroll(coords=(centre.x, centre.y), wheel_dist=1)
        assert fresh_app._is_on_screen(fresh_app.element("ProfileNameInput")), "wheel input is trapped in the app list"

        button = reveal_last_app()
        # A real click proves reachability; Invoke can act on a clipped control.
        button.click_input()

        deadline = time.monotonic() + 5
        while time.monotonic() < deadline and saved_apps() != expected - {"limit-probe-4"}:
            time.sleep(0.1)
        assert saved_apps() == expected - {"limit-probe-4"}

class TestGamesAreBlockedByTheFolderTheyRunFrom:
    """
    Overhaul item 25. A blocklist entry matched by exe name only, so a game
    started from Steam or Epic under a name nobody had typed ran through a
    sprint, and the picker listed no Steam or Epic games (AppCatalog reads
    shortcuts and the uninstall list, where launcher games are not). Entries
    can now block by install folder. The rule and the parsers run in tier 1;
    this pins the settings file's compatibility and the blocker's restraint.
    """

    BLOCKER = (Path(DESKTOP_DIR) / "Services" / "AppBlockerService.cs").read_text(encoding="utf-8")
    PATHS = (Path(DESKTOP_DIR) / "Services" / "ProcessPaths.cs").read_text(encoding="utf-8")
    LIBRARIES = (Path(DESKTOP_DIR) / "Services" / "GameLibraryService.cs").read_text(encoding="utf-8")
    VM = (Path(DESKTOP_DIR) / "ViewModels" / "BlockedAppsViewModel.cs").read_text(encoding="utf-8")
    SETTINGS = (Path(DESKTOP_DIR) / "Models" / "AppSettings.cs").read_text(encoding="utf-8")

    # ------------------------------------------- the settings file

    OLD_FILE = {
        # As written before folder entries existed: no Folders, no Library.
        "Profiles": [{
            "Id": "a", "Name": "Default", "Sites": ["youtube.com"],
            "Apps": [
                {"Name": "Steam", "ProcessName": "steam", "ExtraProcessNames": ["steamwebhelper"],
                 "IconPath": None, "IsEnabled": True, "BlockCount": 4, "AddedUtc": "2026-09-01T10:00:00Z"},
                {"Name": "", "ProcessName": "discord", "IsEnabled": False},
            ],
        }],
        "ActiveProfileId": "a",
    }

    def test_a_settings_file_without_the_new_fields_still_loads(self):
        from core.model_probe import probe
        out = probe({"cmd": "folder-entry-settings", "settings": self.OLD_FILE})
        steam, discord = out["apps"]
        assert steam["name"] == "Steam" and steam["processes"] == ["steam", "steamwebhelper"]
        assert discord["name"] == "discord" and discord["processes"] == ["discord"]
        for app in (steam, discord):
            assert app["isFolderEntry"] is False and app["folders"] == [] and app["library"] is None
        assert steam["summary"] == "steam.exe, steamwebhelper.exe", "an ordinary app reads as it always did"
        saved = out["saved"]["Profiles"][0]
        assert [a["ProcessName"] for a in saved["Apps"]] == ["steam", "discord"]
        assert saved["Apps"][0]["BlockCount"] == 4 and saved["Apps"][1]["IsEnabled"] is False
        assert saved["Sites"] == ["youtube.com"]

    # ------------------------------------------------ the blocker

    def folder_target(self) -> str:
        return self.BLOCKER.split("private (BlockedApp App, string Display)? FolderTarget(", 1)[1].split(
            "\n    }", 1)[0]

    # --------------------------------------------- staying timid

    # ------------------------------------------------- the picker

