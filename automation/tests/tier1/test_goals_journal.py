# Split by tools/split_tests.py; edit this area directly after merge.
"""Tier 1: goals journal."""

from __future__ import annotations
from datetime import date, timedelta
from datetime import date
from pathlib import Path
import pytest
from config import SERVER_DIR
from core.model_probe import probe
from ._helpers import DAY, GOAL_MINUTES, GOAL_SPRINTS, Goal, defuse, escape_csv, escape_markdown, suggested_name



class TestDailyGoalProgress:
    """F15: progress counts the right thing for each kind of goal."""

    def test_no_goal_means_no_progress_and_no_bar(self):
        g = Goal(sessions=[(DAY, 50, True)])
        assert not g.is_set()
        assert g.progress_on(DAY) == (0, 0)

    def test_a_zero_target_is_not_a_goal(self):
        g = Goal(kind=GOAL_MINUTES, target=0)
        assert not g.is_set(), "a kind without a target must not switch the feature on"

    def test_minutes_count_time_actually_focused(self):
        g = Goal(GOAL_MINUTES, 90, [(DAY, 25, True), (DAY, 20, False)])
        assert g.progress_on(DAY) == (45, 90)

    def test_minutes_include_a_sprint_ended_early(self):
        g = Goal(GOAL_MINUTES, 30, [(DAY, 30, False)])
        assert g.met_on(DAY), "those minutes happened, even though the sprint was abandoned"

    def test_sprints_count_completed_ones_only(self):
        g = Goal(GOAL_SPRINTS, 2, [(DAY, 25, True), (DAY, 25, False)])
        assert g.progress_on(DAY) == (1, 2)
        assert not g.met_on(DAY)

    def test_overshooting_still_counts_as_met(self):
        g = Goal(GOAL_SPRINTS, 2, [(DAY, 25, True)] * 5)
        assert g.met_on(DAY)

    def test_yesterdays_sessions_do_not_count_towards_today(self):
        g = Goal(GOAL_SPRINTS, 1, [(DAY - timedelta(days=1), 25, True)])
        assert not g.met_on(DAY)


class TestDailyGoalSkips:
    """F15: a planned day off, at most once in any seven days."""

    def test_one_skip_is_allowed(self):
        g = Goal(GOAL_SPRINTS, 2)
        assert g.can_skip(DAY)

    def test_a_second_skip_in_the_same_week_is_refused(self):
        g = Goal(GOAL_SPRINTS, 2, skips=[DAY - timedelta(days=2)])
        assert not g.can_skip(DAY), "the allowance is one in seven days"

    def test_the_window_is_rolling_not_a_calendar_week(self):
        g = Goal(GOAL_SPRINTS, 2, skips=[DAY - timedelta(days=6)])
        assert not g.can_skip(DAY), "six days ago is still inside the seven-day window"
        g2 = Goal(GOAL_SPRINTS, 2, skips=[DAY - timedelta(days=7)])
        assert g2.can_skip(DAY), "seven days ago has left the window"

    def test_a_day_cannot_be_skipped_twice(self):
        g = Goal(GOAL_SPRINTS, 2, skips=[DAY])
        assert not g.can_skip(DAY)

    def test_skipping_needs_a_goal(self):
        g = Goal()
        assert not g.can_skip(DAY), "a day off is meaningless without a goal to miss"


class TestDailyGoalStreak:
    """
    F15: the streak counts days that met the goal, and settles without a sprint.

    Overhaul item 6 changed what a starting point means here. `settled` is the
    last day Basalt looked at while that day was still open, so it is owed a
    verdict the next day; `met_day=` that same day says it had already counted.
    Five of these tests used to start from "settled yesterday, streak 3" with
    nothing recorded for yesterday and still expect the streak to carry on,
    which is the bug: yesterday was never judged. They now say yesterday
    counted (`met_day`), and the cases where it did not are below and in
    TestTheStreakBreaksOnAMissedDay.
    """

    YESTERDAY = DAY - timedelta(days=1)

    def test_meeting_the_goal_counts_the_day(self):
        g = Goal(GOAL_SPRINTS, 1, [(DAY, 25, True)],
                 settled=self.YESTERDAY, met_day=self.YESTERDAY, streak=3)
        g.settle(DAY)
        assert g.streak == 4

    def test_falling_short_does_not_count_today_but_does_not_break_it_either(self):
        g = Goal(GOAL_SPRINTS, 3, [(DAY, 25, True)],
                 settled=self.YESTERDAY, met_day=self.YESTERDAY, streak=3)
        g.settle(DAY)
        assert g.streak == 3, "today is not over; a short day so far must not break the streak"

    def test_a_day_basalt_was_open_on_with_no_sprint_breaks_the_streak(self):
        """Item 6: settled yesterday, nothing done yesterday. Yesterday is judged, not skipped over."""
        g = Goal(GOAL_SPRINTS, 1, [], settled=self.YESTERDAY,
                 met_day=DAY - timedelta(days=2), streak=5)
        g.settle(DAY)
        assert g.streak == 0

    def test_a_day_is_not_judged_while_its_last_sprint_is_still_running(self):
        """A sprint begun at 11:50pm is still running at midnight; the day it began is not over."""
        g = Goal(sessions=[], settled=self.YESTERDAY, met_day=DAY - timedelta(days=2),
                 streak=5, running_from=self.YESTERDAY)
        g.settle(DAY)
        assert g.streak == 5 and g.settled == self.YESTERDAY, "nothing is decided mid-sprint"
        g.sessions.append((self.YESTERDAY, 25, True))
        g.running_from = None
        g.settle(DAY)
        assert g.streak == 6, "the sprint counts for the day it started on"
        assert g.settled == DAY

    def test_a_missed_yesterday_breaks_the_streak_with_no_sprint_to_notice(self):
        g = Goal(GOAL_SPRINTS, 1, [], settled=DAY - timedelta(days=3), streak=9)
        g.settle(DAY)
        assert g.streak == 0, "the whole point of settling: nothing ran on those days"

    def test_a_skipped_day_holds_the_streak_without_adding_to_it(self):
        g = Goal(GOAL_SPRINTS, 1, [], skips=[DAY - timedelta(days=1)],
                 settled=DAY - timedelta(days=2), met_day=DAY - timedelta(days=2), streak=5)
        g.settle(DAY)
        assert g.streak == 5, "a day off keeps the streak; it is not a day of focus"

    def test_a_skip_wins_over_a_stray_sprint_on_the_same_day(self):
        g = Goal(GOAL_SPRINTS, 1, [(DAY, 25, True)], skips=[DAY])
        assert g.judge(DAY) == "skipped", \
            "otherwise a two-minute sprint on a rest day spends the skip for nothing"

    def test_settling_twice_changes_nothing(self):
        g = Goal(GOAL_SPRINTS, 1, [(DAY, 25, True)],
                 settled=self.YESTERDAY, met_day=self.YESTERDAY, streak=2)
        g.settle(DAY)
        first = g.streak
        assert first == 3
        g.settle(DAY)
        assert g.streak == first, "settle runs on launch, at midnight and after every sprint"

    def test_a_clock_moved_backwards_does_not_walk_backwards(self):
        g = Goal(GOAL_SPRINTS, 1, [], settled=DAY, streak=4)
        g.settle(DAY - timedelta(days=3))
        assert g.streak == 4, "a corrected clock must not silently destroy a streak"

    def test_without_a_goal_the_old_rule_still_applies(self):
        g = Goal(sessions=[(DAY, 5, True)],
                 settled=self.YESTERDAY, met_day=self.YESTERDAY, streak=2)
        g.settle(DAY)
        assert g.streak == 3, "no goal set: any completed sprint counts the day, as before"

    def test_without_a_goal_a_missed_day_still_breaks_it(self):
        g = Goal(sessions=[], settled=DAY - timedelta(days=2), streak=6)
        g.settle(DAY)
        assert g.streak == 0

    def test_a_day_already_settled_can_still_be_counted_when_the_goal_lands(self):
        """
        #194: RefreshStats settles today at launch, before the day's first
        sprint. Meeting the goal afterwards has to count that day.
        """
        g = Goal(GOAL_SPRINTS, 1, [], settled=DAY, streak=5)
        g.settle(DAY)                              # launch: nothing yet
        assert g.streak == 5
        g.sessions.append((DAY, 25, True))         # the day's sprint completes
        g.settle(DAY)
        assert g.streak == 6, "a settled day must still be able to join the streak"

    def test_a_day_is_counted_once_however_many_sprints_it_takes(self):
        g = Goal(GOAL_SPRINTS, 1, [(DAY, 25, True)], settled=DAY, streak=5)
        for _ in range(4):
            g.settle(DAY)
            g.sessions.append((DAY, 25, True))
        assert g.streak == 6, "the streak counts days, not sprints"

    def test_note_progress_reports_the_one_moment_the_goal_lands(self):
        g = Goal(GOAL_SPRINTS, 2, [(DAY, 25, True)], settled=DAY, streak=0)
        assert g.note_progress(DAY) is False, "one of two sprints is not a met goal"
        g.sessions.append((DAY, 25, True))
        assert g.note_progress(DAY) is True, "the toast fires on the sprint that meets it"
        g.sessions.append((DAY, 25, True))
        assert g.note_progress(DAY) is False, "and not again on every later sprint"
        assert g.streak == 1

    def test_a_first_run_takes_the_existing_streak_as_given(self):
        g = Goal(GOAL_SPRINTS, 1, [], streak=11, settled=None)
        g.settle(DAY)
        assert g.streak == 11, "an upgrade must not recompute history that is not in Sessions"
        assert g.settled == DAY


class TestTheStreakBreaksOnAMissedDay:
    """
    Overhaul item 6, against the real DailyGoal.Settle (ModelProbe).

    The bug: Settle recorded "settled through today" on every launch and then
    began its next walk on the day after, so the day it had only seen open was
    never judged. Basalt starts with Windows, which made that every ordinary
    missed day: streak 5 on Monday, nothing on Tuesday, still 5 on Wednesday
    and 6 after Wednesday's sprint. A streak that only grows is not a streak.

    Each test drives the rule the way the app does: "settle" is a launch, a
    midnight rollover or any refresh; "sprint" records one; "note" is the call
    a completed sprint makes; "restart" writes the settings out and reads them
    back. Days are local calendar days, built inside the probe, so the answers
    do not depend on this PC's time zone.
    """

    MON, TUE, WED, THU, FRI, SAT, SUN = (f"2026-09-{d}" for d in range(14, 21))
    NEXT_MON = "2026-09-21"

    @staticmethod
    def run(steps, **settings):
        return probe({"cmd": "streak-steps", "settings": settings, "steps": steps})

    @classmethod
    def five_through(cls, day):
        """A streak of 5 whose last counted day is `day`, as the app leaves it that evening."""
        stamp = f"{day}T00:00:00"
        return {"CurrentStreak": 5, "StreakSettledDayLocal": stamp, "GoalMetDayLocal": stamp}

    # ------------------------------------------------- the reported sequence

    def test_a_day_with_basalt_running_and_no_sprint_breaks_the_streak(self):
        answer = self.run([
            {"op": "settle", "day": self.TUE},      # Tuesday: starts with Windows, no sprint
            {"op": "settle", "day": self.TUE},      # ...and is looked at again that evening
            {"op": "settle", "day": self.WED},      # Wednesday morning
        ], **self.five_through(self.MON))
        assert answer["streak"] == [5, 5, 0], \
            "Tuesday is open while it lasts, and missed once it is over"
        assert answer["settled"] == self.WED

    def test_the_next_sprint_starts_again_from_one(self):
        answer = self.run([
            {"op": "settle", "day": self.TUE},
            {"op": "settle", "day": self.WED},
            {"op": "sprint", "day": self.WED},
            {"op": "note", "day": self.WED},
        ], **self.five_through(self.MON))
        assert answer["final"] == 1, "it was reading 6 here"

    def test_it_breaks_across_a_restart_too(self):
        answer = self.run([
            {"op": "settle", "day": self.TUE},
            {"op": "restart"},
            {"op": "settle", "day": self.TUE},
            {"op": "restart"},
            {"op": "settle", "day": self.WED},
        ], **self.five_through(self.MON))
        assert answer["final"] == 0

    def test_a_missed_day_is_noticed_without_basalt_running_on_it(self):
        """The PC was off on Tuesday: the walk goes from Monday straight to Wednesday."""
        answer = self.run([{"op": "settle", "day": self.WED}], **self.five_through(self.MON))
        assert answer["final"] == 0

    def test_the_last_day_before_time_away_is_judged(self):
        """
        The same gap from the other side: open on Monday with no sprint, then
        away. Monday used to be the day the walk stepped over.
        """
        answer = self.run([
            {"op": "settle", "day": self.MON},
            {"op": "settle", "day": self.MON},
        ], **self.five_through("2026-09-13"))
        assert answer["final"] == 5, "Monday is still open"
        answer = self.run([
            {"op": "settle", "day": self.MON},
            {"op": "sprint", "day": self.FRI},
            {"op": "settle", "day": self.FRI},
        ], **self.five_through("2026-09-13"))
        assert answer["streak"] == [5, 5, 1]

    # ----------------------------------------------------- several missed days

    def test_several_missed_days_end_it_once_and_today_can_start_a_new_one(self):
        answer = self.run([
            {"op": "settle", "day": self.TUE},
            {"op": "settle", "day": self.WED},
            {"op": "settle", "day": self.THU},
            {"op": "settle", "day": self.SAT},      # Friday with the PC off
            {"op": "sprint", "day": self.SAT},
            {"op": "note", "day": self.SAT},
        ], **self.five_through(self.MON))
        assert answer["streak"] == [5, 0, 0, 0, 0, 1]

    def test_a_good_day_in_the_middle_of_missed_ones_counts_from_there(self):
        """Tuesday missed, Wednesday and Thursday done, all read for the first time on Friday."""
        answer = self.run([
            {"op": "sprint", "day": self.WED},
            {"op": "sprint", "day": self.THU},
            {"op": "settle", "day": self.FRI},
        ], **self.five_through(self.MON))
        assert answer["final"] == 2, "Tuesday ends the 5; Wednesday and Thursday make 2"

    # --------------------------------------------------- a day that met the goal

    def test_a_day_that_met_the_goal_carries_the_streak_on(self):
        goal = {"DailyGoalKind": 2, "DailyGoalTarget": 2}      # two sprints a day
        answer = self.run([
            {"op": "settle", "day": self.TUE},
            {"op": "sprint", "day": self.TUE},
            {"op": "note", "day": self.TUE},
            {"op": "sprint", "day": self.TUE},
            {"op": "note", "day": self.TUE},
            {"op": "settle", "day": self.WED},
        ], **self.five_through(self.MON), **goal)
        assert answer["streak"] == [5, 5, 5, 5, 6, 6]
        assert answer["changed"][4] is True, "the sprint that meets the goal is the one that counts the day"

    def test_a_day_that_fell_short_of_the_goal_breaks_it(self):
        goal = {"DailyGoalKind": 2, "DailyGoalTarget": 2}
        answer = self.run([
            {"op": "settle", "day": self.TUE},
            {"op": "sprint", "day": self.TUE},
            {"op": "note", "day": self.TUE},
            {"op": "settle", "day": self.WED},
        ], **self.five_through(self.MON), **goal)
        assert answer["streak"] == [5, 5, 5, 0], "one sprint of two is a missed day once it is over"

    def test_a_minutes_goal_counts_minutes_from_a_sprint_ended_early(self):
        goal = {"DailyGoalKind": 1, "DailyGoalTarget": 30}
        answer = self.run([
            {"op": "sprint", "day": self.TUE, "minutes": 31, "completed": False},
            {"op": "settle", "day": self.TUE},
            {"op": "settle", "day": self.WED},
        ], **self.five_through(self.MON), **goal)
        assert answer["final"] == 6

    def test_a_counted_day_is_counted_once_however_often_it_is_looked_at(self):
        steps = [{"op": "sprint", "day": self.TUE}, {"op": "note", "day": self.TUE}]
        steps += [{"op": "settle", "day": self.TUE}] * 3
        steps += [{"op": "restart"}, {"op": "settle", "day": self.WED}, {"op": "settle", "day": self.WED}]
        answer = self.run(steps, **self.five_through(self.MON))
        assert answer["final"] == 6, "once while it was open, and not again when it closed"

    def test_a_goal_raised_overnight_does_not_take_back_a_day_that_counted(self):
        answer = self.run([
            {"op": "goal", "kind": "Sprints", "target": 1},
            {"op": "sprint", "day": self.TUE},
            {"op": "note", "day": self.TUE},
            {"op": "goal", "kind": "Sprints", "target": 3},
            {"op": "settle", "day": self.WED},
        ], **self.five_through(self.MON))
        assert answer["final"] == 6

    def test_a_planned_day_off_holds_the_streak(self):
        goal = {"DailyGoalKind": 2, "DailyGoalTarget": 1}
        answer = self.run([
            {"op": "settle", "day": self.TUE},
            {"op": "skip", "day": self.TUE},
            {"op": "settle", "day": self.WED},
            {"op": "settle", "day": self.THU},
        ], **self.five_through(self.MON), **goal)
        assert answer["streak"] == [5, 5, 5, 0], \
            "Tuesday off holds it at 5; Wednesday, with nothing done, ends it"

    # ------------------------------------------------------------ no goal set

    def test_with_no_goal_any_completed_sprint_counts_the_day(self):
        answer = self.run([
            {"op": "sprint", "day": self.TUE, "minutes": 5},
            {"op": "note", "day": self.TUE},
            {"op": "settle", "day": self.WED},
        ], **self.five_through(self.MON))
        assert answer["final"] == 6

    def test_with_no_goal_a_sprint_ended_early_does_not(self):
        answer = self.run([
            {"op": "sprint", "day": self.TUE, "minutes": 20, "completed": False},
            {"op": "settle", "day": self.TUE},
            {"op": "settle", "day": self.WED},
        ], **self.five_through(self.MON))
        assert answer["streak"] == [5, 5, 0]

    # ------------------------------------------------- today is not judged yet

    def test_today_is_never_missed_while_it_lasts(self):
        answer = self.run(
            [{"op": "settle", "day": self.TUE}] * 4 + [{"op": "restart"}, {"op": "settle", "day": self.TUE}],
            **self.five_through(self.MON))
        assert set(answer["streak"]) == {5}

    def test_only_the_first_settle_of_a_day_reports_a_change(self):
        """The caller saves the settings file on a change; it must not save on every refresh."""
        answer = self.run([{"op": "settle", "day": self.TUE}] * 3, **self.five_through(self.MON))
        assert answer["changed"] == [True, False, False]

    def test_a_first_run_takes_the_streak_as_given(self):
        answer = self.run([{"op": "settle", "day": self.TUE}], CurrentStreak=11)
        assert answer["final"] == 11 and answer["settled"] == self.TUE

    def test_a_clock_put_back_judges_nothing(self):
        answer = self.run([{"op": "settle", "day": self.MON}], **self.five_through(self.THU))
        assert answer["final"] == 5 and answer["settled"] == self.THU

    # ------------------------------------------------ a sprint across midnight

    def test_a_sprint_running_at_midnight_does_not_cost_the_day_it_began_on(self):
        """
        Begun at 11:45pm on Tuesday, finished on Wednesday. At midnight the
        sprint is not in the record yet; judging Tuesday then would end the
        streak in the middle of the sprint that keeps it.
        """
        answer = self.run([
            {"op": "settle", "day": self.TUE},
            {"op": "start", "day": self.TUE},
            {"op": "settle", "day": self.WED},                      # midnight, mid-sprint
            {"op": "sprint", "day": self.TUE, "hour": 23.75},       # it finishes and is recorded
            {"op": "note", "day": self.WED},
            {"op": "stop"},
            {"op": "settle", "day": self.WED},                      # the refresh that follows
            {"op": "settle", "day": self.THU},                      # nothing on Wednesday itself
        ], **self.five_through(self.MON))
        assert answer["streak"] == [5, 5, 5, 5, 5, 5, 6, 0]

    def test_a_sprint_running_at_midnight_does_not_excuse_the_days_before_it(self):
        answer = self.run([
            {"op": "start", "day": self.WED},
            {"op": "settle", "day": self.THU},
        ], **self.five_through(self.MON))
        assert answer["final"] == 0, "Tuesday was still missed"
        assert answer["settled"] == self.WED, "and Wednesday waits for its sprint"


class TestDailyGoalSource:
    """The C# the mirror above stands in for."""

    MODEL = Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "DailyGoal.cs"
    SETTINGS = Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "AppSettings.cs"
    TODAY_VM = Path(SERVER_DIR).parent / "DesktopApp" / "ViewModels" / "TodayViewModel.cs"
    TODAY_XAML = Path(SERVER_DIR).parent / "DesktopApp" / "Views" / "TodayView.xaml"
    SETTINGS_XAML = Path(SERVER_DIR).parent / "DesktopApp" / "Views" / "SettingsView.xaml"

    def test_the_settings_carry_the_goal_and_its_bookkeeping(self):
        source = self.SETTINGS.read_text(encoding="utf-8")
        for field in ("DailyGoalKind", "DailyGoalTarget", "StreakSettledDayLocal",
                      "GoalMetDayLocal", "SkipDatesLocal"):
            assert field in source, f"AppSettings must persist {field}"

    def test_the_allowance_is_one_day_off_per_rolling_week(self):
        source = self.MODEL.read_text(encoding="utf-8")
        assert "SkipsPerWeek = 1" in source
        assert "SkipWindowDays = 7" in source

    def test_the_streak_is_settled_rather_than_nudged(self):
        vm = self.TODAY_VM.read_text(encoding="utf-8")
        assert "DailyGoal.Settle" in vm, "RefreshStats must settle the streak"
        assert "DailyGoal.NoteProgress" in vm, "a finished sprint must settle the day"
        assert "gap switch" not in vm, "the old gap-based streak must be gone"

    def test_the_bar_is_hidden_when_no_goal_is_set(self):
        xaml = self.TODAY_XAML.read_text(encoding="utf-8")
        # The panel carries no id of its own (#134): one on a layout panel is
        # not surfaced to UI Automation. Its children are the handles.
        assert 'AutomationProperties.AutomationId="DailyGoalPanel"' not in xaml
        assert 'AutomationProperties.AutomationId="DailyGoalProgressText"' in xaml
        assert "GoalVisible" in xaml, "the panel must bind its visibility to GoalVisible"

    def test_the_settings_page_offers_both_kinds_and_a_day_off(self):
        xaml = self.SETTINGS_XAML.read_text(encoding="utf-8")
        for automation_id in ("GoalOffRadio", "GoalMinutesRadio", "GoalSprintsRadio",
                              "GoalTargetInput", "SkipTodayButton"):
            assert f'AutomationProperties.AutomationId="{automation_id}"' in xaml


class TestJournalExportFormulaInjection:
    """
    F17: a journal line is free text, and a spreadsheet runs a cell that starts
    with =, +, -, @, tab or carriage return. That is the one way an export can
    hurt the person who opens it.
    """

    @pytest.mark.parametrize("payload", [
        "=cmd|'/c calc'!A1",
        "+1+1",
        "-2+3",
        "@SUM(A1:A9)",
        "\tsneaky",
        "\rsneaky",
    ])
    def test_a_formula_is_defused(self, payload):
        assert defuse(payload).startswith("'"), payload

    def test_ordinary_text_is_left_alone(self):
        for safe in ("finished chapter 3", "10am standup", "a - b", "x = y"):
            assert defuse(safe) == safe, safe

    def test_defusing_happens_before_quoting(self):
        # Otherwise the apostrophe lands outside the quotes and does nothing.
        assert escape_csv('=HYPERLINK("http://x","click")').startswith('"\'=')

    def test_an_empty_cell_stays_empty(self):
        assert defuse("") == ""
        assert escape_csv("") == ""


class TestJournalExportCsv:
    """F17: the CSV has to survive journal lines that contain anything."""

    def test_a_comma_is_quoted(self):
        assert escape_csv("read, then wrote") == '"read, then wrote"'

    def test_a_quote_is_doubled(self):
        assert escape_csv('he said "no"') == '"he said ""no"""'

    def test_a_newline_is_quoted_not_stripped(self):
        assert escape_csv("line one\nline two") == '"line one\nline two"'

    def test_plain_text_is_not_quoted(self):
        assert escape_csv("shipped the parser") == "shipped the parser"


class TestJournalExportMarkdown:
    """F17: a journal line must not become document structure."""

    @pytest.mark.parametrize("payload", ["# done", "- fixed it", "* starred",
                                         "> quoted", "| table", "`code"])
    def test_structure_characters_are_escaped(self, payload):
        assert escape_markdown(payload).startswith("\\"), payload

    def test_a_newline_inside_a_journal_line_is_flattened(self):
        assert "\n" not in escape_markdown("first\nsecond")

    def test_ordinary_text_is_untouched(self):
        assert escape_markdown("wrote the export") == "wrote the export"


class TestJournalExportFileName:
    """F17: the file says what it is and what it covers."""

    def test_the_name_carries_both_dates(self):
        assert suggested_name(date(2026, 9, 1), date(2026, 9, 18), "csv") == \
            "Basalt journal 2026-09-01 to 2026-09-18.csv"

    def test_markdown_gets_the_md_extension(self):
        assert suggested_name(date(2026, 9, 1), date(2026, 9, 18), "md").endswith(".md")

    def test_a_backwards_range_is_put_in_order(self):
        assert suggested_name(date(2026, 9, 18), date(2026, 9, 1), "csv") == \
            "Basalt journal 2026-09-01 to 2026-09-18.csv"


class TestJournalExportSource:
    """The C# behind the mirrors above."""

    MODEL = Path(SERVER_DIR).parent / "DesktopApp" / "Models" / "JournalExport.cs"
    SERVICE = Path(SERVER_DIR).parent / "DesktopApp" / "Services" / "JournalExportService.cs"
    SETTINGS_XAML = Path(SERVER_DIR).parent / "DesktopApp" / "Views" / "SettingsView.xaml"

    def test_the_csv_names_the_outcome_not_just_completed(self):
        source = self.MODEL.read_text(encoding="utf-8")
        assert '"ended early"' in source and '"interrupted"' in source, \
            "completed=false alone hides giving up versus losing the sprint to a crash"

    def test_the_csv_is_written_with_a_bom_and_markdown_without(self):
        service = self.SERVICE.read_text(encoding="utf-8")
        assert "encoderShouldEmitUTF8Identifier: true" in service, \
            "Excel needs the BOM or it mangles accents and emoji"
        assert "encoderShouldEmitUTF8Identifier: false" in service, \
            "a BOM shows up as stray characters in Markdown renderers"

    def test_the_csv_uses_crlf(self):
        source = self.MODEL.read_text(encoding="utf-8")
        assert '"\\r\\n"' in source, "Excel on Windows expects CRLF"

    def test_dates_are_local_and_say_so(self):
        source = self.MODEL.read_text(encoding="utf-8")
        assert "date (local)" in source and "start (local)" in source
        assert "ToLocalTime()" in source, \
            "the customer picked the dates off a local calendar"

    def test_the_export_only_writes_where_the_user_chose(self):
        service = self.SERVICE.read_text(encoding="utf-8")
        assert "File.WriteAllText(path" in service
        assert "GetTempPath" not in service and "Upload" not in service, \
            "nothing may leave the machine; the privacy policy says so"

    def test_settings_offers_a_range_a_format_and_a_button(self):
        xaml = self.SETTINGS_XAML.read_text(encoding="utf-8")
        for automation_id in ("ExportFromDate", "ExportToDate", "ExportCsvRadio",
                              "ExportMarkdownRadio", "ExportJournalButton"):
            assert f'AutomationProperties.AutomationId="{automation_id}"' in xaml


# ============================ History: dates in the PC's own format (item 26)

def _plain(text: str) -> str:
    """Newer ICU data puts a narrow no-break space before AM/PM; read it as a space."""
    return text.replace(" ", " ").replace(" ", " ")


class TestHistoryDatesFollowThePc:
    """
    History wrote every day as "d MMM" and every time as "HH:mm", whatever the
    PC was set to. HistoryDates writes them in the culture it is handed (the
    app hands it none and gets the PC's own).
    """

    WHEN = "2026-11-14T14:05:00"      # a Saturday
    NOW = "2026-11-18T09:00:00"

    def _dates(self, culture, when=None, now=None, end=None):
        request = {"cmd": "history-dates", "culture": culture,
                   "when": when or self.WHEN, "now": now or self.NOW}
        if end:
            request["end"] = end
        return {k: _plain(v) for k, v in probe(request).items()}

    def test_a_twelve_hour_pc_gets_a_twelve_hour_time(self):
        text = self._dates("en-US")
        assert text["time"] == "2:05 PM"
        assert text["day_time"] == "Sat Nov 14, 2:05 PM"

    def test_a_twenty_four_hour_pc_gets_a_twenty_four_hour_time(self):
        text = self._dates("en-GB")
        assert text["time"] == "14:05"
        assert text["day_time"] == "Sat 14 Nov, 14:05"

    def test_the_day_and_month_come_in_the_pcs_order(self):
        assert self._dates("en-US")["day_month"] == "Nov 14"
        assert self._dates("en-GB")["day_month"] == "14 Nov"

    def test_the_weekday_is_in_the_pcs_language(self):
        assert self._dates("de-DE")["weekday"].rstrip(".") == "Sa"

    def test_a_day_in_another_year_says_which_year(self):
        text = self._dates("en-GB", when="2025-12-30T08:00:00")
        assert "2025" in text["day"], "a list that reaches back past January must say the year"
        assert "2026" not in self._dates("en-GB")["day"], "this year's days stay short"

    def test_a_range_inside_this_year_is_day_and_month(self):
        text = self._dates("en-GB", when="2026-11-09T00:00:00", end="2026-11-15T00:00:00")
        assert text["range"] == "9 Nov – 15 Nov"

    def test_a_range_that_crosses_new_year_names_both_years(self):
        text = self._dates("en-GB", when="2025-12-29T00:00:00", end="2026-01-04T00:00:00",
                           now="2026-01-02T09:00:00")
        assert "2025" in text["range"] and "2026" in text["range"]


# ===================================== History: any week, not only this one

def _sprint(started_utc: str, minutes: float = 25, planned: int = 25, completed: bool = True,
            blocks: int = 0, turned_back: int = 0) -> dict:
    """A sprint as the settings file holds it. Noon UTC stays on its day in every time zone."""
    from datetime import datetime
    ended = datetime.fromisoformat(started_utc.replace("Z", "+00:00")) + timedelta(minutes=minutes)
    return {"StartedUtc": started_utc, "EndedUtc": ended.strftime("%Y-%m-%dT%H:%M:%SZ"),
            "PlannedMinutes": planned, "Shield": 1, "Completed": completed,
            "BlocksEnforced": blocks, "TurnedBack": turned_back}


class TestHistoryWeekNavigation:
    """
    Item 26: Previous week and Next week. An earlier week is counted by the
    same rules as this one (Monday to Sunday, a sprint on the day it started,
    minutes from sprints ended early included).
    """

    NOW = "2026-11-18T09:00:00"       # a Wednesday; its week is Mon 16 to Sun 22

    SESSIONS = [
        _sprint("2026-11-17T12:00:00Z"),                                       # this week
        _sprint("2026-11-10T12:00:00Z", blocks=3, turned_back=2),              # last week
        _sprint("2026-11-12T12:00:00Z", minutes=12, completed=False, blocks=1),  # last week, ended early
        _sprint("2026-10-27T12:00:00Z", minutes=50, planned=50),               # three weeks ago
    ]

    def _week(self, back, sessions=None, now=None):
        return probe({"cmd": "history-week-back", "now": now or self.NOW, "weeks_back": back,
                      "sessions": self.SESSIONS if sessions is None else sessions})

    def test_zero_weeks_back_is_this_week(self):
        week = self._week(0)
        assert (week["start"], week["end"]) == ("2026-11-16", "2026-11-22")
        assert (week["minutes"], week["completed"]) == (25, 1)
        assert week["title"] == "This week"

    def test_last_week_counts_only_its_own_sprints(self):
        week = self._week(1)
        assert (week["start"], week["end"]) == ("2026-11-09", "2026-11-15")
        assert week["minutes"] == 37, "the sprint ended early still counts its 12 minutes"
        assert week["completed"] == 1, "but it is not a completed sprint"
        assert week["blocks"] == 4 and week["turned_back"] == 2
        assert week["title"] == "Last week"

    def test_an_empty_week_in_between_is_zero_not_skipped(self):
        week = self._week(2)
        assert (week["start"], week["end"]) == ("2026-11-02", "2026-11-08")
        assert (week["minutes"], week["completed"], week["blocks"]) == (0, 0, 0)
        assert week["title"] == "2 weeks ago"

    def test_previous_stops_at_the_week_of_the_first_sprint(self):
        assert self._week(0)["limit"] == 3
        assert self._week(3)["minutes"] == 50

    def test_with_no_sprints_there_is_no_earlier_week_to_go_to(self):
        assert self._week(0, sessions=[])["limit"] == 0

    def test_a_first_sprint_this_week_leaves_nowhere_to_go_back_to(self):
        assert self._week(0, sessions=[_sprint("2026-11-17T12:00:00Z")])["limit"] == 0

    def test_a_week_that_has_not_started_is_never_shown(self):
        week = self._week(-2)
        assert week["start"] == "2026-11-16" and week["title"] == "This week"

    def test_a_sunday_belongs_to_the_week_that_ends_on_it(self):
        # Sunday 22 November: still the week of Monday 16.
        week = self._week(1, now="2026-11-22T23:00:00")
        assert (week["start"], week["end"]) == ("2026-11-09", "2026-11-15")

    def test_weeks_step_across_new_year(self):
        week = self._week(1, now="2026-01-02T09:00:00",
                          sessions=[_sprint("2025-12-23T12:00:00Z")])
        assert (week["start"], week["end"]) == ("2025-12-22", "2025-12-28")
        assert week["completed"] == 1


# ================================================= History: the all-time line

class TestHistoryAllTime:
    """
    Item 26: total hours, sprints completed, the day of the first sprint and
    the best week so far, by the same rules the week card uses.
    """

    NOW = "2026-11-18T09:00:00"

    SESSIONS = [
        _sprint("2026-10-27T12:00:00Z", minutes=50, planned=50),               # week of Mon 26 Oct
        _sprint("2026-11-10T12:00:00Z"),                                       # week of Mon 9 Nov
        _sprint("2026-11-12T12:00:00Z", minutes=40, planned=50, completed=False),
        _sprint("2026-11-17T12:00:00Z"),                                       # week of Mon 16 Nov
    ]

    def _all(self, sessions=None, culture="en-GB", now=None):
        answer = probe({"cmd": "history-all-time", "now": now or self.NOW, "culture": culture,
                        "sessions": self.SESSIONS if sessions is None else sessions})
        return {k: _plain(v) if isinstance(v, str) else v for k, v in answer.items()}

    def test_an_empty_history_has_no_figures_and_no_lines(self):
        answer = self._all(sessions=[])
        assert (answer["minutes"], answer["completed"]) == (0, 0)
        assert answer["first_day"] is None and answer["best_week_start"] is None
        assert answer["text"] == "" and answer["best_text"] == "", \
            "an empty line is hidden; a new user is not shown a row of zeros"

    def test_minutes_count_every_sprint_and_completed_counts_finished_ones(self):
        answer = self._all()
        assert answer["minutes"] == 140, "the sprint ended early still counts its 40 minutes"
        assert answer["completed"] == 3

    def test_the_first_sprint_is_the_earliest_whatever_order_they_are_stored_in(self):
        assert self._all()["first_day"] == "2026-10-27"
        assert self._all(sessions=list(reversed(self.SESSIONS)))["first_day"] == "2026-10-27"

    def test_the_best_week_is_the_one_with_the_most_minutes(self):
        answer = self._all()
        assert answer["best_week_start"] == "2026-11-09", "a Monday: weeks run Monday to Sunday"
        assert answer["best_week_minutes"] == 65

    def test_a_week_that_only_matches_the_record_does_not_take_it(self):
        answer = self._all(sessions=[
            _sprint("2026-11-10T12:00:00Z"),
            _sprint("2026-10-27T12:00:00Z"),
        ])
        assert answer["best_week_start"] == "2026-10-26"

    def test_a_sunday_sprint_counts_for_the_week_ending_that_day(self):
        answer = self._all(sessions=[
            _sprint("2026-11-15T12:00:00Z", minutes=30, planned=30),   # Sunday
            _sprint("2026-11-16T12:00:00Z", minutes=20, planned=25),   # Monday, the next week
        ])
        assert answer["best_week_start"] == "2026-11-09"
        assert answer["best_week_minutes"] == 30

    def test_the_best_week_agrees_with_what_previous_week_shows(self):
        best = self._all()
        week = probe({"cmd": "history-week-back", "now": self.NOW, "weeks_back": 1,
                      "sessions": self.SESSIONS})
        assert week["start"] == best["best_week_start"]
        assert week["minutes"] == best["best_week_minutes"]

    def test_the_line_says_hours_sprints_and_the_first_day(self):
        answer = self._all()
        assert answer["text"] == \
            "All time: 2.3 hours focused and 3 sprints completed since 27/10/2026."
        assert answer["best_text"] == "Best week so far: 1.1 hours, 9 Nov – 15 Nov."

    def test_one_sprint_is_singular(self):
        answer = self._all(sessions=[_sprint("2026-11-17T12:00:00Z")])
        assert "1 sprint completed" in answer["text"]

    def test_the_first_day_is_written_the_pcs_way(self):
        assert "since 10/27/2026." in self._all(culture="en-US")["text"]

    def test_a_best_week_in_another_year_names_the_year(self):
        answer = self._all(sessions=[_sprint("2025-12-23T12:00:00Z")], now="2026-11-18T09:00:00")
        assert "2025" in answer["best_text"]


# ============================================ History: the whole-week heatmap

class TestHistoryHeatmapWholeWeeks:
    """
    Item 26: 30 cells in seven columns left two on a row of their own, and the
    weekday headings moved every morning. The grid is now this week and the
    four before it, Monday to Sunday.
    """

    TODAY = "2026-11-18T09:00:00"     # a Wednesday

    def _grid(self, sessions=(), today=None):
        return probe({"cmd": "history-heatmap", "today": today or self.TODAY,
                      "sessions": list(sessions)})

    def test_it_is_five_whole_weeks(self):
        cells = self._grid()["cells"]
        assert len(cells) == 35 and len(cells) % 7 == 0, "no ragged row"
        assert cells[0]["day"] == "2026-10-19" and cells[-1]["day"] == "2026-11-22"

    def test_every_column_is_one_weekday_starting_on_monday(self):
        cells = self._grid()["cells"]
        for index, cell in enumerate(cells):
            assert cell["weekday"] == index % 7, f"{cell['day']} is in the wrong column"

    @pytest.mark.parametrize("today", [
        "2026-11-16T00:10:00",    # Monday
        "2026-11-19T12:00:00",    # Thursday
        "2026-11-22T23:50:00",    # Sunday
    ])
    def test_the_grid_does_not_move_during_the_week(self, today):
        cells = self._grid(today=today)["cells"]
        assert cells[0]["day"] == "2026-10-19" and cells[-1]["day"] == "2026-11-22"

    def test_the_days_of_this_week_still_to_come_are_empty(self):
        cells = self._grid()["cells"]
        future = [c["day"] for c in cells if c["future"]]
        assert future == ["2026-11-19", "2026-11-20", "2026-11-21", "2026-11-22"]
        assert all(c["minutes"] == 0 and c["step"] == 0 for c in cells if c["future"])

    def test_on_a_sunday_no_day_is_still_to_come(self):
        cells = self._grid(today="2026-11-22T12:00:00")["cells"]
        assert not any(c["future"] for c in cells)

    def test_a_sprint_dated_after_today_is_not_counted(self):
        """A clock put back leaves sprints "in the future"; they must not fill an empty day."""
        answer = self._grid([_sprint("2026-11-20T12:00:00Z", minutes=90, planned=90),
                             _sprint("2026-11-17T12:00:00Z")])
        by_day = {c["day"]: c for c in answer["cells"]}
        assert by_day["2026-11-20"]["minutes"] == 0 and by_day["2026-11-20"]["future"]
        assert answer["peak"] == 25, "and it does not set the scale either"
        assert by_day["2026-11-17"]["step"] == 4

    def test_today_counts(self):
        answer = self._grid([_sprint("2026-11-18T12:00:00Z")], today="2026-11-18T20:00:00")
        by_day = {c["day"]: c for c in answer["cells"]}
        assert by_day["2026-11-18"]["minutes"] == 25 and not by_day["2026-11-18"]["future"]

    def test_a_sprint_before_the_first_monday_is_outside_the_grid(self):
        answer = self._grid([_sprint("2026-10-15T12:00:00Z", minutes=120, planned=120),
                             _sprint("2026-10-20T12:00:00Z", minutes=30, planned=30)])
        assert answer["peak"] == 30

    def test_a_sprint_ended_early_colours_its_day(self):
        answer = self._grid([_sprint("2026-11-17T12:00:00Z", minutes=10, completed=False)])
        by_day = {c["day"]: c for c in answer["cells"]}
        assert by_day["2026-11-17"]["minutes"] == 10


class TestHistoryLegendMinutes:
    """The legend said "Less" and "More". It now gives the minutes each step stands for."""

    def _legend(self, peak, minutes=()):
        return probe({"cmd": "history-legend", "peak": peak, "minutes": list(minutes)})

    def test_the_ends_are_zero_and_the_busiest_day(self):
        legend = self._legend(120)
        assert legend["low"] == "0 min" and legend["high"] == "120 min"

    def test_each_step_names_its_range(self):
        assert self._legend(120)["steps"] == [
            "0 min", "1–30 min", "31–60 min", "61–90 min", "91–120 min"]

    @pytest.mark.parametrize("peak", [1, 2, 3, 4, 5, 7, 25, 50, 99, 120, 181])
    def test_the_ranges_are_the_ones_the_colouring_uses(self, peak):
        """Every whole minute up to the peak falls in the step whose range names it."""
        minutes = list(range(0, peak + 1))
        legend = self._legend(peak, minutes)
        for m, step in zip(minutes, legend["step_of"]):
            text = legend["steps"][step]
            assert text, f"{m} min is drawn at step {step}, which the legend leaves blank"
            bounds = [int(n) for n in text.replace(" min", "").split("–")]
            assert bounds[0] <= m <= bounds[-1], f"{m} min is at step {step}, labelled {text!r}"

    def test_a_step_no_minute_can_reach_is_left_out(self):
        legend = self._legend(2)
        assert legend["steps"] == ["0 min", "", "1 min", "", "2 min"]
        assert legend["description"].endswith(": 0 min, 1 min, 2 min.")

    def test_with_no_focus_there_is_no_number_to_give(self):
        legend = self._legend(0)
        assert legend["low"] == "0 min" and legend["high"] == "More"
        assert legend["steps"][1:] == ["", "", "", ""]
        assert "No focus in these weeks yet" in legend["description"]

    def test_the_sentence_still_says_what_the_ends_mean(self):
        description = self._legend(120)["description"]
        assert description.startswith("Five steps, from no focus to the busiest day: ")
        assert "91–120 min" in description


# ============================================ History: the sprint list, paged

class TestHistorySprintListPages:
    """
    Item 26: the list drew a row for every stored sprint on every visit. It
    now draws the newest 50 and adds 50 more each time it is asked. Paging
    only decides what is drawn: no stored sprint is moved or dropped.
    """

    @staticmethod
    def _sessions(count):
        """One sprint a day at noon UTC, stored oldest first as the app appends them."""
        first = date(2025, 1, 1)
        return [_sprint(f"{(first + timedelta(days=i)).isoformat()}T12:00:00Z") for i in range(count)]

    def _page(self, sessions, pages=1):
        return probe({"cmd": "history-page", "sessions": sessions, "pages": pages})

    def test_the_first_visit_draws_fifty(self):
        page = self._page(self._sessions(365))
        assert (page["total"], page["shown"], page["more"]) == (365, 50, True)
        assert page["text"] == "Showing the newest 50 of 365 sprints."

    def test_they_are_the_newest_fifty_newest_first(self):
        page = self._page(self._sessions(365))
        started = page["started"]
        assert started == sorted(started, reverse=True)
        assert started[0].startswith("2025-12-31") and started[-1].startswith("2025-11-12")

    def test_show_earlier_adds_the_next_fifty_under_them(self):
        one = self._page(self._sessions(365))["started"]
        two = self._page(self._sessions(365), pages=2)
        assert two["shown"] == 100
        assert two["started"][:50] == one, "the rows already showing do not move"
        assert two["started"][50].startswith("2025-11-11")

    def test_the_last_page_is_whatever_is_left_and_then_there_is_no_more(self):
        page = self._page(self._sessions(120), pages=3)
        assert (page["shown"], page["more"], page["text"]) == (120, False, "")
        assert self._page(self._sessions(120), pages=9)["shown"] == 120, "asking again adds nothing"

    def test_a_short_history_shows_everything_with_no_button(self):
        page = self._page(self._sessions(7))
        assert (page["shown"], page["more"], page["text"]) == (7, False, "")

    def test_exactly_one_page_has_no_button(self):
        page = self._page(self._sessions(50))
        assert (page["shown"], page["more"]) == (50, False)

    def test_an_empty_history_shows_nothing(self):
        page = self._page([])
        assert (page["total"], page["shown"], page["more"], page["text"]) == (0, 0, False, "")

    def test_no_stored_sprint_is_moved_or_dropped(self):
        sessions = self._sessions(365)
        page = self._page(sessions, pages=2)
        assert len(page["stored"]) == 365
        assert page["stored"] == sorted(page["stored"]), "the settings keep their own order"

    def test_a_year_and_a_half_is_counted_with_a_thousands_separator(self):
        assert self._page(self._sessions(1480))["text"] == "Showing the newest 50 of 1,480 sprints."
