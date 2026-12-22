//! Today (`DesktopApp/Views/TodayView.xaml`, `SetupPanel.xaml`).

use basalt_core::end::{self, EndFlow};
use basalt_core::settings::{MAX_MINUTES, MIN_MINUTES, PRESETS, Session};
use basalt_core::shield::Shield;
use basalt_core::{progress, text};
use chrono::{Duration, Local};
use egui::{Align, Layout, Margin, Rect, Sense, Stroke, Ui, UiBuilder, Vec2, pos2, vec2};

use super::{App, Page, plans};
use crate::engine::{BreakView, Engine, Live, mono_ms};
use crate::kit::{self, T, glyph};
use crate::theme::{Palette, icon, regular, semibold};

const PAUSED: &str = "Notifications are paused, so Basalt can't warn you before closing an app. \
                      It leaves blocked apps open while they're paused.";

#[derive(Default)]
pub struct State {
    pub setup: bool,
    pub custom: bool,
    custom_text: String,
    custom_known: bool,
    shield_open: bool,
    intention: String,
    intention_open: bool,
    grab: bool,
    details: bool,
    pub progress: bool,
    show_progress: bool,
    typed: String,
    pub note: String,
}

impl State {
    pub fn started(&mut self) {
        self.intention.clear();
        self.intention_open = false;
        self.shield_open = false;
        self.details = false;
        self.progress = false;
        self.setup = false;
        self.grab = false;
        self.typed.clear();
    }

    pub fn note_typed(&self) -> bool {
        !self.note.trim().is_empty()
    }

    fn minutes(&self) -> Option<u32> {
        let n = self.custom_text.trim().parse().ok()?;
        (MIN_MINUTES..=MAX_MINUTES).contains(&n).then_some(n)
    }

    fn invalid(&self) -> bool {
        self.custom && self.custom_known && self.minutes().is_none()
    }

    /// Closing with a length that can't be used goes back to the last good one.
    pub fn close_setup(&mut self) {
        self.custom_known = false;
        self.setup = false;
    }
}

pub fn clock_text(left: Duration) -> String {
    let s = left.num_seconds().max(0);
    if s >= 3600 {
        format!("{}:{:02}:{:02}", s / 3600, s / 60 % 60, s % 60)
    } else {
        format!("{:02}:{:02}", s / 60, s % 60)
    }
}

/// Centres a column at most this wide.
fn column<R>(ui: &mut Ui, max: f32, add: impl FnOnce(&mut Ui) -> R) -> R {
    let mut rect = ui.available_rect_before_wrap();
    let side = ((rect.width() - max) / 2.0).max(0.0);
    rect.min.x += side;
    rect.max.x -= side;
    let layout = Layout::top_down(Align::Center);
    ui.scope_builder(UiBuilder::new().max_rect(rect).layout(layout), add)
        .inner
}

impl App {
    pub fn start_or_end(&mut self, e: &mut Engine) {
        if e.live().is_some() {
            if e.end_view().is_none() {
                e.ask_to_end(mono_ms() as u64);
            }
        } else if e.on_break().is_none() && e.summary().is_none() && !e.asking() {
            self.begin(e);
        }
    }

    fn begin(&mut self, e: &mut Engine) {
        if self.today.invalid() {
            return;
        }
        e.start(&self.today.intention);
        if e.live().is_some() {
            self.today.started();
        }
    }

    pub fn progress_toggle(&mut self, ui: &mut Ui, e: &Engine) {
        let today = Local::now().date_naive();
        let s = e.settings();
        let label = if s.goal_set() {
            s.goal_text(today)
        } else {
            "Momentum".into()
        };
        let open = self.today.progress;
        let toggle = kit::disclosure(&label, open)
            .bare()
            .name("Show today's progress");
        if toggle.show(ui).clicked() {
            self.today.progress = !open;
            self.today.show_progress = !open;
        }
        if s.goal_set() {
            let (rect, _) = ui.allocate_exact_size(Vec2::splat(22.0), Sense::hover());
            let p = Palette::of(ui);
            ui.painter()
                .circle_stroke(rect.center(), 10.0, Stroke::new(1.6, p.track));
            let part = s.goal_fraction(today);
            kit::arc(
                ui.painter(),
                rect.center(),
                10.0,
                part,
                1.6,
                p.primary,
                p.primary,
            );
        }
    }

    pub fn today_page(&mut self, ui: &mut Ui, e: &mut Engine, height: f32) {
        let compact = height < 560.0;
        column(ui, 630.0, |ui| {
            self.notices(ui, e);
            let live = e.live();
            let rest = e.on_break();
            let summary = e.summary().cloned();
            column(ui, 530.0, |ui| {
                ui.add_space(match (compact, live.is_some()) {
                    (true, _) => 0.0,
                    (_, true) => 42.0,
                    _ => 12.0,
                });
                if live.is_none() && rest.is_none() && summary.is_some() {
                    if !compact {
                        ui.add_space(16.0);
                        let (r, _) = ui.allocate_exact_size(Vec2::splat(96.0), Sense::hover());
                        kit::brand(ui.painter(), r, true);
                    }
                } else {
                    self.ring(ui, e, height, live.as_ref(), rest.as_ref());
                }
                let status = e.status();
                if !status.is_empty() {
                    ui.add_space(8.0);
                    kit::text(ui, T::Body, status);
                    ui.add_space(4.0);
                }
                ui.add_space(if compact { 8.0 } else { 20.0 });
                if let Some(live) = &live {
                    self.running(ui, e, live);
                } else if e.asking() {
                    self.open_apps(ui, e);
                } else if let Some(s) = &summary {
                    self.finished(ui, e, s, compact);
                } else if let Some(b) = &rest {
                    break_running(ui, e, b);
                } else {
                    self.ready(ui, e, compact);
                }
            });
            if live.is_none() && (summary.is_some() || e.offer().is_some()) && !e.asking() {
                self.break_card(ui, e, rest.as_ref(), summary.is_some(), compact);
            }
            if live.is_none() && rest.is_none() && summary.is_none() && !e.asking() {
                self.up_next(ui, e);
            }
            if self.today.progress {
                self.momentum_card(ui, e, live.is_some(), summary.is_some());
            }
        });
    }

    fn notices(&mut self, ui: &mut Ui, e: &mut Engine) {
        if let Some((title, body)) = e.problem().cloned() {
            left(ui, |ui| {
                kit::tinted().show(ui, |ui| {
                    kit::text(ui, T::H2, title);
                    ui.add_space(8.0);
                    kit::text(ui, T::Body, body);
                    ui.add_space(12.0);
                    ui.horizontal(|ui| {
                        ui.add_space(-12.0);
                        if kit::quiet("OK").show(ui).clicked() {
                            e.dismiss_problem();
                        }
                        if kit::quiet("Open the data folder").show(ui).clicked() {
                            super::open_outside(&e.data_dir());
                        }
                    });
                });
            });
            ui.add_space(24.0);
        }
        if let Some(card) = e.card().cloned() {
            left(ui, |ui| {
                kit::tinted().show(ui, |ui| {
                    kit::text(ui, T::H2, &card.title);
                    ui.add_space(8.0);
                    kit::text(ui, T::Body, &card.text);
                    ui.add_space(12.0);
                    ui.horizontal(|ui| {
                        if kit::button("Start now").show(ui).clicked() {
                            e.card_start();
                            self.today.started();
                        }
                        ui.add_space(12.0);
                        if kit::quiet("Skip today").show(ui).clicked() {
                            e.card_skip();
                        }
                    });
                });
            });
            ui.add_space(24.0);
        }
    }

    fn ring(
        &mut self,
        ui: &mut Ui,
        e: &Engine,
        height: f32,
        live: Option<&Live>,
        rest: Option<&BreakView>,
    ) {
        let p = Palette::of(ui);
        let size = if live.is_some() {
            (height - 268.0).clamp(154.0, 320.0)
        } else {
            (height - 358.0).clamp(154.0, 278.0)
        };
        let (rect, r) = ui.allocate_exact_size(Vec2::splat(size), Sense::hover());
        let (c, scale) = (rect.center(), size / 222.0);
        let paint = ui.painter();
        let (radius, width) = (105.0 * scale, 12.0 * scale);
        if live.is_some() {
            kit::glow(paint, c, size * 0.71, p.glow);
        }
        paint.circle_stroke(c, radius, Stroke::new(width, p.track));
        let s = e.settings();
        let (time, ends, hint, cycle) = if let Some(l) = live {
            kit::arc(paint, c, radius, l.left, width, p.ring_start, p.ring_end);
            let cycle = l.sprint.cycle.label();
            (
                clock_text(l.remaining),
                format!("until {}", l.until),
                "",
                cycle,
            )
        } else if let Some(b) = rest {
            kit::arc(paint, c, radius, b.left, width, p.muted, p.muted);
            (
                clock_text(b.remaining),
                format!("until {}", b.until),
                "",
                b.cycle.label(),
            )
        } else {
            let end = Local::now() + Duration::minutes(s.sprint_minutes as i64);
            let ends = format!("ends {}", text::time(end));
            (
                format!("{:02}:00", s.sprint_minutes),
                ends,
                "if you start now",
                String::new(),
            )
        };
        let ink = if rest.is_some() { p.muted } else { p.text };
        let mut font = semibold(64.0 * scale);
        let wide = paint
            .layout_no_wrap(time.clone(), font.clone(), ink)
            .size()
            .x;
        font.size *= (176.0 * scale / wide).min(1.0);
        let mut lines = vec![(time.clone(), font, ink, 64.0, 0.0)];
        lines.push((ends.clone(), regular(14.0 * scale), p.text, 19.0, 6.0));
        if !hint.is_empty() {
            lines.push((hint.into(), regular(14.0 * scale), p.muted, 19.0, 0.0));
        }
        if !cycle.is_empty() {
            lines.push((cycle, regular(12.0 * scale), p.muted, 17.0, 2.0));
        }
        let tall: f32 = lines.iter().map(|l| (l.3 + l.4) * scale).sum();
        let mut y = c.y - tall / 2.0;
        for (line, font, color, height, above) in lines {
            y += (above + height / 2.0) * scale;
            paint.text(pos2(c.x, y), egui::Align2::CENTER_CENTER, line, font, color);
            y += height / 2.0 * scale;
        }
        r.widget_info(|| {
            egui::WidgetInfo::labeled(egui::Role::Label, true, format!("{time}, {ends}"))
        });
    }

    fn ready(&mut self, ui: &mut Ui, e: &mut Engine, compact: bool) {
        let p = Palette::of(ui);
        let minutes = e.settings().sprint_minutes;
        if !PRESETS.contains(&minutes) {
            self.today.custom = true;
        }
        let mut lengths = kit::segments("Sprint length");
        for n in [15, 25, 45, 60] {
            let chosen = !self.today.custom && minutes == n;
            lengths = lengths.item(&format!("{n} min"), &format!("{n} minutes"), chosen);
        }
        let name = if self.today.setup {
            "Close sprint setup"
        } else {
            "Set up this sprint"
        };
        match lengths.item("Custom", name, false).show(ui) {
            Some(4) => self.today.setup = !self.today.setup,
            Some(i) => {
                self.today.custom = false;
                e.change(|s| s.sprint_minutes = [15, 25, 45, 60][i]);
            }
            None => {}
        }
        let s = e.settings();
        if self.today.setup || s.cycle_sprints > 1 || self.today.custom || minutes == 90 {
            ui.add_space(6.0);
            kit::text(ui, T::Caption, text::sprint_plan(minutes, s.cycle_sprints));
        }
        ui.add_space(12.0);
        let shield = s.shield;
        let list = s.active().clone();
        kit::centered_row(ui, "blocklist", |ui| {
            let shown: Vec<_> = list.apps.iter().filter(|a| !a.off).take(3).collect();
            let label = format!(
                "{} blocklist, {}",
                list.name,
                text::count(list.apps.len(), "app", "apps")
            );
            let start = ui.cursor().min;
            let wide = 25.0 * shown.len() as f32 - if shown.is_empty() { 0.0 } else { 3.0 };
            let lead = if shown.is_empty() {
                0.0
            } else {
                wide - 3.0 * (shown.len() - 1) as f32
            };
            let pick = kit::quiet(&label).max(210.0).tip("Choose a blocklist");
            // The icons sit inside the button, before its words.
            ui.add_space(lead);
            if pick.show(ui).clicked() {
                self.today.setup = true;
            }
            for (i, app) in shown.iter().enumerate().rev() {
                let at = start + vec2(12.0 + 19.0 * i as f32 - 10.0, 9.0);
                let rect = Rect::from_min_size(at, Vec2::splat(22.0));
                kit::app_icon_at(ui, app, rect, true);
            }
            ui.add_space(4.0);
            let (rule, _) = ui.allocate_exact_size(vec2(1.0, 16.0), Sense::hover());
            ui.painter().rect_filled(rule, 0, p.border);
            ui.add_space(4.0);
            let label = format!("{} shield", shield.name());
            let open = self.today.shield_open;
            let toggle = kit::disclosure(&label, open).bare().shield(shield);
            if toggle
                .name(format!("Shield level: {}", shield.name()))
                .show(ui)
                .clicked()
            {
                self.today.shield_open = !open;
            }
        });
        if self.today.shield_open {
            ui.add_space(12.0);
            let mut pick = kit::segments("Shield level").each(96.0);
            for (s, n) in Shield::ALL.into_iter().zip(["I", "II", "III"]) {
                pick = pick.shield(s, &format!("Shield {n} {}", s.name()), s == shield);
            }
            if let Some(i) = pick.show(ui) {
                e.change(|s| s.shield = Shield::ALL[i]);
                self.today.shield_open = false;
            }
        }
        if shield == Shield::Sealed {
            ui.add_space(10.0);
            kit::text(ui, T::Caption, end::sealed_cost(e.ended_early_recently()));
            if !super::settings::autostart_on() {
                ui.add_space(10.0);
                let note = "If Basalt closes, a Sealed sprint picks up again when it reopens. \
                            After a reboot that only happens by itself if Basalt starts when you \
                            sign in (Settings → Preferences).";
                kit::colored(ui, T::Caption, p.warn, note);
            }
        }
        if e.paused() && shield.closes_apps() {
            ui.add_space(10.0);
            kit::colored(ui, T::Caption, p.warn, PAUSED);
        }
        ui.add_space(12.0);
        let height = if compact { 40.0 } else { 50.0 };
        let start = kit::primary("Start sprint")
            .icon(glyph::PLAY, 18.0)
            .size(332.0_f32.min(ui.available_width()), height)
            .enabled(!self.today.invalid());
        if start.show(ui).clicked() {
            self.begin(e);
        }
        ui.add_space(8.0);
        kit::text(
            ui,
            T::Body13,
            format!("{} {}", shield.promise(), shield.best_for()),
        );
        ui.add_space(6.0);
        let typed = !self.today.intention.trim().is_empty();
        let label = if typed {
            "Your intention"
        } else {
            "Add an intention"
        };
        let open = self.today.intention_open;
        if kit::disclosure(label, open)
            .bare()
            .name("Add an intention")
            .show(ui)
            .clicked()
        {
            self.today.intention_open = !open;
            self.today.grab = !open;
        }
        if self.today.intention_open {
            let grab = std::mem::take(&mut self.today.grab);
            let r = kit::field(&mut self.today.intention, "What are you working on?")
                .hint("What is this sprint for?")
                .width(400.0)
                .max(80)
                .grab(grab)
                .show(ui);
            if r.lost_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter)) {
                self.begin(e);
            }
        }
    }

    fn up_next(&mut self, ui: &mut Ui, e: &Engine) {
        ui.add_space(16.0);
        let p = Palette::of(ui);
        let next = e.up_next();
        let clicked = kit::centered_row(ui, "up next", |ui| {
            let at = ui.cursor().min;
            let line = ui.horizontal(|ui| {
                ui.set_height(40.0);
                ui.add_space(12.0);
                ui.label(
                    egui::RichText::new(glyph::PLANS)
                        .font(icon(16.0))
                        .color(p.muted),
                );
                ui.add_space(10.0);
                kit::text(ui, T::Body, "Up next");
                ui.add_space(12.0);
                let (when, what) = next.unwrap_or_else(|| {
                    let hint = "Schedules start a sprint by themselves at a set time.";
                    ("Nothing scheduled".into(), hint.into())
                });
                kit::text(ui, T::Ink, when);
                ui.add_space(10.0);
                kit::text(ui, T::Body, what);
                ui.add_space(12.0);
            });
            let rect = Rect::from_min_max(at, line.response.rect.max);
            let r = ui.interact(rect, ui.scope_id().with("up next"), Sense::click());
            let name = "Edit schedules, on the Plans page";
            r.widget_info(|| egui::WidgetInfo::labeled(egui::Role::Button, true, name));
            if r.hovered() {
                ui.painter().rect_filled(rect, 8, p.control);
            }
            r.clicked()
        });
        if clicked {
            self.plans.tab = plans::Tab::Schedules;
            self.go(Page::Plans);
        }
    }

    fn open_apps(&mut self, ui: &mut Ui, e: &mut Engine) {
        let names = e.open_now().to_vec();
        let title = match names.len() {
            1 => "One blocked app is open".to_owned(),
            n => format!("{n} blocked apps are open"),
        };
        kit::text(ui, T::H2, title);
        ui.add_space(8.0);
        let line = if e.settings().shield.closes_apps() {
            "They will be asked to close when the sprint starts, with 10 seconds to save."
        } else {
            "At Soft they stay open — Basalt will just note them."
        };
        kit::text(ui, T::Body, line);
        ui.add_space(12.0);
        kit::text(ui, T::Ink, names.join(", "));
        ui.add_space(16.0);
        let answer = kit::centered_row(ui, "open apps", |ui| {
            let close = kit::primary("Close them now").show(ui).clicked();
            ui.add_space(12.0);
            let yes = kit::button("Start anyway").show(ui).clicked() || close;
            ui.add_space(12.0);
            let no = kit::quiet("Not now")
                .name("Not now, go back without starting")
                .show(ui);
            let esc = ui.input(|i| i.key_pressed(egui::Key::Escape));
            if yes {
                Some(true)
            } else {
                (no.clicked() || esc).then_some(false)
            }
        });
        if let Some(yes) = answer {
            e.answer(yes);
            if yes {
                self.today.started();
            }
        }
    }

    fn running(&mut self, ui: &mut Ui, e: &mut Engine, live: &Live) {
        let p = Palette::of(ui);
        ui.add_space(4.0);
        let plan = &live.sprint.intention;
        if plan.is_empty() {
            kit::styled(ui, "Focus sprint", semibold(24.0), 30.0, p.text);
        } else {
            let line = egui::RichText::new(plan).font(regular(22.0)).color(p.text);
            ui.add(egui::Label::new(line).truncate())
                .on_hover_text(plan);
        }
        ui.add_space(20.0);
        if e.paused() && live.sprint.shield.closes_apps() {
            kit::colored(ui, T::Caption, p.warn, PAUSED);
            ui.add_space(10.0);
        }
        if e.end_view().is_some() {
            return left(ui, |ui| self.end_panel(ui, e, live));
        }
        let label = end::button_label(live.flow);
        if kit::button(label).show(ui).clicked() {
            self.today.typed.clear();
            self.today.grab = true;
            e.ask_to_end(mono_ms() as u64);
        }
        ui.add_space(6.0);
        let open = self.today.details;
        if kit::disclosure("Details", open)
            .bare()
            .name("Sprint details")
            .show(ui)
            .clicked()
        {
            self.today.details = !open;
        }
        if open {
            ui.add_space(16.0);
            left(ui, |ui| {
                let list = e.settings().active();
                let apps = text::count(list.apps.len(), "app", "apps");
                let shield = live.sprint.shield;
                ui.horizontal(|ui| {
                    kit::shield_icon(ui, shield, 14.0);
                    ui.add_space(8.0);
                    kit::text(
                        ui,
                        T::Body,
                        format!("{}: {}", shield.name(), shield.promise()),
                    );
                });
                let started = live.sprint.started.with_timezone(&Local);
                let caught = live.sprint.apps_closed + live.sprint.notices;
                for line in [
                    format!("{} blocklist, {apps}", list.name),
                    format!("Started {}", text::time(started)),
                    text::blocked_so_far(caught),
                ] {
                    ui.add_space(6.0);
                    kit::text(ui, T::Body, line);
                }
            });
        }
        for (name, left) in &live.warnings {
            ui.add_space(12.0);
            kit::colored(
                ui,
                T::Body,
                p.warn,
                format!("{name} closes in {left} s. Save your work."),
            );
        }
    }

    fn end_panel(&mut self, ui: &mut Ui, e: &mut Engine, _live: &Live) {
        let Some(view) = e.end_view() else { return };
        let top = ui.cursor().min;
        let sealed = view.flow == EndFlow::Sealed;
        kit::row_card(ui, Margin::same(16), |ui| {
            let title = if sealed {
                "This sprint is sealed"
            } else {
                "End this sprint early?"
            };
            kit::text(ui, T::CardTitle, title);
            ui.add_space(8.0);
            let mut line = format!(
                "{} left. Ending now counts as ended early: momentum {:.0} → {:.0}.",
                text::count(view.minutes_left as usize, "minute", "minutes"),
                view.momentum.0,
                view.momentum.1,
            );
            if sealed {
                line += " If you really need to stop, wait for the countdown, then type the \
                         sentence below.";
            }
            kit::text(ui, T::Body, line);
            if sealed {
                ui.add_space(12.0);
                kit::text(ui, T::Ink, &view.sentence);
                ui.add_space(8.0);
                kit::field(
                    &mut self.today.typed,
                    "Type the sentence shown above to confirm",
                )
                .show(ui);
            }
            ui.add_space(8.0);
            let waiting = view.left > Duration::zero();
            let matches = !sealed || end::phrase_matches(&self.today.typed, &view.sentence);
            // Always one line, so the buttons don't move under a click.
            let status = match (waiting, matches) {
                (true, _) => end::wait_text(view.left),
                (_, false) => "Type the sentence to confirm.".into(),
                _ => " ".into(),
            };
            kit::text(ui, T::Caption, status);
            ui.add_space(12.0);
            ui.horizontal(|ui| {
                if kit::primary("Keep going").show(ui).clicked() {
                    e.close_end_panel();
                }
                ui.add_space(12.0);
                let end = kit::quiet("End anyway")
                    .enabled(!waiting && matches)
                    .show(ui);
                if end.clicked() {
                    e.end_anyway(&self.today.typed);
                    self.today.typed.clear();
                }
            });
        });
        if std::mem::take(&mut self.today.grab) {
            ui.scroll_to_rect(
                Rect::from_min_max(top, ui.min_rect().max).expand(12.0),
                None,
            );
        }
    }

    fn finished(&mut self, ui: &mut Ui, e: &mut Engine, s: &Session, compact: bool) {
        let p = Palette::of(ui);
        let minutes = s.minutes().round() as usize;
        kit::text(
            ui,
            T::Result,
            text::count(minutes, "minute focused", "minutes focused"),
        );
        let now = e.settings().momentum;
        let change = momentum_change(e, s);
        if !s.completed {
            ui.add_space(2.0);
            let line = if change < 0 {
                format!("Ended early, momentum −{}. It'll recover.", -change)
            } else {
                "Ended early. It'll recover.".into()
            };
            kit::text(ui, T::Body, line);
        }
        ui.add_space(6.0);
        let at = |t: chrono::DateTime<chrono::Utc>| text::time(t.with_timezone(&Local));
        kit::centered_row(ui, "facts", |ui| {
            let line = format!("{}, {} to {}.", s.shield.name(), at(s.started), at(s.ended));
            kit::text(ui, T::Ink, line);
            ui.add_space(4.0);
            kit::text(ui, T::Body, text::distractions(s.apps_closed, s.notices));
        });
        let stopped = e.stopped();
        if !stopped.is_empty() {
            ui.add_space(8.0);
            kit::styled(ui, e.stopped_title(), semibold(12.0), 17.0, p.muted);
            ui.add_space(2.0);
            kit::text(ui, T::Body, stopped.join("\n"));
        }
        ui.add_space(if compact { 8.0 } else { 24.0 });
        let (today, _) = e.settings().focus_on(Local::now().date_naive());
        let sign = if change > 0 {
            format!("+{change}")
        } else {
            change.to_string()
        };
        let stats = [
            (sign, "Momentum"),
            ((s.apps_closed + s.notices).to_string(), "Distractions"),
            (today.to_string(), "Sprints today"),
        ];
        let (rect, _) = ui.allocate_exact_size(vec2(ui.available_width(), 41.0), Sense::hover());
        let third = rect.width() / 3.0;
        for (i, (number, label)) in stats.into_iter().enumerate() {
            let x = rect.left() + third * (i as f32 + 0.5);
            let center = egui::Align2::CENTER_TOP;
            ui.painter()
                .text(pos2(x, rect.top()), center, number, semibold(18.0), p.text);
            ui.painter().text(
                pos2(x, rect.top() + 25.0),
                center,
                label,
                regular(12.0),
                p.faint,
            );
            if i > 0 {
                let x = rect.left() + third * i as f32;
                ui.painter().vline(x, rect.y_range(), (1.0, p.border));
            }
        }
        ui.add_space(if compact { 4.0 } else { 12.0 });
        let day = Local::now().date_naive();
        let first = e
            .settings()
            .sessions
            .iter()
            .filter(|x| x.day() == day)
            .min_by_key(|x| x.started)
            .and_then(|x| x.momentum_at_start)
            .unwrap_or(now);
        let (from, to) = (first.round() as i64, now.round() as i64);
        let streak = e.settings().streak;
        kit::centered_row(ui, "momentum", |ui| {
            if to > from {
                ui.label(
                    egui::RichText::new(glyph::UP)
                        .font(icon(14.0))
                        .color(p.primary),
                );
                ui.add_space(6.0);
            }
            kit::text(ui, T::Label, text::momentum_change(to - from, from));
            if streak > 0 {
                ui.add_space(12.0);
                kit::text(ui, T::Label, format!("Day {streak} of your streak"));
            }
        });
        ui.add_space(20.0);
        let prompt = if s.intention.is_empty() {
            "What moved?".to_owned()
        } else {
            format!("You planned: {}. What moved?", s.intention)
        };
        kit::text(ui, T::Body, prompt);
        ui.add_space(8.0);
        left(ui, |ui| {
            ui.horizontal(|ui| {
                let room = ui.available_width() - 124.0;
                let field = kit::field(&mut self.today.note, "Session journal")
                    .hint("What got done?")
                    .width(room);
                let enter =
                    field.show(ui).lost_focus() && ui.input(|i| i.key_pressed(egui::Key::Enter));
                ui.add_space(12.0);
                if kit::button("Save note")
                    .size(112.0, 40.0)
                    .show(ui)
                    .clicked()
                    || enter
                {
                    e.close_summary(&self.today.note);
                    self.today.note.clear();
                    e.toast("Logged.");
                }
            });
            ui.add_space(6.0);
            kit::split(
                ui,
                80.0,
                |ui| kit::colored(ui, T::Caption, p.muted, "Optional. Saved on this PC."),
                |ui| {
                    let skip = kit::quiet("Not now")
                        .height(32.0)
                        .name("Not now, skip the note");
                    if skip.show(ui).clicked() {
                        e.close_summary("");
                        self.today.note.clear();
                    }
                },
            );
            let earned: Vec<_> = e
                .settings()
                .milestones
                .iter()
                .filter(|m| !m.shown)
                .map(|m| m.what)
                .collect();
            if !earned.is_empty() {
                ui.add_space(16.0);
                kit::row_card(ui, Margin::symmetric(16, 12), |ui| {
                    kit::split(
                        ui,
                        90.0,
                        |ui| {
                            for m in &earned {
                                kit::text(ui, T::Ink, format!("{}. {}", m.title(), m.sentence()));
                            }
                        },
                        |ui| {
                            if kit::quiet("Dismiss").height(32.0).show(ui).clicked() {
                                e.dismiss_milestones();
                            }
                        },
                    )
                });
            }
        });
    }

    fn break_card(
        &mut self,
        ui: &mut Ui,
        e: &mut Engine,
        rest: Option<&BreakView>,
        summary: bool,
        compact: bool,
    ) {
        let offer = e.offer().cloned();
        if offer.is_none() && rest.is_none() {
            return;
        }
        let (title, body) = break_words(e, rest.is_some());
        ui.add_space(if compact { 8.0 } else { 24.0 });
        left(ui, |ui| {
            kit::card().show(ui, |ui| {
                kit::split(
                    ui,
                    330.0_f32.min(ui.available_width() * 0.6),
                    |ui| {
                        kit::text(ui, T::CardTitle, title);
                        ui.add_space(4.0);
                        kit::text(ui, T::Body, body);
                    },
                    |ui| self.break_buttons(ui, e, rest.is_some(), summary),
                )
            });
        });
    }

    fn break_buttons(&mut self, ui: &mut Ui, e: &mut Engine, running: bool, summary: bool) {
        // Right to left: the first one drawn is at the edge.
        let offer = e.offer().cloned();
        let paused = offer.as_ref().is_some_and(|o| o.paused);
        if running && kit::button("End break").show(ui).clicked() {
            self.keep_note(e);
            return e.end_break();
        }
        if paused {
            let end = kit::quiet("End cycle").name("End cycle, without starting the next sprint");
            if end.show(ui).clicked() {
                return e.end_cycle();
            }
            ui.add_space(12.0);
        }
        if running {
            ui.add_space(12.0);
        }
        if kit::button("Start next sprint").show(ui).clicked() {
            self.keep_note(e);
            e.next_sprint();
            return;
        }
        if let Some(o) = offer.filter(|o| !o.paused) {
            ui.add_space(12.0);
            let an = if matches!(o.minutes, 8 | 11 | 18) {
                "an"
            } else {
                "a"
            };
            let label = format!("Take {an} {} min break", o.minutes);
            let b = if summary {
                kit::primary(&label)
            } else {
                kit::button(&label)
            };
            if b.show(ui).clicked() {
                e.start_break();
            }
        }
    }

    /// Starting something else with a note half written keeps the note.
    fn keep_note(&mut self, e: &mut Engine) {
        let note = std::mem::take(&mut self.today.note);
        if e.close_summary(&note) {
            e.toast("Your note was saved with the last sprint.");
        }
    }

    fn momentum_card(&mut self, ui: &mut Ui, e: &mut Engine, running: bool, summary: bool) {
        ui.add_space(16.0);
        let p = Palette::of(ui);
        let shown = left(ui, |ui| {
            kit::card()
                .margin(Margin {
                    left: 20,
                    right: 20,
                    top: 18,
                    bottom: 20,
                })
                .show(ui, |ui| {
                    let s = e.settings();
                    let day = Local::now().date_naive();
                    let (_, how) = kit::split(
                        ui,
                        190.0,
                        |ui| kit::text(ui, T::CardTitle, "Momentum"),
                        |ui| {
                            let link = kit::link("How momentum works");
                            link.name("How momentum works, on History")
                                .show(ui)
                                .clicked()
                        },
                    );
                    if how {
                        self.history.explain = true;
                        self.page = Page::History;
                    }
                    ui.add_space(8.0);
                    ui.horizontal(|ui| {
                        kit::styled(
                            ui,
                            format!("{:.0}", s.momentum),
                            regular(34.0),
                            40.0,
                            p.text,
                        );
                        ui.add_space(20.0);
                        ui.vertical(|ui| {
                            ui.add_space(2.0);
                            let (sprints, minutes) = s.focus_on(day);
                            let facts = if running {
                                "Adds when this sprint finishes".into()
                            } else {
                                text::today_facts(sprints, minutes)
                            };
                            if !summary {
                                kit::colored(ui, T::Label, p.muted, facts);
                                kit::text(ui, T::Label, text::streak(s.streak));
                            }
                        });
                    });
                    let points = progress::momentum_trend(&s.sessions, day, 30);
                    let peak = points.iter().copied().fold(0.0, f64::max);
                    if peak > 0.0 {
                        ui.add_space(16.0);
                        let name = format!(
                            "Momentum over the last 30 days, now {:.0}, peak {peak:.0}",
                            s.momentum
                        );
                        kit::trend(ui, &points, 52.0, true, &name);
                        ui.add_space(6.0);
                        kit::split(
                            ui,
                            100.0,
                            |ui| kit::text(ui, T::Caption, "Last 30 days"),
                            |ui| kit::text(ui, T::Caption, format!("peak {peak:.0}")),
                        );
                    }
                    if s.goal_set() {
                        ui.add_space(16.0);
                        kit::split(
                            ui,
                            160.0,
                            |ui| kit::text(ui, T::Body13, "Daily goal"),
                            |ui| kit::text(ui, T::LabelBold, s.goal_text(day)),
                        );
                        ui.add_space(8.0);
                        kit::goal_bar(ui, s.goal_fraction(day), e.goal_met());
                        let note = if e.goal_met() {
                            "Goal met"
                        } else if s.skipped.contains(&day) {
                            "Day off"
                        } else {
                            ""
                        };
                        if !note.is_empty() {
                            ui.add_space(8.0);
                            kit::text(ui, T::Caption, note);
                        }
                    }
                    ui.min_rect()
                })
        });
        if std::mem::take(&mut self.today.show_progress) {
            ui.scroll_to_rect(shown.expand(20.0), Some(Align::Max));
        }
    }

    pub fn setup_panel(&mut self, ui: &mut Ui, e: &mut Engine, body: Rect) {
        if e.live().is_some() || e.on_break().is_some() {
            self.today.setup = false;
            return;
        }
        let p = Palette::of(ui);
        if !self.today.custom_known {
            self.today.custom_text = e.settings().last_custom_minutes.to_string();
            self.today.custom_known = true;
        }
        // A click anywhere else in the page closes it.
        let outside = ui
            .interact(body, ui.scope_id().with("outside"), Sense::click())
            .clicked();
        let width = 480.0_f32.min(body.width() - 16.0);
        let rect = Rect::from_min_max(
            pos2(body.right() - 8.0 - width, body.top() + 8.0),
            body.max - vec2(8.0, 8.0),
        );
        ui.interact(rect, ui.scope_id().with("panel"), Sense::click());
        ui.painter().add(p.shadow(3).as_shape(rect, 12));
        let edge = Stroke::new(1.0, p.hairline);
        ui.painter()
            .rect(rect, 12, p.elev3, edge, egui::StrokeKind::Inside);
        let inner = rect.shrink2(vec2(24.0, 20.0));
        let mut close = outside;
        ui.scope_builder(UiBuilder::new().max_rect(inner), |ui| {
            close |= self.setup_content(ui, e);
        });
        let foot = Rect::from_min_max(pos2(inner.left(), inner.bottom() - 40.0), inner.max);
        ui.painter().hline(
            rect.x_range().shrink(1.0),
            foot.top() - 16.0,
            (1.0, p.divider),
        );
        ui.scope_builder(UiBuilder::new().max_rect(foot), |ui| {
            close |= kit::split(
                ui,
                110.0,
                |ui| {
                    ui.add_space(10.0);
                    kit::text(
                        ui,
                        T::Body13,
                        "The shield level stays on Today, next to Start.",
                    )
                },
                |ui| kit::button("Done").pad(28.0).show(ui).clicked(),
            )
            .1;
        });
        if close {
            self.today.close_setup();
        }
    }

    /// `true` to close the panel.
    fn setup_content(&mut self, ui: &mut Ui, e: &mut Engine) -> bool {
        let p = Palette::of(ui);
        let minutes = e.settings().sprint_minutes;
        let (_, close) = kit::split(
            ui,
            44.0,
            |ui| {
                kit::styled(ui, "Set up this sprint", semibold(20.0), 28.0, p.text);
                ui.add_space(2.0);
                let end = Local::now() + Duration::minutes(minutes as i64);
                kit::text(
                    ui,
                    T::Body,
                    format!("Ends {} if you start now.", text::time(end)),
                );
            },
            |ui| {
                let b = kit::icon_button(glyph::CLOSE, "Close sprint setup");
                b.icon(glyph::CLOSE, 14.0).show(ui).clicked()
            },
        );
        ui.add_space(16.0);
        kit::text(ui, T::Field, "Length in minutes");
        ui.add_space(8.0);
        let custom = self.today.custom;
        let mut pick = kit::segments("Length in minutes").fill();
        for n in PRESETS {
            let chosen = !custom && n == minutes;
            pick = pick.item(&n.to_string(), &format!("{n} minute sprint"), chosen);
        }
        match pick.item("Custom", "Custom sprint length", custom).show(ui) {
            Some(5) => {
                self.today.custom = true;
                if let Some(n) = self.today.minutes() {
                    e.change(|s| s.sprint_minutes = n);
                }
            }
            Some(i) => {
                self.today.custom = false;
                e.change(|s| s.sprint_minutes = PRESETS[i]);
            }
            None => {}
        }
        if self.today.custom {
            ui.add_space(12.0);
            ui.horizontal(|ui| {
                let field = kit::field(&mut self.today.custom_text, "Custom minutes");
                if field.width(80.0).max(3).show(ui).changed()
                    && let Some(n) = self.today.minutes()
                {
                    e.change(|s| (s.sprint_minutes, s.last_custom_minutes) = (n, n));
                }
                ui.add_space(12.0);
                kit::text(ui, T::Body13, "minutes, from 5 to 240");
            });
            if self.today.invalid() {
                ui.add_space(8.0);
                kit::colored(ui, T::Body13, p.warn, "Choose between 5 and 240 minutes.");
            }
        }
        ui.add_space(24.0);
        kit::text(ui, T::Field, "Sprints in a row");
        ui.add_space(8.0);
        let cycle = e.settings().cycle_sprints;
        let mut pick = kit::segments("Sprints in a row").each(52.0);
        for (n, name) in [
            (0, "One sprint, no cycle"),
            (2, "Two sprints with breaks"),
            (3, "Three sprints with breaks"),
            (4, "Four sprints with breaks"),
        ] {
            pick = pick.item(&n.max(1).to_string(), name, n == cycle);
        }
        if let Some(i) = pick.show(ui) {
            e.change(|s| s.cycle_sprints = basalt_core::plans::CYCLES[i]);
        }
        ui.add_space(8.0);
        let line = if cycle > 1 {
            format!(
                "{cycle} sprints of {minutes} minutes, with a break between them, run one after \
                 another."
            )
        } else {
            "One sprint. A break is offered when it finishes.".into()
        };
        kit::text(ui, T::Body13, line);
        ui.add_space(24.0);
        kit::text(ui, T::Field, "Blocklist");
        ui.add_space(8.0);
        let s = e.settings();
        let ids: Vec<_> = s.profiles.iter().map(|p| p.id.clone()).collect();
        let items: Vec<_> = s
            .profiles
            .iter()
            .map(|p| {
                let names: Vec<_> = p.apps.iter().map(|a| a.name.as_str()).collect();
                let detail = if names.is_empty() {
                    "No apps yet".into()
                } else {
                    names.join(", ")
                };
                (p.name.clone(), detail)
            })
            .collect();
        let chosen = ids
            .iter()
            .position(|id| *id == s.active_profile)
            .unwrap_or(0);
        if let Some(i) = kit::dropdown(ui, "Blocklist for this sprint", 44.0, &items, chosen) {
            e.change(|s| s.active_profile = ids[i].clone());
        }
        ui.add_space(8.0);
        let mut close = close;
        ui.horizontal(|ui| {
            ui.add_space(-8.0);
            let link = kit::link("Edit blocklists").name("Edit blocklists, on the Plans page");
            if link.show(ui).clicked() {
                self.plans.tab = plans::Tab::Blocklists;
                self.go(Page::Plans);
                close = true;
            }
        });
        close
    }
}

/// How the score moved from the start of `s` to now.
fn momentum_change(e: &Engine, s: &Session) -> i64 {
    let now = e.settings().momentum;
    (now - s.momentum_at_start.unwrap_or(now)).round() as i64
}

fn break_words(e: &Engine, running: bool) -> (&'static str, String) {
    let sleeping = e.in_sleep_window();
    let until = text::minute_of_day(e.settings().sleep_end);
    if running {
        let line = if sleeping {
            format!(
                "The sprint's shield is down, but your sleep window is still open — blocked apps \
                 are still closed until it ends at {until}."
            )
        } else {
            "The shield is down. Blocked apps are allowed until the break ends.".into()
        };
        return ("On a break", line);
    }
    let Some(o) = e.offer() else {
        return ("", String::new());
    };
    if o.paused {
        let mut line = format!(
            "The break ended a while ago, so {} was not started for you. Start it when you are \
             ready.",
            o.cycle.label().to_lowercase()
        );
        if e.settings().shield.closes_apps() {
            line += " Blocked apps that are open will be asked to close.";
        }
        return ("Cycle paused", line);
    }
    let n = o.minutes;
    let line = match (o.long, sleeping) {
        (true, false) => format!(
            "4 sprints in a row, so this break is {n} minutes. The shield stays down while it runs."
        ),
        (true, true) => format!(
            "4 sprints in a row, so this break is {n} minutes. The sprint's shield comes down, but \
             your sleep window stays open until {until}, so blocked apps are still closed."
        ),
        (false, false) => {
            format!("{n} minutes with the shield down. It changes nothing about your momentum.")
        }
        (false, true) => format!(
            "{n} minutes with the sprint's shield down, but your sleep window stays open until \
             {until}, so blocked apps are still closed."
        ),
    };
    ("Take a break", line)
}

fn break_running(ui: &mut Ui, e: &mut Engine, _b: &BreakView) {
    let (title, body) = break_words(e, true);
    kit::text(ui, T::CardTitle, title);
    ui.add_space(4.0);
    kit::text(ui, T::Body, body);
    ui.add_space(16.0);
    kit::centered_row(ui, "break", |ui| {
        if kit::button("Start next sprint").show(ui).clicked() {
            return e.next_sprint();
        }
        ui.add_space(12.0);
        if kit::button("End break").show(ui).clicked() {
            e.end_break();
        }
    });
}

/// A left-aligned block in a centred column.
fn left<R>(ui: &mut Ui, add: impl FnOnce(&mut Ui) -> R) -> R {
    ui.with_layout(Layout::top_down(Align::Min), add).inner
}
