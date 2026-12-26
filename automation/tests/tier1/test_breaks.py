"""Tier 1: breaks."""

from __future__ import annotations
import re
from pathlib import Path
import pytest
from config import SERVER_DIR
from ._helpers import BREAK_COPY_CASES, BREAK_COPY_MODEL, Cycle, Today, break_caption, break_minutes, break_panel_text, cycle_source, decide_break

class TestBreakLength:
    """F5: five minutes, and fifteen after every fourth completed sprint in a row."""

    def test_the_source_picks_the_long_break_on_every_fourth(self):
        """The mirror below is only worth anything if it matches this line."""
        source = cycle_source()
        assert "public const int LongBreakEvery = 4;" in source
        picker = source.split("public static int BreakMinutes(")[1].split(";")[0]
        assert "completedInARow > 0 && completedInARow % LongBreakEvery == 0" in picker, picker
        assert "? longMinutes : shortMinutes" in picker, picker
        assert "public const int DefaultShortBreakMinutes = 5;" in source
        assert "public const int DefaultLongBreakMinutes = 15;" in source

    def test_the_usual_break_is_the_short_one(self):
        assert break_minutes(1, 5, 15) == 5
        assert break_minutes(3, 5, 15) == 5

    def test_the_fourth_sprint_in_a_row_earns_the_long_break(self):
        assert break_minutes(4, 5, 15) == 15

    def test_and_every_fourth_after_that(self):
        assert break_minutes(8, 5, 15) == 15
        assert break_minutes(12, 5, 15) == 15
        assert break_minutes(9, 5, 15) == 5

    def test_a_run_of_none_earns_nothing_long(self):
        assert break_minutes(0, 5, 15) == 5, "zero % 4 is zero; that must not read as a fourth sprint"

    def test_both_lengths_come_from_settings(self):
        assert break_minutes(1, 3, 30) == 3
        assert break_minutes(4, 3, 30) == 30

class TestBreaksChangeNothingElse:
    """F5: momentum, the streak and the daily goal never hear about a break."""

    def test_starting_and_ending_a_break_moves_nothing(self):
        t = Today()
        t.start_sprint()
        t.end_sprint(completed=True)
        before = (t.momentum, t.goal_days)
        t.start_break()
        t.break_ran_out()
        assert (t.momentum, t.goal_days) == before

    def test_skipping_a_break_costs_nothing(self):
        t = Today()
        t.start_sprint()
        t.end_sprint(completed=True)
        before = (t.momentum, t.goal_days)
        t.skip_break()
        assert (t.momentum, t.goal_days) == before

    def test_nothing_is_enforced_while_a_break_runs(self):
        t = Today()
        t.start_sprint()
        assert t.enforcing
        t.end_sprint(completed=True)
        t.start_break()
        assert not t.enforcing, "the shield is down for the whole break"

class TestCycles:
    """F5: "3 × 45" runs sprint → break → sprint by itself."""

    def test_the_source_transitions_match_the_mirror(self):
        source = cycle_source()
        assert "public bool InCycle => SprintsPlanned > 1;" in source
        assert "public bool CycleFinished => InCycle && SprintsDone >= SprintsPlanned;" in source
        assert "public bool StartsNextSprint => InCycle && SprintsDone < SprintsPlanned;" in source
        assert "SprintsDone = SprintsDone + 1" in source, "a finished sprint counts towards the cycle"
        assert "public CycleState OnSprintAbandoned() => Nothing;" in source, \
            "an abandoned sprint must end the cycle outright, not shrink it"
        label = source.split("public string CycleLabel =>")[1].split(";")[0]
        assert '$"Sprint {SprintNumber} of {SprintsPlanned}"' in label, label

    def test_a_cycle_shows_which_sprint_is_running(self):
        t = Today(chooser=3)
        t.start_sprint()
        assert t.cycle.label == "Sprint 1 of 3"
        t.end_sprint(completed=True)
        assert t.cycle.label == "Sprint 2 of 3"

    def test_a_single_sprint_has_no_label(self):
        t = Today()
        t.start_sprint()
        assert t.cycle.label == ""

    def test_the_break_starts_itself_between_sprints(self):
        t = Today(chooser=3)
        t.start_sprint()
        t.end_sprint(completed=True)
        assert t.on_break, "a cycle should not need a click between its sprints"
        assert not t.enforcing

    def test_the_next_sprint_starts_when_the_break_runs_out(self):
        t = Today(chooser=3)
        t.start_sprint()
        t.end_sprint(completed=True)
        t.break_ran_out()
        assert t.sprints_run == 2
        assert t.enforcing

    def test_skipping_a_break_moves_straight_to_the_next_sprint(self):
        t = Today(chooser=2)
        t.start_sprint()
        t.end_sprint(completed=True)
        t.skip_break()
        assert t.sprints_run == 2, "skipping is free, and free does not mean the cycle stops"

    def test_the_cycle_stops_after_its_last_sprint(self):
        t = Today(chooser=2)
        t.start_sprint()
        t.end_sprint(completed=True)
        t.break_ran_out()
        t.end_sprint(completed=True)
        t.break_ran_out()
        assert t.sprints_run == 2, "a 2-sprint cycle must not run a third"
        assert t.cycle.label == ""

    def test_the_chooser_does_not_restart_the_count_mid_cycle(self):
        t = Today(chooser=3)
        t.start_sprint()
        t.end_sprint(completed=True)
        t.break_ran_out()
        assert t.cycle.done == 1 and t.cycle.planned == 3

    def test_a_cycle_abandoned_mid_sprint_stops_there(self):
        t = Today(chooser=3)
        t.start_sprint()
        t.end_sprint(completed=True)
        t.break_ran_out()
        t.end_sprint(completed=False)          # the second sprint is given up
        assert not t.cycle.in_cycle, "the rest of the cycle must not run on"
        assert not t.on_break and not t.offer_visible
        assert t.sprints_run == 2

    def test_abandoning_costs_that_sprint_and_no_more(self):
        """F2 decides the price once. The cycle does not add a second one."""
        t = Today(chooser=3)
        t.start_sprint()
        t.end_sprint(completed=False)
        assert t.momentum == -5, "one ended-early sprint, one decay"

    def test_the_fourth_sprint_of_a_cycle_earns_the_long_break(self):
        t = Today(chooser=4)
        t.start_sprint()
        for _ in range(3):
            t.end_sprint(completed=True)
            assert t.break_minutes_running == 5, "the first three breaks are the short one"
            t.break_ran_out()          # which starts the next sprint itself
        t.end_sprint(completed=True)
        assert t.in_a_row == 4
        assert break_minutes(t.in_a_row, t.short_break, t.long_break) == 15
        assert t.sprints_run == 4

# ================= cycles keep their promise (overhaul item 7b), real C#

class TestCyclePromises:
    """
    Three decisions a cycle makes without anyone pressing anything, run
    against the real CycleState, JournalNote and BreakCopy through ModelProbe.
    """

    @staticmethod
    def _probe(request):
        from core.model_probe import probe
        return probe(request)

    # ---- (1) the open-apps question is for a person who pressed Start

    @pytest.mark.parametrize("planned,done,asks", [
        (0, 0, True),      # a single sprint
        (1, 0, True),      # "1 sprint in a row" is a single sprint too
        (3, 0, True),      # the first sprint of a cycle: someone pressed Start
        (3, 1, False),     # mid-cycle: promised when the cycle began
        (3, 2, False),
        (3, 3, True),      # the cycle is finished; the next Start is a fresh one
        (4, 3, False),
    ])
    def test_start_asks_about_open_apps_only_outside_a_cycle(self, planned, done, asks):
        out = self._probe({"cmd": "cycle-open-apps", "planned": planned, "done": done, "phase": "Idle"})
        assert out["asks"] is asks

    def test_the_first_sprint_of_a_cycle_is_asked_about(self):
        """Nothing has run yet, so the cycle is not 'mid' anything."""
        out = self._probe({"cmd": "cycle-open-apps", "planned": 0, "done": 0, "phase": "Idle"})
        assert out["asks"] is True

    # ---- (2) a break seen late never starts a sprint

    def test_the_limit_is_two_minutes(self):
        out = self._probe({"cmd": "cycle-break-run-out", "planned": 3, "done": 1, "late_seconds": 0})
        assert out["limit_seconds"] == 120

    @pytest.mark.parametrize("late,decision", [
        (0, "StartNextSprint"),
        (1.5, "StartNextSprint"),          # an ordinary last tick
        (120, "StartNextSprint"),          # exactly at the limit still starts
        (121, "PauseCycle"),
        (8 * 3600, "PauseCycle"),          # the lid was closed overnight
    ])
    def test_a_cycles_break_seen_late_pauses_instead_of_starting(self, late, decision):
        out = self._probe({"cmd": "cycle-break-run-out", "planned": 3, "done": 1, "late_seconds": late})
        assert out["decision"] == decision

    @pytest.mark.parametrize("planned,done", [(0, 0), (1, 1), (3, 3)])
    @pytest.mark.parametrize("late", [0, 8 * 3600])
    def test_a_single_sprints_break_just_ends(self, planned, done, late):
        """Nothing was promised after it, so there is nothing to pause."""
        out = self._probe({"cmd": "cycle-break-run-out", "planned": planned, "done": done, "late_seconds": late})
        assert out["decision"] == "GoIdle"

    def test_the_last_break_of_a_cycle_starts_the_last_sprint_on_time(self):
        out = self._probe({"cmd": "cycle-break-run-out", "planned": 4, "done": 3, "late_seconds": 1})
        assert out["decision"] == "StartNextSprint"

    # ---- (3) a note being typed is kept when the card closes by itself

    @pytest.mark.parametrize("visible,typed,note", [
        (True, "Finished chapter 3", "Finished chapter 3"),
        (True, "  half a sent", "half a sent"),          # mid-word, trimmed, kept as it is
        (True, "", None),
        (True, "   ", None),                             # spaces are not a note
        (True, None, None),
        (False, "left over from an earlier card", None),   # no card, nothing to keep
    ])
    def test_what_was_typed_is_kept(self, visible, typed, note):
        out = self._probe({"cmd": "journal-kept", "visible": visible, "typed": typed})
        assert out["note"] == note

    def test_the_kept_note_says_so_calmly(self):
        toast = self._probe({"cmd": "journal-kept", "visible": True, "typed": "x"})["toast"]
        assert toast == "Your note was saved with the last sprint."
        assert "!" not in toast

    # ---- the paused cycle's words

    def test_the_paused_card_names_the_sprint_and_what_starting_does(self):
        out = self._probe({"cmd": "break-paused-copy", "label": "Sprint 2 of 3", "closes": True})
        assert out["title"] == "Cycle paused"
        assert out["text"] == ("The break ended a while ago, so sprint 2 of 3 was not started for you. "
                               "Start it when you are ready. Blocked apps that are open will be asked to close.")
        assert out["notice"] == "The break ended a while ago. Sprint 2 of 3 starts when you say so."
        assert out["status"] == "Cycle paused. Nothing is blocked."

    def test_at_soft_the_card_promises_no_close(self):
        out = self._probe({"cmd": "break-paused-copy", "label": "Sprint 2 of 3", "closes": False})
        assert "close" not in out["text"], "Soft closes nothing, so the card must not say it will"
        assert out["text"].endswith("Start it when you are ready.")

    def test_the_paused_copy_claims_nothing_it_cannot_know(self):
        """Basalt saw the break's end late; it does not know why."""
        out = self._probe({"cmd": "break-paused-copy", "label": "Sprint 2 of 3", "closes": True})
        for claim in ("asleep", "slept", "hibernat", "!"):
            assert claim not in out["text"] and claim not in out["notice"], claim
