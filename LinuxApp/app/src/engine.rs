//! Holds the settings, the running sprint, breaks and schedules, and enforces
//! them from its own thread, so nothing depends on the window being drawn.

use std::collections::{HashSet, VecDeque};
use std::sync::{Arc, Mutex, MutexGuard};
use std::time::Duration as StdDuration;

use basalt_core::blocker::{BlockedApp, Event, GRACE_SECONDS, Process, Watch, target};
use basalt_core::clock::SprintClock;
use basalt_core::end::{self, EndFlow};
use basalt_core::plans::{self, Due, in_window};
use basalt_core::settings::{
    Caught, Cycle, Notice, RunningBreak, RunningSprint, Session, Settings, TERMS_VERSION,
};
use basalt_core::shield::Shield;
use basalt_core::sprint::{self, Outcome, StartError};
use basalt_core::store::{Loaded, Store};
use basalt_core::text;
use chrono::{DateTime, Duration, Local, NaiveDateTime, Timelike, Utc};

use crate::processes;
pub use crate::system::mono_ms;

const HEARTBEAT_SECONDS: i64 = 30;
const TOAST_SECONDS: i64 = 4;

/// Shows notifications. `false` means nobody saw it.
pub trait Notifier: Send {
    fn show(&mut self, about: &str, title: &str, body: &str, urgent: bool) -> bool;

    /// Whether notifications are being held back, as far as the system says.
    fn paused(&mut self) -> bool {
        false
    }
}

fn new_watch() -> Watch {
    if cfg!(windows) {
        Watch::that_ends_apps()
    } else {
        Watch::default()
    }
}

fn now_local() -> NaiveDateTime {
    Local::now().naive_local()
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
    /// The share still to go, from 1 to 0.
    pub left: f32,
    pub flow: EndFlow,
    pub until: String,
    pub warnings: Vec<(String, i64)>,
}

pub struct BreakView {
    pub remaining: Duration,
    pub left: f32,
    pub until: String,
    pub cycle: Cycle,
}

pub struct EndView {
    pub flow: EndFlow,
    pub left: Duration,
    pub sentence: String,
    pub minutes_left: i64,
    pub momentum: (f64, f64),
}

/// The break card, when a break isn't running.
#[derive(Clone)]
pub struct Offer {
    pub minutes: u32,
    pub long: bool,
    pub cycle: Cycle,
    /// The break ended long ago, so the next sprint waits to be asked for.
    pub paused: bool,
}

/// A scheduled sprint waiting for an answer.
#[derive(Clone)]
pub struct Card {
    pub schedule: String,
    pub start: DateTime<Utc>,
    pub title: String,
    pub text: String,
    named: Vec<String>,
}

/// A sprint someone asked for, held while they are asked about open apps.
#[derive(Clone)]
struct Request {
    cycle: Cycle,
    intention: String,
}

#[derive(Default)]
struct Stopped {
    name: String,
    closed: u32,
    nudged: u32,
    left_open: bool,
}

pub struct Engine {
    store: Store,
    settings: Settings,
    clock: Option<SprintClock>,
    break_clock: Option<SprintClock>,
    watch: Watch,
    enforcing: Option<Shield>,
    end_panel: Option<EndPanel>,
    quit_after: bool,
    saved_ms: i64,
    settled: Option<chrono::NaiveDate>,
    /// Blocked apps open now, by name.
    open_now: Vec<String>,
    /// Why nothing is running, in front of "Nothing is blocked."
    lead: &'static str,
    resumed: bool,
    five_left_said: bool,
    /// The sprint that just finished, until its summary is closed.
    summary: Option<Session>,
    /// What is being typed under it. Here, so a sprint that starts by itself
    /// can keep it.
    pub note: String,
    stopped: Vec<Stopped>,
    offer: Option<Offer>,
    question: Option<Request>,
    card: Option<Card>,
    /// A scheduled start that came while something else was running.
    held: Option<(String, DateTime<Utc>)>,
    cards_shown: HashSet<(String, DateTime<Utc>)>,
    /// A preset's break length, for the next sprint only.
    preset_break: Option<u32>,
    toast: Option<(String, i64)>,
    outbox: VecDeque<(Notice, String, String)>,
    problem: Option<(String, String)>,
    /// Do not disturb is on, so a warning would not be seen.
    paused: bool,
}

impl Engine {
    pub fn new(store: Store, mut settings: Settings, loaded: Loaded) -> Self {
        let kept = "The unreadable file was kept in Basalt's data folder.";
        let problem = match loaded {
            Loaded::Fresh | Loaded::Ok => None,
            Loaded::FromBackup => Some((
                "Basalt restored a backup".to_owned(),
                format!(
                    "The settings file could not be read, so Basalt went back to the save before \
                     it. Sprints and changes made after that are missing. {kept}"
                ),
            )),
            Loaded::FromCopy => Some((
                "Basalt restored a backup".to_owned(),
                format!(
                    "The settings file could not be read, so Basalt went back to its newest \
                     daily copy. Sprints and changes made after that are missing. {kept}"
                ),
            )),
            Loaded::Unreadable => Some((
                "Basalt could not read its settings".to_owned(),
                format!(
                    "The settings file could not be read and there was no backup Basalt could \
                     read either, so it started fresh. {kept}"
                ),
            )),
        };
        settings.put_in_order();
        settings.schema = basalt_core::settings::SCHEMA;
        let now = Utc::now();
        settings.schedules_checked = Some(settings.schedules_checked.unwrap_or(now).min(now));
        settings.note_milestones(now);
        let mut engine = Self {
            store,
            settings,
            clock: None,
            break_clock: None,
            watch: new_watch(),
            enforcing: None,
            end_panel: None,
            quit_after: false,
            saved_ms: mono_ms(),
            settled: None,
            open_now: Vec::new(),
            lead: "",
            resumed: false,
            five_left_said: false,
            summary: None,
            note: String::new(),
            stopped: Vec::new(),
            offer: None,
            question: None,
            card: None,
            held: None,
            cards_shown: HashSet::new(),
            preset_break: None,
            toast: None,
            outbox: VecDeque::new(),
            problem,
            paused: false,
        };
        engine.pick_up();
        engine
    }

    /// Carries on with what was running when Basalt last closed.
    fn pick_up(&mut self) {
        let mono = mono_ms();
        if let Some(b) = &self.settings.active_break {
            let length = Duration::minutes(b.minutes as i64);
            let clock = SprintClock::resumed(b.started, length, Duration::zero(), Utc::now(), mono);
            if clock.is_over(mono) {
                self.settings.active_break = None;
            } else {
                self.break_clock = Some(clock);
                self.resumed = true;
            }
        }
        if let Some(r) = &mut self.settings.active_sprint {
            let watched = Duration::milliseconds((r.watched() * 60_000.0) as i64);
            let clock = SprintClock::resumed(r.started, r.length(), watched, Utc::now(), mono);
            r.resume(clock.now(mono));
            let (profile, planned) = (r.profile.clone(), r.planned_minutes);
            if self.settings.profile(&profile).is_some() {
                self.settings.active_profile = profile;
            }
            let over = clock.is_over(mono);
            let left = whole_minutes(clock.remaining(mono));
            self.clock = Some(clock);
            self.five_left_said = planned <= 6 || left <= 5;
            if over {
                let r = self.settings.active_sprint.as_ref();
                let outcome = r.map_or(Outcome::Interrupted, RunningSprint::outcome_at_end);
                self.settings.active_sprint.as_mut().unwrap().cycle = Cycle::default();
                self.record(outcome);
                self.offer = None;
                self.summary = None;
                if outcome == Outcome::Completed {
                    self.lead = "Sprint finished while Basalt was closed.";
                    self.toast("Your last sprint finished while Basalt was closed.");
                    self.tell(
                        Notice::SprintComplete,
                        "Sprint complete",
                        format!("{planned} minutes finished while Basalt was closed."),
                    );
                } else {
                    self.toast(
                        "Your last sprint was interrupted — Basalt wasn't running for most of it.",
                    );
                    self.tell(
                        Notice::SprintInterrupted,
                        "Sprint interrupted",
                        "Basalt wasn't running for most of it, so nothing was enforced.",
                    );
                }
            } else {
                self.resumed = true;
                self.toast(format!("Sprint resumed — {left} minutes left."));
            }
        }
        self.settle();
        self.save();
    }

    fn save(&mut self) -> bool {
        match self.store.save(&self.settings) {
            Ok(()) => true,
            Err(e) => {
                self.problem = Some((
                    "Basalt couldn't save".to_owned(),
                    format!("Recent changes may be lost: {e}."),
                ));
                false
            }
        }
    }

    fn settle(&mut self) {
        let today = Local::now().date_naive();
        let counted = self.settings.counted_day;
        self.settings.settle(today);
        self.settled = Some(today);
        if self.settings.goal_set() && counted != Some(today) && self.goal_met() {
            self.toast("Daily goal met.");
        }
    }

    pub fn toast(&mut self, text: impl Into<String>) {
        self.toast = Some((text.into(), mono_ms() + TOAST_SECONDS * 1000));
    }

    fn tell(&mut self, what: Notice, title: impl Into<String>, body: impl Into<String>) {
        if self.settings.tells(what) {
            self.outbox.push_back((what, title.into(), body.into()));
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

    pub fn summary(&self) -> Option<&Session> {
        self.summary.as_ref()
    }

    pub fn problem(&self) -> Option<&(String, String)> {
        self.problem.as_ref()
    }

    pub fn offer(&self) -> Option<&Offer> {
        self.offer.as_ref()
    }

    pub fn card(&self) -> Option<&Card> {
        self.card.as_ref()
    }

    pub fn asking(&self) -> bool {
        self.question.is_some()
    }

    pub fn shown_toast(&self) -> Option<&str> {
        self.toast
            .as_ref()
            .filter(|t| t.1 > mono_ms())
            .map(|t| t.0.as_str())
    }

    pub fn goal_met(&self) -> bool {
        let today = Local::now().date_naive();
        self.settings.goal_set() && self.settings.goal_fraction(today) >= 1.0
    }

    /// A Sealed sprint holds the blocklists, presets and schedules as they are.
    pub fn locked(&self) -> bool {
        self.settings.blocklist_locked()
    }

    pub fn in_sleep_window(&self) -> bool {
        let t = Local::now();
        let s = &self.settings;
        s.sleep_on && in_window(t.hour() * 60 + t.minute(), s.sleep_start, s.sleep_end)
    }

    pub fn live(&self) -> Option<Live> {
        let (sprint, clock) = (self.settings.active_sprint.clone()?, self.clock.as_ref()?);
        let mono = mono_ms();
        let remaining = clock.remaining(mono).max(Duration::zero());
        Some(Live {
            flow: end::flow(sprint.shield, clock.elapsed(mono)),
            remaining,
            left: 1.0 - clock.fraction(mono),
            until: text::time(now_local() + remaining),
            warnings: self.watch.warnings(mono / 1000),
            sprint,
        })
    }

    pub fn on_break(&self) -> Option<BreakView> {
        let (b, clock) = (
            self.settings.active_break.as_ref()?,
            self.break_clock.as_ref()?,
        );
        let mono = mono_ms();
        let remaining = clock.remaining(mono).max(Duration::zero());
        Some(BreakView {
            remaining,
            left: 1.0 - clock.fraction(mono),
            until: text::time(now_local() + remaining),
            cycle: b.cycle.clone(),
        })
    }

    /// The line under the ring. Empty when there is nothing worth saying.
    pub fn status(&self) -> String {
        let s = &self.settings;
        let sleeping = self.in_sleep_window();
        if let Some(r) = &s.active_sprint {
            return text::holding(r.shield, s.active().apps.len(), self.resumed);
        }
        if s.active_break.is_some() {
            let lead = if self.resumed {
                "Break resumed."
            } else {
                "On a break."
            };
            let rest = if sleeping {
                "The sleep window is still open."
            } else {
                "The shield is down."
            };
            return format!("{lead} {rest}");
        }
        match (self.lead, sleeping) {
            ("", false) => String::new(),
            ("", true) => "Sleep blocking is on.".into(),
            (lead, false) => format!("{lead} Nothing is blocked."),
            (lead, true) => format!("{lead} Sleep blocking is on."),
        }
    }

    pub fn ended_early_recently(&self) -> u32 {
        end::ended_early_recently(&self.settings.sessions, Utc::now())
    }

    pub fn end_view(&self) -> Option<EndView> {
        let panel = self.end_panel.as_ref()?;
        let live = self.live()?;
        let left = panel.wait - Duration::milliseconds(mono_ms() - panel.opened_ms);
        let now = self.settings.momentum;
        Some(EndView {
            flow: live.flow,
            left: left.max(Duration::zero()),
            sentence: panel.sentence.clone(),
            minutes_left: whole_minutes(live.remaining),
            momentum: (
                now,
                end::momentum_after_ending_early(now, live.sprint.shield),
            ),
        })
    }

    pub fn stopped_title(&self) -> &'static str {
        if self.stopped.iter().any(|s| s.closed > 0) {
            "What Basalt stopped this sprint"
        } else {
            "What Basalt caught this sprint"
        }
    }

    pub fn stopped(&self) -> Vec<String> {
        let mut list: Vec<_> = self.stopped.iter().collect();
        list.sort_by_key(|s| std::cmp::Reverse(s.closed + s.nudged + s.left_open as u32));
        let mut lines: Vec<_> = list
            .iter()
            .take(5)
            .map(|s| {
                let mut parts = Vec::new();
                match s.closed {
                    0 => {}
                    1 => parts.push("closed once".to_owned()),
                    n => parts.push(format!("closed {n} times")),
                }
                if s.nudged > 0 {
                    parts.push(text::count(s.nudged as usize, "nudge", "nudges"));
                }
                if s.left_open {
                    parts.push("stayed open".to_owned());
                }
                format!("{} · {}", s.name, parts.join(", "))
            })
            .collect();
        if list.len() > 5 {
            lines.push(format!(
                "and {}",
                text::count(list.len() - 5, "more app", "more apps")
            ));
        }
        lines
    }

    /// When something starts by itself next, and what.
    pub fn up_next(&self) -> Option<(String, String)> {
        let now = now_local();
        let s = &self.settings;
        let sleep = format!("Sleep blocking until {}", text::minute_of_day(s.sleep_end));
        if self.in_sleep_window() {
            return Some(("Now".into(), sleep));
        }
        let sleep_at = s.sleep_on.then(|| {
            let today =
                now.date().and_time(Default::default()) + Duration::minutes(s.sleep_start as i64);
            if today > now {
                today
            } else {
                today + Duration::days(1)
            }
        });
        let next = self.next_schedule();
        match (next, sleep_at) {
            (Some((at, t)), sleep_at) if sleep_at.is_none_or(|s| at <= s) => {
                Some((text::when(at, now), format!("{}, {}", t.name, t.detail())))
            }
            (_, Some(at)) => Some((text::when(at, now), sleep)),
            _ => None,
        }
    }

    pub fn next_schedule(&self) -> Option<(NaiveDateTime, &plans::Template)> {
        let s = &self.settings;
        let (at, t) = s
            .schedules
            .iter()
            .filter(|x| x.enabled)
            .filter_map(|x| Some((x.next(Utc::now(), &Local)?, s.template(&x.template)?)))
            .min_by_key(|x| x.0)?;
        Some((at.with_timezone(&Local).naive_local(), t))
    }

    pub fn copies(&self) -> Vec<std::path::PathBuf> {
        self.store.copies().unwrap_or_default()
    }

    // ---- what the window asks for ----

    pub fn accept_terms(&mut self) {
        self.settings.terms_accepted = TERMS_VERSION.to_owned();
        self.save();
    }

    pub fn dismiss_problem(&mut self) {
        self.problem = None;
    }

    /// Changes settings and saves them. For choices that need no more care
    /// than that; what a Sealed sprint holds goes through `edit_plans`.
    pub fn change(&mut self, change: impl FnOnce(&mut Settings)) {
        change(&mut self.settings);
        self.save();
    }

    /// Changes blocklists, presets or schedules, unless a sprint has sealed them.
    pub fn edit_plans(&mut self, change: impl FnOnce(&mut Settings)) -> bool {
        if self.locked() {
            self.toast("The blocklist is sealed until this sprint ends.");
            return false;
        }
        change(&mut self.settings);
        self.settings.put_in_order();
        self.save();
        if let Some(card) = &self.card
            && !self
                .settings
                .schedules
                .iter()
                .any(|s| s.enabled && s.id == card.schedule)
        {
            self.card = None;
        }
        true
    }

    /// Fills Today in from a preset. Starts nothing.
    pub fn apply_template(&mut self, id: &str) {
        let Some(t) = self.settings.template(id).cloned() else {
            return;
        };
        if self.busy() {
            return;
        }
        let s = &mut self.settings;
        s.sprint_minutes = t.minutes;
        if !basalt_core::settings::PRESETS.contains(&t.minutes) {
            s.last_custom_minutes = t.minutes;
        }
        s.shield = t.shield;
        s.cycle_sprints = t.cycle;
        if s.profile(&t.profile).is_some() {
            s.active_profile = t.profile.clone();
        }
        self.preset_break = Some(t.break_minutes);
        self.save();
    }

    fn busy(&self) -> bool {
        self.settings.active_sprint.is_some()
            || self.settings.active_break.is_some()
            || self.question.is_some()
    }

    /// The Start button. Asks first when blocked apps are open.
    pub fn start(&mut self, intention: &str) {
        let cycle = Cycle {
            planned: self.settings.cycle_sprints,
            done: 0,
            break_minutes: self.preset_break,
        };
        self.request(
            Request {
                cycle,
                intention: intention.to_owned(),
            },
            true,
        );
    }

    pub fn start_template(&mut self, id: &str) {
        if !self.busy() && self.summary.is_none() {
            self.apply_template(id);
            self.start("");
        }
    }

    fn request(&mut self, request: Request, ask: bool) {
        if self.settings.active_sprint.is_some() || !self.settings.terms_ok() {
            return;
        }
        if ask && !self.open_now.is_empty() {
            self.question = Some(request);
        } else {
            self.begin(request);
        }
    }

    pub fn answer(&mut self, start: bool) {
        if let Some(request) = self.question.take()
            && start
        {
            self.begin(request);
        }
    }

    fn begin(&mut self, request: Request) {
        let now = Utc::now();
        let (minutes, shield) = (self.settings.sprint_minutes, self.settings.shield);
        let intention = &request.intention;
        match sprint::start(
            &mut self.settings,
            now,
            minutes,
            shield,
            intention,
            request.cycle,
        ) {
            Ok(()) => {}
            Err(StartError::BadLength) => return self.toast("Choose between 5 and 240 minutes."),
            Err(StartError::TermsNotAccepted | StartError::AlreadyRunning) => return,
        }
        // A sprint that can't be saved wouldn't survive a restart, so it doesn't start.
        if !self.save() {
            self.settings.active_sprint = None;
            return;
        }
        let length = Duration::minutes(minutes as i64);
        self.clock = Some(SprintClock::started(now, length, mono_ms()));
        self.break_clock = None;
        self.stopped.clear();
        if self.close_summary(true) {
            self.toast("Your note was saved with the last sprint.");
        }
        self.lead = "";
        self.offer = None;
        self.question = None;
        self.card = None;
        self.preset_break = None;
        self.resumed = false;
        self.five_left_said = minutes <= 6;
        self.tell(
            Notice::SprintStarted,
            "Sprint started",
            format!("{} shield on for {minutes} minutes.", shield.name()),
        );
    }

    /// The End button: cancels, ends, or opens the panel, by the shield's rules.
    pub fn ask_to_end(&mut self, seed: u64) {
        let Some(live) = self.live() else { return };
        match live.flow {
            EndFlow::Cancel => {
                self.settings.active_sprint = None;
                self.lead = "Sprint canceled.";
                self.stop_enforcing();
                self.save();
            }
            EndFlow::Immediate => self.record(Outcome::EndedEarly),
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
        self.quit_after = false;
    }

    /// Quits, but only through the same way out as ending the sprint.
    /// `true` when nothing holds it.
    pub fn ask_to_quit(&mut self, seed: u64) -> bool {
        if self.settings.active_sprint.is_none() {
            return true;
        }
        self.ask_to_end(seed);
        if self.settings.active_sprint.is_none() {
            return true;
        }
        self.quit_after = true;
        self.toast("End the sprint to quit Basalt.");
        false
    }

    pub fn should_quit(&self) -> bool {
        self.quit_after && self.settings.active_sprint.is_none()
    }

    /// "End anyway". The wait and the sentence are checked here, not only drawn.
    pub fn end_anyway(&mut self, typed: &str) {
        let Some(view) = self.end_view() else { return };
        let said = view.flow != EndFlow::Sealed || end::phrase_matches(typed, &view.sentence);
        if view.left <= Duration::zero() && said {
            self.record(Outcome::EndedEarly);
        }
    }

    /// Closes the summary. `true` when a note was kept with its sprint.
    pub fn close_summary(&mut self, keep: bool) -> bool {
        let note = std::mem::take(&mut self.note);
        let Some(shown) = self.summary.take() else {
            return false;
        };
        for m in &mut self.settings.milestones {
            m.shown = true;
        }
        let note = if keep { note.trim() } else { "" };
        if let Some(s) = self
            .settings
            .sessions
            .iter_mut()
            .rfind(|s| s.started == shown.started)
            && !note.is_empty()
        {
            s.journal = note.to_owned();
        }
        self.save();
        !note.is_empty()
    }

    pub fn dismiss_milestones(&mut self) {
        self.change(|s| s.milestones.iter_mut().for_each(|m| m.shown = true));
    }

    // ---- breaks ----

    pub fn start_break(&mut self) {
        let Some(offer) = self.offer.take() else {
            return;
        };
        let now = Utc::now();
        self.settings.active_break = Some(RunningBreak {
            started: now,
            minutes: offer.minutes,
            cycle: offer.cycle,
        });
        let length = Duration::minutes(offer.minutes as i64);
        self.break_clock = Some(SprintClock::started(now, length, mono_ms()));
        self.resumed = false;
        self.save();
    }

    /// Ends the break, and goes on with the cycle if there is more of it.
    pub fn end_break(&mut self) {
        self.break_over(false, false);
    }

    pub fn next_sprint(&mut self) {
        let cycle = match (&self.settings.active_break, &self.offer) {
            (Some(b), _) => b.cycle.clone(),
            (_, Some(o)) => o.cycle.clone(),
            _ => return,
        };
        // The break goes on until the sprint really starts: "Not now" goes back to it.
        let first = !cycle.more();
        let cycle = if first {
            Cycle {
                planned: self.settings.cycle_sprints,
                ..Default::default()
            }
        } else {
            cycle
        };
        self.request(
            Request {
                cycle,
                intention: String::new(),
            },
            first,
        );
    }

    pub fn end_cycle(&mut self) {
        self.offer = None;
        self.lead = "";
        self.save();
    }

    fn break_over(&mut self, ran_out: bool, late: bool) {
        let Some(b) = self.settings.active_break.take() else {
            return;
        };
        self.break_clock = None;
        self.lead = "Break over.";
        if !b.cycle.more() {
            if ran_out {
                self.tell(
                    Notice::BreakOver,
                    "Break over",
                    "Back to it when you're ready.",
                );
            }
        } else if late {
            self.lead = "Cycle paused.";
            let next = b.cycle.label();
            self.tell(
                Notice::BreakOver,
                "Cycle paused",
                format!("The break ended a while ago. {next} starts when you say so."),
            );
            self.offer = Some(Offer {
                minutes: 0,
                long: false,
                cycle: b.cycle,
                paused: true,
            });
        } else {
            if ran_out {
                let next = b.cycle.label().to_lowercase();
                self.tell(
                    Notice::BreakOver,
                    "Break over",
                    format!("Back to it — {next}."),
                );
            }
            self.begin(Request {
                cycle: b.cycle,
                intention: String::new(),
            });
        }
        self.save();
    }

    // ---- schedules ----

    pub fn card_start(&mut self) {
        let Some(card) = self.card.take() else { return };
        self.start_schedule(&card.schedule, true);
    }

    pub fn card_skip(&mut self) {
        let Some(card) = self.card.take() else { return };
        let day = card.start.with_timezone(&Local).date_naive();
        self.change(|s| {
            if let Some(x) = s.schedules.iter_mut().find(|x| x.id == card.schedule) {
                x.skip(day);
            }
        });
        self.toast("Skipped for today. Your momentum is unchanged.");
    }

    fn start_schedule(&mut self, id: &str, ask: bool) {
        let template = self
            .settings
            .schedules
            .iter()
            .find(|s| s.id == id)
            .map(|s| s.template.clone());
        if let Some(t) = template {
            self.apply_template(&t);
            let s = &self.settings;
            let cycle = Cycle {
                planned: s.cycle_sprints,
                done: 0,
                break_minutes: self.preset_break,
            };
            self.request(
                Request {
                    cycle,
                    intention: String::new(),
                },
                ask,
            );
        }
    }

    fn look_at_schedules(&mut self, now: DateTime<Utc>) {
        let last = self.settings.schedules_checked.replace(now).unwrap_or(now);
        if !self.settings.terms_ok() || !self.settings.welcomed {
            return;
        }
        for (what, id, start) in plans::due(&self.settings.schedules, last, now, &Local) {
            let Some(schedule) = self.settings.schedules.iter().find(|s| s.id == id).cloned()
            else {
                continue;
            };
            let Some(t) = self.settings.template(&schedule.template).cloned() else {
                continue;
            };
            let at = text::time(start.with_timezone(&Local).naive_local());
            let new = !self.cards_shown.contains(&(id.clone(), start));
            match what {
                Due::HeadsUp if new && !self.busy() => {
                    let title = format!("{} starts at {at}", t.name);
                    let names = if t.shield.closes_apps() {
                        self.open_text()
                    } else {
                        "".into()
                    };
                    self.show_card(&id, start, &title, self.card_text(&t));
                    self.tell(
                        Notice::ScheduledSprint,
                        title,
                        format!("{names}Start now or skip it on Today."),
                    );
                }
                Due::HeadsUp if new => {
                    self.cards_shown.insert((id, start));
                }
                Due::HeadsUp => {}
                Due::Missed => self.offer_missed(&id, start),
                Due::Start if self.busy() => {
                    let why = if self.settings.active_sprint.is_some() {
                        "a sprint was already running"
                    } else if self.settings.active_break.is_some() {
                        "a break was running"
                    } else {
                        "Basalt was waiting for your answer about open apps"
                    };
                    self.tell(
                        Notice::ScheduledSprint,
                        "A scheduled sprint did not start",
                        format!("{} did not start at {at} because {why}.", t.name),
                    );
                    self.held = Some((id, start));
                }
                // Asking first means never starting without having asked.
                // One card at a time: another schedule's stays until it is answered.
                Due::Start if self.card.as_ref().is_some_and(|c| c.schedule != id) => {
                    self.held = Some((id, start));
                }
                Due::Start if schedule.ask_first && self.card.is_none() => {
                    let title = format!("{} is due now", t.name);
                    self.show_card(&id, start, &title, self.card_text(&t));
                    let body = "Start it now or skip it on Today.";
                    self.tell(Notice::ScheduledSprint, title, body);
                }
                Due::Start => {
                    // Asked already, if the card named every app that is open.
                    let named = self
                        .card
                        .take()
                        .is_some_and(|c| self.open_now.iter().all(|n| c.named.contains(n)));
                    self.start_schedule(&id, !named);
                    if self.settings.active_sprint.is_some() {
                        self.outbox.retain(|o| o.0 != Notice::SprintStarted);
                        let title = format!("{} started", t.name);
                        let body = format!("{} minutes at {}.", t.minutes, t.shield.name());
                        self.tell(Notice::ScheduledSprint, title, body);
                    }
                }
            }
        }
        if self
            .card
            .as_ref()
            .is_some_and(|c| plans::offer_expired(c.start, now))
        {
            self.card = None;
        }
        if !self.busy()
            && self.card.is_none()
            && let Some((id, start)) = self.held.take()
            && !plans::offer_expired(start, now)
        {
            self.offer_missed(&id, start);
        }
    }

    fn offer_missed(&mut self, id: &str, start: DateTime<Utc>) {
        if self.busy() {
            self.held = Some((id.to_owned(), start));
            return;
        }
        let schedule = self
            .settings
            .schedules
            .iter()
            .find(|s| s.enabled && s.id == id);
        let Some(t) = schedule
            .and_then(|s| self.settings.template(&s.template))
            .cloned()
        else {
            return;
        };
        let at = text::time(start.with_timezone(&Local).naive_local());
        let title = format!("You missed {}", t.name);
        let text = format!("It was due at {at}. Start it now, or skip it for today.");
        self.show_card(id, start, &title, text);
        let body = format!("It was due at {at}. Start it now or skip it on Today.");
        self.tell(Notice::ScheduledSprint, title, body);
    }

    fn show_card(&mut self, id: &str, start: DateTime<Utc>, title: &str, text: String) {
        self.cards_shown.insert((id.to_owned(), start));
        let (schedule, title) = (id.to_owned(), title.to_owned());
        let named = self.open_now.clone();
        self.card = Some(Card {
            schedule,
            start,
            title,
            text,
            named,
        });
    }

    fn open_text(&self) -> String {
        if self.open_now.is_empty() {
            String::new()
        } else {
            format!("{} will be closed. ", self.open_now.join(", "))
        }
    }

    fn card_text(&self, t: &plans::Template) -> String {
        let mut line = format!("{} minutes at {}. ", t.minutes, t.shield.name());
        if t.shield.closes_apps() {
            line += &self.open_text();
        }
        if t.shield == Shield::Sealed {
            line += "The list locks until it ends.";
        }
        line.trim_end().to_owned()
    }

    // ---- data ----

    /// Deletes everything Basalt keeps. Not during a sprint: it would be a way
    /// round the shield.
    pub fn delete_everything(&mut self) -> bool {
        if self.settings.active_sprint.is_some() {
            return false;
        }
        match self.store.delete_everything() {
            Ok(()) => {
                self.replace(Settings::default());
                true
            }
            Err(_) => false,
        }
    }

    /// Goes back to a daily copy. What is there now becomes the save before it.
    pub fn restore(&mut self, copy: &std::path::Path) -> bool {
        if self.settings.active_sprint.is_some() {
            return false;
        }
        let Some(mut s) = self.store.open_copy(copy) else {
            return false;
        };
        // A copy made during a sprint must not start it again.
        s.active_sprint = None;
        s.active_break = None;
        s.schedules_checked = None;
        self.replace(s);
        self.save()
    }

    fn replace(&mut self, mut settings: Settings) {
        settings.put_in_order();
        settings.note_milestones(Utc::now());
        self.settings = settings;
        self.stop_enforcing();
        self.break_clock = None;
        (self.summary, self.offer, self.question) = (None, None, None);
        (self.card, self.held, self.problem) = (None, None, None);
        self.lead = "";
    }

    // ---- the sprint ----

    fn record(&mut self, outcome: Outcome) {
        let Some(clock) = &self.clock else { return };
        let now = clock.now(mono_ms());
        let cycle = self
            .settings
            .active_sprint
            .as_ref()
            .map(|r| r.cycle.clone());
        let Some(session) = sprint::finish(&mut self.settings, now, outcome) else {
            return;
        };
        self.stop_enforcing();
        self.settle();
        self.settings.note_milestones(Utc::now());
        self.lead = match outcome {
            Outcome::Completed => "Sprint complete.",
            Outcome::EndedEarly => "Sprint ended early.",
            Outcome::Interrupted => "Sprint interrupted.",
        };
        if outcome != Outcome::Interrupted {
            self.summary = Some(session);
            self.note.clear();
        }
        self.offer = None;
        if outcome == Outcome::Completed {
            let mut cycle = cycle.unwrap_or_default();
            cycle.done += 1;
            let (minutes, long) = sprint::break_after(&self.settings, &cycle);
            let more = cycle.more();
            if cycle.on() && !more {
                self.toast(format!("Cycle done — {} sprints.", cycle.planned));
                cycle = Cycle::default();
            }
            self.offer = Some(Offer {
                minutes,
                long,
                cycle,
                paused: false,
            });
            if more {
                self.start_break();
            }
        }
        self.save();
    }

    fn stop_enforcing(&mut self) {
        self.clock = None;
        self.watch = new_watch();
        self.enforcing = None;
        self.end_panel = None;
        self.resumed = false;
    }

    /// Moves time on. Runs every second.
    fn tick(&mut self) {
        let mono = mono_ms();
        if self.settled != Some(Local::now().date_naive()) {
            self.settle();
            self.save();
        }
        if let Some(clock) = &self.break_clock
            && clock.is_over(mono)
        {
            let late = -clock.remaining(mono) > Duration::minutes(2);
            self.break_over(true, late);
        }
        self.look_at_schedules(Utc::now());

        let Some(clock) = &self.clock else { return };
        let (now, over, left) = (clock.now(mono), clock.is_over(mono), clock.remaining(mono));
        let Some(r) = self.settings.active_sprint.as_mut() else {
            return;
        };
        r.note_still_watching(now);
        if over {
            let (outcome, planned) = (r.outcome_at_end(), r.planned_minutes);
            self.record(outcome);
            if outcome == Outcome::Completed {
                let momentum = self.settings.momentum.round();
                let body = format!("{planned} minutes done. Momentum {momentum}.");
                self.tell(Notice::SprintComplete, "Sprint complete", body);
            } else {
                self.toast("Sprint interrupted — Basalt wasn't watching for most of it.");
                self.tell(
                    Notice::SprintInterrupted,
                    "Sprint interrupted",
                    "The computer was asleep or Basalt was closed for most of it, so it doesn't \
                     count as finished.",
                );
            }
            return;
        }
        if !self.five_left_said && left <= Duration::minutes(5) {
            self.five_left_said = true;
            let body = if self.in_sleep_window() {
                format!(
                    "Nearly there — the sprint's shield comes down when the time is up, but your \
                     sleep window stays open until {}.",
                    text::minute_of_day(self.settings.sleep_end)
                )
            } else {
                "Nearly there — the shield comes down when the time is up.".to_owned()
            };
            self.tell(Notice::FiveMinutesLeft, "5 minutes left", body);
        }
        if mono - self.saved_ms >= HEARTBEAT_SECONDS * 1000 {
            self.saved_ms = mono;
            self.save();
        }
    }

    /// What should be enforced now. The sleep window acts as Firm at least.
    fn shield_up(&self) -> Option<Shield> {
        let sprint = self.settings.active_sprint.as_ref().map(|s| s.shield);
        match (sprint, self.in_sleep_window()) {
            (Some(Shield::Soft) | None, true) => Some(Shield::Firm),
            (sprint, _) => sprint,
        }
    }

    fn sweep(&mut self, running: &[Process]) -> Vec<(BlockedApp, Event)> {
        let apps = self.settings.active().apps.clone();
        self.open_now = apps
            .iter()
            .filter(|a| {
                running
                    .iter()
                    .any(|p| target(p, &apps).is_some_and(|t| t.same_app(a)))
            })
            .map(|a| a.name.clone())
            .collect();
        let shield = self.shield_up();
        if shield.map(Shield::closes_apps) != self.enforcing.map(Shield::closes_apps) {
            // Soft turning into Firm at bedtime must warn from the start.
            self.watch = new_watch();
        }
        self.enforcing = shield;
        let Some(shield) = shield else {
            return Vec::new();
        };
        // Nobody would see a warning, so nothing is on its way to closing. When
        // notifications come back, open apps are warned from the start.
        if self.paused && shield.closes_apps() {
            self.watch = new_watch();
            return Vec::new();
        }
        self.watch
            .sweep(mono_ms() / 1000, shield, &apps, running)
            .into_iter()
            .map(|event| {
                let (Event::Notice(i)
                | Event::Warning(i)
                | Event::Close(i, _)
                | Event::End(i, _)
                | Event::Closed(i)
                | Event::StillOpen(i)) = event;
                (apps[i].clone(), event)
            })
            .collect()
    }

    /// What this thread can change that the window shows. While it stays the
    /// same there is nothing to draw. The ten seconds are for anything missed.
    fn looks(&self) -> impl PartialEq + use<> {
        (
            (mono_ms() / 10_000, self.paused, self.lead),
            (self.open_now.clone(), self.toast.clone()),
            self.watch.warnings(mono_ms() / 1000),
            (
                self.settings.active_sprint.is_some(),
                self.break_clock.is_some(),
            ),
            (self.settings.sessions.len(), self.summary.is_some()),
            (
                self.offer.is_some(),
                self.card.is_some(),
                self.held.is_some(),
            ),
            self.problem.clone(),
        )
    }

    fn caught(&mut self, app: &BlockedApp, closed: u32, nudged: u32, left_open: bool) {
        if let Some(r) = &mut self.settings.active_sprint {
            r.apps_closed += closed;
            r.notices += nudged;
            if !self.stopped.iter().any(|s| s.name == app.name) {
                self.stopped.push(Stopped {
                    name: app.name.clone(),
                    ..Default::default()
                });
            }
            if let Some(s) = self.stopped.iter_mut().find(|s| s.name == app.name) {
                s.closed += closed;
                s.nudged += nudged;
                s.left_open |= left_open;
            }
        }
        if closed + nudged > 0 {
            let new = || Caught {
                name: app.name.clone(),
                times: 0,
            };
            self.settings
                .caught
                .entry(app.key())
                .or_insert_with(new)
                .times += closed + nudged;
            self.save();
        }
    }
}

pub fn whole_minutes(left: Duration) -> i64 {
    ((left.num_seconds().max(0) + 59) / 60).max(1)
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
            let mut drawn = None;
            loop {
                self.step(&mut notifier, &processes::running());
                for _ in 0..2 {
                    let now = Some(self.lock().looks());
                    if drawn != now {
                        drawn = now;
                        changed();
                    }
                    std::thread::sleep(StdDuration::from_secs(1));
                    self.lock().tick();
                    self.send(&mut notifier);
                }
            }
        });
    }

    fn send(&self, notifier: &mut impl Notifier) {
        loop {
            let Some((what, title, body)) = self.lock().outbox.pop_front() else {
                return;
            };
            notifier.show(&format!("{what:?}"), &title, &body, false);
        }
    }

    /// One pass over what is running. Notifications are sent with nothing
    /// locked, because a slow notification service must not freeze the window.
    pub fn step(&self, notifier: &mut impl Notifier, running: &[Process]) {
        let paused = notifier.paused();
        let events = {
            let mut e = self.lock();
            e.paused = paused;
            e.sweep(running)
        };
        for (app, event) in events {
            let name = &app.name;
            let key = app.key();
            match event {
                Event::Notice(_) => {
                    let line = format!("{name} is on your blocklist.");
                    let wanted = |s: &Settings| s.notifications && s.soft_notice;
                    if wanted(&self.lock().settings) {
                        let body = "Nothing is closed unless you choose to.";
                        notifier.show(&key, &line, body, false);
                    }
                    let mut e = self.lock();
                    e.caught(&app, 0, 1, false);
                    e.toast(line);
                }
                Event::Warning(_) => {
                    // Always shown, whatever is switched off: without it
                    // nothing may be closed.
                    let line = format!(
                        "{name} is blocked — closing in {GRACE_SECONDS} s. Save your work."
                    );
                    let seen = notifier.show(&key, &format!("{name} is closing"), &line, true);
                    let mut e = self.lock();
                    if seen {
                        e.watch.shown(&app, mono_ms() / 1000);
                        e.toast(line);
                    } else {
                        e.watch.leave_open(&app);
                        e.toast(format!(
                            "{name} was left open: the warning could not be shown."
                        ));
                    }
                }
                Event::Close(_, ref processes) | Event::End(_, ref processes) => {
                    // The sprint may have ended since the sweep.
                    let e = self.lock();
                    let wanted = e.shield_up().is_some_and(Shield::closes_apps)
                        && e.settings
                            .active()
                            .apps
                            .iter()
                            .any(|a| !a.off && a.key() == key);
                    if wanted {
                        if matches!(event, Event::End(..)) {
                            processes::end(processes);
                        } else {
                            processes::ask_to_close(processes);
                        }
                    }
                }
                Event::Closed(_) => {
                    let line = format!("{name} closed by the shield.");
                    if self.lock().settings.tells(Notice::AppClosing) {
                        notifier.show(&key, name, &line, false);
                    }
                    let mut e = self.lock();
                    e.caught(&app, 1, 0, false);
                    e.toast(line);
                }
                Event::StillOpen(_) => {
                    let line = format!("{name} was asked to close and is still open.");
                    if self.lock().settings.notifications {
                        notifier.show(&key, name, &line, false);
                    }
                    let mut e = self.lock();
                    e.caught(&app, 0, 0, true);
                    e.toast(line);
                }
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use basalt_core::plans::Schedule;

    #[derive(Default)]
    struct Fake {
        broken: bool,
        paused: bool,
        slow: StdDuration,
        shown: Vec<String>,
    }
    impl Notifier for Fake {
        fn show(&mut self, _: &str, _: &str, body: &str, _: bool) -> bool {
            std::thread::sleep(self.slow);
            self.shown.push(body.to_owned());
            !self.broken
        }
        fn paused(&mut self) -> bool {
            self.paused
        }
    }

    fn steam() -> BlockedApp {
        BlockedApp {
            name: "Steam".into(),
            programs: vec!["steam".into()],
            ..Default::default()
        }
    }

    fn open() -> [Process; 1] {
        [Process {
            pid: 50,
            program: "steam".into(),
            ..Default::default()
        }]
    }

    fn idle(name: &str) -> Shared {
        let dir = std::env::temp_dir().join(format!("basalt-engine-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        let s = Settings {
            terms_accepted: TERMS_VERSION.into(),
            welcomed: true,
            blocked_apps: vec![steam()],
            ..Default::default()
        };
        Shared::new(Engine::new(Store::open(&dir).unwrap(), s, Loaded::Ok))
    }

    fn running(name: &str, minutes_ago: i64, shield: Shield) -> Shared {
        let e = idle(name);
        {
            let mut e = e.lock();
            let began = Utc::now() - Duration::minutes(minutes_ago);
            sprint::start(&mut e.settings, began, 60, shield, "", Cycle::default()).unwrap();
            e.pick_up();
        }
        e
    }

    fn pass(e: &mut Engine, minutes: i64) {
        // Moves the sprint or break on as if time had gone by, watched.
        let mono = mono_ms();
        let shift = |c: &SprintClock| c.now(mono) + Duration::minutes(minutes);
        if let Some(r) = &mut e.settings.active_sprint {
            r.watched_minutes += minutes as f64;
            let now = shift(e.clock.as_ref().unwrap());
            e.clock = Some(SprintClock::resumed(
                r.started,
                r.length(),
                Duration::zero(),
                now,
                mono,
            ));
        }
        if let (Some(b), Some(c)) = (&e.settings.active_break, &e.break_clock) {
            let length = Duration::minutes(b.minutes as i64);
            e.break_clock = Some(SprintClock::resumed(
                b.started,
                length,
                Duration::zero(),
                shift(c),
                mono,
            ));
        }
        e.tick();
    }

    #[test]
    fn sealed_needs_the_wait_and_the_sentence() {
        let e = running("sealed", 10, Shield::Sealed);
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
    fn a_sealed_sprint_holds_the_plans_and_the_data() {
        let e = running("locked", 10, Shield::Sealed);
        let mut e = e.lock();
        let before = e.settings().clone();
        assert!(!e.edit_plans(|s| s.profiles.clear()));
        assert!(!e.delete_everything() && !e.restore(std::path::Path::new("x")));
        assert_eq!(e.settings(), &before);
        assert!(!e.ask_to_quit(1), "quitting is not a way round it either");
        assert!(e.live().is_some());
    }

    #[test]
    fn a_new_sprint_can_be_cancelled_and_leaves_no_record() {
        let e = running("cancel", 1, Shield::Sealed);
        let mut e = e.lock();
        e.ask_to_end(1);
        assert!(e.live().is_none() && e.settings().sessions.is_empty());
    }

    #[test]
    fn a_warning_that_cannot_be_shown_closes_nothing() {
        let e = running("broken", 10, Shield::Firm);
        e.step(
            &mut Fake {
                broken: true,
                ..Default::default()
            },
            &open(),
        );
        assert!(e.lock().live().unwrap().warnings.is_empty());
        let mut n = Fake::default();
        e.step(&mut n, &open());
        assert!(n.shown.is_empty());
    }

    #[test]
    fn the_countdown_starts_when_a_slow_warning_is_up() {
        let e = running("slow", 10, Shield::Firm);
        let mut n = Fake {
            slow: StdDuration::from_millis(3100),
            ..Default::default()
        };
        e.step(&mut n, &open());
        assert!(e.lock().live().unwrap().warnings[0].1 >= GRACE_SECONDS - 1);
    }

    #[test]
    fn do_not_disturb_stops_a_countdown_and_it_starts_again_after() {
        let e = running("quiet", 10, Shield::Firm);
        let mut n = Fake::default();
        for (paused, counting, shown) in [(false, 1, 1), (true, 0, 1), (false, 1, 2)] {
            n.paused = paused;
            e.step(&mut n, &open());
            let warnings = e.lock().live().unwrap().warnings.len();
            assert_eq!((warnings, n.shown.len()), (counting, shown));
        }
    }

    #[test]
    fn a_sprint_that_ran_out_while_basalt_was_closed_is_interrupted() {
        let e = running("closed", 500, Shield::Firm);
        let e = e.lock();
        assert!(e.live().is_none() && e.summary().is_none() && e.offer().is_none());
        assert!(e.settings().sessions[0].interrupted);
    }

    #[test]
    fn open_apps_are_asked_about_before_a_sprint_starts() {
        let e = idle("question");
        e.step(&mut Fake::default(), &open());
        let mut e = e.lock();
        e.start("");
        assert!(e.asking() && e.live().is_none());
        e.answer(false);
        assert!(!e.asking() && e.live().is_none());
        e.start("");
        e.answer(true);
        assert!(e.live().is_some());
    }

    #[test]
    fn a_cycle_runs_breaks_and_sprints_and_then_ends() {
        let e = idle("cycle");
        let mut e = e.lock();
        e.change(|s| (s.cycle_sprints, s.short_break) = (2, 5));
        e.start("notes");
        pass(&mut e, 25);
        assert!(e.live().is_none());
        assert_eq!(e.on_break().unwrap().cycle.label(), "Sprint 2 of 2");
        pass(&mut e, 5);
        assert_eq!(e.live().unwrap().sprint.cycle.done, 1);
        pass(&mut e, 25);
        assert!(e.on_break().is_none() && e.offer().is_some_and(|o| !o.cycle.on()));
        assert_eq!(e.settings().sessions.len(), 2);
    }

    #[test]
    fn a_note_half_typed_stays_with_its_own_sprint() {
        let e = idle("note");
        let mut e = e.lock();
        e.change(|s| s.cycle_sprints = 2);
        e.start("");
        pass(&mut e, 25);
        e.note = "outline done".into();
        pass(&mut e, 5);
        assert!(e.live().is_some(), "the cycle goes on by itself");
        assert_eq!(e.settings().sessions[0].journal, "outline done");
        pass(&mut e, 25);
        assert!(e.note.is_empty());
    }

    #[test]
    fn not_now_goes_back_to_the_break() {
        let e = idle("not-now");
        {
            let mut e = e.lock();
            e.start("");
            pass(&mut e, 25);
            e.start_break();
        }
        e.step(&mut Fake::default(), &open());
        let mut e = e.lock();
        e.next_sprint();
        assert!(e.asking());
        e.answer(false);
        assert!(e.on_break().is_some() && e.settings().active_break.is_some());
    }

    #[test]
    fn a_break_noticed_late_does_not_start_a_sprint_by_itself() {
        let e = idle("late");
        let mut e = e.lock();
        e.change(|s| s.cycle_sprints = 2);
        e.start("");
        pass(&mut e, 25);
        let mono = mono_ms();
        let began = e.settings.active_break.as_ref().unwrap().started;
        // Slept through it: the clock kept counting.
        e.break_clock = Some(SprintClock::started(
            began,
            Duration::minutes(5),
            mono - 600_000,
        ));
        e.tick();
        assert!(e.live().is_none() && e.offer().unwrap().paused);
        e.next_sprint();
        assert_eq!(e.live().unwrap().sprint.cycle.done, 1);
    }

    #[test]
    fn the_sleep_window_closes_apps_with_no_sprint_and_during_soft() {
        let e = running("sleep", 10, Shield::Soft);
        let all_day = |s: &mut Settings| {
            // Twelve hours around now.
            let now = Local::now().hour() * 60;
            (s.sleep_on, s.sleep_start) = (true, (now + 18 * 60) % 1440);
            s.sleep_end = (now + 6 * 60) % 1440;
        };
        let mut n = Fake::default();
        e.step(&mut n, &open());
        assert!(e.lock().live().unwrap().warnings.is_empty());
        e.lock().change(all_day);
        e.step(&mut n, &open());
        assert_eq!(e.lock().live().unwrap().warnings.len(), 1);
        assert_eq!(e.lock().shield_up(), Some(Shield::Firm));
        e.lock().ask_to_end(1);
        assert_eq!(e.lock().shield_up(), Some(Shield::Firm));
    }

    #[test]
    fn a_schedule_that_asks_first_never_starts_unasked() {
        let e = idle("schedule");
        let mut e = e.lock();
        let now = Utc::now();
        let local = now.with_timezone(&Local);
        let schedule = |ask_first| Schedule {
            id: "s".into(),
            days: vec![chrono::Datelike::weekday(&local.date_naive())],
            minute: local.hour() * 60 + local.minute(),
            ask_first,
            ..Default::default()
        };
        let start = now - Duration::seconds(local.second() as i64 + 1);
        for (ask_first, starts) in [(true, false), (false, true)] {
            let template = e.settings().templates[2].id.clone();
            e.change(|s| {
                s.schedules = vec![Schedule {
                    template,
                    ..schedule(ask_first)
                }]
            });
            e.settings.schedules_checked = Some(start);
            e.look_at_schedules(now);
            assert_eq!(e.live().is_some(), starts);
            assert_eq!(e.card().is_some(), !starts);
            e.card = None;
        }
    }
}
