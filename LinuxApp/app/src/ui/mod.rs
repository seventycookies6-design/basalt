//! The window: the rail, the page, and what can lie over it. Laid out to the
//! Windows app's measurements (`DesktopApp/MainWindow.xaml`).

mod history;
mod overlays;
mod plans;
mod settings;
mod today;

use std::path::PathBuf;
use std::time::Duration;

use basalt_core::end::EndFlow;
use basalt_core::settings::{PRESETS, Theme};
use basalt_core::shield::Shield;
use basalt_core::text;
use chrono::Local;
use egui::{Key, Modifiers, Rect, Ui, UiBuilder, ViewportCommand, pos2, vec2};

use crate::catalog::{self, Listed};
use crate::engine::Notifier;
use crate::engine::{Engine, Shared, mono_ms};
use crate::kit::{self, T, glyph};
use crate::notify::Desktop;
use crate::theme::{self, Palette};

const PAGE_MAX: f32 = 1280.0;

#[derive(Clone, Copy, PartialEq, Eq, Hash, Debug)]
pub enum Page {
    Today,
    Plans,
    History,
    Settings,
}

impl Page {
    const ALL: [Page; 4] = [Page::Today, Page::Plans, Page::History, Page::Settings];

    fn name(self) -> &'static str {
        match self {
            Page::Today => "Today",
            Page::Plans => "Plans",
            Page::History => "History",
            Page::Settings => "Settings",
        }
    }
}

/// What a yes in the question dialog does.
pub enum Action {
    DeleteSchedule(String),
    DeleteTemplate(String),
    DeleteEverything,
    Restore(PathBuf),
}

pub struct Question {
    pub title: String,
    pub detail: String,
    pub yes: &'static str,
    pub action: Action,
}

pub struct App {
    engine: Shared,
    page: Page,
    installed: Vec<Listed>,
    today: today::State,
    plans: plans::State,
    history: history::State,
    settings: settings::State,
    welcome: Option<overlays::Welcome>,
    question: Option<Question>,
    theme: Theme,
    quit: bool,
    minimize: bool,
    first_frame: bool,
}

impl App {
    pub fn new(ctx: &egui::Context, engine: Shared, minimized: bool) -> Self {
        theme::install(ctx);
        let theme = engine.lock().settings().theme;
        theme::apply(ctx, theme);
        Self {
            engine,
            page: Page::Today,
            installed: catalog::installed(),
            today: today::State::default(),
            plans: plans::State::default(),
            history: history::State::default(),
            settings: settings::State::default(),
            welcome: None,
            question: None,
            theme,
            quit: false,
            minimize: minimized,
            first_frame: true,
        }
    }

    pub fn go(&mut self, page: Page) {
        if page != self.page {
            self.page = page;
            self.today.setup = false;
            self.history = history::State::default();
        }
    }
}

impl eframe::App for App {
    fn ui(&mut self, ui: &mut Ui, _frame: &mut eframe::Frame) {
        if let Some(f) = std::env::var_os("BASALT_FRAMES") {
            #[cfg(windows)]
            let adapter = _frame.wgpu_render_state().map(|r| r.adapter.get_info());
            #[cfg(not(windows))]
            let adapter = Some(());
            let text = format!("{} {adapter:?}", ui.ctx().cumulative_frame_nr());
            let _ = std::fs::write(f, text);
        }
        let shared = self.engine.clone();
        let mut e = shared.lock();
        let e = &mut *e;
        kit::note_input(ui);
        if std::mem::take(&mut self.minimize) {
            ui.send_viewport_cmd(ViewportCommand::Minimized(true));
        }
        if std::mem::take(&mut self.first_frame) && e.settings().maximized {
            ui.send_viewport_cmd(ViewportCommand::Maximized(true));
        }
        self.closing(ui, e);

        let live = e.live();
        let title = match (&live, e.on_break()) {
            (Some(l), _) => format!("Basalt — {}", today::clock_text(l.remaining)),
            (_, Some(b)) => format!("Basalt — Break · {}", today::clock_text(b.remaining)),
            _ => "Basalt".to_owned(),
        };
        let shown = ui.data(|d| d.get_temp::<String>(egui::Id::unique("title")));
        if shown.as_ref() != Some(&title) {
            ui.data_mut(|d| d.insert_temp(egui::Id::unique("title"), title.clone()));
            ui.send_viewport_cmd(ViewportCommand::Title(title));
        }
        // Drawn again as the clock's next second starts, and no more often: a
        // computer without a graphics card pays for every frame.
        let counting = live
            .as_ref()
            .map(|l| l.remaining)
            .or_else(|| e.on_break().map(|b| b.remaining));
        if let Some(left) = counting {
            let ms = left.num_milliseconds().rem_euclid(1000) as u64;
            ui.request_repaint_after(Duration::from_millis(ms + 10));
        } else if e.shown_toast().is_some() {
            ui.request_repaint_after(Duration::from_millis(500));
        }

        let p = Palette::of(ui);
        let all = ui.max_rect();
        ui.painter().rect_filled(all, 0, p.window);
        let terms = !e.settings().terms_ok();
        if !terms && !e.settings().welcomed && self.welcome.is_none() {
            let new = e.settings().sessions.is_empty()
                && e.settings().profiles.iter().all(|p| p.apps.is_empty());
            e.change(|s| s.welcomed = true);
            if new && e.live().is_none() {
                self.welcome = Some(overlays::Welcome::new(&self.installed));
            }
        }
        let covered = terms || self.welcome.is_some();
        if !covered && self.question.is_none() {
            self.shortcuts(ui, e);
        }

        let compact = all.width() < 1000.0;
        let rail = if compact { 72.0 } else { 212.0 };
        let split = all.left() + rail;
        let rail = Rect::from_min_max(all.min, pos2(split, all.bottom()));
        let body = Rect::from_min_max(pos2(split, all.top()), all.max);
        ui.scope_builder(UiBuilder::new().max_rect(rail), |ui| {
            self.rail(ui, e, rail, compact, covered)
        });
        ui.scope_builder(UiBuilder::new().max_rect(body), |ui| {
            ui.set_clip_rect(body.intersect(ui.clip_rect()));
            if covered {
                ui.disable();
            }
            self.page(ui, e, body);
            if self.today.setup && self.page == Page::Today {
                self.setup_panel(ui, e, body);
            }
        });
        if covered {
            ui.scope_builder(UiBuilder::new().max_rect(body), |ui| {
                ui.painter().rect_filled(body, 0, p.scrim);
                if terms {
                    overlays::terms(ui, e, body)
                } else {
                    self.welcome(ui, e, body)
                }
            });
        }
        self.ask(ui, e);
        overlays::toast(ui, e, body);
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
    /// Closing the window would drop what Basalt is holding, so while it holds
    /// something the window is minimised. There is no tray icon to hide in.
    fn closing(&mut self, ui: &Ui, e: &mut Engine) {
        let (close, size, big) = ui.input(|i| {
            let v = i.viewport();
            (
                v.close_requested(),
                v.inner_rect.map(|r| r.size()),
                v.maximized.unwrap_or(false),
            )
        });
        if e.should_quit() {
            self.quit = true;
            ui.send_viewport_cmd(ViewportCommand::Close);
        }
        if !close {
            return;
        }
        let size = size
            .map(|s| (s.x, s.y))
            .filter(|_| !big)
            .or(e.settings().window);
        if self.quit {
            e.close_summary(true);
            return e.change(|s| (s.window, s.maximized) = (size, big));
        }
        let s = e.settings();
        let sprint = s.active_sprint.is_some();
        let needed = sprint
            || s.active_break.is_some()
            || s.sleep_on
            || s.schedules.iter().any(|x| x.enabled);
        if needed && s.keep_running {
            ui.send_viewport_cmd(ViewportCommand::CancelClose);
            ui.send_viewport_cmd(ViewportCommand::Minimized(true));
            let what = if sprint {
                "Your sprint is still running."
            } else if e.in_sleep_window() {
                "The sleep window is still open."
            } else {
                "Basalt is still running for your schedules and sleep blocking."
            };
            let text = format!("{what} Open Basalt again from the dock.");
            std::thread::spawn(move || Desktop::default().show("shell", "Basalt", &text, false));
        } else if !e.ask_to_quit(mono_ms() as u64) {
            ui.send_viewport_cmd(ViewportCommand::CancelClose);
            self.go(Page::Today);
        } else {
            e.close_summary(true);
            e.change(|s| (s.window, s.maximized) = (size, big));
        }
    }

    fn shortcuts(&mut self, ui: &mut Ui, e: &mut Engine) {
        let ctrl = Modifiers::CTRL;
        for (key, page) in [Key::Num1, Key::Num2, Key::Num3, Key::Num4]
            .into_iter()
            .zip(Page::ALL)
        {
            if ui.input_mut(|i| i.consume_key(ctrl, key)) {
                self.go(page);
            }
        }
        if self.today.setup && ui.input(|i| i.key_pressed(Key::Escape)) {
            self.today.close_setup();
        }
        let free = ui.memory(|m| m.focused()).is_none();
        if self.page != Page::Today || self.today.setup || !free {
            return;
        }
        if ui.input_mut(|i| i.consume_key(Modifiers::NONE, Key::Space)) {
            self.start_or_end(e);
        }
        for (typed, shield) in ["!", "@", "#"].into_iter().zip(Shield::ALL) {
            let hit = ui.input(|i| {
                i.modifiers.shift
                    && i.events
                        .iter()
                        .any(|x| matches!(x, egui::Event::Text(t) if t == typed))
            });
            if hit && e.live().is_none() {
                e.change(|s| s.shield = shield);
            }
        }
    }

    fn rail(&mut self, ui: &mut Ui, e: &mut Engine, rect: Rect, compact: bool, covered: bool) {
        let p = Palette::of(ui);
        ui.painter().rect_filled(rect, 0, p.elev1);
        ui.painter()
            .vline(rect.right() - 0.5, rect.y_range(), (1.0, p.hairline));
        let side = if compact { 8.0 } else { 16.0 };
        let inner = Rect::from_min_max(
            rect.min + vec2(side, 24.0),
            rect.max - vec2(if compact { 8.0 } else { 16.0 }, 16.0),
        );
        let width = inner.width();
        ui.scope_builder(UiBuilder::new().max_rect(inner), |ui| {
            ui.horizontal(|ui| {
                ui.add_space(if compact { (width - 28.0) / 2.0 } else { 8.0 });
                let (mark, _) = ui.allocate_exact_size(vec2(28.0, 28.0), egui::Sense::hover());
                kit::brand(ui.painter(), mark, false);
                if !compact {
                    ui.add_space(12.0);
                    kit::text(ui, T::H2, "Basalt");
                }
            });
            ui.add_space(24.0);
            for (page, icon) in [
                (Page::Today, glyph::TODAY),
                (Page::Plans, glyph::PLANS),
                (Page::History, glyph::HISTORY),
            ] {
                self.nav(ui, page, icon, compact, width, covered);
            }
            let ready = e.live().is_none() && e.on_break().is_none() && e.summary().is_none();
            if ready && !e.asking() && !covered && !self.today.setup {
                let bottom = inner.bottom() - 56.0;
                self.presets(ui, e, compact, width, bottom);
            }
        });
        let foot = Rect::from_min_max(pos2(inner.left(), inner.bottom() - 48.0), inner.max);
        ui.scope_builder(UiBuilder::new().max_rect(foot), |ui| {
            self.nav(ui, Page::Settings, glyph::SETTINGS, compact, width, covered);
        });
    }

    #[allow(clippy::too_many_arguments)]
    fn nav(
        &mut self,
        ui: &mut Ui,
        page: Page,
        icon: &str,
        compact: bool,
        width: f32,
        covered: bool,
    ) {
        let chosen = self.page == page;
        let nav = kit::Nav {
            label: page.name(),
            icon: Some(icon),
            chosen,
            compact,
            height: 44.0,
            covered,
        };
        if nav.show(ui, width) {
            self.go(page);
        }
        ui.add_space(4.0);
    }

    fn presets(&mut self, ui: &mut Ui, e: &mut Engine, compact: bool, width: f32, bottom: f32) {
        let templates = e.settings().templates.clone();
        if templates.is_empty() {
            return;
        }
        ui.add_space(20.0);
        let name = "Edit presets, on the Plans page";
        let heading = if compact {
            kit::quiet("").icon(glyph::SETUP, 20.0).size(width, 36.0)
        } else {
            kit::quiet("PRESETS")
                .text_size(11.0)
                .left()
                .size(width, 36.0)
        };
        if heading.name(name).tip("Edit presets").show(ui).clicked() {
            self.plans.tab = plans::Tab::Presets;
            self.go(Page::Plans);
        }
        if compact {
            return;
        }
        let height = (bottom - ui.cursor().top()).max(0.0);
        egui::ScrollArea::vertical()
            .id_salt("presets")
            .max_height(height)
            .show(ui, |ui| {
                for t in &templates {
                    ui.horizontal(|ui| {
                        let use_it = kit::quiet(&t.name)
                            .shield(t.shield)
                            .text_size(13.0)
                            .left()
                            .max(width - 32.0 - 38.0)
                            .size(width - 32.0, 40.0)
                            .tip(t.detail())
                            .name(format!("Use the {} template", t.name));
                        if use_it.show(ui).clicked() {
                            e.apply_template(&t.id);
                            self.today.custom = !PRESETS.contains(&t.minutes);
                            self.go(Page::Today);
                        }
                        let start = kit::quiet("").icon(glyph::PLAY, 14.0).size(32.0, 40.0);
                        let label = format!("Start {}", t.name);
                        if start.tip(&label).name(&label).show(ui).clicked() {
                            self.start_template(e, &t.id);
                        }
                    });
                }
            });
    }

    pub fn start_template(&mut self, e: &mut Engine, id: &str) {
        self.go(Page::Today);
        e.start_template(id);
        self.today.custom = !PRESETS.contains(&e.settings().sprint_minutes);
        self.today.started();
    }

    fn page(&mut self, ui: &mut Ui, e: &mut Engine, body: Rect) {
        let short = body.height() < 640.0;
        let (above, below, foot) = if short {
            (10.0, 4.0, 8.0)
        } else {
            (32.0, 16.0, 24.0)
        };
        let side = ((body.width() - 64.0 - PAGE_MAX) / 2.0).max(0.0) + 32.0;
        let head = Rect::from_min_size(
            body.min + vec2(side, above),
            vec2(body.width() - 2.0 * side, 40.0),
        );
        ui.scope_builder(UiBuilder::new().max_rect(head), |ui| {
            ui.horizontal_centered(|ui| {
                kit::text(ui, T::H1, self.page.name());
                if self.page != Page::Today {
                    return;
                }
                ui.add_space(16.0);
                ui.vertical(|ui| {
                    ui.add_space(12.0);
                    kit::text(ui, T::Body, text::long_day(Local::now().date_naive()));
                });
                ui.with_layout(egui::Layout::right_to_left(egui::Align::Center), |ui| {
                    self.progress_toggle(ui, e)
                });
            });
        });
        let rect = Rect::from_min_max(
            pos2(head.left(), head.bottom() + below),
            pos2(head.right(), body.bottom() - foot),
        );
        ui.scope_builder(UiBuilder::new().max_rect(rect), |ui| {
            if self.page == Page::Settings {
                return self.settings_page(ui, e, rect);
            }
            if self.page == Page::Plans {
                self.plans_tabs(ui);
            }
            let salt = (self.page, self.plans.tab);
            let mut area = egui::ScrollArea::vertical()
                .id_salt(salt)
                .auto_shrink(false);
            // A sprint or a break that starts is shown from the top.
            let stage = (
                e.live().is_some(),
                e.on_break().is_some(),
                e.summary().is_some(),
            );
            if self.page == Page::Today && std::mem::replace(&mut self.today.stage, stage) != stage
            {
                area = area.vertical_scroll_offset(0.0);
            }
            area.show(ui, |ui| {
                match self.page {
                    Page::Today => self.today_page(ui, e, rect.height()),
                    Page::Plans => self.plans_page(ui, e),
                    Page::History => self.history_page(ui, e),
                    Page::Settings => {}
                }
                ui.add_space(8.0);
            });
        });
    }

    /// The question before something that can't be undone.
    fn ask(&mut self, ui: &mut Ui, e: &mut Engine) {
        let Some(q) = &self.question else { return };
        let p = Palette::of(ui);
        let frame = egui::Frame::new().shadow(p.shadow(3));
        let modal = egui::Modal::new(egui::Id::unique("question"))
            .backdrop_color(p.scrim.gamma_multiply(0.6))
            .frame(frame)
            .show(ui.ctx(), |ui| {
                ui.set_width(428.0);
                kit::card().margin(egui::Margin::same(24)).show(ui, |ui| {
                    kit::text(ui, T::H2, &q.title);
                    if !q.detail.is_empty() {
                        ui.add_space(12.0);
                        kit::text(ui, T::Body, &q.detail);
                    }
                    ui.add_space(24.0);
                    kit::right_row(ui, "answers", |ui| {
                        let no = kit::button("Cancel").pad(16.0).show(ui).clicked();
                        ui.add_space(12.0);
                        (kit::danger(q.yes).pad(24.0).show(ui).clicked(), no)
                    })
                })
            });
        let (yes, no) = modal.inner;
        if yes {
            let q = self.question.take().expect("checked above");
            self.act(ui, e, q.action);
        } else if no || modal.should_close() {
            self.question = None;
        }
    }

    fn act(&mut self, ui: &Ui, e: &mut Engine, action: Action) {
        match action {
            Action::DeleteSchedule(id) => {
                e.edit_plans(|s| s.schedules.retain(|x| x.id != id));
                self.plans.close();
            }
            Action::DeleteTemplate(id) => {
                e.edit_plans(|s| {
                    s.remove_template(&id);
                });
                self.plans.close();
            }
            Action::DeleteEverything => {
                if e.delete_everything() {
                    self.fresh(ui, e);
                } else {
                    self.settings.data_status = "Some of your data could not be deleted. Another \
                         program may be using the files. Try again in a minute."
                        .into();
                }
            }
            Action::Restore(copy) => {
                if e.restore(&copy) {
                    self.fresh(ui, e);
                    e.toast("Backup restored.");
                } else {
                    self.settings.data_status =
                        "That copy could not be read, so nothing was changed.".into();
                }
            }
        }
    }

    /// Starts the window over, with whatever the settings now say.
    fn fresh(&mut self, ui: &Ui, e: &Engine) {
        self.today = today::State::default();
        self.plans = plans::State::default();
        self.settings = settings::State::default();
        self.theme = e.settings().theme;
        theme::apply(ui.ctx(), self.theme);
        self.go(Page::Today);
    }
}

pub use crate::system::open_outside;
