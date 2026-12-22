//! Settings (`DesktopApp/Views/SettingsView.xaml`). Every choice applies at once.
//! Only what this app does has a row: no license, updates or tray.

use std::path::{Path, PathBuf};

use basalt_core::progress::GoalKind;
use basalt_core::settings::{Notice, Theme};
use basalt_core::{export, text};
use chrono::{Datelike, Duration, Local, Months, NaiveDate};
use egui::{Margin, Rect, Sense, Stroke, StrokeKind, Ui, UiBuilder, pos2, vec2};

use super::{Action, App, Question, overlays};
use crate::engine::Engine;
use crate::kit::{self, T, glyph};
use crate::theme::{self, Palette, regular, semibold};

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Group {
    Focus,
    App,
    Notifications,
    Data,
    About,
}

const GROUPS: [(Group, &str, &str); 5] = [
    (Group::Focus, "Focus", "Focus"),
    (Group::App, "App", "App"),
    (Group::Notifications, "Notifications", "Notifications"),
    (Group::Data, "Your data", "Data"),
    (Group::About, "About", "About"),
];

const HELP: &str = "basaltbrand@gmail.com";

pub struct State {
    pub jump: Option<Group>,
    at: Group,
    fields: Option<Fields>,
    from: NaiveDate,
    to: NaiveDate,
    month: Option<NaiveDate>,
    markdown: bool,
    exported: String,
    pub data_status: String,
    backups: bool,
    help: String,
}

struct Fields {
    goal: String,
    short: String,
    long: String,
}

impl Default for State {
    fn default() -> Self {
        let today = Local::now().date_naive();
        Self {
            jump: None,
            at: Group::Focus,
            fields: None,
            from: today - Duration::days(29),
            to: today,
            month: None,
            markdown: false,
            exported: String::new(),
            data_status: String::new(),
            backups: false,
            help: String::new(),
        }
    }
}

// ---- starting at sign-in ----

fn autostart_file() -> Option<PathBuf> {
    let set = |n| {
        std::env::var_os(n)
            .filter(|v| !v.is_empty())
            .map(PathBuf::from)
    };
    let config = set("XDG_CONFIG_HOME").or_else(|| set("HOME").map(|h| h.join(".config")))?;
    Some(config.join("autostart/basalt.desktop"))
}

pub fn autostart_on() -> bool {
    autostart_file().is_some_and(|f| f.is_file())
}

pub fn set_autostart(on: bool) -> std::io::Result<()> {
    let Some(file) = autostart_file() else {
        return Ok(());
    };
    if !on {
        return std::fs::remove_file(file);
    }
    let exe = std::env::current_exe()?;
    if let Some(dir) = file.parent() {
        std::fs::create_dir_all(dir)?;
    }
    let exe = exe
        .display()
        .to_string()
        .replace('\\', "\\\\")
        .replace('"', "\\\"");
    std::fs::write(
        file,
        format!(
            "[Desktop Entry]\nType=Application\nName=Basalt\nExec=\"{exe}\" --minimized\n\
             Icon=basalt\n"
        ),
    )
}

/// The person's Documents folder, or their home.
fn documents() -> Option<PathBuf> {
    let home = std::env::var_os("HOME").map(PathBuf::from)?;
    let config = std::env::var_os("XDG_CONFIG_HOME").map_or(home.join(".config"), PathBuf::from);
    let named = std::fs::read_to_string(config.join("user-dirs.dirs"))
        .ok()
        .and_then(|t| {
            let line = t
                .lines()
                .find_map(|l| l.strip_prefix("XDG_DOCUMENTS_DIR="))?;
            Some(PathBuf::from(
                line.trim_matches('"').replace("$HOME", home.to_str()?),
            ))
        });
    let named = named.unwrap_or_else(|| home.join("Documents"));
    Some(if named.is_dir() { named } else { home })
}

/// Saves under this name in Documents. A file already there is never replaced.
fn save(name: &str, extension: &str, contents: &str) -> std::io::Result<PathBuf> {
    use std::io::Write;
    use std::os::unix::fs::OpenOptionsExt;
    let dir = documents().ok_or(std::io::ErrorKind::NotFound)?;
    let mut n = 1;
    loop {
        let suffix = if n == 1 {
            String::new()
        } else {
            format!(" ({n})")
        };
        let path = dir.join(format!("{name}{suffix}.{extension}"));
        let new = std::fs::OpenOptions::new()
            .write(true)
            .create_new(true)
            .mode(0o600)
            .open(&path);
        match new {
            Ok(mut f) => {
                f.write_all(contents.as_bytes())?;
                return Ok(path);
            }
            Err(e) if e.kind() == std::io::ErrorKind::AlreadyExists && n < 100 => n += 1,
            Err(e) => return Err(e),
        }
    }
}

fn card(ui: &mut Ui, title: &str, add: impl FnOnce(&mut Ui)) {
    kit::card()
        .margin(Margin {
            left: 20,
            right: 20,
            top: 16,
            bottom: 20,
        })
        .show(ui, |ui| {
            if !title.is_empty() {
                kit::text(ui, T::CardTitle, title);
                ui.add_space(8.0);
            }
            add(ui);
        });
    ui.add_space(16.0);
}

fn divider(ui: &mut Ui) {
    let p = Palette::of(ui);
    ui.add_space(16.0);
    kit::line(ui, p.divider);
    ui.add_space(16.0);
}

/// A switch with a line under it saying what it does.
fn setting(ui: &mut Ui, on: bool, label: &str, note: &str) -> bool {
    let flip = kit::switch(ui, on, label, label);
    if !note.is_empty() {
        ui.add_space(4.0);
        ui.scope(|ui| {
            ui.set_max_width(ui.available_width() - 60.0);
            kit::text(ui, T::Caption, note);
        });
    }
    flip
}

fn number(ui: &mut Ui, value: &mut String, name: &str, unit: &str) -> bool {
    ui.horizontal(|ui| {
        let changed = kit::field(value, name)
            .width(72.0)
            .max(3)
            .show(ui)
            .changed();
        ui.add_space(12.0);
        kit::text(ui, T::Body, unit);
        changed
    })
    .inner
}

impl App {
    pub fn settings_page(&mut self, ui: &mut Ui, e: &mut Engine, rect: Rect) {
        let row = rect.width() < 900.0;
        let mut wanted = self.settings.jump.take();
        let body = if row {
            ui.scope(|ui| {
                ui.horizontal_wrapped(|ui| {
                    for (group, name, _) in GROUPS {
                        if kit::nav_row(ui, name, self.settings.at == group) {
                            wanted = Some(group);
                        }
                    }
                });
            });
            Rect::from_min_max(pos2(rect.left(), ui.min_rect().bottom() + 12.0), rect.max)
        } else {
            for (group, name, _) in GROUPS {
                let chosen = self.settings.at == group;
                let nav = kit::Nav {
                    label: name,
                    icon: None,
                    chosen,
                    compact: false,
                    height: 34.0,
                    covered: false,
                };
                if nav.show(ui, 164.0) {
                    wanted = Some(group);
                }
            }
            Rect::from_min_max(pos2(rect.left() + 180.0, rect.top()), rect.max)
        };
        ui.scope_builder(UiBuilder::new().max_rect(body), |ui| {
            let mut tops = Vec::new();
            let out = egui::ScrollArea::vertical()
                .id_salt("settings")
                .auto_shrink(false)
                .show(ui, |ui| {
                    egui::Frame::new()
                        .inner_margin(Margin {
                            left: 1,
                            right: 8,
                            top: 1,
                            bottom: 0,
                        })
                        .show(ui, |ui| {
                            for (i, (group, _, header)) in GROUPS.into_iter().enumerate() {
                                ui.add_space(if i == 0 { 0.0 } else { 16.0 });
                                let r = kit::text(ui, T::H2, header);
                                tops.push((group, r.rect.top()));
                                if wanted == Some(group) {
                                    let up = r.rect.expand2(vec2(0.0, 4.0));
                                    ui.scroll_to_rect(up, Some(egui::Align::Min));
                                }
                                ui.add_space(12.0);
                                match group {
                                    Group::Focus => self.focus_group(ui, e),
                                    Group::App => self.app_group(ui, e),
                                    Group::Notifications => notifications(ui, e),
                                    Group::Data => self.data_group(ui, e),
                                    Group::About => self.about_group(ui, e),
                                }
                            }
                        });
                });
            // The rail follows the page.
            let end = out.content_size.y - out.inner_rect.height();
            self.settings.at = if out.state.clamped_offset().y >= end - 1.0 && end > 0.0 {
                Group::About
            } else {
                let line = out.inner_rect.top() + 24.0;
                tops.iter()
                    .rev()
                    .find(|t| t.1 <= line)
                    .map_or(Group::Focus, |t| t.0)
            };
            if let Some(g) = wanted {
                self.settings.at = g;
                ui.request_repaint();
            }
        });
    }

    fn focus_group(&mut self, ui: &mut Ui, e: &mut Engine) {
        let p = Palette::of(ui);
        let s = e.settings();
        let today = Local::now().date_naive();
        let f = self.settings.fields.get_or_insert_with(|| Fields {
            goal: s.goal_target.to_string(),
            short: s.short_break.to_string(),
            long: s.long_break.to_string(),
        });
        card(ui, "Daily goal", |ui| {
            kit::text(
                ui,
                T::Caption,
                "With a goal set, a day counts towards your streak only once you reach it.",
            );
            ui.add_space(16.0);
            let kind = e.settings().goal;
            let kinds = [GoalKind::Off, GoalKind::Minutes, GoalKind::Sprints];
            let mut pick = kit::segments("Daily goal");
            for (k, name) in kinds
                .iter()
                .zip(["No goal", "Minutes focused", "Sprints completed"])
            {
                pick = pick.item(name, name, *k == kind);
            }
            if let Some(i) = pick.show(ui)
                && kinds[i] != kind
            {
                let target = [0, 90, 3][i];
                f.goal = target.to_string();
                e.change(|s| {
                    (s.goal, s.goal_target) = (kinds[i], target);
                    s.settle(today);
                });
            }
            if kind != GoalKind::Off {
                let (min, max) = kind.limits();
                let (unit, units) = if kind == GoalKind::Minutes {
                    ("minutes per day", "minutes")
                } else {
                    ("sprints per day", "sprints")
                };
                ui.add_space(16.0);
                let changed = number(ui, &mut f.goal, "Daily goal target", unit);
                let typed = f.goal.trim().parse::<u32>().ok();
                match typed {
                    Some(n) if (min..=max).contains(&n) => {
                        if changed {
                            e.change(|s| {
                                s.goal_target = n;
                                s.settle(today);
                            });
                        }
                    }
                    other => {
                        ui.add_space(8.0);
                        let line = match other {
                            None => "Enter a number.".to_owned(),
                            Some(_) => format!("Between {min} and {max} {units}."),
                        };
                        kit::colored(ui, T::Caption, p.danger, line);
                    }
                }
                divider(ui);
                kit::text(
                    ui,
                    T::Caption,
                    "A planned day off keeps your streak without counting as focus.",
                );
                ui.add_space(12.0);
                let off = e.settings().skipped.contains(&today);
                let can = e.settings().can_skip(today);
                ui.horizontal(|ui| {
                    let label = if off {
                        "Undo day off"
                    } else {
                        "Take today off"
                    };
                    if kit::button(label).enabled(off || can).show(ui).clicked() {
                        e.change(|s| {
                            if off {
                                s.skipped.retain(|d| *d != today)
                            } else {
                                s.skipped.push(today)
                            }
                        });
                    }
                    ui.add_space(12.0);
                    let left = if can { "1 day off" } else { "0 days off" };
                    kit::text(ui, T::Caption, format!("{left} left this week"));
                });
            }
        });
        card(ui, "Breaks", |ui| {
            kit::text(
                ui,
                T::Caption,
                "A break is offered after a sprint finishes. The sprint's shield is down while one \
                 runs (the sleep window still applies), and a break changes nothing about your \
                 momentum, streak or daily goal.",
            );
            for (title, name, value, long) in [
                (
                    "Break length",
                    "Break length in minutes",
                    &mut f.short,
                    false,
                ),
                (
                    "Longer break",
                    "Longer break length in minutes",
                    &mut f.long,
                    true,
                ),
            ] {
                ui.add_space(16.0);
                kit::text(ui, T::Field, title);
                ui.add_space(8.0);
                let changed = number(ui, value, name, "minutes");
                match value.trim().parse::<u32>() {
                    Ok(n) if (1..=60).contains(&n) => {
                        if changed {
                            e.change(|s| {
                                *(if long {
                                    &mut s.long_break
                                } else {
                                    &mut s.short_break
                                }) = n
                            });
                        }
                    }
                    _ => {
                        ui.add_space(8.0);
                        let line = "Choose between 1 and 60 minutes.";
                        kit::colored(ui, T::Caption, p.warn, line);
                    }
                }
            }
            ui.add_space(8.0);
            let line = "The longer break comes after every 4 completed sprints in a row.";
            kit::text(ui, T::Caption, line);
        });
        card(ui, "Shields", |ui| {
            ui.add_space(8.0);
            let on = e.settings().soft_notice;
            let note = "When a blocked app is opened during a Soft sprint, Basalt sends a \
                        notification. Nothing is closed.";
            if setting(ui, on, "Show a notice at Soft", note) {
                e.change(|s| s.soft_notice = !on);
            }
        });
    }

    fn app_group(&mut self, ui: &mut Ui, e: &mut Engine) {
        card(ui, "Preferences", |ui| {
            ui.add_space(8.0);
            let on = autostart_on();
            let note =
                "Opens minimized, so schedules, sleep blocking and a sprint survive a restart.";
            if setting(ui, on, "Start when you sign in", note) && set_autostart(!on).is_err() {
                e.toast("Basalt couldn't change that. Check the autostart folder in ~/.config.");
            }
            divider(ui);
            let on = e.settings().keep_running;
            let note = "While a sprint, a schedule or sleep blocking needs Basalt, closing the \
                        window minimizes it instead.";
            if setting(ui, on, "Keep running when the window is closed", note) {
                e.change(|s| s.keep_running = !on);
            }
            ui.add_space(16.0);
            if kit::button("Quit Basalt").show(ui).clicked() {
                if e.ask_to_quit(crate::engine::mono_ms() as u64) {
                    self.quit = true;
                    ui.send_viewport_cmd(egui::ViewportCommand::Close);
                } else {
                    self.go(super::Page::Today);
                }
            }
        });
        card(ui, "Appearance", |ui| {
            let line = "System follows your desktop's light or dark setting, and changes with it.";
            kit::text(ui, T::Caption, line);
            ui.add_space(16.0);
            let themes = [Theme::System, Theme::Dark, Theme::Light];
            let mut pick = kit::segments("Theme");
            for (t, name) in themes.iter().zip(["System", "Dark", "Light"]) {
                pick = pick.item(name, &format!("{name} theme"), *t == self.theme);
            }
            if let Some(i) = pick.show(ui) {
                self.theme = themes[i];
                theme::apply(ui.ctx(), self.theme);
                e.change(|s| s.theme = themes[i]);
            }
        });
    }

    fn data_group(&mut self, ui: &mut Ui, e: &mut Engine) {
        card(ui, "Export your journal", |ui| {
            kit::text(
                ui,
                T::Caption,
                "Save your sprints and journal lines as a file you keep, in your Documents \
                 folder. Nothing is uploaded.",
            );
            ui.add_space(16.0);
            ui.horizontal(|ui| {
                let st = &mut self.settings;
                for (title, name, day) in [
                    ("From", "Export from date", &mut st.from),
                    ("To", "Export to date", &mut st.to),
                ] {
                    ui.vertical(|ui| {
                        ui.set_width(150.0);
                        kit::text(ui, T::Field, title);
                        ui.add_space(8.0);
                        date_picker(ui, name, day, &mut st.month);
                    });
                    ui.add_space(16.0);
                }
            });
            ui.add_space(16.0);
            kit::text(ui, T::Field, "Format");
            ui.add_space(8.0);
            let md = self.settings.markdown;
            let pick = kit::segments("Format")
                .item("CSV (spreadsheet)", "CSV, for a spreadsheet", !md)
                .item("Markdown", "Markdown", md);
            if let Some(i) = pick.show(ui) {
                self.settings.markdown = i == 1;
            }
            ui.add_space(16.0);
            let (from, to) = (self.settings.from, self.settings.to);
            let list = export::in_range(&e.settings().sessions, from, to);
            let count = text::count(list.len(), "sprint", "sprints");
            let clicked = ui
                .horizontal(|ui| {
                    let b = kit::button("Export")
                        .name("Export journal")
                        .show(ui)
                        .clicked();
                    ui.add_space(12.0);
                    kit::text(ui, T::Caption, format!("{count} in this range"));
                    b
                })
                .inner;
            if clicked {
                let name = format!("Basalt journal {} to {}", from.min(to), from.max(to));
                let saved = if md {
                    save(&name, "md", &export::markdown(&list, from, to))
                } else {
                    save(&name, "csv", &export::csv(&list))
                };
                self.settings.exported = match saved {
                    Ok(path) => format!("Saved {count} to {}.", path.display()),
                    Err(e) => format!("Could not save that file: {e}."),
                };
            }
            status(ui, &self.settings.exported);
        });
        card(ui, "Your data", |ui| {
            let dir = e.data_dir();
            kit::text(
                ui,
                T::Caption,
                format!(
                    "Sprints, journal, blocklists and momentum are stored on this PC, in files \
                     only you can read, at {dir}. This version makes no internet connections."
                ),
            );
            divider(ui);
            let running = e.live().is_some();
            ui.horizontal_wrapped(|ui| {
                let all = kit::button("Export everything").show(ui);
                if all.clicked() {
                    let name = format!("basalt-data-{}", Local::now().date_naive());
                    let json = serde_json::to_string_pretty(e.settings()).unwrap_or_default();
                    self.settings.data_status = match save(&name, "json", &json) {
                        Ok(path) => format!("Saved to {}.", path.display()),
                        Err(e) => format!("Could not save that file: {e}."),
                    };
                }
                ui.add_space(8.0);
                if kit::danger("Delete everything")
                    .enabled(!running)
                    .show(ui)
                    .clicked()
                {
                    self.question = Some(Question {
                        title: "Delete everything on this PC.".into(),
                        detail: "This removes your sprints, journal, blocklists, presets, \
                                 schedules, momentum and backups from this computer. This cannot \
                                 be undone."
                            .into(),
                        yes: "Delete everything",
                        action: Action::DeleteEverything,
                    });
                }
            });
            if running {
                ui.add_space(12.0);
                let p = Palette::of(ui);
                let line = "Finish your sprint first — deleting everything would end it.";
                kit::colored(ui, T::Caption, p.danger, line);
            }
            status(ui, &self.settings.data_status);
            divider(ui);
            self.backups(ui, e, running);
        });
    }

    fn backups(&mut self, ui: &mut Ui, e: &mut Engine, running: bool) {
        let p = Palette::of(ui);
        kit::styled(ui, "Backups", semibold(14.0), 21.0, p.text);
        ui.add_space(4.0);
        kit::text(
            ui,
            T::Caption,
            "Basalt keeps a copy of this data from each of the last 7 days you used it, on this \
             PC only. If the file is ever damaged, the newest readable copy is restored and Basalt \
             tells you.",
        );
        ui.add_space(12.0);
        let open = self.settings.backups;
        if kit::disclosure("Restore a backup", open).show(ui).clicked() {
            self.settings.backups = !open;
        }
        if !open {
            return;
        }
        ui.add_space(12.0);
        let copies = e.copies();
        if copies.is_empty() {
            let line = "No backups yet. One is made on each day you use Basalt.";
            kit::text(ui, T::Caption, line);
        }
        for copy in copies {
            let label = saved_at(&copy);
            kit::split(
                ui,
                110.0,
                |ui| {
                    ui.add_space(9.0);
                    kit::text(ui, T::Body, &label);
                },
                |ui| {
                    let name = format!("Restore the copy from {label}");
                    if kit::button("Restore")
                        .enabled(!running)
                        .name(name)
                        .show(ui)
                        .clicked()
                    {
                        self.question = Some(Question {
                            title: format!("Go back to the copy saved {}?", lower_first(&label)),
                            detail: "Sprints and changes made after that will be replaced.".into(),
                            yes: "Restore this copy",
                            action: Action::Restore(copy.clone()),
                        });
                    }
                },
            );
            ui.add_space(8.0);
        }
    }

    fn about_group(&mut self, ui: &mut Ui, e: &mut Engine) {
        card(ui, "", |ui| {
            let version = env!("CARGO_PKG_VERSION");
            kit::text(
                ui,
                T::LabelBold,
                format!("Version {version}, Linux preview"),
            );
            ui.add_space(8.0);
            kit::text(
                ui,
                T::Caption,
                "This preview doesn't have licensing, website blocking, a tray icon, the mini \
                 timer or updates.",
            );
        });
        card(ui, "Get help", |ui| {
            kit::text(
                ui,
                T::Caption,
                "If something is wrong, write to us. Nothing is sent for you.",
            );
            ui.add_space(16.0);
            kit::text(ui, T::Field, "Support email");
            ui.add_space(8.0);
            ui.horizontal(|ui| {
                let p = Palette::of(ui);
                let (rect, _) = ui.allocate_exact_size(vec2(220.0, 40.0), Sense::hover());
                let edge = Stroke::new(1.0, p.well_edge);
                ui.painter().rect(rect, 8, p.well, edge, StrokeKind::Inside);
                let at = pos2(rect.left() + 12.0, rect.center().y);
                let left = egui::Align2::LEFT_CENTER;
                ui.painter().text(at, left, HELP, regular(13.0), p.text);
                ui.add_space(8.0);
                if kit::button("Copy")
                    .name("Copy support email")
                    .show(ui)
                    .clicked()
                {
                    ui.copy_text(HELP.to_owned());
                    self.settings.help = "Copied the support email.".into();
                }
            });
            status(ui, &self.settings.help);
        });
        card(ui, "Advanced", |ui| {
            ui.add_space(4.0);
            ui.horizontal(|ui| {
                if kit::button("Show the welcome again").show(ui).clicked() {
                    if e.live().is_some() {
                        e.toast("Finish this sprint first, then open the welcome again.");
                    } else {
                        self.welcome = Some(overlays::Welcome::new(&self.installed));
                    }
                }
                ui.add_space(8.0);
                if kit::button("Open the data folder").show(ui).clicked() {
                    super::open_outside(&e.data_dir());
                }
            });
        });
    }
}

fn status(ui: &mut Ui, line: &str) {
    if !line.is_empty() {
        ui.add_space(12.0);
        let p = Palette::of(ui);
        kit::colored(ui, T::Caption, p.muted, line);
    }
}

fn notifications(ui: &mut Ui, e: &mut Engine) {
    card(ui, "", |ui| {
        kit::text(
            ui,
            T::Caption,
            "The warning before an app is closed is always shown: without it, Basalt closes \
             nothing.",
        );
        ui.add_space(16.0);
        let on = e.settings().notifications;
        if setting(ui, on, "Notifications", "") {
            e.change(|s| s.notifications = !on);
        }
        divider(ui);
        ui.add_enabled_ui(on, |ui| {
            for (i, (what, label, note)) in [
                (Notice::SprintStarted, "Sprint started", ""),
                (Notice::FiveMinutesLeft, "5 minutes left", ""),
                (Notice::SprintComplete, "Sprint complete", ""),
                (
                    Notice::SprintInterrupted,
                    "Sprint interrupted",
                    "When a sprint ran out while Basalt wasn't there for most of it.",
                ),
                (Notice::BreakOver, "Break over", ""),
                (
                    Notice::ScheduledSprint,
                    "Scheduled sprint",
                    "Five minutes before a schedule starts, when one starts without asking, and \
                     when one was missed.",
                ),
                (Notice::AppClosing, "A blocked app was closed", ""),
            ]
            .into_iter()
            .enumerate()
            {
                if i > 0 {
                    ui.add_space(16.0);
                }
                let on = !e.settings().notices_off.contains(&what);
                if setting(ui, on, label, note) {
                    e.change(|s| {
                        s.notices_off.retain(|n| *n != what);
                        if on {
                            s.notices_off.push(what);
                        }
                    });
                }
            }
        });
    });
}

/// "Today at 3:10 PM", from when the copy was made.
fn saved_at(copy: &Path) -> String {
    let Some(at) = std::fs::metadata(copy).and_then(|m| m.modified()).ok() else {
        return "Unknown day".into();
    };
    let at = chrono::DateTime::<Local>::from(at).naive_local();
    let time = text::time(at);
    match (Local::now().date_naive() - at.date()).num_days() {
        0 => format!("Today at {time}"),
        1 => format!("Yesterday at {time}"),
        _ => format!("{} at {time}", at.format("%B %-d")),
    }
}

fn lower_first(s: &str) -> String {
    if s.starts_with("Today") || s.starts_with("Yesterday") {
        s[..1].to_lowercase() + &s[1..]
    } else {
        format!("on {s}")
    }
}

fn date_picker(ui: &mut Ui, name: &str, day: &mut NaiveDate, month: &mut Option<NaiveDate>) {
    let p = Palette::of(ui);
    let (rect, r) = ui.allocate_exact_size(vec2(150.0, 40.0), Sense::click());
    let shown = text::date(*day);
    r.widget_info(|| {
        egui::WidgetInfo::labeled(egui::Role::Button, true, format!("{name}, {shown}"))
    });
    let edge = Stroke::new(
        1.0,
        if r.hovered() {
            p.border_strong
        } else {
            p.well_edge
        },
    );
    ui.painter().rect(rect, 8, p.well, edge, StrokeKind::Inside);
    let y = rect.bottom() - 0.5;
    let line = [pos2(rect.left() + 5.0, y), pos2(rect.right() - 5.0, y)];
    ui.painter()
        .line_segment(line, Stroke::new(1.0, p.well_line));
    let left = egui::Align2::LEFT_CENTER;
    let at = pos2(rect.left() + 12.0, rect.center().y);
    ui.painter().text(at, left, shown, regular(13.0), p.text);
    let at = pos2(rect.right() - 19.0, rect.center().y);
    ui.painter().text(
        at,
        egui::Align2::CENTER_CENTER,
        glyph::PLANS,
        theme::icon(16.0),
        p.muted,
    );
    if r.clicked() {
        *month = day.with_day(1);
    }
    let popup = kit::menu(&r, 268.0).close_behavior(egui::PopupCloseBehavior::CloseOnClickOutside);
    popup.show(|ui| {
        let first = month.unwrap_or(*day).with_day(1).unwrap_or(*day);
        egui::Frame::new().inner_margin(8).show(ui, |ui| {
            ui.horizontal(|ui| {
                let last = kit::icon_button(glyph::LEFT, "Previous month").size(32.0, 32.0);
                if last.show(ui).clicked() {
                    *month = first.checked_sub_months(Months::new(1));
                }
                let (title, _) = ui.allocate_exact_size(vec2(188.0, 32.0), Sense::hover());
                let words = first.format("%B %Y");
                let center = egui::Align2::CENTER_CENTER;
                ui.painter()
                    .text(title.center(), center, words, semibold(13.0), p.text);
                let next = kit::icon_button(glyph::RIGHT, "Next month").size(32.0, 32.0);
                if next.show(ui).clicked() {
                    *month = first.checked_add_months(Months::new(1));
                }
            });
            ui.add_space(4.0);
            let start = basalt_core::progress::week_start(first);
            let (grid, id) = ui.allocate_exact_size(vec2(252.0, 24.0 + 6.0 * 36.0), Sense::hover());
            let center = egui::Align2::CENTER_CENTER;
            for i in 0..42 {
                let d = start + Duration::days(i);
                let (col, row) = ((i % 7) as f32, (i / 7) as f32);
                let at = grid.min + vec2(col * 36.0 + 18.0, 24.0 + row * 36.0 + 18.0);
                if i < 7 {
                    let head = pos2(at.x, grid.top() + 10.0);
                    ui.painter()
                        .text(head, center, d.format("%a"), regular(12.0), p.muted);
                }
                let cell = Rect::from_center_size(at, vec2(32.0, 32.0));
                let r = ui.interact(cell, id.id.with(i), Sense::click());
                r.widget_info(|| {
                    egui::WidgetInfo::selected(
                        egui::Role::Button,
                        true,
                        d == *day,
                        text::long_day(d),
                    )
                });
                let today = d == Local::now().date_naive();
                if d == *day {
                    let edge = Stroke::new(1.0, p.primary);
                    ui.painter()
                        .rect(cell, 8, p.primary_soft, edge, StrokeKind::Inside);
                } else if r.hovered() || r.has_focus() {
                    ui.painter().rect_filled(cell, 8, p.control_hover);
                }
                let bold = today || d == *day;
                let font = if bold { semibold(13.0) } else { regular(13.0) };
                let ink = match (d == *day, today, d.month() == first.month()) {
                    (true, ..) => p.text,
                    (_, true, _) => p.primary,
                    (_, _, true) => p.text,
                    _ => p.muted,
                };
                ui.painter().text(at, center, d.day(), font, ink);
                if r.clicked() {
                    *day = d;
                    ui.close();
                }
            }
        });
    });
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn dates_read_as_part_of_a_question() {
        assert_eq!(lower_first("Today at 3:10 PM"), "today at 3:10 PM");
        assert_eq!(
            lower_first("December 3 at 3:10 PM"),
            "on December 3 at 3:10 PM"
        );
    }
}
