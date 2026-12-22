use chrono::{DateTime, Utc};
use serde::{Deserialize, Serialize};

use crate::blocker::BlockedApp;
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

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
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
    #[serde(default)]
    pub intention: String,
    #[serde(default)]
    pub journal: String,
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
}

#[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default)]
pub struct Settings {
    pub schema: u32,
    pub terms_accepted: String,
    pub theme: Theme,
    pub sprint_minutes: u32,
    pub shield: Shield,
    pub blocked_apps: Vec<BlockedApp>,
    pub momentum: f64,
    pub active_sprint: Option<RunningSprint>,
    pub sessions: Vec<Session>,
}

pub const SCHEMA: u32 = 1;

impl Default for Settings {
    fn default() -> Self {
        Self {
            schema: SCHEMA,
            terms_accepted: String::new(),
            theme: Theme::System,
            sprint_minutes: 25,
            shield: Shield::Firm,
            blocked_apps: Vec::new(),
            momentum: 0.0,
            active_sprint: None,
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
}
