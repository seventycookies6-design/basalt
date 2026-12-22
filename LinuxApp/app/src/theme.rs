//! Colours come from `design/tokens.json`, the file the other apps use.

use basalt_core::settings::Theme;
use egui::{Color32, CornerRadius, FontFamily, FontId, Stroke, TextStyle, Visuals};
use serde_json::Value;

const TOKENS: &str = include_str!("../../../design/tokens.json");

#[derive(Clone, Copy)]
pub struct Palette {
    pub bg: Color32,
    pub card: Color32,
    pub control: Color32,
    pub text: Color32,
    pub muted: Color32,
    pub faint: Color32,
    pub primary: Color32,
    pub primary_hover: Color32,
    pub primary_ink: Color32,
    pub selected: Color32,
    pub border: Color32,
    pub border_strong: Color32,
    pub track: Color32,
    pub warn: Color32,
}

impl Palette {
    pub fn load(dark: bool) -> Self {
        let all: Value = serde_json::from_str(TOKENS).expect("design/tokens.json is built in");
        let theme = &all["themes"][if dark { "dark" } else { "light" }];
        let c = |name: &str| colour(theme, name);
        Self {
            bg: c("bg"),
            card: c("surface"),
            control: c("surface-2"),
            text: c("text"),
            muted: c("text-muted"),
            faint: c("text-faint"),
            primary: c("primary"),
            primary_hover: c("primary-hover"),
            primary_ink: c("primary-ink"),
            selected: c("primary-soft"),
            border: c("border"),
            border_strong: c("border-strong"),
            track: c("track"),
            warn: c("warn"),
        }
    }
}

/// A token is a hex colour, or another token at an opacity.
fn colour(theme: &Value, name: &str) -> Color32 {
    let token = &theme[name];
    if let Some(hex) = token.as_str() {
        return Color32::from_hex(hex).expect("a hex colour");
    }
    let base = colour(theme, token["ref"].as_str().expect("a colour token"));
    base.gamma_multiply(token["alpha"].as_f64().unwrap_or(1.0) as f32)
}

pub fn apply(ctx: &egui::Context, theme: Theme) {
    ctx.set_theme(match theme {
        Theme::System => egui::ThemePreference::System,
        Theme::Light => egui::ThemePreference::Light,
        Theme::Dark => egui::ThemePreference::Dark,
    });
}

pub fn install(ctx: &egui::Context) {
    for (which, dark) in [(egui::Theme::Light, false), (egui::Theme::Dark, true)] {
        let p = Palette::load(dark);
        ctx.style_mut_of(which, |style| {
            style.text_styles = [
                (TextStyle::Heading, 24.0),
                (TextStyle::Body, 15.0),
                (TextStyle::Button, 15.0),
                (TextStyle::Small, 13.0),
                (TextStyle::Monospace, 14.0),
            ]
            .map(|(s, size)| (s, FontId::new(size, FontFamily::Proportional)))
            .into();
            style.spacing.item_spacing = egui::vec2(8.0, 8.0);
            style.spacing.button_padding = egui::vec2(12.0, 7.0);
            style.spacing.interact_size.y = 32.0;
            style.visuals = visuals(dark, &p);
        });
    }
}

fn visuals(dark: bool, p: &Palette) -> Visuals {
    let mut v = if dark {
        Visuals::dark()
    } else {
        Visuals::light()
    };
    v.panel_fill = p.bg;
    v.window_fill = p.card;
    v.extreme_bg_color = p.control;
    v.text_edit_bg_color = Some(p.control);
    v.faint_bg_color = p.card;
    v.weak_text_color = Some(p.faint);
    v.hyperlink_color = p.primary;
    v.warn_fg_color = p.warn;
    v.selection.bg_fill = p.selected;
    v.selection.stroke = Stroke::new(1.0, p.text);
    let w = &mut v.widgets;
    for (state, fill, edge) in [
        (&mut w.noninteractive, p.card, p.border),
        (&mut w.inactive, p.control, p.border_strong),
        (&mut w.hovered, p.control, p.muted),
        (&mut w.active, p.control, p.primary),
        (&mut w.open, p.control, p.primary),
    ] {
        state.bg_fill = fill;
        state.weak_bg_fill = fill;
        state.bg_stroke = Stroke::new(1.0, edge);
        state.fg_stroke = Stroke::new(1.0, p.text);
        state.corner_radius = CornerRadius::same(8);
        state.expansion = 0.0;
    }
    v
}

#[cfg(test)]
mod tests {
    use super::*;

    fn contrast(a: Color32, b: Color32) -> f32 {
        let light = |c: Color32| {
            let [r, g, b, _] = egui::Rgba::from(c).to_array();
            0.2126 * r + 0.7152 * g + 0.0722 * b + 0.05
        };
        let (a, b) = (light(a), light(b));
        a.max(b) / a.min(b)
    }

    #[test]
    fn text_is_readable_on_every_surface_it_is_drawn_on() {
        for dark in [false, true] {
            let p = Palette::load(dark);
            for surface in [p.bg, p.card, p.control] {
                let selected = surface.blend(p.selected);
                for text in [p.text, p.muted, p.faint, p.warn] {
                    assert!(
                        contrast(text, surface) >= 4.5,
                        "dark {dark} {text:?} {surface:?}"
                    );
                }
                for text in [p.text, p.muted] {
                    assert!(
                        contrast(text, selected) >= 4.5,
                        "dark {dark} selected {text:?}"
                    );
                }
            }
            assert!(contrast(p.primary_ink, p.primary) >= 4.5);
            assert!(contrast(p.primary_ink, p.primary_hover) >= 4.5);
        }
    }
}
