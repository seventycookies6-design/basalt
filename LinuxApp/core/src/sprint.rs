//! Starting, finishing and recovering a sprint.

use chrono::{DateTime, Duration, Utc};

use crate::end::momentum_after_ending_early;
use crate::round1;
use crate::settings::{Cycle, MAX_MINUTES, MIN_MINUTES, RunningSprint, Session, Settings};
use crate::shield::Shield;

/// A gap longer than this between two heartbeats was sleep or a crash, and
/// counts as only this much watched time.
const HEARTBEAT_CAP_SECONDS: i64 = 60;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum StartError {
    TermsNotAccepted,
    AlreadyRunning,
    BadLength,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Outcome {
    Completed,
    EndedEarly,
    /// The time ran out while Basalt was not running to enforce it.
    Interrupted,
}

impl RunningSprint {
    pub fn length(&self) -> Duration {
        Duration::minutes(self.planned_minutes as i64)
    }

    pub fn ends(&self) -> DateTime<Utc> {
        self.started + self.length()
    }

    pub fn watched(&self) -> f64 {
        self.watched_minutes.clamp(0.0, self.planned_minutes as f64)
    }

    /// How a sprint whose time has run out is recorded. It counts as finished
    /// only if Basalt was there to enforce at least half of it.
    pub fn outcome_at_end(&self) -> Outcome {
        if self.watched() >= self.planned_minutes as f64 / 2.0 {
            Outcome::Completed
        } else {
            Outcome::Interrupted
        }
    }

    /// Picks a sprint up after a restart. The time Basalt was closed earns nothing.
    pub fn resume(&mut self, now: DateTime<Utc>) {
        self.watched_minutes = self.watched();
        self.last_seen = now;
    }

    pub fn note_still_watching(&mut self, now: DateTime<Utc>) {
        let gap = (now - self.last_seen).num_milliseconds();
        if gap > 0 {
            self.watched_minutes += gap.min(HEARTBEAT_CAP_SECONDS * 1000) as f64 / 60_000.0;
        }
        self.last_seen = now;
    }
}

pub fn momentum_gain(planned_minutes: u32) -> f64 {
    10.0 * (planned_minutes as f64 / 25.0).clamp(0.5, 3.0)
}

pub fn start(
    s: &mut Settings,
    now: DateTime<Utc>,
    minutes: u32,
    shield: Shield,
    intention: &str,
    cycle: Cycle,
) -> Result<(), StartError> {
    if !s.terms_ok() {
        return Err(StartError::TermsNotAccepted);
    }
    if s.active_sprint.is_some() {
        return Err(StartError::AlreadyRunning);
    }
    if !(MIN_MINUTES..=MAX_MINUTES).contains(&minutes) {
        return Err(StartError::BadLength);
    }
    s.active_sprint = Some(RunningSprint {
        started: now,
        planned_minutes: minutes,
        shield,
        intention: intention
            .trim()
            .chars()
            .take(80)
            .collect::<String>()
            .trim()
            .to_owned(),
        last_seen: now,
        watched_minutes: 0.0,
        apps_closed: 0,
        notices: 0,
        turned_back: 0,
        profile: s.active_profile.clone(),
        momentum_at_start: s.momentum,
        cycle,
    });
    s.active_break = None;
    Ok(())
}

/// `now` is the sprint's own time (`SprintClock::now`), not the wall clock.
pub fn finish(s: &mut Settings, now: DateTime<Utc>, outcome: Outcome) -> Option<Session> {
    let r = s.active_sprint.take()?;
    let ended = match outcome {
        Outcome::Interrupted => r.started + Duration::milliseconds((r.watched() * 60_000.0) as i64),
        _ => now.min(r.ends()),
    };
    match outcome {
        Outcome::Completed => s.momentum = round1(s.momentum + momentum_gain(r.planned_minutes)),
        Outcome::EndedEarly => s.momentum = momentum_after_ending_early(s.momentum, r.shield),
        Outcome::Interrupted => {}
    }
    let session = Session {
        started: r.started,
        ended,
        planned_minutes: r.planned_minutes,
        shield: r.shield,
        completed: outcome == Outcome::Completed,
        interrupted: outcome == Outcome::Interrupted,
        apps_closed: r.apps_closed,
        notices: r.notices,
        turned_back: r.turned_back,
        intention: r.intention,
        journal: String::new(),
        momentum_at_start: Some(r.momentum_at_start),
    };
    s.sessions.push(session.clone());
    s.completed_in_a_row = if session.completed {
        s.completed_in_a_row + 1
    } else {
        0
    };
    Some(session)
}

/// A preset's own break length always holds. Otherwise every fourth sprint
/// finished in a row earns the long break. The second value says it is that one.
pub fn break_after(s: &Settings, cycle: &Cycle) -> (u32, bool) {
    if let Some(minutes) = cycle.break_minutes {
        return (minutes, false);
    }
    let long = s.completed_in_a_row > 0 && s.completed_in_a_row.is_multiple_of(4);
    (if long { s.long_break } else { s.short_break }, long)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::settings::TERMS_VERSION;

    fn at(minute: i64) -> DateTime<Utc> {
        DateTime::from_timestamp(1_800_000_000 + minute * 60, 0).unwrap()
    }

    fn running(minutes: u32, shield: Shield) -> Settings {
        let mut s = Settings {
            terms_accepted: TERMS_VERSION.into(),
            ..Default::default()
        };
        start(&mut s, at(0), minutes, shield, " essay ", Cycle::default()).unwrap();
        s
    }

    #[test]
    fn nothing_starts_before_the_terms_are_accepted() {
        let mut s = Settings::default();
        assert_eq!(
            start(&mut s, at(0), 25, Shield::Firm, "", Cycle::default()),
            Err(StartError::TermsNotAccepted)
        );
        assert!(s.active_sprint.is_none());
    }

    #[test]
    fn a_second_sprint_cannot_replace_the_first() {
        let mut s = running(25, Shield::Sealed);
        assert_eq!(
            start(&mut s, at(1), 25, Shield::Soft, "", Cycle::default()),
            Err(StartError::AlreadyRunning)
        );
        assert!(s.blocklist_locked());
    }

    #[test]
    fn finishing_adds_momentum_by_length() {
        for (minutes, gain) in [(5, 5.0), (25, 10.0), (60, 24.0), (240, 30.0)] {
            let mut s = running(minutes, Shield::Firm);
            let done = finish(&mut s, at(500), Outcome::Completed).unwrap();
            assert_eq!(s.momentum, gain);
            assert_eq!(done.minutes(), minutes as f64);
            assert_eq!(done.intention, "essay");
        }
    }

    #[test]
    fn an_interrupted_sprint_costs_nothing_and_records_only_watched_time() {
        let mut s = running(60, Shield::Sealed);
        s.momentum = 50.0;
        s.active_sprint.as_mut().unwrap().watched_minutes = 10.0;
        assert_eq!(
            s.active_sprint.as_ref().unwrap().outcome_at_end(),
            Outcome::Interrupted
        );
        let session = finish(&mut s, at(60), Outcome::Interrupted).unwrap();
        assert_eq!((s.momentum, session.minutes()), (50.0, 10.0));
        assert!(!session.ended_early());
    }

    #[test]
    fn a_long_gap_earns_one_minute_at_most() {
        let mut s = running(60, Shield::Firm);
        let r = s.active_sprint.as_mut().unwrap();
        r.note_still_watching(at(45));
        assert_eq!(r.watched(), 1.0);
        r.note_still_watching(at(10));
        assert_eq!(r.watched(), 1.0);
    }
}
