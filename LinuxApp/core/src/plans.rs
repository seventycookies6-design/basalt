//! Blocklists, presets and schedules: what a person sets up ahead of time.

use chrono::{DateTime, Datelike, Duration, NaiveDate, TimeZone, Utc, Weekday};
use serde::{Deserialize, Serialize};

use crate::blocker::BlockedApp;
use crate::settings::{MAX_MINUTES, MIN_MINUTES, Settings};
use crate::shield::Shield;

pub const MAX_NAME: usize = 40;
pub const CYCLES: [u32; 4] = [0, 2, 3, 4];

#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Profile {
    pub id: String,
    pub name: String,
    pub apps: Vec<BlockedApp>,
}

/// A preset. "Template" in the code, as in the Windows app.
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Template {
    pub id: String,
    pub name: String,
    pub minutes: u32,
    pub shield: Shield,
    pub cycle: u32,
    pub break_minutes: u32,
    /// Empty: whichever blocklist is in use.
    pub profile: String,
    pub built_in: String,
}

impl Default for Template {
    fn default() -> Self {
        Self {
            id: String::new(),
            name: String::new(),
            minutes: 25,
            shield: Shield::Firm,
            cycle: 0,
            break_minutes: 5,
            profile: String::new(),
            built_in: String::new(),
        }
    }
}

impl Template {
    pub fn detail(&self) -> String {
        format!("{} min at {}", self.minutes, self.shield.name())
    }

    fn built_ins() -> [Template; 3] {
        let make = |name: &str, key: &str, minutes, shield, cycle, break_minutes| Template {
            id: new_id(),
            name: name.into(),
            built_in: key.into(),
            minutes,
            shield,
            cycle,
            break_minutes,
            profile: String::new(),
        };
        [
            make("Homework evening", "homework", 45, Shield::Firm, 3, 10),
            make("Exam prep", "exam", 90, Shield::Sealed, 0, 5),
            make("Light study", "light", 25, Shield::Soft, 0, 5),
        ]
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Schedule {
    pub id: String,
    pub template: String,
    pub days: Vec<Weekday>,
    pub minute: u32,
    pub ask_first: bool,
    pub enabled: bool,
    pub skipped: Vec<NaiveDate>,
}

impl Default for Schedule {
    fn default() -> Self {
        Self {
            id: String::new(),
            template: String::new(),
            days: Vec::new(),
            minute: 17 * 60,
            ask_first: true,
            enabled: true,
            skipped: Vec::new(),
        }
    }
}

pub fn new_id() -> String {
    use std::hash::{BuildHasher, Hasher};
    // Each RandomState is seeded by the system.
    let part = || {
        std::collections::hash_map::RandomState::new()
            .build_hasher()
            .finish()
    };
    format!("{:016x}{:016x}", part(), part())
}

pub fn clean_name(name: &str, or: &str) -> String {
    let cut: String = name.trim().chars().take(MAX_NAME).collect();
    if cut.is_empty() {
        or.to_owned()
    } else {
        cut.trim_end().to_owned()
    }
}

fn unique(wanted: String, taken: impl Fn(&str) -> bool) -> String {
    if !taken(&wanted) {
        return wanted;
    }
    (2..1000)
        .map(|n| {
            let suffix = format!(" {n}");
            let head: String = wanted.chars().take(MAX_NAME - suffix.len()).collect();
            head.trim_end().to_owned() + &suffix
        })
        .find(|name| !taken(name))
        .unwrap_or(wanted)
}

impl Settings {
    /// Makes sure there is a blocklist in use and the presets are in order.
    /// Run after every load.
    pub fn put_in_order(&mut self) {
        if self.profiles.is_empty() {
            self.profiles.push(Profile {
                id: new_id(),
                name: "Default".into(),
                apps: std::mem::take(&mut self.blocked_apps),
            });
        }
        for p in &mut self.profiles {
            if p.id.is_empty() {
                p.id = new_id();
            }
        }
        if !self.profiles.iter().any(|p| p.id == self.active_profile) {
            self.active_profile = self.profiles[0].id.clone();
        }
        if !self.templates_seeded {
            self.restore_built_ins();
            self.templates_seeded = true;
        }
        for t in &mut self.templates {
            if t.id.is_empty() {
                t.id = new_id();
            }
            t.name = clean_name(&t.name, "Untitled template");
            t.minutes = t.minutes.clamp(MIN_MINUTES, MAX_MINUTES);
            t.break_minutes = t.break_minutes.clamp(1, 60);
            if !CYCLES.contains(&t.cycle) {
                t.cycle = 0;
            }
        }
        let known: Vec<_> = self.templates.iter().map(|t| t.id.clone()).collect();
        self.schedules.retain(|s| known.contains(&s.template));
        for s in &mut self.schedules {
            if s.id.is_empty() {
                s.id = new_id();
            }
            s.minute = s.minute.min(24 * 60 - 1);
        }
    }

    pub fn profile(&self, id: &str) -> Option<&Profile> {
        self.profiles.iter().find(|p| p.id == id)
    }

    /// The blocklist in use. `put_in_order` makes sure there is one.
    pub fn active(&self) -> &Profile {
        self.profile(&self.active_profile)
            .unwrap_or(&self.profiles[0])
    }

    pub fn unique_profile_name(&self, wanted: &str, except: &str) -> String {
        let taken = |n: &str| {
            self.profiles
                .iter()
                .any(|p| p.id != except && p.name.to_lowercase() == n.to_lowercase())
        };
        unique(clean_name(wanted, "Default"), taken)
    }

    pub fn unique_template_name(&self, wanted: &str, except: &str) -> String {
        let taken = |n: &str| {
            self.templates
                .iter()
                .any(|t| t.id != except && t.name.to_lowercase() == n.to_lowercase())
        };
        unique(clean_name(wanted, "Untitled template"), taken)
    }

    pub fn add_profile(&mut self, name: &str, apps: Vec<BlockedApp>) -> String {
        let id = new_id();
        let name = self.unique_profile_name(name, "");
        self.profiles.push(Profile {
            id: id.clone(),
            name,
            apps,
        });
        id
    }

    /// The last blocklist can't be deleted.
    pub fn remove_profile(&mut self, id: &str) -> bool {
        if self.profiles.len() <= 1 || self.profile(id).is_none() {
            return false;
        }
        self.profiles.retain(|p| p.id != id);
        if self.active_profile == id {
            self.active_profile = self.profiles[0].id.clone();
        }
        true
    }

    pub fn template(&self, id: &str) -> Option<&Template> {
        self.templates.iter().find(|t| t.id == id)
    }

    pub fn missing_built_ins(&self) -> usize {
        Template::built_ins()
            .iter()
            .filter(|b| !self.templates.iter().any(|t| t.built_in == b.built_in))
            .count()
    }

    pub fn restore_built_ins(&mut self) -> usize {
        let mut added = 0;
        for mut t in Template::built_ins() {
            if !self
                .templates
                .iter()
                .any(|have| have.built_in == t.built_in)
            {
                t.name = self.unique_template_name(&t.name, "");
                self.templates.push(t);
                added += 1;
            }
        }
        added
    }

    /// Its schedules go with it. Returns how many.
    pub fn remove_template(&mut self, id: &str) -> usize {
        self.templates.retain(|t| t.id != id);
        let before = self.schedules.len();
        self.schedules.retain(|s| s.template != id);
        before - self.schedules.len()
    }
}

// ---- when schedules start ----

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Due {
    /// It starts within five minutes: say so first.
    HeadsUp,
    Start,
    /// Its start passed while the computer slept or Basalt was closed.
    Missed,
}

pub const HEADS_UP_MINUTES: i64 = 5;
const LATE_MINUTES: i64 = 30;

impl Schedule {
    fn start_on<Z: TimeZone>(&self, day: NaiveDate, zone: &Z) -> Option<DateTime<Utc>> {
        if !self.days.contains(&day.weekday()) || self.skipped.contains(&day) {
            return None;
        }
        let local = day.and_hms_opt(0, 0, 0)? + Duration::minutes(self.minute as i64);
        // A time the clocks skip moves to the first one that exists; a time
        // that happens twice means the first.
        (0..24 * 60).find_map(|later| {
            zone.from_local_datetime(&(local + Duration::minutes(later)))
                .earliest()
                .map(|t| t.with_timezone(&Utc))
        })
    }

    pub fn next<Z: TimeZone>(&self, after: DateTime<Utc>, zone: &Z) -> Option<DateTime<Utc>> {
        let today = after.with_timezone(zone).date_naive();
        (0..=8)
            .filter_map(|i| self.start_on(today + Duration::days(i), zone))
            .find(|start| *start > after)
    }

    pub fn skip(&mut self, day: NaiveDate) {
        if !self.skipped.contains(&day) {
            self.skipped.push(day);
        }
        self.skipped.retain(|d| *d >= day - Duration::days(14));
        self.skipped.sort();
    }
}

/// What the schedules ask for, given when they were last looked at.
pub fn due<Z: TimeZone>(
    schedules: &[Schedule],
    last: DateTime<Utc>,
    now: DateTime<Utc>,
    zone: &Z,
) -> Vec<(Due, String, DateTime<Utc>)> {
    let last = last.clamp(now - Duration::days(8), now);
    let gap = now - last > Duration::minutes(1);
    let mut out = Vec::new();
    let mut missed: Option<(String, DateTime<Utc>)> = None;
    for s in schedules.iter().filter(|s| s.enabled) {
        if let Some(next) = s.next(now, zone).filter(|_| s.ask_first)
            && next - now <= Duration::minutes(HEADS_UP_MINUTES)
        {
            out.push((Due::HeadsUp, s.id.clone(), next));
        }
        let mut from = last;
        while let Some(start) = s.next(from, zone).filter(|t| *t <= now) {
            from = start;
            if !gap {
                out.push((Due::Start, s.id.clone(), start));
            } else if now - start <= Duration::minutes(LATE_MINUTES)
                && missed.as_ref().is_none_or(|m| start > m.1)
            {
                missed = Some((s.id.clone(), start));
            }
        }
    }
    // Only the latest: a list of missed sprints helps nobody.
    out.extend(missed.map(|(id, start)| (Due::Missed, id, start)));
    out.sort_by(|a, b| (a.2, &a.1).cmp(&(b.2, &b.1)));
    out
}

pub fn offer_expired(start: DateTime<Utc>, now: DateTime<Utc>) -> bool {
    now - start > Duration::minutes(LATE_MINUTES)
}

/// Whether a time of day is inside a window, which can pass midnight.
pub fn in_window(now: u32, start: u32, end: u32) -> bool {
    if start <= end {
        now >= start && now < end
    } else {
        now >= start || now < end
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use chrono::FixedOffset;

    fn settings() -> Settings {
        let mut s = Settings::default();
        s.put_in_order();
        s
    }

    fn at(day: u32, hour: u32, minute: u32) -> DateTime<Utc> {
        Utc.with_ymd_and_hms(2026, 12, day, hour, minute, 0)
            .unwrap()
    }

    fn weekday_five(ask_first: bool) -> Schedule {
        // 21 December 2026 is a Monday.
        Schedule {
            id: "s".into(),
            days: vec![Weekday::Mon],
            ask_first,
            ..Default::default()
        }
    }

    #[test]
    fn the_first_previews_blocklist_is_kept() {
        let app = BlockedApp {
            name: "Steam".into(),
            ..Default::default()
        };
        let mut s = Settings {
            blocked_apps: vec![app.clone()],
            ..Default::default()
        };
        s.put_in_order();
        assert_eq!(s.active().apps, [app]);
        assert_eq!(
            (s.active().name.as_str(), s.templates.len()),
            ("Default", 3)
        );
        let before = s.clone();
        s.put_in_order();
        assert_eq!(s, before);
    }

    #[test]
    fn there_is_always_a_blocklist_in_use() {
        let mut s = settings();
        let first = s.active_profile.clone();
        assert!(!s.remove_profile(&first));
        let exams = s.add_profile("default", vec![]);
        assert_eq!(s.profile(&exams).unwrap().name, "default 2");
        assert!(s.remove_profile(&first));
        assert_eq!(s.active().id, exams);
    }

    #[test]
    fn a_preset_takes_its_schedules_with_it_and_built_ins_come_back_once() {
        let mut s = settings();
        let id = s.templates[0].id.clone();
        s.schedules.push(Schedule {
            template: id.clone(),
            ..weekday_five(true)
        });
        assert_eq!(s.remove_template(&id), 1);
        assert_eq!((s.restore_built_ins(), s.restore_built_ins()), (1, 0));
    }

    #[test]
    fn a_schedule_warns_starts_once_and_offers_what_was_missed() {
        let s = [weekday_five(true)];
        let kinds =
            |last, now| -> Vec<Due> { due(&s, last, now, &Utc).iter().map(|d| d.0).collect() };
        assert_eq!(kinds(at(21, 16, 54), at(21, 16, 54)), []);
        assert_eq!(kinds(at(21, 16, 55), at(21, 16, 55)), [Due::HeadsUp]);
        assert_eq!(kinds(at(21, 16, 59), at(21, 17, 0)), [Due::Start]);
        assert_eq!(kinds(at(21, 17, 0), at(21, 17, 1)), []);
        // Woke from sleep: offered, never started by itself.
        assert_eq!(kinds(at(21, 12, 0), at(21, 17, 20)), [Due::Missed]);
        assert_eq!(kinds(at(21, 12, 0), at(21, 18, 0)), []);
    }

    #[test]
    fn a_skipped_day_stays_quiet_and_the_next_week_does_not() {
        let mut s = weekday_five(true);
        s.skip(NaiveDate::from_ymd_opt(2026, 12, 21).unwrap());
        assert_eq!(s.next(at(21, 12, 0), &Utc), Some(at(28, 17, 0)));
        let zone = FixedOffset::west_opt(6 * 3600).unwrap();
        assert_eq!(
            weekday_five(true).next(at(21, 12, 0), &zone),
            Some(at(21, 23, 0))
        );
    }

    #[test]
    fn a_sleep_window_can_pass_midnight() {
        let inside = |h: u32| in_window(h * 60, 22 * 60, 6 * 60);
        assert!(inside(23) && inside(2) && !inside(6) && !inside(12));
        assert!(!in_window(13 * 60, 14 * 60, 15 * 60));
    }
}
