//! Holds the settings and the running sprint, and enforces it from its own
//! thread, so nothing depends on the window being visible or drawn.

use std::collections::VecDeque;
use std::sync::{Arc, Mutex, MutexGuard};
use std::time::Duration as StdDuration;

use basalt_core::blocker::{BlockedApp, Event, Process, Watch, target};
use basalt_core::clock::SprintClock;
use basalt_core::end::{self, EndFlow};
use basalt_core::settings::{RunningSprint, Session, Settings, TERMS_VERSION, Theme};
use basalt_core::shield::Shield;
use basalt_core::sprint::{self, Outcome, StartError};
use basalt_core::store::{Loaded, Store};
use chrono::{Duration, Local, Utc};
use rustix::time::{ClockId, clock_gettime};

use crate::notify::Notifier;
use crate::processes;

const HEARTBEAT_SECONDS: i64 = 30;

/// Milliseconds since the computer started, time asleep included.
pub fn mono_ms() -> i64 {
    let t = clock_gettime(ClockId::Boottime);
    t.tv_sec * 1000 + t.tv_nsec / 1_000_000
}

struct EndPanel {
    opened_ms: i64,
    wait: Duration,
    sentence: String,
}

/// What the window shows about a running sprint.
pub struct Live {
    pub sprint: RunningSprint,
    pub remaining: Duration,
    pub fraction: f32,
    pub flow: EndFlow,
    pub ends_at: String,
    pub warnings: Vec<(String, i64)>,
}

pub struct EndView {
    pub flow: EndFlow,
    pub left: Duration,
    pub sentence: String,
}

pub struct Engine {
    store: Store,
    settings: Settings,
    clock: Option<SprintClock>,
    watch: Watch,
    end_panel: Option<EndPanel>,
    saved_ms: i64,
    /// Blocked apps open now, by name, so Start can say what it will do.
    open_now: Vec<String>,
    activity: VecDeque<String>,
    /// The sprint that just finished, until its summary is closed.
    summary: Option<Session>,
    problem: Option<String>,
    /// Do not disturb is on, so a warning would not be seen.
    paused: bool,
}

impl Engine {
    pub fn new(store: Store, settings: Settings, loaded: Loaded) -> Self {
        let problem = match loaded {
            Loaded::Fresh | Loaded::Ok => None,
            Loaded::FromBackup => Some(
                "Basalt's settings file was damaged, so it went back to the save before it. \
                 Check your blocklist."
                    .to_owned(),
            ),
            Loaded::Unreadable => Some(
                "Basalt's settings could not be read, so it started fresh. The old file is kept \
                 in Basalt's data folder."
                    .to_owned(),
            ),
        };
        let mut engine = Self {
            store,
            settings,
            clock: None,
            watch: Watch::default(),
            end_panel: None,
            saved_ms: mono_ms(),
            open_now: Vec::new(),
            activity: VecDeque::new(),
            summary: None,
            problem,
            paused: false,
        };
        engine.pick_up_sprint();
        engine
    }

    fn pick_up_sprint(&mut self) {
        let Some(r) = &mut self.settings.active_sprint else {
            return;
        };
        let mono = mono_ms();
        let watched = Duration::milliseconds((r.watched() * 60_000.0) as i64);
        let clock = SprintClock::resumed(r.started, r.length(), watched, Utc::now(), mono);
        r.resume(clock.now(mono));
        if clock.is_over(mono) {
            let outcome = r.outcome_at_end();
            self.summary = sprint::finish(&mut self.settings, clock.now(mono), outcome);
        } else {
            self.clock = Some(clock);
        }
        self.save();
    }

    fn save(&mut self) -> bool {
        match self.store.save(&self.settings) {
            Ok(()) => true,
            Err(e) => {
                self.problem = Some(format!(
                    "Basalt couldn't save: {e}. Recent changes may be lost."
                ));
                false
            }
        }
    }

    // ---- what the window reads ----

    pub fn settings(&self) -> &Settings {
        &self.settings
    }

    pub fn data_dir(&self) -> String {
        self.store.dir().display().to_string()
    }

    pub fn open_now(&self) -> &[String] {
        &self.open_now
    }

    pub fn paused(&self) -> bool {
        self.paused
    }

    pub fn activity(&self) -> impl Iterator<Item = &String> {
        self.activity.iter()
    }

    pub fn summary(&self) -> Option<&Session> {
        self.summary.as_ref()
    }

    pub fn problem(&self) -> Option<&str> {
        self.problem.as_deref()
    }

    pub fn live(&self) -> Option<Live> {
        let (sprint, clock) = (self.settings.active_sprint.clone()?, self.clock.as_ref()?);
        let mono = mono_ms();
        let remaining = clock.remaining(mono).max(Duration::zero());
        Some(Live {
            flow: end::flow(sprint.shield, clock.elapsed(mono)),
            remaining,
            fraction: clock.fraction(mono),
            ends_at: (Local::now() + remaining).format("%H:%M").to_string(),
            warnings: self.watch.warnings(mono / 1000),
            sprint,
        })
    }

    pub fn ended_early_recently(&self) -> u32 {
        end::ended_early_recently(&self.settings.sessions, Utc::now())
    }

    pub fn end_view(&self) -> Option<EndView> {
        let panel = self.end_panel.as_ref()?;
        let left = panel.wait - Duration::milliseconds(mono_ms() - panel.opened_ms);
        Some(EndView {
            flow: self.live()?.flow,
            left: left.max(Duration::zero()),
            sentence: panel.sentence.clone(),
        })
    }

    // ---- what the window asks for ----

    pub fn accept_terms(&mut self) {
        self.settings.terms_accepted = TERMS_VERSION.to_owned();
        self.save();
    }

    pub fn dismiss_problem(&mut self) {
        self.problem = None;
    }

    pub fn set_theme(&mut self, theme: Theme) {
        self.settings.theme = theme;
        self.save();
    }

    pub fn set_blocked(&mut self, app: &BlockedApp, blocked: bool) {
        if self.settings.blocklist_locked() || app.protected() {
            return;
        }
        self.settings.blocked_apps.retain(|a| !a.same_app(app));
        if blocked {
            self.settings.blocked_apps.push(app.clone());
            self.settings
                .blocked_apps
                .sort_by_key(|a| a.name.to_lowercase());
        }
        self.save();
    }

    pub fn start(&mut self, minutes: u32, shield: Shield, intention: &str) {
        let now = Utc::now();
        match sprint::start(&mut self.settings, now, minutes, shield, intention) {
            Ok(()) => {}
            Err(StartError::BadLength) => {
                self.problem = Some("Choose between 5 and 240 minutes.".to_owned());
                return;
            }
            Err(StartError::TermsNotAccepted | StartError::AlreadyRunning) => return,
        }
        self.settings.sprint_minutes = minutes;
        self.settings.shield = shield;
        // A sprint that can't be saved wouldn't survive a restart, so it doesn't start.
        if !self.save() {
            self.settings.active_sprint = None;
            return;
        }
        let length = Duration::minutes(minutes as i64);
        self.clock = Some(SprintClock::started(now, length, mono_ms()));
        self.watch = Watch::default();
        self.activity.clear();
        self.summary = None;
    }

    /// The End button: cancels, ends, or opens the panel, by the shield's rules.
    pub fn ask_to_end(&mut self, seed: u64) {
        let Some(live) = self.live() else { return };
        match live.flow {
            EndFlow::Cancel => {
                self.settings.active_sprint = None;
                self.stop_enforcing();
                self.save();
            }
            EndFlow::Immediate => self.finish(Outcome::EndedEarly),
            flow @ (EndFlow::Confirm | EndFlow::Sealed) => {
                self.end_panel = Some(EndPanel {
                    opened_ms: mono_ms(),
                    wait: end::wait(flow, self.ended_early_recently()),
                    sentence: end::sealed_sentence(seed),
                });
            }
        }
    }

    pub fn close_end_panel(&mut self) {
        self.end_panel = None;
    }

    /// "End anyway". The wait and the sentence are checked here, not only drawn.
    pub fn end_anyway(&mut self, typed: &str) {
        let Some(view) = self.end_view() else { return };
        let said = view.flow != EndFlow::Sealed || end::phrase_matches(typed, &view.sentence);
        if view.left <= Duration::zero() && said {
            self.finish(Outcome::EndedEarly);
        }
    }

    pub fn close_summary(&mut self, journal: &str) {
        if let (Some(shown), Some(last)) = (self.summary.take(), self.settings.sessions.last_mut())
            && last.started == shown.started
            && !journal.trim().is_empty()
        {
            last.journal = journal.trim().to_owned();
            self.save();
        }
    }

    /// Deletes everything Basalt keeps. Not during a sprint: it would be a way
    /// round the shield.
    pub fn delete_everything(&mut self) {
        if self.settings.active_sprint.is_some() {
            return;
        }
        match self.store.delete_everything() {
            Ok(()) => {
                self.settings = Settings::default();
                self.summary = None;
                self.open_now.clear();
                self.problem = None;
            }
            Err(e) => self.problem = Some(format!("Basalt couldn't delete its files: {e}.")),
        }
    }

    // ---- the sprint ----

    fn finish(&mut self, outcome: Outcome) {
        let Some(clock) = &self.clock else { return };
        let now = clock.now(mono_ms());
        self.summary = sprint::finish(&mut self.settings, now, outcome);
        self.stop_enforcing();
        self.save();
    }

    fn stop_enforcing(&mut self) {
        self.clock = None;
        self.watch = Watch::default();
        self.end_panel = None;
    }

    fn note(&mut self, line: String) {
        self.activity
            .push_front(format!("{}  {line}", Local::now().format("%H:%M")));
        self.activity.truncate(6);
    }

    /// Moves the sprint on. Returns the title of a finished sprint's notification.
    fn tick(&mut self) -> Option<&'static str> {
        let mono = mono_ms();
        let clock = self.clock.as_ref()?;
        let (now, over) = (clock.now(mono), clock.is_over(mono));
        let r = self.settings.active_sprint.as_mut()?;
        r.note_still_watching(now);
        if over {
            let outcome = r.outcome_at_end();
            self.finish(outcome);
            return Some(if outcome == Outcome::Completed {
                "Sprint complete"
            } else {
                "Sprint over"
            });
        }
        if mono - self.saved_ms >= HEARTBEAT_SECONDS * 1000 {
            self.saved_ms = mono;
            self.save();
        }
        None
    }

    fn sweep(&mut self, running: &[Process]) -> Vec<(BlockedApp, Event)> {
        let apps = self.settings.blocked_apps.clone();
        self.open_now = apps
            .iter()
            .filter(|a| {
                running
                    .iter()
                    .any(|p| target(p, &apps).is_some_and(|t| t.same_app(a)))
            })
            .map(|a| a.name.clone())
            .collect();
        let Some(shield) = self.settings.active_sprint.as_ref().map(|s| s.shield) else {
            return Vec::new();
        };
        // Nobody would see a warning, so nothing is on its way to closing. When
        // notifications come back, open apps are warned from the start.
        if self.paused && shield.closes_apps() {
            self.watch = Watch::default();
            return Vec::new();
        }
        self.watch
            .sweep(mono_ms() / 1000, shield, &apps, running)
            .into_iter()
            .map(|event| {
                let (Event::Notice(i)
                | Event::Warning(i)
                | Event::Close(i, _)
                | Event::Closed(i)
                | Event::StillOpen(i)) = event;
                (apps[i].clone(), event)
            })
            .collect()
    }

    fn count(&mut self, closed: u32, notices: u32) {
        if let Some(r) = &mut self.settings.active_sprint {
            r.apps_closed += closed;
            r.notices += notices;
        }
    }
}

#[derive(Clone)]
pub struct Shared(Arc<Mutex<Engine>>);

impl Shared {
    pub fn new(engine: Engine) -> Self {
        Self(Arc::new(Mutex::new(engine)))
    }

    pub fn lock(&self) -> MutexGuard<'_, Engine> {
        self.0.lock().unwrap_or_else(|e| e.into_inner())
    }

    pub fn run(self, mut notifier: impl Notifier + 'static, changed: impl Fn() + Send + 'static) {
        std::thread::spawn(move || {
            loop {
                self.step(&mut notifier, &processes::running());
                changed();
                std::thread::sleep(StdDuration::from_secs(2));
            }
        });
    }

    /// One pass. Notifications are sent with nothing locked, because a slow
    /// notification service must not freeze the window.
    pub fn step(&self, notifier: &mut impl Notifier, running: &[Process]) {
        if let Some(title) = self.lock().tick() {
            notifier.show("sprint", title, "Open Basalt to see how it went.", false);
        }
        let paused = notifier.paused();
        let events = {
            let mut e = self.lock();
            e.paused = paused;
            e.sweep(running)
        };
        for (app, event) in events {
            let name = &app.name;
            let key = format!("{app:?}");
            match event {
                Event::Notice(_) => {
                    let line = format!("{name} is on your blocklist.");
                    notifier.show(&key, name, &line, false);
                    let mut e = self.lock();
                    e.count(0, 1);
                    e.note(line);
                }
                Event::Warning(_) => {
                    let line = format!("{name} is blocked. It closes in 10 s. Save your work.");
                    let seen = notifier.show(&key, name, &line, true);
                    let mut e = self.lock();
                    if seen {
                        e.note(format!("{name} is blocked. Warned."));
                    } else {
                        // No warning, no close.
                        e.watch.leave_open(&app);
                        e.note(format!("{name} left open: the warning could not be shown."));
                    }
                }
                Event::Close(_, processes) => {
                    // The sprint may have ended since the sweep.
                    let e = self.lock();
                    let wanted = e.settings.active_sprint.is_some()
                        && e.settings.blocked_apps.contains(&app);
                    if wanted {
                        processes.iter().for_each(|p| {
                            processes::ask_to_close(p);
                        });
                    }
                }
                Event::Closed(_) => {
                    let line = format!("{name} closed by the shield.");
                    notifier.show(&key, name, &line, false);
                    let mut e = self.lock();
                    e.count(1, 0);
                    e.note(line);
                }
                Event::StillOpen(_) => {
                    let line = format!("{name} was asked to close and is still open.");
                    notifier.show(&key, name, &line, false);
                    self.lock().note(line);
                }
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use basalt_core::settings::Settings;

    struct Fake {
        works: bool,
        paused: bool,
        shown: Vec<String>,
    }
    impl Notifier for Fake {
        fn show(&mut self, _: &str, _: &str, body: &str, _: bool) -> bool {
            self.shown.push(body.to_owned());
            self.works
        }
        fn paused(&mut self) -> bool {
            self.paused
        }
    }

    fn engine(name: &str, minutes_ago: i64, shield: Shield) -> Shared {
        let dir = std::env::temp_dir().join(format!("basalt-engine-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        let steam = BlockedApp {
            name: "Steam".into(),
            programs: vec!["steam".into()],
            ..Default::default()
        };
        let mut s = Settings {
            terms_accepted: TERMS_VERSION.into(),
            blocked_apps: vec![steam],
            ..Default::default()
        };
        let began = Utc::now() - Duration::minutes(minutes_ago);
        sprint::start(&mut s, began, 60, shield, "").unwrap();
        Shared::new(Engine::new(Store::open(&dir).unwrap(), s, Loaded::Ok))
    }

    #[test]
    fn sealed_needs_the_wait_and_the_sentence() {
        let e = engine("sealed", 10, Shield::Sealed);
        let mut e = e.lock();
        e.ask_to_end(1);
        let sentence = e.end_view().unwrap().sentence;
        e.end_anyway(&sentence);
        assert!(e.live().is_some(), "ended before the wait was over");
        e.end_panel.as_mut().unwrap().opened_ms -= 31_000;
        e.end_anyway("");
        assert!(e.live().is_some(), "ended without the sentence");
        e.end_anyway(&sentence);
        assert!(e.live().is_none());
        assert!(e.settings().sessions[0].ended_early());
    }

    #[test]
    fn a_sealed_sprint_locks_the_blocklist_and_the_data() {
        let e = engine("locked", 10, Shield::Sealed);
        let mut e = e.lock();
        let steam = e.settings().blocked_apps[0].clone();
        e.set_blocked(&steam, false);
        e.delete_everything();
        assert_eq!(e.settings().blocked_apps, [steam]);
    }

    #[test]
    fn a_new_sprint_can_be_cancelled_and_leaves_no_record() {
        let e = engine("cancel", 1, Shield::Sealed);
        let mut e = e.lock();
        e.ask_to_end(1);
        assert!(e.live().is_none() && e.settings().sessions.is_empty());
    }

    #[test]
    fn a_warning_that_cannot_be_shown_closes_nothing() {
        let e = engine("broken", 10, Shield::Firm);
        let steam = [Process {
            pid: 50,
            program: "steam".into(),
            ..Default::default()
        }];
        let mut n = Fake {
            works: false,
            paused: false,
            shown: vec![],
        };
        e.step(&mut n, &steam);
        assert!(e.lock().live().unwrap().warnings.is_empty());
        n = Fake {
            works: true,
            paused: false,
            shown: vec![],
        };
        e.step(&mut n, &steam);
        assert!(n.shown.is_empty());
    }

    #[test]
    fn do_not_disturb_stops_a_countdown_and_it_starts_again_after() {
        let e = engine("quiet", 10, Shield::Firm);
        let steam = [Process {
            pid: 50,
            program: "steam".into(),
            ..Default::default()
        }];
        let mut n = Fake {
            works: true,
            paused: false,
            shown: vec![],
        };
        let warnings = |e: &Shared| e.lock().live().unwrap().warnings.len();
        for (paused, counting, shown) in [(false, 1, 1), (true, 0, 1), (false, 1, 2)] {
            n.paused = paused;
            e.step(&mut n, &steam);
            assert_eq!((warnings(&e), n.shown.len()), (counting, shown));
        }
    }

    #[test]
    fn a_sprint_that_ran_out_while_basalt_was_closed_is_interrupted() {
        let e = engine("closed", 500, Shield::Firm);
        let e = e.lock();
        assert!(e.live().is_none());
        assert!(e.settings().sessions[0].interrupted);
    }
}
