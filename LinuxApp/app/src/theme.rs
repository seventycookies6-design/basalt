//! Colours come from `design/tokens.json`, the file the other apps use. Sizes
//! and styles follow the Windows app's `Styles/Theme.xaml`.

use std::collections::HashMap;
use std::sync::{Arc, OnceLock};

use basalt_core::settings::Theme;
use egui::{Color32, FontData, FontDefinitions, FontFamily, FontId, Stroke, Style, Visuals};
use serde_json::Value;

const TOKENS: &str = include_str!("../../../design/tokens.json");

macro_rules! palette {
    ($($field:ident = $token:literal),* $(,)?) => {
        /// Named as in the Windows app, where the names differ from the tokens.
        #[derive(Clone, Copy)]
        pub struct Palette { pub dark: bool, $(pub $field: Color32),* }

        impl Palette {
            fn load(dark: bool) -> Self {
                let all: Value = serde_json::from_str(TOKENS).expect("tokens.json is built in");
                let theme = &all["themes"][if dark { "dark" } else { "light" }];
                Self { dark, $($field: colour(theme, $token)),* }
            }
        }
    };
}

palette! {
    window = "mica-fallback", surface2 = "surface-2", text = "text", muted = "text-muted",
    faint = "text-faint", primary = "primary", primary_ink = "primary-ink",
    primary_soft = "primary-soft", border = "border", border_strong = "border-strong",
    track = "track", ok = "ok", warn = "warn", danger = "danger", focus = "focus-ring",
    scrim = "scrim", elev1 = "elev-1", elev2 = "elev-2", elev3 = "elev-3",
    highlight1 = "highlight-1", highlight2 = "highlight-2", highlight3 = "highlight-3",
    hairline = "hairline", divider = "divider", control = "control",
    control_hover = "control-hover", control_pressed = "control-pressed",
    control_highlight = "control-highlight", control_edge = "control-edge",
    control_shadow = "control-shadow", well = "well", well_edge = "well-edge",
    well_line = "well-line", segment_track = "segment-track", thumb = "thumb",
    primary_top = "primary-grad-top", primary_bottom = "primary-grad-bottom",
    primary_highlight = "primary-highlight", primary_edge = "primary-edge",
    primary_shadow = "primary-shadow", ring_start = "ring-grad-start", ring_end = "ring-grad-end",
    glow = "glow",
}

impl Palette {
    pub fn of(ui: &egui::Ui) -> &'static Self {
        Self::get(ui.visuals().dark_mode)
    }

    pub fn get(dark: bool) -> &'static Self {
        static BOTH: OnceLock<[Palette; 2]> = OnceLock::new();
        &BOTH.get_or_init(|| [false, true].map(Self::load))[dark as usize]
    }

    pub fn shadow(&self, level: u8) -> egui::Shadow {
        let (blur, offset, dark, light) = match level {
            1 => (6, 2, 0.30, 0.07),
            2 => (28, 10, 0.40, 0.11),
            _ => (56, 24, 0.50, 0.20),
        };
        egui::Shadow {
            offset: [0, offset],
            blur,
            spread: 0,
            color: Color32::BLACK.gamma_multiply(if self.dark { dark } else { light }),
        }
    }
}

/// A token is a hex colour, or another token at an opacity.
fn colour(theme: &Value, name: &str) -> Color32 {
    let token = &theme[name];
    if let Some(hex) = token.as_str() {
        return Color32::from_hex(hex).expect("a hex colour");
    }
    let [r, g, b, _] = colour(theme, token["ref"].as_str().expect("a token")).to_array();
    let alpha = token["alpha"].as_f64().unwrap_or(1.0);
    Color32::from_rgba_unmultiplied(r, g, b, (alpha * 255.0).round() as u8)
}

/// Even steps between two colours, as the Windows app mixes them.
pub fn mix(a: Color32, b: Color32, t: f32) -> Color32 {
    let part = |i: usize| (a[i] as f32 + (b[i] as f32 - a[i] as f32) * t).round() as u8;
    Color32::from_rgba_premultiplied(part(0), part(1), part(2), part(3))
}

pub fn regular(size: f32) -> FontId {
    FontId::new(size, FontFamily::Proportional)
}

pub fn semibold(size: f32) -> FontId {
    FontId::new(size, FontFamily::Name("semibold".into()))
}

pub fn icon(size: f32) -> FontId {
    FontId::new(size, FontFamily::Name("icons".into()))
}

pub fn apply(ctx: &egui::Context, theme: Theme) {
    ctx.set_theme(match theme {
        Theme::System => egui::ThemePreference::System,
        Theme::Light => egui::ThemePreference::Light,
        Theme::Dark => egui::ThemePreference::Dark,
    });
}

pub fn install(ctx: &egui::Context) {
    ctx.set_fonts(fonts());
    for (which, dark) in [(egui::Theme::Light, false), (egui::Theme::Dark, true)] {
        ctx.style_mut_of(which, |style| set_style(style, Palette::get(dark)));
    }
}

/// Segoe can't be shipped with other software. Selawik is Microsoft's own open
/// stand-in, with the same letter widths.
fn fonts() -> FontDefinitions {
    let mut f = FontDefinitions::default();
    let mut add = |name: &str, bytes: &'static [u8]| {
        f.font_data
            .insert(name.to_owned(), Arc::new(FontData::from_static(bytes)));
    };
    add("regular", include_bytes!("../assets/Selawik-Regular.ttf"));
    add("semibold", include_bytes!("../assets/Selawik-Semibold.ttf"));
    add("icons", include_bytes!("../assets/BasaltIcons.ttf"));
    // egui's own fonts stay behind them, for names in other alphabets.
    let rest = f.families[&FontFamily::Proportional].clone();
    let family = |first: &str| {
        let mut list = vec![first.to_owned(), "icons".to_owned()];
        list.extend(rest.iter().cloned());
        list
    };
    let mut families = HashMap::from([
        (FontFamily::Proportional, family("regular")),
        (FontFamily::Name("semibold".into()), family("semibold")),
        (FontFamily::Name("icons".into()), family("icons")),
    ]);
    for (name, list) in families.drain() {
        f.families.insert(name, list);
    }
    f
}

fn set_style(style: &mut Style, p: &Palette) {
    use egui::TextStyle::*;
    style.text_styles = [
        (Heading, 18.0),
        (Body, 14.0),
        (Button, 14.0),
        (Small, 12.0),
        (Monospace, 13.0),
    ]
    .map(|(s, size)| (s, regular(size)))
    .into();
    style.spacing.item_spacing = egui::vec2(0.0, 0.0);
    style.spacing.interact_size = egui::vec2(28.0, 0.0);
    style.spacing.scroll = egui::style::ScrollStyle {
        floating: false,
        bar_width: 11.0,
        bar_inner_margin: 8.0,
        bar_outer_margin: 0.0,
        handle_min_length: 28.0,
        fade: egui::style::ScrollFadeStyle {
            strength: 0.0,
            size: 0.0,
        },
        ..egui::style::ScrollStyle::solid()
    };
    style.interaction.selectable_labels = false;

    let mut v = if p.dark {
        Visuals::dark()
    } else {
        Visuals::light()
    };
    v.panel_fill = p.window;
    v.window_fill = p.elev3;
    v.window_stroke = Stroke::new(1.0, p.hairline);
    v.window_shadow = p.shadow(3);
    v.popup_shadow = p.shadow(1); // tooltips: menus bring their own
    v.extreme_bg_color = Color32::TRANSPARENT; // the scrollbar's track
    v.weak_text_color = Some(p.faint);
    v.selection.bg_fill = p.primary_soft;
    v.selection.stroke = Stroke::new(1.0, p.text);
    v.text_cursor.stroke = Stroke::new(1.5, p.primary);
    v.disabled_alpha = 0.45;
    let w = &mut v.widgets;
    for state in [
        &mut w.noninteractive,
        &mut w.inactive,
        &mut w.hovered,
        &mut w.active,
        &mut w.open,
    ] {
        state.bg_fill = p.border_strong;
        state.weak_bg_fill = p.control;
        state.bg_stroke = Stroke::new(1.0, p.border);
        state.fg_stroke = Stroke::new(1.0, p.text);
        state.expansion = 0.0;
    }
    style.visuals = v;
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
            let p = Palette::get(dark);
            let check = |text: Color32, on: Color32, what: &str| {
                let c = contrast(text, on);
                assert!(c >= 4.5, "dark {dark}, {what}: {c:.2}");
            };
            for on in [p.window, p.elev1] {
                for text in [p.text, p.muted, p.faint, p.warn, p.danger, p.primary] {
                    check(text, on, "page");
                }
                check(p.text, on.blend(p.primary_soft), "selected");
                check(p.muted, on.blend(p.control), "control");
                check(p.muted, on.blend(p.segment_track), "segment");
                check(p.faint, on.blend(p.well), "placeholder");
            }
            for text in [p.text, p.muted, p.warn, p.primary] {
                check(text, p.elev3, "flyout");
            }
            check(p.text, p.thumb, "chosen segment");
            check(p.primary_ink, p.primary_top, "primary");
            check(p.primary_ink, p.primary_bottom, "primary");
        }
    }
}
