//! What lies over the page: the notice everyone agrees to, the welcome, and
//! the toast (`DesktopApp/MainWindow.xaml`).

use basalt_core::blocker::BlockedApp;
use basalt_core::shield::Shield;
use egui::{Margin, Rect, Sense, Stroke, StrokeKind, Ui, UiBuilder, Vec2, pos2, vec2};

use super::{App, Page};
use crate::catalog::Listed;
use crate::engine::Engine;
use crate::kit::{self, T};
use crate::system;
use crate::theme::{Palette, regular, semibold};

pub struct Welcome {
    step: u8,
    search: String,
    /// Kept by name, so a search doesn't lose what was ticked.
    ticked: Vec<BlockedApp>,
    shield: Shield,
    minutes: u32,
    autostart: bool,
    fresh: bool,
}

impl Welcome {
    pub fn new(installed: &[Listed]) -> Self {
        let often = installed
            .iter()
            .filter(|x| often_blocked(x) && x.group != "Browsers");
        Self {
            step: 1,
            search: String::new(),
            ticked: often.map(|x| x.app.clone()).collect(),
            shield: Shield::Firm,
            minutes: 25,
            autostart: system::autostart_on(),
            fresh: true,
        }
    }
}

fn often_blocked(x: &Listed) -> bool {
    !x.group.is_empty() && !x.unsure
}

/// A raised card in the middle of the page, scrolling when it doesn't fit.
fn over<R>(ui: &mut Ui, id: &str, body: Rect, width: f32, add: impl FnOnce(&mut Ui) -> R) -> R {
    let width = width.min(body.width() - 48.0);
    let key = egui::Id::unique(("over", id));
    let known = ui.data(|d| d.get_temp::<f32>(key));
    let tall = known.unwrap_or(0.0).min(body.height() - 48.0);
    let min = pos2(body.center().x - width / 2.0, body.center().y - tall / 2.0);
    let rect = Rect::from_min_max(min, pos2(min.x + width, body.bottom() - 24.0));
    let mut builder = UiBuilder::new().max_rect(rect);
    if known.is_none() {
        builder = builder.invisible();
    }
    ui.scope_builder(builder, |ui| {
        let out = egui::ScrollArea::vertical().id_salt(id).show(ui, |ui| {
            kit::raised()
                .margin(Margin::symmetric(32, 24))
                .show(ui, add)
        });
        if known != Some(out.content_size.y) {
            ui.data_mut(|d| d.insert_temp(key, out.content_size.y));
            ui.request_repaint();
        }
        out.inner
    })
    .inner
}

pub fn terms(ui: &mut Ui, e: &mut Engine, body: Rect) {
    over(ui, "terms", body, 560.0, |ui| {
        kit::text(ui, T::Caption, "Before you start");
        ui.add_space(8.0);
        kit::text(ui, T::H1, "Basalt closes programs");
        ui.add_space(16.0);
        kit::text(
            ui,
            T::Body,
            format!(
                "Basalt closes programs you put on your blocklist. Any unsaved work in them can \
                 be lost. It never closes {}.",
                system::PROTECTED
            ),
        );
        ui.add_space(16.0);
        kit::text(
            ui,
            T::Body,
            if cfg!(windows) {
                "You get a warning 10 seconds before. An app that is still open 10 seconds after \
                 it was asked to close is ended. If Basalt can tell that the warning wasn't \
                 shown, it leaves the app open."
            } else {
                "You get a warning 10 seconds before. If Basalt can tell that the warning wasn't \
                 shown, it leaves the app open."
            },
        );
        ui.add_space(16.0);
        kit::text(
            ui,
            T::Body,
            if cfg!(windows) {
                "This is an early preview of Basalt rewritten for Windows, provided as is."
            } else {
                "This is an early preview for Linux, provided as is."
            },
        );
        ui.add_space(16.0);
        if kit::primary("I understand and agree")
            .pad(24.0)
            .show(ui)
            .clicked()
        {
            e.accept_terms();
        }
        ui.add_space(12.0);
        kit::text(
            ui,
            T::Caption,
            "If you don't agree, close Basalt and remove it.",
        );
    });
}

impl App {
    pub fn welcome(&mut self, ui: &mut Ui, e: &mut Engine, body: Rect) {
        let Some(mut w) = self.welcome.take() else {
            return;
        };
        let mut go = Go::Stay;
        let id = format!("welcome {}", w.step);
        over(ui, &id, body, 600.0, |ui| {
            kit::split(
                ui,
                110.0,
                |ui| {
                    ui.add_space(11.0);
                    kit::text(ui, T::Caption, format!("Step {} of 3", w.step));
                },
                |ui| {
                    if kit::quiet("Skip setup").show(ui).clicked() {
                        go = Go::Skip;
                    }
                },
            );
            ui.add_space(16.0);
            match w.step {
                1 => pick_apps(ui, &mut w, &self.installed),
                2 => pick_shield(ui, &mut w),
                _ => first_sprint(ui, &mut w),
            }
            ui.add_space(20.0);
            ui.horizontal(|ui| {
                if w.step > 1 && kit::quiet("Back").show(ui).clicked() {
                    go = Go::Back;
                }
                ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                    let last = w.step == 3;
                    let label = if last {
                        "Start my first sprint"
                    } else {
                        "Next"
                    };
                    let next = kit::primary(label).pad(24.0).show(ui);
                    if std::mem::take(&mut w.fresh) {
                        next.request_focus();
                        kit::show_focus(ui);
                    }
                    if next.clicked() {
                        go = if last { Go::Finish(true) } else { Go::Next };
                    }
                    ui.add_space(8.0);
                    if last && kit::quiet("Finish without starting").show(ui).clicked() {
                        go = Go::Finish(false);
                    }
                });
            });
        });
        if ui.input(|i| i.key_pressed(egui::Key::Escape)) {
            go = Go::Skip;
        }
        match go {
            Go::Skip => return,
            Go::Finish(start) => {
                e.edit_plans(|s| {
                    let id = s.active_profile.clone();
                    if let Some(p) = s.profiles.iter_mut().find(|p| p.id == id) {
                        for app in w.ticked {
                            if !p.apps.iter().any(|a| a.same_app(&app)) {
                                p.apps.push(app);
                            }
                        }
                    }
                    (s.shield, s.sprint_minutes) = (w.shield, w.minutes);
                });
                if w.autostart != system::autostart_on() {
                    let _ = system::set_autostart(w.autostart);
                }
                self.go(Page::Today);
                self.today.custom = false;
                if start {
                    e.start("");
                }
                return;
            }
            Go::Next => (w.step, w.fresh) = (w.step + 1, true),
            Go::Back => (w.step, w.fresh) = (w.step - 1, true),
            Go::Stay => {}
        }
        self.welcome = Some(w);
    }
}

enum Go {
    Stay,
    Next,
    Back,
    Skip,
    Finish(bool),
}

fn pick_apps(ui: &mut Ui, w: &mut Welcome, installed: &[Listed]) {
    ui.horizontal_top(|ui| {
        let (mark, _) = ui.allocate_exact_size(Vec2::splat(64.0), Sense::hover());
        kit::brand(ui.painter(), mark, true);
        ui.add_space(20.0);
        ui.vertical(|ui| {
            kit::text(ui, T::H1, "What pulls you away?");
            ui.add_space(8.0);
            kit::text(
                ui,
                T::Body,
                "Tick the apps Basalt should block during a sprint. The ones on this PC are \
                 ticked for you to confirm.",
            );
        });
    });
    ui.add_space(16.0);
    kit::field(&mut w.search, "Search apps")
        .hint("Search your apps")
        .show(ui);
    ui.add_space(12.0);
    let q = w.search.trim().to_lowercase();
    let mut list: Vec<_> = installed
        .iter()
        .filter(|x| {
            if q.is_empty() {
                often_blocked(x)
            } else {
                x.app.name.to_lowercase().contains(&q)
            }
        })
        .collect();
    list.sort_by_key(|x| (x.group == "Browsers", x.app.name.to_lowercase()));
    egui::ScrollArea::vertical()
        .id_salt("welcome apps")
        .max_height(300.0)
        .min_scrolled_height(300.0)
        .show(ui, |ui| {
            ui.set_min_height(160.0);
            if list.is_empty() {
                let line = if q.is_empty() {
                    "No games, chat or video apps found. Search for the ones that pull you away."
                } else {
                    "No app by that name."
                };
                kit::text(ui, T::Body, line);
            }
            for x in list {
                let on = w.ticked.iter().any(|a| a.same_app(&x.app));
                if tick(ui, on, &x.app, x.group == "Browsers") {
                    if on {
                        w.ticked.retain(|a| !a.same_app(&x.app));
                    } else {
                        w.ticked.push(x.app.clone());
                    }
                }
                ui.add_space(8.0);
            }
        });
}

fn tick(ui: &mut Ui, on: bool, app: &BlockedApp, browser: bool) -> bool {
    let p = Palette::of(ui);
    let size = vec2(ui.available_width(), 38.0);
    let (rect, r) = ui.allocate_exact_size(size, Sense::click());
    r.widget_info(|| egui::WidgetInfo::selected(egui::Role::CheckBox, true, on, &app.name));
    if r.hovered() || r.has_focus() {
        ui.painter().rect_filled(rect, 8, p.control);
    }
    let y = rect.center().y;
    let check = Rect::from_center_size(pos2(rect.left() + 13.0, y), Vec2::splat(18.0));
    if on {
        ui.painter().rect_filled(check, 4, p.primary);
        let c = check.center();
        let line = vec![
            c + vec2(-4.5, 0.0),
            c + vec2(-1.5, 3.0),
            c + vec2(4.5, -3.5),
        ];
        ui.painter()
            .add(egui::Shape::line(line, Stroke::new(1.8, p.primary_ink)));
    } else {
        ui.painter().rect(
            check,
            4,
            p.well,
            Stroke::new(1.0, p.well_line),
            StrokeKind::Inside,
        );
    }
    let at = Rect::from_center_size(pos2(rect.left() + 46.0, y), Vec2::splat(26.0));
    kit::app_icon_at(ui, app, at, false);
    let x = rect.left() + 71.0;
    let left = egui::Align2::LEFT_CENTER;
    ui.painter()
        .text(pos2(x, y - 9.0), left, &app.name, semibold(13.0), p.text);
    let (note, ink) = if browser {
        ("Closes the whole browser, every tab and window.", p.warn)
    } else {
        ("Installed", p.muted)
    };
    ui.painter()
        .text(pos2(x, y + 9.0), left, note, regular(12.0), ink);
    r.clicked()
}

fn pick_shield(ui: &mut Ui, w: &mut Welcome) {
    kit::text(ui, T::H1, "How strict should the shield be?");
    ui.add_space(8.0);
    kit::text(ui, T::Body, "You can change this before any sprint.");
    ui.add_space(16.0);
    let p = Palette::of(ui);
    for s in Shield::ALL {
        let size = vec2(ui.available_width(), 82.0);
        let (rect, r) = ui.allocate_exact_size(size, Sense::click());
        let on = w.shield == s;
        let name = if s == Shield::Firm {
            "Firm (recommended)"
        } else {
            s.name()
        };
        r.widget_info(|| egui::WidgetInfo::selected(egui::Role::RadioButton, true, on, name));
        let (fill, edge) = match (on, r.hovered() || r.has_focus()) {
            (true, _) => (p.thumb, p.control_edge),
            (_, true) => (p.segment_track, p.border_strong),
            _ => (p.segment_track, p.well_edge),
        };
        ui.painter()
            .rect(rect, 8, fill, Stroke::new(1.0, edge), StrokeKind::Inside);
        if on {
            let bar = Rect::from_min_max(
                rect.min + vec2(0.0, 12.0),
                pos2(rect.left() + 3.0, rect.bottom() - 12.0),
            );
            ui.painter().rect_filled(bar, 1.5, p.primary);
        }
        let at = |y: f32| rect.min + vec2(16.0, y);
        let top = egui::Align2::LEFT_TOP;
        let word = ui
            .painter()
            .text(at(12.0), top, s.name(), semibold(14.0), p.text);
        if s == Shield::Firm {
            let x = pos2(word.right() + 8.0, word.top());
            ui.painter()
                .text(x, top, "recommended", regular(14.0), p.primary);
        }
        ui.painter()
            .text(at(35.0), top, s.promise(), regular(12.0), p.muted);
        ui.painter()
            .text(at(53.0), top, s.best_for(), regular(12.0), p.muted);
        if r.clicked() {
            w.shield = s;
        }
        ui.add_space(12.0);
    }
}

fn first_sprint(ui: &mut Ui, w: &mut Welcome) {
    kit::text(ui, T::H1, "Your first sprint");
    ui.add_space(8.0);
    kit::text(
        ui,
        T::Body,
        "Pick a length. The shield runs until the time is up.",
    );
    ui.add_space(16.0);
    let pick = kit::segments("Sprint length")
        .item("25 min", "25 minutes", w.minutes == 25)
        .item("45 min", "45 minutes", w.minutes == 45);
    if let Some(i) = pick.show(ui) {
        w.minutes = [25, 45][i];
    }
    ui.add_space(24.0);
    let label = "Start Basalt when you sign in";
    if kit::switch(ui, w.autostart, label, label) {
        w.autostart = !w.autostart;
    }
    ui.add_space(4.0);
    kit::text(
        ui,
        T::Caption,
        "Opens minimized, so a sprint survives a restart.",
    );
}

pub fn toast(ui: &mut Ui, e: &Engine, body: Rect) {
    let Some(line) = e.shown_toast() else { return };
    let p = Palette::of(ui);
    let max = (body.width() - 80.0).min(560.0);
    let ink = p.text;
    let words = ui
        .painter()
        .layout(line.to_owned(), regular(12.0), ink, max);
    let size = words.size() + vec2(32.0, 24.0);
    let center = pos2(body.center().x, body.bottom() - 24.0 - size.y / 2.0);
    let rect = Rect::from_center_size(center, size);
    // In front of everything, and clicks go through it.
    let layer = egui::LayerId::new(egui::Order::Tooltip, egui::Id::unique("toast"));
    let paint = ui.ctx().layer_painter(layer);
    paint.add(p.shadow(3).as_shape(rect, 12));
    paint.rect(
        rect,
        12,
        p.elev3,
        Stroke::new(1.0, p.hairline),
        StrokeKind::Inside,
    );
    paint.galley(rect.min + vec2(16.0, 12.0), words, ink);
}
