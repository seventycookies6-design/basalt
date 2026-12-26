"""Tier 5: tooling."""

from __future__ import annotations
import re
from pathlib import Path
import pytest
from config import APP_EXE, DESKTOP_DIR, SERVER_DIR, TEST_BLOCK_APP, WEBSITE_DIR
from tests._split_support import read_test_package, source_files

# ============================ issue hygiene check (#158)

# ================== what the first full UI-suite run taught us (#242-#245)

class TestTheUiSuiteCanObserveWhatItAsserts:
    """
    Four of the first full UI run's failures were the suite measuring itself
    rather than the product (#242, #243, #245). None of them could fail loudly:
    each looked exactly like a product bug. These are the source-level traps,
    so the same classes of mistake cannot come back quietly.
    """

    POLICY = Path(DESKTOP_DIR) / "Models" / "EndSprintPolicy.cs"
    CONTROLLER = Path(DESKTOP_DIR).parent / "automation" / "desktop" / "app_controller.py"
    TIER3 = Path(DESKTOP_DIR).parent / "automation" / "tests" / "tier3"

    def _short_seconds(self, name: str) -> float:
        source = self.POLICY.read_text(encoding="utf-8")
        match = re.search(
            name + r"\s*=>\s*UseShortTimers\s*\?\s*TimeSpan\.FromSeconds\((\d+(?:\.\d+)?)\)"
            r"\s*:\s*TimeSpan\.From(\w+)\((\d+(?:\.\d+)?)\)",
            source,
        )
        assert match, f"{name}'s short/real pair was not found; update this test"
        return float(match.group(1))

    def _real(self, name: str) -> tuple[str, float]:
        source = self.POLICY.read_text(encoding="utf-8")
        match = re.search(
            name + r"\s*=>\s*UseShortTimers\s*\?\s*TimeSpan\.FromSeconds\(\d+(?:\.\d+)?\)"
            r"\s*:\s*TimeSpan\.From(\w+)\((\d+(?:\.\d+)?)\)",
            source,
        )
        assert match, f"{name}'s short/real pair was not found; update this test"
        return match.group(1), float(match.group(2))

    # A UIA element lookup plus an IsEnabled read costs a second or more on
    # Today. #242's log showed End anyway unlocking 2.507 s after the panel
    # opened -- correct against a 2 s delay, and unobservable by the test that
    # was meant to catch it. Anything under this is a window the suite cannot
    # see into, so a test asserting on it is really asserting on its own speed.
    OBSERVABLE_SECONDS = 5.0

    @pytest.mark.parametrize("phantom_question", [False, True])
    def test_break_check_rejects_a_question_before_the_decoy_exists(
        self, monkeypatch, tmp_path, phantom_question,
    ):
        """#249: exercise the real UI test against a five-second sprint bench.

        A ten-second close grace cannot finish inside that sprint. The test
        must observe enforcement's warning, and must not silently answer an
        unexpected question on the first start. Only the UI/OS boundary is fake.
        """
        from types import SimpleNamespace
        from tests.tier3 import test_breaks_schedule as tier3

        clock = [0.0]
        monkeypatch.setattr(tier3, "time", SimpleNamespace(
            time=lambda: clock[0],
            sleep=lambda seconds: clock.__setitem__(0, clock[0] + seconds),
        ))
        state = {"next_started": None, "warned": False, "dead": False,
                 "question": phantom_question}
        decoy = SimpleNamespace(
            poll=lambda: 0 if state["dead"] else None,
            kill=lambda: state.update(dead=True),
        )

        def click(auto_id):
            if auto_id == "StartNextSprintButton":
                state["next_started"] = clock[0]
                state["question"] = True

        def answer_open_apps_question():
            asked = state["question"]
            state["question"] = False
            return asked

        def start_sprint(confirm_open_apps=True):
            if confirm_open_apps:
                answer_open_apps_question()

        def text_of(auto_id, **kwargs):
            if auto_id == "BreakPanelTitle":
                return "On a break"
            if auto_id == "ToastText" and clock[0] - state["next_started"] < 5:
                state["warned"] = True
                return "Blocked at shield Firm; closing in 10 s"
            return ""

        app = SimpleNamespace(
            navigate_to_tab=lambda tab: None,
            add_blocked_app=lambda name: True,
            select_shield=lambda shield: None,
            select_sprint_length=lambda minutes: None,
            start_sprint=start_sprint,
            exists=lambda auto_id, **kwargs: auto_id == "StartBreakButton",
            click=click,
            text_of=text_of,
            answer_open_apps_question=answer_open_apps_question,
        )
        test = tier3.TestBreaksAndCycles()
        monkeypatch.setattr(test, "_decoy", lambda path: decoy)
        if phantom_question:
            with pytest.raises(AssertionError, match="before.*decoy"):
                test.test_nothing_is_blocked_during_the_break(app, tmp_path)
        else:
            test.test_nothing_is_blocked_during_the_break(app, tmp_path)
            assert state["warned"], "check enforcement before the short sprint ends"

