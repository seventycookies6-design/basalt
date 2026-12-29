//! Time into a sprint, which changing the computer's clock cannot move.
//!
//! A running sprint is timed on a count that only goes forward and includes
//! time asleep (`CLOCK_BOOTTIME`). The wall clock is used once, when Basalt
//! restarts, bounded by the time Basalt itself watched and the sprint's length.

use chrono::{DateTime, Duration, Utc};

#[derive(Clone, Debug)]
pub struct SprintClock {
    started: DateTime<Utc>,
    length: Duration,
    anchor_ms: i64,
    elapsed_at_anchor: Duration,
}

impl SprintClock {
    pub fn started(started: DateTime<Utc>, length: Duration, mono_ms: i64) -> Self {
        Self {
            started,
            length,
            anchor_ms: mono_ms,
            elapsed_at_anchor: Duration::zero(),
        }
    }

    pub fn resumed(
        started: DateTime<Utc>,
        length: Duration,
        watched: Duration,
        wall_now: DateTime<Utc>,
        mono_ms: i64,
    ) -> Self {
        let elapsed = (wall_now - started)
            .max(watched)
            .max(Duration::zero())
            .min(length);
        Self {
            started,
            length,
            anchor_ms: mono_ms,
            elapsed_at_anchor: elapsed,
        }
    }

    pub fn elapsed(&self, mono_ms: i64) -> Duration {
        self.elapsed_at_anchor + Duration::milliseconds((mono_ms - self.anchor_ms).max(0))
    }

    pub fn remaining(&self, mono_ms: i64) -> Duration {
        self.length - self.elapsed(mono_ms)
    }

    pub fn is_over(&self, mono_ms: i64) -> bool {
        self.remaining(mono_ms) <= Duration::zero()
    }

    /// "Now" on the sprint's own timeline. Every rule about the sprint uses this.
    pub fn now(&self, mono_ms: i64) -> DateTime<Utc> {
        self.started + self.elapsed(mono_ms)
    }

    pub fn fraction(&self, mono_ms: i64) -> f32 {
        let total = self.length.num_milliseconds().max(1) as f32;
        (self.elapsed(mono_ms).num_milliseconds() as f32 / total).clamp(0.0, 1.0)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn at(minute: i64) -> DateTime<Utc> {
        DateTime::from_timestamp(1_800_000_000 + minute * 60, 0).unwrap()
    }

    #[test]
    fn a_clock_set_back_before_a_restart_does_not_rewind_the_sprint() {
        let clock = SprintClock::resumed(
            at(0),
            Duration::minutes(25),
            Duration::minutes(10),
            at(-60),
            5_000,
        );
        assert_eq!(clock.elapsed(5_000), Duration::minutes(10));
    }

    #[test]
    fn a_clock_set_forward_ends_the_sprint_at_most() {
        let clock = SprintClock::resumed(
            at(0),
            Duration::minutes(25),
            Duration::minutes(1),
            at(600),
            0,
        );
        assert_eq!(clock.elapsed(0), Duration::minutes(25));
        assert!(clock.is_over(0));
    }

    #[test]
    fn time_only_goes_forward() {
        let clock = SprintClock::started(at(0), Duration::minutes(25), 10_000);
        assert_eq!(clock.elapsed(9_000), Duration::zero());
        assert_eq!(clock.elapsed(70_000), Duration::minutes(1));
        assert_eq!(clock.now(70_000), at(1));
    }
}
