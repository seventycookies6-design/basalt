//! History (`DesktopApp/Views/HistoryView.xaml`). Read only.

use basalt_core::progress::{self as stats, Cell};
use basalt_core::settings::Session;
use basalt_core::text;
use chrono::{Duration, Local, NaiveDate};
use egui::{Layout, Margin, Sense, Stroke, StrokeKind, Ui, Vec2, pos2, vec2};

use super::{App, Page, settings};
use crate::engine::Engine;
use crate::kit::{self, T, glyph};
use crate::theme::{self, Palette, regular, semibold};

pub struct State {
    pub explain: bool,
    back: i64,
    shown: usize,
}

impl Default for State {
    fn default() -> Self {
        Self {
            explain: false,
            back: 0,
            shown: 50,
        }
    }
}

const HOW: [&str; 3] = [
    "Finishing a sprint adds 10 points for a 25-minute one, scaled by how long it was: 5 points at \
     the least, 30 at the most.",
    "Ending a sprint early takes a share of what you have, plus a little: about 15% and 2 points at \
     Soft or Firm, 30% and 5 at Sealed. It never goes below zero.",
    "Nothing happens while you are away. Momentum does not decay overnight and it never resets, so \
     a quiet week costs you nothing and a bad day is not the end of anything.",
];

fn day_words(c: &Cell, today: NaiveDate) -> String {
    let day = text::day(c.day, today);
    if c.future {
        format!("{day}: still to come")
    } else {
        format!(
            "{day}: {}",
            text::count(c.minutes as usize, "focus minute", "focus minutes")
        )
    }
}

impl App {
    pub fn history_page(&mut self, ui: &mut Ui, e: &mut Engine) {
        egui::Frame::new()
            .inner_margin(Margin {
                left: 1,
                right: 8,
                top: 1,
                bottom: 8,
            })
            .show(ui, |ui| {
                let wide = ui.available_width();
                if wide >= 816.0 {
                    let half = (wide - 16.0) / 2.0;
                    ui.horizontal_top(|ui| {
                        for left in [true, false] {
                            ui.vertical(|ui| {
                                ui.set_width(half);
                                // The two cards share the height of the taller one.
                                let key = ui.scope_id().with("tall");
                                let tall = ui.ctx().data(|d| d.get_temp::<f32>(key.with("both")));
                                kit::card().show(ui, |ui| {
                                    let top = ui.cursor().top();
                                    if left {
                                        self.week(ui, e)
                                    } else {
                                        self.momentum(ui, e)
                                    }
                                    let used = ui.min_rect().bottom() - top;
                                    self.level(ui, left, used, tall, key);
                                });
                            });
                            if left {
                                ui.add_space(16.0);
                            }
                        }
                    });
                } else {
                    kit::card().show(ui, |ui| self.week(ui, e));
                    ui.add_space(16.0);
                    kit::card().show(ui, |ui| self.momentum(ui, e));
                }
                ui.add_space(16.0);
                kit::card()
                    .margin(Margin {
                        left: 20,
                        right: 20,
                        top: 16,
                        bottom: 8,
                    })
                    .show(ui, |ui| self.sprints(ui, e));
                ui.add_space(16.0);
                kit::card().show(ui, |ui| milestones(ui, e));
                ui.add_space(16.0);
                kit::card().show(ui, |ui| heatmap(ui, e));
            });
    }

    fn level(&self, ui: &mut Ui, left: bool, used: f32, _tall: Option<f32>, _key: egui::Id) {
        let mine = egui::Id::unique(("history height", left));
        let other = egui::Id::unique(("history height", !left));
        ui.data_mut(|d| d.insert_temp(mine, used));
        let other = ui.data(|d| d.get_temp::<f32>(other)).unwrap_or(0.0);
        ui.add_space((other - used).max(0.0));
    }

    fn week(&mut self, ui: &mut Ui, e: &Engine) {
        let p = Palette::of(ui);
        let today = Local::now().date_naive();
        let sessions = &e.settings().sessions;
        let first = stats::weeks_back(sessions, today);
        let back = self.history.back.min(first);
        let week = stats::week(sessions, today, back);
        kit::text(ui, T::CardTitle, "Time focused");
        ui.add_space(8.0);
        kit::split(
            ui,
            80.0,
            |ui| {
                ui.horizontal(|ui| {
                    ui.set_height(36.0);
                    kit::text(ui, T::LabelBold, stats::week_title(back));
                    ui.add_space(10.0);
                    kit::text(ui, T::Caption, text::range(week.start, week.end, today));
                });
            },
            |ui| {
                let next = kit::icon_button(glyph::RIGHT, "Next week").enabled(back > 0);
                if next.show(ui).clicked() {
                    self.history.back = back - 1;
                }
                ui.add_space(6.0);
                let last = kit::icon_button(glyph::LEFT, "Previous week").enabled(back < first);
                if last.show(ui).clicked() {
                    self.history.back = back + 1;
                }
            },
        );
        if back > 0 {
            ui.add_space(2.0);
            ui.horizontal(|ui| {
                ui.add_space(-8.0);
                if kit::quiet("Back to this week")
                    .height(28.0)
                    .pad(8.0)
                    .show(ui)
                    .clicked()
                {
                    self.history.back = 0;
                }
            });
        }
        ui.add_space(14.0);
        ui.horizontal(|ui| {
            kit::styled(ui, stats::hours(week.minutes), semibold(36.0), 40.0, p.text);
            ui.add_space(10.0);
            ui.vertical(|ui| {
                ui.add_space(14.0);
                kit::text(ui, T::Body, "hours focused");
            });
        });
        ui.add_space(6.0);
        ui.horizontal_wrapped(|ui| {
            for (n, what) in [
                (week.sprints as u32, "sprints completed"),
                (week.distractions, "times the shield blocked an app"),
            ] {
                kit::text(ui, T::LabelBold, n.to_string());
                ui.add_space(6.0);
                kit::text(ui, T::Body, what);
                ui.add_space(20.0);
            }
        });
        ui.add_space(8.0);
        kit::text(
            ui,
            T::Caption,
            "Sprints you ended early still count their minutes.",
        );
        if week.turned_back > 0 {
            ui.add_space(2.0);
            let times = text::count(week.turned_back as usize, "time", "times");
            kit::text(ui, T::Caption, format!("Turned back {times}"));
        }
        ui.add_space(10.0);
        let most = e
            .settings()
            .caught
            .values()
            .filter(|c| c.times > 0)
            .min_by_key(|c| (std::cmp::Reverse(c.times), c.name.to_lowercase()));
        if let Some(c) = most {
            ui.horizontal(|ui| {
                kit::text(ui, T::Body, "Most blocked:");
                ui.add_space(6.0);
                kit::cut(ui, T::Ink, &c.name);
            });
            ui.add_space(2.0);
            kit::text(
                ui,
                T::Caption,
                "Across all your sprints, not just this week.",
            );
        } else if week.distractions == 0 {
            kit::text(ui, T::Caption, "Nothing has needed blocking yet.");
        }
        ui.add_space(14.0);
        bars(ui, sessions, week.start, today);
        if !sessions.is_empty() {
            ui.add_space(16.0);
            kit::text(ui, T::Body, stats::all_time_text(sessions));
            ui.add_space(2.0);
            kit::text(ui, T::Caption, stats::best_week_text(sessions, today));
        }
    }

    fn momentum(&mut self, ui: &mut Ui, e: &Engine) {
        let p = Palette::of(ui);
        let today = Local::now().date_naive();
        let s = e.settings();
        kit::text(ui, T::CardTitle, "Momentum");
        ui.add_space(10.0);
        kit::styled(
            ui,
            format!("{:.0}", s.momentum),
            semibold(36.0),
            40.0,
            p.text,
        );
        ui.add_space(4.0);
        let change = stats::momentum_change_this_week(&s.sessions, today);
        kit::text(ui, T::Body, stats::momentum_week_text(change));
        let points = stats::momentum_trend(&s.sessions, today, 30);
        if points.iter().any(|v| *v > 0.0) {
            ui.add_space(22.0);
            let name = format!("Momentum over the last 30 days, now {:.0}", s.momentum);
            kit::trend(ui, &points, 68.0, false, &name);
            ui.add_space(7.0);
            kit::text(ui, T::Caption, "Last 30 days");
            ui.add_space(12.0);
        }
        ui.add_space(14.0);
        let open = self.history.explain;
        if kit::disclosure("How momentum works", open)
            .height(36.0)
            .show(ui)
            .clicked()
        {
            self.history.explain = !open;
        }
        if open {
            ui.add_space(16.0);
            kit::text(ui, T::Body, HOW.join("\n\n"));
        }
    }

    fn sprints(&mut self, ui: &mut Ui, e: &Engine) {
        let sessions = &e.settings().sessions;
        let (_, export) = kit::split(
            ui,
            190.0,
            |ui| {
                ui.horizontal(|ui| {
                    ui.set_height(36.0);
                    kit::text(ui, T::CardTitle, "Sprints");
                    ui.add_space(12.0);
                    kit::cut(ui, T::Body, "Newest first. Stored on this PC only.");
                });
            },
            |ui| kit::compact("Export your journal").show(ui).clicked(),
        );
        if export {
            self.go(Page::Settings);
            self.settings.jump = Some(settings::Group::Data);
        }
        ui.add_space(8.0);
        if sessions.is_empty() {
            kit::text(
                ui,
                T::Body,
                "No sprints yet. Start one on Today and it will show up here, with whatever you \
                 write down afterwards.",
            );
            ui.add_space(12.0);
            let go = kit::compact("Go to Today").name("Go to Today, to start a sprint");
            if go.show(ui).clicked() {
                self.go(Page::Today);
            }
            ui.add_space(8.0);
            return;
        }
        let mut list: Vec<_> = sessions.iter().collect();
        list.sort_by_key(|s| std::cmp::Reverse(s.started));
        let shown = self.history.shown.min(list.len());
        egui::ScrollArea::vertical()
            .id_salt("sprints")
            .max_height(560.0)
            .min_scrolled_height(560.0)
            .show(ui, |ui| {
                for (i, s) in list.iter().take(shown).enumerate() {
                    if i > 0 {
                        let p = Palette::of(ui);
                        kit::line(ui, p.border);
                    }
                    session_row(ui, s);
                }
                if shown < list.len() {
                    ui.horizontal(|ui| {
                        if kit::compact("Show earlier sprints").show(ui).clicked() {
                            self.history.shown = shown + 50;
                        }
                        ui.add_space(12.0);
                        let line = format!("Showing the newest {shown} of {} sprints.", list.len());
                        kit::text(ui, T::Caption, line);
                    });
                    ui.add_space(8.0);
                }
            });
    }
}

fn session_row(ui: &mut Ui, s: &Session) {
    let today = Local::now().date_naive();
    ui.add_space(12.0);
    ui.horizontal_top(|ui| {
        kit::shield_icon(ui, s.shield, 18.0);
        ui.add_space(14.0);
        ui.vertical(|ui| {
            let started = s.started.with_timezone(&Local).naive_local();
            kit::text(ui, T::Ink, text::day_time(started, today));
            ui.add_space(2.0);
            let ran = (s.minutes() * 10.0).round() / 10.0;
            let of = if ran == s.planned_minutes as f64 {
                format!("{ran}")
            } else {
                format!("{ran} of {}", s.planned_minutes)
            };
            let outcome = s.outcome().to_lowercase();
            kit::text(
                ui,
                T::Caption,
                format!("{of} min at {}, {outcome}", s.shield.name()),
            );
            if !s.intention.is_empty() {
                ui.add_space(6.0);
                kit::text(ui, T::Body, format!("Planned: {}", s.intention));
            }
            if !s.journal.is_empty() {
                ui.add_space(2.0);
                kit::text(ui, T::Ink, &s.journal);
            }
        });
    });
    ui.add_space(12.0);
}

fn bars(ui: &mut Ui, sessions: &[Session], start: NaiveDate, today: NaiveDate) {
    let p = Palette::of(ui);
    let minutes: Vec<u32> = (0..7)
        .map(|i| {
            let day = start + Duration::days(i);
            let of_day = sessions.iter().filter(|s| s.day() == day);
            of_day.map(Session::minutes).sum::<f64>().round() as u32
        })
        .collect();
    let peak = minutes.iter().copied().max().unwrap_or(0);
    let size = vec2(ui.available_width(), 17.0 + 6.0 + 76.0 + 6.0 + 17.0);
    let (rect, _) = ui.allocate_exact_size(size, Sense::hover());
    let wide = rect.width() / 7.0;
    let base = rect.top() + 99.0;
    for (i, n) in minutes.iter().enumerate() {
        let day = start + Duration::days(i as i64);
        let x = rect.left() + wide * (i as f32 + 0.5);
        let tall = if peak == 0 {
            0.0
        } else {
            76.0 * *n as f32 / peak as f32
        };
        let top = egui::Align2::CENTER_TOP;
        if tall > 0.0 {
            let bar = egui::Rect::from_min_max(pos2(x - 17.0, base - tall), pos2(x + 17.0, base));
            let full = if *n == peak { 1.0 } else { 0.52 };
            let radius = 6.0_f32.min(tall / 2.0);
            ui.painter()
                .rect_filled(bar, radius, p.primary.gamma_multiply(full));
        }
        if day <= today {
            let at = pos2(x, base - tall - 6.0);
            let bottom = egui::Align2::CENTER_BOTTOM;
            ui.painter()
                .text(at, bottom, format!("{n}m"), regular(12.0), p.faint);
        }
        ui.painter().text(
            pos2(x, base + 6.0),
            top,
            day.format("%a"),
            regular(12.0),
            p.faint,
        );
        let column = egui::Rect::from_center_size(pos2(x, rect.center().y), vec2(wide, 122.0));
        let r = ui.interact(column, ui.scope_id().with(("bar", i)), Sense::hover());
        let cell = Cell {
            day,
            minutes: *n,
            step: 0,
            future: day > today,
        };
        let words = day_words(&cell, today);
        r.widget_info(|| egui::WidgetInfo::labeled(egui::Role::Label, true, &words));
        r.on_hover_text(words);
    }
}

fn milestones(ui: &mut Ui, e: &Engine) {
    kit::text(ui, T::CardTitle, "Milestones");
    let mut list: Vec<_> = e.settings().milestones.iter().collect();
    list.sort_by_key(|m| std::cmp::Reverse(m.when));
    if list.is_empty() {
        ui.add_space(8.0);
        kit::text(
            ui,
            T::Body,
            "None yet. A first Sealed sprint, ten hours focused, seven days in a row and momentum \
             at 100 are listed here as you reach them.",
        );
    }
    for m in list {
        ui.add_space(12.0);
        kit::text(ui, T::Ink, m.what.title());
        ui.add_space(2.0);
        kit::text(ui, T::Body, m.what.sentence());
        ui.add_space(2.0);
        kit::text(
            ui,
            T::Caption,
            text::date(m.when.with_timezone(&Local).date_naive()),
        );
    }
}

fn heatmap(ui: &mut Ui, e: &Engine) {
    let p = Palette::of(ui);
    let today = Local::now().date_naive();
    let cells = stats::heatmap(&e.settings().sessions, today);
    let peak = cells.iter().map(|c| c.minutes).max().unwrap_or(0);
    let shade = |step: usize| theme::mix(p.surface2, p.primary, step as f32 / 4.0);
    kit::text(ui, T::CardTitle, "Last 5 weeks");
    ui.add_space(10.0);
    let (rect, grid) = ui.allocate_exact_size(vec2(196.0, 160.0), Sense::hover());
    let range = text::range(cells[0].day, today, today);
    let name = format!(
        "Focus minutes for this week and the four before it, {range}. The busiest day was {peak} \
         minutes. Each square gives its own day and minutes."
    );
    grid.widget_info(|| egui::WidgetInfo::labeled(egui::Role::Group, true, &name));
    let square = |ui: &Ui, at: egui::Pos2, size: f32, step: usize, edge, fade: f32| {
        let rect = egui::Rect::from_min_size(at, Vec2::splat(size));
        let fill = shade(step).gamma_multiply(fade);
        ui.painter()
            .rect(rect, 6, fill, Stroke::new(1.0, edge), StrokeKind::Inside);
        rect
    };
    for (i, c) in cells.iter().enumerate() {
        let (x, y) = ((i % 7) as f32 * 28.0, (i / 7) as f32 * 28.0);
        if i < 7 {
            let at = rect.min + vec2(x + 12.0, 0.0);
            let head = c.day.format("%a");
            ui.painter()
                .text(at, egui::Align2::CENTER_TOP, head, regular(11.0), p.faint);
        }
        let at = rect.min + vec2(x, 20.0 + y);
        let area = egui::Rect::from_min_size(at, Vec2::splat(24.0));
        let r = ui.interact(area, grid.id.with(i), Sense::hover());
        let edge = if r.hovered() {
            p.border_strong
        } else {
            p.border
        };
        square(
            ui,
            at,
            24.0,
            c.step,
            edge,
            if c.future { 0.35 } else { 1.0 },
        );
        let words = day_words(c, today);
        r.widget_info(|| egui::WidgetInfo::labeled(egui::Role::Label, true, &words));
        r.on_hover_text(words);
    }
    ui.add_space(8.0);
    ui.horizontal(|ui| {
        kit::text(ui, T::Caption, "0 min");
        ui.add_space(8.0);
        for step in 0..5 {
            let (r, hover) = ui.allocate_exact_size(vec2(18.0, 17.0), Sense::hover());
            square(ui, r.min + vec2(0.0, 1.5), 14.0, step, p.border, 1.0);
            hover.on_hover_text(stats::legend(step as u32, peak));
        }
        ui.add_space(4.0);
        let high = if peak > 0 {
            format!("{peak} min")
        } else {
            "More".into()
        };
        kit::text(ui, T::Caption, high);
    });
    ui.add_space(6.0);
    ui.with_layout(Layout::left_to_right(egui::Align::Min), |ui| {
        kit::text(ui, T::Caption, range);
        ui.add_space(12.0);
        if peak > 0 {
            kit::text(ui, T::Caption, format!("best day {peak} min"));
        }
    });
}
