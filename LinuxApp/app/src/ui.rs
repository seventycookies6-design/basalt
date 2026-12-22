use std::time::Duration;

use basalt_core::end::{self, EndFlow};
use basalt_core::settings::{MAX_MINUTES, MIN_MINUTES, PRESETS, Session, Theme};
use basalt_core::shield::Shield;
use chrono::Local;
use egui::{
    Align, Atom, Button, Color32, CornerRadius, FontId, Layout, Margin, RichText, ScrollArea,
    Sense, Stroke, Ui, vec2,
};

use crate::catalog::{self, Listed};
use crate::engine::{Engine, Live, Shared, mono_ms};
use crate::notify::{Desktop, Notifier};
use crate::theme::{self, Palette};

const WIDTH: f32 = 560.0;
const HELD_BACK: &str = "Notifications are paused, so Basalt can't warn you before closing an app. \
                         It leaves blocked apps open while they're paused.";

#[derive(Clone, Copy, PartialEq, Eq, Hash, Debug)]
enum Page {
    Today,
    Blocklist,
    History,
    Settings,
}

pub struct App {
    engine: Shared,
    page: Page,
    installed: Vec<Listed>,
    minutes: u32,
    shield: Shield,
    intention: String,
    search: String,
    typed: String,
    journal: String,
    confirm_delete: bool,
    theme: Theme,
}

impl App {
    pub fn new(ctx: &egui::Context, engine: Shared) -> Self {
        theme::install(ctx);
        let (minutes, shield, theme) = {
            let e = engine.lock();
            (
                e.settings().sprint_minutes,
                e.settings().shield,
                e.settings().theme,
            )
        };
        theme::apply(ctx, theme);
        Self {
            engine,
            page: Page::Today,
            installed: catalog::installed(),
            minutes,
            shield,
            intention: String::new(),
            search: String::new(),
            typed: String::new(),
            journal: String::new(),
            confirm_delete: false,
            theme,
        }
    }
}

impl eframe::App for App {
    fn ui(&mut self, ui: &mut Ui, _frame: &mut eframe::Frame) {
        let shared = self.engine.clone();
        let mut e = shared.lock();
        let p = Palette::load(ui.visuals().dark_mode);

        // Closing the window mid-sprint would drop the shield, so it is
        // minimised instead. Ending the sprint is how to stop.
        let closing = ui.input(|i| i.viewport().close_requested());
        if closing && e.summary().is_some() {
            e.close_summary(&self.journal); // keep a note that was typed
        }
        if closing && e.live().is_some() {
            ui.send_viewport_cmd(egui::ViewportCommand::CancelClose);
            ui.send_viewport_cmd(egui::ViewportCommand::Minimized(true));
            std::thread::spawn(|| {
                let text = "Basalt is still running. To stop, open it and end the sprint.";
                Desktop::default().show("sprint", "Sprint running", text, false);
            });
        }
        if e.live().is_some() {
            ui.request_repaint_after(Duration::from_millis(250));
        }

        if !e.settings().terms_ok() {
            page(ui, &p, "terms", |ui| terms(ui, &p, &mut e));
            return;
        }
        egui::Panel::top("pages")
            .frame(
                egui::Frame::new()
                    .fill(p.bg)
                    .inner_margin(Margin::symmetric(16, 10)),
            )
            .show_separator_line(false)
            .show(ui, |ui| {
                ui.horizontal_wrapped(|ui| {
                    for (target, name) in [
                        (Page::Today, "Today"),
                        (Page::Blocklist, "Blocklist"),
                        (Page::History, "History"),
                        (Page::Settings, "Settings"),
                    ] {
                        if choice(ui, &p, self.page == target, name).clicked() {
                            self.page = target;
                            self.confirm_delete = false;
                        }
                    }
                });
            });
        page(ui, &p, self.page, |ui| {
            if let Some(problem) = e.problem().map(str::to_owned) {
                card(ui, &p, |ui| {
                    ui.colored_label(p.warn, problem);
                    if ui.button("Dismiss").clicked() {
                        e.dismiss_problem();
                    }
                });
            }
            match self.page {
                Page::Today => self.today(ui, &p, &mut e),
                Page::Blocklist => self.blocklist(ui, &p, &mut e),
                Page::History => history(ui, &p, &e),
                Page::Settings => self.settings(ui, &p, &mut e),
            }
        });
    }

    /// The Sealed sentence is there to be typed, so paste does nothing while
    /// it is asked for.
    fn raw_input_hook(&mut self, _ctx: &egui::Context, input: &mut egui::RawInput) {
        let asked = self
            .engine
            .lock()
            .end_view()
            .is_some_and(|v| v.flow == EndFlow::Sealed);
        if asked && self.page == Page::Today {
            input.events.retain(|e| !matches!(e, egui::Event::Paste(_)));
        }
    }

    fn persist_egui_memory(&self) -> bool {
        false
    }
}

impl App {
    fn today(&mut self, ui: &mut Ui, p: &Palette, e: &mut Engine) {
        if let Some(live) = e.live() {
            return self.running(ui, p, e, &live);
        }
        if let Some(session) = e.summary().cloned() {
            return self.finished(ui, p, e, &session);
        }
        ui.heading("What will you work on?");
        let label = ui.colored_label(p.muted, "One line, if it helps");
        ui.add(
            egui::TextEdit::singleline(&mut self.intention)
                .char_limit(80)
                .margin(Margin::symmetric(10, 8))
                .desired_width(f32::INFINITY),
        )
        .labelled_by(label.id);

        section(ui, p, "Length");
        ui.horizontal_wrapped(|ui| {
            for minutes in PRESETS {
                if choice(ui, p, self.minutes == minutes, &format!("{minutes} min")).clicked() {
                    self.minutes = minutes;
                }
            }
            let label = ui.colored_label(p.muted, "or");
            ui.add(
                egui::DragValue::new(&mut self.minutes)
                    .range(MIN_MINUTES..=MAX_MINUTES)
                    .suffix(" min"),
            )
            .labelled_by(label.id)
            .on_hover_text("5 to 240 minutes. Drag, or click and type.");
        });

        section(ui, p, "Shield");
        for shield in Shield::ALL {
            if shield_row(ui, p, self.shield == shield, shield).clicked() {
                self.shield = shield;
            }
        }
        if self.shield == Shield::Sealed {
            ui.colored_label(p.muted, end::sealed_cost(e.ended_early_recently()));
        }

        ui.add_space(4.0);
        if e.paused() && self.shield.closes_apps() {
            ui.colored_label(p.warn, HELD_BACK);
        }
        let blocked = e.settings().blocked_apps.len();
        if blocked == 0 {
            ui.horizontal_wrapped(|ui| {
                ui.colored_label(
                    p.warn,
                    "Your blocklist is empty, so nothing will be blocked.",
                );
                if ui.button("Choose apps").clicked() {
                    self.page = Page::Blocklist;
                }
            });
        } else if !e.open_now().is_empty() {
            let names = e.open_now().join(", ");
            ui.colored_label(
                p.warn,
                if self.shield.closes_apps() {
                    format!("Open now: {names}. Save your work: Basalt will warn you, then ask to close 10 s later.")
                } else {
                    format!("Open now: {names}. Soft tells you, and closes nothing.")
                },
            );
        } else {
            ui.colored_label(p.muted, format!("{} on the blocklist.", apps(blocked)));
        }
        if primary(ui, p, &format!("Start {} min", self.minutes), true).clicked() {
            e.start(self.minutes, self.shield, &self.intention);
            self.intention.clear();
            self.typed.clear();
        }
    }

    fn running(&mut self, ui: &mut Ui, p: &Palette, e: &mut Engine, live: &Live) {
        ui.vertical_centered(|ui| {
            let what = &live.sprint.intention;
            ui.heading(if what.is_empty() {
                "Sprint running"
            } else {
                what
            });
            ring(ui, p, live);
            ui.colored_label(
                p.muted,
                format!(
                    "{} shield · until {}",
                    live.sprint.shield.name(),
                    live.ends_at
                ),
            );
        });
        if e.paused() && live.sprint.shield.closes_apps() {
            ui.colored_label(p.warn, HELD_BACK);
        }
        for (name, left) in &live.warnings {
            card(ui, p, |ui| {
                ui.colored_label(
                    p.warn,
                    format!("{name} closes in {left} s. Save your work."),
                );
            });
        }
        ui.add_space(8.0);
        if let Some(view) = e.end_view() {
            card(ui, p, |ui| {
                ui.strong("End this sprint early?");
                ui.colored_label(
                    p.muted,
                    "It's recorded as ended early and costs some momentum.",
                );
                if view.flow == EndFlow::Sealed {
                    let label = ui.label("Type this sentence:");
                    ui.label(RichText::new(&view.sentence).size(17.0));
                    ui.add(
                        egui::TextEdit::singleline(&mut self.typed)
                            .margin(Margin::symmetric(10, 8))
                            .desired_width(f32::INFINITY),
                    )
                    .labelled_by(label.id);
                }
                let waiting = view.left > chrono::Duration::zero();
                // Always one line here, so the buttons don't move under a click.
                let sealed = view.flow == EndFlow::Sealed;
                let status = if waiting {
                    end::wait_text(view.left)
                } else if sealed && !end::phrase_matches(&self.typed, &view.sentence) {
                    if self.typed.is_empty() {
                        "Type the sentence to end it.".to_owned()
                    } else {
                        "That doesn't match the sentence yet.".to_owned()
                    }
                } else {
                    "You can end it now.".to_owned()
                };
                ui.colored_label(p.muted, status);
                ui.horizontal_wrapped(|ui| {
                    if primary(ui, p, "Keep going", true).clicked() {
                        e.close_end_panel();
                        self.typed.clear();
                    }
                    let ready = !waiting
                        && (view.flow != EndFlow::Sealed
                            || end::phrase_matches(&self.typed, &view.sentence));
                    if ui.add_enabled(ready, Button::new("End anyway")).clicked() {
                        e.end_anyway(&self.typed);
                        self.typed.clear();
                    }
                });
            });
        } else {
            ui.vertical_centered(|ui| {
                if ui.button(end::button_label(live.flow)).clicked() {
                    e.ask_to_end(mono_ms() as u64);
                }
                if live.flow == EndFlow::Cancel {
                    ui.colored_label(p.faint, "Free to cancel for the first two minutes.");
                }
            });
        }
        let lines: Vec<_> = e.activity().cloned().collect();
        if !lines.is_empty() {
            section(ui, p, "This sprint");
            for line in lines {
                ui.colored_label(p.muted, line);
            }
        }
    }

    fn finished(&mut self, ui: &mut Ui, p: &Palette, e: &mut Engine, session: &Session) {
        ui.heading(match (session.completed, session.interrupted) {
            (true, _) => "Sprint complete",
            (_, true) => "Sprint interrupted",
            _ => "Ended early",
        });
        ui.label(facts(session));
        if session.interrupted {
            ui.colored_label(
                p.muted,
                "Basalt wasn't running for most of it. Momentum is unchanged.",
            );
        }
        ui.label(format!("Momentum is now {:.0}.", e.settings().momentum));
        ui.add_space(8.0);
        let label = ui.label("What moved?");
        ui.add(
            egui::TextEdit::multiline(&mut self.journal)
                .char_limit(2000)
                .margin(Margin::symmetric(10, 8))
                .desired_rows(3)
                .desired_width(f32::INFINITY),
        )
        .labelled_by(label.id);
        if primary(
            ui,
            p,
            if self.journal.trim().is_empty() {
                "Done"
            } else {
                "Save note"
            },
            true,
        )
        .clicked()
        {
            e.close_summary(&self.journal);
            self.journal.clear();
        }
    }

    fn blocklist(&mut self, ui: &mut Ui, p: &Palette, e: &mut Engine) {
        ui.heading("Blocklist");
        let locked = e.settings().blocklist_locked();
        let blocked = e.settings().blocked_apps.clone();
        if locked {
            ui.colored_label(p.warn, "Locked until this Sealed sprint ends.");
        }
        if blocked.is_empty() {
            ui.colored_label(
                p.muted,
                "Nothing here yet. Choose the apps that pull you away.",
            );
        }
        for app in &blocked {
            let unsure = self
                .installed
                .iter()
                .any(|l| l.unsure && l.app.same_app(app));
            let detail = if unsure { UNSURE } else { "" };
            if row(ui, p, &app.name, detail, "Remove", !locked) {
                e.set_blocked(app, false);
            }
        }

        section(ui, p, "Installed apps");
        ui.colored_label(
            p.muted,
            "The desktop, files, terminals, shells and common developer tools are never blocked, \
             so they aren't listed. Websites aren't covered either.",
        );
        ui.horizontal(|ui| {
            let label = ui.label("Search");
            ui.add(
                egui::TextEdit::singleline(&mut self.search)
                    .margin(Margin::symmetric(10, 8))
                    .desired_width((ui.available_width() - 90.0).max(80.0)),
            )
            .labelled_by(label.id);
            if ui.button("Refresh").clicked() {
                self.installed = catalog::installed();
            }
        });
        let wanted = self.search.trim().to_lowercase();
        let mut shown = 0;
        let mut already = false;
        for Listed { app, unsure } in &self.installed {
            if !app.name.to_lowercase().contains(&wanted) {
                continue;
            }
            if blocked.iter().any(|b| b.same_app(app)) {
                already = true;
                continue;
            }
            shown += 1;
            let shared = catalog::shares_with(app, &self.installed);
            let detail = if *unsure {
                UNSURE.to_owned()
            } else if !shared.is_empty() {
                format!("Blocking this also blocks {}.", shared.join(", "))
            } else {
                String::new()
            };
            if row(ui, p, &app.name, &detail, "Block", !locked) {
                e.set_blocked(app, true);
            }
        }
        if shown == 0 {
            let line = if already {
                "Already on your blocklist."
            } else {
                "No apps to show."
            };
            ui.colored_label(p.muted, line);
        }
    }

    fn settings(&mut self, ui: &mut Ui, p: &Palette, e: &mut Engine) {
        ui.heading("Settings");
        section(ui, p, "Appearance");
        ui.horizontal_wrapped(|ui| {
            for (theme, name) in [
                (Theme::System, "System"),
                (Theme::Light, "Light"),
                (Theme::Dark, "Dark"),
            ] {
                if choice(ui, p, self.theme == theme, name).clicked() {
                    self.theme = theme;
                    theme::apply(ui.ctx(), theme);
                    e.set_theme(theme);
                }
            }
        });

        section(ui, p, "Your data");
        ui.label("Everything stays on this computer. This version makes no internet connections.");
        ui.colored_label(p.muted, format!("Kept in {}", e.data_dir()));
        let running = e.live().is_some();
        if self.confirm_delete && !running {
            ui.colored_label(
                p.warn,
                "Delete your blocklist, history, notes and momentum? This can't be undone.",
            );
            ui.horizontal_wrapped(|ui| {
                if primary(ui, p, "Keep my data", true).clicked() {
                    self.confirm_delete = false;
                }
                if ui.button("Delete everything").clicked() {
                    e.delete_everything();
                    let d = e.settings();
                    (self.minutes, self.shield, self.theme) = (d.sprint_minutes, d.shield, d.theme);
                    theme::apply(ui.ctx(), self.theme);
                    self.intention.clear();
                    self.journal.clear();
                    self.confirm_delete = false;
                    self.page = Page::Today;
                }
            });
        } else if ui
            .add_enabled(!running, Button::new("Delete everything…"))
            .clicked()
        {
            self.confirm_delete = true;
        }
        if running {
            ui.colored_label(p.muted, "Not available during a sprint.");
        }

        section(ui, p, "About");
        ui.label(format!(
            "Basalt for Linux, preview {}",
            env!("CARGO_PKG_VERSION")
        ));
        ui.colored_label(
            p.muted,
            "This preview has no licensing, websites, schedules, breaks, sleep window, tray icon \
             or automatic updates. Help: basaltbrand@gmail.com",
        );
    }
}

fn terms(ui: &mut Ui, p: &Palette, e: &mut Engine) {
    ui.heading("Before you start");
    ui.label(
        "During a Firm or Sealed sprint, Basalt asks the apps on your blocklist to close. \
         Any unsaved work in them can be lost.",
    );
    ui.label(
        "You get a warning 10 seconds before. If Basalt can tell that the warning wasn't shown, it \
         leaves the app open. It never closes your desktop, system processes, shells, terminals or common \
         developer tools.",
    );
    ui.label("This is an early preview for Linux, provided as is.");
    ui.add_space(8.0);
    if primary(ui, p, "I understand", true).clicked() {
        e.accept_terms();
    }
}

fn history(ui: &mut Ui, p: &Palette, e: &Engine) {
    ui.heading("History");
    let s = e.settings();
    if s.sessions.is_empty() {
        ui.colored_label(
            p.muted,
            "Finished sprints show up here. Start one on Today.",
        );
        return;
    }
    let done = s.sessions.iter().filter(|s| s.completed).count();
    let minutes: f64 = s.sessions.iter().map(Session::minutes).sum();
    ui.label(format!(
        "Momentum {:.0} · {done} completed · {} focused",
        s.momentum,
        length(minutes)
    ));
    ui.colored_label(
        p.muted,
        "Finishing a sprint adds momentum. Ending early takes a share of it. Time away costs nothing.",
    );
    for session in s.sessions.iter().rev().take(200) {
        card(ui, p, |ui| {
            let day = session
                .started
                .with_timezone(&Local)
                .format("%a %-d %b, %H:%M");
            ui.horizontal_wrapped(|ui| {
                ui.strong(session.outcome());
                ui.colored_label(p.muted, day.to_string());
            });
            ui.label(facts(session));
            for text in [&session.intention, &session.journal] {
                if !text.is_empty() {
                    ui.colored_label(p.muted, text);
                }
            }
        });
    }
}

fn facts(s: &Session) -> String {
    let mut line = format!(
        "{} of {} min · {} shield",
        s.minutes().floor(),
        s.planned_minutes,
        s.shield.name()
    );
    if s.apps_closed > 0 {
        line += &format!(" · {} closed", s.apps_closed);
    }
    if s.notices > 0 {
        line += &format!(
            " · {} {}",
            s.notices,
            if s.notices == 1 { "notice" } else { "notices" }
        );
    }
    line
}

fn length(minutes: f64) -> String {
    let m = minutes.floor() as u64;
    if m < 60 {
        format!("{m} min")
    } else {
        format!("{} h {} min", m / 60, m % 60)
    }
}

fn apps(count: usize) -> String {
    if count == 1 {
        "1 app".to_owned()
    } else {
        format!("{count} apps")
    }
}

// ---- pieces ----

fn page(ui: &mut Ui, p: &Palette, id: impl egui::AsIdSalt, add: impl FnOnce(&mut Ui)) {
    egui::CentralPanel::default()
        .frame(egui::Frame::new().fill(p.bg))
        .show(ui, |ui| {
            // Named, so that each page keeps its own place.
            ScrollArea::vertical()
                .id_salt(id)
                .auto_shrink(false)
                .show(ui, |ui| {
                    let mut column = ui.available_rect_before_wrap().shrink2(vec2(16.0, 16.0));
                    let side = ((column.width() - WIDTH) / 2.0).max(0.0);
                    column.min.x += side;
                    column.max.x -= side;
                    ui.scope_builder(egui::UiBuilder::new().max_rect(column), |ui| {
                        ui.set_width(ui.available_width());
                        add(ui);
                        ui.add_space(16.0);
                        follow_focus(ui);
                    });
                });
            focus_ring(ui, p);
        });
}

/// Keeps the control that Tab just reached in view.
fn follow_focus(ui: &Ui) {
    let now = ui.memory(|m| m.focused());
    let key = egui::Id::unique("last focus");
    let last = ui.data(|d| d.get_temp::<Option<egui::Id>>(key).flatten());
    if now != last {
        ui.data_mut(|d| d.insert_temp(key, now));
        if let Some(r) = now.and_then(|id| ui.ctx().read_response(id)) {
            ui.scroll_to_rect(r.rect.expand(12.0), None);
        }
    }
}

/// egui marks focus with the hover look, which is too faint to find.
fn focus_ring(ui: &Ui, p: &Palette) {
    let focused = ui
        .memory(|m| m.focused())
        .and_then(|id| ui.ctx().read_response(id));
    if let Some(r) = focused {
        let ring = Stroke::new(2.0, p.primary);
        ui.painter()
            .rect_stroke(r.rect.expand(3.0), 10, ring, egui::StrokeKind::Middle);
    }
}

const UNSURE: &str = "Basalt may not recognise this one. If it's open and Today doesn't list it as \
                      open, blocking it won't work.";

/// An app's name, a line about it, and its button, which always stays in view.
fn row(ui: &mut Ui, p: &Palette, name: &str, detail: &str, action: &str, enabled: bool) -> bool {
    ui.horizontal(|ui| {
        let width = (ui.available_width() - 90.0).max(80.0);
        ui.vertical(|ui| {
            ui.set_width(width);
            ui.label(name);
            if !detail.is_empty() {
                ui.label(RichText::new(detail).small().color(p.faint));
            }
        });
        ui.with_layout(Layout::right_to_left(Align::Center), |ui| {
            let button = ui.add_enabled(enabled, Button::new(action));
            named(button, &format!("{action} {name}")).clicked()
        })
        .inner
    })
    .inner
}

fn card(ui: &mut Ui, p: &Palette, add: impl FnOnce(&mut Ui)) {
    egui::Frame::new()
        .fill(p.card)
        .stroke(Stroke::new(1.0, p.border))
        .corner_radius(CornerRadius::same(10))
        .inner_margin(Margin::same(14))
        .show(ui, |ui| {
            ui.set_width(ui.available_width());
            add(ui);
        });
}

fn section(ui: &mut Ui, p: &Palette, title: &str) {
    ui.add_space(10.0);
    ui.label(RichText::new(title).size(17.0).color(p.text));
}

fn choice(ui: &mut Ui, p: &Palette, selected: bool, text: &str) -> egui::Response {
    let button = Button::selectable(selected, text).stroke(Stroke::new(
        if selected { 2.0 } else { 1.0 },
        if selected { p.primary } else { p.border },
    ));

    ui.add(button)
}

fn shield_row(ui: &mut Ui, p: &Palette, selected: bool, shield: Shield) -> egui::Response {
    let mut job = egui::text::LayoutJob::default();
    let line = |size, color| egui::TextFormat {
        font_id: FontId::proportional(size),
        color,
        ..Default::default()
    };
    job.append(shield.name(), 0.0, line(16.0, p.text));
    job.append(
        &format!("\n{} {}", shield.promise(), shield.best_for()),
        0.0,
        line(13.5, p.muted),
    );
    let button = Button::selectable(selected, job)
        .wrap()
        .fill(if selected { p.selected } else { p.card })
        .stroke(Stroke::new(
            if selected { 2.0 } else { 1.0 },
            if selected { p.primary } else { p.border },
        ))
        .min_size(vec2(ui.available_width(), 0.0));

    ui.add(button)
}

fn primary(ui: &mut Ui, p: &Palette, text: &str, enabled: bool) -> egui::Response {
    ui.scope(|ui| {
        let w = &mut ui.visuals_mut().widgets;
        for (state, fill) in [
            (&mut w.inactive, p.primary),
            (&mut w.hovered, p.primary_hover),
            (&mut w.active, p.primary_hover),
        ] {
            state.weak_bg_fill = fill;
            state.bg_stroke = Stroke::NONE;
            state.fg_stroke = Stroke::new(1.0, p.primary_ink);
        }
        ui.add_enabled(
            enabled,
            Button::new((Atom::grow(), text, Atom::grow())).min_size(vec2(120.0, 38.0)),
        )
    })
    .inner
}

/// Rows of identical buttons need their app's name to make sense when read out.
fn named(r: egui::Response, name: &str) -> egui::Response {
    let enabled = r.enabled();
    r.widget_info(|| egui::WidgetInfo::labeled(egui::Role::Button, enabled, name));
    r
}

fn ring(ui: &mut Ui, p: &Palette, live: &Live) {
    let size = ui.available_width().min(240.0);
    let (rect, response) = ui.allocate_exact_size(vec2(size, size), Sense::hover());
    let radius = size / 2.0 - 10.0;
    let painter = ui.painter();
    painter.circle_stroke(rect.center(), radius, Stroke::new(8.0, p.track));
    let steps = (live.fraction * 180.0).ceil() as usize;
    if steps > 0 {
        let points = (0..=steps)
            .map(|i| {
                let turn = live.fraction * i as f32 / steps as f32;
                let angle = (turn - 0.25) * std::f32::consts::TAU;
                rect.center() + radius * vec2(angle.cos(), angle.sin())
            })
            .collect();
        painter.add(egui::Shape::line(points, Stroke::new(8.0, p.primary)));
    }
    let left = (live.remaining.num_milliseconds() + 999) / 1000;
    let time = if left >= 3600 {
        format!("{}:{:02}:{:02}", left / 3600, left / 60 % 60, left % 60)
    } else {
        format!("{:02}:{:02}", left / 60, left % 60)
    };
    let draw = |offset: f32, text: &str, size: f32, color: Color32| {
        painter.text(
            rect.center() + vec2(0.0, offset),
            egui::Align2::CENTER_CENTER,
            text,
            FontId::proportional(size),
            color,
        );
    };
    draw(-6.0, &time, 46.0, p.text);
    draw(30.0, "left", 14.0, p.muted);
    response
        .widget_info(|| egui::WidgetInfo::labeled(egui::Role::Label, true, format!("{time} left")));
}
