use std::collections::BTreeMap;

use chrono::{DateTime, NaiveDate, Utc};
use serde::{Deserialize, Serialize};

use crate::blocker::BlockedApp;
use crate::plans::{Profile, Schedule, Template};
use crate::progress::{Earned, GoalKind};
use crate::shield::Shield;

/// Bump when the wording on the terms screen changes materially.
pub const TERMS_VERSION: &str = "linux-preview-1";

pub const MIN_MINUTES: u32 = 5;
pub const MAX_MINUTES: u32 = 240;
pub const PRESETS: [u32; 5] = [15, 25, 45, 60, 90];

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Theme {
    #[default]
    System,
    Light,
    Dark,
}

#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
pub struct Session {
    pub started: DateTime<Utc>,
    pub ended: DateTime<Utc>,
    pub planned_minutes: u32,
    pub shield: Shield,
    pub completed: bool,
    #[serde(default)]
    pub interrupted: bool,
    #[serde(default)]
    pub apps_closed: u32,
    #[serde(default)]
    pub notices: u32,
    /// "Back to work" on the Soft notice.
    #[serde(default)]
    pub turned_back: u32,
    #[serde(default)]
    pub intention: String,
    #[serde(default)]
    pub journal: String,
    /// The score before it, so "today" can be told from the rest.
    #[serde(default)]
    pub momentum_at_start: Option<f64>,
}

impl Session {
    pub fn ended_early(&self) -> bool {
        !self.completed && !self.interrupted
    }

    pub fn minutes(&self) -> f64 {
        (self.ended - self.started).num_seconds().max(0) as f64 / 60.0
    }

    pub fn outcome(&self) -> &'static str {
        if self.completed {
            "Completed"
        } else if self.interrupted {
            "Interrupted"
        } else {
            "Ended early"
        }
    }
}

/// A sprint in progress, saved so it survives a crash or a restart.
#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct RunningSprint {
    pub started: DateTime<Utc>,
    pub planned_minutes: u32,
    pub shield: Shield,
    #[serde(default)]
    pub intention: String,
    pub last_seen: DateTime<Utc>,
    #[serde(default)]
    pub watched_minutes: f64,
    #[serde(default)]
    pub apps_closed: u32,
    #[serde(default)]
    pub notices: u32,
    #[serde(default)]
    pub turned_back: u32,
    /// The blocklist it began with. Empty in the first preview's data.
    #[serde(default)]
    pub profile: String,
    #[serde(default)]
    pub momentum_at_start: f64,
    #[serde(default)]
    pub cycle: Cycle,
}

/// Sprints in a row with breaks between them.
#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Cycle {
    /// 0 when there is no cycle.
    pub planned: u32,
    pub done: u32,
    /// A preset's own break length.
    pub break_minutes: Option<u32>,
}

impl Cycle {
    pub fn on(&self) -> bool {
        self.planned > 1
    }

    pub fn more(&self) -> bool {
        self.on() && self.done < self.planned
    }

    /// "Sprint 2 of 3", or nothing outside a cycle.
    pub fn label(&self) -> String {
        if self.on() {
            format!(
                "Sprint {} of {}",
                (self.done + 1).min(self.planned),
                self.planned
            )
        } else {
            String::new()
        }
    }
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
pub struct RunningBreak {
    pub started: DateTime<Utc>,
    pub minutes: u32,
    pub cycle: Cycle,
}

/// The kinds of notification that can be switched off one at a time.
#[derive(Clone, Copy, Debug, PartialEq, Eq, PartialOrd, Ord, Serialize, Deserialize)]
pub enum Notice {
    SprintStarted,
    FiveMinutesLeft,
    SprintComplete,
    SprintInterrupted,
    BreakOver,
    ScheduledSprint,
    AppClosing,
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Settings {
    pub schema: u32,
    pub terms_accepted: String,
    pub theme: Theme,
    pub sprint_minutes: u32,
    pub last_custom_minutes: u32,
    pub shield: Shield,
    pub cycle_sprints: u32,
    pub short_break: u32,
    pub long_break: u32,

    /// The first preview's only blocklist. Moved into a profile on load.
    #[serde(skip_serializing_if = "Vec::is_empty")]
    pub blocked_apps: Vec<BlockedApp>,
    pub profiles: Vec<Profile>,
    pub active_profile: String,
    pub templates: Vec<Template>,
    pub templates_seeded: bool,
    pub schedules: Vec<Schedule>,
    pub schedules_checked: Option<DateTime<Utc>>,
    pub sleep_on: bool,
    /// Minutes into the day.
    pub sleep_start: u32,
    pub sleep_end: u32,

    pub momentum: f64,
    pub completed_in_a_row: u32,
    pub streak: u32,
    pub settled_day: Option<NaiveDate>,
    pub counted_day: Option<NaiveDate>,
    pub goal: GoalKind,
    pub goal_target: u32,
    pub skipped: Vec<NaiveDate>,
    pub milestones: Vec<Earned>,
    pub milestones_seeded: bool,
    /// How often each app has been caught, by its key.
    pub caught: BTreeMap<String, Caught>,

    pub notifications: bool,
    pub notices_off: Vec<Notice>,
    pub soft_notice: bool,
    pub keep_running: bool,
    pub backups: bool,
    pub welcomed: bool,
    pub window: Option<(f32, f32)>,
    pub maximized: bool,

    pub active_sprint: Option<RunningSprint>,
    pub active_break: Option<RunningBreak>,
    pub sessions: Vec<Session>,
}

#[derive(Clone, Debug, Default, PartialEq, Serialize, Deserialize)]
pub struct Caught {
    pub name: String,
    pub times: u32,
}

/// 2 added blocklists, presets, schedules and goals. The first preview refuses
/// to open it, so going back to it can't lose them.
pub const SCHEMA: u32 = 2;

impl Default for Settings {
    fn default() -> Self {
        Self {
            schema: SCHEMA,
            terms_accepted: String::new(),
            theme: Theme::System,
            sprint_minutes: 25,
            last_custom_minutes: 30,
            shield: Shield::Firm,
            cycle_sprints: 0,
            short_break: 5,
            long_break: 15,
            blocked_apps: Vec::new(),
            profiles: Vec::new(),
            active_profile: String::new(),
            templates: Vec::new(),
            templates_seeded: false,
            schedules: Vec::new(),
            schedules_checked: None,
            sleep_on: false,
            sleep_start: 22 * 60,
            sleep_end: 6 * 60,
            momentum: 0.0,
            completed_in_a_row: 0,
            streak: 0,
            settled_day: None,
            counted_day: None,
            goal: GoalKind::Off,
            goal_target: 0,
            skipped: Vec::new(),
            milestones: Vec::new(),
            milestones_seeded: false,
            caught: BTreeMap::new(),
            notifications: true,
            notices_off: Vec::new(),
            soft_notice: true,
            keep_running: true,
            backups: true,
            welcomed: false,
            window: None,
            maximized: false,
            active_sprint: None,
            active_break: None,
            sessions: Vec::new(),
        }
    }
}

impl Settings {
    pub fn terms_ok(&self) -> bool {
        self.terms_accepted == TERMS_VERSION
    }

    /// Sealed locks the blocklist while it runs.
    pub fn blocklist_locked(&self) -> bool {
        self.active_sprint
            .as_ref()
            .is_some_and(|s| s.shield == Shield::Sealed)
    }

    pub fn tells(&self, what: Notice) -> bool {
        self.notifications && !self.notices_off.contains(&what)
    }
}
