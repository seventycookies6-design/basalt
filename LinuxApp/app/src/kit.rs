//! Basalt's controls, drawn to the Windows app's measurements
//! (`DesktopApp/Styles/Theme.xaml`, `Pickers.xaml`, `ShieldGlyphs.xaml`).

use std::hash::Hash;

use basalt_core::shield::Shield;
use egui::{
    Align, Align2, Color32, CornerRadius, FontId, Galley, Id, Key, Layout, Margin, Mesh, Painter,
    Pos2, Rect, Response, Role, Sense, Shape, Stroke, StrokeKind, Ui, UiBuilder, Vec2, WidgetInfo,
    pos2, vec2,
};
use std::sync::Arc;

use crate::theme::{self, Palette, icon, regular, semibold};

pub mod glyph {
    pub const TODAY: &str = "\u{E917}";
    pub const PLANS: &str = "\u{E787}";
    pub const HISTORY: &str = "\u{E9D2}";
    pub const SETTINGS: &str = "\u{E713}";
    pub const ADD: &str = "\u{E710}";
    pub const EDIT: &str = "\u{E70F}";
    pub const REFRESH: &str = "\u{E72C}";
    pub const LEFT: &str = "\u{E76B}";
    pub const RIGHT: &str = "\u{E76C}";
    pub const CLOSE: &str = "\u{E711}";
    pub const MORE: &str = "\u{E712}";
    pub const SETUP: &str = "\u{E9E9}";
    pub const PLAY: &str = "\u{E768}";
    pub const UP: &str = "\u{E74A}";
}

// ---- text ----

#[derive(Clone, Copy)]
pub enum T {
    H1,
    H2,
    Body,
    /// Body in the main text colour.
    Ink,
    Body13,
    Label,
    LabelBold,
    Caption,
    CardTitle,
    Field,
    Result,
}

impl T {
    fn look(self, p: &Palette) -> (FontId, f32, Color32) {
        match self {
            T::H1 => (semibold(30.0), 36.0, p.text),
            T::H2 => (semibold(18.0), 24.0, p.text),
            T::Body => (regular(14.0), 21.0, p.muted),
            T::Ink => (regular(14.0), 21.0, p.text),
            T::Body13 => (regular(13.0), 21.0, p.muted),
            T::Label => (regular(13.0), 18.0, p.text),
            T::LabelBold => (semibold(13.0), 18.0, p.text),
            T::Caption => (regular(12.0), 17.0, p.faint),
            T::CardTitle => (semibold(15.0), 20.0, p.text),
            T::Field => (regular(13.0), 18.0, p.muted),
            T::Result => (semibold(34.0), 42.0, p.text),
        }
    }
}

/// Text in one of the app's styles, wrapping to the width there is.
pub fn text(ui: &mut Ui, style: T, text: impl Into<String>) -> Response {
    let (font, line, color) = style.look(Palette::of(ui));
    styled(ui, text, font, line, color)
}

pub fn colored(ui: &mut Ui, style: T, color: Color32, text: impl Into<String>) -> Response {
    let (font, line, _) = style.look(Palette::of(ui));
    styled(ui, text, font, line, color)
}

pub fn styled(
    ui: &mut Ui,
    text: impl Into<String>,
    font: FontId,
    line: f32,
    color: Color32,
) -> Response {
    ui.label(
        egui::RichText::new(text)
            .font(font)
            .color(color)
            .line_height(Some(line)),
    )
}

/// One line that ends in "…" when it doesn't fit.
pub fn cut(ui: &mut Ui, style: T, text: impl Into<String>) -> Response {
    let (font, line, color) = style.look(Palette::of(ui));
    let text = egui::RichText::new(text)
        .font(font)
        .color(color)
        .line_height(Some(line));
    ui.add(egui::Label::new(text).truncate())
}

fn galley(ui: &Ui, text: &str, font: FontId, max: f32) -> Arc<Galley> {
    let mut job =
        egui::text::LayoutJob::simple_singleline(text.to_owned(), font, Color32::PLACEHOLDER);
    job.wrap = egui::text::TextWrapping::truncate_at_width(max);
    ui.painter().layout_job(job)
}

// ---- keyboard focus ----

/// Whether the last thing used was the keyboard: focus is only drawn then, as
/// on Windows, so a click doesn't leave a ring behind.
fn keyboard(ui: &Ui) -> bool {
    ui.data(|d| d.get_temp(Id::unique("keyboard")).unwrap_or(false))
}

/// Shows the ring on what is given focus next, as when a screen opens.
pub fn show_focus(ui: &Ui) {
    ui.data_mut(|d| d.insert_temp(Id::unique("keyboard"), true));
}

/// Call once per frame, before anything is drawn.
pub fn note_input(ui: &Ui) {
    let (pointer, key) = ui.input(|i| {
        (
            i.pointer.any_pressed(),
            i.key_pressed(Key::Tab) || i.key_pressed(Key::ArrowDown),
        )
    });
    if pointer || key {
        ui.data_mut(|d| d.insert_temp(Id::unique("keyboard"), key));
    }
}

/// The focus ring, and scrolling what Tab reached into view.
pub fn focus(ui: &Ui, r: &Response, radius: f32) {
    if r.has_focus() && keyboard(ui) {
        let ring = Stroke::new(2.0, Palette::of(ui).focus);
        ui.painter()
            .rect_stroke(r.rect.expand(3.0), radius + 3.0, ring, StrokeKind::Middle);
    }
    if r.gained_focus() && keyboard(ui) {
        ui.scroll_to_rect(r.rect.expand(12.0), None);
    }
}

// ---- surfaces ----

/// A line just inside the top edge, following the corners.
fn top_light(painter: &Painter, rect: Rect, radius: f32, color: Color32) {
    let y = rect.top() + 1.5;
    painter.line_segment(
        [
            pos2(rect.left() + radius * 0.7, y),
            pos2(rect.right() - radius * 0.7, y),
        ],
        Stroke::new(1.0, color),
    );
}

/// A card at one of the three heights.
pub struct Surface {
    level: u8,
    tinted: bool,
    margin: Margin,
    radius: f32,
}

pub fn card() -> Surface {
    Surface {
        level: 1,
        tinted: false,
        margin: Margin::symmetric(20, 16),
        radius: 12.0,
    }
}

pub fn raised() -> Surface {
    Surface { level: 2, ..card() }
}

/// For the notices at the top of Today.
pub fn tinted() -> Surface {
    Surface {
        tinted: true,
        margin: Margin::same(20),
        ..card()
    }
}

impl Surface {
    pub fn margin(mut self, m: Margin) -> Self {
        self.margin = m;
        self
    }

    pub fn show<R>(self, ui: &mut Ui, add: impl FnOnce(&mut Ui) -> R) -> R {
        let p = Palette::of(ui);
        let (fill, light) = match self.level {
            1 => (p.elev1, p.highlight1),
            2 => (p.elev2, p.highlight2),
            _ => (p.elev3, p.highlight3),
        };
        let (fill, edge) = if self.tinted {
            (fill.blend(p.primary_soft), p.primary)
        } else {
            (fill, p.hairline)
        };
        let out = egui::Frame::new()
            .fill(fill)
            .stroke(Stroke::new(1.0, edge))
            .corner_radius(self.radius)
            .shadow(p.shadow(self.level))
            .inner_margin(self.margin)
            .show(ui, |ui| {
                ui.set_width(ui.available_width());
                add(ui)
            });
        top_light(ui.painter(), out.response.rect, self.radius, light);
        out.inner
    }
}

/// A row or a small panel inside a card.
pub fn row_card<R>(ui: &mut Ui, margin: Margin, add: impl FnOnce(&mut Ui) -> R) -> R {
    let p = Palette::of(ui);
    egui::Frame::new()
        .fill(p.control)
        .stroke(Stroke::new(1.0, p.control_edge))
        .corner_radius(12)
        .inner_margin(margin)
        .show(ui, |ui| {
            ui.set_width(ui.available_width());
            add(ui)
        })
        .inner
}

pub fn line(ui: &mut Ui, color: Color32) {
    let (rect, _) = ui.allocate_exact_size(vec2(ui.available_width(), 1.0), Sense::hover());
    ui.painter().rect_filled(rect, 0, color);
}

/// A rounded rectangle shaded from top to bottom.
fn gradient(painter: &Painter, rect: Rect, radius: f32, top: Color32, bottom: Color32) {
    let steps = 8;
    let mut outline = Vec::new();
    for (corner, turn) in [
        (rect.right_top() + vec2(-radius, radius), -0.25_f32),
        (rect.right_bottom() + vec2(-radius, -radius), 0.0),
        (rect.left_bottom() + vec2(radius, -radius), 0.25),
        (rect.left_top() + vec2(radius, radius), 0.5),
    ] {
        for i in 0..=steps {
            let angle = (turn + 0.25 * i as f32 / steps as f32) * std::f32::consts::TAU;
            outline.push((corner, Vec2::angled(angle)));
        }
    }
    let shade = |y: f32| {
        theme::mix(
            top,
            bottom,
            ((y - rect.top()) / rect.height()).clamp(0.0, 1.0),
        )
    };
    let mut mesh = Mesh::default();
    mesh.colored_vertex(rect.center(), shade(rect.center().y));
    // An inner edge in full colour and an outer one faded out, for smooth sides.
    let half = 0.5 / painter.pixels_per_point();
    for (corner, out) in &outline {
        let (inner, outer) = (
            *corner + *out * (radius - half),
            *corner + *out * (radius + half),
        );
        mesh.colored_vertex(inner, shade(inner.y));
        mesh.colored_vertex(outer, Color32::TRANSPARENT);
    }
    let n = outline.len() as u32;
    for i in 0..n {
        let (a, b) = (1 + 2 * i, 1 + 2 * ((i + 1) % n));
        mesh.add_triangle(0, a, b);
        mesh.add_triangle(a, a + 1, b);
        mesh.add_triangle(b, a + 1, b + 1);
    }
    painter.add(Shape::mesh(mesh));
}

// ---- buttons ----

#[derive(Clone, Copy, PartialEq)]
enum Look {
    Normal,
    Primary,
    Quiet,
    Danger,
    Link,
}

pub struct Btn<'a> {
    label: &'a str,
    look: Look,
    icon: Option<(&'a str, f32)>,
    glyph: Option<Shield>,
    height: f32,
    width: Option<f32>,
    pad: f32,
    font: FontId,
    chevron: Option<bool>,
    bare: bool,
    left: bool,
    lead: f32,
    enabled: bool,
    max: f32,
    name: Option<String>,
    tip: Option<String>,
}

fn btn(label: &str, look: Look) -> Btn<'_> {
    Btn {
        label,
        look,
        icon: None,
        glyph: None,
        height: 40.0,
        width: None,
        pad: 20.0,
        font: regular(14.0),
        chevron: None,
        bare: false,
        left: false,
        lead: 0.0,
        enabled: true,
        max: f32::INFINITY,
        name: None,
        tip: None,
    }
}

pub fn button(label: &str) -> Btn<'_> {
    btn(label, Look::Normal)
}

pub fn compact(label: &str) -> Btn<'_> {
    Btn {
        height: 36.0,
        pad: 14.0,
        ..button(label)
    }
}

pub fn primary(label: &str) -> Btn<'_> {
    Btn {
        font: semibold(14.0),
        ..btn(label, Look::Primary)
    }
}

pub fn quiet(label: &str) -> Btn<'_> {
    Btn {
        pad: 12.0,
        ..btn(label, Look::Quiet)
    }
}

pub fn danger(label: &str) -> Btn<'_> {
    btn(label, Look::Danger)
}

/// Only for going to another place or to help.
pub fn link(label: &str) -> Btn<'_> {
    Btn {
        height: 28.0,
        pad: 8.0,
        font: regular(13.0),
        ..btn(label, Look::Link)
    }
}

/// A square button with only an icon. It always needs a name.
pub fn icon_button<'a>(icon: &'a str, name: &str) -> Btn<'a> {
    let b = Btn {
        icon: Some((icon, 16.0)),
        height: 36.0,
        width: Some(36.0),
        ..button("")
    };
    b.name(name).tip(name)
}

/// Shows more in place. `open` turns its chevron.
pub fn disclosure(label: &str, open: bool) -> Btn<'_> {
    Btn {
        chevron: Some(open),
        pad: 14.0,
        ..button(label)
    }
}

impl<'a> Btn<'a> {
    pub fn icon(mut self, glyph: &'a str, size: f32) -> Self {
        self.icon = Some((glyph, size));
        self
    }
    pub fn shield(mut self, s: Shield) -> Self {
        self.glyph = Some(s);
        self
    }
    pub fn size(mut self, width: f32, height: f32) -> Self {
        (self.width, self.height) = (Some(width), height);
        self
    }
    pub fn height(mut self, h: f32) -> Self {
        self.height = h;
        self
    }
    pub fn pad(mut self, x: f32) -> Self {
        self.pad = x;
        self
    }
    pub fn text_size(mut self, size: f32) -> Self {
        self.font.size = size;
        self
    }
    /// No face or edge until the pointer is over it.
    pub fn bare(mut self) -> Self {
        self.bare = true;
        self
    }
    pub fn left(mut self) -> Self {
        self.left = true;
        self
    }
    /// Leaves room before the label for the caller to draw in.
    pub fn lead(mut self, width: f32) -> Self {
        self.lead = width;
        self
    }
    pub fn max(mut self, width: f32) -> Self {
        self.max = width;
        self
    }
    pub fn enabled(mut self, on: bool) -> Self {
        self.enabled = on;
        self
    }
    /// What a screen reader says, when it isn't the label.
    pub fn name(mut self, name: impl Into<String>) -> Self {
        self.name = Some(name.into());
        self
    }
    pub fn tip(mut self, tip: impl Into<String>) -> Self {
        self.tip = Some(tip.into());
        self
    }

    pub fn show(self, ui: &mut Ui) -> Response {
        let enabled = self.enabled && ui.is_enabled();
        ui.add_enabled_ui(self.enabled, |ui| self.paint(ui, enabled))
            .inner
    }

    fn paint(self, ui: &mut Ui, enabled: bool) -> Response {
        let p = Palette::of(ui);
        let icon_box = self.icon.map_or(0.0, |(_, size)| size.max(16.0));
        let glyph_box = if self.glyph.is_some() { 16.0 } else { 0.0 };
        let label = galley(ui, self.label, self.font.clone(), self.max);
        let lead = icon_box + glyph_box + self.lead;
        let lead_gap = if lead > 0.0 && !self.label.is_empty() {
            8.0
        } else {
            0.0
        };
        let tail = match (self.chevron, self.look) {
            (Some(_), _) => 24.0,
            (_, Look::Link) => 12.0,
            _ => 0.0,
        };
        let content = lead + lead_gap + label.size().x + tail;
        let width = self.width.unwrap_or(content + 2.0 * self.pad);
        let (rect, mut r) = ui.allocate_exact_size(vec2(width, self.height), Sense::click());
        let name = self.name.unwrap_or_else(|| self.label.to_owned());
        r.widget_info(|| WidgetInfo::labeled(Role::Button, enabled, &name));

        let radius = if self.look == Look::Link { 6.0 } else { 8.0 };
        let hover = r.hovered() && enabled;
        let down = r.is_pointer_button_down_on() && enabled;
        let paint = ui.painter();
        let flat = self.bare || matches!(self.look, Look::Quiet | Look::Link);
        let ink = match self.look {
            Look::Primary => p.primary_ink,
            Look::Danger => p.danger,
            Look::Link => p.primary,
            Look::Quiet if !hover => p.muted,
            _ => p.text,
        };
        if self.look == Look::Primary {
            if enabled {
                paint.rect_filled(rect.translate(vec2(0.0, 1.0)), radius, p.primary_shadow);
            }
            gradient(paint, rect, radius, p.primary_top, p.primary_bottom);
            if down {
                paint.rect_filled(rect, radius, p.primary_edge);
            } else if hover {
                paint.rect_filled(rect, radius, p.primary_highlight.gamma_multiply(0.4));
            }
            paint.rect_stroke(
                rect,
                radius,
                Stroke::new(1.0, p.primary_edge),
                StrokeKind::Inside,
            );
            if !down {
                top_light(paint, rect, radius, p.primary_highlight);
            }
        } else {
            let fill = match (down, hover, flat) {
                (true, ..) => p.control_pressed,
                (_, true, true) => p.control,
                (_, _, true) => Color32::TRANSPARENT,
                (_, true, _) => p.control_hover,
                _ => p.control,
            };
            if !flat {
                if enabled && !down {
                    let y = rect.bottom() + 0.5;
                    paint.line_segment(
                        [pos2(rect.left() + 4.0, y), pos2(rect.right() - 4.0, y)],
                        Stroke::new(1.0, p.control_shadow),
                    );
                }
                let edge = if self.look == Look::Danger {
                    p.danger
                } else {
                    p.control_edge
                };
                paint.rect(
                    rect,
                    radius,
                    fill,
                    Stroke::new(1.0, edge),
                    StrokeKind::Inside,
                );
                if !down {
                    top_light(paint, rect, radius, p.control_highlight);
                }
            } else {
                paint.rect_filled(rect, radius, fill);
            }
        }

        let mut x = if self.left || self.width.is_none() {
            rect.left() + self.pad
        } else {
            rect.center().x - content / 2.0
        };
        let y = rect.center().y;
        if let Some((g, size)) = self.icon {
            let at = pos2(x + icon_box / 2.0, y);
            paint.text(at, Align2::CENTER_CENTER, g, icon(size), ink);
            x += icon_box;
        }
        if let Some(s) = self.glyph {
            shield(
                paint,
                p,
                Rect::from_center_size(pos2(x + 8.0, y), Vec2::splat(16.0)),
                s,
            );
            x += glyph_box;
        }
        x += self.lead + lead_gap;
        let end = x + label.size().x;
        paint.galley(pos2(x, y - label.size().y / 2.0), label, ink);
        if let Some(open) = self.chevron {
            chevron(paint, pos2(end + 16.0, y), open, ink);
        } else if self.look == Look::Link {
            let (cx, cy) = (end + 8.0, y + 1.0);
            let points = vec![pos2(cx, cy - 3.5), pos2(cx + 3.5, cy), pos2(cx, cy + 3.5)];
            paint.add(Shape::line(points, Stroke::new(1.3, ink)));
        }
        focus(ui, &r, radius);
        if let Some(tip) = self.tip {
            r = r.on_hover_text(tip);
        }
        if enabled {
            r.on_hover_cursor(egui::CursorIcon::PointingHand)
        } else {
            r
        }
    }
}

fn chevron(paint: &Painter, at: Pos2, up: bool, color: Color32) {
    let d = if up { -2.25 } else { 2.25 };
    let points = vec![at + vec2(-4.5, -d), at + vec2(0.0, d), at + vec2(4.5, -d)];
    paint.add(Shape::line(points, Stroke::new(1.0, color)));
}

// ---- choices ----

/// One of a few, side by side in a recessed track.
pub struct Segments<'a> {
    items: Vec<(String, String, Option<Shield>, bool)>,
    height: f32,
    pad: f32,
    each: Option<f32>,
    fill: bool,
    group: &'a str,
}

pub fn segments(group: &str) -> Segments<'_> {
    Segments {
        items: Vec::new(),
        height: 34.0,
        pad: 16.0,
        each: None,
        fill: false,
        group,
    }
}

impl Segments<'_> {
    pub fn item(mut self, label: &str, name: &str, chosen: bool) -> Self {
        self.items.push((label.into(), name.into(), None, chosen));
        self
    }
    pub fn shield(mut self, s: Shield, name: &str, chosen: bool) -> Self {
        self.items
            .push((s.name().into(), name.into(), Some(s), chosen));
        self
    }
    /// Every item this wide.
    pub fn each(mut self, width: f32) -> Self {
        self.each = Some(width);
        self
    }
    /// Shares out all the width there is.
    pub fn fill(mut self) -> Self {
        self.fill = true;
        self
    }

    pub fn width(&self, ui: &Ui) -> f32 {
        self.widths(ui).iter().sum::<f32>() + 2.0 * self.items.len() as f32 + 4.0
    }

    fn widths(&self, ui: &Ui) -> Vec<f32> {
        let n = self.items.len() as f32;
        self.items
            .iter()
            .map(|(label, _, glyph, _)| {
                if self.fill {
                    return (ui.available_width() - 4.0 - 2.0 * n) / n;
                }
                // Sized for the bold form, so choosing doesn't shift the row.
                let text = galley(ui, label, semibold(14.0), f32::INFINITY).size().x;
                let own = text + 2.0 * self.pad + if glyph.is_some() { 24.0 } else { 0.0 };
                self.each
                    .map_or(own, |w| w.max(if self.each.is_some() { 0.0 } else { own }))
            })
            .collect()
    }

    /// The item just chosen.
    pub fn show(self, ui: &mut Ui) -> Option<usize> {
        let p = Palette::of(ui);
        let widths = self.widths(ui);
        let size = vec2(self.width(ui), self.height + 4.0);
        let (track, group) = ui.allocate_exact_size(size, Sense::hover());
        group.widget_info(|| WidgetInfo::labeled(Role::RadioGroup, true, self.group));
        let edge = Stroke::new(1.0, p.well_edge);
        ui.painter()
            .rect(track, 8, p.segment_track, edge, StrokeKind::Inside);
        let mut picked = None;
        let mut x = track.left() + 2.0;
        for (i, ((label, name, glyph, chosen), w)) in self.items.iter().zip(widths).enumerate() {
            let at = pos2(x + 1.0, track.top() + 2.0);
            let rect = Rect::from_min_size(at, vec2(w, self.height));
            x += w + 2.0;
            let r = ui.interact(rect, group.id.with(i), Sense::click());
            r.widget_info(|| {
                WidgetInfo::selected(Role::RadioButton, ui.is_enabled(), *chosen, name)
            });
            segment_face(ui, p, rect, 6.0, *chosen, r.hovered(), true);
            let (font, ink) = if *chosen {
                (semibold(14.0), p.text)
            } else {
                (regular(14.0), p.muted)
            };
            let text = galley(ui, label, font, f32::INFINITY);
            let lead = if glyph.is_some() { 24.0 } else { 0.0 };
            let left = rect.center().x - (text.size().x + lead) / 2.0;
            if let Some(s) = glyph {
                let at = pos2(left + 8.0, rect.center().y);
                shield(
                    ui.painter(),
                    p,
                    Rect::from_center_size(at, Vec2::splat(16.0)),
                    *s,
                );
            }
            let y = rect.center().y - text.size().y / 2.0;
            ui.painter().galley(pos2(left + lead, y), text, ink);
            focus(ui, &r, 6.0);
            if r.clicked() {
                picked = Some(i);
            }
        }
        picked
    }
}

fn segment_face(
    ui: &Ui,
    p: &Palette,
    rect: Rect,
    radius: f32,
    chosen: bool,
    hover: bool,
    marker: bool,
) {
    let paint = ui.painter();
    if chosen {
        let edge = Stroke::new(1.0, p.control_edge);
        paint.rect(rect, radius, p.thumb, edge, StrokeKind::Inside);
        top_light(paint, rect, radius, p.control_highlight);
        if marker {
            let at = pos2(rect.center().x, rect.bottom() - 4.5);
            paint.rect_filled(Rect::from_center_size(at, vec2(16.0, 3.0)), 1.5, p.primary);
        }
    } else if hover {
        paint.rect_filled(rect, radius, p.control);
    }
}

/// A loose chip in a wrapping row. `many` when several can be on at once.
pub fn chip(ui: &mut Ui, label: &str, name: &str, chosen: bool, many: bool) -> bool {
    let p = Palette::of(ui);
    let text = galley(ui, label, semibold(13.0), 260.0);
    let size = vec2(text.size().x + 32.0, 35.0);
    let (rect, r) = ui.allocate_exact_size(size, Sense::click());
    let role = if many {
        Role::CheckBox
    } else {
        Role::RadioButton
    };
    r.widget_info(|| WidgetInfo::selected(role, ui.is_enabled(), chosen, name));
    if chosen {
        segment_face(ui, p, rect, 8.0, true, false, true);
    } else {
        let edge = if r.hovered() {
            p.border_strong
        } else {
            p.well_edge
        };
        let edge = Stroke::new(1.0, edge);
        ui.painter()
            .rect(rect, 8, p.segment_track, edge, StrokeKind::Inside);
    }
    let text = if chosen {
        text
    } else {
        galley(ui, label, regular(13.0), 260.0)
    };
    let ink = if chosen { p.text } else { p.muted };
    ui.painter()
        .galley(rect.center() - text.size() / 2.0, text, ink);
    focus(ui, &r, 8.0);
    r.clicked()
}

/// A toggle with its label filling the row. The whole row can be clicked.
pub fn switch(ui: &mut Ui, on: bool, label: &str, name: &str) -> bool {
    let width = ui.available_width();
    toggle(ui, on, label, name, width, false)
}

/// A toggle on its own, with "On" or "Off" after it.
pub fn switch_stated(ui: &mut Ui, on: bool, name: &str) -> bool {
    toggle(ui, on, "", name, 74.0, true)
}

pub fn switch_small(ui: &mut Ui, on: bool, name: &str) -> bool {
    toggle(ui, on, "", name, 40.0, false)
}

fn toggle(ui: &mut Ui, on: bool, label: &str, name: &str, width: f32, stated: bool) -> bool {
    let p = Palette::of(ui);
    let (rect, r) = ui.allocate_exact_size(vec2(width, 20.0), Sense::click());
    r.widget_info(|| WidgetInfo::selected(Role::Switch, ui.is_enabled(), on, name));
    let paint = ui.painter();
    let left = if label.is_empty() {
        rect.left()
    } else {
        rect.right() - 40.0
    };
    let track = Rect::from_min_size(pos2(left, rect.top()), vec2(40.0, 20.0));
    let fade = if r.hovered() { 0.85 } else { 1.0 };
    if on {
        gradient(paint, track, 10.0, p.primary_top, p.primary_bottom);
        paint.rect_stroke(
            track,
            10,
            Stroke::new(1.0, p.primary_edge),
            StrokeKind::Inside,
        );
        let knob = pos2(track.right() - 10.0, track.center().y);
        paint.circle_filled(knob, 7.0, p.primary_ink.gamma_multiply(fade));
    } else {
        paint.rect(
            track,
            10,
            p.well,
            Stroke::new(1.0, p.well_line),
            StrokeKind::Inside,
        );
        let knob = pos2(track.left() + 10.0, track.center().y);
        paint.circle_filled(knob, 6.0, p.muted.gamma_multiply(fade));
    }
    let text = galley(ui, label, regular(13.0), (width - 56.0).max(0.0));
    paint.galley(
        pos2(rect.left(), rect.center().y - text.size().y / 2.0),
        text,
        p.text,
    );
    if stated {
        let at = pos2(track.right() + 10.0, rect.center().y);
        let word = if on { "On" } else { "Off" };
        paint.text(at, Align2::LEFT_CENTER, word, regular(13.0), p.text);
    }
    focus(ui, &r, 10.0);
    r.clicked()
}

/// A round choice in front of `add`'s content.
pub fn radio(ui: &mut Ui, on: bool, name: &str) -> bool {
    let p = Palette::of(ui);
    let (rect, r) = ui.allocate_exact_size(Vec2::splat(18.0), Sense::click());
    r.widget_info(|| WidgetInfo::selected(Role::RadioButton, ui.is_enabled(), on, name));
    let line = if r.hovered() { p.text } else { p.well_line };
    ui.painter()
        .circle(rect.center(), 8.5, p.well, Stroke::new(1.0, line));
    if on {
        ui.painter().circle_filled(rect.center(), 4.0, p.primary);
    }
    focus(ui, &r, 9.0);
    r.clicked()
}

pub fn page_tab(ui: &mut Ui, label: &str, chosen: bool) -> bool {
    let p = Palette::of(ui);
    let wide = galley(ui, label, semibold(15.0), f32::INFINITY);
    let (rect, r) = ui.allocate_exact_size(vec2(wide.size().x, 38.0), Sense::click());
    r.widget_info(|| WidgetInfo::selected(Role::Tab, true, chosen, label));
    let font = if chosen {
        semibold(15.0)
    } else {
        regular(15.0)
    };
    let ink = if chosen || r.hovered() {
        p.text
    } else {
        p.muted
    };
    ui.painter().text(
        rect.left_top() + vec2(0.0, 6.0),
        Align2::LEFT_TOP,
        label,
        font,
        ink,
    );
    if chosen {
        let bar = Rect::from_min_max(pos2(rect.left(), rect.bottom() - 2.0), rect.max);
        ui.painter().rect_filled(bar, 1, p.primary);
    }
    focus(ui, &r, 6.0);
    r.clicked()
}

/// A page in the rail, or a section in Settings.
pub struct Nav<'a> {
    pub label: &'a str,
    pub icon: Option<&'a str>,
    pub chosen: bool,
    pub compact: bool,
    pub height: f32,
    /// Something lies over the page and keeps the Tab key to itself.
    pub covered: bool,
}

impl Nav<'_> {
    pub fn show(self, ui: &mut Ui, width: f32) -> bool {
        let p = Palette::of(ui);
        let (rect, r) = ui.allocate_exact_size(
            vec2(width, self.height),
            if self.covered {
                Sense::CLICK
            } else {
                Sense::click()
            },
        );
        r.widget_info(|| WidgetInfo::selected(Role::Tab, true, self.chosen, self.label));
        let paint = ui.painter();
        let ink = if self.chosen || r.hovered() {
            p.text
        } else {
            p.muted
        };
        let inset = if self.icon.is_some() { 11.0 } else { 8.0 };
        if self.chosen {
            let edge = Stroke::new(1.0, p.hairline);
            paint.rect(rect, 8, p.primary_soft, edge, StrokeKind::Inside);
            let bar = Rect::from_min_max(
                rect.left_top() + vec2(0.0, inset),
                pos2(rect.left() + 3.0, rect.bottom() - inset),
            );
            paint.rect_filled(bar, 1.5, p.primary);
        } else if r.hovered() {
            paint.rect_filled(rect, 8, p.control);
        }
        let y = rect.center().y;
        let mut x = rect.left() + if self.icon.is_some() { 16.0 } else { 12.0 };
        if let Some(g) = self.icon {
            let at = if self.compact {
                rect.center().x
            } else {
                x + 10.0
            };
            paint.text(pos2(at, y), Align2::CENTER_CENTER, g, icon(23.0), ink);
            x += 32.0;
        }
        if !self.compact {
            let size = if self.icon.is_some() { 14.0 } else { 13.0 };
            let font = if self.chosen {
                semibold(size)
            } else {
                regular(size)
            };
            paint.text(pos2(x, y), Align2::LEFT_CENTER, self.label, font, ink);
        }
        focus(ui, &r, 8.0);
        let r = if self.compact {
            r.on_hover_text(self.label)
        } else {
            r
        };
        r.clicked()
    }
}

/// The same choice when Settings is too narrow for a rail: a row, marked below.
pub fn nav_row(ui: &mut Ui, label: &str, chosen: bool) -> bool {
    let p = Palette::of(ui);
    let wide = galley(ui, label, semibold(13.0), f32::INFINITY).size().x;
    let (rect, r) = ui.allocate_exact_size(vec2(wide + 24.0, 34.0), Sense::click());
    r.widget_info(|| WidgetInfo::selected(Role::Tab, true, chosen, label));
    let ink = if chosen || r.hovered() {
        p.text
    } else {
        p.muted
    };
    if chosen {
        let edge = Stroke::new(1.0, p.hairline);
        ui.painter()
            .rect(rect, 8, p.primary_soft, edge, StrokeKind::Inside);
        let y = rect.bottom() - 2.0;
        let bar = Rect::from_min_max(
            pos2(rect.left() + 12.0, y),
            pos2(rect.right() - 12.0, y + 2.0),
        );
        ui.painter().rect_filled(bar, 1, p.primary);
    } else if r.hovered() {
        ui.painter().rect_filled(rect, 8, p.control);
    }
    let font = if chosen {
        semibold(13.0)
    } else {
        regular(13.0)
    };
    ui.painter()
        .text(rect.center(), Align2::CENTER_CENTER, label, font, ink);
    focus(ui, &r, 8.0);
    r.clicked()
}

// ---- fields ----

pub struct Field<'a> {
    value: &'a mut String,
    hint: &'a str,
    name: &'a str,
    width: f32,
    max: usize,
    select: bool,
    select_all: bool,
}

pub fn field<'a>(value: &'a mut String, name: &'a str) -> Field<'a> {
    Field {
        value,
        hint: "",
        name,
        width: f32::INFINITY,
        max: 2000,
        select: false,
        select_all: false,
    }
}

impl<'a> Field<'a> {
    pub fn hint(mut self, hint: &'a str) -> Self {
        self.hint = hint;
        self
    }
    pub fn width(mut self, w: f32) -> Self {
        self.width = w;
        self
    }
    pub fn max(mut self, chars: usize) -> Self {
        self.max = chars;
        self
    }
    /// Takes the keyboard now.
    pub fn grab(mut self, now: bool) -> Self {
        self.select = now;
        self
    }

    /// With `grab`: the text is selected, ready to be typed over.
    pub fn all(mut self) -> Self {
        self.select_all = true;
        self
    }

    pub fn show(self, ui: &mut Ui) -> Response {
        let p = Palette::of(ui);
        let before = self.value.clone();
        let width = self.width.min(ui.available_width());
        let (rect, _) = ui.allocate_exact_size(vec2(width, 40.0), Sense::hover());
        let under = ui.painter().add(Shape::Noop);
        let bottom = ui.painter().add(Shape::Noop);
        let hint = egui::RichText::new(self.hint)
            .font(regular(13.0))
            .color(p.faint);
        let edit = egui::TextEdit::singleline(self.value)
            .font(regular(13.0))
            .text_color(p.text)
            .hint_text(hint)
            .char_limit(self.max)
            .frame(egui::Frame::NONE)
            .margin(Margin::ZERO)
            .align(Align2::LEFT_CENTER)
            .desired_width(width - 24.0);
        let inside = rect.shrink2(vec2(12.0, 10.0));
        let r = ui.new_child(UiBuilder::new().max_rect(inside)).add(edit);
        // Clicking anywhere in the box starts typing.
        if self.select && self.select_all {
            let mut state = egui::TextEdit::load_state(ui.ctx(), r.id).unwrap_or_default();
            let end = egui::text::CCursor::new(before.chars().count());
            let all = egui::text::CCursorRange::two(egui::text::CCursor::new(0), end);
            state.cursor.set_char_range(Some(all));
            egui::TextEdit::store_state(ui.ctx(), r.id, state);
        }
        if ui.interact(rect, r.id.with("box"), Sense::CLICK).clicked() || self.select {
            r.request_focus();
        }
        r.widget_info(|| WidgetInfo::labeled(Role::TextInput, ui.is_enabled(), self.name));
        let edge = Stroke::new(1.0, p.well_edge);
        let shape = egui::epaint::RectShape::new(rect, 8, p.well, edge, StrokeKind::Inside);
        ui.painter().set(under, shape);
        let (thick, color) = if r.has_focus() {
            (2.0, p.primary)
        } else {
            (1.0, p.well_line)
        };
        let y = rect.bottom() - thick / 2.0;
        let line = [pos2(rect.left() + 5.0, y), pos2(rect.right() - 5.0, y)];
        ui.painter()
            .set(bottom, Shape::line_segment(line, Stroke::new(thick, color)));
        if r.gained_focus() && keyboard(ui) {
            ui.scroll_to_rect(rect.expand(12.0), None);
        }
        r
    }
}

/// A list that opens under its field. Returns the item chosen.
pub fn dropdown(
    ui: &mut Ui,
    name: &str,
    height: f32,
    items: &[(String, String)],
    chosen: usize,
) -> Option<usize> {
    let p = Palette::of(ui);
    let width = ui.available_width();
    let (rect, r) = ui.allocate_exact_size(vec2(width, height), Sense::click());
    r.widget_info(|| WidgetInfo::labeled(Role::ComboBox, ui.is_enabled(), name));
    let open = egui::Popup::is_id_open(ui.ctx(), egui::Popup::default_response_id(&r));
    let edge = Stroke::new(
        1.0,
        if r.hovered() {
            p.border_strong
        } else {
            p.well_edge
        },
    );
    ui.painter().rect(rect, 8, p.well, edge, StrokeKind::Inside);
    let (thick, color) = if open {
        (2.0, p.primary)
    } else {
        (1.0, p.well_line)
    };
    let y = rect.bottom() - thick / 2.0;
    let line = [pos2(rect.left() + 5.0, y), pos2(rect.right() - 5.0, y)];
    ui.painter().line_segment(line, Stroke::new(thick, color));
    if let Some((title, detail)) = items.get(chosen) {
        two_part(ui, rect, 12.0, 36.0, title, detail, true);
    }
    chevron(
        ui.painter(),
        pos2(rect.right() - 18.0, rect.center().y),
        false,
        p.muted,
    );
    focus(ui, &r, 8.0);
    let mut picked = None;
    menu(&r, width).show(|ui| {
        egui::ScrollArea::vertical()
            .max_height(320.0)
            .show(ui, |ui| {
                for (i, (title, detail)) in items.iter().enumerate() {
                    let size = vec2(ui.available_width(), 37.0);
                    let (rect, r) = ui.allocate_exact_size(size, Sense::click());
                    r.widget_info(|| {
                        WidgetInfo::selected(Role::ListBoxOption, true, i == chosen, title)
                    });
                    if r.hovered() || r.has_focus() {
                        ui.painter().rect_filled(rect, 6, p.control_hover);
                    }
                    if i == chosen {
                        let bar =
                            Rect::from_min_size(rect.left_top() + vec2(0.0, 10.0), vec2(3.0, 17.0));
                        ui.painter().rect_filled(bar, 1.5, p.primary);
                    }
                    two_part(ui, rect, 12.0, 12.0, title, detail, i == chosen);
                    if r.clicked() {
                        picked = Some(i);
                        ui.close();
                    }
                }
            });
    });
    picked
}

fn two_part(ui: &Ui, rect: Rect, left: f32, right: f32, title: &str, detail: &str, strong: bool) {
    let p = Palette::of(ui);
    let room = rect.width() - left - right;
    let font = if strong {
        semibold(14.0)
    } else {
        regular(14.0)
    };
    let title = galley(ui, title, font, room);
    let used = title.size().x + 12.0;
    let y = rect.center().y - title.size().y / 2.0;
    ui.painter()
        .galley(pos2(rect.left() + left, y), title, p.text);
    if room > used + 20.0 {
        let detail = galley(ui, detail, regular(14.0), room - used);
        ui.painter()
            .galley(pos2(rect.left() + left + used, y), detail, p.muted);
    }
}

/// A popup in the flyout look, under the control that opens it.
pub fn menu(r: &Response, width: f32) -> egui::Popup<'_> {
    let p = Palette::get(r.ctx.global_style().visuals.dark_mode);
    let frame = egui::Frame::new()
        .fill(p.elev3)
        .stroke(Stroke::new(1.0, p.hairline))
        .corner_radius(12)
        .shadow(p.shadow(3))
        .inner_margin(4);
    egui::Popup::menu(r).frame(frame).width(width).gap(4.0)
}

pub fn menu_item(ui: &mut Ui, label: &str) -> bool {
    let p = Palette::of(ui);
    let text = galley(ui, label, regular(14.0), f32::INFINITY);
    let size = vec2((text.size().x + 24.0).max(ui.available_width()), 37.0);
    let (rect, r) = ui.allocate_exact_size(size, Sense::click());
    r.widget_info(|| WidgetInfo::labeled(Role::MenuItem, true, label));
    if r.hovered() || r.has_focus() {
        ui.painter().rect_filled(rect, 6, p.control_hover);
    }
    let y = rect.center().y - text.size().y / 2.0;
    ui.painter()
        .galley(pos2(rect.left() + 12.0, y), text, p.text);
    r.clicked()
}

// ---- pictures ----

fn curve(points: [(f32, f32); 4], out: &mut Vec<Pos2>, at: impl Fn(f32, f32) -> Pos2) {
    let [a, b, c, d] = points;
    for i in 1..=8 {
        let (t, u) = (i as f32 / 8.0, 1.0 - i as f32 / 8.0);
        let blend = |a: f32, b: f32, c: f32, d: f32| {
            u * u * u * a + 3.0 * u * u * t * b + 3.0 * u * t * t * c + t * t * t * d
        };
        out.push(at(blend(a.0, b.0, c.0, d.0), blend(a.1, b.1, c.1, d.1)));
    }
}

/// The shield glyphs, from `Styles/ShieldGlyphs.xaml`.
pub fn shield(paint: &Painter, p: &Palette, rect: Rect, s: Shield) {
    // The drawing's own bounds fill the box, as WPF scales it.
    let scale = rect.height() / 19.75;
    let at = |x: f32, y: f32| rect.center() + vec2(x - 12.0, y - 12.0) * scale;
    let mut crest = vec![at(12.0, 3.0), at(19.5, 6.0), at(19.5, 11.5)];
    curve(
        [(19.5, 11.5), (19.5, 16.2), (16.3, 19.8), (12.0, 21.0)],
        &mut crest,
        at,
    );
    curve(
        [(12.0, 21.0), (7.7, 19.8), (4.5, 16.2), (4.5, 11.5)],
        &mut crest,
        at,
    );
    crest.push(at(4.5, 6.0));
    let (ink, bars): (_, &[f32]) = match s {
        Shield::Soft => (p.muted, &[11.5]),
        Shield::Firm => (p.primary, &[10.2, 13.4]),
        Shield::Sealed => (p.primary_ink, &[9.4, 12.0, 14.6]),
    };
    let stroke = Stroke::new(1.75 * scale, ink);
    if s == Shield::Sealed {
        paint.add(Shape::convex_polygon(crest, p.primary, Stroke::NONE));
        paint.circle_filled(at(12.0, 17.0), 0.95 * scale, ink);
    } else {
        paint.add(Shape::closed_line(crest, stroke));
    }
    for y in bars {
        paint.line_segment([at(8.5, *y), at(15.5, *y)], stroke);
    }
}

pub fn shield_icon(ui: &mut Ui, s: Shield, size: f32) {
    let (rect, _) = ui.allocate_exact_size(Vec2::splat(size), Sense::hover());
    shield(ui.painter(), Palette::of(ui), rect, s);
}

type Face = [(f32, f32); 6];
/// Where each column of the mark stands: its middle, top and height.
const COLUMNS: [[f32; 3]; 3] = [
    [61.25, 25.5, 36.0],
    [38.75, 41.0, 27.0],
    [61.25, 56.5, 18.0],
];

/// The Causeway mark from `design/brand`. `lit` is the one for big moments.
pub fn brand(paint: &Painter, rect: Rect, lit: bool) {
    let hex = |h: &str| Color32::from_hex(h).unwrap_or_default();
    let (origin, scale) = if lit {
        (
            rect.center() - vec2(50.0, 53.0) * (rect.height() / 76.0),
            rect.height() / 76.0,
        )
    } else {
        paint.rect_filled(rect, rect.width() * 0.19, hex("#17181B"));
        (rect.min, rect.width() / 100.0)
    };
    if lit {
        for i in 0..8 {
            let r = vec2(30.0, 5.0) * scale * (1.0 - i as f32 / 9.0);
            let c = Color32::BLACK.gamma_multiply(0.05);
            paint.add(Shape::ellipse_filled(
                origin + vec2(50.0, 84.5) * scale,
                r,
                c,
            ));
        }
    }
    let shades = if lit {
        [
            ("#B9BCC0", "#7C7F84"),
            ("#8E9196", "#4F5257"),
            ("#62656A", "#323438"),
            ("#F6F6F4", "#D3D4D1"),
        ]
    } else {
        [
            ("#A3A6AA", ""),
            ("#74777C", ""),
            ("#4B4E53", ""),
            ("#E6E6E3", ""),
        ]
    };
    let edge = Stroke::new(
        if lit { 0.8 } else { 1.0 } * scale,
        hex(if lit { "#202124" } else { "#17181B" }),
    );
    for [cx, top, tall] in COLUMNS {
        let (l, il, ir, r) = (cx - 15.0, cx - 7.5, cx + 7.5, cx + 15.0);
        let low = top + 6.5;
        let left = [(l, top), (il, low), (il, low + tall), (l, top + tall)];
        let front = [(il, low), (ir, low), (ir, low + tall), (il, low + tall)];
        let right = [(ir, low), (r, top), (r, top + tall), (ir, low + tall)];
        let cap: Face = [
            (r, top),
            (ir, low),
            (il, low),
            (l, top),
            (il, top - 6.5),
            (ir, top - 6.5),
        ];
        for (face, (from, to)) in [&left[..], &front[..], &right[..], &cap[..]]
            .into_iter()
            .zip(shades)
        {
            let points: Vec<_> = face
                .iter()
                .map(|(x, y)| origin + vec2(*x, *y) * scale)
                .collect();
            if to.is_empty() {
                paint.add(Shape::convex_polygon(points, hex(from), edge));
                continue;
            }
            let (min, max) = points
                .iter()
                .fold((f32::MAX, f32::MIN), |(a, b), q| (a.min(q.y), b.max(q.y)));
            let mut mesh = Mesh::default();
            for q in &points {
                let t = (q.y - min) / (max - min);
                mesh.colored_vertex(*q, theme::mix(hex(from), hex(to), t));
            }
            for i in 2..points.len() as u32 {
                mesh.add_triangle(0, i - 1, i);
            }
            paint.add(Shape::mesh(mesh));
            paint.add(Shape::closed_line(points, edge));
        }
    }
}

/// A whole circle, centred on its radius as `arc` is. egui draws a circle's
/// stroke outside it.
pub fn ring(paint: &Painter, c: Pos2, r: f32, width: f32, color: Color32) {
    paint.circle_stroke(c, r - width / 2.0, Stroke::new(width, color));
}

/// Part of a circle, clockwise from the top, with round ends.
pub fn arc(paint: &Painter, c: Pos2, r: f32, part: f32, width: f32, from: Color32, to: Color32) {
    if part <= 0.0005 {
        return;
    }
    let steps = (part * 160.0).ceil().max(2.0) as usize;
    let points: Vec<_> = (0..=steps)
        .map(|i| {
            let turn = part.min(1.0) * i as f32 / steps as f32 - 0.25;
            c + r * Vec2::angled(turn * std::f32::consts::TAU)
        })
        .collect();
    // The gradient runs corner to corner over the arc's own box.
    let bounds = Rect::from_points(&points).expand(width / 2.0);
    let shade = move |at: Pos2| {
        let (dx, dy) = (at.x - bounds.left(), at.y - bounds.top());
        let t = (dx / bounds.width() + dy / bounds.height()) / 2.0;
        theme::mix(from, to, t.clamp(0.0, 1.0))
    };
    for end in [points[0], points[steps]] {
        paint.circle_filled(end, width / 2.0, shade(end));
    }
    let stroke = egui::epaint::PathStroke::new_uv(width, move |_, at| shade(at));
    paint.add(egui::epaint::PathShape::line(points, stroke));
}

/// The soft light behind the ring while a sprint runs.
pub fn glow(paint: &Painter, c: Pos2, r: f32, color: Color32) {
    let mut mesh = Mesh::default();
    mesh.colored_vertex(c, color);
    let n = 64;
    for i in 0..n {
        let turn = i as f32 / n as f32 * std::f32::consts::TAU;
        mesh.colored_vertex(c + r * Vec2::angled(turn), Color32::TRANSPARENT);
    }
    for i in 0..n {
        mesh.add_triangle(0, 1 + i, 1 + (i + 1) % n);
    }
    paint.add(Shape::mesh(mesh));
}

/// A plain line through evenly spaced points, from zero to the highest.
pub fn trend(ui: &mut Ui, points: &[f64], height: f32, base: bool, name: &str) {
    let p = Palette::of(ui);
    let (rect, r) = ui.allocate_exact_size(vec2(ui.available_width(), height), Sense::hover());
    r.widget_info(|| WidgetInfo::labeled(Role::Image, true, name));
    let peak = points.iter().copied().fold(1.0, f64::max);
    if base {
        let y = rect.bottom() - 0.5;
        ui.painter()
            .hline(rect.x_range(), y, Stroke::new(1.0, p.border));
    }
    let area = rect.shrink(1.0);
    let step = area.width() / (points.len() - 1).max(1) as f32;
    let line = points
        .iter()
        .enumerate()
        .map(|(i, v)| {
            pos2(
                area.left() + step * i as f32,
                area.bottom() - area.height() * (v / peak) as f32,
            )
        })
        .collect();
    ui.painter()
        .add(Shape::line(line, Stroke::new(2.0, p.primary)));
}

pub fn goal_bar(ui: &mut Ui, part: f32, met: bool) {
    let p = Palette::of(ui);
    let (rect, _) = ui.allocate_exact_size(vec2(ui.available_width(), 6.0), Sense::hover());
    ui.painter().rect_filled(rect, 3, p.track);
    if part > 0.0 {
        let done = Rect::from_min_size(rect.min, vec2((rect.width() * part).max(6.0), 6.0));
        ui.painter()
            .rect_filled(done, 3, if met { p.ok } else { p.primary });
    }
}

/// An app's icon, or its first letter on a soft square or disc.
pub fn app_icon(ui: &mut Ui, app: &basalt_core::blocker::BlockedApp, size: f32, round: bool) {
    let (rect, _) = ui.allocate_exact_size(Vec2::splat(size), Sense::hover());
    app_icon_at(ui, app, rect, round);
}

pub fn app_icon_at(ui: &Ui, app: &basalt_core::blocker::BlockedApp, rect: Rect, round: bool) {
    let p = Palette::of(ui);
    if let Some(texture) = crate::icons::texture(ui.ctx(), &app.icon) {
        let uv = Rect::from_min_max(pos2(0.0, 0.0), pos2(1.0, 1.0));
        ui.painter().image(texture, rect, uv, Color32::WHITE);
        return;
    }
    let radius = if round { rect.width() / 2.0 } else { 6.0 };
    let radius = CornerRadius::same(radius as u8);
    ui.painter().rect_filled(rect, radius, p.elev1);
    ui.painter().rect_filled(rect, radius, p.primary_soft);
    let first = app
        .name
        .chars()
        .next()
        .unwrap_or('?')
        .to_uppercase()
        .to_string();
    ui.painter().text(
        rect.center(),
        Align2::CENTER_CENTER,
        first,
        semibold(12.0),
        p.text,
    );
}

// ---- layout ----

/// A row with `left` filling what `right` leaves. `right` is laid out from the
/// right edge inwards, so its first item is the outermost.
pub fn split<L, R>(
    ui: &mut Ui,
    right_width: f32,
    left: impl FnOnce(&mut Ui) -> L,
    right: impl FnOnce(&mut Ui) -> R,
) -> (L, R) {
    ui.horizontal(|ui| {
        let room = (ui.available_width() - right_width).max(60.0);
        let l = ui
            .vertical(|ui| {
                ui.set_width(room);
                left(ui)
            })
            .inner;
        let r = ui
            .with_layout(Layout::right_to_left(Align::Center), right)
            .inner;
        (l, r)
    })
    .inner
}

/// Moves a row left, so that a button without a face lines up by its words.
pub fn outdent<R>(ui: &mut Ui, by: f32, add: impl FnOnce(&mut Ui) -> R) -> R {
    let mut rect = ui.available_rect_before_wrap();
    rect.min.x -= by;
    let layout = Layout::left_to_right(Align::Min);
    let mut row = ui.new_child(UiBuilder::new().max_rect(rect).layout(layout));
    let out = add(&mut row);
    let used = row.min_rect();
    ui.advance_cursor_after_rect(Rect::from_min_max(
        pos2(rect.min.x + by, used.top()),
        used.max,
    ));
    out
}

/// A row at the right edge that still reads, and tabs, from left to right.
pub fn right_row<R>(
    ui: &mut Ui,
    id: impl Hash + std::fmt::Debug,
    add: impl FnOnce(&mut Ui) -> R,
) -> R {
    placed_row(ui, id, 1.0, add)
}

/// Centres a row whose width is known only after it has been drawn once.
pub fn centered_row<R>(
    ui: &mut Ui,
    id: impl Hash + std::fmt::Debug,
    add: impl FnOnce(&mut Ui) -> R,
) -> R {
    placed_row(ui, id, 0.5, add)
}

fn placed_row<R>(
    ui: &mut Ui,
    id: impl Hash + std::fmt::Debug,
    share: f32,
    add: impl FnOnce(&mut Ui) -> R,
) -> R {
    let key = ui.scope_id().with(("row", egui::IdSalt::new(id)));
    let known: Option<f32> = ui.data(|d| d.get_temp(key));
    let space = known.map_or(0.0, |w| ((ui.available_width() - w) * share).max(0.0));
    let builder = if known.is_none() {
        UiBuilder::new().invisible()
    } else {
        UiBuilder::new()
    };
    ui.scope_builder(builder, |ui| {
        ui.horizontal(|ui| {
            ui.add_space(space);
            let row = ui.horizontal(add);
            let width = row.response.rect.width();
            if known != Some(width) {
                ui.data_mut(|d| d.insert_temp(key, width));
                ui.request_repaint();
            }
            row.inner
        })
        .inner
    })
    .inner
}
