//! The daily goal, the streak, milestones and what History adds up.

use chrono::{DateTime, Datelike, Duration, Local, NaiveDate, Utc};
use serde::{Deserialize, Serialize};

use crate::end::momentum_after_ending_early;
use crate::settings::{Session, Settings};
use crate::shield::Shield;
use crate::sprint::momentum_gain;
use crate::{round1, text};

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum GoalKind {
    #[default]
    Off,
    Minutes,
    Sprints,
}

impl GoalKind {
    pub fn limits(self) -> (u32, u32) {
        match self {
            GoalKind::Off => (0, 0),
            GoalKind::Minutes => (5, 720),
            GoalKind::Sprints => (1, 20),
        }
    }
}

impl Session {
    pub fn day(&self) -> NaiveDate {
        self.started.with_timezone(&Local).date_naive()
    }
}

impl Settings {
    pub fn goal_set(&self) -> bool {
        self.goal != GoalKind::Off && self.goal_target > 0
    }

    pub fn focus_on(&self, day: NaiveDate) -> (usize, u32) {
        let today = self.sessions.iter().filter(|s| s.day() == day);
        let done = today.clone().filter(|s| s.completed).count();
        (
            done,
            today.map(Session::minutes).sum::<f64>().round() as u32,
        )
    }

    pub fn goal_progress(&self, day: NaiveDate) -> (u32, u32) {
        let (sprints, minutes) = self.focus_on(day);
        match self.goal {
            GoalKind::Off => (0, 0),
            GoalKind::Minutes => (minutes, self.goal_target),
            GoalKind::Sprints => (sprints as u32, self.goal_target),
        }
    }

    pub fn goal_fraction(&self, day: NaiveDate) -> f32 {
        let (done, target) = self.goal_progress(day);
        if target == 0 {
            0.0
        } else {
            (done as f32 / target as f32).min(1.0)
        }
    }

    pub fn goal_text(&self, day: NaiveDate) -> String {
        let (done, target) = self.goal_progress(day);
        let unit = match self.goal {
            GoalKind::Minutes => "minutes",
            _ if target == 1 => "sprint",
            _ => "sprints",
        };
        format!("{} / {target} {unit}", done.min(target))
    }

    pub fn can_skip(&self, day: NaiveDate) -> bool {
        let since = day - Duration::days(6);
        self.goal_set() && !self.skipped.iter().any(|d| *d >= since && *d <= day)
    }

    fn day_counts(&self, day: NaiveDate) -> bool {
        if self.goal_set() {
            let (done, target) = self.goal_progress(day);
            done >= target
        } else {
            self.focus_on(day).0 > 0
        }
    }

    fn count_today(&mut self, day: NaiveDate) {
        if self.counted_day != Some(day) && !self.skipped.contains(&day) && self.day_counts(day) {
            self.counted_day = Some(day);
            self.streak += 1;
        }
    }

    /// Brings the streak up to today. A day that is over and didn't count ends
    /// it; a skipped day leaves it as it was.
    pub fn settle(&mut self, today: NaiveDate) {
        let Some(mut day) = self.settled_day else {
            self.settled_day = Some(today);
            return self.count_today(today);
        };
        // A sprint from before midnight can still make its day count.
        let running = self
            .active_sprint
            .as_ref()
            .map(|r| r.started.with_timezone(&Local).date_naive());
        while day < today && running != Some(day) {
            if self.counted_day != Some(day) {
                if self.skipped.contains(&day) {
                } else if self.day_counts(day) {
                    self.streak += 1;
                } else {
                    self.streak = 0;
                }
            }
            day += Duration::days(1);
        }
        if day <= today {
            self.settled_day = Some(day);
        }
        if day == today {
            self.count_today(today);
        }
    }
}

// ---- milestones ----

#[derive(Clone, Copy, Debug, PartialEq, Eq, Serialize, Deserialize)]
pub enum Milestone {
    FirstSealed,
    TenHours,
    SevenDayStreak,
    MomentumHundred,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct Earned {
    pub what: Milestone,
    pub when: DateTime<Utc>,
    pub shown: bool,
}

impl Milestone {
    pub const ALL: [Milestone; 4] = [
        Self::FirstSealed,
        Self::TenHours,
        Self::SevenDayStreak,
        Self::MomentumHundred,
    ];

    pub fn title(self) -> &'static str {
        match self {
            Self::FirstSealed => "First Sealed sprint",
            Self::TenHours => "Ten hours focused",
            Self::SevenDayStreak => "Seven days in a row",
            Self::MomentumHundred => "Momentum at 100",
        }
    }

    pub fn sentence(self) -> &'static str {
        match self {
            Self::FirstSealed => "You finished a sprint on Sealed, the strictest shield.",
            Self::TenHours => "Ten hours of sprints that really ran.",
            Self::SevenDayStreak => "Seven days in a row with a finished focus day.",
            Self::MomentumHundred => "Finished sprints have built your momentum to 100.",
        }
    }

    fn reached(self, s: &Settings) -> bool {
        match self {
            Self::FirstSealed => s
                .sessions
                .iter()
                .any(|x| x.completed && x.shield == Shield::Sealed),
            Self::TenHours => {
                let ran = s.sessions.iter().filter(|x| !x.interrupted);
                ran.map(Session::minutes).sum::<f64>() >= 600.0
            }
            Self::SevenDayStreak => s.streak >= 7,
            Self::MomentumHundred => s.momentum >= 100.0,
        }
    }
}

impl Settings {
    /// Records what has just been reached. The first time, what was already
    /// reached is recorded without announcing it.
    pub fn note_milestones(&mut self, now: DateTime<Utc>) {
        let quiet = !self.milestones_seeded;
        self.milestones_seeded = true;
        for what in Milestone::ALL {
            if what.reached(self) && !self.milestones.iter().any(|m| m.what == what) {
                self.milestones.push(Earned {
                    what,
                    when: now,
                    shown: quiet,
                });
            }
        }
    }
}

// ---- momentum over time ----

fn after(score: f64, s: &Session) -> f64 {
    if s.interrupted {
        score
    } else if s.completed {
        round1(score + momentum_gain(s.planned_minutes))
    } else {
        momentum_after_ending_early(score, s.shield)
    }
}

/// The score at the end of each of the last `days` days, oldest first.
pub fn momentum_trend(sessions: &[Session], today: NaiveDate, days: usize) -> Vec<f64> {
    let mut ordered: Vec<_> = sessions.iter().collect();
    ordered.sort_by_key(|s| s.started);
    let mut next = ordered.into_iter().peekable();
    let mut score = 0.0;
    (0..days)
        .rev()
        .map(|back| {
            let day = today - Duration::days(back as i64);
            while let Some(s) = next.next_if(|s| s.day() <= day) {
                score = after(score, s);
            }
            score
        })
        .collect()
}

pub fn momentum_change_this_week(sessions: &[Session], today: NaiveDate) -> i64 {
    let days = (today - week_start(today)).num_days() as usize + 2;
    let points = momentum_trend(sessions, today, days);
    points[points.len() - 1].round() as i64 - points[0].round() as i64
}

pub fn momentum_week_text(change: i64) -> String {
    match change {
        0 => "No change this week".into(),
        c if c > 0 => format!("Up {c} this week"),
        c => format!("Down {} this week. It recovers with your next sprint.", -c),
    }
}

// ---- weeks ----

pub fn week_start(day: NaiveDate) -> NaiveDate {
    day - Duration::days(day.weekday().num_days_from_monday() as i64)
}

pub struct Week {
    pub start: NaiveDate,
    pub end: NaiveDate,
    pub minutes: f64,
    pub sprints: usize,
    pub distractions: u32,
    pub turned_back: u32,
}

pub fn week(sessions: &[Session], today: NaiveDate, back: i64) -> Week {
    let start = week_start(today) - Duration::weeks(back);
    let end = start + Duration::days(6);
    let inside: Vec<_> = sessions
        .iter()
        .filter(|s| s.day() >= start && s.day() <= end)
        .collect();
    Week {
        start,
        end,
        minutes: inside.iter().map(|s| s.minutes()).sum(),
        sprints: inside.iter().filter(|s| s.completed).count(),
        distractions: inside.iter().map(|s| s.apps_closed + s.notices).sum(),
        turned_back: inside.iter().map(|s| s.turned_back).sum(),
    }
}

pub fn weeks_back(sessions: &[Session], today: NaiveDate) -> i64 {
    let first = sessions.iter().map(Session::day).min().unwrap_or(today);
    ((week_start(today) - week_start(first)).num_days() / 7).max(0)
}

pub fn week_title(back: i64) -> String {
    match back {
        ..=0 => "This week".into(),
        1 => "Last week".into(),
        n => format!("{n} weeks ago"),
    }
}

pub fn hours(minutes: f64) -> String {
    // Adding up nothing gives minus zero, which would show its sign.
    format!("{:.1}", minutes / 60.0 + 0.0)
}

pub fn all_time_text(sessions: &[Session]) -> String {
    let Some(first) = sessions.iter().map(Session::day).min() else {
        return String::new();
    };
    let done = sessions.iter().filter(|s| s.completed).count();
    format!(
        "All time: {} hours focused and {} since {}.",
        hours(sessions.iter().map(Session::minutes).sum()),
        text::count(done, "sprint completed", "sprints completed"),
        text::date(first)
    )
}

pub fn best_week_text(sessions: &[Session], today: NaiveDate) -> String {
    let mut weeks = std::collections::BTreeMap::new();
    for s in sessions {
        *weeks.entry(week_start(s.day())).or_insert(0.0) += s.minutes();
    }
    let mut best: Option<(NaiveDate, f64)> = None;
    for (start, minutes) in weeks {
        if minutes > best.map_or(0.0, |b| b.1) {
            best = Some((start, minutes));
        }
    }
    best.map_or(String::new(), |(start, minutes)| {
        let range = text::range(start, start + Duration::days(6), today);
        format!("Best week so far: {} hours, {range}.", hours(minutes))
    })
}

// ---- the calendar of focus ----

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Cell {
    pub day: NaiveDate,
    pub minutes: u32,
    /// 0 to 4, from no focus to the busiest day.
    pub step: usize,
    pub future: bool,
}

/// Five weeks, Monday first, ending with this one.
pub fn heatmap(sessions: &[Session], today: NaiveDate) -> Vec<Cell> {
    let start = week_start(today) - Duration::weeks(4);
    let mut minutes = [0.0; 35];
    for s in sessions {
        let at = (s.day() - start).num_days();
        if (0..35).contains(&at) && s.day() <= today {
            minutes[at as usize] += s.minutes();
        }
    }
    let minutes = minutes.map(|m| m.round() as u32);
    let peak = minutes.iter().copied().max().unwrap_or(0);
    let cell = |i: usize| {
        let day = start + Duration::days(i as i64);
        let step = if minutes[i] == 0 {
            0
        } else {
            (minutes[i] * 4).div_ceil(peak) as usize
        };
        Cell {
            day,
            minutes: minutes[i],
            step,
            future: day > today,
        }
    };
    (0..35).map(cell).collect()
}

pub fn legend(step: u32, peak: u32) -> String {
    if step == 0 {
        return "0 min".into();
    }
    let (low, high) = ((step - 1) * peak / 4 + 1, step * peak / 4);
    match low.cmp(&high) {
        _ if peak == 0 => String::new(),
        std::cmp::Ordering::Less => format!("{low}–{high} min"),
        std::cmp::Ordering::Equal => format!("{low} min"),
        std::cmp::Ordering::Greater => String::new(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::TimeZone;

    fn day(d: u32) -> NaiveDate {
        NaiveDate::from_ymd_opt(2026, 12, d).unwrap()
    }

    fn session(d: u32, minutes: i64, completed: bool) -> Session {
        let started = Local
            .with_ymd_and_hms(2026, 12, d, 12, 0, 0)
            .unwrap()
            .with_timezone(&Utc);
        Session {
            started,
            ended: started + Duration::minutes(minutes),
            planned_minutes: 25,
            completed,
            ..Default::default()
        }
    }

    #[test]
    fn no_history_is_zero_hours() {
        assert_eq!(hours([].iter().sum::<f64>()), "0.0");
        assert_eq!(hours(90.0), "1.5");
    }

    #[test]
    fn a_streak_grows_once_a_day_and_ends_on_a_missed_day() {
        let mut s = Settings {
            settled_day: Some(day(7)),
            ..Default::default()
        };
        for d in [7, 8] {
            s.sessions.push(session(d, 25, true));
            s.sessions.push(session(d, 25, true));
            s.settle(day(d));
            s.settle(day(d));
        }
        assert_eq!(s.streak, 2);
        s.settle(day(9));
        assert_eq!(s.streak, 2, "today isn't over yet");
        s.settle(day(10));
        assert_eq!(s.streak, 0);
    }

    #[test]
    fn a_skipped_day_keeps_the_streak_and_there_is_one_a_week() {
        let mut s = Settings {
            goal: GoalKind::Minutes,
            goal_target: 30,
            settled_day: Some(day(8)),
            streak: 4,
            ..Default::default()
        };
        assert!(s.can_skip(day(8)));
        s.skipped.push(day(8));
        s.settle(day(9));
        assert_eq!(s.streak, 4);
        assert!(!s.can_skip(day(14)) && s.can_skip(day(15)));
        s.sessions.push(session(9, 20, false));
        s.settle(day(9));
        assert_eq!(
            (s.streak, s.goal_text(day(9)).as_str()),
            (4, "20 / 30 minutes")
        );
        s.sessions.push(session(9, 10, true));
        s.settle(day(9));
        assert_eq!(s.streak, 5);
    }

    #[test]
    fn the_trend_ends_at_the_score_the_app_shows() {
        let sessions = [
            session(10, 25, true),
            session(12, 5, false),
            session(12, 25, true),
        ];
        assert_eq!(
            momentum_trend(&sessions, day(13), 4),
            [10.0, 10.0, 16.5, 16.5]
        );
    }

    #[test]
    fn weeks_start_on_monday_and_the_busiest_day_is_the_top_step() {
        let sessions = [
            session(14, 60, true),
            session(20, 30, true),
            session(21, 5, true),
        ];
        let last = week(&sessions, day(22), 1);
        assert_eq!((last.start, last.sprints, last.minutes), (day(14), 2, 90.0));
        assert_eq!(weeks_back(&sessions, day(22)), 1);
        let cells = heatmap(&sessions, day(22));
        let step = |d| cells.iter().find(|c| c.day == day(d)).unwrap().step;
        assert_eq!((step(14), step(20), step(21), step(19)), (4, 2, 1, 0));
        assert!(cells[34].future && !cells[29].future);
        assert_eq!(
            (legend(1, 60), legend(4, 60)),
            ("1–15 min".into(), "46–60 min".into())
        );
    }

    #[test]
    fn milestones_already_reached_are_not_announced() {
        let mut s = Settings {
            momentum: 120.0,
            ..Default::default()
        };
        s.note_milestones(Utc::now());
        assert!(s.milestones[0].shown);
        s.streak = 7;
        s.note_milestones(Utc::now());
        s.note_milestones(Utc::now());
        assert_eq!(s.milestones.len(), 2);
        assert!(!s.milestones[1].shown);
    }
}
