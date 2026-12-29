"""Tier 1: sprints."""

from __future__ import annotations
import re
from datetime import date, timedelta
from datetime import date
from pathlib import Path
import pytest
from config import SERVER_DIR
from ._helpers import apply_momentum, custom_minutes_valid, distraction_summary, end_flow, journal_prompt_title, momentum_after_ending, phrase_matches, recorded_end, resume_decision, summary_title, watched_so_far

class TestMomentum:
    def test_completing_a_standard_sprint_adds_ten(self):
        assert apply_momentum(0, True, 25) == 10.0

    def test_longer_sprints_are_worth_more_but_are_capped(self):
        assert apply_momentum(0, True, 50) == 20.0
        assert apply_momentum(0, True, 600) == 30.0, "weight should cap at 3x"

    def test_short_sprints_have_a_floor(self):
        assert apply_momentum(0, True, 1) == 5.0, "weight should floor at 0.5x"

    def test_abandoning_decays_rather_than_resets(self):
        after = apply_momentum(100, False, 25)
        assert 0 < after < 100, f"expected decay, got {after}"
        assert after == 83.0

    def test_momentum_never_goes_negative(self):
        assert apply_momentum(1, False, 25) == 0.0
        assert apply_momentum(0, False, 25) == 0.0

    def test_decay_is_recoverable_in_a_few_sprints(self):
        score = apply_momentum(50, False, 25)
        for _ in range(2):
            score = apply_momentum(score, True, 25)
        assert score > 50, "two good sprints should more than undo one lapse"

# ================================= momentum trend and explainer (F14 / 3.2)

class TestMomentumTrend:
    """
    Python mirror of Models/MomentumTrend.cs. Momentum is event-driven, so the
    trend is a replay of the sessions rather than a second record of the score.
    """

    DAYS = 30
    DESKTOP = Path(SERVER_DIR).parent / "DesktopApp"
    MODEL = DESKTOP / "Models" / "MomentumTrend.cs"

    @staticmethod
    def _after(score, completed, minutes, sealed_=False, interrupted=False):
        # An interrupted sprint leaves the score alone, exactly as
        # TodayViewModel.ApplyMomentum does — it is never called for one.
        if interrupted:
            return score
        if completed:
            weight = min(max(minutes / 25.0, 0.5), 3.0)
            return round(score + 10 * weight, 1)
        return round(max(0.0, score * 0.7 - 5) if sealed_ else max(0.0, score * 0.85 - 2), 1)

    @staticmethod
    def _unpack(session):
        """Sessions are (day, completed, minutes, sealed) with optional interrupted."""
        day, completed, minutes, sealed_ = session[:4]
        return day, completed, minutes, sealed_, (len(session) > 4 and session[4])

    def _points(self, sessions, today, days=None):
        days = days or self.DAYS
        start = today - timedelta(days=days - 1)
        by_day, score = {}, 0.0
        for session in sorted(sessions):
            day, completed, minutes, sealed_, interrupted = self._unpack(session)
            score = self._after(score, completed, minutes, sealed_, interrupted)
            by_day[day] = score
        running = 0.0
        for session in sorted(sessions):
            day, completed, minutes, sealed_, interrupted = self._unpack(session)
            if day < start:
                running = self._after(running, completed, minutes, sealed_, interrupted)
        out = []
        for i in range(days):
            day = start + timedelta(days=i)
            if day in by_day:
                running = by_day[day]
            out.append((day, running))
        return out

    def test_a_quiet_day_carries_the_score_forward(self):
        today = date(2026, 9, 18)
        points = self._points([(date(2026, 9, 16), True, 25, False)], today)
        assert len(points) == self.DAYS
        assert points[-1][1] == 10.0
        assert points[-2][1] == 10.0, "a day with no sprints must not drop the line to zero"

    def test_days_before_the_window_still_count(self):
        """The first point is the score as it stood then, not zero."""
        today = date(2026, 9, 18)
        old = date(2026, 1, 1)
        points = self._points([(old, True, 25, False)], today)
        assert points[0][1] == 10.0

    def test_ending_early_shows_as_a_dip_not_a_reset(self):
        today = date(2026, 9, 18)
        points = self._points([
            (date(2026, 9, 10), True, 50, False),
            (date(2026, 9, 11), False, 25, True),
        ], today)
        after_finish = round(0 + 10 * 2.0, 1)
        assert after_finish == 20.0
        assert points[-1][1] == round(max(0.0, 20.0 * 0.7 - 5), 1) == 9.0
        assert points[-1][1] > 0, "momentum decays, it does not reset"

    def test_sprints_that_were_all_ended_early_leave_nothing_to_draw(self):
        """
        Momentum only moves when a sprint is *finished*. Someone who started
        three and ended them all early has sessions and a score of zero, and a
        line pinned to the bottom gridline reads as broken rather than as
        "nothing yet" — so the chart stays hidden.
        """
        today = date(2026, 9, 18)
        points = self._points([
            (date(2026, 9, 16), False, 25, False),
            (date(2026, 9, 17), False, 25, False),
            (date(2026, 9, 18), False, 25, True),
        ], today)
        assert all(score == 0.0 for _, score in points)
        assert not any(score > 0 for _, score in points),             "nothing above zero means nothing worth drawing"

    def test_the_series_is_always_the_full_window(self):
        points = self._points([], date(2026, 9, 18))
        assert len(points) == self.DAYS
        assert {score for _, score in points} == {0.0}

    def test_the_explanation_matches_the_numbers_in_the_code(self):
        """
        The explainer states the rule in points and percentages. If the rule
        changes and the words don't, the app is lying to the customer in the
        one place that claims to be authoritative.
        """
        source = self.MODEL.read_text(encoding="utf-8")
        policy = (self.DESKTOP / "Models" / "EndSprintPolicy.cs").read_text(
            encoding="utf-8")
        today_vm = "\n".join(
            p.read_text(encoding="utf-8")
            for p in sorted((self.DESKTOP / "ViewModels").glob("TodayViewModel*.cs"))
        )

        assert "Math.Clamp(session.PlannedMinutes / 25.0, 0.5, 3.0)" in today_vm
        assert "S.MomentumScore + 10 * weight" in today_vm
        assert "score * 0.7 - 5" in policy and "score * 0.85 - 2" in policy

        explanation = source.split("Explanation =", 1)[1]
        assert "10 points for a 25-minute one" in explanation
        assert "5 points at the least, 30 at the most" in explanation, \
            "0.5 and 3.0 times 10 points"
        assert "15% and 2 points at Soft or Firm" in explanation
        assert "30% and 5 at Sealed" in explanation
        assert "never goes below zero" in explanation
        assert "does not decay overnight" in explanation

    def test_an_interrupted_sprint_does_not_move_the_line(self):
        """
        #195: momentum is only ever changed by a finished sprint or a deliberate
        early end, so the replay must leave an interrupted one alone — otherwise
        the chart drifts below the score printed beside it.
        """
        today = date(2026, 9, 18)
        points = self._points([
            (date(2026, 9, 16), True, 25, False, False),
            (date(2026, 9, 17), False, 25, False, True),   # interrupted
        ], today)
        assert points[-1][1] == 10.0, "an interrupted sprint enforces nothing and costs nothing"

    def test_the_trend_replays_rather_than_recording(self):
        """
        A stored daily sample would start the day the feature shipped and could
        disagree with MomentumScore. The model must derive from Sessions.
        """
        source = self.MODEL.read_text(encoding="utf-8")
        assert "settings.Sessions.OrderBy" in source
        settings = (self.DESKTOP / "Models" / "AppSettings.cs").read_text(
            encoding="utf-8")
        assert "MomentumHistory" not in settings, \
            "the trend must not add a second copy of the score to settings"

# ===================================== History and the weekly view (F16 / 3.1, 3.6)

class TestHistoryStats:
    """
    Python mirror of Models/HistoryStats.cs.

    History is a projection of AppSettings.Sessions, not a second record, so
    every rule it applies — where a week starts, which day a sprint counts on,
    how a heatmap cell picks its step — is pinned here against the source.
    """

    DESKTOP = Path(SERVER_DIR).parent / "DesktopApp"
    MODEL = DESKTOP / "Models" / "HistoryStats.cs"

    HEATMAP_WEEKS = 5
    HEATMAP_DAYS = HEATMAP_WEEKS * 7
    STEPS = 5

    # --------------------------------------------------------- the rules again

    @staticmethod
    def _week_start(day):
        """Monday of that week. The C# uses DayOfWeek, where Sunday is 0."""
        back = 6 if day.weekday() == 6 else day.weekday()
        return day - timedelta(days=back)

    @classmethod
    def _week_end(cls, day):
        return cls._week_start(day) + timedelta(days=6)

    @classmethod
    def _for_week(cls, sessions, now):
        """sessions are (local day, actual minutes, completed, blocks)."""
        start, end = cls._week_start(now), cls._week_end(now)
        inside = [s for s in sessions if start <= s[0] <= end]
        return {
            "start": start,
            "end": end,
            "minutes": round(sum(s[1] for s in inside), 1),
            "completed": sum(1 for s in inside if s[2]),
            "blocks": sum(s[3] for s in inside),
        }

    @classmethod
    def _step(cls, minutes, peak):
        import math
        if minutes <= 0:
            return 0
        if peak <= 0:
            return 1
        share = math.ceil(minutes / peak * (cls.STEPS - 1))
        return min(max(share, 1), cls.STEPS - 1)

    @classmethod
    def _heatmap(cls, sessions, today, weeks=None):
        """Whole weeks, Monday first (item 26); days after today hold nothing."""
        weeks = weeks or cls.HEATMAP_WEEKS
        days = weeks * 7
        start = cls._week_start(today) - timedelta(days=7 * (weeks - 1))
        by_day = {}
        for day, minutes, _completed, _blocks in sessions:
            if start <= day <= today:
                by_day[day] = by_day.get(day, 0) + minutes
        by_day = {day: round(m) for day, m in by_day.items()}
        peak = max(by_day.values()) if by_day else 0
        return [
            (start + timedelta(days=i),
             by_day.get(start + timedelta(days=i), 0),
             cls._step(by_day.get(start + timedelta(days=i), 0), peak))
            for i in range(days)
        ]

    # ------------------------------------------------------- week boundaries

    def test_the_week_runs_monday_to_sunday(self):
        # 21 September 2026 is a Monday.
        monday = date(2026, 9, 21)
        assert monday.weekday() == 0
        assert self._week_start(monday) == monday
        assert self._week_end(monday) == date(2026, 9, 27)

    def test_every_day_of_one_week_agrees_on_its_monday(self):
        monday = date(2026, 9, 21)
        for offset in range(7):
            day = monday + timedelta(days=offset)
            assert self._week_start(day) == monday, f"{day} fell outside its own week"
            assert self._week_end(day) == monday + timedelta(days=6)

    def test_sunday_belongs_to_the_week_that_just_ended(self):
        """
        The one boundary that is easy to get wrong: .NET numbers Sunday 0, so a
        naive DayOfWeek - 1 would send Sunday back to the *next* Monday and
        silently move a Sunday evening's sprints into next week's total.
        """
        sunday = date(2026, 9, 27)
        assert sunday.weekday() == 6
        assert self._week_start(sunday) == date(2026, 9, 21)
        assert self._week_end(sunday) == sunday

        source = self.MODEL.read_text(encoding="utf-8")
        assert "DayOfWeek.Sunday ? 6" in source, \
            "Sunday needs the full six days back, not DayOfWeek - 1"

    def test_monday_starts_a_new_week_rather_than_extending_the_old_one(self):
        assert self._week_start(date(2026, 9, 28)) == date(2026, 9, 28)
        assert self._week_start(date(2026, 9, 27)) == date(2026, 9, 21)

    def test_the_week_is_monday_first_whatever_the_regional_format_says(self):
        source = self.MODEL.read_text(encoding="utf-8")
        assert "FirstDayOfWeek" not in source, \
            "a culture-dependent week would move last week's hours when the format changes"
        # Item 26 put HistoryDates in this file, which writes dates in the PC's
        # format; the week's boundaries themselves still never ask the culture.
        for name in ("public static DateTime WeekStart", "public static DateTime WeekEnd",
                     "public static Week ForWeek", "public static Week ForWeekBack",
                     "public static int WeeksBackToFirst"):
            body = source.split(name, 1)[1].split("\n\n", 1)[0]
            assert "Culture" not in body, f"{name.split()[-1]} must not depend on the regional format"

    # ------------------------------------------------------- the week's figures

    def test_the_week_counts_only_its_own_sprints(self):
        now = date(2026, 9, 23)          # Wednesday
        week = self._for_week([
            (date(2026, 9, 20), 60.0, True, 4),     # the Sunday before: last week
            (date(2026, 9, 21), 25.0, True, 1),
            (date(2026, 9, 23), 12.0, False, 2),
            (date(2026, 9, 28), 45.0, True, 9),     # next Monday
        ], now)
        assert week["minutes"] == 37.0
        assert week["completed"] == 1
        assert week["blocks"] == 3

    def test_minutes_count_whatever_the_outcome_but_completed_does_not(self):
        """
        A sprint ended after 12 of its 25 minutes really was 12 minutes of
        focus, and Today's card already sums every sprint's minutes for one day
        — the week must agree with it. "Sprints completed" is the finished ones.
        """
        now = date(2026, 9, 23)
        week = self._for_week([
            (date(2026, 9, 21), 25.0, True, 0),
            (date(2026, 9, 22), 12.0, False, 0),
        ], now)
        assert week["minutes"] == 37.0
        assert week["completed"] == 1

    def test_an_empty_week_is_zero_rather_than_missing(self):
        week = self._for_week([], date(2026, 9, 23))
        assert (week["minutes"], week["completed"], week["blocks"]) == (0, 0, 0)
        assert week["start"] == date(2026, 9, 21)

    def test_a_sprint_counts_on_the_local_day_it_started(self):
        """A sprint begun at 11:30pm belongs to that evening, not to tomorrow."""
        source = self.MODEL.read_text(encoding="utf-8")
        body = source.split("DayOf(FocusSession session) =>", 1)[1].split(";", 1)[0]
        assert "StartedUtc.ToLocalTime().Date" in body
        assert "EndedUtc" not in body, "the day a sprint ended is not the day it counts on"

    # ------------------------------------------------------ heatmap bucketing

    def test_no_focus_at_all_is_its_own_step(self):
        """One minute must look different from none; step 0 means nothing."""
        assert self._step(0, 120) == 0
        assert self._step(1, 120) == 1

    def test_the_busiest_day_takes_the_darkest_step(self):
        assert self._step(120, 120) == self.STEPS - 1 == 4

    def test_the_four_used_steps_split_the_range_evenly(self):
        peak = 100
        assert self._step(1, peak) == 1
        assert self._step(25, peak) == 1
        assert self._step(26, peak) == 2
        assert self._step(50, peak) == 2
        assert self._step(51, peak) == 3
        assert self._step(75, peak) == 3
        assert self._step(76, peak) == 4
        assert self._step(100, peak) == 4

    def test_the_scale_follows_the_window_not_a_fixed_minute_count(self):
        """
        25-minute sprints and three-hour days must both read; scaling against a
        fixed target would flatten one of them into a single block.
        """
        assert self._step(25, 25) == 4, "a light week still shows its best day dark"
        assert self._step(25, 200) == 1, "a heavy week puts the same 25 minutes low"

    def test_a_day_that_is_the_only_one_with_any_focus_is_still_readable(self):
        assert self._step(5, 5) == 4

    def test_a_peak_of_zero_never_divides_by_it(self):
        assert self._step(0, 0) == 0
        assert self._step(3, 0) == 1

    def test_the_grid_is_always_the_full_window(self):
        cells = self._heatmap([], date(2026, 9, 23))
        assert len(cells) == self.HEATMAP_DAYS == 35
        assert {step for _day, _m, step in cells} == {0}
        # Wednesday 23 September: the grid runs from the Monday four weeks
        # before this week's Monday to this week's Sunday.
        assert cells[0][0] == date(2026, 8, 24) and cells[0][0].weekday() == 0
        assert cells[-1][0] == date(2026, 9, 27) and cells[-1][0].weekday() == 6

    def test_days_outside_the_window_are_left_out_of_the_scale(self):
        """An old marathon day must not flatten the last 30 days against it."""
        today = date(2026, 9, 23)
        cells = self._heatmap([
            (date(2026, 1, 1), 600.0, True, 0),
            (date(2026, 9, 22), 30.0, True, 0),
        ], today)
        by_day = {day: (minutes, step) for day, minutes, step in cells}
        assert by_day[date(2026, 9, 22)] == (30, 4), \
            "the busiest day inside the window is the top of the scale"

    def test_several_sprints_on_one_day_add_up_in_one_cell(self):
        today = date(2026, 9, 23)
        cells = self._heatmap([
            (today, 25.0, True, 0),
            (today, 25.0, True, 0),
        ], today)
        by_day = {day: minutes for day, minutes, _step in cells}
        assert by_day[today] == 50

    def test_the_heatmap_has_five_steps_and_five_whole_weeks(self):
        source = self.MODEL.read_text(encoding="utf-8")
        assert f"HeatmapWeeks = {self.HEATMAP_WEEKS}" in source
        assert "HeatmapDays = HeatmapWeeks * 7" in source, "whole weeks, so no row is ragged"
        assert f"Steps = {self.STEPS}" in source, \
            'DESIGN_SYSTEM.md §7: "five steps from surface-2 to primary"'

    # ------------------------------------------------- the most-blocked app

    @staticmethod
    def _most_blocked(apps):
        """apps are (display name, block count)."""
        ranked = sorted(
            (a for a in apps if a[1] > 0),
            key=lambda a: (-a[1], a[0].lower()))
        return ranked[0][0] if ranked else ""

    def test_the_app_blocked_most_often_wins(self):
        assert self._most_blocked([("Discord", 3), ("Steam", 9), ("Slack", 1)]) == "Steam"

    def test_a_tie_breaks_on_the_name_so_the_card_stays_still(self):
        """
        Two apps on the same count must not swap places between one draw and the
        next, which is what list order would do.
        """
        assert self._most_blocked([("Steam", 4), ("Discord", 4)]) == "Discord"
        assert self._most_blocked([("Discord", 4), ("Steam", 4)]) == "Discord"

    def test_a_tie_ignores_case(self):
        assert self._most_blocked([("brave", 2), ("Ableton", 2)]) == "Ableton"

    def test_apps_that_have_never_been_blocked_are_not_named(self):
        assert self._most_blocked([("Discord", 0), ("Steam", 0)]) == ""
        assert self._most_blocked([]) == ""

    def test_the_tie_break_is_the_one_in_the_source(self):
        source = self.MODEL.read_text(encoding="utf-8")
        assert "OrderByDescending(a => a.BlockCount)" in source
        assert "ThenBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)" in source

    # ------------------------------------------------------------ the shape

    def test_the_aggregation_is_pure(self):
        """
        No clock, no file system and no view: the page's rules have to be
        testable on their own, and the same numbers have to come out twice.
        """
        source = self.MODEL.read_text(encoding="utf-8")
        for forbidden in ("DateTime.Now", "DateTime.UtcNow", "File.", "SettingsService",
                          "HttpClient", "using System.Windows"):
            assert forbidden not in source, \
                f"HistoryStats must stay pure; it mentions {forbidden}"

    def test_history_adds_nothing_to_what_is_stored(self):
        """
        Same reasoning as the momentum trend: a stored weekly roll-up would
        start the day this shipped and could disagree with the sessions it
        claims to summarise.
        """
        settings = (self.DESKTOP / "Models" / "AppSettings.cs").read_text(encoding="utf-8")
        for forbidden in ("WeeklyStats", "HistoryCache", "FocusMinutesByDay"):
            assert forbidden not in settings

# ============================== graceful close at Firm (F7 / roadmap 1.8)

# ============ sprint time ignores PC clock changes (overhaul item 8), real C#

class TestSprintClock:
    """
    A running sprint is timed on a monotonic count, anchored when it starts or
    resumes; the PC's clock is used only to show times, and once at a restart.
    These run the real SprintClock through ModelProbe. Times are seconds:
    "wall" is the PC's clock, "mono" the monotonic count.
    """

    HOUR = 3600

    @staticmethod
    def _reads(minutes, reads, shield="Sealed", start=(0, 5000), resume=None):
        from core.model_probe import probe
        request = {"cmd": "sprint-clock", "minutes": minutes, "shield": shield,
                   "start": {"wall": start[0], "mono": start[1]},
                   "reads": [{"wall": wall, "mono": mono} for wall, mono in reads]}
        if resume is not None:
            request["resume"] = resume
        return probe(request)

    def test_an_undisturbed_sprint_reads_like_the_clock(self):
        out = self._reads(25, [(0, 5000), (600, 5600), (1499, 6499), (1500, 6500)])["reads"]
        assert [r["elapsed"] for r in out] == [0, 600, 1499, 1500]
        assert [r["remaining"] for r in out] == [1500, 900, 1, 0]
        assert [r["over"] for r in out] == [False, False, False, True]
        assert all(r["now"] == wall for r, wall in zip(out, (0, 600, 1499, 1500)))
        assert all(r["display_end"] == 1500 and r["moved"] == 0 for r in out)

    def test_clock_set_back_an_hour(self):
        """Forty minutes into a Sealed hour, the clock goes back an hour."""
        read = self._reads(60, [(2400 - self.HOUR, 5000 + 2400)])["reads"][0]
        assert read["elapsed"] == 2400, "elapsed must not follow the clock backwards"
        assert read["remaining"] == 1200
        assert read["flow"] == "Sealed", "the free Cancel of the first two minutes must not re-open"
        assert read["now"] == 2400, "the sprint's own now is unmoved"
        assert read["moved"] == -self.HOUR
        assert read["display_end"] == 3600 - self.HOUR, (
            "the end shown is twenty minutes from what the clock now reads"
        )

    @pytest.mark.parametrize("shield,flow", [("Soft", "Immediate"), ("Firm", "Confirm"), ("Sealed", "Sealed")])
    def test_no_shield_gets_its_grace_period_back(self, shield, flow):
        read = self._reads(60, [(600 - 2 * self.HOUR, 5600)], shield=shield)["reads"][0]
        assert read["flow"] == flow

    def test_clock_set_forward_an_hour(self):
        """Minute 46 of 90, the clock goes forward past the sprint's end."""
        read = self._reads(90, [(2760 + 2 * self.HOUR, 5000 + 2760)])["reads"][0]
        assert read["over"] is False, "a changed clock must not finish the sprint"
        assert read["elapsed"] == 2760 and read["remaining"] == 2640
        assert read["now"] == 2760
        assert read["display_end"] == 5400 + 2 * self.HOUR

    def test_twenty_minutes_asleep_still_count(self):
        """
        The monotonic count runs while the PC sleeps (that is why it was
        chosen), and so does the clock: the first tick after waking sees the
        whole nap, as #203 needs.
        """
        out = self._reads(25, [(300, 5300), (1500, 6500), (1800, 6800)])["reads"]
        assert out[0]["remaining"] == 1200
        assert out[1]["over"] is True and out[1]["moved"] == 0
        assert out[2]["remaining"] == -300, "seen five minutes after its time was up"
        assert out[2]["now"] == 1800, "and the rules are asked about the real moment"

    def test_a_small_clock_correction_does_not_move_the_shown_end(self):
        out = self._reads(25, [(603, 5600), (596, 5600), (610, 5600)])["reads"]
        assert out[0]["display_end"] == 1500 and out[1]["display_end"] == 1500
        assert out[2]["display_end"] == 1510, "a real step is followed"

    def test_the_monotonic_count_never_runs_the_sprint_backwards(self):
        read = self._reads(25, [(0, 4000)])["reads"][0]
        assert read["elapsed"] == 0

    # ---- a restart: the count is gone, so the clock is used once, bounded

    def test_a_restart_carries_on_from_the_clock(self):
        """Ten minutes in, five of them with Basalt closed; the new process counts from 20."""
        out = self._reads(25, [(600, 20), (660, 80)],
                          resume={"wall": 600, "mono": 20, "watched": 300})
        assert out["resume_decision"] == "Resume"
        assert [r["elapsed"] for r in out["reads"]] == [600, 660]
        assert out["reads"][0]["remaining"] == 900
        assert out["reads"][0]["flow"] == "Sealed"

    def test_a_restart_with_the_clock_set_back_cannot_rewind_the_sprint(self):
        """
        Forty minutes watched, the clock set back to before the sprint began,
        then Basalt killed and started again: by the clock nothing has elapsed.
        """
        out = self._reads(60, [(-3000, 20), (-2400, 620)],
                          resume={"wall": -3000, "mono": 20, "watched": 2400})
        first, later = out["reads"]
        assert first["elapsed"] == 2400, "never less than the time Basalt already watched"
        assert first["flow"] == "Sealed", "a restart must not re-open the free Cancel"
        assert later["elapsed"] == 3000 and later["remaining"] == 600

    def test_a_restart_with_the_clock_set_forward_is_capped_at_the_sprints_length(self):
        out = self._reads(60, [(3000, 20)], resume={"wall": 3000, "mono": 20, "watched": 600})
        assert out["reads"][0]["elapsed"] == 3000, "inside the sprint the clock is believed"
        beyond = self._reads(60, [(9000, 20)], resume={"wall": 9000, "mono": 20, "watched": 600})
        assert beyond["reads"][0]["elapsed"] == 3600 and beyond["reads"][0]["remaining"] == 0

    def test_what_a_restart_past_the_end_credits_is_decided_by_watched_time(self):
        """The existing half-watched rule, unchanged: the clock alone earns nothing."""
        barely = self._reads(60, [(9000, 20)], resume={"wall": 9000, "mono": 20, "watched": 600})
        assert barely["resume_decision"] == "RecordInterrupted"
        mostly = self._reads(60, [(9000, 20)], resume={"wall": 9000, "mono": 20, "watched": 2400})
        assert mostly["resume_decision"] == "RecordCompleted"

# ========== Sealed's wait grows with early ends (overhaul item 22b), real C#

class TestSealedWaitGrows:
    """
    Sealed's exit was a fixed thirty seconds. It doubles with each sprint
    ended early in the last seven days, up to five minutes, and goes back to
    thirty seconds after a week without one.
    """

    DAY = 86400

    @staticmethod
    def _probe(request):
        from core.model_probe import probe
        return probe(request)

    @pytest.mark.parametrize("ended_early,seconds", [
        (0, 30), (1, 60), (2, 120), (3, 240), (4, 300), (5, 300), (50, 300), (-1, 30),
    ])
    def test_the_wait_doubles_and_is_capped_at_five_minutes(self, ended_early, seconds):
        out = self._probe({"cmd": "sealed-wait", "ended_early": ended_early})
        assert out["seconds"] == seconds
        assert out["sealed_delay"] == seconds, "the end flow's delay is the same number"
        assert out["cap_seconds"] == 300 and out["window_days"] == 7

    @pytest.mark.parametrize("ended_early", [0, 3, 9])
    def test_firms_wait_does_not_grow(self, ended_early):
        assert self._probe({"cmd": "sealed-wait", "ended_early": ended_early})["firm_delay"] == 5

    @pytest.mark.parametrize("ended_early", [0, 1, 4])
    def test_short_timers_keep_the_ui_suites_wait_short(self, ended_early):
        out = self._probe({"cmd": "sealed-wait", "ended_early": ended_early, "short": True})
        assert out["seconds"] == 8, "--short-timers shortens the wait and stops it growing"

    def test_what_counts_as_ended_early_in_the_last_week(self):
        now = 30 * self.DAY
        sessions = [
            {"ended": now - 3600, "shield": "Sealed"},                        # counts
            {"ended": now - 6 * self.DAY, "shield": "Soft"},                  # counts: any shield
            {"ended": now - 7 * self.DAY + 60, "shield": "Firm"},             # counts: just inside
            {"ended": now - 7 * self.DAY, "shield": "Firm"},                  # exactly a week: out
            {"ended": now - 8 * self.DAY, "shield": "Sealed"},                # too old
            {"ended": now - 3600, "completed": True},                         # finished
            {"ended": now - 3600, "interrupted": True},                       # nobody chose that
            {"ended": None},                                                  # never ended
        ]
        assert self._probe({"cmd": "ended-early-recently", "now": now, "sessions": sessions})["count"] == 3

    def test_a_week_without_an_early_end_resets_it(self):
        now = 30 * self.DAY
        old = [{"ended": now - 8 * self.DAY}] * 4
        count = self._probe({"cmd": "ended-early-recently", "now": now, "sessions": old})["count"]
        assert count == 0
        assert self._probe({"cmd": "sealed-wait", "ended_early": count})["seconds"] == 30

    @pytest.mark.parametrize("left,text", [
        (29.2, "You can end it in 30 s."), (1, "You can end it in 1 s."),
        (59.5, "You can end it in 1:00."), (192, "You can end it in 3:12."),
        (300, "You can end it in 5:00."),
    ])
    def test_a_long_wait_counts_down_in_minutes_and_seconds(self, left, text):
        assert self._probe({"cmd": "sealed-wait", "ended_early": 0, "left": left})["wait_text"] == text

# ====== Sealed's sentence and its stated cost (overhaul item 22a, 22c), real C#

class TestSealedSentence:
    """
    Sealed's way out asked for the same three words every time. It now asks
    for a new sentence of eight plain words each time the end panel opens.
    """

    # Words that could read as a remark about the person typing them.
    BLAME = {
        "late", "lazy", "slow", "slowly", "idle", "weak", "lost", "wrong", "quit", "quits",
        "stop", "stops", "fail", "fails", "tired", "waste", "wastes", "break", "breaks",
        "give", "gives", "bad", "poor", "guilty", "shame", "sorry", "never", "again",
        "distracted", "drifts", "wanders", "sleeps", "waits", "falls", "sinks", "fades",
    }

    @staticmethod
    def _probe(request):
        from core.model_probe import probe
        return probe(request)

    def _sentences(self, seed=7, count=200):
        return self._probe({"cmd": "sealed-sentence", "seed": seed, "count": count})["sentences"]

    def test_every_sentence_is_eight_plain_lower_case_words(self):
        words = set(self._probe({"cmd": "sealed-words"})["words"])
        for sentence in self._sentences():
            parts = sentence.split(" ")
            assert len(parts) == 8, sentence
            assert all(part in words for part in parts), sentence
            assert sentence == sentence.lower() and re.fullmatch(r"[a-z ]+", sentence), sentence

    def test_it_reads_as_a_sentence(self):
        for sentence in self._sentences(count=50):
            parts = sentence.split(" ")
            assert parts[0] == "the" and parts[6] == "the", sentence
            assert parts[2] != parts[7], f"the two nouns must differ: {sentence}"

    def test_it_is_new_each_time_the_panel_opens(self):
        sentences = self._sentences(count=300)
        assert all(a != b for a, b in zip(sentences, sentences[1:])), "never the one just shown"
        assert len(set(sentences)) > 290, "and not a short rotation that could be learned"

    def test_different_runs_get_different_sentences(self):
        assert self._sentences(seed=1, count=5) != self._sentences(seed=2, count=5)

    def test_the_word_list_is_calm_and_easy_to_type(self):
        out = self._probe({"cmd": "sealed-words"})
        words = out["words"]
        assert out["word_count"] == 8
        assert len(words) == len(set(words)), "no word in two lists"
        for word in words:
            assert re.fullmatch(r"[a-z]{3,8}", word), f"{word!r}: plain lower-case letters, 3 to 8"
            assert word not in self.BLAME, f"{word!r} could read as blame"
        assert len(words) > 60, "enough words that sentences do not repeat"

    # ---- matching what was typed

    SHOWN = "the quiet river rests gently beside the garden"

    @pytest.mark.parametrize("typed,ok", [
        ("the quiet river rests gently beside the garden", True),
        ("The Quiet River Rests Gently Beside The Garden", True),
        ("  the   quiet river rests  gently beside the garden  ", True),
        ("the quiet river\trests gently beside the garden", True),
        ("the quiet river rests gently beside the garden.", False),
        ("the quiet river rests beside the garden", False),
        ("the quiet garden rests gently beside the river", False),
        ("thequietriverrestsgentlybesidethegarden", False),
        ("end my sprint", False),
        ("", False), (None, False),
    ])
    def test_matching_ignores_case_and_repeated_spaces_only(self, typed, ok):
        assert self._probe({"cmd": "phrase-matches", "typed": typed, "phrase": self.SHOWN})["matches"] is ok

    @pytest.mark.parametrize("phrase", ["", "   ", None])
    def test_no_sentence_means_nothing_matches(self, phrase):
        """An empty box must never confirm, whatever went wrong with the sentence."""
        assert self._probe({"cmd": "phrase-matches", "typed": "", "phrase": phrase})["matches"] is False

    def test_the_python_mirror_agrees(self):
        for typed in (self.SHOWN, self.SHOWN.upper(), self.SHOWN + ".", "end my sprint", ""):
            real = self._probe({"cmd": "phrase-matches", "typed": typed, "phrase": self.SHOWN})["matches"]
            assert phrase_matches(typed, self.SHOWN) is real, typed

    # ---- the cost, said before Start

    @pytest.mark.parametrize("seconds,grown,text", [
        (30, False, "Ending a Sealed sprint early takes a 30-second wait and a typed sentence."),
        (60, True, "Ending a Sealed sprint early takes a 60-second wait and a typed sentence. "
                   "The wait grows with each sprint ended early in the last 7 days."),
        (120, True, "Ending a Sealed sprint early takes a 2-minute wait and a typed sentence. "
                    "The wait grows with each sprint ended early in the last 7 days."),
        (240, True, "Ending a Sealed sprint early takes a 4-minute wait and a typed sentence. "
                    "The wait grows with each sprint ended early in the last 7 days."),
        (300, True, "Ending a Sealed sprint early takes a 5-minute wait and a typed sentence. "
                    "The wait grows with each sprint ended early in the last 7 days."),
        (8, False, "Ending a Sealed sprint early takes an 8-second wait and a typed sentence."),
    ])
    def test_the_cost_line_states_the_real_wait(self, seconds, grown, text):
        out = self._probe({"cmd": "sealed-cost", "seconds": seconds, "grown": grown})
        assert out["text"] == text
        assert "!" not in out["text"]

    @pytest.mark.parametrize("ended_early", [0, 1, 2, 3, 4, 7])
    def test_the_line_and_the_wait_are_the_same_number(self, ended_early):
        """What Today says before Start is what the end panel then makes you wait."""
        wait = self._probe({"cmd": "sealed-wait", "ended_early": ended_early})["seconds"]
        line = self._probe({"cmd": "sealed-cost", "seconds": wait, "grown": ended_early > 0})["text"]
        number = int(wait // 60) if wait >= 120 else int(wait)
        unit = "minute" if wait >= 120 else "second"
        assert f" {number}-{unit} wait" in line, line
