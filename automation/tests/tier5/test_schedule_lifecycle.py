"""Tier 5: schedule lifecycle."""

from __future__ import annotations
import re
import time
from html.parser import HTMLParser
from pathlib import Path
import pytest
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from tests._split_support import all_test_sources, report_key

class TestSchedulePageNamesAndLabels:
    """
    After the PR A review: template names are unique because the page's
    AutomationIds are built from them, the range labels come from the constants
    Save checks, and the active-profile chip has an id no profile name can
    produce. The report's tier table must also know about the probe tests.
    """

    VM = Path(DESKTOP_DIR) / "ViewModels" / "ScheduleViewModel.cs"
    XAML = Path(DESKTOP_DIR) / "Views" / "ScheduleView.xaml"

    def test_every_tier_file_has_a_row_in_the_report(self):
        """make_report.py counts tests per tier by filename; a file with no row leaves the rows short of the total."""
        root = Path(DESKTOP_DIR).parent
        report = (root / "automation" / "make_report.py").read_text(encoding="utf-8")
        for path in all_test_sources(root / "automation" / "tests"):
            assert f'"{report_key(path)}":' in report, f"{path.name} has no tier row in make_report.py"

# ===================== scheduled sprints start through Start's gates (F6, PR C)

# ===================== F6's chip row moved Today's controls (PR C regressions)

class TestTodayGrewARowAndItsControlsStayReachable:
    """
    PR C's row of template chips made Today's idle page about 56 px taller.
    Two things that had been clear of each other at the default window height
    then overlapped, and two tier 3 tests that pass on main failed on the
    branch alone (test_sealed_locks_the_profile_switcher and
    test_cancelling_a_sprint_clears_the_intention_input):

    - the toast ("Profile "School" added, starting from...") lay over the
      Sealed chip of the shield picker for its four seconds, and an opaque
      Border takes the click, so the sprint started at the default shield
      (Firm) and the switcher stayed enabled;
    - with the page scrolled down to the intention field, Start collapsed the
      chips and itself, the page kept its scroll offset, and the ring with its
      Cancel button slid up under the page header, where no click could reach
      them: the cancel never happened and the intention was never cleared.

    Neither is a test problem. A notice must never take a click meant for the
    page, and a sprint that has just started must show its countdown and the
    way to end it.
    """

    WINDOW_XAML = Path(DESKTOP_DIR) / "MainWindow.xaml"
    TODAY_XAML = Path(DESKTOP_DIR) / "Views" / "TodayView.xaml"
    TODAY_CS = Path(DESKTOP_DIR) / "Views" / "TodayView.xaml.cs"

    @pytest.mark.ui
    def test_sealed_can_be_picked_while_the_profile_toast_is_up(self, fresh_app):
        fresh_app.navigate_to_tab("Blocked Apps")
        fresh_app.new_profile("School")          # "Profile "School" added..." for four seconds
        fresh_app.navigate_to_tab("Today")
        assert fresh_app.toast_text(timeout=1.0), "the toast is not up, so this proves nothing"
        fresh_app.select_shield("Sealed")
        assert fresh_app.is_selected("Shield_Sealed"), "the toast took the click meant for the shield picker"

    @pytest.mark.ui
    def test_starting_from_the_intention_field_leaves_the_countdown_and_cancel_in_view(self, fresh_app):
        fresh_app.navigate_to_tab("Today")
        # The field is below the fold at the default height, so this scrolls the page down.
        fresh_app.set_text("IntentionInput", "write the report")
        fresh_app.start_sprint()
        time.sleep(1.0)
        assert fresh_app.is_on_screen("SprintTimerText"), \
            "the countdown was left scrolled up under the page header"
        fresh_app.cancel_sprint()
        time.sleep(0.8)
        assert "canceled" in fresh_app.session_state().lower(), \
            "Cancel sprint could not be clicked where it was left"

# ============================ the taskbar Jump List starts like the tray (1.0.10, 5)

# ================================ Delete everything clears the Jump List (#311)

# ==================== the scheduler's tick is not starved at Background priority (#316)

# ==================== the sprint clock is not starved at Background priority (#319)

# ============ Delete everything must not restart the free trial (1.0.11 VM run)

