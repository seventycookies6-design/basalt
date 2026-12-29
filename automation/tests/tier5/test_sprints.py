"""Tier 5: sprints."""

from __future__ import annotations
import re
import time
from pathlib import Path
import psutil
import pytest
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from core import state_verifier as verify
from ._helpers import DESKTOP

# ======================================= today's counters mean "today"

# ============ a sprint can't be escaped by closing Basalt (F3, #43)

class TestSprintSurvivesRestart:
    """
    A running sprint lived only in memory, so killing Basalt from Task
    Manager, a crash or a reboot ended it silently, even a Sealed one.
    """

    @staticmethod
    def today() -> str:
        return (Path(DESKTOP_DIR) / "ViewModels" / "TodayViewModel.cs").read_text(encoding="utf-8")

    @pytest.mark.ui
    def test_killing_flowshield_mid_sprint_does_not_end_a_sealed_sprint(self, logger):
        from desktop.app_controller import DesktopController

        first = DesktopController(logger)
        try:
            first.launch_app(clean_state=True)
            first.connect_window()
            time.sleep(1.0)
            first.navigate_to_tab("Blocked Apps")
            first.add_blocked_app(TEST_BLOCK_APP)
            first.navigate_to_tab("Today")
            first.select_shield("Sealed")
            time.sleep(0.5)
            first.start_sprint()
            time.sleep(2.0)
            saved = verify.read_settings()
            assert saved.get("ActiveSprint"), "the running sprint was not saved"
        finally:
            first.close_app()          # a hard kill, like ending it from Task Manager

        second = DesktopController(logger)
        try:
            second.launch_app(clean_state=False)
            second.connect_window()
            time.sleep(1.5)
            second.navigate_to_tab("Today")
            assert "resumed" in second.session_state().lower(), second.session_state()
            assert second.exists("StopSprintButton", timeout=3), "the sprint is not running after relaunch"

            second.navigate_to_tab("Blocked Apps")
            time.sleep(0.6)
            assert second.is_control_enabled("NewAppNameInput") is False, \
                "a resumed Sealed sprint must keep the blocklist locked"
            assert second.is_control_enabled("AddAppButton") is False
        finally:
            second.close_app()

# ============ a sprint couldn't be escaped by one click (F2, #47)

class TestNoOneClickEscape:
    """
    End sprint was one click at every shield level, and the tray's Quit exited
    instantly mid-sprint, so neither Firm nor Sealed actually held.
    """

    @staticmethod
    def read(*parts) -> str:
        return (Path(DESKTOP_DIR).joinpath(*parts)).read_text(encoding="utf-8")

    @pytest.mark.ui
    def test_closing_the_window_mid_firm_sprint_goes_through_the_flow(self, fresh_app):
        import psutil

        fresh_app.navigate_to_tab("Settings")
        fresh_app.set_toggle("MinimizeToTrayToggle", False)   # close really exits
        fresh_app.navigate_to_tab("Today")
        fresh_app.select_shield("Firm")
        time.sleep(0.4)
        fresh_app.start_sprint()
        fresh_app.wait_out_grace_period()

        fresh_app.window.close()                      # WM_CLOSE, like clicking X
        time.sleep(1.5)
        assert psutil.pid_exists(fresh_app.pid), "closing the window escaped a Firm sprint"
        assert fresh_app.exists("KeepGoingButton", timeout=3), "no end flow was shown"

        deadline = time.time() + 10
        while time.time() < deadline and not fresh_app.is_control_enabled("EndAnywayButton"):
            time.sleep(0.4)
        fresh_app.click("EndAnywayButton")

        deadline = time.time() + 10
        while time.time() < deadline and psutil.pid_exists(fresh_app.pid):
            time.sleep(0.4)
        assert not psutil.pid_exists(fresh_app.pid), "Basalt didn't quit after the sprint ended"

# ============ custom sprint lengths must be wired up (roadmap 2.3)

class TestCustomSprintLengthBehaviour:
    """
    Merge review of the first draft found: typing a value never saved it
    (only clicking the radio did), an out-of-range value silently kept the
    previous length, and Start stayed enabled. These drive the real window.
    """

    @pytest.mark.ui
    def test_typing_a_custom_length_sets_saves_and_validates(self, fresh_app):
        fresh_app.navigate_to_tab("Today")
        fresh_app.click("SprintLength_Custom")
        assert fresh_app.exists("CustomMinutesInput", timeout=3)

        fresh_app.set_text("CustomMinutesInput", "150")
        time.sleep(0.5)
        assert fresh_app.sprint_timer() == "150:00", "the typed length didn't become the sprint length"
        assert verify.read_settings().get("LastCustomSprintMinutes") == 150, \
            "the typed length was not saved"
        assert fresh_app.is_control_enabled("StartSprintButton")

        fresh_app.set_text("CustomMinutesInput", "300")
        time.sleep(0.5)
        assert fresh_app.exists("CustomMinutesError", timeout=3), "no message for an out-of-range value"
        assert fresh_app.sprint_timer() == "150:00", "an invalid value changed the sprint length"
        assert not fresh_app.is_control_enabled("StartSprintButton"), \
            "Start must be disabled while the custom value is invalid"
        assert verify.read_settings().get("LastCustomSprintMinutes") == 150

        fresh_app.set_text("CustomMinutesInput", "abc")
        time.sleep(0.5)
        assert fresh_app.exists("CustomMinutesError", timeout=3)
        assert not fresh_app.is_control_enabled("StartSprintButton")

        # A preset click leaves custom mode and takes over cleanly.
        fresh_app.click("SprintLength_25")
        time.sleep(0.5)
        assert fresh_app.sprint_timer() == "25:00"
        assert not fresh_app.exists("CustomMinutesInput", timeout=1)
        assert fresh_app.is_control_enabled("StartSprintButton")

# ============ the per-app switch must not unlock a Sealed blocklist (roadmap 2.4)

# ============================ sprint summary card (F12)

# ============================ sprint intention (F13)

# ============ #284 — the lock screen waits for a resumed sprint or break

# ========== the open-apps question has a way back (overhaul item 7a)

class TestTheOpenAppsQuestionHasAWayBack:
    """
    Pressing Start with a blocked app open put up a question with two answers,
    "Close them now" and "Start anyway", and both started the sprint. Start,
    Set up and the plan field were hidden behind it, so the only way out of a
    press made by mistake was to start a sprint and then cancel it.
    """

    VM = Path(DESKTOP_DIR) / "ViewModels" / "TodayViewModel.cs"
    XAML = Path(DESKTOP_DIR) / "Views" / "TodayView.xaml"
    TARGET = "flowshield-test-target"

    def _panel(self) -> str:
        xaml = self.XAML.read_text(encoding="utf-8")
        return xaml.split("What is already open, before the shield goes up", 1)[1] \
                   .split("sprint summary (F12)", 1)[0]

    def _button(self, automation_id: str) -> str:
        panel = self._panel()
        at = panel.index(f'AutomationProperties.AutomationId="{automation_id}"')
        return panel[panel.rindex("<Button", 0, at):panel.index("/>", at)]

    def _decoy(self, tmp_path):
        import os
        import shutil
        import subprocess
        exe = tmp_path / f"{self.TARGET}.exe"
        shutil.copy2(Path(os.environ["WINDIR"]) / "System32" / "PING.EXE", exe)
        return subprocess.Popen(
            [str(exe), "-n", "300", "127.0.0.1"],
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

    def _ask(self, app, tmp_path):
        process = self._decoy(tmp_path)
        app.navigate_to_tab("Blocked Apps")
        assert app.add_blocked_app(self.TARGET)
        time.sleep(0.6)
        app.navigate_to_tab("Today")
        app.choose("Shield_Firm")
        time.sleep(0.4)
        app.start_sprint(confirm_open_apps=False)
        assert app.exists("RunningAppsTitle", timeout=5)
        return process

    @pytest.mark.ui
    def test_not_now_goes_back_to_ready_and_start_asks_again(self, fresh_app, tmp_path):
        process = self._ask(fresh_app, tmp_path)
        try:
            fresh_app.click("NotNowButton")
            assert fresh_app.exists("StartSprintButton", timeout=5), "Start must be back"
            assert not fresh_app.exists("RunningAppsTitle", timeout=1)
            assert not fresh_app.exists("StopSprintButton", timeout=1), "no sprint may have started"
            assert not verify.read_settings().get("ActiveSprint"), "nothing was saved as running"
            assert process.poll() is None, "Not now must not close the open app"

            # Asked again on the next press, and the answer still starts it.
            fresh_app.start_sprint(confirm_open_apps=False)
            assert fresh_app.exists("RunningAppsTitle", timeout=5), (
                "the second press started without asking"
            )
            fresh_app.click("StartAnywayButton")
            assert fresh_app.exists("StopSprintButton", timeout=5)
        finally:
            if process.poll() is None:
                process.kill()

    @pytest.mark.ui
    def test_escape_is_not_now(self, fresh_app, tmp_path):
        process = self._ask(fresh_app, tmp_path)
        try:
            fresh_app.window.set_focus()
            fresh_app.window.type_keys("{ESC}")
            assert fresh_app.exists("StartSprintButton", timeout=5), "Escape must go back to ready"
            assert not fresh_app.exists("RunningAppsTitle", timeout=1)
            assert not fresh_app.exists("StopSprintButton", timeout=1)
            assert process.poll() is None
        finally:
            if process.poll() is None:
                process.kill()

# ============ sprint time ignores PC clock changes (overhaul item 8)

class TestThePcClockCannotMoveASprint:
    """
    Elapsed time was DateTime.UtcNow minus the start. Forty minutes into a
    Sealed sprint, setting the clock back an hour made it negative, which read
    as "inside the grace period": Cancel sprint, one click, no wait, no phrase,
    no record. Setting it forward past halfway finished the sprint with full
    momentum, the goal's minutes and a streak day.
    """

    VM = DESKTOP / "ViewModels" / "TodayViewModel.cs"
    CLOCK = DESKTOP / "Models" / "SprintClock.cs"

    @staticmethod
    def _code(source: str) -> str:
        return re.sub(r"(^|\s)//[^\n]*", r"\1", source)

    def _member(self, marker: str) -> str:
        source = self._code(self.VM.read_text(encoding="utf-8"))
        start = source.index(marker)
        opening = source.index("{", start)
        depth = 0
        for index in range(opening, len(source)):
            depth += source[index] == "{"
            depth -= source[index] == "}"
            if depth == 0:
                return source[opening + 1:index]
        raise AssertionError(marker)

    def test_setting_the_clock_back_does_not_reopen_cancel(self):
        from core.model_probe import probe
        read = probe({"cmd": "sprint-clock", "minutes": 60, "shield": "Sealed",
                      "start": {"wall": 0, "mono": 100},
                      "reads": [{"wall": 2400 - 3600, "mono": 2500}]})["reads"][0]
        assert read["elapsed"] == 2400
        assert read["flow"] == "Sealed"

    def test_setting_the_clock_forward_does_not_finish_the_sprint(self):
        from core.model_probe import probe
        read = probe({"cmd": "sprint-clock", "minutes": 90, "shield": "Sealed",
                      "start": {"wall": 0, "mono": 100},
                      "reads": [{"wall": 2760 + 7200, "mono": 2860}]})["reads"][0]
        assert read["over"] is False and read["remaining"] == 2640

# ===== a Sealed exit that costs something, said up front (overhaul item 22)

class TestSealedExitCostsSomething:
    """
    Sealed's exit was a 30-second wait and the phrase "end my sprint", printed
    in the panel it was typed into: the same speed bump every time, and one
    paste long. The sentence is now new each time and has to be typed, the
    wait grows with early ends, and Today says so before Start.
    """

    VM = DESKTOP / "ViewModels" / "TodayViewModel.cs"
    XAML = DESKTOP / "Views" / "TodayView.xaml"
    CODE_BEHIND = DESKTOP / "Views" / "TodayView.xaml.cs"
    POLICY = DESKTOP / "Models" / "EndSprintPolicy.cs"
    DRIVER = Path(DESKTOP_DIR).parent / "automation" / "desktop" / "app_controller.py"

    def _element(self, automation_id: str, tag: str) -> str:
        xaml = self.XAML.read_text(encoding="utf-8")
        at = xaml.index(f'AutomationProperties.AutomationId="{automation_id}"')
        return xaml[xaml.rindex(f"<{tag}", 0, at):xaml.index("/>", at)]

    # ---- (a) a new sentence, typed

    def test_the_real_sentence_and_matching(self):
        from core.model_probe import probe
        first, second = probe({"cmd": "sealed-sentence", "seed": 3, "count": 2})["sentences"]
        assert first != second and len(first.split()) == 8
        assert probe({"cmd": "phrase-matches", "typed": first.upper(), "phrase": first})["matches"] is True
        assert probe({"cmd": "phrase-matches", "typed": first, "phrase": second})["matches"] is False, (
            "the sentence from last time must not confirm this time"
        )
        assert probe({"cmd": "phrase-matches", "typed": "end my sprint", "phrase": first})["matches"] is False

    # ---- (b) the wait grows

    def test_the_real_wait_grows_and_is_capped(self):
        from core.model_probe import probe
        waits = [probe({"cmd": "sealed-wait", "ended_early": n})["seconds"] for n in range(6)]
        assert waits == [30, 60, 120, 240, 300, 300]

    # ---- (c) said before Start

    # ---- (d) the UI driver reads the sentence

    @pytest.mark.ui
    def test_sealed_shows_a_new_sentence_each_time_and_refuses_paste(self, fresh_app):
        import subprocess

        fresh_app.navigate_to_tab("Today")
        fresh_app.select_shield("Sealed")
        time.sleep(0.4)
        cost = fresh_app.text_of("SealedCostText")
        assert "typed sentence" in cost and "-second wait" in cost, cost

        fresh_app.start_sprint()
        fresh_app.wait_out_grace_period()

        fresh_app.click("StopSprintButton")
        first = fresh_app.end_phrase()
        assert len(first.split()) == 8, first
        fresh_app.click("KeepGoingButton")
        time.sleep(0.5)

        fresh_app.click("StopSprintButton")
        second = fresh_app.end_phrase()
        assert second != first, "the sentence must be new each time the panel opens"

        # Paste it instead of typing it: nothing may land in the box.
        subprocess.run(["clip"], input=second, text=True, check=True)
        box = fresh_app.element("EndPhraseInput", control_type="Edit")
        box.click_input()
        box.type_keys("^v", pause=0.05)
        time.sleep(0.4)
        assert fresh_app.text_of("EndPhraseInput") == "", "Ctrl+V pasted the sentence"
        box.type_keys("+{INSERT}", pause=0.05)
        time.sleep(0.4)
        assert fresh_app.text_of("EndPhraseInput") == "", "Shift+Insert pasted the sentence"

        # Typed, it confirms once the wait is over.
        box.type_keys(second, with_spaces=True, pause=0.01)
        fresh_app.wait_until_control_enabled("EndAnywayButton", timeout=25)
        fresh_app.click("EndAnywayButton")
        time.sleep(1.0)
        assert "early" in fresh_app.session_state().lower()

# ===== "Not now" gives the break back (overhaul review of item 7a)

