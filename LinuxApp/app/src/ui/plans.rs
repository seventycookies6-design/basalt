//! Plans: schedules, presets and blocklists (`DesktopApp/Views/PlansView.xaml`,
//! `ScheduleView.xaml`, `BlockedAppsView.xaml`, `SleepBlockingView.xaml`).

use basalt_core::blocker::{BlockedApp, is_protected};
use basalt_core::plans::{self, CYCLES, MAX_NAME, Profile, Schedule, Template, new_id};
use basalt_core::progress::week_start;
use basalt_core::settings::{MAX_MINUTES, MIN_MINUTES};
use basalt_core::shield::Shield;
use basalt_core::text;
use chrono::{Duration, Local, Weekday};
use egui::{Align, Layout, Margin, Sense, Stroke, StrokeKind, Ui, Vec2, vec2};

use super::{Action, App, Question};
use crate::catalog::{self, Listed};
use crate::engine::Engine;
use crate::kit::{self, T, glyph};
use crate::theme::{Palette, regular, semibold};

#[derive(Clone, Copy, Default, PartialEq, Eq, Hash, Debug)]
pub enum Tab {
    #[default]
    Schedules,
    Presets,
    Blocklists,
}

struct ScheduleEdit {
    /// Empty for a new one.
    id: String,
    template: String,
    days: Vec<Weekday>,
    time: String,
    ask_first: bool,
}

struct TemplateEdit {
    old: Template,
    name: String,
    minutes: String,
    breaks: String,
}

/// Only one editor is open at a time.
#[derive(Default)]
enum Editor {
    #[default]
    None,
    Sleep {
        start: String,
        end: String,
        problem: String,
    },
    Schedule(ScheduleEdit),
    Template(TemplateEdit),
    Blocklist {
        id: String,
        name: String,
        deleting: bool,
    },
}

#[derive(Default)]
pub struct State {
    pub tab: Tab,
    editor: Editor,
    /// The editor has just opened: scroll to it.
    opened: bool,
    grab: bool,
    status: String,
    search: String,
    by_name: String,
}

impl State {
    pub fn close(&mut self) {
        self.editor = Editor::None;
        self.status.clear();
    }

    fn open(&mut self, editor: Editor) {
        self.editor = editor;
        self.status.clear();
        self.opened = true;
        self.grab = false;
    }
}

const WEEK: [Weekday; 7] = [
    Weekday::Mon,
    Weekday::Tue,
    Weekday::Wed,
    Weekday::Thu,
    Weekday::Fri,
    Weekday::Sat,
    Weekday::Sun,
];
const FULL_DAYS: [&str; 7] = [
    "Monday",
    "Tuesday",
    "Wednesday",
    "Thursday",
    "Friday",
    "Saturday",
    "Sunday",
];

fn rule(ui: &mut Ui) {
    let p = Palette::of(ui);
    kit::line(ui, p.border);
}

fn label(ui: &mut Ui, text: &str) {
    kit::text(ui, T::Field, text);
    ui.add_space(8.0);
}

/// Save, Cancel, why Save is off, and Delete at the far edge.
fn footer(
    ui: &mut Ui,
    save: &str,
    reason: &str,
    delete: Option<(&str, String)>,
) -> (bool, bool, bool) {
    kit::split(
        ui,
        if delete.is_some() { 160.0 } else { 0.0 },
        |ui| {
            ui.horizontal(|ui| {
                let saved = kit::button(save)
                    .enabled(reason.is_empty())
                    .show(ui)
                    .clicked();
                ui.add_space(12.0);
                let cancelled = kit::quiet("Cancel").show(ui).clicked();
                ui.add_space(12.0);
                kit::text(ui, T::Caption, reason);
                (saved, cancelled)
            })
            .inner
        },
        |ui| delete.is_some_and(|(label, name)| kit::quiet(label).name(name).show(ui).clicked()),
    )
    .into_flat()
}

trait Flat {
    fn into_flat(self) -> (bool, bool, bool);
}
impl Flat for ((bool, bool), bool) {
    fn into_flat(self) -> (bool, bool, bool) {
        (self.0.0, self.0.1, self.1)
    }
}

impl App {
    pub fn plans_tabs(&mut self, ui: &mut Ui) {
        ui.horizontal(|ui| {
            for (tab, name) in [
                (Tab::Schedules, "Schedules"),
                (Tab::Presets, "Presets"),
                (Tab::Blocklists, "Blocklists"),
            ] {
                if kit::page_tab(ui, name, self.plans.tab == tab) {
                    self.plans.tab = tab;
                    self.plans.close();
                }
                ui.add_space(28.0);
            }
        });
        rule(ui);
        ui.add_space(20.0);
    }

    pub fn plans_page(&mut self, ui: &mut Ui, e: &mut Engine) {
        // Room for the card's edge and shadow.
        egui::Frame::new()
            .inner_margin(Margin {
                left: 1,
                right: 8,
                top: 1,
                bottom: 8,
            })
            .show(ui, |ui| {
                kit::card().show(ui, |ui| match self.plans.tab {
                    Tab::Schedules => self.schedules(ui, e),
                    Tab::Presets => self.presets_tab(ui, e),
                    Tab::Blocklists => self.blocklists(ui, e),
                })
            });
    }

    /// Brings an editor that has just opened into view.
    fn reveal(&mut self, ui: &Ui, top: f32) {
        if std::mem::take(&mut self.plans.opened) {
            let mut rect = ui.min_rect();
            rect.min.y = top - 60.0;
            ui.scroll_to_rect(rect, None);
        }
    }

    // ---- schedules ----

    fn schedules(&mut self, ui: &mut Ui, e: &mut Engine) {
        let locked = e.locked();
        let (_, add) = kit::split(
            ui,
            160.0,
            |ui| {
                ui.horizontal(|ui| {
                    ui.set_height(40.0);
                    kit::text(ui, T::CardTitle, "Your week");
                    ui.add_space(12.0);
                    kit::text(ui, T::Body, "Repeats weekly");
                });
            },
            |ui| {
                let b = kit::primary("Add schedule").icon(glyph::ADD, 14.0);
                b.enabled(!locked).show(ui).clicked()
            },
        );
        if add {
            let first = e
                .settings()
                .templates
                .first()
                .map(|t| t.id.clone())
                .unwrap_or_default();
            self.plans.open(Editor::Schedule(ScheduleEdit {
                id: String::new(),
                template: first,
                days: Vec::new(),
                time: text::minute_of_day(17 * 60),
                ask_first: true,
            }));
        }
        ui.add_space(16.0);
        week_strip(ui, e);
        ui.add_space(28.0);

        let s = e.settings();
        let (on, start, end) = (s.sleep_on, s.sleep_start, s.sleep_end);
        let window = format!(
            "{} to {}",
            text::minute_of_day(start),
            text::minute_of_day(end)
        );
        let (edit, flip) = plan_row(
            ui,
            "Sleep blocking",
            &format!("{window}, every night"),
            true,
            Some(on),
            "Edit sleep blocking",
            "Sleep blocking",
        );
        if flip {
            e.change(|s| s.sleep_on = !on);
        }
        if edit {
            self.plans.open(Editor::Sleep {
                start: text::minute_of_day(start),
                end: text::minute_of_day(end),
                problem: String::new(),
            });
        }
        if matches!(self.plans.editor, Editor::Sleep { .. }) {
            self.sleep_editor(ui, e);
        }

        let schedules = e.settings().schedules.clone();
        for x in &schedules {
            let Some(t) = e.settings().template(&x.template) else {
                continue;
            };
            let name = t.name.clone();
            let mut detail = format!("{}, {}", text::days(&x.days), text::minute_of_day(x.minute));
            if x.ask_first {
                detail += ", Basalt asks 5 minutes before";
            }
            ui.add_space(12.0);
            rule(ui);
            let (edit, flip) = plan_row(
                ui,
                &name,
                &detail,
                !locked,
                Some(x.enabled),
                &format!("Edit the {name} schedule"),
                &format!("The {name} schedule"),
            );
            if flip {
                e.edit_plans(|s| {
                    if let Some(y) = s.schedules.iter_mut().find(|y| y.id == x.id) {
                        y.enabled = !y.enabled;
                    }
                });
            }
            if edit {
                self.plans.open(Editor::Schedule(ScheduleEdit {
                    id: x.id.clone(),
                    template: x.template.clone(),
                    days: x.days.clone(),
                    time: text::minute_of_day(x.minute),
                    ask_first: x.ask_first,
                }));
            }
        }
        ui.add_space(12.0);
        kit::text(ui, T::Caption, next_up(e));
        if matches!(self.plans.editor, Editor::Schedule(_)) {
            self.schedule_editor(ui, e);
        }
        self.status(ui, locked);
    }

    fn status(&self, ui: &mut Ui, locked: bool) {
        let line = if locked {
            "Sealed: schedules and templates stay as they are until this sprint ends."
        } else {
            &self.plans.status
        };
        if !line.is_empty() {
            ui.add_space(12.0);
            let p = Palette::of(ui);
            kit::colored(ui, T::Caption, p.text, line);
        }
    }

    fn sleep_editor(&mut self, ui: &mut Ui, e: &mut Engine) {
        ui.add_space(12.0);
        let top = ui.cursor().top();
        rule(ui);
        ui.add_space(16.0);
        kit::text(
            ui,
            T::Caption,
            "Blocks the blocklist in use every night, inside this window. A window that crosses \
             midnight is fine.",
        );
        ui.add_space(12.0);
        let Editor::Sleep {
            start,
            end,
            problem,
        } = &mut self.plans.editor
        else {
            return;
        };
        ui.horizontal(|ui| {
            for (title, name, value) in [
                ("Starts at", "Sleep block start time", start as &mut String),
                ("Ends at", "Sleep block end time", end),
            ] {
                ui.vertical(|ui| {
                    ui.set_width(112.0);
                    label(ui, title);
                    if kit::field(value, name).width(112.0).show(ui).changed() {
                        problem.clear();
                    }
                });
                ui.add_space(12.0);
            }
        });
        ui.add_space(8.0);
        let example = text::minute_of_day(22 * 60);
        kit::text(ui, T::Caption, format!("Type a time such as {example}."));
        if !problem.is_empty() {
            ui.add_space(12.0);
            let p = Palette::of(ui);
            kit::colored(ui, T::Caption, p.text, problem.as_str());
        }
        ui.add_space(12.0);
        let s = e.settings();
        let now = if !s.sleep_on {
            "Sleep blocking is off.".into()
        } else if e.in_sleep_window() {
            format!(
                "Active now. The shield is up until {}.",
                text::minute_of_day(s.sleep_end)
            )
        } else {
            let at = text::minute_of_day(s.sleep_start);
            format!("Armed. The shield raises itself at {at}.")
        };
        let p = Palette::of(ui);
        kit::colored(ui, T::Caption, p.muted, now);
        ui.add_space(16.0);
        let (save, cancel, _) = footer(ui, "Save window", "", None);
        if save {
            let (from, to) = (text::parse_time(start), text::parse_time(end));
            match (from, to) {
                (None, _) => *problem = text::not_a_time(start, 22 * 60),
                (_, None) => *problem = text::not_a_time(end, 6 * 60),
                (Some(a), Some(b)) if a == b => {
                    *problem = "Start and end can't be the same time. That window would never \
                                open."
                        .into();
                }
                (Some(a), Some(b)) => {
                    e.change(|s| (s.sleep_start, s.sleep_end) = (a, b));
                    e.toast("Sleep window saved.");
                    self.plans.close();
                }
            }
        }
        if cancel {
            self.plans.close();
        }
        self.reveal(ui, top);
    }

    fn schedule_editor(&mut self, ui: &mut Ui, e: &mut Engine) {
        ui.add_space(16.0);
        let top = ui.cursor().top();
        rule(ui);
        ui.add_space(16.0);
        let Editor::Schedule(x) = &mut self.plans.editor else {
            return;
        };
        let templates: Vec<_> = e
            .settings()
            .templates
            .iter()
            .map(|t| (t.id.clone(), t.name.clone()))
            .collect();
        label(ui, "Template");
        wrap(ui, |ui| {
            for (id, name) in &templates {
                if kit::chip(ui, name, name, *id == x.template, false) {
                    x.template = id.clone();
                }
            }
        });
        ui.add_space(8.0);
        label(ui, "Days");
        wrap(ui, |ui| {
            for (day, full) in WEEK.iter().zip(FULL_DAYS) {
                let on = x.days.contains(day);
                if kit::chip(ui, &day.to_string(), full, on, true) {
                    if on {
                        x.days.retain(|d| d != day)
                    } else {
                        x.days.push(*day)
                    }
                }
            }
        });
        ui.add_space(8.0);
        label(ui, "Starts at");
        kit::field(&mut x.time, "Schedule start time")
            .width(112.0)
            .show(ui);
        ui.add_space(16.0);
        if kit::switch(
            ui,
            x.ask_first,
            "Ask five minutes before",
            "Ask five minutes before",
        ) {
            x.ask_first = !x.ask_first;
        }
        ui.add_space(16.0);
        let named = templates
            .iter()
            .find(|t| t.0 == x.template)
            .map(|t| t.1.clone());
        let reason = match (&named, x.days.is_empty()) {
            (None, _) => "Make a template first",
            (_, true) => "Pick at least one day",
            _ => "",
        };
        let name = named.unwrap_or_default();
        let delete =
            (!x.id.is_empty()).then(|| ("Delete schedule", format!("Delete the {name} schedule")));
        let (save, cancel, delete) = footer(ui, "Save schedule", reason, delete);
        if save {
            let Some(minute) = text::parse_time(&x.time) else {
                self.plans.status = text::not_a_time(&x.time, 17 * 60);
                return;
            };
            let id = if x.id.is_empty() {
                new_id()
            } else {
                x.id.clone()
            };
            let old = e.settings().schedules.iter().find(|y| y.id == id).cloned();
            let new = Schedule {
                id: id.clone(),
                template: x.template.clone(),
                days: x.days.clone(),
                minute,
                ask_first: x.ask_first,
                ..old.unwrap_or_default()
            };
            let saved = e.edit_plans(|s| match s.schedules.iter_mut().find(|y| y.id == id) {
                Some(y) => *y = new,
                None => s.schedules.push(new),
            });
            if saved {
                e.toast("Schedule saved.");
                self.plans.close();
            }
        } else if cancel {
            self.plans.close();
        } else if delete {
            let when = text::minute_of_day(text::parse_time(&x.time).unwrap_or(17 * 60));
            self.question = Some(Question {
                title: format!(
                    "Delete the schedule that starts \"{name}\" at {when}, {}?",
                    text::days(&x.days)
                ),
                detail: String::new(),
                yes: "Delete",
                action: Action::DeleteSchedule(x.id.clone()),
            });
        }
        self.reveal(ui, top);
    }

    // ---- presets ----

    fn presets_tab(&mut self, ui: &mut Ui, e: &mut Engine) {
        let locked = e.locked();
        kit::split(
            ui,
            210.0,
            |ui| {
                ui.add_space(8.0);
                kit::text(ui, T::CardTitle, "Presets");
            },
            |ui| {
                let more = kit::icon_button(glyph::MORE, "More template actions").enabled(!locked);
                let more = more.show(ui);
                kit::menu(&more, 230.0).show(|ui| {
                    if kit::menu_item(ui, "Restore built-in templates") {
                        let mut added = 0;
                        e.edit_plans(|s| added = s.restore_built_ins());
                        e.toast(match added {
                            0 => "All three built-in templates are already here.".into(),
                            n => format!("Restored {}.", text::count(n, "template", "templates")),
                        });
                        ui.close();
                    }
                });
                ui.add_space(8.0);
                let new = kit::compact("New template")
                    .icon(glyph::ADD, 14.0)
                    .enabled(!locked);
                if new.show(ui).clicked() {
                    self.edit_template(Template::default());
                }
            },
        );
        if matches!(self.plans.editor, Editor::Template(_)) {
            self.template_editor(ui, e);
        }
        ui.add_space(8.0);
        let templates = e.settings().templates.clone();
        for t in &templates {
            ui.add_space(10.0);
            let list = e.settings().profile(&t.profile);
            let list = list.map(|l| format!(", {} blocklist", l.name));
            let line = t.detail() + &list.unwrap_or_default();
            kit::split(
                ui,
                200.0,
                |ui| {
                    kit::cut(ui, T::Ink, &t.name);
                    ui.add_space(2.0);
                    ui.horizontal(|ui| {
                        ui.set_height(17.0);
                        kit::shield_icon(ui, t.shield, 12.0);
                        ui.add_space(6.0);
                        kit::text(ui, T::Caption, &line);
                    });
                },
                |ui| {
                    let edit = kit::compact("Edit")
                        .icon(glyph::EDIT, 14.0)
                        .enabled(!locked);
                    if edit.name(format!("Edit {}", t.name)).show(ui).clicked() {
                        self.edit_template(t.clone());
                    }
                    ui.add_space(8.0);
                    let start = kit::compact("Start").icon(glyph::PLAY, 14.0);
                    if start.name(format!("Start {}", t.name)).show(ui).clicked() {
                        self.start_template(e, &t.id);
                    }
                },
            );
            ui.add_space(10.0);
        }
        self.status(ui, locked);
    }

    fn edit_template(&mut self, t: Template) {
        self.plans.open(Editor::Template(TemplateEdit {
            name: t.name.clone(),
            minutes: t.minutes.to_string(),
            breaks: t.break_minutes.to_string(),
            old: t,
        }));
        self.plans.grab = true;
    }

    fn template_editor(&mut self, ui: &mut Ui, e: &mut Engine) {
        ui.add_space(12.0);
        let top = ui.cursor().top();
        rule(ui);
        ui.add_space(16.0);
        let grab = std::mem::take(&mut self.plans.grab);
        let Editor::Template(x) = &mut self.plans.editor else {
            return;
        };
        label(ui, "Name");
        kit::field(&mut x.name, "Template name")
            .max(MAX_NAME)
            .grab(grab)
            .show(ui);
        ui.add_space(12.0);
        label(ui, "Sprint minutes (5–240)");
        kit::field(&mut x.minutes, "Sprint minutes")
            .width(112.0)
            .max(3)
            .show(ui);
        ui.add_space(12.0);
        label(ui, "Shield");
        wrap(ui, |ui| {
            for s in Shield::ALL {
                if kit::chip(ui, s.name(), s.name(), s == x.old.shield, false) {
                    x.old.shield = s;
                }
            }
        });
        ui.add_space(8.0);
        label(ui, "Sprints in a row");
        wrap(ui, |ui| {
            let words = [
                ("One sprint", "One sprint, no cycle"),
                ("2 sprints", "Two sprints with breaks"),
                ("3 sprints", "Three sprints with breaks"),
                ("4 sprints", "Four sprints with breaks"),
            ];
            for (n, (short, name)) in CYCLES.into_iter().zip(words) {
                if kit::chip(ui, short, name, n == x.old.cycle, false) {
                    x.old.cycle = n;
                }
            }
        });
        ui.add_space(8.0);
        label(ui, "Break minutes (1–60)");
        kit::field(&mut x.breaks, "Break minutes")
            .width(112.0)
            .max(2)
            .show(ui);
        ui.add_space(16.0);
        label(ui, "Blocklist");
        wrap(ui, |ui| {
            let known = e.settings().profile(&x.old.profile).is_some();
            let name = "Use whichever blocklist sprints use when it starts";
            if kit::chip(ui, "The blocklist in use", name, !known, false) {
                x.old.profile.clear();
            }
            for l in &e.settings().profiles {
                let name = format!("Use the {} blocklist", l.name);
                if kit::chip(ui, &l.name, &name, l.id == x.old.profile, false) {
                    x.old.profile = l.id.clone();
                }
            }
        });
        ui.add_space(8.0);
        let reason = if x.name.trim().is_empty() {
            "Give the template a name"
        } else {
            ""
        };
        let delete =
            (!x.old.id.is_empty()).then(|| ("Delete template", format!("Delete {}", x.old.name)));
        let (save, cancel, delete) = footer(ui, "Save template", reason, delete);
        ui.add_space(16.0);
        rule(ui);
        if save {
            let minutes = x.minutes.trim().parse().ok();
            let breaks = x.breaks.trim().parse().ok();
            let minutes = minutes.filter(|n| (MIN_MINUTES..=MAX_MINUTES).contains(n));
            let breaks = breaks.filter(|n| (1..=60).contains(n));
            let (Some(minutes), Some(break_minutes)) = (minutes, breaks) else {
                self.plans.status = if minutes.is_none() {
                    "Sprint length must be 5–240 minutes.".into()
                } else {
                    "Breaks must be 1–60 minutes.".into()
                };
                return;
            };
            let name = e.settings().unique_template_name(&x.name, &x.old.id);
            let new = Template {
                name: name.clone(),
                minutes,
                break_minutes,
                ..x.old.clone()
            };
            let saved = e.edit_plans(|s| match s.templates.iter_mut().find(|t| t.id == new.id) {
                Some(t) => *t = new,
                None => s.templates.push(new),
            });
            if saved {
                e.toast(format!("\"{name}\" saved."));
                self.plans.close();
            }
        } else if cancel {
            self.plans.close();
        } else if delete {
            let uses = e
                .settings()
                .schedules
                .iter()
                .filter(|s| s.template == x.old.id)
                .count();
            let name = &x.old.name;
            let title = match uses {
                0 => format!("Delete \"{name}\"?"),
                1 => format!("Delete \"{name}\" and the 1 schedule that starts it?"),
                n => format!("Delete \"{name}\" and the {n} schedules that start it?"),
            };
            self.question = Some(Question {
                title,
                detail: String::new(),
                yes: "Delete",
                action: Action::DeleteTemplate(x.old.id.clone()),
            });
        }
        self.reveal(ui, top);
    }

    // ---- blocklists ----

    fn edit_blocklist(&mut self, l: &Profile, add: bool) {
        self.plans.open(Editor::Blocklist {
            id: l.id.clone(),
            name: l.name.clone(),
            deleting: false,
        });
        self.plans.grab = add;
        self.plans.search.clear();
        self.plans.by_name.clear();
    }

    fn blocklists(&mut self, ui: &mut Ui, e: &mut Engine) {
        let locked = e.locked();
        let (_, new) = kit::split(
            ui,
            160.0,
            |ui| {
                ui.horizontal(|ui| {
                    ui.set_height(36.0);
                    kit::text(ui, T::CardTitle, "Blocklists");
                    ui.add_space(12.0);
                    kit::cut(ui, T::Body, "What Basalt blocks during a sprint.");
                });
            },
            |ui| {
                let b = kit::compact("New blocklist").icon(glyph::ADD, 14.0);
                b.enabled(!locked).show(ui).clicked()
            },
        );
        if new {
            let mut id = String::new();
            e.edit_plans(|s| id = s.add_profile("New blocklist", Vec::new()));
            if let Some(l) = e.settings().profile(&id).cloned() {
                self.edit_blocklist(&l, false);
                let active = &e.settings().active().name;
                e.toast(format!(
                    "\"{}\" added, with nothing on it yet. Sprints still use \"{active}\".",
                    l.name
                ));
            }
        }
        ui.add_space(8.0);
        let lists = e.settings().profiles.clone();
        for (i, l) in lists.iter().enumerate() {
            if i > 0 {
                rule(ui);
            }
            let open = matches!(&self.plans.editor, Editor::Blocklist { id, .. } if *id == l.id);
            if open {
                ui.add_space(16.0);
                self.blocklist_editor(ui, e, l);
                ui.add_space(16.0);
            } else {
                ui.add_space(12.0);
                self.blocklist_row(ui, e, l, lists.len() > 1);
                ui.add_space(8.0);
            }
        }
    }

    fn blocklist_row(&mut self, ui: &mut Ui, e: &mut Engine, l: &Profile, many: bool) {
        let locked = e.locked();
        let active = e.settings().active_profile == l.id;
        let p = Palette::of(ui);
        ui.horizontal_top(|ui| {
            ui.vertical(|ui| {
                ui.set_width(200.0);
                let choose = ui
                    .horizontal_top(|ui| {
                        let mut choose = false;
                        if many {
                            ui.add_space(1.0);
                            let name = format!("Use the {} blocklist", l.name);
                            let ring =
                                ui.add_enabled_ui(!locked, |ui| kit::radio(ui, active, &name));
                            choose = ring.inner;
                            ui.add_space(10.0);
                        }
                        ui.vertical(|ui| {
                            kit::cut(ui, T::Ink, &l.name);
                            kit::text(ui, T::Body, text::app_count(l.apps.len()));
                            if many && active {
                                kit::text(ui, T::Caption, "Used for sprints");
                            }
                        });
                        choose
                    })
                    .inner;
                if choose && !active {
                    e.edit_plans(|s| s.active_profile = l.id.clone());
                }
            });
            ui.add_space(24.0);
            let room = ui.available_width() - 100.0;
            ui.vertical(|ui| {
                ui.set_width(room);
                wrap(ui, |ui| {
                    for app in &l.apps {
                        app_chip(ui, p, app);
                    }
                    let add = kit::button("Add an app").icon(glyph::ADD, 14.0).pad(14.0);
                    if add
                        .enabled(!locked)
                        .name(format!("Add an app to {}", l.name))
                        .show(ui)
                        .clicked()
                    {
                        self.edit_blocklist(l, true);
                    }
                });
            });
            ui.with_layout(Layout::right_to_left(Align::Min), |ui| {
                let edit = kit::compact("Edit")
                    .icon(glyph::EDIT, 14.0)
                    .enabled(!locked || active);
                if edit
                    .name(format!("Edit the {} blocklist", l.name))
                    .show(ui)
                    .clicked()
                {
                    self.edit_blocklist(l, false);
                }
            });
        });
    }

    fn blocklist_editor(&mut self, ui: &mut Ui, e: &mut Engine, l: &Profile) {
        let top = ui.cursor().top();
        let locked = e.locked();
        let active = e.settings().active().clone();
        let grab_name = self.plans.opened && !self.plans.grab && l.apps.is_empty();
        let Editor::Blocklist { name, deleting, .. } = &mut self.plans.editor else {
            return;
        };
        ui.add_enabled_ui(!locked, |ui| {
            label(ui, "Name");
            wrap(ui, |ui| {
                let field = kit::field(name, "Blocklist name")
                    .hint("School, Gaming break, Everything")
                    .width(280.0)
                    .max(MAX_NAME)
                    .grab(grab_name)
                    .all()
                    .show(ui);
                let enter = field.lost_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter));
                let clean = plans::clean_name(name, "");
                let ready = !clean.is_empty() && clean != l.name;
                let rename = kit::button("Rename").enabled(ready).show(ui).clicked();
                if ready && (rename || enter) {
                    let new = e.settings().unique_profile_name(&clean, &l.id);
                    let (id, set) = (l.id.clone(), new.clone());
                    e.edit_plans(|s| {
                        if let Some(p) = s.profiles.iter_mut().find(|p| p.id == id) {
                            p.name = set;
                        }
                    });
                    e.toast(format!("Renamed to \"{new}\"."));
                    *name = new;
                }
                if kit::button("Duplicate").show(ui).clicked() {
                    let copy = format!("{} copy", l.name);
                    let mut id = String::new();
                    e.edit_plans(|s| id = s.add_profile(&copy, l.apps.clone()));
                    let copy = e.settings().profile(&id).map(|p| p.name.clone());
                    e.toast(format!(
                        "\"{}\" added, as a copy of \"{}\". Sprints still use \"{}\".",
                        copy.unwrap_or_default(),
                        l.name,
                        active.name
                    ));
                }
                let more = e.settings().profiles.len() > 1;
                if kit::danger("Delete").enabled(more).show(ui).clicked() {
                    *deleting = true;
                }
            });
        });
        kit::text(
            ui,
            T::Caption,
            "Duplicate adds a copy of this blocklist, so “School” or “Gaming break” can be this \
             list with a few apps changed. New blocklist starts an empty one.",
        );
        if *deleting && !locked {
            ui.add_space(12.0);
            let answer = kit::row_card(ui, Margin::same(16), |ui| {
                let apps = text::count(l.apps.len(), "app", "apps");
                kit::text(
                    ui,
                    T::Body,
                    format!("Delete \"{}\" and the {apps} on it?", l.name),
                );
                ui.add_space(12.0);
                ui.horizontal(|ui| {
                    let yes = kit::danger("Delete blocklist").show(ui).clicked();
                    ui.add_space(8.0);
                    (yes, kit::button("Keep it").show(ui).clicked())
                })
                .inner
            });
            if answer.1 {
                *deleting = false;
            } else if answer.0 {
                e.edit_plans(|s| {
                    s.remove_profile(&l.id);
                });
                let mut line = format!("\"{}\" deleted.", l.name);
                if active.id == l.id {
                    line += &format!(" Sprints now use \"{}\".", e.settings().active().name);
                }
                e.toast(line);
                return self.plans.close();
            }
        }
        ui.add_space(16.0);
        ui.horizontal(|ui| {
            if active.id != l.id {
                ui.set_height(40.0);
            }
            if active.id == l.id {
                kit::text(ui, T::Body, "Sprints use this blocklist.");
            } else {
                let line = format!("Sprints use \"{}\", not this blocklist.", active.name);
                kit::text(ui, T::Body, line);
                ui.add_space(12.0);
                if kit::button("Use for sprints")
                    .enabled(!locked)
                    .show(ui)
                    .clicked()
                {
                    e.edit_plans(|s| s.active_profile = l.id.clone());
                }
            }
        });
        ui.add_space(4.0);
        kit::text(
            ui,
            T::Caption,
            if locked {
                format!("Sealed — \"{}\" is locked until this sprint ends.", l.name)
            } else {
                let apps = text::count(l.apps.len(), "app", "apps");
                format!("{apps} on \"{}\".", l.name)
            },
        );
        ui.add_space(12.0);
        let grab_search = self.plans.opened && self.plans.grab;
        ui.add_enabled_ui(!locked, |ui| {
            let width = ui.available_width();
            if width >= 704.0 {
                let half = (width - 24.0) / 2.0;
                ui.horizontal_top(|ui| {
                    ui.vertical(|ui| {
                        ui.set_width(half);
                        self.list_apps(ui, e, l);
                    });
                    ui.add_space(24.0);
                    ui.vertical(|ui| {
                        ui.set_width(half);
                        self.find_app(ui, e, l, grab_search);
                    });
                });
            } else {
                self.list_apps(ui, e, l);
                ui.add_space(20.0);
                self.find_app(ui, e, l, grab_search);
            }
        });
        ui.add_space(16.0);
        let done = kit::button("Done")
            .name("Done editing this blocklist")
            .show(ui)
            .clicked();
        self.reveal(ui, top);
        if done {
            self.plans.close();
        }
    }

    fn list_apps(&mut self, ui: &mut Ui, e: &mut Engine, l: &Profile) {
        label(ui, "Apps on this blocklist");
        if l.apps.is_empty() {
            let line = "Nothing blocked yet. Add the app that pulls you away most.";
            kit::text(ui, T::Body, line);
            ui.add_space(8.0);
        }
        for app in &l.apps {
            let times = e.settings().caught.get(&app.key()).map_or(0, |c| c.times);
            let unsure = self
                .installed
                .iter()
                .any(|x| x.unsure && x.app.same_app(app));
            let p = Palette::of(ui);
            let (flip, remove) = kit::row_card(ui, Margin::symmetric(12, 8), |ui| {
                kit::split(
                    ui,
                    140.0,
                    |ui| {
                        if app.off {
                            ui.multiply_opacity(0.45);
                        }
                        ui.horizontal(|ui| {
                            kit::app_icon(ui, app, 28.0, false);
                            ui.add_space(12.0);
                            ui.vertical(|ui| {
                                kit::cut(ui, T::LabelBold, &app.name).on_hover_text(&app.name);
                                ui.add_space(2.0);
                                kit::cut(ui, T::Caption, known_as(app, times));
                                if unsure {
                                    kit::colored(ui, T::Caption, p.warn, UNSURE);
                                }
                            });
                        });
                    },
                    |ui| {
                        let gone = kit::quiet("Remove").name(format!("Remove {}", app.name));
                        let remove = gone.show(ui).clicked();
                        ui.add_space(4.0);
                        let name = format!("Enable {}", app.name);
                        (kit::switch_small(ui, !app.off, &name), remove)
                    },
                )
                .1
            });
            ui.add_space(8.0);
            if flip || remove {
                let key = app.key();
                e.edit_plans(|s| {
                    if let Some(p) = s.profiles.iter_mut().find(|p| p.id == l.id) {
                        if remove {
                            p.apps.retain(|a| a.key() != key);
                        } else if let Some(a) = p.apps.iter_mut().find(|a| a.key() == key) {
                            a.off = !a.off;
                        }
                    }
                });
            }
        }
        ui.add_space(4.0);
        label(ui, "Add by name");
        let mut add = false;
        ui.horizontal(|ui| {
            let room = ui.available_width() - 82.0;
            let r = kit::field(&mut self.plans.by_name, "The app's program name")
                .hint("The program's name, such as steam")
                .width(room)
                .show(ui);
            add = r.lost_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter));
            ui.add_space(8.0);
            let typed = !self.plans.by_name.trim().is_empty();
            let button = kit::button("Add").size(74.0, 40.0).enabled(typed);
            add |= button.show(ui).clicked();
        });
        ui.add_space(8.0);
        kit::text(
            ui,
            T::Caption,
            "For an app Find an app doesn't list: the name of its program file, such as “steam”.",
        );
        if add {
            match by_name(&self.plans.by_name) {
                Ok(app) => {
                    block(e, l, &app);
                    self.plans.by_name.clear();
                }
                Err(why) => e.toast(why),
            }
        }
    }

    fn find_app(&mut self, ui: &mut Ui, e: &mut Engine, l: &Profile, grab: bool) {
        let (_, refresh) = kit::split(
            ui,
            32.0,
            |ui| {
                ui.add_space(5.0);
                kit::text(ui, T::Field, "Find an app");
            },
            |ui| {
                let b = kit::quiet("").icon(glyph::REFRESH, 16.0).size(28.0, 28.0);
                let name = "Refresh installed apps";
                b.name(name).tip(name).show(ui).clicked()
            },
        );
        if refresh {
            self.installed = catalog::installed();
        }
        ui.add_space(8.0);
        kit::field(&mut self.plans.search, "Search apps")
            .hint("Discord, Steam, Spotify…")
            .grab(grab)
            .show(ui);
        ui.add_space(12.0);
        let found = found(&self.installed, &self.plans.search);
        let p = Palette::of(ui);
        if found.is_empty() {
            let typed = self.plans.search.trim();
            let line = if is_protected(typed) && !typed.is_empty() {
                protected_line(typed)
            } else {
                format!(
                    "No app called “{typed}” found. Type the name of its program file under Add \
                     by name."
                )
            };
            kit::colored(ui, T::Caption, p.warn, line);
            return;
        }
        let mut chosen = None;
        egui::ScrollArea::vertical()
            .id_salt("find")
            .max_height(420.0)
            .min_scrolled_height(420.0)
            .show(ui, |ui| {
                for x in found {
                    let there = l.apps.iter().any(|a| a.same_app(&x.app));
                    kit::split(
                        ui,
                        90.0,
                        |ui| {
                            ui.horizontal(|ui| {
                                kit::app_icon(ui, &x.app, 28.0, false);
                                ui.add_space(12.0);
                                ui.vertical(|ui| {
                                    kit::cut(ui, T::LabelBold, &x.app.name);
                                    ui.add_space(2.0);
                                    ui.horizontal(|ui| {
                                        if !x.group.is_empty() {
                                            tag(ui, x.group);
                                            ui.add_space(8.0);
                                        }
                                        kit::text(ui, T::Caption, "Installed");
                                    });
                                    let note = note_for(x, &self.installed);
                                    if !note.is_empty() {
                                        kit::colored(ui, T::Caption, p.warn, note);
                                    }
                                });
                            });
                        },
                        |ui| {
                            ui.add_space(8.0);
                            let (word, name) = if there {
                                ("Added", format!("{} is blocked", x.app.name))
                            } else {
                                ("Block", format!("Block {}", x.app.name))
                            };
                            if kit::compact(word)
                                .enabled(!there)
                                .name(name)
                                .show(ui)
                                .clicked()
                            {
                                chosen = Some(x.app.clone());
                            }
                        },
                    );
                    ui.add_space(8.0);
                }
            });
        if let Some(app) = chosen {
            block(e, l, &app);
        }
    }
}

const UNSURE: &str = "Basalt may not recognise this one. If it's open and Start doesn't ask about \
                      it, blocking it won't work.";

fn block(e: &mut Engine, l: &Profile, app: &BlockedApp) {
    if l.apps.iter().any(|a| a.same_app(app)) {
        return e.toast(format!("{} is already on the list.", app.name));
    }
    let added = e.edit_plans(|s| {
        if let Some(p) = s.profiles.iter_mut().find(|p| p.id == l.id) {
            p.apps.push(app.clone());
        }
    });
    if added {
        e.toast(format!("{} is on the blocklist.", app.name));
    }
}

fn by_name(typed: &str) -> Result<BlockedApp, String> {
    let typed = typed.trim();
    let program = typed.rsplit('/').next().unwrap_or_default();
    if program.is_empty() {
        return Err("Type a program's name first, such as steam.".into());
    }
    if is_protected(program) {
        return Err(protected_line(program));
    }
    // Only a program that is really there: a name that matches nothing would
    // sit on the list and never block anything.
    catalog::by_name(program).ok_or_else(|| {
        format!(
            "Basalt can't find a program called “{program}”. Open the app first, then add it. \
             Websites can't be blocked on Linux."
        )
    })
}

fn protected_line(name: &str) -> String {
    format!(
        "Basalt never closes your desktop, system processes, terminals or common developer tools, \
         and “{name}” is one of them."
    )
}

fn known_as(app: &BlockedApp, times: u32) -> String {
    let id = app.flatpak.clone().or_else(|| app.snap.clone());
    let mut line = id.unwrap_or_else(|| app.programs.join(", "));
    if times > 0 {
        line += &format!(", blocked {times}×");
    }
    line
}

/// Matches first by how the name starts, then apps people often block.
fn found<'a>(all: &'a [Listed], search: &str) -> Vec<&'a Listed> {
    let q = search.trim().to_lowercase();
    let mut list: Vec<_> = all
        .iter()
        .filter(|x| {
            x.app.name.to_lowercase().contains(&q)
                || x.app.programs.iter().any(|p| p.to_lowercase().contains(&q))
        })
        .collect();
    list.sort_by_key(|x| {
        let name = x.app.name.to_lowercase();
        (
            !name.starts_with(&q),
            x.group.is_empty(),
            x.group == "Browsers",
            name,
        )
    });
    list
}

fn note_for(x: &Listed, all: &[Listed]) -> String {
    let shared = catalog::shares_with(&x.app, all);
    if x.unsure {
        UNSURE.into()
    } else if x.group == "Browsers" {
        "Closes the whole browser, every tab and window.".into()
    } else if !shared.is_empty() {
        format!("Blocking this also blocks {}.", shared.join(", "))
    } else {
        String::new()
    }
}

fn tag(ui: &mut Ui, text: &str) {
    let p = Palette::of(ui);
    egui::Frame::new()
        .fill(p.surface2)
        .stroke(Stroke::new(1.0, p.border))
        .corner_radius(6)
        .inner_margin(Margin::symmetric(8, 1))
        .show(ui, |ui| kit::text(ui, T::Caption, text));
}

fn app_chip(ui: &mut Ui, p: &Palette, app: &BlockedApp) {
    let name = ui.painter().layout_job({
        let mut job =
            egui::text::LayoutJob::simple_singleline(app.name.clone(), regular(14.0), p.text);
        job.wrap = egui::text::TextWrapping::truncate_at_width(200.0);
        job
    });
    let size = vec2(name.size().x + 55.0, 40.0);
    let (rect, r) = ui.allocate_exact_size(size, Sense::hover());
    let edge = Stroke::new(1.0, p.control_edge);
    ui.painter()
        .rect(rect, 8, p.control, edge, StrokeKind::Inside);
    let at = egui::Rect::from_min_size(rect.min + vec2(7.0, 8.0), Vec2::splat(24.0));
    kit::app_icon_at(ui, app, at, false);
    let y = rect.center().y - name.size().y / 2.0;
    ui.painter()
        .galley(egui::pos2(rect.left() + 41.0, y), name, p.text);
    r.on_hover_text(&app.name);
}

fn wrap(ui: &mut Ui, add: impl FnOnce(&mut Ui)) {
    ui.scope(|ui| {
        ui.spacing_mut().item_spacing = vec2(8.0, 8.0);
        ui.horizontal_wrapped(add);
    });
    ui.add_space(8.0);
}

/// A plan with its Edit button and its switch. `(edit, flip)`.
fn plan_row(
    ui: &mut Ui,
    title: &str,
    detail: &str,
    enabled: bool,
    on: Option<bool>,
    edit_name: &str,
    switch_name: &str,
) -> (bool, bool) {
    let out = kit::split(
        ui,
        190.0,
        |ui| {
            ui.add_space(12.0);
            let p = Palette::of(ui);
            kit::styled(ui, title, semibold(14.0), 21.0, p.text);
            kit::text(ui, T::Caption, detail);
        },
        |ui| {
            ui.add_enabled_ui(enabled, |ui| {
                let flip = on.is_some_and(|on| kit::switch_stated(ui, on, switch_name));
                ui.add_space(16.0);
                let edit = kit::compact("Edit").icon(glyph::EDIT, 14.0).name(edit_name);
                (edit.show(ui).clicked(), flip)
            })
            .inner
        },
    );
    out.1
}

fn week_strip(ui: &mut Ui, e: &Engine) {
    let p = Palette::of(ui);
    let s = e.settings();
    let today = Local::now().date_naive();
    let monday = week_start(today);
    let days: Vec<Vec<(u32, String)>> = (0..7)
        .map(|i| {
            let day = monday + Duration::days(i);
            let mut list: Vec<_> = s
                .schedules
                .iter()
                .filter(|x| x.enabled && x.days.contains(&WEEK[i as usize]))
                .filter(|x| !x.skipped.contains(&day))
                .filter_map(|x| Some((x.minute, s.template(&x.template)?.name.clone())))
                .collect();
            list.sort();
            list
        })
        .collect();
    let most = days.iter().map(Vec::len).max().unwrap_or(0).max(2) as f32;
    let height = 14.0 + 17.0 + 6.0 + 23.0 + 10.0 + most * 23.0 + 14.0;
    let (rect, _) = ui.allocate_exact_size(vec2(ui.available_width(), height), Sense::hover());
    let wide = rect.width() / 7.0;
    for (i, starts) in days.iter().enumerate() {
        let day = monday + Duration::days(i as i64);
        let min = rect.min + vec2(wide * i as f32 + 3.0, 0.0);
        let cell = egui::Rect::from_min_size(min, vec2(wide - 6.0, height));
        let edge = if day == today {
            p.primary
        } else {
            egui::Color32::TRANSPARENT
        };
        ui.painter().rect(
            cell,
            8,
            p.control,
            Stroke::new(1.0, edge),
            StrokeKind::Inside,
        );
        let x = cell.center().x;
        let top = egui::Align2::CENTER_TOP;
        let at = |y: f32| egui::pos2(x, cell.top() + y);
        ui.painter()
            .text(at(14.0), top, day.format("%a"), regular(12.0), p.faint);
        ui.painter()
            .text(at(37.0), top, day.format("%-d"), semibold(18.0), p.text);
        for (n, (minute, name)) in starts.iter().enumerate() {
            let time = text::minute_of_day(*minute);
            let y = 70.0 + 23.0 * n as f32;
            let chip = egui::Rect::from_min_size(
                egui::pos2(cell.left() + 4.0, cell.top() + y),
                vec2(cell.width() - 8.0, 21.0),
            );
            ui.painter().rect_filled(chip, 6, p.primary_soft);
            let center = egui::Align2::CENTER_CENTER;
            ui.painter()
                .text(chip.center(), center, &time, regular(12.0), p.text);
            let r = ui.interact(chip, ui.scope_id().with(("start", i, n)), Sense::hover());
            r.on_hover_text(format!("{}, {time}, {name}", text::long_day(day)));
        }
    }
}

fn next_up(e: &Engine) -> String {
    let s = e.settings();
    if s.schedules.is_empty() {
        return "No other schedules yet".into();
    }
    let Some((at, t)) = e.next_schedule() else {
        return "All your schedules are off".into();
    };
    let days = (at.date() - Local::now().date_naive()).num_days();
    let when = match days {
        ..=0 if chrono::Timelike::hour(&at) >= 17 => "tonight".into(),
        ..=0 => "today".into(),
        1 => "tomorrow".into(),
        2..=6 => at.format("%a").to_string(),
        _ => format!("next {}", at.format("%a")),
    };
    format!("Next: {when} {}, {}", text::time(at), t.name)
}
