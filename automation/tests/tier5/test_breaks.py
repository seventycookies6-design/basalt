"""Tier 5: breaks."""

from __future__ import annotations
import re
from pathlib import Path
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR

# ============================== a break leaves the shield, and everything
# ============================== else, alone (F5)

# ===================== cycles keep their promise (overhaul item 7b)

class TestACycleDoesNotStallOnOpenApps:
    """
    3 x 25, Discord opened in the break: when the break ran out StartSprint
    put up the open-apps question and returned. Nothing was enforced until
    someone answered it, in a window that may be in the tray, although "Back
    to it" had already been announced.
    """

    TODAY_VM = Path(DESKTOP_DIR) / "ViewModels" / "TodayViewModel.cs"

    def _start(self) -> str:
        source = self.TODAY_VM.read_text(encoding="utf-8")
        return source.split("private void StartSprint()", 1)[1].split("\n    }\n", 1)[0]

    def test_the_real_rule_does_not_ask_mid_cycle(self):
        from core.model_probe import probe
        assert probe({"cmd": "cycle-open-apps", "planned": 3, "done": 1})["asks"] is False
        assert probe({"cmd": "cycle-open-apps", "planned": 0, "done": 0})["asks"] is True

class TestASleptThroughBreakNeverStartsASprint:
    """
    Lid closed during a cycle's break, opened the next morning: the first tick
    ended the break and started sprint 2, Sealed included, with nobody there.
    The restart path already refused this; the wake path did not.
    """

    TODAY_VM = Path(DESKTOP_DIR) / "ViewModels" / "TodayViewModel.cs"
    XAML = Path(DESKTOP_DIR) / "Views" / "TodayView.xaml"

    def _tick(self) -> str:
        source = self.TODAY_VM.read_text(encoding="utf-8")
        return source.split("private void OnBreakTick()", 1)[1].split("\n    }\n", 1)[0]

    def test_the_real_rule_pauses_a_late_cycle(self):
        from core.model_probe import probe
        late = probe({"cmd": "cycle-break-run-out", "planned": 3, "done": 1, "late_seconds": 9 * 3600})
        assert late["decision"] == "PauseCycle"
        on_time = probe({"cmd": "cycle-break-run-out", "planned": 3, "done": 1, "late_seconds": 1})
        assert on_time["decision"] == "StartNextSprint"

class TestANoteBeingTypedSurvivesTheNextSprint:
    """
    Sprint 1 of 3 ends, the break starts by itself, the note is half typed
    when the break runs out: BeginRunning hid the card and the text was gone.
    """

    TODAY_VM = Path(DESKTOP_DIR) / "ViewModels" / "TodayViewModel.cs"

    def test_the_real_rule_keeps_text_and_drops_blanks(self):
        from core.model_probe import probe
        assert probe({"cmd": "journal-kept", "visible": True, "typed": " wrote the intro "})["note"] == "wrote the intro"
        assert probe({"cmd": "journal-kept", "visible": True, "typed": "  "})["note"] is None
        assert probe({"cmd": "journal-kept", "visible": False, "typed": "stale"})["note"] is None
