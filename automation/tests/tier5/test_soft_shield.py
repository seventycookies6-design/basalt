"""Tier 5: soft shield."""

from __future__ import annotations
import re
from pathlib import Path
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR

# ==================== the Soft notice stays a notice (F7 / roadmap 1.7, #143)

# ============================ turned back, recorded and shown (1.0.10, spec 4.3)

# ============== "Allow 5 minutes" lasts five minutes (overhaul item 14)

class TestAllowFiveMinutesEnds:
    """
    The allowed app was remembered as an answered sighting, and a sighting is
    only cleared when the app leaves the foreground. So someone who pressed
    "Allow 5 minutes" and stayed in Discord was never asked again: the button
    bought the rest of the sprint. These run the real SoftOverlayPolicy.
    """

    def _run(self, steps):
        from core.model_probe import probe
        return probe({"cmd": "soft-sequence", "steps": steps})["results"]

    def test_the_notice_returns_when_the_five_minutes_are_up(self):
        results = self._run([
            {"op": "show", "app": "Discord", "at": 0},
            {"op": "allow", "app": "Discord", "at": 1},
            {"op": "show", "app": "Discord", "at": 3},
            {"op": "show", "app": "Discord", "at": 299},
            {"op": "show", "app": "Discord", "at": 301},
            {"op": "show", "app": "Discord", "at": 303},
            {"op": "tries"},
        ])
        assert results[0] is True
        assert results[2] is False and results[3] is False, "quiet inside the allowance"
        assert results[4] is True, (
            "the app never left the foreground, and the five minutes are over: "
            "the notice has to come back"
        )
        assert results[5] is False, "once, not on every two-second sweep"
        assert results[6] == 2, "the returning notice is the second try"

    def test_a_second_allowance_ends_too(self):
        results = self._run([
            {"op": "show", "app": "Discord", "at": 0},
            {"op": "allow", "app": "Discord", "at": 0},
            {"op": "show", "app": "Discord", "at": 300},
            {"op": "allow", "app": "Discord", "at": 310},
            {"op": "show", "app": "Discord", "at": 400},
            {"op": "show", "app": "Discord", "at": 610},
        ])
        assert results[2] is True
        assert results[4] is False
        assert results[5] is True

    def test_an_allowance_for_one_app_does_not_bring_back_another(self):
        results = self._run([
            {"op": "show", "app": "Discord", "at": 0},
            {"op": "allow", "app": "Discord", "at": 0},
            {"op": "show", "app": "Steam", "at": 10},
            {"op": "back", "app": "Steam", "at": 11},
            # The next two-second sweep, inside Back to work's quiet seconds,
            # is what remembers Steam as answered.
            {"op": "show", "app": "Steam", "at": 12},
            {"op": "show", "app": "Steam", "at": 20},
            {"op": "show", "app": "Steam", "at": 400},
        ])
        assert results[2] is True
        assert results[4] is False and results[5] is False and results[6] is False, (
            "Back to work is not an allowance: nothing returns while Steam stays in front"
        )

    def test_close_and_back_to_work_do_not_expire_in_place(self):
        results = self._run([
            {"op": "show", "app": "Discord", "at": 0},
            {"op": "close", "app": "Discord", "at": 0},
            {"op": "show", "app": "Discord", "at": 600},
        ])
        assert results[2] is False, "the app's own save prompt must not be covered again"

    def test_a_new_sprint_forgets_the_allowance(self):
        results = self._run([
            {"op": "show", "app": "Discord", "at": 0},
            {"op": "allow", "app": "Discord", "at": 0},
            {"op": "reset"},
            {"op": "show", "app": "Discord", "at": 5},
        ])
        assert results[3] is True
